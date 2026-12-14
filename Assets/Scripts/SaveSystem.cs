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
        }

        [Serializable]
        public class SavedBuildingData
        {
            public string buildingType; // "StorageChest", "UpgradeStation", "ElectricFurnace", "CoalGenerator", "SolarGenerator", "WindGenerator", "PipeNode"
            public float posX;
            public float posY;
            public float posZ;
            public float rotY;
            public int tier;            // ChestTier for chests, GeneratorKind for gens, PipeKind for pipes
            public int subMode;         // PipeEndpointMode for pipes
            public float energyStored;
            public int coalStored;
            public float burnTime;
            public int furnaceInType;
            public int furnaceInCount;
            public int furnaceOutType;
            public int furnaceOutCount;
            public float furnaceProgress;
            public List<SavedSlotData> storedItems = new List<SavedSlotData>();
        }

        [Serializable]
        public class WorldSaveData
        {
            public int version = 1;
            public float playerX;
            public float playerY;
            public float playerZ;
            public float playerYaw;
            public int unlockedSkillTiers;
            public int inventoryMaxSlots = InventorySystem.BASE_SLOTS;
            public int selectedSlotIndex;
            public float globalFluxEnergy;
            public List<SavedSlotData> inventorySlots = new List<SavedSlotData>();
            public List<SavedBuildingData> buildings = new List<SavedBuildingData>();
        }

        public static SaveSystem Instance { get; private set; }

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
        public GameObject fluxPlugPrefab;
        public GameObject fluxPointPrefab;
        public GameObject fluxControllerPrefab;
        public GameObject autoSawmillPrefab;
        public GameObject roostSinglePrefab;
        public GameObject roostBreederPrefab;
        public GameObject roostCollectorPrefab;
        public GameObject oreCrusherPrefab;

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
                data.playerX = p.x;
                data.playerY = p.y;
                data.playerZ = p.z;
                data.playerYaw = playerController.transform.eulerAngles.y;
            }

            if (skillTree != null)
            {
                data.unlockedSkillTiers = skillTree.UnlockedTierCount;
            }

            if (FluxNetworkManager.Instance != null)
            {
                data.globalFluxEnergy = FluxNetworkManager.Instance.GlobalEnergyStored;
            }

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
                            count = st.count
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
                            count = st.count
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

            // Save all placed PowerGenerators (Coal, Solar, Wind + EnergyBuffer + Coal fuel)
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

            // Save all placed ElectricFurnaces (EnergyBuffer + input/coal/output/progress)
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

            // Save all placed FluxNodes (FluxPlug / FluxPoint / FluxController + Channel + Resource Filter)
            var fluxNodes = FindObjectsByType<FluxNode>();
            for (int i = 0; i < fluxNodes.Length; i++)
            {
                var fn = fluxNodes[i];
                if (fn == null) continue;
                data.buildings.Add(new SavedBuildingData
                {
                    buildingType = "FluxNode",
                    posX = fn.transform.position.x,
                    posY = fn.transform.position.y,
                    posZ = fn.transform.position.z,
                    rotY = fn.transform.eulerAngles.y,
                    tier = (int)fn.nodeKind,
                    subMode = fn.channelIndex,
                    furnaceInCount = fn.filterEnabled ? 1 : 0,
                    furnaceInType = (int)fn.filterResource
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

            // 1. Restore Player position & yaw safely
            if (playerController != null)
            {
                var cc = playerController.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                playerController.transform.position = new Vector3(data.playerX, data.playerY, data.playerZ);
                playerController.transform.rotation = Quaternion.Euler(0f, data.playerYaw, 0f);
                if (cc != null) cc.enabled = true;
            }

            // 2. Restore Skill Tree unlocked tiers
            if (skillTree != null)
            {
                skillTree.SetUnlockedTierCountFromSave(data.unlockedSkillTiers);
            }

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
                        inventory.SetResourceSlotRaw(sl.slotIndex, (ResourceType)sl.resourceType, sl.count);
                    }
                }
                inventory.RefreshAllUI();
                inventory.SelectSlot(Mathf.Clamp(data.selectedSlotIndex, 0, inventory.MaxSlots - 1));
            }

            // 4. Destroy any currently placed buildings before spawning saved ones
            DestroyAllPlacedBuildings();

            if (data.buildings != null)
            {
                for (int i = 0; i < data.buildings.Count; i++)
                {
                    var b = data.buildings[i];
                    Vector3 pos = new Vector3(b.posX, b.posY, b.posZ);
                    Quaternion rot = Quaternion.Euler(0f, b.rotY, 0f);

                    if (b.buildingType == "StorageChest" && storageChestPrefab != null)
                    {
                        GameObject go = Instantiate(storageChestPrefab, pos, rot);
                        go.name = "StorageChest_Saved";
                        var chest = go.GetComponent<StorageChest>();
                        if (chest != null)
                        {
                            chest.RestoreFromSave((ChestTier)Mathf.Clamp(b.tier, 0, 3), b.storedItems);
                        }
                    }
                    else if (b.buildingType == "UpgradeStation" && upgradeStationPrefab != null)
                    {
                        GameObject go = Instantiate(upgradeStationPrefab, pos, rot);
                        go.name = "UpgradeStation_Saved";
                    }
                    else if (b.buildingType == "PowerGenerator")
                    {
                        GeneratorKind gk = (GeneratorKind)Mathf.Clamp(b.tier, 0, 3);
                        GameObject pref = gk == GeneratorKind.Solar ? solarGeneratorPrefab
                            : (gk == GeneratorKind.Wind ? windGeneratorPrefab
                            : (gk == GeneratorKind.WaterWheel ? waterWheelPrefab : coalGeneratorPrefab));
                        if (pref != null)
                        {
                            GameObject go = Instantiate(pref, pos, rot);
                            go.name = $"Gen_{gk}_Saved";
                            var gen = go.GetComponent<PowerGenerator>();
                            if (gen != null) gen.RestoreState(b.energyStored, b.coalStored, b.burnTime);
                        }
                    }
                    else if (b.buildingType == "ElectricFurnace" && electricFurnacePrefab != null)
                    {
                        GameObject go = Instantiate(electricFurnacePrefab, pos, rot);
                        go.name = "ElectricFurnace_Saved";
                        var fur = go.GetComponent<ElectricFurnace>();
                        if (fur != null)
                            fur.RestoreState(b.energyStored, (ResourceType)b.furnaceInType, b.furnaceInCount, b.coalStored, (ResourceType)b.furnaceOutType, b.furnaceOutCount, b.furnaceProgress);
                    }
                    else if (b.buildingType == "FluxNode")
                    {
                        FluxNodeKind fk = (FluxNodeKind)Mathf.Clamp(b.tier, 0, 2);
                        GameObject pref = fk == FluxNodeKind.Point ? fluxPointPrefab
                            : (fk == FluxNodeKind.Controller ? fluxControllerPrefab : fluxPlugPrefab);
                        if (pref != null)
                        {
                            GameObject go = Instantiate(pref, pos, rot);
                            go.name = $"Flux_{fk}_Saved";
                            var fn = go.GetComponent<FluxNode>();
                            if (fn != null)
                                fn.RestoreState(b.subMode, b.furnaceInCount > 0, (ResourceType)b.furnaceInType);
                        }
                    }
                    else if (b.buildingType == "AutoSawmill" && autoSawmillPrefab != null)
                    {
                        GameObject go = Instantiate(autoSawmillPrefab, pos, rot);
                        go.name = "AutoSawmill_Saved";
                        var sw = go.GetComponent<AutoSawmill>();
                        if (sw != null) sw.RestoreState(b.energyStored, b.furnaceOutCount, b.furnaceProgress);
                    }
                    else if (b.buildingType == "RoostSingle" && roostSinglePrefab != null)
                    {
                        GameObject go = Instantiate(roostSinglePrefab, pos, rot);
                        go.name = "RoostSingle_Saved";
                        var rs = go.GetComponent<RoostSingle>();
                        if (rs != null) rs.RestoreState(b.tier > 0, (ResourceType)b.furnaceInType, b.furnaceOutCount, b.furnaceProgress);
                    }
                    else if (b.buildingType == "RoostBreeder" && roostBreederPrefab != null)
                    {
                        GameObject go = Instantiate(roostBreederPrefab, pos, rot);
                        go.name = "RoostBreeder_Saved";
                        var rb = go.GetComponent<RoostBreeder>();
                        if (rb != null) rb.RestoreState(b.energyStored, b.tier > 0, (ResourceType)b.furnaceInType, b.subMode > 0, (ResourceType)b.coalStored, (ResourceType)b.furnaceOutType, b.furnaceOutCount, b.furnaceProgress);
                    }
                    else if (b.buildingType == "RoostCollector" && roostCollectorPrefab != null)
                    {
                        GameObject go = Instantiate(roostCollectorPrefab, pos, rot);
                        go.name = "RoostCollector_Saved";
                        var rc = go.GetComponent<RoostCollector>();
                        if (rc != null) rc.RestoreState(b.energyStored, b.storedItems);
                    }
                    else if (b.buildingType == "OreCrusher" && oreCrusherPrefab != null)
                    {
                        GameObject go = Instantiate(oreCrusherPrefab, pos, rot);
                        go.name = "OreCrusher_Saved";
                        var cr = go.GetComponent<OreCrusher>();
                        if (cr != null) cr.RestoreState(b.energyStored, (ResourceType)b.furnaceInType, b.furnaceInCount, (ResourceType)b.furnaceOutType, b.furnaceOutCount, b.furnaceProgress);
                    }
                }
            }

            Physics.SyncTransforms();
            FluxNetworkManager.EnsureInstance().RestoreGlobalEnergy(data.globalFluxEnergy);
            FluxNetworkManager.RefreshAllNodeLinks();
            return true;
        }

        public void ResetSaveAndWorld()
        {
            ResolveReferences();
            SkillTreeManager.CloseAllMenusExcept(null);

            PlayerPrefs.DeleteKey(SAVE_PREF_KEY);
            PlayerPrefs.DeleteKey("CubicTycoon_UnlockedSkillTierCount");
            PlayerPrefs.Save();

            DestroyAllPlacedBuildings();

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
                var cc = playerController.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                playerController.transform.position = _defaultSpawnPos;
                playerController.transform.rotation = Quaternion.Euler(0f, _defaultSpawnYaw, 0f);
                if (cc != null) cc.enabled = true;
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

            var fluxNodes = FindObjectsByType<FluxNode>();
            for (int i = 0; i < fluxNodes.Length; i++)
            {
                if (fluxNodes[i] == null) continue;
                fluxNodes[i].gameObject.SetActive(false);
                Destroy(fluxNodes[i].gameObject);
            }
            if (FluxNetworkManager.Instance != null)
                FluxNetworkManager.Instance.ClearGlobalEnergy();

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

            var crushers = FindObjectsByType<OreCrusher>();
            for (int i = 0; i < crushers.Length; i++)
            {
                if (crushers[i] == null) continue;
                crushers[i].gameObject.SetActive(false);
                Destroy(crushers[i].gameObject);
            }
        }
    }
}
