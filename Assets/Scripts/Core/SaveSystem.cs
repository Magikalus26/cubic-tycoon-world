using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Full WebGL / Safari iOS compatible Save & Restore manager backed by PlayerPrefs JSON:
    /// - Auto-saves every 15 seconds + on every build placement, chest upgrade, chest transfer, and skill unlock
    /// - Saves Player position/yaw, Inventory slots (including Upgrade Cards & unlocked capacity),
    ///   all 6 Skill tiers, and all placed buildings (Chests with tier + stored items, Upgrade Stations)
    /// - Provides manual SAUVEGARDER and 2-click confirmed RESET buttons.
    /// </summary>
    public class SaveSystem : MonoBehaviour
    {
        public const string SAVE_PREF_KEY = "CubicTycoon_WorldSave_v1";

        [Serializable]
        public struct SavedSlotData
        {
            public int slotIndex;
            public int resourceType;
            public int count;
            public string cellUuid; // Preserves autonomous AE2 disk metadata across Inventory & Chests!
        }

        [Serializable]
        public class SavedBuildingData
        {
            public string buildingType;
            public float posX;
            public float posY;
            public float posZ;
            public float rotX;
            public float rotY;
            public float rotZ;
            public string nodeId;
            public int tier;
            public int subMode;
            public float energyStored;
            public int coalStored;
            public float burnTime;
            public int furnaceInType;
            public int furnaceInCount;
            public int furnaceOutType;
            public int furnaceOutCount;
            public float furnaceProgress;
            public List<SavedSlotData> storedItems = new List<SavedSlotData>();
            public string[] mountedCellUuids;
            public AEExportFilterSlot[] exportFilters;
            // Stage 32 StorageDrawer cosmetic front/side appearance fields
            public int drawerHasFrontTex;
            public int drawerFrontTexType;
            public int drawerHasSideTex;
            public int drawerSideTexType;
            // Stage 42 SmeltingFactory 5-column parallel smelt progress
            public float[] smelterProgress;
        }

        [Serializable]
        public class SavedDepletedOreData
        {
            public float posX;
            public float posY;
            public float posZ;
            public int resourceType;
            public float remainingRespawnSec;
        }

        [Serializable]
        public class SavedModularPieceData
        {
            public int pieceKind;
            public float posX;
            public float posY;
            public float posZ;
            public float rotY;
            public bool isDoorOpen;
        }

        [Serializable]
        public class WorldSaveData
        {
            public int version = 4;
            public float playerX;
            public float playerY;
            public float playerZ;
            public float playerYaw;
            public int unlockedSkillTiers;
            public int inventoryMaxSlots = InventorySystem.BASE_SLOTS;
            public int selectedSlotIndex;
            public AECellsSaveContainer aeCells;
            public List<SavedLaserLinkData> laserLinks = new List<SavedLaserLinkData>();
            public List<SealedDrawerData> sealedDrawers = new List<SealedDrawerData>();
            public List<SavedSlotData> inventorySlots = new List<SavedSlotData>();
            public List<SavedBuildingData> buildings = new List<SavedBuildingData>();
            public List<SavedModularPieceData> modularPieces = new List<SavedModularPieceData>();
            public List<SavedDepletedOreData> depletedTungstenVeins = new List<SavedDepletedOreData>();
            public bool tungstenMountainPassMigrated;
        }

        public static SaveSystem Instance { get; private set; }

        public static void SaveGame()
        {
            if (Instance != null) Instance.SaveNow(false);
            else RequestImmediateSave();
        }

        [Header("Core References")]
        public PlayerFPSController playerController;
        public InventorySystem inventory;
        public SkillTreeManager skillTree;
        public PlayerMining playerMining;

        [Header("Buildable Prefabs for Restoration")]
        public GameObject storageChestPrefab;
        public GameObject upgradeStationPrefab;
        public GameObject electricFurnacePrefab;
        public GameObject coalGeneratorPrefab;
        public GameObject solarGeneratorPrefab;
        public GameObject windGeneratorPrefab;
        public GameObject waterWheelPrefab;
        public GameObject autoSawmillPrefab;
        public GameObject roostSinglePrefab;
        public GameObject roostBreederPrefab;
        public GameObject roostCollectorPrefab;
        public GameObject oreCrusherPrefab;
        public GameObject aeControllerPrefab;
        public GameObject aeDriveBayPrefab;
        public GameObject aeTerminalPrefab;
        public GameObject aeImportBusPrefab;
        public GameObject aeExportBusPrefab;
        public GameObject aeInterfaceCraftPrefab;
        public GameObject coalFurnacePrefab;
        public GameObject woodCutterPrefab;
        public GameObject stoneCutterPrefab;
        public GameObject laserNodePrefab;
        public GameObject laserAdvancedNodePrefab;
        public GameObject chickenIncubatorPrefab;
        public GameObject chickenBreederPrefab;
        public GameObject woodDrawerPrefab;
        public GameObject framedDrawerPrefab;
        public GameObject cardAssemblerPrefab;
        public GameObject smeltingFactoryPrefab;
        public GameObject waterPumpPrefab;

        [Header("Modular Architectural Prefabs (0:FloorWood, 1:FloorStone, 2:WallWood, 3:WallStone, 4:DoorFrame, 5:Door, 6:WindowFrame)")]
        public GameObject[] modularPiecePrefabs;

        [Header("Manual Save & Reset UI")]
        public Button saveButton;
        public Button resetButton;
        public Text resetButtonLabel;

        [Header("Auto-Save Tuning")]
        [SerializeField] private float autoSaveInterval = 15f;

        private Vector3 _defaultSpawnPos;
        private float _defaultSpawnYaw;
        private float _autoSaveTimer;
        private bool _awaitingResetConfirm;
        private float _resetConfirmTimer;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            ResolveReferences();
            if (playerController != null)
            {
                _defaultSpawnPos = playerController.transform.position;
                _defaultSpawnYaw = playerController.transform.eulerAngles.y;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void ResolveReferences()
        {
            if (playerController == null) playerController = FindAnyObjectByType<PlayerFPSController>();
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (skillTree == null) skillTree = FindAnyObjectByType<SkillTreeManager>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();
        }

        private void Start()
        {
            ResolveReferences();

            if (saveButton != null)
                saveButton.onClick.AddListener(OnManualSaveClicked);

            if (resetButton != null)
                resetButton.onClick.AddListener(OnResetClicked);

            // Auto-load saved world state on launch if present
            if (HasSaveData())
            {
                LoadNow();
            }
        }

        private void Update()
        {
            if (MainMenuController.IsMainMenuActive) return;

            _autoSaveTimer += Time.deltaTime;
            if (_autoSaveTimer >= autoSaveInterval)
            {
                _autoSaveTimer = 0f;
                SaveNow(showToast: false);
            }

            if (_awaitingResetConfirm)
            {
                _resetConfirmTimer -= Time.deltaTime;
                if (_resetConfirmTimer <= 0f)
                {
                    _awaitingResetConfirm = false;
                    if (resetButtonLabel != null) resetButtonLabel.text = "RESET";
                }
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus) SaveNow(showToast: false);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) SaveNow(showToast: false);
        }

        public static bool HasSaveData()
        {
            return PlayerPrefs.HasKey(SAVE_PREF_KEY) && !string.IsNullOrEmpty(PlayerPrefs.GetString(SAVE_PREF_KEY, ""));
        }

        public static string GetSaveSummary(out int buildingCount, out int resourceCount, out int maxSlots)
        {
            buildingCount = 0;
            resourceCount = 0;
            maxSlots = InventorySystem.BASE_SLOTS;
            if (!HasSaveData()) return "Aucune sauvegarde";

            try
            {
                string json = PlayerPrefs.GetString(SAVE_PREF_KEY, "");
                var data = JsonUtility.FromJson<WorldSaveData>(json);
                if (data == null) return "Sauvegarde prête";
                buildingCount = data.buildings != null ? data.buildings.Count : 0;
                maxSlots = Mathf.Clamp(data.inventoryMaxSlots, InventorySystem.BASE_SLOTS, InventorySystem.MAX_POSSIBLE_SLOTS);
                if (data.inventorySlots != null)
                {
                    for (int i = 0; i < data.inventorySlots.Count; i++)
                        resourceCount += Mathf.Max(0, data.inventorySlots[i].count);
                }
                string machWord = buildingCount == 1 ? "machine" : "machines";
                string resWord = resourceCount == 1 ? "ressource" : "ressources";
                return $"{buildingCount} {machWord}  •  {resourceCount} {resWord}  •  Sac {maxSlots} cases";
            }
            catch
            {
                return "Sauvegarde disponible";
            }
        }

        public static void RequestImmediateSave()
        {
            if (Instance != null) Instance.SaveNow(showToast: false);
        }

        public void OnManualSaveClicked()
        {
            SaveNow(showToast: true);
        }

        public void OnResetClicked()
        {
            if (!_awaitingResetConfirm)
            {
                _awaitingResetConfirm = true;
                _resetConfirmTimer = 3.5f;
                if (resetButtonLabel != null) resetButtonLabel.text = "CONFIRMER ?";
                if (playerMining != null)
                    playerMining.ShowExternalToast("Cliquez encore sur RESET pour tout effacer !", new Color(1.0f, 0.45f, 0.30f));
                return;
            }

            _awaitingResetConfirm = false;
            if (resetButtonLabel != null) resetButtonLabel.text = "RESET";
            ResetSaveAndWorld();
        }

        public string SaveNow(bool showToast = false)
        {
            ResolveReferences();
            var data = new WorldSaveData();

            if (playerController != null)
            {
                Vector3 p = playerController.transform.position;
                float groundY = PlayerFPSController.SampleTerrainSurfaceY(p.x, p.z, out bool validGround);
                data.playerX = validGround ? p.x : 236f;
                data.playerZ = validGround ? p.z : 248f;
                // Never persist a broken/falling underground Y coordinate!
                data.playerY = validGround ? Mathf.Max(p.y, groundY + 0.25f) : (PlayerFPSController.SampleTerrainSurfaceY(236f, 248f, out _) + 1.5f);
                data.playerYaw = playerController.transform.eulerAngles.y;
            }

            if (skillTree != null)
            {
                data.unlockedSkillTiers = skillTree.UnlockedTierCount;
            }

            data.aeCells = AENetworkManager.EnsureInstance().ExportAllCells();

            if (inventory != null)
            {
                data.inventoryMaxSlots = inventory.MaxSlots;
                data.selectedSlotIndex = inventory.SelectedSlotIndex;
                int cap = inventory.ResourceSlotCapacity;
                for (int i = 0; i < cap; i++)
                {
                    var st = inventory.GetResourceSlot(i);
                    if (st.hasItem && st.count > 0)
                    {
                        data.inventorySlots.Add(new SavedSlotData
                        {
                            slotIndex = i,
                            resourceType = (int)st.resourceType,
                            count = st.count,
                            cellUuid = st.cellUuid
                        });
                    }
                }
            }

            // Save all placed StorageChests (with tier & stored contents)
            var chests = FindObjectsByType<StorageChest>();
            for (int i = 0; i < chests.Length; i++)
            {
                var c = chests[i];
                if (c == null) continue;
                var b = new SavedBuildingData
                {
                    buildingType = "StorageChest",
                    posX = c.transform.position.x,
                    posY = c.transform.position.y,
                    posZ = c.transform.position.z,
                    rotY = c.transform.eulerAngles.y,
                    tier = (int)c.CurrentTier
                };
                int cCap = c.SlotCapacity;
                for (int s = 0; s < cCap; s++)
                {
                    var st = c.GetSlot(s);
                    if (st.hasItem && st.count > 0)
                    {
                        b.storedItems.Add(new SavedSlotData
                        {
                            slotIndex = s,
                            resourceType = (int)st.resourceType,
                            count = st.count,
                            cellUuid = st.cellUuid
                        });
                    }
                }
                data.buildings.Add(b);
            }

            // Save all placed UpgradeStations
            var stations = FindObjectsByType<UpgradeStation>();
            for (int i = 0; i < stations.Length; i++)
            {
                var st = stations[i];
                if (st == null) continue;
                data.buildings.Add(new SavedBuildingData
                {
                    buildingType = "UpgradeStation",
                    posX = st.transform.position.x,
                    posY = st.transform.position.y,
                    posZ = st.transform.position.z,
                    rotY = st.transform.eulerAngles.y
                });
            }

            // Save all placed PowerGenerators
            var gens = FindObjectsByType<PowerGenerator>();
            for (int i = 0; i < gens.Length; i++)
            {
                var g = gens[i];
                if (g == null) continue;
                data.buildings.Add(new SavedBuildingData
                {
                    buildingType = "PowerGenerator",
                    posX = g.transform.position.x,
                    posY = g.transform.position.y,
                    posZ = g.transform.position.z,
                    rotY = g.transform.eulerAngles.y,
                    tier = (int)g.generatorKind,
                    energyStored = g.EnergyStored,
                    coalStored = g.CoalStored,
                    burnTime = g.BurnTimeRemaining
                });
            }

            // Save all placed ElectricFurnaces
            var furnaces = FindObjectsByType<ElectricFurnace>();
            for (int i = 0; i < furnaces.Length; i++)
            {
                var f = furnaces[i];
                if (f == null) continue;
                data.buildings.Add(new SavedBuildingData
                {
                    buildingType = "ElectricFurnace",
                    posX = f.transform.position.x,
                    posY = f.transform.position.y,
                    posZ = f.transform.position.z,
                    rotY = f.transform.eulerAngles.y,
                    energyStored = f.EnergyStored,
                    furnaceInType = (int)f.InputType,
                    furnaceInCount = f.InputCount,
                    coalStored = f.SecondaryCoalCount,
                    furnaceOutType = (int)f.OutputType,
                    furnaceOutCount = f.OutputCount,
                    furnaceProgress = f.SmeltProgress
                });
            }

            // Save all placed AutoSawmills
            var sawmills = FindObjectsByType<AutoSawmill>();
            for (int i = 0; i < sawmills.Length; i++)
            {
                var s = sawmills[i];
                if (s == null) continue;
                data.buildings.Add(new SavedBuildingData
                {
                    buildingType = "AutoSawmill",
                    posX = s.transform.position.x,
                    posY = s.transform.position.y,
                    posZ = s.transform.position.z,
                    rotY = s.transform.eulerAngles.y,
                    energyStored = s.EnergyStored,
                    furnaceOutCount = s.WoodStored,
                    furnaceProgress = s.Progress
                });
            }

            // Save all placed RoostSingles
            var roosts = FindObjectsByType<RoostSingle>();
            for (int i = 0; i < roosts.Length; i++)
            {
                var r = roosts[i];
                if (r == null) continue;
                data.buildings.Add(new SavedBuildingData
                {
                    buildingType = "RoostSingle",
                    posX = r.transform.position.x,
                    posY = r.transform.position.y,
                    posZ = r.transform.position.z,
                    rotY = r.transform.eulerAngles.y,
                    tier = r.HasChicken ? 1 : 0,
                    furnaceInType = (int)r.ChickenType,
                    furnaceOutCount = r.OutputCount,
                    furnaceProgress = r.LayProgress
                });
            }

            // Save all placed RoostBreeders
            var breeders = FindObjectsByType<RoostBreeder>();
            for (int i = 0; i < breeders.Length; i++)
            {
                var br = breeders[i];
                if (br == null) continue;
                data.buildings.Add(new SavedBuildingData
                {
                    buildingType = "RoostBreeder",
                    posX = br.transform.position.x,
                    posY = br.transform.position.y,
                    posZ = br.transform.position.z,
                    rotY = br.transform.eulerAngles.y,
                    energyStored = br.EnergyStored,
                    tier = br.HasParentA ? 1 : 0,
                    subMode = br.HasParentB ? 1 : 0,
                    furnaceInType = (int)br.ParentA,
                    coalStored = (int)br.ParentB,
                    furnaceOutType = (int)br.OffspringType,
                    furnaceOutCount = br.OffspringCount,
                    furnaceProgress = br.BreedProgress
                });
            }

            // Save all placed RoostCollectors
            var collectors = FindObjectsByType<RoostCollector>();
            for (int i = 0; i < collectors.Length; i++)
            {
                var cl = collectors[i];
                if (cl == null) continue;
                var b = new SavedBuildingData
                {
                    buildingType = "RoostCollector",
                    posX = cl.transform.position.x,
                    posY = cl.transform.position.y,
                    posZ = cl.transform.position.z,
                    rotY = cl.transform.eulerAngles.y,
                    energyStored = cl.EnergyStored
                };
                for (int s = 0; s < RoostCollector.SLOT_COUNT; s++)
                {
                    var st = cl.GetSlot(s);
                    if (st.hasItem && st.count > 0)
                        b.storedItems.Add(new SavedSlotData { slotIndex = s, resourceType = (int)st.resourceType, count = st.count });
                }
                data.buildings.Add(b);
            }

            // Save all placed OreCrushers
            var crushers = FindObjectsByType<OreCrusher>();
            for (int i = 0; i < crushers.Length; i++)
            {
                var cr = crushers[i];
                if (cr == null) continue;
                data.buildings.Add(new SavedBuildingData
                {
                    buildingType = "OreCrusher",
                    posX = cr.transform.position.x,
                    posY = cr.transform.position.y,
                    posZ = cr.transform.position.z,
                    rotY = cr.transform.eulerAngles.y,
                    energyStored = cr.EnergyStored,
                    furnaceInType = (int)cr.InputType,
                    furnaceInCount = cr.InputCount,
                    furnaceOutType = (int)cr.OutputType,
                    furnaceOutCount = cr.OutputCount,
                    furnaceProgress = cr.CrushProgress
                });
            }

            // Save all AE2 buildings (Controller, DriveBay + mounted UUIDs, Terminal, ImportBus, ExportBus + filters, InterfaceCraft)
            foreach (var aec in FindObjectsByType<AEController>())
            {
                if (aec == null) continue;
                data.buildings.Add(new SavedBuildingData { buildingType = "AEController", posX = aec.transform.position.x, posY = aec.transform.position.y, posZ = aec.transform.position.z, rotY = aec.transform.eulerAngles.y, energyStored = aec.EnergyStored });
            }
            foreach (var bay in FindObjectsByType<AEDriveBay>())
            {
                if (bay == null) continue;
                data.buildings.Add(new SavedBuildingData { buildingType = "AEDriveBay", posX = bay.transform.position.x, posY = bay.transform.position.y, posZ = bay.transform.position.z, rotY = bay.transform.eulerAngles.y, mountedCellUuids = bay.ExportMountedUuids() });
            }
            foreach (var tm in FindObjectsByType<AETerminal>())
            {
                if (tm == null) continue;
                data.buildings.Add(new SavedBuildingData { buildingType = "AETerminal", posX = tm.transform.position.x, posY = tm.transform.position.y, posZ = tm.transform.position.z, rotY = tm.transform.eulerAngles.y });
            }
            foreach (var ib in FindObjectsByType<AEImportBus>())
            {
                if (ib == null) continue;
                data.buildings.Add(new SavedBuildingData { buildingType = "AEImportBus", posX = ib.transform.position.x, posY = ib.transform.position.y, posZ = ib.transform.position.z, rotY = ib.transform.eulerAngles.y });
            }
            foreach (var eb in FindObjectsByType<AEExportBus>())
            {
                if (eb == null) continue;
                data.buildings.Add(new SavedBuildingData { buildingType = "AEExportBus", posX = eb.transform.position.x, posY = eb.transform.position.y, posZ = eb.transform.position.z, rotY = eb.transform.eulerAngles.y, exportFilters = eb.filters });
            }
            foreach (var ifc in FindObjectsByType<AEInterfaceCraft>())
            {
                if (ifc == null) continue;
                data.buildings.Add(new SavedBuildingData { buildingType = "AEInterfaceCraft", posX = ifc.transform.position.x, posY = ifc.transform.position.y, posZ = ifc.transform.position.z, rotY = ifc.transform.eulerAngles.y, tier = ifc.passiveEnabled ? 1 : 0, furnaceInType = (int)ifc.targetItem, furnaceInCount = ifc.targetStockThreshold });
            }
            foreach (var cf in FindObjectsByType<CoalFurnace>())
            {
                if (cf == null) continue;
                data.buildings.Add(new SavedBuildingData { buildingType = "CoalFurnace", posX = cf.transform.position.x, posY = cf.transform.position.y, posZ = cf.transform.position.z, rotY = cf.transform.eulerAngles.y, subMode = (int)cf.FuelType, coalStored = cf.FuelCount, burnTime = cf.BurnTimeRemaining, furnaceInType = (int)cf.InputType, furnaceInCount = cf.InputCount, furnaceOutType = (int)cf.OutputType, furnaceOutCount = cf.OutputCount, furnaceProgress = cf.SmeltProgress });
            }
            foreach (var wc in FindObjectsByType<WoodCutter>())
            {
                if (wc == null) continue;
                data.buildings.Add(new SavedBuildingData { buildingType = "WoodCutter", posX = wc.transform.position.x, posY = wc.transform.position.y, posZ = wc.transform.position.z, rotY = wc.transform.eulerAngles.y, energyStored = wc.EnergyStored, subMode = (int)wc.Mode, furnaceInCount = wc.InputWoodCount, furnaceOutType = (int)wc.StoredPrimaryType, furnaceOutCount = wc.PrimaryOutputCount, coalStored = wc.SawdustOutputCount, furnaceProgress = wc.CraftProgress });
            }
            foreach (var sc in FindObjectsByType<StoneCutter>())
            {
                if (sc == null) continue;
                data.buildings.Add(new SavedBuildingData { buildingType = "StoneCutter", posX = sc.transform.position.x, posY = sc.transform.position.y, posZ = sc.transform.position.z, rotY = sc.transform.eulerAngles.y, energyStored = sc.EnergyStored, subMode = (int)sc.Mode, furnaceInType = (int)sc.InputType, furnaceInCount = sc.InputCount, furnaceOutType = (int)sc.OutputType, furnaceOutCount = sc.OutputCount, furnaceProgress = sc.CutProgress });
            }
            foreach (var ci in FindObjectsByType<ChickenIncubator>())
            {
                if (ci == null) continue;
                data.buildings.Add(new SavedBuildingData { buildingType = "ChickenIncubator", posX = ci.transform.position.x, posY = ci.transform.position.y, posZ = ci.transform.position.z, rotY = ci.transform.eulerAngles.y });
            }
            foreach (var cb in FindObjectsByType<ChickenBreederBlock>())
            {
                if (cb == null) continue;
                data.buildings.Add(new SavedBuildingData
                {
                    buildingType = "ChickenBreeder",
                    posX = cb.transform.position.x,
                    posY = cb.transform.position.y,
                    posZ = cb.transform.position.z,
                    rotY = cb.transform.eulerAngles.y,
                    tier = cb.HasParentA ? 1 : 0,
                    subMode = cb.HasParentB ? 1 : 0,
                    furnaceInType = (int)cb.ParentA,
                    coalStored = (int)cb.ParentB,
                    furnaceInCount = cb.BeddingCount,
                    furnaceOutType = (int)cb.OffspringType,
                    furnaceOutCount = cb.OffspringCount,
                    furnaceProgress = cb.BreedProgress
                });
            }

            // Save all placed StorageDrawers (Wood_Drawer & Framed_Drawer + 100k count + card + Front/Side textures)
            foreach (var dr in FindObjectsByType<StorageDrawer>())
            {
                if (dr == null) continue;
                data.buildings.Add(new SavedBuildingData
                {
                    buildingType = dr.isFramed ? "FramedDrawer" : "WoodDrawer",
                    posX = dr.transform.position.x,
                    posY = dr.transform.position.y,
                    posZ = dr.transform.position.z,
                    rotY = dr.transform.eulerAngles.y,
                    tier = dr.HasLockedItem ? 1 : 0,
                    furnaceInType = (int)dr.LockedItemType,
                    furnaceInCount = dr.StoredCount,
                    subMode = dr.HasUpgradeCard ? 1 : 0,
                    furnaceOutType = (int)dr.EquippedCardType,
                    drawerHasFrontTex = dr.HasFrontTexture ? 1 : 0,
                    drawerFrontTexType = (int)dr.FrontTextureResource,
                    drawerHasSideTex = dr.HasSideTexture ? 1 : 0,
                    drawerSideTexType = (int)dr.SideTextureResource
                });
            }

            // Save all CardAssemblers (selected recipe, 4 ingredient buffers, output & laser craft progress)
            foreach (var ca in FindObjectsByType<CardAssembler>())
            {
                if (ca == null) continue;
                var b = new SavedBuildingData
                {
                    buildingType = "CardAssembler",
                    posX = ca.transform.position.x,
                    posY = ca.transform.position.y,
                    posZ = ca.transform.position.z,
                    rotY = ca.transform.eulerAngles.y,
                    subMode = (int)ca.SelectedRecipe,
                    furnaceOutType = (int)ca.OutputType,
                    furnaceOutCount = ca.OutputCount,
                    furnaceProgress = ca.CraftProgress
                };
                b.storedItems.Add(new SavedSlotData { slotIndex = 0, resourceType = (int)ResourceType.CopperIngot, count = ca.CopperBuffer });
                b.storedItems.Add(new SavedSlotData { slotIndex = 1, resourceType = (int)ResourceType.IronIngot, count = ca.IronBuffer });
                b.storedItems.Add(new SavedSlotData { slotIndex = 2, resourceType = (int)ResourceType.Glass, count = ca.GlassBuffer });
                b.storedItems.Add(new SavedSlotData { slotIndex = 3, resourceType = (int)ResourceType.TungstenIngot, count = ca.TungstenBuffer });
                data.buildings.Add(b);
            }

            // Save all Multi-Slot SmeltingFactories (equipped Slot/Speed cards + all 5 parallel columns input/output/progress!)
            foreach (var sf in FindObjectsByType<SmeltingFactory>())
            {
                if (sf == null) continue;
                var progs = new float[SmeltingFactory.MAX_COLUMNS];
                var b = new SavedBuildingData
                {
                    buildingType = "SmeltingFactory",
                    posX = sf.transform.position.x,
                    posY = sf.transform.position.y,
                    posZ = sf.transform.position.z,
                    rotY = sf.transform.eulerAngles.y,
                    tier = sf.EquippedSlotCards,
                    subMode = sf.EquippedSpeedCards,
                    smelterProgress = progs
                };
                for (int c = 0; c < SmeltingFactory.MAX_COLUMNS; c++)
                {
                    var col = sf.GetColumn(c);
                    progs[c] = col.progress;
                    if (col.inputCount > 0)
                        b.storedItems.Add(new SavedSlotData { slotIndex = c, resourceType = (int)col.inputType, count = col.inputCount });
                    if (col.outputCount > 0)
                        b.storedItems.Add(new SavedSlotData { slotIndex = 10 + c, resourceType = (int)col.outputType, count = col.outputCount });
                }
                data.buildings.Add(b);
            }

            // Save all Hydraulic WaterPumps (energy, WaterCell stock, cycle progress)
            foreach (var wp in FindObjectsByType<WaterPump>())
            {
                if (wp == null) continue;
                data.buildings.Add(new SavedBuildingData
                {
                    buildingType = "WaterPump",
                    posX = wp.transform.position.x,
                    posY = wp.transform.position.y,
                    posZ = wp.transform.position.z,
                    rotY = wp.transform.eulerAngles.y,
                    energyStored = wp.EnergyStored,
                    furnaceOutCount = wp.WaterCellCount,
                    furnaceProgress = wp.PumpProgress
                });
            }

            // Save all physical LaserIO LaserNodes (exact 3D surface rotation, mode, nodeId) + laser beam links
            foreach (var ln in FindObjectsByType<LaserNode>())
            {
                if (ln == null) continue;
                Vector3 eul = ln.transform.eulerAngles;
                data.buildings.Add(new SavedBuildingData
                {
                    buildingType = ln.isAdvancedNode ? "LaserAdvancedNode" : "LaserNode",
                    nodeId = ln.nodeId,
                    posX = ln.transform.position.x,
                    posY = ln.transform.position.y,
                    posZ = ln.transform.position.z,
                    rotX = eul.x,
                    rotY = eul.y,
                    rotZ = eul.z,
                    subMode = (int)ln.mode
                });
            }
            data.laserLinks = LaserLogisticsManager.Instance != null
                ? LaserLogisticsManager.Instance.ExportSavedLinks()
                : new List<SavedLaserLinkData>();

            data.sealedDrawers = SealedDrawerRegistry.ExportAll();
            data.tungstenMountainPassMigrated = true;

            // Save all placed Modular Architectural Pieces (Floors, Walls, DoorFrames, Interactive Doors + Open state, Windows)
            var modList = ModularBuildingPiece.ActivePieces;
            for (int i = 0; i < modList.Count; i++)
            {
                var mp = modList[i];
                if (mp == null) continue;
                Vector3 p = mp.transform.position;
                data.modularPieces.Add(new SavedModularPieceData
                {
                    pieceKind = (int)mp.pieceKind,
                    posX = p.x,
                    posY = p.y,
                    posZ = p.z,
                    rotY = mp.transform.eulerAngles.y,
                    isDoorOpen = mp.IsDoorOpen
                });
            }

            // Persist currently mined/respawning Tungsten ore veins so respawn state survives reloads!
            var allOreNodes = FindObjectsByType<ResourceNode>();
            for (int i = 0; i < allOreNodes.Length; i++)
            {
                var rn = allOreNodes[i];
                if (rn == null || rn.resourceType != ResourceType.RawTungsten) continue;
                if (rn.IsDepleted && rn.RespawnTimeRemaining > 0.25f)
                {
                    Vector3 p = rn.transform.position;
                    data.depletedTungstenVeins.Add(new SavedDepletedOreData
                    {
                        posX = p.x,
                        posY = p.y,
                        posZ = p.z,
                        resourceType = (int)rn.resourceType,
                        remainingRespawnSec = rn.RespawnTimeRemaining
                    });
                }
            }

            string json = JsonUtility.ToJson(data);
            PlayerPrefs.SetString(SAVE_PREF_KEY, json);
            PlayerPrefs.Save();
            _autoSaveTimer = 0f;

            if (showToast && playerMining != null)
                playerMining.ShowExternalToast("Partie sauvegardée !", new Color(0.45f, 1.0f, 0.58f));

            return json;
        }

        public bool LoadNow()
        {
            ResolveReferences();
            if (!HasSaveData()) return false;

            string json = PlayerPrefs.GetString(SAVE_PREF_KEY, "");
            if (string.IsNullOrEmpty(json)) return false;

            WorldSaveData data;
            try
            {
                data = JsonUtility.FromJson<WorldSaveData>(json);
            }
            catch
            {
                return false;
            }
            if (data == null) return false;

            // 1. Restore Player position & yaw safely ABOVE current terrain surface (prevents old saves spawning under terrain!)
            if (playerController != null)
            {
                PlayerFPSController.EnsureTerrainColliderReady();
                float px = (float.IsNaN(data.playerX) || float.IsInfinity(data.playerX)) ? _defaultSpawnPos.x : data.playerX;
                float pz = (float.IsNaN(data.playerZ) || float.IsInfinity(data.playerZ)) ? _defaultSpawnPos.z : data.playerZ;
                float groundY = PlayerFPSController.SampleTerrainSurfaceY(px, pz, out bool validGround);
                if (!validGround)
                {
                    px = 236f;
                    pz = 248f;
                    groundY = PlayerFPSController.SampleTerrainSurfaceY(px, pz, out _);
                }
                float safeY = (float.IsNaN(data.playerY) || float.IsInfinity(data.playerY) || data.playerY < groundY + 0.5f)
                    ? groundY + 1.5f
                    : data.playerY;
                playerController.TeleportSafely(new Vector3(px, safeY, pz), data.playerYaw);
            }

            // 2. Restore Skill Tree unlocked tiers
            if (skillTree != null)
            {
                skillTree.SetUnlockedTierCountFromSave(data.unlockedSkillTiers);
            }

            // 2b. Restore Sealed StorageDrawer Registry BEFORE Inventory & Chests so slot badges render immediately!
            SealedDrawerRegistry.ImportAll(data.sealedDrawers);

            // 3. Restore Inventory capacity & exact slots
            if (inventory != null)
            {
                inventory.SetCapacity(Mathf.Max(InventorySystem.BASE_SLOTS, data.inventoryMaxSlots));
                inventory.ClearAllResourceSlots();
                if (data.inventorySlots != null)
                {
                    for (int i = 0; i < data.inventorySlots.Count; i++)
                    {
                        var sl = data.inventorySlots[i];
                        if (!Enum.IsDefined(typeof(ResourceType), sl.resourceType)) continue;
                        // Preserve all existing CopperIngot/IronIngot & support RawCopper/RawIron;
                        // migrate legacy pre-v0.32 Copper/Iron items cleanly into smelted ingots so old saves lose nothing!
                        ResourceType migratedType = MigrateLegacyStoredResource((ResourceType)sl.resourceType);
                        inventory.SetResourceSlotRaw(sl.slotIndex, migratedType, sl.count, sl.cellUuid);
                    }
                }
                inventory.RefreshAllUI();
                inventory.SelectSlot(Mathf.Clamp(data.selectedSlotIndex, 0, inventory.MaxSlots - 1));
            }

            // 4. Restore AE2 Autonomous Cell Registry (legacy wireless/laser JSON fields are ignored safely!)
            AENetworkManager.EnsureInstance().ImportAllCells(data.aeCells);

            // 5. Destroy any currently placed buildings before spawning saved ones
            DestroyAllPlacedBuildings();

            if (data.buildings != null)
            {
                for (int i = 0; i < data.buildings.Count; i++)
                {
                    var b = data.buildings[i];
                    // Gracefully skip legacy removed wireless Flux buildings from older save files
                    if (b.buildingType == "FluxNode" || b.buildingType == "FluxPlug" || b.buildingType == "FluxPoint" ||
                        b.buildingType == "FluxController")
                        continue;

                    // Auto-align ground buildings to current terrain surface (skip surface-mounted LaserNodes & AE Buses!)
                    bool isSmallAttachable = b.buildingType == "LaserNode" || b.buildingType == "LaserAdvancedNode" ||
                                             b.buildingType == "AEImportBus" || b.buildingType == "AEExportBus" ||
                                             b.buildingType == "AEInterfaceCraft";
                    float by = b.posY;
                    if (!isSmallAttachable)
                    {
                        float bGroundY = PlayerFPSController.SampleTerrainSurfaceY(b.posX, b.posZ, out bool bValid);
                        if (bValid && (by < bGroundY - 0.25f || by > bGroundY + 1.5f))
                        {
                            by = b.buildingType == "WaterWheel" ? Mathf.Max(bGroundY, 7.45f) : bGroundY;
                        }
                    }
                    Vector3 pos = new Vector3(b.posX, by, b.posZ);
                    Quaternion rot = Quaternion.Euler(0f, b.rotY, 0f);
                    GameObject spawned = null;

                    if (b.buildingType == "StorageChest" && storageChestPrefab != null)
                    {
                        spawned = Instantiate(storageChestPrefab, pos, rot);
                        spawned.name = "StorageChest_Saved";
                        var chest = spawned.GetComponent<StorageChest>();
                        if (chest != null)
                        {
                            if (b.storedItems != null)
                            {
                                for (int s = b.storedItems.Count - 1; s >= 0; s--)
                                {
                                    var item = b.storedItems[s];
                                    if (!Enum.IsDefined(typeof(ResourceType), item.resourceType))
                                    {
                                        b.storedItems.RemoveAt(s);
                                        continue;
                                    }
                                    item.resourceType = (int)MigrateLegacyStoredResource((ResourceType)item.resourceType);
                                    b.storedItems[s] = item;
                                }
                            }
                            chest.RestoreFromSave((ChestTier)Mathf.Clamp(b.tier, 0, 3), b.storedItems);
                        }
                    }
                    else if (b.buildingType == "UpgradeStation" && upgradeStationPrefab != null)
                    {
                        spawned = Instantiate(upgradeStationPrefab, pos, rot);
                        spawned.name = "UpgradeStation_Saved";
                    }
                    else if (b.buildingType == "PowerGenerator")
                    {
                        GeneratorKind gk = (GeneratorKind)Mathf.Clamp(b.tier, 0, 3);
                        GameObject pref = gk == GeneratorKind.Solar ? solarGeneratorPrefab
                            : (gk == GeneratorKind.Wind ? windGeneratorPrefab
                            : (gk == GeneratorKind.WaterWheel ? waterWheelPrefab : coalGeneratorPrefab));
                        if (pref != null)
                        {
                            spawned = Instantiate(pref, pos, rot);
                            spawned.name = $"Gen_{gk}_Saved";
                            var gen = spawned.GetComponent<PowerGenerator>();
                            if (gen != null) gen.RestoreState(b.energyStored, b.coalStored, b.burnTime);
                        }
                    }
                    else if (b.buildingType == "ElectricFurnace" && electricFurnacePrefab != null)
                    {
                        spawned = Instantiate(electricFurnacePrefab, pos, rot);
                        spawned.name = "ElectricFurnace_Saved";
                        var fur = spawned.GetComponent<ElectricFurnace>();
                        if (fur != null)
                            fur.RestoreState(b.energyStored, (ResourceType)b.furnaceInType, b.furnaceInCount, b.coalStored, (ResourceType)b.furnaceOutType, b.furnaceOutCount, b.furnaceProgress);
                    }
                    else if (b.buildingType == "AutoSawmill" && autoSawmillPrefab != null)
                    {
                        spawned = Instantiate(autoSawmillPrefab, pos, rot);
                        spawned.name = "AutoSawmill_Saved";
                        var sw = spawned.GetComponent<AutoSawmill>();
                        if (sw != null) sw.RestoreState(b.energyStored, b.furnaceOutCount, b.furnaceProgress);
                    }
                    else if (b.buildingType == "RoostSingle" && roostSinglePrefab != null)
                    {
                        spawned = Instantiate(roostSinglePrefab, pos, rot);
                        spawned.name = "RoostSingle_Saved";
                        var rs = spawned.GetComponent<RoostSingle>();
                        if (rs != null) rs.RestoreState(b.tier > 0, (ResourceType)b.furnaceInType, b.furnaceOutCount, b.furnaceProgress);
                    }
                    else if (b.buildingType == "RoostBreeder" && roostBreederPrefab != null)
                    {
                        spawned = Instantiate(roostBreederPrefab, pos, rot);
                        spawned.name = "RoostBreeder_Saved";
                        var rb = spawned.GetComponent<RoostBreeder>();
                        if (rb != null) rb.RestoreState(b.energyStored, b.tier > 0, (ResourceType)b.furnaceInType, b.subMode > 0, (ResourceType)b.coalStored, (ResourceType)b.furnaceOutType, b.furnaceOutCount, b.furnaceProgress);
                    }
                    else if (b.buildingType == "RoostCollector" && roostCollectorPrefab != null)
                    {
                        spawned = Instantiate(roostCollectorPrefab, pos, rot);
                        spawned.name = "RoostCollector_Saved";
                        var rc = spawned.GetComponent<RoostCollector>();
                        if (rc != null) rc.RestoreState(b.energyStored, b.storedItems);
                    }
                    else if (b.buildingType == "OreCrusher" && oreCrusherPrefab != null)
                    {
                        spawned = Instantiate(oreCrusherPrefab, pos, rot);
                        spawned.name = "OreCrusher_Saved";
                        var cr = spawned.GetComponent<OreCrusher>();
                        if (cr != null) cr.RestoreState(b.energyStored, MigrateLegacyMachineInput((ResourceType)b.furnaceInType), b.furnaceInCount, (ResourceType)b.furnaceOutType, b.furnaceOutCount, b.furnaceProgress);
                    }
                    else if (b.buildingType == "AEController" && aeControllerPrefab != null)
                    {
                        spawned = Instantiate(aeControllerPrefab, pos, rot);
                        spawned.GetComponent<AEController>()?.RestoreEnergy(b.energyStored);
                    }
                    else if (b.buildingType == "AEDriveBay" && aeDriveBayPrefab != null)
                    {
                        spawned = Instantiate(aeDriveBayPrefab, pos, rot);
                        spawned.GetComponent<AEDriveBay>()?.RestoreMountedUuids(b.mountedCellUuids);
                    }
                    else if (b.buildingType == "AETerminal" && aeTerminalPrefab != null)
                    {
                        spawned = Instantiate(aeTerminalPrefab, pos, rot);
                    }
                    else if (b.buildingType == "AEImportBus" && aeImportBusPrefab != null)
                    {
                        spawned = Instantiate(aeImportBusPrefab, pos, rot);
                    }
                    else if (b.buildingType == "AEExportBus" && aeExportBusPrefab != null)
                    {
                        spawned = Instantiate(aeExportBusPrefab, pos, rot);
                        var eb = spawned.GetComponent<AEExportBus>();
                        if (eb != null && b.exportFilters != null && b.exportFilters.Length == AEExportBus.MAX_FILTERS)
                            eb.filters = b.exportFilters;
                    }
                    else if (b.buildingType == "AEInterfaceCraft" && aeInterfaceCraftPrefab != null)
                    {
                        spawned = Instantiate(aeInterfaceCraftPrefab, pos, rot);
                        spawned.GetComponent<AEInterfaceCraft>()?.Configure(b.tier > 0, (ResourceType)b.furnaceInType, b.furnaceInCount);
                    }
                    else if (b.buildingType == "CoalFurnace" && coalFurnacePrefab != null)
                    {
                        spawned = Instantiate(coalFurnacePrefab, pos, rot);
                        spawned.name = "CoalFurnace_Saved";
                        spawned.GetComponent<CoalFurnace>()?.RestoreState((ResourceType)b.subMode, b.coalStored, b.burnTime, MigrateLegacyMachineInput((ResourceType)b.furnaceInType), b.furnaceInCount, (ResourceType)b.furnaceOutType, b.furnaceOutCount, b.furnaceProgress);
                    }
                    else if (b.buildingType == "WoodCutter" && woodCutterPrefab != null)
                    {
                        spawned = Instantiate(woodCutterPrefab, pos, rot);
                        spawned.name = "WoodCutter_Saved";
                        spawned.GetComponent<WoodCutter>()?.RestoreState(b.energyStored, b.subMode, b.furnaceInCount, (ResourceType)b.furnaceOutType, b.furnaceOutCount, b.coalStored, b.furnaceProgress);
                    }
                    else if (b.buildingType == "StoneCutter" && stoneCutterPrefab != null)
                    {
                        spawned = Instantiate(stoneCutterPrefab, pos, rot);
                        spawned.name = "StoneCutter_Saved";
                        spawned.GetComponent<StoneCutter>()?.RestoreState(b.energyStored, b.subMode, (ResourceType)b.furnaceInType, b.furnaceInCount, (ResourceType)b.furnaceOutType, b.furnaceOutCount, b.furnaceProgress);
                    }
                    else if (b.buildingType == "ChickenIncubator" && chickenIncubatorPrefab != null)
                    {
                        spawned = Instantiate(chickenIncubatorPrefab, pos, rot);
                        spawned.name = "ChickenIncubator_Saved";
                    }
                    else if (b.buildingType == "ChickenBreeder" && chickenBreederPrefab != null)
                    {
                        spawned = Instantiate(chickenBreederPrefab, pos, rot);
                        spawned.name = "ChickenBreeder_Saved";
                        spawned.GetComponent<ChickenBreederBlock>()?.RestoreState(
                            b.tier > 0, (ResourceType)b.furnaceInType,
                            b.subMode > 0, (ResourceType)b.coalStored,
                            (ResourceType)b.furnaceOutType, b.furnaceOutCount, b.furnaceProgress, b.furnaceInCount);
                    }
                    else if ((b.buildingType == "WoodDrawer" || b.buildingType == "FramedDrawer") &&
                             (woodDrawerPrefab != null || framedDrawerPrefab != null))
                    {
                        GameObject dPrefab = (b.buildingType == "FramedDrawer" && framedDrawerPrefab != null)
                            ? framedDrawerPrefab
                            : woodDrawerPrefab;
                        if (dPrefab != null)
                        {
                            spawned = Instantiate(dPrefab, pos, rot);
                            spawned.name = $"{b.buildingType}_Saved";
                            spawned.GetComponent<StorageDrawer>()?.RestoreState(
                                b.tier > 0, (ResourceType)b.furnaceInType, b.furnaceInCount,
                                b.subMode > 0, (ResourceType)b.furnaceOutType,
                                b.drawerHasFrontTex > 0, (ResourceType)b.drawerFrontTexType,
                                b.drawerHasSideTex > 0, (ResourceType)b.drawerSideTexType);
                        }
                    }
                    else if (b.buildingType == "CardAssembler" && cardAssemblerPrefab != null)
                    {
                        spawned = Instantiate(cardAssemblerPrefab, pos, rot);
                        spawned.name = "CardAssembler_Saved";
                        int cBuf = 0, iBuf = 0, gBuf = 0, tBuf = 0;
                        if (b.storedItems != null)
                        {
                            for (int k = 0; k < b.storedItems.Count; k++)
                            {
                                var sl = b.storedItems[k];
                                if (sl.slotIndex == 0) cBuf = sl.count;
                                else if (sl.slotIndex == 1) iBuf = sl.count;
                                else if (sl.slotIndex == 2) gBuf = sl.count;
                                else if (sl.slotIndex == 3) tBuf = sl.count;
                            }
                        }
                        spawned.GetComponent<CardAssembler>()?.RestoreState(
                            (CardAssemblerRecipe)b.subMode, cBuf, iBuf, gBuf, tBuf,
                            (ResourceType)b.furnaceOutType, b.furnaceOutCount, b.furnaceProgress);
                    }
                    else if (b.buildingType == "SmeltingFactory" && smeltingFactoryPrefab != null)
                    {
                        spawned = Instantiate(smeltingFactoryPrefab, pos, rot);
                        spawned.name = "SmeltingFactory_Saved";
                        var cols = new SmeltingFactory.SmeltColumn[SmeltingFactory.MAX_COLUMNS];
                        if (b.smelterProgress != null)
                        {
                            for (int c = 0; c < Mathf.Min(cols.Length, b.smelterProgress.Length); c++)
                                cols[c].progress = b.smelterProgress[c];
                        }
                        if (b.storedItems != null)
                        {
                            for (int k = 0; k < b.storedItems.Count; k++)
                            {
                                var sl = b.storedItems[k];
                                if (sl.slotIndex >= 0 && sl.slotIndex < SmeltingFactory.MAX_COLUMNS)
                                {
                                    cols[sl.slotIndex].inputType = (ResourceType)sl.resourceType;
                                    cols[sl.slotIndex].inputCount = sl.count;
                                }
                                else if (sl.slotIndex >= 10 && sl.slotIndex < 10 + SmeltingFactory.MAX_COLUMNS)
                                {
                                    int c = sl.slotIndex - 10;
                                    cols[c].outputType = (ResourceType)sl.resourceType;
                                    cols[c].outputCount = sl.count;
                                }
                            }
                        }
                        spawned.GetComponent<SmeltingFactory>()?.RestoreState(b.tier, b.subMode, cols);
                    }
                    else if (b.buildingType == "WaterPump" && waterPumpPrefab != null)
                    {
                        spawned = Instantiate(waterPumpPrefab, pos, rot);
                        spawned.name = "WaterPump_Saved";
                        spawned.GetComponent<WaterPump>()?.RestoreState(b.energyStored, b.furnaceOutCount, b.furnaceProgress);
                    }
                    else if ((b.buildingType == "LaserNode" || b.buildingType == "LaserAdvancedNode") &&
                             (laserNodePrefab != null || laserAdvancedNodePrefab != null))
                    {
                        GameObject lPrefab = (b.buildingType == "LaserAdvancedNode" && laserAdvancedNodePrefab != null)
                            ? laserAdvancedNodePrefab
                            : laserNodePrefab;
                        Quaternion fullRot = Quaternion.Euler(b.rotX, b.rotY, b.rotZ);
                        spawned = Instantiate(lPrefab, pos, fullRot);
                        spawned.name = $"{b.buildingType}_Saved";
                        var ln = spawned.GetComponent<LaserNode>();
                        if (ln != null)
                        {
                            if (!string.IsNullOrEmpty(b.nodeId)) ln.nodeId = b.nodeId;
                            ln.SetMode((LaserNodeMode)b.subMode, saveImmediately: false);
                            LaserLogisticsManager.EnsureInstance().RegisterNode(ln);
                            DismantleableBuilding.EnsureOn(spawned);
                        }
                    }
                }
            }

            // Restore all Modular Architectural Pieces (Floors, Walls, Doors + Open State, Windows)
            if (data.modularPieces != null && modularPiecePrefabs != null && modularPiecePrefabs.Length > 0)
            {
                for (int i = 0; i < data.modularPieces.Count; i++)
                {
                    var mp = data.modularPieces[i];
                    if (mp.pieceKind < 0 || mp.pieceKind >= modularPiecePrefabs.Length) continue;
                    var pf = modularPiecePrefabs[mp.pieceKind];
                    if (pf == null) continue;
                    var go = Instantiate(pf, new Vector3(mp.posX, mp.posY, mp.posZ), Quaternion.Euler(0f, mp.rotY, 0f));
                    go.name = $"Modular_{(ModularPieceKind)mp.pieceKind}_Saved";
                    var comp = go.GetComponent<ModularBuildingPiece>();
                    if (comp != null && comp.IsDoor)
                        comp.SetDoorOpen(mp.isDoorOpen, playSound: false, save: false);
                }
            }

            Physics.SyncTransforms();
            // Resolve every LaserNode host container AFTER all machines/chests/Drawers are spawned & restore laser beams!
            foreach (var ln in FindObjectsByType<LaserNode>())
            {
                if (ln != null) ln.ResolveHostContainer();
            }
            LaserLogisticsManager.EnsureInstance().RestoreSavedLinks(data.laserLinks);

            // Existing-save migration: ALWAYS guarantee the mountain & rocky-hill Tungsten pass exists
            // even when loading an older save created before Tungsten was introduced!
            var worldSpawner = WorldResourceSpawner.Instance ?? FindAnyObjectByType<WorldResourceSpawner>();
            if (worldSpawner != null)
            {
                worldSpawner.EnsureMountainTungstenPass();
            }

            // Restore mined/respawning Tungsten ore vein states if present in save
            if (data.depletedTungstenVeins != null && data.depletedTungstenVeins.Count > 0)
            {
                var allOres = FindObjectsByType<ResourceNode>();
                for (int i = 0; i < data.depletedTungstenVeins.Count; i++)
                {
                    var dOre = data.depletedTungstenVeins[i];
                    if (dOre == null || dOre.remainingRespawnSec <= 0.25f) continue;
                    Vector3 savedPos = new Vector3(dOre.posX, dOre.posY, dOre.posZ);
                    for (int k = 0; k < allOres.Length; k++)
                    {
                        var rn = allOres[k];
                        if (rn == null || rn.resourceType != (ResourceType)dOre.resourceType) continue;
                        if ((rn.transform.position - savedPos).sqrMagnitude <= 2.25f)
                        {
                            rn.RestoreDepletedState(dOre.remainingRespawnSec);
                            break;
                        }
                    }
                }
            }

            return true;
        }

        private static ResourceType MigrateLegacyStoredResource(ResourceType t)
        {
            if (t == ResourceType.Copper) return ResourceType.CopperIngot;
            if (t == ResourceType.Iron)   return ResourceType.IronIngot;
            return t;
        }

        private static ResourceType MigrateLegacyMachineInput(ResourceType t)
        {
            if (t == ResourceType.Copper) return ResourceType.RawCopper;
            if (t == ResourceType.Iron)   return ResourceType.RawIron;
            return t;
        }

        public void ResetSaveAndWorld()
        {
            ResolveReferences();
            SkillTreeManager.CloseAllMenusExcept(null);

            PlayerPrefs.DeleteKey(SAVE_PREF_KEY);
            PlayerPrefs.DeleteKey("CubicTycoon_UnlockedSkillTierCount");
            PlayerPrefs.Save();

            DestroyAllPlacedBuildings();
            if (LaserLogisticsManager.Instance != null) LaserLogisticsManager.Instance.ClearAllLinks();
            AENetworkManager.EnsureInstance().ClearAllCells();
            SealedDrawerRegistry.Clear();

            if (skillTree != null)
                skillTree.ResetProgressForTest();

            if (inventory != null)
            {
                inventory.ClearAllResourceSlots();
                inventory.SetCapacity(InventorySystem.BASE_SLOTS);
                inventory.SelectSlot(0);
            }

            if (playerController != null)
            {
                playerController.TeleportSafely(_defaultSpawnPos, _defaultSpawnYaw);
            }

            if (playerMining != null)
                playerMining.ShowExternalToast("Progression réinitialisée !", new Color(1.0f, 0.78f, 0.28f));
        }

        public void DestroyAllPlacedBuildings()
        {
            var chests = FindObjectsByType<StorageChest>();
            for (int i = 0; i < chests.Length; i++)
            {
                if (chests[i] == null) continue;
                chests[i].gameObject.SetActive(false);
                Destroy(chests[i].gameObject);
            }

            var stations = FindObjectsByType<UpgradeStation>();
            for (int i = 0; i < stations.Length; i++)
            {
                if (stations[i] == null) continue;
                stations[i].gameObject.SetActive(false);
                Destroy(stations[i].gameObject);
            }

            var gens = FindObjectsByType<PowerGenerator>();
            for (int i = 0; i < gens.Length; i++)
            {
                if (gens[i] == null) continue;
                gens[i].gameObject.SetActive(false);
                Destroy(gens[i].gameObject);
            }

            var furnaces = FindObjectsByType<ElectricFurnace>();
            for (int i = 0; i < furnaces.Length; i++)
            {
                if (furnaces[i] == null) continue;
                furnaces[i].gameObject.SetActive(false);
                Destroy(furnaces[i].gameObject);
            }

            var sawmills = FindObjectsByType<AutoSawmill>();
            for (int i = 0; i < sawmills.Length; i++)
            {
                if (sawmills[i] == null) continue;
                sawmills[i].gameObject.SetActive(false);
                Destroy(sawmills[i].gameObject);
            }

            var roosts = FindObjectsByType<RoostSingle>();
            for (int i = 0; i < roosts.Length; i++)
            {
                if (roosts[i] == null) continue;
                roosts[i].gameObject.SetActive(false);
                Destroy(roosts[i].gameObject);
            }

            var breeders = FindObjectsByType<RoostBreeder>();
            for (int i = 0; i < breeders.Length; i++)
            {
                if (breeders[i] == null) continue;
                breeders[i].gameObject.SetActive(false);
                Destroy(breeders[i].gameObject);
            }

            var collectors = FindObjectsByType<RoostCollector>();
            for (int i = 0; i < collectors.Length; i++)
            {
                if (collectors[i] == null) continue;
                collectors[i].gameObject.SetActive(false);
                Destroy(collectors[i].gameObject);
            }

            var laserNodes = FindObjectsByType<LaserNode>();
            for (int i = 0; i < laserNodes.Length; i++)
            {
                if (laserNodes[i] == null) continue;
                laserNodes[i].gameObject.SetActive(false);
                Destroy(laserNodes[i].gameObject);
            }
            if (LaserLogisticsManager.Instance != null)
                LaserLogisticsManager.Instance.ClearAllLinks();

            var crushers = FindObjectsByType<OreCrusher>();
            for (int i = 0; i < crushers.Length; i++)
            {
                if (crushers[i] == null) continue;
                crushers[i].gameObject.SetActive(false);
                Destroy(crushers[i].gameObject);
            }

            foreach (var mb in FindObjectsByType<FactoryMachineBase>())
            {
                if (mb == null) continue;
                mb.gameObject.SetActive(false);
                Destroy(mb.gameObject);
            }

            foreach (var mp in FindObjectsByType<ModularBuildingPiece>())
            {
                if (mp == null) continue;
                mp.gameObject.SetActive(false);
                Destroy(mp.gameObject);
            }
        }
    }
}
