using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// First-person pickaxe controller with:
    /// - Hybrid mining triggers: F key (hold = auto-swing every 0.45s), Left Mouse Click/Hold, and Mobile MINE button
    /// - Dynamic 3-phase FPS pickaxe wind-up / strike / return animation + walk bobbing
    /// - 4.5m resource raycast, diegetic target HP HUD, cubic hit particles & procedural Web Audio
    /// - Spawns 2-3 parabolic floating ResourceDrops on node destruction + crystalline pickup chime & floating toast.
    /// </summary>
    public class PlayerMining : MonoBehaviour
    {
        [Header("Core References")]
        public Camera playerCamera;
        public CharacterController characterController;
        public InventorySystem inventory;
        public Transform pickaxeRoot;
        public TouchButtonHold mineButton;
        public BuildPlacementController placementController;
        public ChestUIManager chestUIManager;
        public UpgradeStationUIManager upgradeStationUIManager;
        public MachineUIManager machineUIManager;

        [Header("FPS Held Upgrade Card Viewmodels")]
        public Transform heldCardPivot;
        public GameObject cardCopperVisual;
        public GameObject cardIronVisual;
        public GameObject cardDiamondVisual;
        [SerializeField] private Vector3 cardRestLocalPos = new Vector3(0.36f, -0.30f, 0.52f);
        [SerializeField] private Vector3 cardRestLocalEuler = new Vector3(8f, -20f, 5f);

        [Header("3D Drop Prefabs (Spawned on Destruction)")]
        public GameObject dropWoodPrefab;
        public GameObject dropStonePrefab;
        public GameObject dropCoalPrefab;
        public GameObject dropCopperPrefab;
        public GameObject dropIronPrefab;
        public GameObject dropRawCopperPrefab;
        public GameObject dropRawIronPrefab;
        public GameObject dropDiamondPrefab;
        public GameObject dropSandPrefab;
        public GameObject dropGravelPrefab;
        public GameObject dropRawTungstenPrefab;

        [Header("Diegetic Target HUD")]
        public GameObject targetHudRoot;
        public Text targetNameText;
        public Image targetHealthFill;
        public Image crosshairImage;
        public Button interactOpenButton;
        public MobileTouchHUD mobileTouchHUD;

        [Header("Floating Notification")]
        public Text floatingToastText;
        public RectTransform floatingToastRect;

        [Header("Tuning")]
        [SerializeField] private float mineRange = 5.5f;
        [SerializeField] private float sphereCastRadius = 0.35f;
        [SerializeField] private float coneFallbackRange = 4.5f;
        [SerializeField] private float coneFallbackHalfAngle = 25f;
        [SerializeField] private LayerMask mineableLayers = ~0;
        [SerializeField] private float swingDuration = 0.44f;   // 0.10s windup + 0.14s strike + 0.20s return
        [SerializeField] private float swingCooldown = 0.45f;   // Auto-chain interval when holding F or MINE
        [SerializeField] private Vector3 restLocalPos = new Vector3(0.44f, -0.46f, 0.56f);
        [SerializeField] private Vector3 restLocalEuler = new Vector3(18f, -28f, 8f);

        private readonly RaycastHit[] _sphereHits = new RaycastHit[24];
        private readonly Collider[] _overlapCols = new Collider[32];
        private readonly List<RaycastResult> _uiRaycastResults = new List<RaycastResult>(12);
        private Vector3 _resolvedHitPoint;
        private Vector3 _resolvedHitNormal;

        private AudioSource _audioSource;
        private AudioClip _woodHitClip;
        private AudioClip _stoneHitClip;
        private AudioClip _oreHitClip;
        private AudioClip _breakClip;
        private AudioClip _pickupChimeClip;

        private ParticleSystem _hitParticles;
        private ParticleSystemRenderer _hitParticleRenderer;
        private Material _particleMat;

        public ResourceNode CurrentTarget => _currentTarget;
        public DismantleableBuilding CurrentDismantle => _currentDismantle;
        public StorageChest CurrentChest => _currentChest;
        public UpgradeStation CurrentStation => _currentStation;
        public ElectricFurnace CurrentFurnace => _currentFurnace;
        public PowerGenerator CurrentGenerator => _currentGenerator;
        public OreCrusher CurrentCrusher => _currentCrusher;
        public AutoSawmill CurrentSawmill => _currentSawmill;
        public RoostSingle CurrentRoostSingle => _currentRoostSingle;
        public RoostBreeder CurrentRoostBreeder => _currentRoostBreeder;
        public RoostCollector CurrentRoostCollector => _currentRoostCollector;
        public CoalFurnace CurrentCoalFurnace => _currentCoalFurnace;
        public WoodCutter CurrentWoodCutter => _currentWoodCutter;
        public StoneCutter CurrentStoneCutter => _currentStoneCutter;
        public ChickenIncubator CurrentChickenIncubator => _currentChickenIncubator;
        public ChickenBreederBlock CurrentChickenBreeder => _currentChickenBreeder;

        [Header("Held 3D Cel-Shaded Chicken Visuals (Optional)")]
        public Transform heldChickenPivot;
        public GameObject[] heldChickenVisuals;

        [Header("Held 3D LaserWrench FPS Viewmodel")]
        public Transform heldLaserWrenchVisual;
        public Renderer wrenchIndicatorRenderer;

        public static bool IsWrenchConsumingDigitKeys { get; private set; }
        public const float DRAWER_HOLD_THRESHOLD = 0.35f;
        public LaserNode CurrentLaserNode => _currentLaserNode;
        public LaserNode SelectedLaserNodeA => _selectedLaserNodeA;
        public StorageDrawer CurrentDrawer => _currentDrawer;

        private LaserNode _currentLaserNode;
        private LaserNode _selectedLaserNodeA;
        private LaserNodeMode _wrenchIndicatorMode = LaserNodeMode.Extract;
        private LaserWrenchHUD _laserWrenchHUD;
        private Vector2 _wrenchRightDownPos;
        private bool _wrenchRightTracking;
        private TouchButtonHold _interactHoldBtn;
        private TouchButtonHold _drawerTakeHoldBtn;
        private bool _drawerDepositPressing;
        private float _drawerDepositHoldTimer;
        private bool _drawerDepositHoldFired;
        private float _suppressInteractClickUntil;
        private bool _drawerTakePressing;
        private float _drawerTakeHoldTimer;
        private bool _drawerTakeHoldFired;
        private Vector2 _drawerRightDownPos;
        private bool _drawerRightTracking;
        private MaterialPropertyBlock _toolMpb;
        private static readonly int ToolBaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ToolEmissionColorId = Shader.PropertyToID("_EmissionColor");

        private ResourceNode _currentTarget;
        private StorageChest _currentChest;
        private UpgradeStation _currentStation;
        private ElectricFurnace _currentFurnace;
        private PowerGenerator _currentGenerator;
        private OreCrusher _currentCrusher;
        private AutoSawmill _currentSawmill;
        private RoostSingle _currentRoostSingle;
        private RoostBreeder _currentRoostBreeder;
        private RoostCollector _currentRoostCollector;
        private AEController _currentAEController;
        private AEDriveBay _currentAEDriveBay;
        private AETerminal _currentAETerminal;
        private AEImportBus _currentAEImportBus;
        private AEExportBus _currentAEExportBus;
        private AEInterfaceCraft _currentAEInterface;
        private CoalFurnace _currentCoalFurnace;
        private WoodCutter _currentWoodCutter;
        private StoneCutter _currentStoneCutter;
        private ChickenIncubator _currentChickenIncubator;
        private ChickenBreederBlock _currentChickenBreeder;
        private StorageDrawer _currentDrawer;
        private CardAssembler _currentCardAssembler;
        private SmeltingFactory _currentSmeltingFactory;
        private WaterPump _currentWaterPump;
        private ModularBuildingPiece _currentModularDoor;
        private DismantleableBuilding _currentDismantle;
        private RaycastHit _currentHit;
        private bool _hasValidHit;

        private float _swingTimer;
        private float _cooldownTimer;
        private float _bobPhase;
        private float _toastTimer;
        private float _fullNotifyCooldown;
        private Vector2 _toastBasePos;

        private void Awake()
        {
            if (characterController == null) characterController = GetComponent<CharacterController>();
            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();

            // Keep PlayerFPS on Ignore Raycast layer (2) so CharacterController never intercepts mining casts
            if (gameObject.layer == 0) gameObject.layer = 2;

            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.55f;

            GenerateProceduralAudioClips();
            CreatePooledCubicParticles();

            if (floatingToastRect != null) _toastBasePos = floatingToastRect.anchoredPosition;
            if (floatingToastText != null) floatingToastText.gameObject.SetActive(false);
            if (targetHudRoot != null) targetHudRoot.SetActive(false);
        }

        private void Start()
        {
            if (inventory != null)
            {
                inventory.OnSelectedSlotChanged += HandleSlotChanged;
                inventory.OnInventoryChanged += RefreshHeldItemVisual;
                HandleSlotChanged(inventory.SelectedSlotIndex);
            }
            if (mobileTouchHUD == null) mobileTouchHUD = FindAnyObjectByType<MobileTouchHUD>();
            if (interactOpenButton == null && mobileTouchHUD != null)
                interactOpenButton = mobileTouchHUD.interactButton;
            if (interactOpenButton != null)
                _interactHoldBtn = interactOpenButton.GetComponent<TouchButtonHold>() ?? interactOpenButton.gameObject.AddComponent<TouchButtonHold>();
            if (mobileTouchHUD != null)
                _drawerTakeHoldBtn = mobileTouchHUD.drawerTakeHoldButton;
            _toolMpb = new MaterialPropertyBlock();
            _laserWrenchHUD = LaserWrenchHUD.EnsureOnSafeArea(this);
            UpdateWrenchIndicatorVisual();

            if (interactOpenButton != null)
            {
                interactOpenButton.onClick.RemoveAllListeners();
                interactOpenButton.onClick.AddListener(HandleInteractButtonClick);
            }

            if (pickaxeRoot != null)
            {
                pickaxeRoot.localPosition = restLocalPos;
                pickaxeRoot.localRotation = Quaternion.Euler(restLocalEuler);
            }
            if (heldCardPivot != null)
            {
                heldCardPivot.localPosition = cardRestLocalPos;
                heldCardPivot.localRotation = Quaternion.Euler(cardRestLocalEuler);
            }
        }

        private void OnDestroy()
        {
            IsWrenchConsumingDigitKeys = false;
            if (inventory != null)
            {
                inventory.OnSelectedSlotChanged -= HandleSlotChanged;
                inventory.OnInventoryChanged -= RefreshHeldItemVisual;
            }
        }

        private void HandleSlotChanged(int slotIdx)
        {
            RefreshHeldItemVisual();
        }

        public bool IsHoldingLaserWrench()
        {
            return inventory != null && !inventory.IsPickaxeEquipped &&
                   inventory.TryGetHeldItem(out ResourceType held) && held == ResourceType.LaserWrench;
        }

        public bool IsHoldingBuildWrench()
        {
            return inventory != null && !inventory.IsPickaxeEquipped &&
                   inventory.TryGetHeldItem(out ResourceType held) && held == ResourceType.BuildWrench;
        }

        public void RefreshHeldItemVisual()
        {
            ResourceType cardType = ResourceType.Wood;
            bool holdingCard = inventory != null && inventory.IsHoldingUpgradeCard(out cardType);
            ResourceType heldItem = ResourceType.Wood;
            bool hasHeld = inventory != null && !inventory.IsPickaxeEquipped && inventory.TryGetHeldItem(out heldItem);
            bool holdingWrench = !holdingCard && hasHeld && heldItem == ResourceType.LaserWrench;
            bool holdingBuildWrench = !holdingCard && hasHeld && heldItem == ResourceType.BuildWrench;
            bool holdingChicken = !holdingCard && !holdingWrench && !holdingBuildWrench && hasHeld && ResourceNode.IsChicken(heldItem);
            bool showPickaxe = !holdingCard && !holdingChicken && !holdingWrench && !holdingBuildWrench && (inventory == null || inventory.IsPickaxeEquipped);

            if (pickaxeRoot != null)
                pickaxeRoot.gameObject.SetActive(showPickaxe);

            if (heldLaserWrenchVisual != null)
                heldLaserWrenchVisual.gameObject.SetActive(holdingWrench);

            if (!holdingWrench && _selectedLaserNodeA != null)
            {
                _selectedLaserNodeA.SetSelectedAsPointA(false);
                _selectedLaserNodeA = null;
            }
            if (holdingWrench) UpdateWrenchIndicatorVisual();

            if (heldCardPivot != null)
                heldCardPivot.gameObject.SetActive(holdingCard);

            if (cardCopperVisual != null)
                cardCopperVisual.SetActive(holdingCard && cardType == ResourceType.CardCopper);
            if (cardIronVisual != null)
                cardIronVisual.SetActive(holdingCard && cardType == ResourceType.CardIron);
            if (cardDiamondVisual != null)
                cardDiamondVisual.SetActive(holdingCard && cardType == ResourceType.CardDiamond);

            if (heldChickenPivot != null)
                heldChickenPivot.gameObject.SetActive(holdingChicken);

            if (heldChickenVisuals != null)
            {
                int activeIdx = holdingChicken ? RoostSingle.GetChickenModelIndex(heldItem) : -1;
                for (int i = 0; i < heldChickenVisuals.Length; i++)
                {
                    if (heldChickenVisuals[i] != null)
                        heldChickenVisuals[i].SetActive(i == activeIdx);
                }
            }
        }

        private void Update()
        {
            if (_cooldownTimer > 0f) _cooldownTimer -= Time.deltaTime;
            if (_fullNotifyCooldown > 0f) _fullNotifyCooldown -= Time.deltaTime;

            bool placing = placementController != null && placementController.IsPlacing;
            if (SkillTreeManager.IsAnyMenuOpen || placing)
            {
                IsWrenchConsumingDigitKeys = false;
                ResetDrawerHoldStates();
                if (targetHudRoot != null && targetHudRoot.activeSelf) targetHudRoot.SetActive(false);
                if (mobileTouchHUD != null)
                {
                    mobileTouchHUD.SetInteractTargetState(false, "INTERAGIR", new Color(0.22f, 0.92f, 1f, 1f));
                    mobileTouchHUD.SetDrawerTakeVisible(false);
                }
                if (_laserWrenchHUD != null)
                    _laserWrenchHUD.UpdateState(false, null, _selectedLaserNodeA);
                UpdateToastAnimation();
                return;
            }

            UpdateTargetDetection();
            bool holdingWrench = IsHoldingLaserWrench();
            IsWrenchConsumingDigitKeys = holdingWrench && _currentLaserNode != null;
            if (_laserWrenchHUD != null)
                _laserWrenchHUD.UpdateState(holdingWrench, _currentLaserNode, _selectedLaserNodeA);
            HandleMineInput();
            UpdatePickaxeMotion();
            UpdateToastAnimation();
        }

        public void UpdateTargetDetection()
        {
            _currentTarget = null;
            ClearInteractiveTargets();
            _hasValidHit = false;

            if (playerCamera != null)
            {
                Vector3 camPos = playerCamera.transform.position;
                Vector3 camFwd = playerCamera.transform.forward;
                Ray ray = new Ray(camPos, camFwd);

                // 0. Check for interactive buildings & LaserNodes within 5.0m first
                int interactHits = Physics.SphereCastNonAlloc(
                    ray, sphereCastRadius, _sphereHits, 5.0f, mineableLayers, QueryTriggerInteraction.Collide);
                float bestInteractDist = float.MaxValue;
                bool foundLaserNode = false;
                for (int i = 0; i < interactHits; i++)
                {
                    Collider col = _sphereHits[i].collider;
                    if (col == null || col.transform.IsChildOf(transform)) continue;
                    float d = _sphereHits[i].distance;

                    LaserNode laserNode = col.GetComponentInParent<LaserNode>() ?? col.GetComponentInChildren<LaserNode>();
                    if (laserNode != null)
                    {
                        if (!foundLaserNode || d < bestInteractDist)
                        {
                            foundLaserNode = true;
                            bestInteractDist = d;
                            ClearInteractiveTargets();
                            _currentLaserNode = laserNode;
                        }
                        continue;
                    }
                    if (foundLaserNode || d >= bestInteractDist) continue;

                    StorageChest chest = col.GetComponentInParent<StorageChest>() ?? col.GetComponentInChildren<StorageChest>();
                    if (chest != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentChest = chest;
                        continue;
                    }
                    UpgradeStation station = col.GetComponentInParent<UpgradeStation>() ?? col.GetComponentInChildren<UpgradeStation>();
                    if (station != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentStation = station;
                        continue;
                    }
                    ElectricFurnace furnace = col.GetComponentInParent<ElectricFurnace>() ?? col.GetComponentInChildren<ElectricFurnace>();
                    if (furnace != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentFurnace = furnace;
                        continue;
                    }
                    PowerGenerator gen = col.GetComponentInParent<PowerGenerator>() ?? col.GetComponentInChildren<PowerGenerator>();
                    if (gen != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentGenerator = gen;
                        continue;
                    }
                    OreCrusher crusher = col.GetComponentInParent<OreCrusher>() ?? col.GetComponentInChildren<OreCrusher>();
                    if (crusher != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentCrusher = crusher;
                        continue;
                    }
                    AutoSawmill sawmill = col.GetComponentInParent<AutoSawmill>() ?? col.GetComponentInChildren<AutoSawmill>();
                    if (sawmill != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentSawmill = sawmill;
                        continue;
                    }
                    RoostSingle roost = col.GetComponentInParent<RoostSingle>() ?? col.GetComponentInChildren<RoostSingle>();
                    if (roost != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentRoostSingle = roost;
                        continue;
                    }
                    RoostBreeder breeder = col.GetComponentInParent<RoostBreeder>() ?? col.GetComponentInChildren<RoostBreeder>();
                    if (breeder != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentRoostBreeder = breeder;
                        continue;
                    }
                    RoostCollector collector = col.GetComponentInParent<RoostCollector>() ?? col.GetComponentInChildren<RoostCollector>();
                    if (collector != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentRoostCollector = collector;
                        continue;
                    }
                    AEDriveBay bay = col.GetComponentInParent<AEDriveBay>() ?? col.GetComponentInChildren<AEDriveBay>();
                    if (bay != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentAEDriveBay = bay; RecordDismantleHit(bay.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    AETerminal term = col.GetComponentInParent<AETerminal>() ?? col.GetComponentInChildren<AETerminal>();
                    if (term != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentAETerminal = term; RecordDismantleHit(term.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    AEController aec = col.GetComponentInParent<AEController>() ?? col.GetComponentInChildren<AEController>();
                    if (aec != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentAEController = aec; RecordDismantleHit(aec.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    AEExportBus eb = col.GetComponentInParent<AEExportBus>() ?? col.GetComponentInChildren<AEExportBus>();
                    if (eb != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentAEExportBus = eb; RecordDismantleHit(eb.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    AEImportBus ib = col.GetComponentInParent<AEImportBus>() ?? col.GetComponentInChildren<AEImportBus>();
                    if (ib != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentAEImportBus = ib; RecordDismantleHit(ib.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    AEInterfaceCraft ifc = col.GetComponentInParent<AEInterfaceCraft>() ?? col.GetComponentInChildren<AEInterfaceCraft>();
                    if (ifc != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentAEInterface = ifc; RecordDismantleHit(ifc.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    CoalFurnace cf = col.GetComponentInParent<CoalFurnace>() ?? col.GetComponentInChildren<CoalFurnace>();
                    if (cf != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentCoalFurnace = cf; RecordDismantleHit(cf.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    WoodCutter wc = col.GetComponentInParent<WoodCutter>() ?? col.GetComponentInChildren<WoodCutter>();
                    if (wc != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentWoodCutter = wc; RecordDismantleHit(wc.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    StoneCutter sc = col.GetComponentInParent<StoneCutter>() ?? col.GetComponentInChildren<StoneCutter>();
                    if (sc != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentStoneCutter = sc; RecordDismantleHit(sc.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    ChickenIncubator ci = col.GetComponentInParent<ChickenIncubator>() ?? col.GetComponentInChildren<ChickenIncubator>();
                    if (ci != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentChickenIncubator = ci; RecordDismantleHit(ci.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    ChickenBreederBlock cb = col.GetComponentInParent<ChickenBreederBlock>() ?? col.GetComponentInChildren<ChickenBreederBlock>();
                    if (cb != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentChickenBreeder = cb; RecordDismantleHit(cb.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    StorageDrawer dr = col.GetComponentInParent<StorageDrawer>() ?? col.GetComponentInChildren<StorageDrawer>();
                    if (dr != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentDrawer = dr; RecordDismantleHit(dr.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    CardAssembler ca = col.GetComponentInParent<CardAssembler>() ?? col.GetComponentInChildren<CardAssembler>();
                    if (ca != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentCardAssembler = ca; RecordDismantleHit(ca.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    SmeltingFactory sf = col.GetComponentInParent<SmeltingFactory>() ?? col.GetComponentInChildren<SmeltingFactory>();
                    if (sf != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentSmeltingFactory = sf; RecordDismantleHit(sf.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    WaterPump wp = col.GetComponentInParent<WaterPump>() ?? col.GetComponentInChildren<WaterPump>();
                    if (wp != null) { bestInteractDist = d; ClearInteractiveTargets(); _currentWaterPump = wp; RecordDismantleHit(wp.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    ModularBuildingPiece mp = col.GetComponentInParent<ModularBuildingPiece>() ?? col.GetComponentInChildren<ModularBuildingPiece>();
                    if (mp != null && mp.IsDoor) { bestInteractDist = d; ClearInteractiveTargets(); _currentModularDoor = mp; RecordDismantleHit(mp.gameObject, _sphereHits[i], col, camPos, camFwd); continue; }
                    DismantleableBuilding db = col.GetComponentInParent<DismantleableBuilding>() ?? col.GetComponentInChildren<DismantleableBuilding>();
                    if (db != null && !db.IsDismantled) { bestInteractDist = d; ClearInteractiveTargets(); _currentDismantle = db; _resolvedHitPoint = d > 0.001f ? _sphereHits[i].point : col.ClosestPoint(camPos); _resolvedHitNormal = d > 0.001f ? _sphereHits[i].normal : -camFwd; _hasValidHit = true; }
                }

                // Resolve DismantleableBuilding & hit point for any matched interactive building
                if (HasAnyInteractiveTarget && _currentDismantle == null)
                {
                    GameObject matchedGo = GetCurrentInteractiveGameObject();
                    if (matchedGo != null)
                    {
                        _currentDismantle = DismantleableBuilding.EnsureOn(matchedGo);
                        Collider c = matchedGo.GetComponentInChildren<Collider>();
                        _resolvedHitPoint = c != null ? c.ClosestPoint(camPos) : matchedGo.transform.position + Vector3.up * 0.5f;
                        _resolvedHitNormal = -camFwd;
                        _hasValidHit = true;
                    }
                }

                // 1. Primary generous SphereCast (radius 0.35m, range 5.5m, QueryTriggerInteraction.Collide)
                if (!HasAnyInteractiveTarget)
                {
                    int hitCount = Physics.SphereCastNonAlloc(
                        ray, sphereCastRadius, _sphereHits, mineRange, mineableLayers, QueryTriggerInteraction.Collide);

                    float bestDist = float.MaxValue;
                    for (int i = 0; i < hitCount; i++)
                    {
                        Collider col = _sphereHits[i].collider;
                        if (col == null || col.transform.IsChildOf(transform)) continue;

                        ResourceNode node = col.GetComponentInParent<ResourceNode>() ?? col.GetComponentInChildren<ResourceNode>();
                        if (node == null || node.IsDepleted) continue;

                        float d = _sphereHits[i].distance;
                        if (d < bestDist)
                        {
                            bestDist = d;
                            _currentTarget = node;
                            _currentHit = _sphereHits[i];
                            _resolvedHitPoint = d > 0.001f ? _sphereHits[i].point : col.ClosestPoint(camPos);
                            _resolvedHitNormal = d > 0.001f ? _sphereHits[i].normal : -camFwd;
                            _hasValidHit = true;
                        }
                    }

                    // 2. Precision center Raycast fallback
                    if (!_hasValidHit)
                    {
                        int rayCount = Physics.RaycastNonAlloc(ray, _sphereHits, mineRange, mineableLayers, QueryTriggerInteraction.Collide);
                        bestDist = float.MaxValue;
                        for (int i = 0; i < rayCount; i++)
                        {
                            Collider col = _sphereHits[i].collider;
                            if (col == null || col.transform.IsChildOf(transform)) continue;

                            ResourceNode node = col.GetComponentInParent<ResourceNode>() ?? col.GetComponentInChildren<ResourceNode>();
                            if (node == null || node.IsDepleted) continue;

                            if (_sphereHits[i].distance < bestDist)
                            {
                                bestDist = _sphereHits[i].distance;
                                _currentTarget = node;
                                _currentHit = _sphereHits[i];
                                _resolvedHitPoint = _sphereHits[i].point;
                                _resolvedHitNormal = _sphereHits[i].normal;
                                _hasValidHit = true;
                            }
                        }
                    }

                    // 3. Automatic Cone Fallback (OverlapSphere within 4.5m surface distance + 25 deg cone)
                    if (!_hasValidHit)
                    {
                        float cosMaxAngle = Mathf.Cos(coneFallbackHalfAngle * Mathf.Deg2Rad);
                        int ovCount = Physics.OverlapSphereNonAlloc(
                            camPos, coneFallbackRange + 2.0f, _overlapCols, mineableLayers, QueryTriggerInteraction.Collide);

                        float bestScore = float.MaxValue;
                        for (int i = 0; i < ovCount; i++)
                        {
                            Collider col = _overlapCols[i];
                            if (col == null || col.transform.IsChildOf(transform)) continue;

                            ResourceNode node = col.GetComponentInParent<ResourceNode>() ?? col.GetComponentInChildren<ResourceNode>();
                            if (node == null || node.IsDepleted) continue;

                            Vector3 closest = col.ClosestPoint(camPos);
                            Vector3 toSurface = closest - camPos;
                            float surfDist = toSurface.magnitude;
                            if (surfDist > coneFallbackRange) continue;

                            Vector3 dirToSurface = surfDist > 0.001f ? (toSurface / surfDist) : camFwd;
                            Vector3 eyeCenter = new Vector3(col.bounds.center.x, Mathf.Clamp(camPos.y, col.bounds.min.y, col.bounds.max.y), col.bounds.center.z);
                            Vector3 toCenter = (eyeCenter - camPos).normalized;

                            float bestDot = Mathf.Max(Vector3.Dot(camFwd, dirToSurface), Vector3.Dot(camFwd, toCenter));
                            if (bestDot >= cosMaxAngle && surfDist < bestScore)
                            {
                                bestScore = surfDist;
                                _currentTarget = node;
                                _resolvedHitPoint = closest;
                                _resolvedHitNormal = -dirToSurface;
                                _hasValidHit = true;
                            }
                        }
                    }
                }
            }

            bool holdingDismantleTool = inventory == null || inventory.CanDismantleWithCurrentTool();
            if (mobileTouchHUD != null)
            {
                if (TryGetInteractiveTargetInfo(out string actionLabel, out Color accentColor))
                    mobileTouchHUD.SetInteractTargetState(true, actionLabel, accentColor);
                else
                    mobileTouchHUD.SetInteractTargetState(false, "INTERAGIR", new Color(0.22f, 0.92f, 1f, 1f));

                bool showDrawerTake = _currentDrawer != null && _currentDrawer.StoredCount > 0;
                string drawerItemShort = showDrawerTake
                    ? ResourceNode.GetMaterialDisplayName(_currentDrawer.LockedItemType)
                    : null;
                mobileTouchHUD.SetDrawerTakeVisible(showDrawerTake, drawerItemShort);
            }
            else if (interactOpenButton != null)
            {
                bool showOpenBtn = HasAnyInteractiveTarget;
                if (interactOpenButton.gameObject.activeSelf != showOpenBtn)
                    interactOpenButton.gameObject.SetActive(showOpenBtn);
            }

            if (targetHudRoot != null)
            {
                bool show = _currentLaserNode != null || HasAnyInteractiveTarget || _currentDismantle != null || _currentTarget != null;
                if (targetHudRoot.activeSelf != show) targetHudRoot.SetActive(show);
                if (show)
                {
                    if (_currentLaserNode != null && IsHoldingLaserWrench())
                    {
                        if (targetNameText != null) targetNameText.text = _currentLaserNode.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = 1.0f;
                    }
                    else if (_currentDismantle != null && !_currentDismantle.IsDismantled && holdingDismantleTool)
                    {
                        if (targetNameText != null)
                            targetNameText.text = $"{_currentDismantle.DisplayName}  {_currentDismantle.currentHealth}/{_currentDismantle.maxHealth}  [MINE: Démonter • E: Ouvrir]";
                        if (targetHealthFill != null)
                            targetHealthFill.fillAmount = (float)_currentDismantle.currentHealth / Mathf.Max(1, _currentDismantle.maxHealth);
                    }
                    else if (_currentFurnace != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentFurnace.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentFurnace.EnergyStored / Mathf.Max(1f, _currentFurnace.EnergyCapacity);
                    }
                    else if (_currentGenerator != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentGenerator.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentGenerator.EnergyStored / Mathf.Max(1f, _currentGenerator.EnergyCapacity);
                    }
                    else if (_currentCrusher != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentCrusher.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentCrusher.EnergyStored / Mathf.Max(1f, _currentCrusher.EnergyCapacity);
                    }
                    else if (_currentSawmill != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentSawmill.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentSawmill.EnergyStored / Mathf.Max(1f, _currentSawmill.EnergyCapacity);
                    }
                    else if (_currentRoostSingle != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentRoostSingle.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentRoostSingle.HasChicken ? _currentRoostSingle.LayProgressNormalized : 0f;
                    }
                    else if (_currentRoostBreeder != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentRoostBreeder.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentRoostBreeder.EnergyStored / Mathf.Max(1f, _currentRoostBreeder.EnergyCapacity);
                    }
                    else if (_currentRoostCollector != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentRoostCollector.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentRoostCollector.EnergyStored / Mathf.Max(1f, _currentRoostCollector.EnergyCapacity);
                    }
                    else if (_currentAEDriveBay != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentAEDriveBay.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = 1f;
                    }
                    else if (_currentAETerminal != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentAETerminal.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentAETerminal.IsPowered ? 1f : 0f;
                    }
                    else if (_currentAEController != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentAEController.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentAEController.EnergyStored / Mathf.Max(1f, _currentAEController.EnergyCapacity);
                    }
                    else if (_currentAEExportBus != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentAEExportBus.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = 1f;
                    }
                    else if (_currentAEImportBus != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentAEImportBus.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = 1f;
                    }
                    else if (_currentAEInterface != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentAEInterface.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = 1f;
                    }
                    else if (_currentCoalFurnace != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentCoalFurnace.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentCoalFurnace.IsBurning ? _currentCoalFurnace.BurnNormalized : 0f;
                    }
                    else if (_currentChickenIncubator != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentChickenIncubator.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = 1f;
                    }
                    else if (_currentChickenBreeder != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentChickenBreeder.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentChickenBreeder.BreedProgressNormalized;
                    }
                    else if (_currentDrawer != null)
                    {
                        if (targetNameText != null)
                        {
                            string basePrompt = _currentDrawer.GetInteractionPrompt();
                            if (IsHoldingDepositableForDrawer(out _))
                                targetNameText.text = $"{basePrompt} • [E/Tap: +1 | Maintenir: Tout | Q: Prendre]";
                            else if (IsHoldingEmptyHandOrWrench())
                                targetNameText.text = $"{basePrompt} • [E/Tap: Configurer | Q: Prendre]";
                            else
                                targetNameText.text = $"{basePrompt} • [Main vide/Clé: Config | Q: Prendre]";
                        }
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentDrawer.FillNormalized;
                    }
                    else if (_currentCardAssembler != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentCardAssembler.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentCardAssembler.CraftProgressNormalized;
                    }
                    else if (_currentSmeltingFactory != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentSmeltingFactory.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = (float)_currentSmeltingFactory.ActiveSlotCount / SmeltingFactory.MAX_COLUMNS;
                    }
                    else if (_currentWaterPump != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentWaterPump.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentWaterPump.PumpProgressNormalized;
                    }
                    else if (_currentModularDoor != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentModularDoor.GetDoorInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentModularDoor.IsDoorOpen ? 1f : 0.35f;
                    }
                    else if (_currentWoodCutter != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentWoodCutter.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentWoodCutter.CraftProgressNormalized;
                    }
                    else if (_currentStoneCutter != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentStoneCutter.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentStoneCutter.EnergyStored / Mathf.Max(1f, _currentStoneCutter.EnergyCapacity);
                    }
                    else if (_currentStation != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentStation.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = 1.0f;
                    }
                    else if (_currentChest != null)
                    {
                        ResourceType cardType = ResourceType.Wood;
                        bool holdingCard = inventory != null && inventory.IsHoldingUpgradeCard(out cardType);
                        if (targetNameText != null) targetNameText.text = _currentChest.GetInteractionPrompt(holdingCard, cardType);
                        if (targetHealthFill != null) targetHealthFill.fillAmount = 1.0f;
                    }
                    else if (_currentTarget != null)
                    {
                        if (targetNameText != null)
                            targetNameText.text = $"{_currentTarget.displayName}  {_currentTarget.currentHealth}/{_currentTarget.maxHealth}";
                        if (targetHealthFill != null)
                            targetHealthFill.fillAmount = (float)_currentTarget.currentHealth / Mathf.Max(1, _currentTarget.maxHealth);
                    }
                }
            }

            if (crosshairImage != null)
            {
                crosshairImage.color = HasAnyInteractiveTarget
                    ? new Color(0.28f, 0.94f, 1.00f, 1.0f)
                    : (_currentTarget != null
                        ? new Color(1.00f, 0.88f, 0.25f, 1.0f)
                        : new Color(1.00f, 1.00f, 1.00f, 0.85f));
            }
        }

        public bool TryGetInteractiveTargetInfo(out string shortLabel, out Color accentColor)
        {
            Color cyan = new Color(0.22f, 0.94f, 1.00f, 1f);
            Color gold = new Color(1.00f, 0.84f, 0.24f, 1f);
            Color warm = new Color(1.00f, 0.58f, 0.20f, 1f);
            Color emerald = new Color(0.26f, 0.96f, 0.62f, 1f);
            Color pink = new Color(1.00f, 0.48f, 0.78f, 1f);

            if (_currentChest != null)
            {
                bool holdingCard = inventory != null && inventory.IsHoldingUpgradeCard(out _);
                shortLabel = holdingCard ? "AMÉLIORER\nCOFFRE" : "OUVRIR\nCOFFRE";
                accentColor = holdingCard ? gold : cyan;
                return true;
            }
            if (_currentCoalFurnace != null)    { shortLabel = "OUVRIR\nFOUR"; accentColor = warm; return true; }
            if (_currentFurnace != null)        { shortLabel = "FOUR\nÉNERGIE"; accentColor = cyan; return true; }
            if (_currentCrusher != null)        { shortLabel = "OUVRIR\nBROYEUR"; accentColor = cyan; return true; }
            if (_currentWoodCutter != null)     { shortLabel = "TAILLEUSE\nBOIS"; accentColor = gold; return true; }
            if (_currentStoneCutter != null)    { shortLabel = "TAILLEUSE\nPIERRE"; accentColor = cyan; return true; }
            if (_currentStation != null)        { shortLabel = "STATION\nAMÉLIO."; accentColor = cyan; return true; }
            if (_currentSawmill != null)        { shortLabel = "SCIE\nAUTO"; accentColor = gold; return true; }
            if (_currentRoostSingle != null)       { shortLabel = "OUVRIR\nPOULAILLER"; accentColor = gold; return true; }
            if (_currentRoostBreeder != null)      { shortLabel = "OUVRIR\nÉLEVEUR"; accentColor = pink; return true; }
            if (_currentChickenIncubator != null)  { shortLabel = "OUVRIR\nCOUVEUSE"; accentColor = gold; return true; }
            if (_currentChickenBreeder != null)    { shortLabel = "OUVRIR\nNID"; accentColor = pink; return true; }
            if (_currentDrawer != null)
            {
                if (IsHoldingDepositableForDrawer(out _))
                {
                    shortLabel = "DÉPOSER\n(MAINT. TOUT)";
                    accentColor = emerald;
                }
                else if (IsHoldingEmptyHandOrWrench())
                {
                    shortLabel = _currentDrawer.isFramed ? "CONFIG\nENCADRÉ" : "CONFIG\nDRAWER";
                    accentColor = cyan;
                }
                else
                {
                    shortLabel = "DRAWER\n(MAIN VIDE)";
                    accentColor = gold;
                }
                return true;
            }
            if (_currentCardAssembler != null)     { shortLabel = "ASSEMBLEUR\nCARTES"; accentColor = cyan; return true; }
            if (_currentSmeltingFactory != null)   { shortLabel = "FONDERIE\n5 SLOTS"; accentColor = warm; return true; }
            if (_currentWaterPump != null)         { shortLabel = "POMPE\nÀ EAU"; accentColor = cyan; return true; }
            if (_currentModularDoor != null)       { shortLabel = _currentModularDoor.IsDoorOpen ? "FERMER\nPORTE" : "OUVRIR\nPORTE"; accentColor = gold; return true; }
            if (_currentRoostCollector != null) { shortLabel = "COLLECTEUR"; accentColor = gold; return true; }
            if (_currentGenerator != null)      { shortLabel = "GÉNÉRATEUR"; accentColor = gold; return true; }
            if (_currentAEController != null)   { shortLabel = "CONTRÔLEUR\nAE2"; accentColor = cyan; return true; }
            if (_currentAEDriveBay != null)     { shortLabel = "BAIE\nDISQUES"; accentColor = cyan; return true; }
            if (_currentAETerminal != null)     { shortLabel = "TERMINAL\nAE2"; accentColor = cyan; return true; }
            if (_currentAEImportBus != null)    { shortLabel = "BUS\nIMPORT"; accentColor = warm; return true; }
            if (_currentAEExportBus != null)    { shortLabel = "BUS\nEXPORT"; accentColor = cyan; return true; }
            if (_currentAEInterface != null)    { shortLabel = "INTERFACE\nAE2"; accentColor = emerald; return true; }

            shortLabel = "INTERAGIR";
            accentColor = cyan;
            return false;
        }

        private bool HasAnyInteractiveTarget =>
            _currentChest != null || _currentStation != null || _currentFurnace != null ||
            _currentGenerator != null || _currentCrusher != null || _currentSawmill != null ||
            _currentRoostSingle != null || _currentRoostBreeder != null || _currentRoostCollector != null ||
            _currentAEDriveBay != null || _currentAETerminal != null || _currentAEController != null ||
            _currentAEExportBus != null || _currentAEImportBus != null || _currentAEInterface != null ||
            _currentCoalFurnace != null || _currentWoodCutter != null || _currentStoneCutter != null ||
            _currentChickenIncubator != null || _currentChickenBreeder != null || _currentDrawer != null ||
            _currentCardAssembler != null || _currentSmeltingFactory != null || _currentWaterPump != null || _currentModularDoor != null;

        private void ClearInteractiveTargets()
        {
            _currentLaserNode = null;
            _currentChest = null;
            _currentStation = null;
            _currentFurnace = null;
            _currentGenerator = null;
            _currentCrusher = null;
            _currentSawmill = null;
            _currentRoostSingle = null;
            _currentRoostBreeder = null;
            _currentRoostCollector = null;
            _currentAEDriveBay = null;
            _currentAETerminal = null;
            _currentAEController = null;
            _currentAEExportBus = null;
            _currentAEImportBus = null;
            _currentAEInterface = null;
            _currentCoalFurnace = null;
            _currentWoodCutter = null;
            _currentStoneCutter = null;
            _currentChickenIncubator = null;
            _currentChickenBreeder = null;
            _currentDrawer = null;
            _currentCardAssembler = null;
            _currentSmeltingFactory = null;
            _currentWaterPump = null;
            _currentModularDoor = null;
            _currentDismantle = null;
        }

        private void RecordDismantleHit(GameObject go, RaycastHit hit, Collider col, Vector3 camPos, Vector3 camFwd)
        {
            _currentDismantle = DismantleableBuilding.EnsureOn(go);
            _resolvedHitPoint = hit.distance > 0.001f ? hit.point : (col != null ? col.ClosestPoint(camPos) : go.transform.position + Vector3.up * 0.5f);
            _resolvedHitNormal = hit.distance > 0.001f ? hit.normal : -camFwd;
            _hasValidHit = true;
        }

        private GameObject GetCurrentInteractiveGameObject()
        {
            if (_currentLaserNode != null) return _currentLaserNode.gameObject;
            if (_currentChest != null) return _currentChest.gameObject;
            if (_currentStation != null) return _currentStation.gameObject;
            if (_currentFurnace != null) return _currentFurnace.gameObject;
            if (_currentGenerator != null) return _currentGenerator.gameObject;
            if (_currentCrusher != null) return _currentCrusher.gameObject;
            if (_currentSawmill != null) return _currentSawmill.gameObject;
            if (_currentRoostSingle != null) return _currentRoostSingle.gameObject;
            if (_currentRoostBreeder != null) return _currentRoostBreeder.gameObject;
            if (_currentRoostCollector != null) return _currentRoostCollector.gameObject;
            if (_currentAEDriveBay != null) return _currentAEDriveBay.gameObject;
            if (_currentAETerminal != null) return _currentAETerminal.gameObject;
            if (_currentAEController != null) return _currentAEController.gameObject;
            if (_currentAEExportBus != null) return _currentAEExportBus.gameObject;
            if (_currentAEImportBus != null) return _currentAEImportBus.gameObject;
            if (_currentAEInterface != null) return _currentAEInterface.gameObject;
            if (_currentCoalFurnace != null) return _currentCoalFurnace.gameObject;
            if (_currentWoodCutter != null) return _currentWoodCutter.gameObject;
            if (_currentStoneCutter != null) return _currentStoneCutter.gameObject;
            if (_currentChickenIncubator != null) return _currentChickenIncubator.gameObject;
            if (_currentChickenBreeder != null) return _currentChickenBreeder.gameObject;
            if (_currentDrawer != null) return _currentDrawer.gameObject;
            if (_currentCardAssembler != null) return _currentCardAssembler.gameObject;
            if (_currentSmeltingFactory != null) return _currentSmeltingFactory.gameObject;
            if (_currentWaterPump != null) return _currentWaterPump.gameObject;
            if (_currentModularDoor != null) return _currentModularDoor.gameObject;
            return null;
        }

        private bool IsPointerOverInteractiveUI(Vector2 screenPos)
        {
            if (EventSystem.current == null) return false;

            var ped = new PointerEventData(EventSystem.current) { position = screenPos };
            _uiRaycastResults.Clear();
            EventSystem.current.RaycastAll(ped, _uiRaycastResults);

            for (int i = 0; i < _uiRaycastResults.Count; i++)
            {
                GameObject hitGo = _uiRaycastResults[i].gameObject;
                if (hitGo == null) continue;
                // Ignore transparent TouchLookArea so left-clicking anywhere on the viewport mines!
                if (hitGo.GetComponent<TouchLookArea>() != null) continue;
                // Block left-click mining only over real buttons / joystick / slots
                if (hitGo.GetComponentInParent<Selectable>() != null ||
                    hitGo.GetComponentInParent<TouchButtonHold>() != null ||
                    hitGo.GetComponentInParent<VirtualJoystick>() != null ||
                    hitGo.GetComponentInParent<InventorySlotUI>() != null)
                {
                    return true;
                }
            }
            return false;
        }

        private void HandleMineInput()
        {
            bool wantMine = false;
            bool fromDedicatedMineBtn = false;

            // 1. Mobile MINE button (100% dedicated to mining resources & intentional pickaxe dismantling — NEVER opens machines!)
            if (mineButton != null && (mineButton.ConsumePressed() || mineButton.IsHeld))
            {
                wantMine = true;
                fromDedicatedMineBtn = true;
            }

            Keyboard kb = Keyboard.current;

            // Dedicated LaserWrench controls (PC keyboard + Mouse + Mobile HUD buttons):
            // 1 / E -> MODE ENTRÉE (Orange) | 2 / T -> MODE SORTIE (Bleu Cyan)
            // Left Click / F -> RELIER (A -> B) | R / Middle-Click / Right-Click tap -> RÉCUPÉRER LASER
            // Special exception: holding LaserWrench while aiming at a StorageDrawer (and NOT a LaserNode) lets E open Drawer Config!
            if (IsHoldingLaserWrench())
            {
                if (_currentLaserNode == null && _currentDrawer != null)
                {
                    HandleDrawerSecondaryTakeInput(kb, Mouse.current);
                    if (kb != null && kb.eKey.wasPressedThisFrame && _cooldownTimer <= 0f)
                    {
                        OpenCurrentInteractiveTarget();
                        return;
                    }
                }
                if (kb != null)
                {
                    if ((kb.eKey.wasPressedThisFrame || (kb.digit1Key.wasPressedThisFrame && _currentLaserNode != null)) && _cooldownTimer <= 0f)
                    {
                        LaserWrenchSetMode(LaserNodeMode.Insert);
                        return;
                    }
                    if ((kb.tKey.wasPressedThisFrame || (kb.digit2Key.wasPressedThisFrame && _currentLaserNode != null)) && _cooldownTimer <= 0f)
                    {
                        LaserWrenchSetMode(LaserNodeMode.Extract);
                        return;
                    }
                    if (kb.rKey.wasPressedThisFrame && _cooldownTimer <= 0f)
                    {
                        LaserWrenchRetrieveAction();
                        return;
                    }
                    if (kb.fKey.wasPressedThisFrame && _cooldownTimer <= 0f)
                    {
                        LaserWrenchLinkAction();
                        return;
                    }
                }
                Mouse wm = Mouse.current;
                if (wm != null && !TouchPointerTracker.IsAnyTouchActive())
                {
                    Vector2 mPos = wm.position.ReadValue();
                    if (wm.middleButton.wasPressedThisFrame && _cooldownTimer <= 0f && !IsPointerOverInteractiveUI(mPos))
                    {
                        LaserWrenchRetrieveAction();
                        return;
                    }
                    if (wm.rightButton.wasPressedThisFrame && !IsPointerOverInteractiveUI(mPos))
                    {
                        _wrenchRightDownPos = mPos;
                        _wrenchRightTracking = true;
                    }
                    else if (wm.rightButton.wasReleasedThisFrame && _wrenchRightTracking)
                    {
                        _wrenchRightTracking = false;
                        // Short right-click tap (not a camera drag) retrieves the aimed LaserNode cleanly!
                        if ((mPos - _wrenchRightDownPos).sqrMagnitude <= 64f && _currentLaserNode != null && _cooldownTimer <= 0f)
                        {
                            LaserWrenchRetrieveAction();
                            return;
                        }
                    }
                    if (wm.leftButton.wasPressedThisFrame && _cooldownTimer <= 0f && !IsPointerOverInteractiveUI(mPos))
                    {
                        LaserWrenchLinkAction();
                        return;
                    }
                }
                if (fromDedicatedMineBtn && _cooldownTimer <= 0f)
                {
                    LaserWrenchLinkAction();
                    return;
                }
                return;
            }
            _wrenchRightTracking = false;

            // 0A. Direct Diegetic StorageDrawer interactions (NO menu opened when depositing or taking!)
            if (_currentDrawer != null)
            {
                HandleDrawerSecondaryTakeInput(kb, Mouse.current);
                if (HandleDrawerDirectDepositInput(kb, Mouse.current))
                    return;
            }
            else
            {
                ResetDrawerHoldStates();
            }

            // 0. Dedicated Interact / Open Machine key (E on PC; mobile taps dedicated Touch_Btn_Interact button)
            if (kb != null && kb.eKey.wasPressedThisFrame && HasAnyInteractiveTarget && _cooldownTimer <= 0f)
            {
                OpenCurrentInteractiveTarget();
                return;
            }

            // BuildWrench owns Left-Click drag stretching (suppress pickaxe swing while held!)
            if (IsHoldingBuildWrench())
                return;

            // 2. Keyboard F key (tap or hold -> auto-chains every 0.45s)
            if (kb != null && (kb.fKey.wasPressedThisFrame || kb.fKey.isPressed))
            {
                wantMine = true;
            }

            // 3. Desktop Left Mouse Click/Hold (allows clicking anywhere on viewport, even over transparent TouchLookArea;
            // skipped while physical touch is active so iOS Safari touch never triggers phantom mouse swings!)
            Mouse mouse = Mouse.current;
            if (mouse != null && !TouchPointerTracker.IsAnyTouchActive() && (mouse.leftButton.wasPressedThisFrame || mouse.leftButton.isPressed))
            {
                Vector2 mousePos = mouse.position.ReadValue();
                if (!IsPointerOverInteractiveUI(mousePos))
                {
                    wantMine = true;
                }
            }

            if (wantMine && _cooldownTimer <= 0f)
            {
                // Dedicated mobile MINE button: strictly mine resources or dismantle buildings with pickaxe
                if (fromDedicatedMineBtn)
                {
                    if (inventory != null && !inventory.IsPickaxeEquipped)
                        inventory.SelectSlot(0);

                    if (_currentDismantle != null && !_currentDismantle.IsDismantled &&
                        (inventory == null || inventory.CanDismantleWithCurrentTool()))
                    {
                        TriggerDismantleSwing();
                        return;
                    }

                    TriggerSwing();
                    return;
                }

                // Desktop F / Left-Click: Holding an Upgrade Card on a Chest applies the physical upgrade!
                if (_currentChest != null && inventory != null && inventory.IsHoldingUpgradeCard(out _))
                {
                    _cooldownTimer = 0.35f;
                    InteractWithCurrentChest();
                    return;
                }

                // Holding Pickaxe (or any future CanDismantleMachines tool) hitting a building dismantles it (3 HP)!
                if (_currentDismantle != null && !_currentDismantle.IsDismantled &&
                    (inventory == null || inventory.CanDismantleWithCurrentTool()))
                {
                    TriggerDismantleSwing();
                    return;
                }

                // Holding a non-tool item on an interactive building opens its UI cleanly
                if (HasAnyInteractiveTarget)
                {
                    OpenCurrentInteractiveTarget();
                    return;
                }

                // If holding an upgrade card and not aiming at a chest, don't swing pickaxe
                if (inventory != null && inventory.IsHoldingUpgradeCard(out _))
                {
                    _cooldownTimer = 0.35f;
                    ShowExternalToast("Visez un coffre pour appliquer la carte !", new Color(1.0f, 0.82f, 0.32f));
                    return;
                }

                if (inventory != null && !inventory.IsPickaxeEquipped)
                {
                    inventory.SelectSlot(0);
                }
                TriggerSwing();
            }
        }

        public void LaserWrenchSetMode(LaserNodeMode newMode)
        {
            _cooldownTimer = 0.22f;
            _wrenchIndicatorMode = newMode;
            UpdateWrenchIndicatorVisual();

            if (_currentLaserNode == null)
            {
                ShowExternalToast("Visez un Nœud Laser pour changer son mode !", new Color(1.0f, 0.78f, 0.28f));
                return;
            }

            _currentLaserNode.SetMode(newMode, saveImmediately: true);
            string label = newMode == LaserNodeMode.Insert
                ? $"Nœud configuré : ENTRÉE (Orange) • {_currentLaserNode.HostDisplayName}"
                : $"Nœud configuré : SORTIE (Bleu Cyan) • {_currentLaserNode.HostDisplayName}";
            ShowExternalToast(label, _currentLaserNode.GetModeColor());
            PlayHitAudio(ResourceType.Iron, false);
        }

        public void LaserWrenchLinkAction()
        {
            _cooldownTimer = 0.25f;

            if (_currentLaserNode == null)
            {
                if (_selectedLaserNodeA != null)
                {
                    _selectedLaserNodeA.SetSelectedAsPointA(false);
                    _selectedLaserNodeA = null;
                    ShowExternalToast("Sélection du Nœud A annulée.", new Color(0.82f, 0.88f, 0.96f));
                }
                else
                {
                    ShowExternalToast("Visez un Nœud Laser pour le sélectionner !", new Color(1.0f, 0.78f, 0.28f));
                }
                return;
            }

            if (_selectedLaserNodeA == null)
            {
                _selectedLaserNodeA = _currentLaserNode;
                _selectedLaserNodeA.SetSelectedAsPointA(true);
                ShowExternalToast("Nœud A sélectionné — Visez le nœud cible", new Color(1.0f, 0.90f, 0.22f));
                PlayHitAudio(ResourceType.Copper, false);
                return;
            }

            if (_selectedLaserNodeA == _currentLaserNode)
            {
                _selectedLaserNodeA.SetSelectedAsPointA(false);
                _selectedLaserNodeA = null;
                ShowExternalToast("Nœud A désélectionné.", new Color(0.82f, 0.88f, 0.96f));
                return;
            }

            LaserNode nodeA = _selectedLaserNodeA;
            nodeA.SetSelectedAsPointA(false);
            _selectedLaserNodeA = null;

            bool ok = LaserLogisticsManager.EnsureInstance().ToggleLink(nodeA, _currentLaserNode, out string msg, out bool linkedNow);
            ShowExternalToast(msg, ok ? (linkedNow ? new Color(0.24f, 0.96f, 0.62f) : new Color(1.0f, 0.65f, 0.25f)) : new Color(1.0f, 0.35f, 0.28f));
            PlayHitAudio(ResourceType.Diamond, linkedNow);
        }

        /// <summary>
        /// Quick-retrieve action from LaserWrench (RÉCUPÉRER LASER button / R / Middle-Click / Right-Click tap):
        /// 1. Cuts all incoming & outgoing laser beams cleanly
        /// 2. Returns the LaserNode (+ any installed upgrade/filter cards) immediately to player inventory (or ground drop if full)
        /// 3. Immediately persists via SaveSystem.SaveGame() so zero ghost links ever remain!
        /// </summary>
        public bool LaserWrenchRetrieveAction()
        {
            _cooldownTimer = 0.24f;
            if (_currentLaserNode == null)
            {
                ShowExternalToast("Visez un Nœud Laser pour le récupérer !", new Color(1.0f, 0.78f, 0.28f));
                return false;
            }

            LaserNode node = _currentLaserNode;
            Vector3 nodePos = node.transform.position;
            ResourceType nodeItem = node.isAdvancedNode ? ResourceType.Building_LaserAdvancedNode : ResourceType.Building_LaserNode;
            string nodeLabel = ResourceNode.GetMaterialDisplayName(nodeItem);

            // Clear Point-A selection if we're retrieving the currently selected Point A
            if (_selectedLaserNodeA == node)
            {
                _selectedLaserNodeA.SetSelectedAsPointA(false);
                _selectedLaserNodeA = null;
            }

            // 1. Cut all incoming & outgoing laser links immediately
            int cutLinks = 0;
            if (LaserLogisticsManager.Instance != null)
            {
                cutLinks = LaserLogisticsManager.Instance.CountLinksForNode(node);
                LaserLogisticsManager.Instance.UnregisterNode(node);
            }

            // 2. Return the LaserNode (+ any installed filter/speed cards) to inventory (or ground drop if full)
            InventorySystem inv = inventory != null ? inventory : FindAnyObjectByType<InventorySystem>();
            bool addedNode = inv != null && inv.TryAddResourcePartial(nodeItem, 1) == 1;
            if (!addedNode)
            {
                SpawnStackDropAt(nodePos + Vector3.up * 0.25f, nodeItem, 1, null, inFrontOfPlayer: true);
            }

            var cards = new List<ResourceType>(4);
            node.ExtractInstalledCards(cards);
            for (int i = 0; i < cards.Count; i++)
            {
                if (inv == null || inv.TryAddResourcePartial(cards[i], 1) < 1)
                    SpawnStackDropAt(nodePos + Vector3.up * 0.25f, cards[i], 1, null, inFrontOfPlayer: false);
            }

            // 3. Remove node GameObject cleanly, refresh physics & clear target state
            foreach (var col in node.GetComponentsInChildren<Collider>(true))
                if (col != null) col.enabled = false;
            node.gameObject.SetActive(false);
            Physics.SyncTransforms();
            Destroy(node.gameObject);

            _currentLaserNode = null;
            _currentDismantle = null;
            _hasValidHit = false;

            // 4. Immediately update SaveSystem so zero ghost beams/nodes persist
            SaveSystem.SaveGame();

            EmitHitParticles(nodePos + Vector3.up * 0.20f, Vector3.up, new Color(0.20f, 0.94f, 1.0f, 1f));
            PlayHitAudio(ResourceType.Diamond, true);

            string linkSuffix = cutLinks > 0
                ? $" ({cutLinks} {(cutLinks == 1 ? "lien coupé" : "liens coupés")})"
                : "";
            string dropSuffix = addedNode ? "" : " (au sol)";
            ShowExternalToast($"+1 {nodeLabel} récupéré{dropSuffix}{linkSuffix}", new Color(0.24f, 0.96f, 0.85f, 1f));
            return true;
        }

        private void UpdateWrenchIndicatorVisual()
        {
            if (wrenchIndicatorRenderer == null) return;
            if (_toolMpb == null) _toolMpb = new MaterialPropertyBlock();
            Color col = _wrenchIndicatorMode == LaserNodeMode.Insert ? LaserNode.InsertColor : LaserNode.ExtractColor;
            wrenchIndicatorRenderer.GetPropertyBlock(_toolMpb);
            _toolMpb.SetColor(ToolBaseColorId, col);
            _toolMpb.SetColor(ToolEmissionColorId, col * 2.0f);
            wrenchIndicatorRenderer.SetPropertyBlock(_toolMpb);
        }

        public bool OpenCurrentInteractiveTarget()
        {
            if (!HasAnyInteractiveTarget) return false;
            _cooldownTimer = 0.35f;

            if (_currentFurnace != null) return InteractWithCurrentFurnace();
            if (_currentGenerator != null) return InteractWithCurrentGenerator();
            if (_currentCrusher != null)
            {
                if (machineUIManager == null) machineUIManager = FindAnyObjectByType<MachineUIManager>();
                if (machineUIManager != null) { machineUIManager.OpenCrusher(_currentCrusher); return true; }
            }
            if (_currentSawmill != null)
            {
                if (machineUIManager == null) machineUIManager = FindAnyObjectByType<MachineUIManager>();
                if (machineUIManager != null) { machineUIManager.OpenSawmill(_currentSawmill); return true; }
            }
            if (_currentRoostSingle != null)
            {
                if (machineUIManager == null) machineUIManager = FindAnyObjectByType<MachineUIManager>();
                if (machineUIManager != null) { machineUIManager.OpenRoostSingle(_currentRoostSingle); return true; }
            }
            if (_currentRoostBreeder != null)
            {
                if (machineUIManager == null) machineUIManager = FindAnyObjectByType<MachineUIManager>();
                if (machineUIManager != null) { machineUIManager.OpenRoostBreeder(_currentRoostBreeder); return true; }
            }
            if (_currentRoostCollector != null)
            {
                if (machineUIManager == null) machineUIManager = FindAnyObjectByType<MachineUIManager>();
                if (machineUIManager != null) { machineUIManager.OpenRoostCollector(_currentRoostCollector); return true; }
            }
            if (_currentAEDriveBay != null)
            {
                var aeu = FindAnyObjectByType<AEUIManager>();
                if (aeu != null) { aeu.OpenDriveBay(_currentAEDriveBay); return true; }
            }
            if (_currentAETerminal != null)
            {
                var aeu = FindAnyObjectByType<AEUIManager>();
                if (aeu != null) { aeu.OpenTerminal(_currentAETerminal); return true; }
            }
            if (_currentAEExportBus != null)
            {
                var aeu = FindAnyObjectByType<AEUIManager>();
                if (aeu != null) { aeu.OpenExportBus(_currentAEExportBus); return true; }
            }
            if (_currentAEInterface != null)
            {
                var aeu = FindAnyObjectByType<AEUIManager>();
                if (aeu != null) { aeu.OpenInterfaceCraft(_currentAEInterface); return true; }
            }
            if (_currentCoalFurnace != null)
            {
                BasicMachinesUIManager.EnsureInstance().OpenCoalFurnace(_currentCoalFurnace);
                return true;
            }
            if (_currentWoodCutter != null)
            {
                BasicMachinesUIManager.EnsureInstance().OpenWoodCutter(_currentWoodCutter);
                return true;
            }
            if (_currentStoneCutter != null)
            {
                BasicMachinesUIManager.EnsureInstance().OpenStoneCutter(_currentStoneCutter);
                return true;
            }
            if (_currentChickenIncubator != null)
            {
                ChickenMachinesUIManager.EnsureInstance().OpenIncubator(_currentChickenIncubator);
                return true;
            }
            if (_currentChickenBreeder != null)
            {
                ChickenMachinesUIManager.EnsureInstance().OpenBreeder(_currentChickenBreeder);
                return true;
            }
            if (_currentDrawer != null)
            {
                // Direct deposit when holding a depositable item — NEVER opens config menu!
                if (IsHoldingDepositableForDrawer(out _))
                {
                    return DrawerDirectDepositOne();
                }
                // Configuration HUD opens ONLY when holding empty hand (empty Hotbar slot) OR LaserWrench!
                if (IsHoldingEmptyHandOrWrench())
                {
                    StorageDrawerUIManager.EnsureInstance().OpenDrawer(_currentDrawer);
                    return true;
                }
                ShowExternalToast("Main vide ou Clé Laser requise pour configurer le Drawer", new Color(1.0f, 0.82f, 0.30f));
                return false;
            }
            if (_currentCardAssembler != null)
            {
                FactoryMachinesUIManager.EnsureInstance().OpenCardAssembler(_currentCardAssembler);
                return true;
            }
            if (_currentSmeltingFactory != null)
            {
                FactoryMachinesUIManager.EnsureInstance().OpenSmeltingFactory(_currentSmeltingFactory);
                return true;
            }
            if (_currentWaterPump != null)
            {
                FactoryMachinesUIManager.EnsureInstance().OpenWaterPump(_currentWaterPump);
                return true;
            }
            if (_currentModularDoor != null)
            {
                _currentModularDoor.ToggleDoor(save: true);
                _cooldownTimer = 0.25f;
                return true;
            }
            if (_currentStation != null) return InteractWithCurrentStation();
            if (_currentChest != null) return InteractWithCurrentChest();
            return false;
        }

        private void HandleInteractButtonClick()
        {
            if (Time.unscaledTime <= _suppressInteractClickUntil)
                return;
            OpenCurrentInteractiveTarget();
        }

        public bool IsHoldingDepositableForDrawer(out ResourceType heldType)
        {
            heldType = ResourceType.Wood;
            if (inventory == null || inventory.IsPickaxeEquipped) return false;
            if (!inventory.TryGetHeldItem(out heldType)) return false;
            if (heldType == ResourceType.LaserWrench) return false;
            if (StorageDrawer.IsDrawerUpgradeCard(heldType)) return false;
            if (ResourceNode.IsBuildingItem(heldType, out _, out _)) return false;
            if (!string.IsNullOrEmpty(inventory.GetSelectedSlotCellUuid())) return false;
            return StorageDrawer.CanStoreResource(heldType);
        }

        public bool IsHoldingEmptyHandOrWrench()
        {
            if (IsHoldingLaserWrench()) return true;
            if (inventory == null) return false;
            if (inventory.IsPickaxeEquipped) return false;
            return !inventory.TryGetHeldItem(out _);
        }

        private void ResetDrawerHoldStates()
        {
            _drawerDepositPressing = false;
            _drawerDepositHoldTimer = 0f;
            _drawerDepositHoldFired = false;
            _drawerTakePressing = false;
            _drawerTakeHoldTimer = 0f;
            _drawerTakeHoldFired = false;
            _drawerRightTracking = false;
        }

        /// <summary>
        /// Handles Tap (&lt; 0.35s = +1 item) vs Hold (&gt;= 0.35s = global inventory vacuum) on a StorageDrawer
        /// when the player holds a depositable item. Returns true to consume primary input so no menu opens.
        /// </summary>
        private bool HandleDrawerDirectDepositInput(Keyboard kb, Mouse mouse)
        {
            if (_currentDrawer == null || !IsHoldingDepositableForDrawer(out _))
            {
                _drawerDepositPressing = false;
                _drawerDepositHoldTimer = 0f;
                _drawerDepositHoldFired = false;
                return false;
            }

            bool touchHeld = _interactHoldBtn != null && _interactHoldBtn.IsHeld;
            bool keyHeld = kb != null && kb.eKey.isPressed;
            bool mouseHeld = false;
            if (mouse != null && !TouchPointerTracker.IsAnyTouchActive() && mouse.leftButton.isPressed)
            {
                if (!IsPointerOverInteractiveUI(mouse.position.ReadValue()))
                    mouseHeld = true;
            }

            bool anyHeld = touchHeld || keyHeld || mouseHeld;
            if (anyHeld)
            {
                if (!_drawerDepositPressing)
                {
                    _drawerDepositPressing = true;
                    _drawerDepositHoldTimer = 0f;
                    _drawerDepositHoldFired = false;
                }

                _drawerDepositHoldTimer += Time.unscaledDeltaTime;
                if (!_drawerDepositHoldFired && _drawerDepositHoldTimer >= DRAWER_HOLD_THRESHOLD)
                {
                    _drawerDepositHoldFired = true;
                    _suppressInteractClickUntil = Time.unscaledTime + 0.35f;
                    DrawerDirectDepositAll();
                }
                return true;
            }

            if (_drawerDepositPressing)
            {
                bool wasLongHold = _drawerDepositHoldFired;
                _drawerDepositPressing = false;
                _drawerDepositHoldTimer = 0f;
                _drawerDepositHoldFired = false;
                _suppressInteractClickUntil = Time.unscaledTime + 0.35f;

                if (!wasLongHold)
                {
                    DrawerDirectDepositOne();
                }
                return true;
            }

            return false;
        }

        /// <summary>
        /// Handles secondary quick-withdrawal from a non-empty StorageDrawer without opening any menu:
        /// - Mobile PRENDRE button (Touch_Btn_DrawerTake): Tap = 1 item, Hold >= 0.35s = 1 full stack
        /// - PC Q key: Tap = 1 item, Hold >= 0.35s = 1 full stack
        /// - PC Right-Click short tap (no drag): 1 item (Shift + Right-Click tap = 1 full stack)
        /// </summary>
        private void HandleDrawerSecondaryTakeInput(Keyboard kb, Mouse mouse)
        {
            if (_currentDrawer == null || _currentDrawer.StoredCount <= 0)
            {
                _drawerTakePressing = false;
                _drawerTakeHoldTimer = 0f;
                _drawerTakeHoldFired = false;
                _drawerRightTracking = false;
                return;
            }

            if (_drawerTakeHoldBtn == null && mobileTouchHUD != null)
                _drawerTakeHoldBtn = mobileTouchHUD.drawerTakeHoldButton;

            bool touchTakeHeld = _drawerTakeHoldBtn != null && _drawerTakeHoldBtn.IsHeld;
            bool qHeld = kb != null && kb.qKey.isPressed;
            bool anyHeld = touchTakeHeld || qHeld;

            if (anyHeld)
            {
                if (!_drawerTakePressing)
                {
                    _drawerTakePressing = true;
                    _drawerTakeHoldTimer = 0f;
                    _drawerTakeHoldFired = false;
                }

                _drawerTakeHoldTimer += Time.unscaledDeltaTime;
                if (!_drawerTakeHoldFired && _drawerTakeHoldTimer >= DRAWER_HOLD_THRESHOLD)
                {
                    _drawerTakeHoldFired = true;
                    int stackAmt = inventory != null ? inventory.MaxStackPerSlot : 20;
                    DrawerDirectWithdraw(stackAmt);
                }
            }
            else if (_drawerTakePressing)
            {
                bool wasLong = _drawerTakeHoldFired;
                _drawerTakePressing = false;
                _drawerTakeHoldTimer = 0f;
                _drawerTakeHoldFired = false;
                if (!wasLong)
                {
                    DrawerDirectWithdraw(1);
                }
            }

            // PC Right-Click short tap (won't interfere with right-click camera look drag!)
            if (mouse != null && !TouchPointerTracker.IsAnyTouchActive())
            {
                Vector2 mPos = mouse.position.ReadValue();
                if (mouse.rightButton.wasPressedThisFrame && !IsPointerOverInteractiveUI(mPos))
                {
                    _drawerRightDownPos = mPos;
                    _drawerRightTracking = true;
                }
                else if (mouse.rightButton.wasReleasedThisFrame && _drawerRightTracking)
                {
                    _drawerRightTracking = false;
                    if ((mPos - _drawerRightDownPos).sqrMagnitude <= 64f && _cooldownTimer <= 0f)
                    {
                        bool shift = kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
                        int amt = shift ? (inventory != null ? inventory.MaxStackPerSlot : 20) : 1;
                        DrawerDirectWithdraw(amt);
                    }
                }
            }
        }

        public bool DrawerDirectDepositOne()
        {
            if (_currentDrawer == null || inventory == null) return false;
            _cooldownTimer = 0.14f;
            bool ok = _currentDrawer.DepositOneFromSelectedSlot(inventory, out ResourceType deposited, out string msg, out bool isErr);
            if (!string.IsNullOrEmpty(msg))
                ShowExternalToast(msg, isErr ? new Color(1.0f, 0.42f, 0.30f) : new Color(0.40f, 1.0f, 0.65f));
            if (ok)
                PlayHitAudio(deposited, false);
            return ok;
        }

        public int DrawerDirectDepositAll()
        {
            if (_currentDrawer == null || inventory == null) return 0;
            _cooldownTimer = 0.22f;

            ResourceType targetType;
            if (IsHoldingDepositableForDrawer(out ResourceType held))
                targetType = held;
            else if (_currentDrawer.HasLockedItem)
                targetType = _currentDrawer.LockedItemType;
            else
                return 0;

            int moved = _currentDrawer.DepositAllFromEntireInventory(inventory, targetType, out string msg, out bool isErr);
            if (!string.IsNullOrEmpty(msg))
                ShowExternalToast(msg, isErr ? new Color(1.0f, 0.42f, 0.30f) : new Color(0.32f, 1.0f, 0.72f));
            if (moved > 0 && _audioSource != null && _pickupChimeClip != null)
            {
                _audioSource.pitch = Random.Range(0.96f, 1.08f);
                _audioSource.PlayOneShot(_pickupChimeClip, 0.78f);
            }
            return moved;
        }

        public int DrawerDirectWithdraw(int amount)
        {
            if (_currentDrawer == null || inventory == null) return 0;
            _cooldownTimer = 0.14f;
            int taken = _currentDrawer.WithdrawDirectToInventory(inventory, amount, out ResourceType withdrawnType, out string msg, out bool isErr);
            if (!string.IsNullOrEmpty(msg))
                ShowExternalToast(msg, isErr ? new Color(1.0f, 0.42f, 0.30f) : new Color(0.35f, 0.88f, 1.0f));
            if (taken > 0)
                PlayHitAudio(withdrawnType, false);
            return taken;
        }

        public void TriggerDismantleSwing()
        {
            _swingTimer = swingDuration;
            _cooldownTimer = swingCooldown;

            if (_currentDismantle != null && !_currentDismantle.IsDismantled)
            {
                Vector3 strikeDir = playerCamera != null ? playerCamera.transform.forward : transform.forward;
                Vector3 hitPos = _resolvedHitPoint;
                Vector3 hitNorm = _resolvedHitNormal.sqrMagnitude > 0.001f ? _resolvedHitNormal : -strikeDir;
                bool broken = _currentDismantle.TakeDismantleHit(hitPos, hitNorm, strikeDir, this);
                if (broken)
                {
                    ClearInteractiveTargets();
                    _hasValidHit = false;
                }
            }
        }

        public void TriggerMachineHitFX(Vector3 hitPos, Vector3 hitNorm, Color color, bool isWood, bool broken)
        {
            EmitHitParticles(hitPos, hitNorm, color);
            PlayHitAudio(isWood ? ResourceType.Wood : ResourceType.Iron, broken);
        }

        public void SpawnStackDropAt(Vector3 origin, ResourceType type, int amount, string cellUuid = null, bool inFrontOfPlayer = false)
        {
            if (amount <= 0) return;

            Terrain terrain = Terrain.activeTerrain;
            Vector3 landingXZ;
            if (inFrontOfPlayer && playerCamera != null)
            {
                Vector3 flatFwd = playerCamera.transform.forward;
                flatFwd.y = 0f;
                if (flatFwd.sqrMagnitude < 0.001f) flatFwd = transform.forward;
                flatFwd.Normalize();
                Vector3 right = Vector3.Cross(Vector3.up, flatFwd);
                landingXZ = transform.position + flatFwd * Random.Range(1.4f, 2.0f) + right * Random.Range(-0.45f, 0.45f);
                landingXZ.y = origin.y;
            }
            else
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float dist = Random.Range(0.75f, 1.55f);
                landingXZ = new Vector3(
                    origin.x + Mathf.Cos(angle) * dist,
                    origin.y,
                    origin.z + Mathf.Sin(angle) * dist
                );
            }

            GameObject prefab = GetDropPrefab(type);
            GameObject dropGo;
            if (prefab != null)
            {
                dropGo = Instantiate(prefab, origin, Quaternion.identity);
            }
            else
            {
                // Guaranteed visible cubic fallback so SpawnStackDropAt can NEVER silently lose an item!
                dropGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                dropGo.name = $"Drop_{type}";
                dropGo.transform.position = origin;
                dropGo.transform.localScale = Vector3.one * 0.36f;
                var col = dropGo.GetComponent<Collider>();
                if (col != null) Destroy(col);
                var rend = dropGo.GetComponent<Renderer>();
                if (rend != null)
                {
                    Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
                    var mat = new Material(sh);
                    mat.color = ResourceNode.IsBuildingItem(type, out _, out _)
                        ? new Color(0.86f, 0.62f, 0.24f, 1f)
                        : new Color(0.45f, 0.85f, 1.0f, 1f);
                    rend.sharedMaterial = mat;
                }
                dropGo.AddComponent<ResourceDrop>();
            }

            var drop = dropGo.GetComponent<ResourceDrop>() ?? dropGo.AddComponent<ResourceDrop>();
            drop.resourceType = type;
            drop.amount = Mathf.Max(1, amount);
            drop.cellUuid = cellUuid ?? "";
            drop.Launch(origin, landingXZ, terrain, this, inventory);
        }

        public bool InteractWithCurrentFurnace()
        {
            if (_currentFurnace == null) return false;
            if (machineUIManager == null) machineUIManager = FindAnyObjectByType<MachineUIManager>();
            if (machineUIManager != null)
            {
                machineUIManager.OpenFurnace(_currentFurnace);
                return true;
            }
            return false;
        }

        public bool InteractWithCurrentGenerator()
        {
            if (_currentGenerator == null) return false;
            if (_currentGenerator.generatorKind == GeneratorKind.Coal)
            {
                if (machineUIManager == null) machineUIManager = FindAnyObjectByType<MachineUIManager>();
                if (machineUIManager != null)
                {
                    machineUIManager.OpenCoalGenerator(_currentGenerator);
                    return true;
                }
            }
            else
            {
                ShowExternalToast(_currentGenerator.GetInteractionPrompt(), new Color(0.45f, 0.96f, 1.0f));
            }
            return true;
        }

        public bool InteractWithCurrentStation()
        {
            if (_currentStation == null) return false;
            if (upgradeStationUIManager == null)
                upgradeStationUIManager = FindAnyObjectByType<UpgradeStationUIManager>();
            if (upgradeStationUIManager != null)
            {
                upgradeStationUIManager.OpenStation();
                return true;
            }
            return false;
        }

        public bool InteractWithCurrentChest()
        {
            if (_currentChest == null) return false;

            if (inventory != null && inventory.IsHoldingUpgradeCard(out ResourceType heldCard))
            {
                bool upgraded = _currentChest.TryUpgradeWithCard(heldCard, out string msg);
                if (upgraded)
                {
                    inventory.ConsumeOneFromSelectedSlot();
                    ShowExternalToast(msg, new Color(1.0f, 0.90f, 0.28f));
                }
                else
                {
                    ShowExternalToast(msg, new Color(1.0f, 0.38f, 0.30f));
                }
                return upgraded;
            }

            if (chestUIManager != null)
            {
                chestUIManager.OpenChest(_currentChest);
                return true;
            }
            return false;
        }

        public void ShowExternalToast(string message, Color color)
        {
            ShowToast(message, color);
        }

        public void TriggerSwing()
        {
            _swingTimer = swingDuration;
            _cooldownTimer = swingCooldown;

            if (_hasValidHit && _currentTarget != null)
            {
                Vector3 strikeDir = playerCamera != null ? playerCamera.transform.forward : transform.forward;
                Vector3 hitPos = _resolvedHitPoint;
                Vector3 hitNorm = _resolvedHitNormal.sqrMagnitude > 0.001f ? _resolvedHitNormal : -strikeDir;
                EmitHitParticles(hitPos, hitNorm, _currentTarget.hitParticleColor);
                PlayHitAudio(_currentTarget.resourceType, false);

                bool broken = _currentTarget.TakeDamage(1, strikeDir);
                if (broken)
                {
                    PlayHitAudio(_currentTarget.resourceType, true);
                    GameObject preferredDrop = _currentTarget.dropPrefab;
                    _currentTarget.DestroyAndSpawnDrops(strikeDir, (pos, type, cnt) => SpawnDropsAt(pos, type, cnt, preferredDrop));
                }
            }
        }

        /// <summary>
        /// Spawns 2-3 parabolic 3D ResourceDrops arcing outward around the broken resource.
        /// </summary>
        public void SpawnDropsAt(Vector3 origin, ResourceType type, int count, GameObject overridePrefab = null)
        {
            GameObject prefab = overridePrefab != null ? overridePrefab : GetDropPrefab(type);
            if (prefab == null) return;

            Terrain terrain = Terrain.activeTerrain;
            float baseAngle = Random.Range(0f, Mathf.PI * 2f);

            for (int i = 0; i < count; i++)
            {
                float angle = baseAngle + i * (Mathf.PI * 2f / Mathf.Max(1, count)) + Random.Range(-0.45f, 0.45f);
                float dist = Random.Range(1.1f, 2.2f);
                Vector3 landingXZ = new Vector3(
                    origin.x + Mathf.Cos(angle) * dist,
                    origin.y,
                    origin.z + Mathf.Sin(angle) * dist
                );

                GameObject dropGo = Instantiate(prefab, origin, Quaternion.identity);
                var drop = dropGo.GetComponent<ResourceDrop>();
                if (drop != null)
                {
                    drop.resourceType = type;
                    drop.Launch(origin, landingXZ, terrain, this, inventory);
                }
            }
        }

        private GameObject GetDropPrefab(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Wood:    return dropWoodPrefab;
                case ResourceType.Stone:   return dropStonePrefab;
                case ResourceType.Coal:      return dropCoalPrefab;
                case ResourceType.Copper:    return dropCopperPrefab;
                case ResourceType.Iron:      return dropIronPrefab;
                case ResourceType.RawCopper: return dropRawCopperPrefab != null ? dropRawCopperPrefab : dropCopperPrefab;
                case ResourceType.RawIron:   return dropRawIronPrefab != null ? dropRawIronPrefab : dropIronPrefab;
                case ResourceType.Diamond:   return dropDiamondPrefab;
                case ResourceType.Sand:        return dropSandPrefab;
                case ResourceType.Gravel:      return dropGravelPrefab;
                case ResourceType.RawTungsten: return dropRawTungstenPrefab != null ? dropRawTungstenPrefab : dropIronPrefab;
                default:                       return dropStonePrefab;
            }
        }

        public void OnDropPickedUp(ResourceType type, int amount)
        {
            if (_audioSource != null && _pickupChimeClip != null)
            {
                _audioSource.pitch = Random.Range(0.96f, 1.10f);
                _audioSource.PlayOneShot(_pickupChimeClip, 0.72f);
            }
            string matName = ResourceNode.GetMaterialDisplayName(type);
            ShowToast($"+{amount} {matName}", new Color(0.95f, 1.00f, 0.42f, 1f));
        }

        public void NotifyInventoryFull()
        {
            if (_fullNotifyCooldown > 0f) return;
            _fullNotifyCooldown = 2.0f;
            ShowToast("Inventaire plein !", new Color(1.00f, 0.36f, 0.28f, 1f));
        }

        private void UpdatePickaxeMotion()
        {
            bool pickActive = pickaxeRoot != null && pickaxeRoot.gameObject.activeSelf;
            bool cardActive = heldCardPivot != null && heldCardPivot.gameObject.activeSelf;
            if (!pickActive && !cardActive) return;

            // 1. Idle breathing & smooth walk bobbing / sway
            float horizSpeed = 0f;
            if (characterController != null && characterController.isGrounded)
            {
                Vector3 v = characterController.velocity;
                horizSpeed = new Vector2(v.x, v.z).magnitude;
            }

            Vector3 bobOffset = Vector3.zero;
            Vector3 swayEuler = Vector3.zero;
            if (horizSpeed > 0.4f)
            {
                _bobPhase += Time.deltaTime * Mathf.Clamp(horizSpeed * 1.45f, 6.5f, 12.5f);
                float cos = Mathf.Cos(_bobPhase);
                float sin = Mathf.Sin(_bobPhase);
                bobOffset.x = cos * 0.016f;
                bobOffset.y = Mathf.Abs(sin) * 0.020f;
                swayEuler.z = -cos * 2.2f;
                swayEuler.x = Mathf.Abs(sin) * 1.8f;
            }
            else
            {
                _bobPhase += Time.deltaTime * 1.7f;
                float breath = Mathf.Sin(_bobPhase);
                bobOffset.y = breath * 0.005f;
                bobOffset.x = Mathf.Cos(_bobPhase * 0.5f) * 0.0025f;
                swayEuler.x = breath * 0.6f;
            }

            // 2. Crisp 3-phase FPS pickaxe swing around rest rotation:
            //    Phase 1 (0.10s): Fast back-arming windup (X=-22, Z=-10)
            //    Phase 2 (0.14s): Sharp forward/inward strike (X=+58, Y=-42, Z=+25)
            //    Phase 3 (0.20s): Smooth elastic return to rest (0, 0, 0)
            Vector3 swingPos = Vector3.zero;
            Vector3 swingEuler = Vector3.zero;
            if (_swingTimer > 0f)
            {
                _swingTimer = Mathf.Max(0f, _swingTimer - Time.deltaTime);
                float elapsed = swingDuration - _swingTimer;

                const float tWindup = 0.10f;
                const float tStrike = 0.14f;
                const float tReturn = 0.20f;

                Vector3 windupRot = new Vector3(-22f, 0f, -10f);
                Vector3 strikeRot = new Vector3(58f, -42f, 25f);
                Vector3 windupPos = new Vector3(0.02f, 0.03f, -0.04f);
                Vector3 strikePos = new Vector3(-0.08f, -0.04f, 0.10f);

                if (elapsed < tWindup)
                {
                    float a = Mathf.Clamp01(elapsed / tWindup);
                    float ease = Mathf.Sin(a * Mathf.PI * 0.5f);
                    swingEuler = Vector3.Lerp(Vector3.zero, windupRot, ease);
                    swingPos = Vector3.Lerp(Vector3.zero, windupPos, ease);
                }
                else if (elapsed < tWindup + tStrike)
                {
                    float a = Mathf.Clamp01((elapsed - tWindup) / tStrike);
                    // Fast accelerating snap into impact
                    float snap = a * a * (3f - 2f * a);
                    swingEuler = Vector3.Lerp(windupRot, strikeRot, snap);
                    swingPos = Vector3.Lerp(windupPos, strikePos, snap);
                }
                else
                {
                    float a = Mathf.Clamp01((elapsed - tWindup - tStrike) / tReturn);
                    // Smooth elastic ease-out back to rest pose
                    float inv = 1f - a;
                    float elastic = 1f - (inv * inv * inv) + Mathf.Sin(a * Mathf.PI) * 0.06f * inv;
                    swingEuler = Vector3.LerpUnclamped(strikeRot, Vector3.zero, elastic);
                    swingPos = Vector3.LerpUnclamped(strikePos, Vector3.zero, elastic);
                }
            }

            if (pickaxeRoot != null && pickaxeRoot.gameObject.activeSelf)
            {
                pickaxeRoot.localPosition = restLocalPos + bobOffset + swingPos;
                pickaxeRoot.localRotation = Quaternion.Euler(restLocalEuler + swayEuler + swingEuler);
            }

            if (heldCardPivot != null && heldCardPivot.gameObject.activeSelf)
            {
                heldCardPivot.localPosition = cardRestLocalPos + bobOffset * 0.7f;
                heldCardPivot.localRotation = Quaternion.Euler(cardRestLocalEuler + swayEuler * 0.8f);
            }
        }

        private void ShowToast(string message, Color color)
        {
            if (floatingToastText == null) return;
            floatingToastText.text = message;
            floatingToastText.color = color;
            floatingToastText.gameObject.SetActive(true);
            _toastTimer = 1.25f;
            if (floatingToastRect != null) floatingToastRect.anchoredPosition = _toastBasePos;
        }

        private void UpdateToastAnimation()
        {
            if (_toastTimer <= 0f || floatingToastText == null) return;
            _toastTimer -= Time.deltaTime;
            float u = 1f - Mathf.Clamp01(_toastTimer / 1.25f);
            if (floatingToastRect != null)
                floatingToastRect.anchoredPosition = _toastBasePos + new Vector2(0f, u * 75f);

            Color c = floatingToastText.color;
            c.a = u < 0.7f ? 1f : Mathf.Lerp(1f, 0f, (u - 0.7f) / 0.3f);
            floatingToastText.color = c;

            if (_toastTimer <= 0f) floatingToastText.gameObject.SetActive(false);
        }

        private void CreatePooledCubicParticles()
        {
            var go = new GameObject("MiningHitParticles");
            _hitParticles = go.AddComponent<ParticleSystem>();
            _hitParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = _hitParticles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.4f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.48f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            main.gravityModifier = 1.8f;
            main.maxParticles = 40;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, 3.14f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, 3.14f);

            var emission = _hitParticles.emission;
            emission.enabled = false;
            var shape = _hitParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.14f;

            var sizeOverLife = _hitParticles.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));

            _hitParticleRenderer = go.GetComponent<ParticleSystemRenderer>();
            _hitParticleRenderer.renderMode = ParticleSystemRenderMode.Mesh;
            var tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _hitParticleRenderer.mesh = tempCube.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tempCube);

            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            _particleMat = new Material(sh) { enableInstancing = true };
            _hitParticleRenderer.sharedMaterial = _particleMat;
            _hitParticleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _hitParticleRenderer.receiveShadows = false;
        }

        private void EmitHitParticles(Vector3 pos, Vector3 normal, Color col)
        {
            if (_hitParticles == null) return;
            _hitParticles.transform.position = pos + normal * 0.05f;
            _hitParticles.transform.rotation = Quaternion.LookRotation(normal.sqrMagnitude > 0.01f ? normal : Vector3.up);
            if (_particleMat != null) _particleMat.color = col;
            var main = _hitParticles.main;
            main.startColor = col;
            _hitParticles.Emit(11);
        }

        private void GenerateProceduralAudioClips()
        {
            const int sr = 22050;
            _woodHitClip = MakeSynthClip("WoodHit", sr, 0.11f, (t, n) =>
            {
                float env = Mathf.Exp(-t * 34f);
                float tone = Mathf.Sin(2f * Mathf.PI * (190f - t * 650f) * t) * 0.7f
                           + Mathf.Sin(2f * Mathf.PI * 360f * t) * 0.25f;
                return (tone + n * 0.22f * Mathf.Exp(-t * 60f)) * env * 0.75f;
            });

            _stoneHitClip = MakeSynthClip("StoneHit", sr, 0.11f, (t, n) =>
            {
                float env = Mathf.Exp(-t * 38f);
                float ping = Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.45f
                           + Mathf.Sin(2f * Mathf.PI * 910f * t) * 0.28f;
                return (ping + n * 0.45f * Mathf.Exp(-t * 50f)) * env * 0.7f;
            });

            _oreHitClip = MakeSynthClip("OreHit", sr, 0.16f, (t, n) =>
            {
                float env = Mathf.Exp(-t * 22f);
                float chime = Mathf.Sin(2f * Mathf.PI * 1080f * t) * 0.45f
                            + Mathf.Sin(2f * Mathf.PI * 1620f * t) * 0.35f;
                return (chime + n * 0.30f * Mathf.Exp(-t * 65f)) * env * 0.65f;
            });

            _breakClip = MakeSynthClip("BreakPop", sr, 0.18f, (t, n) =>
            {
                float env = Mathf.Exp(-t * 16f);
                float pop = Mathf.Sin(2f * Mathf.PI * (420f + t * 1300f) * t) * 0.45f
                          + Mathf.Sin(2f * Mathf.PI * 840f * t) * 0.30f;
                return (pop + n * 0.25f * Mathf.Exp(-t * 45f)) * env * 0.75f;
            });

            // Crystalline pickup bell arpeggio (C6 -> E6 -> G6)
            _pickupChimeClip = MakeSynthClip("PickupChime", sr, 0.20f, (t, n) =>
            {
                float f1 = t < 0.065f ? 1046.5f : (t < 0.13f ? 1318.5f : 1568.0f);
                float env = Mathf.Exp(-t * 15f);
                float bell = Mathf.Sin(2f * Mathf.PI * f1 * t) * 0.62f
                           + Mathf.Sin(2f * Mathf.PI * (f1 * 2f) * t) * 0.24f;
                return bell * env * 0.78f;
            });
        }

        private static AudioClip MakeSynthClip(string clipName, int sampleRate, float duration, System.Func<float, float, float> eval)
        {
            int len = Mathf.Max(64, Mathf.RoundToInt(sampleRate * duration));
            float[] data = new float[len];
            var rng = new System.Random(clipName.GetHashCode());
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sampleRate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                data[i] = Mathf.Clamp(eval(t, noise), -0.95f, 0.95f);
            }
            var clip = AudioClip.Create(clipName, len, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void PlayHitAudio(ResourceType type, bool isBreak)
        {
            if (_audioSource == null) return;
            _audioSource.pitch = Random.Range(0.92f, 1.08f);
            if (isBreak)
            {
                _audioSource.PlayOneShot(_breakClip, 0.9f);
                return;
            }
            AudioClip clip = type == ResourceType.Wood ? _woodHitClip
                           : type == ResourceType.Stone ? _stoneHitClip
                           : _oreHitClip;
            _audioSource.PlayOneShot(clip, 0.85f);
        }
    }
}
