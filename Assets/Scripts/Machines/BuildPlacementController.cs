using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CubicTycoon
{
    public enum BuildableKind
    {
        SmallChest,
        UpgradeStation,
        ElectricFurnace,
        CoalGenerator,
        SolarGenerator,
        WindGenerator,
        WaterWheel = 9,
        AutoSawmill,
        RoostSingle,
        RoostBreeder,
        RoostCollector,
        OreCrusher,
        AEController,
        AEDriveBay,
        AETerminal,
        AEImportBus,
        AEExportBus,
        AEInterfaceCraft,
        CoalFurnace,
        WoodCutter,
        StoneCutter,
        LaserNode = 24,
        LaserAdvancedNode = 25,
        ChickenIncubator = 26,
        ChickenBreeder,
        WoodDrawer,
        FramedDrawer,
        CardAssembler,
        SmeltingFactory,
        WaterPump
    }

    /// <summary>
    /// Universal Ghost Preview placement controller for all Stage 1 & Stage 2 buildings and Pipes:
    /// - SmallChest, UpgradeStation, ElectricFurnace, Coal/Solar/Wind Generators, Pipe_Item/Energy/Fluid
    /// - Translucent green (valid) / red (invalid) ghost aligned to Terrain.SampleHeight (pipes float at +0.65m machine port height)
    /// - Rotate R / PIVOTER (45 deg), Confirm F / Click / POSER, Cancel Escape / ANNULER
    /// - Automatically stays in placement mode while placing Pipes if more pipes remain in inventory!
    /// </summary>
    public class BuildPlacementController : MonoBehaviour
    {
        [Header("Core References")]
        public Camera playerCamera;
        public InventorySystem inventory;
        public PlayerMining playerMining;

        [Header("Buildable Prefabs")]
        public GameObject storageChestPrefab;
        public GameObject ghostVisualPrefab;
        public GameObject upgradeStationPrefab;
        public GameObject upgradeStationGhostPrefab;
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

        [Header("Placement Tuning")]
        [SerializeField] private float placementDistance = 3.8f;
        [SerializeField] private float waterElevation = 8.0f;

        [Header("Mobile Placement Action Bar UI")]
        public GameObject placementHudBar;
        public Button rotateButton;
        public Button confirmButton;
        public Button cancelButton;
        public Text placementHintText;

        public bool IsPlacing { get; private set; }
        public bool IsPlacingFromInventory { get; private set; }
        public BuildableKind CurrentKind { get; private set; }
        public ChestTier PendingChestTier { get; private set; } = ChestTier.Basic;
        public StorageChest LastPlacedChest { get; private set; }
        public UpgradeStation LastPlacedStation { get; private set; }
        public ElectricFurnace LastPlacedFurnace { get; private set; }
        public PowerGenerator LastPlacedGenerator { get; private set; }
        public AutoSawmill LastPlacedSawmill { get; private set; }
        public RoostSingle LastPlacedRoostSingle { get; private set; }
        public RoostBreeder LastPlacedRoostBreeder { get; private set; }
        public RoostCollector LastPlacedRoostCollector { get; private set; }
        public OreCrusher LastPlacedCrusher { get; private set; }
        public CoalFurnace LastPlacedCoalFurnace { get; private set; }
        public WoodCutter LastPlacedWoodCutter { get; private set; }
        public StoneCutter LastPlacedStoneCutter { get; private set; }
        public LaserNode LastPlacedLaserNode { get; private set; }
        public ChickenIncubator LastPlacedIncubator { get; private set; }
        public ChickenBreederBlock LastPlacedBreeder { get; private set; }
        public StorageDrawer LastPlacedDrawer { get; private set; }
        public WaterPump LastPlacedWaterPump { get; private set; }
        public CardAssembler LastPlacedCardAssembler { get; private set; }
        public SmeltingFactory LastPlacedSmeltingFactory { get; private set; }

        private readonly Dictionary<BuildableKind, GameObject> _ghostCache = new Dictionary<BuildableKind, GameObject>();
        private GameObject _activeGhost;
        private Renderer[] _activeGhostRenderers;
        private Material _validMat;
        private Material _invalidMat;
        private float _yawAngle;
        private Quaternion _currentPlacementRot = Quaternion.identity;
        private bool _canPlaceHere;
        private bool _isConfirmingPlacement;
        private Vector3 _currentPlacementPos;
        private AudioSource _audioSource;
        private AudioClip _placeClip;

        private void Awake()
        {
            if (playerCamera == null) playerCamera = Camera.main;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();

            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.65f;
            _placeClip = CreateBuildThudClip();

            _validMat = CreateGhostMaterial(new Color(0.18f, 0.95f, 0.42f, 0.52f));
            _invalidMat = CreateGhostMaterial(new Color(0.98f, 0.22f, 0.22f, 0.52f));
        }

        private void Start()
        {
            if (rotateButton != null) rotateButton.onClick.AddListener(RotateGhost);
            if (confirmButton != null) confirmButton.onClick.AddListener(() => TryConfirmPlacement());
            if (cancelButton != null) cancelButton.onClick.AddListener(CancelPlacement);
            if (placementHudBar != null) placementHudBar.SetActive(false);

            if (inventory != null)
            {
                inventory.OnSelectedSlotChanged += HandleInventorySlotChanged;
                inventory.OnInventoryChanged += HandleInventoryChanged;
            }
        }

        private void OnDestroy()
        {
            if (inventory != null)
            {
                inventory.OnSelectedSlotChanged -= HandleInventorySlotChanged;
                inventory.OnInventoryChanged -= HandleInventoryChanged;
            }
        }

        private void HandleInventorySlotChanged(int slotIdx)
        {
            SyncInventoryBuildingGhost();
        }

        private void HandleInventoryChanged()
        {
            if (IsPlacingFromInventory)
                SyncInventoryBuildingGhost();
        }

        public void SyncInventoryBuildingGhost()
        {
            if (_isConfirmingPlacement || inventory == null) return;
            if (SkillTreeManager.IsAnyMenuOpen)
            {
                if (IsPlacingFromInventory) CancelPlacement();
                return;
            }

            if (inventory.IsHoldingBuildingItem(out BuildableKind kind, out ChestTier chestTier))
            {
                if (!IsPlacing || !IsPlacingFromInventory || CurrentKind != kind || PendingChestTier != chestTier)
                {
                    BeginPlacementFromInventory(kind, chestTier);
                }
            }
            else if (IsPlacingFromInventory)
            {
                CancelPlacement();
            }
        }

        private void Update()
        {
            if (!IsPlacing) return;

            UpdateGhostPose();

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.rKey.wasPressedThisFrame) RotateGhost();
                else if (kb.fKey.wasPressedThisFrame) TryConfirmPlacement();
                else if (kb.escapeKey.wasPressedThisFrame) CancelPlacement();
            }

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame)
                {
                    CancelPlacement();
                }
                else if (mouse.leftButton.wasPressedThisFrame)
                {
                    if (!IsPointerOverPlacementUI(mouse.position.ReadValue()))
                        TryConfirmPlacement();
                }
            }
        }

        public bool BeginChestPlacement() => BeginPlacement(BuildableKind.SmallChest);

        public static bool IsSmallAttachableModule(BuildableKind kind)
        {
            return kind == BuildableKind.AEImportBus || kind == BuildableKind.AEExportBus || kind == BuildableKind.AEInterfaceCraft;
        }

        public bool BeginPlacement(BuildableKind kind)
        {
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            List<ResourceCost> costs = BuildMenuManager.GetCostsForBuildable(kind);
            if (inventory == null || !inventory.HasResourcesIncludingAE(costs))
                return false;

            IsPlacingFromInventory = false;
            PendingChestTier = ChestTier.Basic;
            return ActivateGhostInternal(kind, ChestTier.Basic);
        }

        /// <summary>
        /// Enters Ghost Preview mode to re-place a dismantled building directly from the selected
        /// hotbar slot WITHOUT re-consuming crafting resources (and preserving upgraded Chest tiers!).
        /// </summary>
        public bool BeginPlacementFromInventory(BuildableKind kind, ChestTier chestTier = ChestTier.Basic)
        {
            IsPlacingFromInventory = true;
            PendingChestTier = chestTier;
            return ActivateGhostInternal(kind, chestTier);
        }

        private bool ActivateGhostInternal(BuildableKind kind, ChestTier chestTier)
        {
            SkillTreeManager.CloseAllMenusExcept(null);
            CurrentKind = kind;
            IsPlacing = true;
            _yawAngle = playerCamera != null ? Mathf.Round(playerCamera.transform.eulerAngles.y / 45f) * 45f : 0f;

            foreach (var kv in _ghostCache)
                if (kv.Value != null) kv.Value.SetActive(false);

            if (!_ghostCache.TryGetValue(kind, out GameObject ghost) || ghost == null)
            {
                GameObject src = GetGhostSourcePrefab(kind);
                if (src != null)
                {
                    ghost = CreateGhostInstance(src, $"Ghost_{kind}");
                    _ghostCache[kind] = ghost;
                }
            }

            _activeGhost = ghost;
            if (_activeGhost != null)
            {
                _activeGhost.SetActive(true);
                _activeGhostRenderers = _activeGhost.GetComponentsInChildren<Renderer>(true);
            }

            if (placementHintText != null)
            {
                string label = ResourceNode.GetMaterialDisplayName(ResourceNode.GetBuildingItemType(kind, chestTier));
                if (IsPlacingFromInventory && inventory != null)
                {
                    string selUuid = inventory.GetSelectedSlotCellUuid();
                    if (SealedDrawerRegistry.IsSealedDrawerUuid(selUuid))
                        label = SealedDrawerRegistry.FormatInventoryLabel(selUuid, kind == BuildableKind.FramedDrawer);
                }
                placementHintText.text = IsPlacingFromInventory
                    ? $"REPOSER {label.ToUpperInvariant()} : [F / Clic]  •  PIVOTER : [R]  •  ANNULER : [Échap]"
                    : $"POSER {label.ToUpperInvariant()} : [F / Clic]  •  PIVOTER : [R]  •  ANNULER : [Échap]";
            }

            if (placementHudBar != null) placementHudBar.SetActive(true);
            UpdateGhostPose();
            return true;
        }

        private GameObject GetGhostSourcePrefab(BuildableKind kind)
        {
            switch (kind)
            {
                case BuildableKind.SmallChest:      return ghostVisualPrefab != null ? ghostVisualPrefab : storageChestPrefab;
                case BuildableKind.UpgradeStation:  return upgradeStationGhostPrefab != null ? upgradeStationGhostPrefab : upgradeStationPrefab;
                case BuildableKind.ElectricFurnace: return electricFurnacePrefab;
                case BuildableKind.CoalGenerator:   return coalGeneratorPrefab;
                case BuildableKind.SolarGenerator:  return solarGeneratorPrefab;
                case BuildableKind.WindGenerator:   return windGeneratorPrefab;
                case BuildableKind.WaterWheel:      return waterWheelPrefab;
                case BuildableKind.AutoSawmill:     return autoSawmillPrefab;
                case BuildableKind.RoostSingle:     return roostSinglePrefab;
                case BuildableKind.RoostBreeder:    return roostBreederPrefab;
                case BuildableKind.RoostCollector:   return roostCollectorPrefab;
                case BuildableKind.OreCrusher:       return oreCrusherPrefab;
                case BuildableKind.AEController:     return aeControllerPrefab;
                case BuildableKind.AEDriveBay:       return aeDriveBayPrefab;
                case BuildableKind.AETerminal:       return aeTerminalPrefab;
                case BuildableKind.AEImportBus:      return aeImportBusPrefab;
                case BuildableKind.AEExportBus:      return aeExportBusPrefab;
                case BuildableKind.AEInterfaceCraft: return aeInterfaceCraftPrefab;
                case BuildableKind.CoalFurnace:       return coalFurnacePrefab;
                case BuildableKind.WoodCutter:        return woodCutterPrefab;
                case BuildableKind.StoneCutter:       return stoneCutterPrefab;
                case BuildableKind.LaserNode:         return laserNodePrefab;
                case BuildableKind.LaserAdvancedNode: return laserAdvancedNodePrefab != null ? laserAdvancedNodePrefab : laserNodePrefab;
                case BuildableKind.ChickenIncubator:  return chickenIncubatorPrefab;
                case BuildableKind.ChickenBreeder:    return chickenBreederPrefab;
                case BuildableKind.WoodDrawer:        return woodDrawerPrefab;
                case BuildableKind.FramedDrawer:      return framedDrawerPrefab;
                case BuildableKind.CardAssembler:     return cardAssemblerPrefab;
                case BuildableKind.SmeltingFactory:   return smeltingFactoryPrefab;
                case BuildableKind.WaterPump:         return waterPumpPrefab;
                default:                              return ghostVisualPrefab;
            }
        }

        private GameObject GetRuntimePrefab(BuildableKind kind)
        {
            switch (kind)
            {
                case BuildableKind.SmallChest:      return storageChestPrefab;
                case BuildableKind.UpgradeStation:  return upgradeStationPrefab;
                case BuildableKind.ElectricFurnace: return electricFurnacePrefab;
                case BuildableKind.CoalGenerator:   return coalGeneratorPrefab;
                case BuildableKind.SolarGenerator:  return solarGeneratorPrefab;
                case BuildableKind.WindGenerator:   return windGeneratorPrefab;
                case BuildableKind.WaterWheel:      return waterWheelPrefab;
                case BuildableKind.AutoSawmill:     return autoSawmillPrefab;
                case BuildableKind.RoostSingle:     return roostSinglePrefab;
                case BuildableKind.RoostBreeder:    return roostBreederPrefab;
                case BuildableKind.RoostCollector:   return roostCollectorPrefab;
                case BuildableKind.OreCrusher:       return oreCrusherPrefab;
                case BuildableKind.AEController:     return aeControllerPrefab;
                case BuildableKind.AEDriveBay:       return aeDriveBayPrefab;
                case BuildableKind.AETerminal:       return aeTerminalPrefab;
                case BuildableKind.AEImportBus:      return aeImportBusPrefab;
                case BuildableKind.AEExportBus:      return aeExportBusPrefab;
                case BuildableKind.AEInterfaceCraft: return aeInterfaceCraftPrefab;
                case BuildableKind.CoalFurnace:       return coalFurnacePrefab;
                case BuildableKind.WoodCutter:        return woodCutterPrefab;
                case BuildableKind.StoneCutter:       return stoneCutterPrefab;
                case BuildableKind.LaserNode:         return laserNodePrefab;
                case BuildableKind.LaserAdvancedNode: return laserAdvancedNodePrefab != null ? laserAdvancedNodePrefab : laserNodePrefab;
                case BuildableKind.ChickenIncubator:  return chickenIncubatorPrefab;
                case BuildableKind.ChickenBreeder:    return chickenBreederPrefab;
                case BuildableKind.WoodDrawer:        return woodDrawerPrefab;
                case BuildableKind.FramedDrawer:      return framedDrawerPrefab;
                case BuildableKind.CardAssembler:     return cardAssemblerPrefab;
                case BuildableKind.SmeltingFactory:   return smeltingFactoryPrefab;
                case BuildableKind.WaterPump:         return waterPumpPrefab;
                default:                              return storageChestPrefab;
            }
        }

        private static GameObject CreateGhostInstance(GameObject prefab, string name)
        {
            GameObject go = Instantiate(prefab);
            go.name = name;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return go;
        }

        public void RotateGhost()
        {
            _yawAngle = (_yawAngle + 45f) % 360f;
            if (_activeGhost != null)
                _activeGhost.transform.rotation = Quaternion.Euler(0f, _yawAngle, 0f);
        }

        public void CancelPlacement()
        {
            bool wasFromInv = IsPlacingFromInventory;
            IsPlacing = false;
            IsPlacingFromInventory = false;
            PendingChestTier = ChestTier.Basic;
            foreach (var kv in _ghostCache)
                if (kv.Value != null) kv.Value.SetActive(false);
            _activeGhost = null;
            if (placementHudBar != null) placementHudBar.SetActive(false);

            // If player explicitly pressed Cancel / Escape while holding a building item, switch back to Pickaxe slot
            if (wasFromInv && inventory != null && inventory.IsHoldingBuildingItem(out _, out _))
            {
                inventory.SelectSlot(0);
            }
        }

        public bool TryConfirmPlacement()
        {
            if (!IsPlacing) return false;
            UpdateGhostPose();
            if (!_canPlaceHere)
            {
                if (playerMining != null) playerMining.ShowExternalToast("Zone bloquée ou sous l'eau !", new Color(1f, 0.35f, 0.28f));
                return false;
            }

            bool fromInv = IsPlacingFromInventory;
            ChestTier chestTierToApply = PendingChestTier;
            string consumedSealedUuid = null;

            if (fromInv)
            {
                if (inventory == null || !inventory.IsHoldingBuildingItem(out BuildableKind heldKind, out ChestTier heldTier) || heldKind != CurrentKind)
                {
                    CancelPlacement();
                    return false;
                }
                chestTierToApply = heldTier;
                _isConfirmingPlacement = true;
                bool consumed = inventory.ConsumeOneFromSelectedSlot(out consumedSealedUuid);
                _isConfirmingPlacement = false;
                if (!consumed)
                {
                    CancelPlacement();
                    return false;
                }
            }
            else
            {
                List<ResourceCost> costs = BuildMenuManager.GetCostsForBuildable(CurrentKind);
                if (inventory == null || !inventory.ConsumeResourcesIncludingAE(costs))
                {
                    if (playerMining != null) playerMining.ShowExternalToast("Ressources insuffisantes !", new Color(1f, 0.35f, 0.28f));
                    CancelPlacement();
                    return false;
                }
            }

            GameObject prefab = GetRuntimePrefab(CurrentKind);
            if (prefab == null)
            {
                CancelPlacement();
                return false;
            }

            GameObject placed = Instantiate(prefab, _currentPlacementPos, _currentPlacementRot);
            placed.name = $"{CurrentKind}_Placed";

            string toast = "Construit !";
            switch (CurrentKind)
            {
                case BuildableKind.SmallChest:
                    LastPlacedChest = placed.GetComponent<StorageChest>();
                    if (LastPlacedChest != null && chestTierToApply > ChestTier.Basic)
                    {
                        LastPlacedChest.RestoreFromSave(chestTierToApply, null);
                    }
                    toast = LastPlacedChest != null
                        ? $"{StorageChest.GetTierDisplayName(LastPlacedChest.CurrentTier)} posé ! ({LastPlacedChest.SlotCapacity} slots)"
                        : "Petit Coffre posé ! (6 slots)";
                    break;
                case BuildableKind.UpgradeStation:
                    LastPlacedStation = placed.GetComponent<UpgradeStation>();
                    toast = "Station d'Amélioration posée !";
                    break;
                case BuildableKind.ElectricFurnace:
                    LastPlacedFurnace = placed.GetComponent<ElectricFurnace>();
                    toast = "Four à Énergie posé ! (20 FE/t)";
                    break;
                case BuildableKind.CoalGenerator:
                case BuildableKind.SolarGenerator:
                case BuildableKind.WindGenerator:
                case BuildableKind.WaterWheel:
                    LastPlacedGenerator = placed.GetComponent<PowerGenerator>();
                    toast = $"{PowerGenerator.GetDisplayName(LastPlacedGenerator.generatorKind)} posé !";
                    break;
                case BuildableKind.AutoSawmill:
                    LastPlacedSawmill = placed.GetComponent<AutoSawmill>();
                    toast = "Scie Forestière posée ! (2 Bois / 3s)";
                    break;
                case BuildableKind.RoostSingle:
                    LastPlacedRoostSingle = placed.GetComponent<RoostSingle>();
                    toast = "Poulailler posé ! (Insérez une Poule)";
                    break;
                case BuildableKind.RoostBreeder:
                    LastPlacedRoostBreeder = placed.GetComponent<RoostBreeder>();
                    toast = "Éleveur posé ! (Croisement 2 Poules)";
                    break;
                case BuildableKind.RoostCollector:
                    LastPlacedRoostCollector = placed.GetComponent<RoostCollector>();
                    toast = "Collecteur posé ! (Rayon 12m)";
                    break;
                case BuildableKind.OreCrusher:
                    LastPlacedCrusher = placed.GetComponent<OreCrusher>();
                    toast = "Broyeur x2 posé ! (25 FE/t)";
                    break;
                case BuildableKind.AEController:     toast = "Contrôleur AE2 posé !"; break;
                case BuildableKind.AEDriveBay:       toast = "Baie à Disques AE2 posée ! (8 slots)"; break;
                case BuildableKind.AETerminal:       toast = "Terminal AE2 posé ! (20 FE/t)"; break;
                case BuildableKind.AEImportBus:      toast = "Bus d'Import AE2 posé !"; break;
                case BuildableKind.AEExportBus:      toast = "Bus d'Export AE2 posé !"; break;
                case BuildableKind.AEInterfaceCraft: toast = "Interface Stock Passif AE2 posée !"; break;
                case BuildableKind.CoalFurnace:
                    LastPlacedCoalFurnace = placed.GetComponent<CoalFurnace>();
                    toast = "Four à Charbon posé ! (0 FE • Cuisson au Charbon/Bois)";
                    break;
                case BuildableKind.WoodCutter:
                    LastPlacedWoodCutter = placed.GetComponent<WoodCutter>();
                    toast = "Tailleuse de Bois posée ! (Planches, Sciure & Poutres)";
                    break;
                case BuildableKind.StoneCutter:
                    LastPlacedStoneCutter = placed.GetComponent<StoneCutter>();
                    toast = "Tailleuse de Pierre posée ! (Briques, Gravier, Sable & Acier)";
                    break;
                case BuildableKind.LaserNode:
                case BuildableKind.LaserAdvancedNode:
                    LastPlacedLaserNode = placed.GetComponent<LaserNode>();
                    if (LastPlacedLaserNode != null)
                    {
                        LastPlacedLaserNode.ResolveHostContainer();
                        DismantleableBuilding.EnsureOn(placed);
                        toast = $"Nœud Laser posé sur {LastPlacedLaserNode.HostDisplayName} ! (Configurez avec la Clé Laser)";
                    }
                    else
                    {
                        toast = "Nœud Laser posé !";
                    }
                    break;
                case BuildableKind.ChickenIncubator:
                    LastPlacedIncubator = placed.GetComponent<ChickenIncubator>();
                    toast = "Couveuse à Poules posée ! (Poules Bois, Pierre & Gravier)";
                    break;
                case BuildableKind.ChickenBreeder:
                    LastPlacedBreeder = placed.GetComponent<ChickenBreederBlock>();
                    toast = "Nid de Reproduction posé ! (Croisements aléatoires génétiques)";
                    break;
                case BuildableKind.WoodDrawer:
                    LastPlacedDrawer = placed.GetComponent<StorageDrawer>();
                    if (LastPlacedDrawer != null && SealedDrawerRegistry.Consume(consumedSealedUuid, out SealedDrawerData woodSd))
                    {
                        LastPlacedDrawer.RestoreFromSealedData(woodSd);
                        toast = $"Drawer en Bois reposé ! ({StorageDrawer.FormatCount(LastPlacedDrawer.StoredCount)} / {StorageDrawer.FormatCount(LastPlacedDrawer.MaxCapacity)} restaurés)";
                    }
                    else
                    {
                        toast = "Drawer en Bois posé ! (80 → 100 000 items • 1 type)";
                    }
                    break;
                case BuildableKind.FramedDrawer:
                    LastPlacedDrawer = placed.GetComponent<StorageDrawer>();
                    if (LastPlacedDrawer != null && SealedDrawerRegistry.Consume(consumedSealedUuid, out SealedDrawerData framedSd))
                    {
                        LastPlacedDrawer.RestoreFromSealedData(framedSd);
                        toast = $"Drawer Encadré reposé ! ({StorageDrawer.FormatCount(LastPlacedDrawer.StoredCount)} / {StorageDrawer.FormatCount(LastPlacedDrawer.MaxCapacity)} + textures restaurées)";
                    }
                    else
                    {
                        toast = "Drawer Encadré posé ! (Personnalisable Avant / Côtés)";
                    }
                    break;
                case BuildableKind.CardAssembler:
                    LastPlacedCardAssembler = placed.GetComponent<CardAssembler>();
                    toast = "Assembleur de Cartes posé ! (Cartes Slot & Vitesse)";
                    break;
                case BuildableKind.SmeltingFactory:
                    LastPlacedSmeltingFactory = placed.GetComponent<SmeltingFactory>();
                    toast = "Fonderie Multi-Slots posée ! (1 → 5 slots parallèles)";
                    break;
                case BuildableKind.WaterPump:
                    LastPlacedWaterPump = placed.GetComponent<WaterPump>();
                    toast = "Pompe à Eau posée ! (15 FE/t → 1 Cellule d'Eau / 4s)";
                    break;
            }

            Physics.SyncTransforms();

            if (_audioSource != null && _placeClip != null)
                _audioSource.PlayOneShot(_placeClip, 0.8f);

            SpawnBuildDust(_currentPlacementPos);
            SaveSystem.RequestImmediateSave();

            if (playerMining != null)
                playerMining.ShowExternalToast(toast, new Color(0.42f, 1.0f, 0.62f));

            if (fromInv && inventory != null && inventory.IsHoldingBuildingItem(out BuildableKind nextKind, out ChestTier nextTier))
            {
                BeginPlacementFromInventory(nextKind, nextTier);
            }
            else
            {
                IsPlacingFromInventory = false;
                CancelPlacement();
            }
            return true;
        }

        private void UpdateGhostPose()
        {
            if (playerCamera == null) return;

            bool isLaserNode = CurrentKind == BuildableKind.LaserNode || CurrentKind == BuildableKind.LaserAdvancedNode;
            bool isSmallFlux = IsSmallAttachableModule(CurrentKind) || isLaserNode;
            bool isWaterWheel = CurrentKind == BuildableKind.WaterWheel;
            Vector3 camPos = playerCamera.transform.position;
            Vector3 flatFwd = playerCamera.transform.forward;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            Terrain terrain = Terrain.activeTerrain;
            bool snappedToMachine = false;
            _currentPlacementRot = Quaternion.Euler(0f, _yawAngle, 0f);

            // Smart 6-Face Snap for Laser_Node (top & ALL side faces of any Machine, Chest or Drawer!)
            if (isLaserNode && Physics.Raycast(camPos, playerCamera.transform.forward, out RaycastHit laserHit, 5.8f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (laserHit.collider != null && laserHit.collider.GetComponentInParent<PlayerFPSController>() == null &&
                    laserHit.collider.GetComponentInParent<LaserNode>() == null &&
                    (laserHit.collider.GetComponentInParent<IItemContainer>() != null ||
                     laserHit.collider.GetComponentInParent<IEnergyContainer>() != null ||
                     laserHit.collider.GetComponentInParent<StorageChest>() != null ||
                     laserHit.collider.GetComponentInParent<StorageDrawer>() != null ||
                     laserHit.collider.GetComponentInParent<DismantleableBuilding>() != null))
                {
                    _currentPlacementPos = laserHit.point + laserHit.normal * 0.005f;
                    _currentPlacementRot = Quaternion.FromToRotation(Vector3.up, laserHit.normal);
                    snappedToMachine = true;
                }
            }
            // Smart Snap for compact AE2 Bus modules against adjacent machines/chests
            else if (isSmallFlux && !isLaserNode && Physics.Raycast(camPos, playerCamera.transform.forward, out RaycastHit hit, 5.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider != null &&
                    (hit.collider.GetComponentInParent<IEnergyContainer>() != null ||
                     hit.collider.GetComponentInParent<IItemContainer>() != null ||
                     hit.collider.GetComponentInParent<IFluidContainer>() != null))
                {
                    if (hit.normal.y > 0.6f)
                        _currentPlacementPos = new Vector3(hit.point.x, hit.collider.bounds.max.y, hit.point.z);
                    else
                        _currentPlacementPos = hit.point + hit.normal * 0.28f;
                    snappedToMachine = true;
                }
            }

            float groundY;
            if (!snappedToMachine)
            {
                float dist = isSmallFlux ? 3.0f : placementDistance;
                Vector3 targetXZ = camPos + flatFwd * dist;
                groundY = PlayerFPSController.SampleTerrainSurfaceY(targetXZ.x, targetXZ.z, out bool validSurface);
                if (!validSurface)
                {
                    groundY = terrain != null
                        ? terrain.SampleHeight(targetXZ) + terrain.transform.position.y
                        : camPos.y - 1.7f;
                }

                float placedY = isWaterWheel ? Mathf.Max(groundY, waterElevation - 0.55f) : groundY;
                _currentPlacementPos = new Vector3(targetXZ.x, placedY, targetXZ.z);
            }
            else
            {
                groundY = _currentPlacementPos.y;
            }

            Vector3 halfExt = isSmallFlux
                ? new Vector3(0.24f, 0.24f, 0.24f)
                : new Vector3(0.58f, 0.50f, 0.50f);

            bool validElevation = snappedToMachine || (isWaterWheel
                ? groundY <= waterElevation + 3.0f
                : groundY >= waterElevation + 0.35f);

            bool clear = true;
            if (!snappedToMachine)
            {
                Collider[] overlaps = Physics.OverlapBox(
                    _currentPlacementPos + (isSmallFlux ? Vector3.up * 0.28f : Vector3.up * 0.60f),
                    halfExt,
                    Quaternion.Euler(0f, _yawAngle, 0f),
                    ~0,
                    QueryTriggerInteraction.Ignore);

                for (int i = 0; i < overlaps.Length; i++)
                {
                    var c = overlaps[i];
                    if (c == null || c is TerrainCollider) continue;
                    if (c.GetComponentInParent<PlayerFPSController>() != null ||
                        c.GetComponentInParent<DismantleableBuilding>() != null ||
                        c.GetComponentInParent<StorageChest>() != null ||
                        c.GetComponentInParent<UpgradeStation>() != null ||
                        c.GetComponentInParent<ElectricFurnace>() != null ||
                        c.GetComponentInParent<PowerGenerator>() != null ||
                        c.GetComponentInParent<AutoSawmill>() != null ||
                        c.GetComponentInParent<RoostSingle>() != null ||
                        c.GetComponentInParent<RoostBreeder>() != null ||
                        c.GetComponentInParent<RoostCollector>() != null ||
                        c.GetComponentInParent<OreCrusher>() != null ||
                        c.GetComponentInParent<ResourceNode>() != null)
                    {
                        clear = false;
                        break;
                    }
                }
            }

            bool canAfford = IsPlacingFromInventory
                ? (inventory != null && inventory.IsHoldingBuildingItem(out BuildableKind hk, out _) && hk == CurrentKind)
                : (inventory != null && inventory.HasResourcesIncludingAE(BuildMenuManager.GetCostsForBuildable(CurrentKind)));
            _canPlaceHere = validElevation && clear && canAfford;

            if (_activeGhost != null)
            {
                _activeGhost.transform.position = _currentPlacementPos;
                _activeGhost.transform.rotation = _currentPlacementRot;
                Material mat = _canPlaceHere ? _validMat : _invalidMat;
                if (_activeGhostRenderers != null && mat != null)
                {
                    for (int i = 0; i < _activeGhostRenderers.Length; i++)
                    {
                        var r = _activeGhostRenderers[i];
                        if (r == null) continue;
                        var mats = r.sharedMaterials;
                        for (int m = 0; m < mats.Length; m++) mats[m] = mat;
                        r.sharedMaterials = mats;
                    }
                }
            }

            if (placementHintText != null)
            {
                placementHintText.text = _canPlaceHere
                    ? "POSER : [F / Clic]  •  PIVOTER : [R]  •  ANNULER : [Échap]"
                    : (isWaterWheel
                        ? "Posez la Roue à Eau dans ou au bord de l'eau !"
                        : "Emplacement invalide (eau ou obstacle)");
                placementHintText.color = _canPlaceHere ? Color.white : new Color(1f, 0.45f, 0.40f);
            }
        }

        private bool IsPointerOverPlacementUI(Vector2 pos)
        {
            if (EventSystem.current == null) return false;
            var ped = new PointerEventData(EventSystem.current) { position = pos };
            var results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(ped, results);
            for (int i = 0; i < results.Count; i++)
            {
                var go = results[i].gameObject;
                if (go == null || go.GetComponent<TouchLookArea>() != null) continue;
                if (go.GetComponentInParent<Button>() != null || go.GetComponentInParent<VirtualJoystick>() != null)
                    return true;
            }
            return false;
        }

        private static Material CreateGhostMaterial(Color tint)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Sprites/Default");
            var m = new Material(s);
            m.color = tint;
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
            return m;
        }

        private static void SpawnBuildDust(Vector3 pos)
        {
            var go = new GameObject("BuildDustBurst");
            go.transform.position = pos + Vector3.up * 0.35f;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.4f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 3.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.16f);
            main.gravityModifier = 1.1f;
            main.startColor = new Color(0.85f, 0.72f, 0.48f, 1f);
            var em = ps.emission; em.enabled = false;
            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            GameObject c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            psr.mesh = c.GetComponent<MeshFilter>().sharedMesh;
            Destroy(c);
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            Shader u = Shader.Find("Universal Render Pipeline/Unlit");
            if (u != null) { var mat = new Material(u); mat.color = new Color(0.85f, 0.72f, 0.48f, 1f); psr.sharedMaterial = mat; }
            ps.Emit(16);
            Destroy(go, 1.0f);
        }

        private static AudioClip CreateBuildThudClip()
        {
            const int sr = 22050;
            int len = Mathf.RoundToInt(sr * 0.18f);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 22f);
                float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(135f, 55f, t / 0.18f) * t);
                float click = Mathf.Sin(2f * Mathf.PI * 520f * t) * Mathf.Exp(-t * 55f) * 0.35f;
                data[i] = (thud * 0.65f + click) * env * 0.55f;
            }
            var clip = AudioClip.Create("BuildThud", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
