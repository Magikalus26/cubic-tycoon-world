using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Top-right BUILD HUD button (B shortcut) and full 4-category Industrial Build Menu:
    /// 0: Machine        -> Station d'Amélioration (15 Bois + 5 Pierre) | Four à Énergie (20 Pierre + 15 Cuivre + 10 Fer)
    /// 1: Automatisation -> Pipe_Item x4 (4 Cuivre + 4 Fer) | Pipe_Energy x4 (4 Cuivre + 2 Charbon) | Pipe_Fluid x4 (4 Fer + 4 Pierre)
    /// 2: Stockage       -> Petit Coffre (10 Bois, 6 slots)
    /// 3: Énergie        -> Générateur Charbon (15 Pierre + 10 Fer) | Panneau Solaire (10 Cuivre + 10 Fer + 5 Diamant) | Éolienne (20 Fer + 15 Bois + 5 Cuivre)
    /// </summary>
    public class BuildMenuManager : MonoBehaviour
    {
        // --- Machine Tab ---
        public static readonly List<ResourceCost> UpgradeStationCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 15),
            new ResourceCost(ResourceType.Stone, 5)
        };

        public static readonly List<ResourceCost> ElectricFurnaceCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Stone, 20),
            new ResourceCost(ResourceType.CopperIngot, 15),
            new ResourceCost(ResourceType.IronIngot, 10)
        };

        public static readonly List<ResourceCost> OreCrusherCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 20),
            new ResourceCost(ResourceType.CopperIngot, 10),
            new ResourceCost(ResourceType.SteelIngot, 5)
        };

        public static readonly List<ResourceCost> CoalFurnaceCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Stone, 12),
            new ResourceCost(ResourceType.Wood, 4)
        };

        public static readonly List<ResourceCost> WoodCutterCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 15),
            new ResourceCost(ResourceType.IronIngot, 8)
        };

        public static readonly List<ResourceCost> StoneCutterCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Stone, 15),
            new ResourceCost(ResourceType.IronIngot, 8),
            new ResourceCost(ResourceType.CopperIngot, 2)
        };

        // --- Automatisation Tab (Physical LaserIO Nodes & Wrench + Create Sawmill + Chickens/Roost + AE2) ---
        public static readonly List<ResourceCost> LaserNodeCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.CopperIngot, 4),
            new ResourceCost(ResourceType.IronIngot, 4),
            new ResourceCost(ResourceType.Glass, 2)
        };

        public static readonly List<ResourceCost> LaserWrenchCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 6),
            new ResourceCost(ResourceType.CopperIngot, 4)
        };

        public static readonly List<ResourceCost> AutoSawmillCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 25),
            new ResourceCost(ResourceType.IronIngot, 15),
            new ResourceCost(ResourceType.SteelIngot, 5)
        };

        public static readonly List<ResourceCost> RoostSingleCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 15),
            new ResourceCost(ResourceType.IronIngot, 5)
        };

        public static readonly List<ResourceCost> RoostBreederCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 20),
            new ResourceCost(ResourceType.IronIngot, 10)
        };

        public static readonly List<ResourceCost> ChickenIncubatorCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 12),
            new ResourceCost(ResourceType.Stone, 8),
            new ResourceCost(ResourceType.CopperIngot, 4)
        };

        public static readonly List<ResourceCost> ChickenBreederCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 16),
            new ResourceCost(ResourceType.Stone, 8),
            new ResourceCost(ResourceType.IronIngot, 4)
        };

        public static readonly List<ResourceCost> RoostCollectorCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.SteelIngot, 15),
            new ResourceCost(ResourceType.Diamond, 5)
        };

        // --- AE2 Digital Storage & Passive Automation Recipes ---
        public static readonly List<ResourceCost> AEControllerCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.SteelIngot, 20),
            new ResourceCost(ResourceType.Diamond, 10),
            new ResourceCost(ResourceType.CopperIngot, 10)
        };

        public static readonly List<ResourceCost> AEDriveBayCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 15),
            new ResourceCost(ResourceType.SteelIngot, 10),
            new ResourceCost(ResourceType.Diamond, 5)
        };

        public static readonly List<ResourceCost> AETerminalCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 10),
            new ResourceCost(ResourceType.CopperIngot, 10),
            new ResourceCost(ResourceType.Diamond, 5)
        };

        public static readonly List<ResourceCost> AEImportBusCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 6),
            new ResourceCost(ResourceType.CopperIngot, 4)
        };

        public static readonly List<ResourceCost> AEExportBusCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.CopperIngot, 6),
            new ResourceCost(ResourceType.IronIngot, 4)
        };

        public static readonly List<ResourceCost> AEInterfaceCraftCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.SteelIngot, 8),
            new ResourceCost(ResourceType.Diamond, 4)
        };

        // --- Stockage Tab ---
        public static readonly List<ResourceCost> PetitCoffreCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 10)
        };

        public static readonly List<ResourceCost> WoodDrawerCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 12),
            new ResourceCost(ResourceType.Stone, 2)
        };

        public static readonly List<ResourceCost> FramedDrawerCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 8),
            new ResourceCost(ResourceType.Stone, 6),
            new ResourceCost(ResourceType.IronIngot, 2)
        };

        // --- Stage 42 CardAssembler & Multi-Slot SmeltingFactory (Mekanism 1..5 Slots) ---
        public static readonly List<ResourceCost> CardAssemblerCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 12),
            new ResourceCost(ResourceType.CopperIngot, 8),
            new ResourceCost(ResourceType.Glass, 4)
        };

        public static readonly List<ResourceCost> SmeltingFactoryCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 16),
            new ResourceCost(ResourceType.TungstenIngot, 8),
            new ResourceCost(ResourceType.Glass, 4)
        };

        // --- Stage 43 Hydraulic System (WaterPump) ---
        public static readonly List<ResourceCost> WaterPumpCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.CopperIngot, 10),
            new ResourceCost(ResourceType.IronIngot, 6),
            new ResourceCost(ResourceType.Glass, 4)
        };

        // --- Stage 46 Modular Architectural Construction Tool (BuildWrench) ---
        public static readonly List<ResourceCost> BuildWrenchCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 4),
            new ResourceCost(ResourceType.Wood, 4),
            new ResourceCost(ResourceType.Stone, 2)
        };

        public static readonly List<ResourceCost> DrawerCardCopperCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.CopperIngot, 6),
            new ResourceCost(ResourceType.Wood, 4)
        };

        public static readonly List<ResourceCost> DrawerCardIronCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 6),
            new ResourceCost(ResourceType.CopperIngot, 2),
            new ResourceCost(ResourceType.Glass, 2)
        };

        public static readonly List<ResourceCost> DrawerCardDiamondCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Diamond, 4),
            new ResourceCost(ResourceType.IronIngot, 4),
            new ResourceCost(ResourceType.Glass, 2)
        };

        // --- Énergie Tab (strictly smelted ingots!) ---
        public static readonly List<ResourceCost> CoalGenCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Stone, 15),
            new ResourceCost(ResourceType.IronIngot, 10)
        };

        public static readonly List<ResourceCost> SolarGenCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.CopperIngot, 10),
            new ResourceCost(ResourceType.IronIngot, 10),
            new ResourceCost(ResourceType.Diamond, 5)
        };

        public static readonly List<ResourceCost> WindGenCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 20),
            new ResourceCost(ResourceType.Wood, 15),
            new ResourceCost(ResourceType.CopperIngot, 5)
        };

        public static readonly List<ResourceCost> WaterWheelCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 20),
            new ResourceCost(ResourceType.Stone, 10),
            new ResourceCost(ResourceType.IronIngot, 5)
        };

        [Header("Core References")]
        public InventorySystem inventory;
        public BuildPlacementController placementController;
        public PlayerMining playerMining;

        [Header("Top-Right HUD Button")]
        public Button openBuildButton;

        [Header("Build Overlay Panel")]
        public GameObject buildMenuPanel;
        public Button closeBuildButton;

        [Header("Inventory Scanner Header UI")]
        public Button scanInventoryButton;
        public Text scanInventoryButtonLabel;
        public Text scanFeedbackText;
        public Image scanFeedbackBackground;

        [Header("4 Category Tabs (0:Machine, 1:Automatisation, 2:Stockage, 3:Énergie)")]
        public Button[] tabButtons;
        public Image[] tabBackgrounds;
        public GameObject[] tabPages;

        [Header("Custom Cel-Shaded UI Theme Sprites (9-Slice)")]
        public Sprite tabNormalSprite;
        public Sprite tabSelectedSprite;
        public Sprite cardNormalSprite;
        public Sprite cardSelectedSprite;
        public Sprite buildBtnReadySprite;
        public Sprite buildBtnLockedSprite;
        public Image[] tabGlowBars;

        [Header("Tab 0 — Machine")]
        public Text stationCostText;
        public Button placeStationButton;
        public Text placeStationButtonLabel;
        public Text furnaceCostText;
        public Button placeFurnaceButton;
        public Text placeFurnaceButtonLabel;
        public Text crusherCostText;
        public Button placeCrusherButton;
        public Text placeCrusherButtonLabel;
        public Text coalFurnaceCostText;
        public Button placeCoalFurnaceButton;
        public Text placeCoalFurnaceButtonLabel;
        public Text woodCutterCostText;
        public Button placeWoodCutterButton;
        public Text placeWoodCutterButtonLabel;
        public Text stoneCutterCostText;
        public Button placeStoneCutterButton;
        public Text placeStoneCutterButtonLabel;

        [Header("Tab 1 — Automatisation (LaserIO Nodes & Wrench + Create + Roost + AE2)")]
        public Text laserNodeCostText;
        public Button placeLaserNodeButton;
        public Text placeLaserNodeButtonLabel;
        public Text laserWrenchCostText;
        public Button craftLaserWrenchButton;
        public Text craftLaserWrenchButtonLabel;
        public Text buildWrenchCostText;
        public Button craftBuildWrenchButton;
        public Text craftBuildWrenchButtonLabel;
        public Text sawmillCostText;
        public Button placeSawmillButton;
        public Text placeSawmillButtonLabel;
        public Text roostSingleCostText;
        public Button placeRoostSingleButton;
        public Text placeRoostSingleButtonLabel;
        public Text roostBreederCostText;
        public Button placeRoostBreederButton;
        public Text placeRoostBreederButtonLabel;
        public Text chickenIncubatorCostText;
        public Button placeChickenIncubatorButton;
        public Text placeChickenIncubatorButtonLabel;
        public Text chickenBreederCostText;
        public Button placeChickenBreederButton;
        public Text placeChickenBreederButtonLabel;
        public Text roostCollectorCostText;
        public Button placeRoostCollectorButton;
        public Text placeRoostCollectorButtonLabel;
        public Text aeControllerCostText;
        public Button placeAEControllerButton;
        public Text placeAEControllerButtonLabel;
        public Text aeDriveBayCostText;
        public Button placeAEDriveBayButton;
        public Text placeAEDriveBayButtonLabel;
        public Text aeTerminalCostText;
        public Button placeAETerminalButton;
        public Text placeAETerminalButtonLabel;
        public Text aeImportBusCostText;
        public Button placeAEImportBusButton;
        public Text placeAEImportBusButtonLabel;
        public Text aeExportBusCostText;
        public Button placeAEExportBusButton;
        public Text placeAEExportBusButtonLabel;
        public Text aeInterfaceCostText;
        public Button placeAEInterfaceButton;
        public Text placeAEInterfaceButtonLabel;

        [Header("Tab 2 — Stockage")]
        public Text chestCostText;
        public Button placeChestButton;
        public Text placeChestButtonLabel;
        public Text woodDrawerCostText;
        public Button placeWoodDrawerButton;
        public Text placeWoodDrawerButtonLabel;
        public Text framedDrawerCostText;
        public Button placeFramedDrawerButton;
        public Text placeFramedDrawerButtonLabel;
        public Text cardAssemblerCostText;
        public Button placeCardAssemblerButton;
        public Text placeCardAssemblerButtonLabel;
        public Text smeltingFactoryCostText;
        public Button placeSmeltingFactoryButton;
        public Text placeSmeltingFactoryButtonLabel;
        public Text waterPumpCostText;
        public Button placeWaterPumpButton;
        public Text placeWaterPumpButtonLabel;
        public Text drawerCardCopperCostText;
        public Button craftDrawerCardCopperButton;
        public Text craftDrawerCardCopperButtonLabel;
        public Text drawerCardIronCostText;
        public Button craftDrawerCardIronButton;
        public Text craftDrawerCardIronButtonLabel;
        public Text drawerCardDiamondCostText;
        public Button craftDrawerCardDiamondButton;
        public Text craftDrawerCardDiamondButtonLabel;

        [Header("Tab 3 — Énergie")]
        public Text coalGenCostText;
        public Button placeCoalGenButton;
        public Text placeCoalGenButtonLabel;
        public Text solarGenCostText;
        public Button placeSolarGenButton;
        public Text placeSolarGenButtonLabel;
        public Text windGenCostText;
        public Button placeWindGenButton;
        public Text placeWindGenButtonLabel;
        public Text waterWheelCostText;
        public Button placeWaterWheelButton;
        public Text placeWaterWheelButtonLabel;

        public static BuildMenuManager Instance { get; private set; }

        public bool IsBuildMenuOpen => buildMenuPanel != null && buildMenuPanel.activeSelf;
        public int ActiveTabIndex { get; private set; } = 0;
        public int SelectedCardIndex => _selectedCardIndex;

        private static readonly Color TabActiveColor = new Color(0.98f, 0.72f, 0.14f, 1.0f);
        private static readonly Color TabIdleColor   = new Color(0.16f, 0.24f, 0.38f, 0.94f);
        private static readonly Color BtnReadyColor  = new Color(0.18f, 0.76f, 0.34f, 1.0f);
        private static readonly Color BtnLockedColor = new Color(0.32f, 0.35f, 0.42f, 0.85f);
        private static readonly Color FeedbackIdleColor  = new Color(0.08f, 0.16f, 0.26f, 0.92f);
        private static readonly Color FeedbackFlashColor = new Color(0.12f, 0.48f, 0.38f, 0.98f);

        private static readonly ResourceType[] ScanDisplayOrder =
        {
            ResourceType.Wood,
            ResourceType.Stone,
            ResourceType.Coal,
            ResourceType.RawCopper,
            ResourceType.RawIron,
            ResourceType.CopperIngot,
            ResourceType.IronIngot,
            ResourceType.SteelIngot,
            ResourceType.Diamond,
            ResourceType.CopperDust,
            ResourceType.IronDust
        };

        private readonly Dictionary<ResourceType, int> _scannedTotals = new Dictionary<ResourceType, int>();
        private bool _lastScanIncludedAE;
        private AudioSource _audioSource;
        private AudioClip _scanChimeClip;
        private float _feedbackFlashTimer;

        // Keyboard Navigation & Smooth Scroll state (PC & iPhone Bluetooth keyboard)
        private readonly List<RectTransform> _activeTabCards = new List<RectTransform>(16);
        private readonly List<Button> _activeTabCardButtons = new List<Button>(16);
        private ScrollRect _activeTabScrollRect;
        private int _selectedCardIndex = -1;
        private RectTransform _highlightedCard;
        private Outline _highlightedOutline;
        private Color _savedOutlineColor;
        private Vector2 _savedOutlineDistance;
        private bool _createdHighlightOutline;
        private float _arrowHoldTimer;
        private int _arrowHoldDir;
        private bool _isLerpScrolling;
        private float _targetScrollNorm = 1f;

        private const float KEYBOARD_SCROLL_SPEED_PX = 440f;
        private const float KEYBOARD_HOLD_DELAY = 0.22f;
        private static readonly Color HighlightBorderColor = new Color(0.18f, 0.94f, 1.0f, 1.0f);

        private void Awake()
        {
            Instance = this;
            ResolveReferences();
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.55f;
            _scanChimeClip = CreateScanChimeClip();
        }

        private void ResolveReferences()
        {
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (placementController == null) placementController = FindAnyObjectByType<BuildPlacementController>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();
        }

        private void Start()
        {
            ResolveReferences();

            if (openBuildButton != null) openBuildButton.onClick.AddListener(ToggleBuildMenu);
            if (closeBuildButton != null) closeBuildButton.onClick.AddListener(CloseBuildMenu);
            if (scanInventoryButton != null) scanInventoryButton.onClick.AddListener(() => ScanInventoryAndRefresh(true));

            if (tabButtons != null)
            {
                for (int i = 0; i < tabButtons.Length; i++)
                {
                    int captured = i;
                    if (tabButtons[i] != null)
                        tabButtons[i].onClick.AddListener(() => OnTabChanged(captured));
                }
            }

            // Tab 0 — Machine
            if (placeStationButton != null) placeStationButton.onClick.AddListener(() => TryStartPlace(BuildableKind.UpgradeStation));
            if (placeFurnaceButton != null) placeFurnaceButton.onClick.AddListener(() => TryStartPlace(BuildableKind.ElectricFurnace));
            if (placeCrusherButton != null) placeCrusherButton.onClick.AddListener(() => TryStartPlace(BuildableKind.OreCrusher));
            if (placeCoalFurnaceButton != null) placeCoalFurnaceButton.onClick.AddListener(() => TryStartPlace(BuildableKind.CoalFurnace));
            if (placeWoodCutterButton != null) placeWoodCutterButton.onClick.AddListener(() => TryStartPlace(BuildableKind.WoodCutter));
            if (placeStoneCutterButton != null) placeStoneCutterButton.onClick.AddListener(() => TryStartPlace(BuildableKind.StoneCutter));

            // Tab 1 — Automatisation (LaserIO Nodes & Wrench + Create + Roost + AE2)
            if (placeLaserNodeButton != null) placeLaserNodeButton.onClick.AddListener(() => TryStartPlace(BuildableKind.LaserNode));
            if (craftLaserWrenchButton != null) craftLaserWrenchButton.onClick.AddListener(() => TryCraftLaserWrench());
            if (craftBuildWrenchButton != null) craftBuildWrenchButton.onClick.AddListener(() => TryCraftBuildWrench());
            if (placeSawmillButton != null) placeSawmillButton.onClick.AddListener(() => TryStartPlace(BuildableKind.AutoSawmill));
            if (placeRoostSingleButton != null) placeRoostSingleButton.onClick.AddListener(() => TryStartPlace(BuildableKind.RoostSingle));
            if (placeRoostBreederButton != null) placeRoostBreederButton.onClick.AddListener(() => TryStartPlace(BuildableKind.RoostBreeder));
            if (placeChickenIncubatorButton != null) placeChickenIncubatorButton.onClick.AddListener(() => TryStartPlace(BuildableKind.ChickenIncubator));
            if (placeChickenBreederButton != null) placeChickenBreederButton.onClick.AddListener(() => TryStartPlace(BuildableKind.ChickenBreeder));
            if (placeRoostCollectorButton != null) placeRoostCollectorButton.onClick.AddListener(() => TryStartPlace(BuildableKind.RoostCollector));
            if (placeAEControllerButton != null) placeAEControllerButton.onClick.AddListener(() => TryStartPlace(BuildableKind.AEController));
            if (placeAEDriveBayButton != null) placeAEDriveBayButton.onClick.AddListener(() => TryStartPlace(BuildableKind.AEDriveBay));
            if (placeAETerminalButton != null) placeAETerminalButton.onClick.AddListener(() => TryStartPlace(BuildableKind.AETerminal));
            if (placeAEImportBusButton != null) placeAEImportBusButton.onClick.AddListener(() => TryStartPlace(BuildableKind.AEImportBus));
            if (placeAEExportBusButton != null) placeAEExportBusButton.onClick.AddListener(() => TryStartPlace(BuildableKind.AEExportBus));
            if (placeAEInterfaceButton != null) placeAEInterfaceButton.onClick.AddListener(() => TryStartPlace(BuildableKind.AEInterfaceCraft));

            // Tab 2 — Stockage
            if (placeChestButton != null) placeChestButton.onClick.AddListener(() => TryStartPlace(BuildableKind.SmallChest));
            if (placeWoodDrawerButton != null) placeWoodDrawerButton.onClick.AddListener(() => TryStartPlace(BuildableKind.WoodDrawer));
            if (placeFramedDrawerButton != null) placeFramedDrawerButton.onClick.AddListener(() => TryStartPlace(BuildableKind.FramedDrawer));
            if (placeCardAssemblerButton != null) placeCardAssemblerButton.onClick.AddListener(() => TryStartPlace(BuildableKind.CardAssembler));
            if (placeSmeltingFactoryButton != null) placeSmeltingFactoryButton.onClick.AddListener(() => TryStartPlace(BuildableKind.SmeltingFactory));
            if (placeWaterPumpButton != null) placeWaterPumpButton.onClick.AddListener(() => TryStartPlace(BuildableKind.WaterPump));
            if (craftDrawerCardCopperButton != null) craftDrawerCardCopperButton.onClick.AddListener(() => TryCraftDrawerCard(ResourceType.DrawerCardCopper));
            if (craftDrawerCardIronButton != null) craftDrawerCardIronButton.onClick.AddListener(() => TryCraftDrawerCard(ResourceType.DrawerCardIron));
            if (craftDrawerCardDiamondButton != null) craftDrawerCardDiamondButton.onClick.AddListener(() => TryCraftDrawerCard(ResourceType.DrawerCardDiamond));

            // Tab 3 — Énergie
            if (placeCoalGenButton != null) placeCoalGenButton.onClick.AddListener(() => TryStartPlace(BuildableKind.CoalGenerator));
            if (placeSolarGenButton != null) placeSolarGenButton.onClick.AddListener(() => TryStartPlace(BuildableKind.SolarGenerator));
            if (placeWindGenButton != null) placeWindGenButton.onClick.AddListener(() => TryStartPlace(BuildableKind.WindGenerator));
            if (placeWaterWheelButton != null) placeWaterWheelButton.onClick.AddListener(() => TryStartPlace(BuildableKind.WaterWheel));

            if (inventory != null) inventory.OnInventoryChanged += OnInventoryChangedHandler;
            UIScaleManager.OnUIScaleChanged += HandleUIScaleChanged;
            if (buildMenuPanel != null) buildMenuPanel.SetActive(false);
            OnTabChanged(0);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (inventory != null) inventory.OnInventoryChanged -= OnInventoryChangedHandler;
            UIScaleManager.OnUIScaleChanged -= HandleUIScaleChanged;
        }

        private void HandleUIScaleChanged(UIScaleManager mgr)
        {
            RefreshUI();
            if (IsBuildMenuOpen)
            {
                RebuildActiveTabCards();
                if (_activeTabScrollRect != null && _activeTabScrollRect.content != null)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_activeTabScrollRect.content);
            }
        }

        private void OnInventoryChangedHandler()
        {
            ScanInventoryAndRefresh(false);
            if (IsBuildMenuOpen) RebuildActiveTabCards();
        }

        private void Update()
        {
            if (_feedbackFlashTimer > 0f && scanFeedbackBackground != null)
            {
                _feedbackFlashTimer = Mathf.Max(0f, _feedbackFlashTimer - Time.unscaledDeltaTime);
                float t = _feedbackFlashTimer / 0.55f;
                scanFeedbackBackground.color = Color.Lerp(FeedbackIdleColor, FeedbackFlashColor, t);
            }

            if (MainMenuController.IsBlockingGameplay) return;

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.bKey.wasPressedThisFrame)
                {
                    if (placementController != null && placementController.IsPlacing)
                        placementController.CancelPlacement();
                    ToggleBuildMenu();
                    return;
                }
                else if (IsBuildMenuOpen && kb.escapeKey.wasPressedThisFrame)
                {
                    CloseBuildMenu();
                    return;
                }

                if (IsBuildMenuOpen)
                {
                    HandleKeyboardNavigation(kb);
                }
            }

            // Smooth ScrollRect animation triggered by Up/Down single-step card selection
            if (IsBuildMenuOpen && _isLerpScrolling && _activeTabScrollRect != null)
            {
                // Yield immediately to mouse wheel or touch drag so keyboard never fights manual scroll
                Mouse mouse = Mouse.current;
                if ((mouse != null && Mathf.Abs(mouse.scroll.ReadValue().y) > 0.01f) ||
                    (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed))
                {
                    _isLerpScrolling = false;
                }
                else
                {
                    float cur = _activeTabScrollRect.verticalNormalizedPosition;
                    float next = Mathf.MoveTowards(cur, _targetScrollNorm, Time.unscaledDeltaTime * 5.5f);
                    _activeTabScrollRect.verticalNormalizedPosition = next;
                    if (Mathf.Abs(next - _targetScrollNorm) < 0.002f)
                    {
                        _activeTabScrollRect.verticalNormalizedPosition = _targetScrollNorm;
                        _isLerpScrolling = false;
                    }
                }
            }
        }

        private void HandleKeyboardNavigation(Keyboard kb)
        {
            // Prevent Unity EventSystem default Enter/Space trigger on header Close/Tab buttons
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }

            // 1. Switch tabs cleanly with LeftArrow / RightArrow
            if (tabPages != null && tabPages.Length > 1)
            {
                if (kb.rightArrowKey.wasPressedThisFrame)
                {
                    OnTabChanged((ActiveTabIndex + 1) % tabPages.Length);
                    return;
                }
                if (kb.leftArrowKey.wasPressedThisFrame)
                {
                    OnTabChanged((ActiveTabIndex - 1 + tabPages.Length) % tabPages.Length);
                    return;
                }
            }

            // 2. UpArrow / DownArrow: tap steps highlighted card & auto-centers ScrollRect; hold scrolls smoothly!
            bool upDown = kb.upArrowKey.wasPressedThisFrame;
            bool downDown = kb.downArrowKey.wasPressedThisFrame;
            bool upHeld = kb.upArrowKey.isPressed;
            bool downHeld = kb.downArrowKey.isPressed;

            if (upDown)
            {
                _arrowHoldDir = -1;
                _arrowHoldTimer = 0f;
                StepKeyboardSelection(-1);
            }
            else if (downDown)
            {
                _arrowHoldDir = 1;
                _arrowHoldTimer = 0f;
                StepKeyboardSelection(1);
            }
            else if ((upHeld && !downHeld) || (downHeld && !upHeld))
            {
                int dir = downHeld ? 1 : -1;
                if (dir != _arrowHoldDir)
                {
                    _arrowHoldDir = dir;
                    _arrowHoldTimer = 0f;
                }
                _arrowHoldTimer += Time.unscaledDeltaTime;
                if (_arrowHoldTimer >= KEYBOARD_HOLD_DELAY)
                {
                    _isLerpScrolling = false;
                    float scrollDeltaPx = dir * KEYBOARD_SCROLL_SPEED_PX * Time.unscaledDeltaTime;
                    if (_activeTabScrollRect != null && CanActiveScrollRectScroll())
                    {
                        ScrollActiveTabByPixels(scrollDeltaPx);
                        SyncSelectionToScrollPosition();
                    }
                    else
                    {
                        // Non-scrollable tab (e.g. Energy / Storage): step cards periodically on hold
                        _arrowHoldTimer = KEYBOARD_HOLD_DELAY - 0.16f;
                        StepKeyboardSelection(dir);
                    }
                }
            }
            else
            {
                _arrowHoldDir = 0;
                _arrowHoldTimer = 0f;
            }

            // 3. Confirm selected card with Enter / NumpadEnter / Space
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
            {
                ConfirmSelectedKeyboardCard();
            }
        }

        private void RebuildActiveTabCards()
        {
            ClearCardHighlight();
            _activeTabCards.Clear();
            _activeTabCardButtons.Clear();
            _activeTabScrollRect = null;
            _selectedCardIndex = -1;
            _isLerpScrolling = false;

            if (tabPages == null || ActiveTabIndex < 0 || ActiveTabIndex >= tabPages.Length) return;
            GameObject page = tabPages[ActiveTabIndex];
            if (page == null) return;

            _activeTabScrollRect = page.GetComponentInChildren<ScrollRect>(true);
            Transform cardContainer = (_activeTabScrollRect != null && _activeTabScrollRect.content != null)
                ? _activeTabScrollRect.content
                : page.transform;

            for (int i = 0; i < cardContainer.childCount; i++)
            {
                Transform child = cardContainer.GetChild(i);
                if (child == null || !child.gameObject.activeSelf) continue;
                var rt = child as RectTransform;
                var btn = child.GetComponentInChildren<Button>(true);
                if (rt != null && btn != null)
                {
                    _activeTabCards.Add(rt);
                    _activeTabCardButtons.Add(btn);
                }
            }

            if (_activeTabScrollRect != null)
            {
                Canvas.ForceUpdateCanvases();
                if (_activeTabScrollRect.content != null)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_activeTabScrollRect.content);
                _activeTabScrollRect.verticalNormalizedPosition = 1f;
                _targetScrollNorm = 1f;
            }

            if (_activeTabCards.Count > 0)
            {
                SetSelectedCardIndex(0, scrollIntoView: false);
            }
        }

        public void StepKeyboardSelection(int delta)
        {
            if (_activeTabCards.Count == 0) RebuildActiveTabCards();
            if (_activeTabCards.Count == 0) return;

            int next = _selectedCardIndex < 0 ? 0 : Mathf.Clamp(_selectedCardIndex + delta, 0, _activeTabCards.Count - 1);
            SetSelectedCardIndex(next, scrollIntoView: true);
        }

        public void ScrollActiveTabByPixels(float deltaPixelsDown)
        {
            if (_activeTabScrollRect == null || _activeTabScrollRect.content == null || _activeTabScrollRect.viewport == null)
                return;

            float contentH = _activeTabScrollRect.content.rect.height;
            float viewportH = _activeTabScrollRect.viewport.rect.height;
            float scrollable = contentH - viewportH;
            if (scrollable <= 1f) return;

            float normDelta = deltaPixelsDown / scrollable;
            float next = Mathf.Clamp01(_activeTabScrollRect.verticalNormalizedPosition - normDelta);
            _activeTabScrollRect.verticalNormalizedPosition = next;
            _targetScrollNorm = next;
        }

        public bool ConfirmSelectedKeyboardCard()
        {
            if (_selectedCardIndex < 0 || _selectedCardIndex >= _activeTabCardButtons.Count) return false;
            Button btn = _activeTabCardButtons[_selectedCardIndex];
            if (btn == null) return false;
            if (!btn.interactable)
            {
                if (playerMining != null)
                    playerMining.ShowExternalToast("Ressources insuffisantes !", new Color(1f, 0.38f, 0.30f));
                return false;
            }
            btn.onClick.Invoke();
            return true;
        }

        private bool CanActiveScrollRectScroll()
        {
            if (_activeTabScrollRect == null || _activeTabScrollRect.content == null || _activeTabScrollRect.viewport == null)
                return false;
            return (_activeTabScrollRect.content.rect.height - _activeTabScrollRect.viewport.rect.height) > 4f;
        }

        private void SetSelectedCardIndex(int index, bool scrollIntoView)
        {
            if (index < 0 || index >= _activeTabCards.Count) return;
            _selectedCardIndex = index;
            ApplyCardHighlight(_activeTabCards[index]);

            if (scrollIntoView && CanActiveScrollRectScroll())
            {
                float contentH = _activeTabScrollRect.content.rect.height;
                float viewportH = _activeTabScrollRect.viewport.rect.height;
                float scrollable = contentH - viewportH;

                RectTransform cardRt = _activeTabCards[index];
                // Distance from top of content to card vertical center
                float cardCenterFromTop = -cardRt.anchoredPosition.y + cardRt.rect.height * (cardRt.pivot.y - 0.5f);
                float desiredTop = Mathf.Clamp(cardCenterFromTop - viewportH * 0.5f, 0f, scrollable);
                _targetScrollNorm = 1f - (desiredTop / scrollable);
                _isLerpScrolling = true;
            }
        }

        private void SyncSelectionToScrollPosition()
        {
            if (_activeTabCards.Count == 0 || !CanActiveScrollRectScroll()) return;
            float norm = _activeTabScrollRect.verticalNormalizedPosition;
            int idx = Mathf.Clamp(Mathf.RoundToInt((1f - norm) * (_activeTabCards.Count - 1)), 0, _activeTabCards.Count - 1);
            if (idx != _selectedCardIndex)
            {
                _selectedCardIndex = idx;
                ApplyCardHighlight(_activeTabCards[idx]);
            }
        }

        private void ApplyCardHighlight(RectTransform cardRt)
        {
            ClearCardHighlight();
            if (cardRt == null) return;

            _highlightedCard = cardRt;
            if (cardSelectedSprite != null)
            {
                var bgImg = cardRt.GetComponent<Image>();
                if (bgImg != null)
                {
                    bgImg.sprite = cardSelectedSprite;
                    bgImg.type = Image.Type.Sliced;
                    bgImg.pixelsPerUnitMultiplier = 2.2f;
                    bgImg.color = Color.white;
                }
            }

            _highlightedOutline = cardRt.GetComponent<Outline>();
            if (_highlightedOutline != null)
            {
                _createdHighlightOutline = false;
                _savedOutlineColor = _highlightedOutline.effectColor;
                _savedOutlineDistance = _highlightedOutline.effectDistance;
            }
            else if (cardSelectedSprite == null)
            {
                _createdHighlightOutline = true;
                _highlightedOutline = cardRt.gameObject.AddComponent<Outline>();
            }
            if (_highlightedOutline != null && cardSelectedSprite == null)
            {
                _highlightedOutline.effectColor = HighlightBorderColor;
                _highlightedOutline.effectDistance = new Vector2(3.5f, -3.5f);
            }
        }

        private void ClearCardHighlight()
        {
            if (_highlightedCard != null && cardNormalSprite != null)
            {
                var bgImg = _highlightedCard.GetComponent<Image>();
                if (bgImg != null)
                {
                    bgImg.sprite = cardNormalSprite;
                    bgImg.type = Image.Type.Sliced;
                    bgImg.pixelsPerUnitMultiplier = 2.2f;
                    bgImg.color = Color.white;
                }
            }
            if (_highlightedOutline != null)
            {
                if (_createdHighlightOutline)
                {
                    Destroy(_highlightedOutline);
                }
                else
                {
                    _highlightedOutline.effectColor = _savedOutlineColor;
                    _highlightedOutline.effectDistance = _savedOutlineDistance;
                }
            }
            _highlightedOutline = null;
            _highlightedCard = null;
            _createdHighlightOutline = false;
        }

        public void ToggleBuildMenu()
        {
            if (IsBuildMenuOpen) CloseBuildMenu();
            else OpenBuildMenu();
        }

        public void OpenBuildMenu()
        {
            ResolveReferences();
            if (buildMenuPanel == null) return;
            if (placementController != null && placementController.IsPlacing)
                placementController.CancelPlacement();

            SkillTreeManager.CloseAllMenusExcept(this);
            buildMenuPanel.SetActive(true);
            ScanInventoryAndRefresh(false);
            RebuildActiveTabCards();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void CloseBuildMenu()
        {
            if (buildMenuPanel == null || !buildMenuPanel.activeSelf) return;
            ClearCardHighlight();
            _isLerpScrolling = false;
            buildMenuPanel.SetActive(false);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void SelectTab(int index) => OnTabChanged(index);

        public void OnTabChanged(int index)
        {
            ResolveReferences();
            if (tabPages == null || index < 0 || index >= tabPages.Length) return;
            ActiveTabIndex = index;

            for (int i = 0; i < tabPages.Length; i++)
            {
                bool active = (i == index);
                if (tabPages[i] != null) tabPages[i].SetActive(active);
                if (tabBackgrounds != null && i < tabBackgrounds.Length && tabBackgrounds[i] != null)
                {
                    if (tabSelectedSprite != null && tabNormalSprite != null)
                    {
                        tabBackgrounds[i].sprite = active ? tabSelectedSprite : tabNormalSprite;
                        tabBackgrounds[i].type = Image.Type.Sliced;
                        tabBackgrounds[i].pixelsPerUnitMultiplier = 3.0f;
                        tabBackgrounds[i].color = Color.white;
                    }
                    else
                    {
                        tabBackgrounds[i].color = active ? TabActiveColor : TabIdleColor;
                    }
                    tabBackgrounds[i].transform.localScale = active ? new Vector3(1.06f, 1.06f, 1f) : Vector3.one;
                }
                if (tabGlowBars != null && i < tabGlowBars.Length && tabGlowBars[i] != null)
                {
                    tabGlowBars[i].gameObject.SetActive(active);
                }
            }
            ScanInventoryAndRefresh(false);
            if (IsBuildMenuOpen) RebuildActiveTabCards();
        }

        public static List<ResourceCost> GetCostsForBuildable(BuildableKind kind)
        {
            switch (kind)
            {
                case BuildableKind.UpgradeStation:  return UpgradeStationCosts;
                case BuildableKind.ElectricFurnace: return ElectricFurnaceCosts;
                case BuildableKind.OreCrusher:      return OreCrusherCosts;
                case BuildableKind.SmallChest:      return PetitCoffreCosts;
                case BuildableKind.CoalGenerator:   return CoalGenCosts;
                case BuildableKind.SolarGenerator:  return SolarGenCosts;
                case BuildableKind.WindGenerator:   return WindGenCosts;
                case BuildableKind.WaterWheel:      return WaterWheelCosts;
                case BuildableKind.AutoSawmill:     return AutoSawmillCosts;
                case BuildableKind.RoostSingle:     return RoostSingleCosts;
                case BuildableKind.RoostBreeder:    return RoostBreederCosts;
                case BuildableKind.RoostCollector:  return RoostCollectorCosts;
                case BuildableKind.AEController:     return AEControllerCosts;
                case BuildableKind.AEDriveBay:       return AEDriveBayCosts;
                case BuildableKind.AETerminal:       return AETerminalCosts;
                case BuildableKind.AEImportBus:      return AEImportBusCosts;
                case BuildableKind.AEExportBus:      return AEExportBusCosts;
                case BuildableKind.AEInterfaceCraft: return AEInterfaceCraftCosts;
                case BuildableKind.CoalFurnace:       return CoalFurnaceCosts;
                case BuildableKind.WoodCutter:        return WoodCutterCosts;
                case BuildableKind.StoneCutter:       return StoneCutterCosts;
                case BuildableKind.LaserNode:         return LaserNodeCosts;
                case BuildableKind.LaserAdvancedNode: return LaserNodeCosts;
                case BuildableKind.ChickenIncubator:  return ChickenIncubatorCosts;
                case BuildableKind.ChickenBreeder:    return ChickenBreederCosts;
                case BuildableKind.WoodDrawer:        return WoodDrawerCosts;
                case BuildableKind.FramedDrawer:      return FramedDrawerCosts;
                case BuildableKind.CardAssembler:     return CardAssemblerCosts;
                case BuildableKind.SmeltingFactory:   return SmeltingFactoryCosts;
                case BuildableKind.WaterPump:         return WaterPumpCosts;
                default:                              return PetitCoffreCosts;
            }
        }

        public bool TryStartPlaceUpgradeStation() => TryStartPlace(BuildableKind.UpgradeStation);
        public bool TryStartPlaceChest()          => TryStartPlace(BuildableKind.SmallChest);

        public bool TryCraftLaserWrench()
        {
            ResolveReferences();
            if (inventory == null) return false;
            if (!inventory.HasResourcesIncludingAE(LaserWrenchCosts))
            {
                if (playerMining != null) playerMining.ShowExternalToast("Ressources insuffisantes !", new Color(1f, 0.35f, 0.28f));
                ScanInventoryAndRefresh(false);
                return false;
            }
            if (!inventory.ConsumeResourcesIncludingAE(LaserWrenchCosts)) return false;
            if (!inventory.TryAddResource(ResourceType.LaserWrench, 1))
            {
                for (int i = 0; i < LaserWrenchCosts.Count; i++)
                    inventory.TryAddResource(LaserWrenchCosts[i].resourceType, LaserWrenchCosts[i].amount);
                if (playerMining != null) playerMining.ShowExternalToast("Inventaire plein ! Libérez 1 slot.", new Color(1f, 0.45f, 0.25f));
                return false;
            }
            SaveSystem.RequestImmediateSave();
            ScanInventoryAndRefresh(false);
            if (playerMining != null)
                playerMining.ShowExternalToast("Clé Laser fabriquée ! Équipez-la pour relier vos Nœuds.", new Color(0.22f, 0.94f, 1.0f));
            return true;
        }

        public bool TryCraftBuildWrench()
        {
            ResolveReferences();
            if (inventory == null) return false;
            if (!inventory.HasResourcesIncludingAE(BuildWrenchCosts))
            {
                if (playerMining != null) playerMining.ShowExternalToast("Ressources insuffisantes !", new Color(1f, 0.35f, 0.28f));
                ScanInventoryAndRefresh(false);
                return false;
            }
            if (!inventory.ConsumeResourcesIncludingAE(BuildWrenchCosts)) return false;
            if (!inventory.TryAddResource(ResourceType.BuildWrench, 1))
            {
                for (int i = 0; i < BuildWrenchCosts.Count; i++)
                    inventory.TryAddResource(BuildWrenchCosts[i].resourceType, BuildWrenchCosts[i].amount);
                if (playerMining != null) playerMining.ShowExternalToast("Inventaire plein ! Libérez 1 slot.", new Color(1f, 0.45f, 0.25f));
                return false;
            }
            SaveSystem.RequestImmediateSave();
            ScanInventoryAndRefresh(false);
            if (playerMining != null)
                playerMining.ShowExternalToast("Clé de Construction fabriquée ! Équipez-la pour bâtir sols, murs, portes & fenêtres.", new Color(0.98f, 0.80f, 0.18f));
            return true;
        }

        public bool TryCraftDrawerCard(ResourceType cardType)
        {
            ResolveReferences();
            if (inventory == null) return false;
            List<ResourceCost> costs = cardType == ResourceType.DrawerCardCopper ? DrawerCardCopperCosts
                : (cardType == ResourceType.DrawerCardIron ? DrawerCardIronCosts : DrawerCardDiamondCosts);
            if (!inventory.HasResourcesIncludingAE(costs))
            {
                if (playerMining != null) playerMining.ShowExternalToast("Ressources insuffisantes !", new Color(1f, 0.35f, 0.28f));
                ScanInventoryAndRefresh(false);
                return false;
            }
            if (!inventory.CanAddResource(cardType))
            {
                if (playerMining != null) playerMining.ShowExternalToast("Inventaire plein ! Libérez 1 slot.", new Color(1f, 0.45f, 0.25f));
                return false;
            }
            if (!inventory.ConsumeResourcesIncludingAE(costs)) return false;
            inventory.TryAddResource(cardType, 1);
            SaveSystem.RequestImmediateSave();
            ScanInventoryAndRefresh(false);
            if (playerMining != null)
                playerMining.ShowExternalToast($"+1 {ResourceNode.GetMaterialDisplayName(cardType)} fabriquée !", new Color(0.26f, 0.94f, 1.0f));
            return true;
        }

        public bool TryStartPlace(BuildableKind kind)
        {
            ResolveReferences();
            if (inventory == null || placementController == null) return false;
            var costs = GetCostsForBuildable(kind);
            if (!inventory.HasResourcesIncludingAE(costs))
            {
                if (playerMining != null) playerMining.ShowExternalToast("Ressources insuffisantes !", new Color(1f, 0.35f, 0.28f));
                ScanInventoryAndRefresh(false);
                return false;
            }
            CloseBuildMenu();
            return placementController.BeginPlacement(kind);
        }

        /// <summary>
        /// Explicitly rescans every unlocked slot of InventorySystem (plus the online AE2 digital network
        /// if connected), refreshes all build cards & buttons immediately, and updates the feedback banner.
        /// </summary>
        public string ScanInventoryAndRefresh(bool userTriggered = false)
        {
            ResolveReferences();
            if (inventory == null) return "";

            _lastScanIncludedAE = inventory.ScanAllResources(_scannedTotals, includeAE2: true);
            RefreshUI();

            string summary = BuildScanSummaryText(_scannedTotals, _lastScanIncludedAE);
            if (scanFeedbackText != null)
            {
                scanFeedbackText.text = summary;
            }

            if (userTriggered)
            {
                _feedbackFlashTimer = 0.55f;
                if (scanFeedbackBackground != null) scanFeedbackBackground.color = FeedbackFlashColor;
                if (_audioSource != null && _scanChimeClip != null) _audioSource.PlayOneShot(_scanChimeClip);
            }
            else if (scanFeedbackBackground != null && _feedbackFlashTimer <= 0f)
            {
                scanFeedbackBackground.color = FeedbackIdleColor;
            }

            return summary;
        }

        public int GetScannedCount(ResourceType type)
        {
            if (_scannedTotals.TryGetValue(type, out int count)) return count;
            return inventory != null ? inventory.GetResourceCountIncludingAE(type) : 0;
        }

        private bool HasScannedResources(List<ResourceCost> costs)
        {
            if (costs == null || costs.Count == 0) return true;
            for (int i = 0; i < costs.Count; i++)
            {
                if (costs[i].amount > 0 && GetScannedCount(costs[i].resourceType) < costs[i].amount)
                    return false;
            }
            return true;
        }

        private static string BuildScanSummaryText(Dictionary<ResourceType, int> totals, bool includedAE)
        {
            string prefix = includedAE ? "Inventaire + AE2 scannés : " : "Inventaire scanné : ";
            if (totals == null || totals.Count == 0)
                return prefix + "<color=#FFB366>aucune ressource détectée</color>";

            var shown = new List<string>(6);
            var visited = new HashSet<ResourceType>();
            int extraTypes = 0;

            for (int i = 0; i < ScanDisplayOrder.Length; i++)
            {
                ResourceType rt = ScanDisplayOrder[i];
                if (totals.TryGetValue(rt, out int qty) && qty > 0)
                {
                    visited.Add(rt);
                    if (shown.Count < 5)
                        shown.Add($"<b>{qty} {ResourceNode.GetMaterialDisplayName(rt)}</b>");
                    else
                        extraTypes++;
                }
            }

            foreach (var kv in totals)
            {
                if (kv.Value <= 0 || visited.Contains(kv.Key)) continue;
                if (shown.Count < 5)
                    shown.Add($"<b>{kv.Value} {ResourceNode.GetMaterialDisplayName(kv.Key)}</b>");
                else
                    extraTypes++;
            }

            if (shown.Count == 0)
                return prefix + "<color=#FFB366>aucune ressource détectée</color>";

            string joined = string.Join(", ", shown);
            if (extraTypes > 0) joined += $" (+{extraTypes} autres)";
            return prefix + "<color=#7CFFAE>" + joined + "</color> détectés";
        }

        private static AudioClip CreateScanChimeClip()
        {
            const int sr = 22050;
            int len = (int)(sr * 0.16f);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sr;
                float freq = t < 0.075f ? 880f : 1318.5f;
                float localT = t < 0.075f ? t : (t - 0.075f);
                float env = Mathf.Exp(-localT * 26f) * Mathf.Clamp01(localT / 0.005f);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.38f;
            }
            AudioClip clip = AudioClip.Create("ScanInventoryChime", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        public void RefreshUI()
        {
            ResolveReferences();
            if (inventory == null) return;
            _lastScanIncludedAE = inventory.ScanAllResources(_scannedTotals, includeAE2: true);

            // Tab 0 — Machine
            UpdateBuildableTile(UpgradeStationCosts, stationCostText, placeStationButton, placeStationButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(CoalFurnaceCosts, coalFurnaceCostText, placeCoalFurnaceButton, placeCoalFurnaceButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(WoodCutterCosts, woodCutterCostText, placeWoodCutterButton, placeWoodCutterButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(StoneCutterCosts, stoneCutterCostText, placeStoneCutterButton, placeStoneCutterButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(ElectricFurnaceCosts, furnaceCostText, placeFurnaceButton, placeFurnaceButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(OreCrusherCosts, crusherCostText, placeCrusherButton, placeCrusherButtonLabel, "CONSTRUIRE");

            // Tab 1 — Automatisation (LaserIO Nodes & Wrench + Create Sawmill + Chickens/Roost + AE2)
            UpdateBuildableTile(LaserNodeCosts, laserNodeCostText, placeLaserNodeButton, placeLaserNodeButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(LaserWrenchCosts, laserWrenchCostText, craftLaserWrenchButton, craftLaserWrenchButtonLabel, "FABRIQUER");
            UpdateBuildableTile(BuildWrenchCosts, buildWrenchCostText, craftBuildWrenchButton, craftBuildWrenchButtonLabel, "FABRIQUER");
            UpdateBuildableTile(AutoSawmillCosts, sawmillCostText, placeSawmillButton, placeSawmillButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(RoostSingleCosts, roostSingleCostText, placeRoostSingleButton, placeRoostSingleButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(RoostBreederCosts, roostBreederCostText, placeRoostBreederButton, placeRoostBreederButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(ChickenIncubatorCosts, chickenIncubatorCostText, placeChickenIncubatorButton, placeChickenIncubatorButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(ChickenBreederCosts, chickenBreederCostText, placeChickenBreederButton, placeChickenBreederButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(RoostCollectorCosts, roostCollectorCostText, placeRoostCollectorButton, placeRoostCollectorButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(AEControllerCosts, aeControllerCostText, placeAEControllerButton, placeAEControllerButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(AEDriveBayCosts, aeDriveBayCostText, placeAEDriveBayButton, placeAEDriveBayButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(AETerminalCosts, aeTerminalCostText, placeAETerminalButton, placeAETerminalButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(AEImportBusCosts, aeImportBusCostText, placeAEImportBusButton, placeAEImportBusButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(AEExportBusCosts, aeExportBusCostText, placeAEExportBusButton, placeAEExportBusButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(AEInterfaceCraftCosts, aeInterfaceCostText, placeAEInterfaceButton, placeAEInterfaceButtonLabel, "CONSTRUIRE");

            // Tab 2 — Stockage
            UpdateBuildableTile(PetitCoffreCosts, chestCostText, placeChestButton, placeChestButtonLabel, "CONSTRUIRE", "  •  6 cases");
            UpdateBuildableTile(WoodDrawerCosts, woodDrawerCostText, placeWoodDrawerButton, placeWoodDrawerButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(FramedDrawerCosts, framedDrawerCostText, placeFramedDrawerButton, placeFramedDrawerButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(CardAssemblerCosts, cardAssemblerCostText, placeCardAssemblerButton, placeCardAssemblerButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(SmeltingFactoryCosts, smeltingFactoryCostText, placeSmeltingFactoryButton, placeSmeltingFactoryButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(WaterPumpCosts, waterPumpCostText, placeWaterPumpButton, placeWaterPumpButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(DrawerCardCopperCosts, drawerCardCopperCostText, craftDrawerCardCopperButton, craftDrawerCardCopperButtonLabel, "FABRIQUER");
            UpdateBuildableTile(DrawerCardIronCosts, drawerCardIronCostText, craftDrawerCardIronButton, craftDrawerCardIronButtonLabel, "FABRIQUER");
            UpdateBuildableTile(DrawerCardDiamondCosts, drawerCardDiamondCostText, craftDrawerCardDiamondButton, craftDrawerCardDiamondButtonLabel, "FABRIQUER");

            // Tab 3 — Énergie
            UpdateBuildableTile(CoalGenCosts, coalGenCostText, placeCoalGenButton, placeCoalGenButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(SolarGenCosts, solarGenCostText, placeSolarGenButton, placeSolarGenButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(WindGenCosts, windGenCostText, placeWindGenButton, placeWindGenButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(WaterWheelCosts, waterWheelCostText, placeWaterWheelButton, placeWaterWheelButtonLabel, "CONSTRUIRE");
        }

        private void UpdateBuildableTile(List<ResourceCost> costs, Text costText, Button btn, Text btnLabel, string readyText, string suffix = "")
        {
            bool canAfford = HasScannedResources(costs);

            // Populate visual resource icon + colored counter pills when the card has a CostPills container!
            Transform pillsRow = null;
            if (costText != null && costText.transform.parent != null)
                pillsRow = costText.transform.parent.Find("CostPills");
            else if (btn != null && btn.transform.parent != null)
                pillsRow = btn.transform.parent.Find("InfoCol/CostPills") ?? btn.transform.parent.Find("CostPills");

            if (pillsRow != null && inventory != null && costs != null)
            {
                if (costText != null) costText.gameObject.SetActive(false);
                RefreshCostPills(pillsRow, costs);
            }
            else if (costText != null)
            {
                costText.gameObject.SetActive(true);
                costText.text = FormatCostLine(costs) + suffix;
            }

            if (btn != null)
            {
                btn.interactable = canAfford;
                var img = btn.GetComponent<Image>();
                if (img != null)
                {
                    if (buildBtnReadySprite != null)
                    {
                        img.sprite = canAfford ? buildBtnReadySprite : (buildBtnLockedSprite != null ? buildBtnLockedSprite : buildBtnReadySprite);
                        img.type = Image.Type.Sliced;
                        img.pixelsPerUnitMultiplier = 2.2f;
                        img.color = canAfford ? Color.white : new Color(0.52f, 0.56f, 0.64f, 0.88f);
                    }
                    else
                    {
                        img.color = canAfford ? BtnReadyColor : BtnLockedColor;
                    }
                }
            }
            if (btnLabel != null)
                btnLabel.text = canAfford ? readyText : "MANQUANT";
        }

        private void RefreshCostPills(Transform pillsRow, List<ResourceCost> costs)
        {
            var scaleMgr = UIScaleManager.Instance ?? UIScaleManager.EnsureInstance();
            float icoSize = scaleMgr != null ? scaleMgr.PillIconSize : 26f;
            int cntFontSize = scaleMgr != null ? scaleMgr.PillFontSize : 15;
            float pillHeight = scaleMgr != null ? scaleMgr.PillHeight : 32f;

            // Convert rigid single-row HorizontalLayoutGroup on CostPills to auto-wrapping FlowLayoutGroup
            // so 3-4 ingredient recipes wrap cleanly onto 2 rows in Large / Portrait mode!
            var oldHlg = pillsRow.GetComponent<HorizontalLayoutGroup>();
            if (oldHlg != null) DestroyImmediate(oldHlg);
            var flow = pillsRow.GetComponent<FlowLayoutGroup>();
            if (flow == null) flow = pillsRow.gameObject.AddComponent<FlowLayoutGroup>();
            flow.spacingX = 8f;
            flow.spacingY = 6f;
            flow.padding = new RectOffset(0, 0, 2, 2);

            int needed = costs.Count;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // Reuse existing pill children cleanly (0 GC churn on repeated refreshes!)
            for (int i = 0; i < needed; i++)
            {
                Transform pill = i < pillsRow.childCount ? pillsRow.GetChild(i) : null;
                if (pill == null)
                {
                    var go = new GameObject($"Pill_{i}", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                    go.transform.SetParent(pillsRow, false);
                    go.GetComponent<Image>().color = new Color(0.07f, 0.11f, 0.18f, 0.92f);
                    var hlg = go.GetComponent<HorizontalLayoutGroup>();
                    hlg.padding = new RectOffset(7, 9, 3, 3);
                    hlg.spacing = 6f;
                    hlg.childAlignment = TextAnchor.MiddleLeft;
                    hlg.childControlWidth = true;
                    hlg.childControlHeight = true;
                    hlg.childForceExpandWidth = false;
                    hlg.childForceExpandHeight = false;

                    var icoGo = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                    icoGo.transform.SetParent(go.transform, false);
                    var icoImg = icoGo.GetComponent<Image>();
                    icoImg.preserveAspect = true;
                    icoImg.raycastTarget = false;

                    var txtGo = new GameObject("Count", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
                    txtGo.transform.SetParent(go.transform, false);
                    var t = txtGo.GetComponent<Text>();
                    t.font = font;
                    t.fontStyle = FontStyle.Bold;
                    t.alignment = TextAnchor.MiddleLeft;
                    t.supportRichText = true;
                    t.horizontalOverflow = HorizontalWrapMode.Overflow;
                    t.verticalOverflow = VerticalWrapMode.Overflow;
                    t.raycastTarget = false;
                    pill = go.transform;
                }

                pill.gameObject.SetActive(true);
                var c = costs[i];
                int owned = GetScannedCount(c.resourceType);
                bool ok = owned >= c.amount;
                string countStr = $"{owned}/{c.amount}";

                // Dynamic UIScaleManager sizing on pill, icon & counter text (36x36 icons in Grand mode!)
                float estTextW = Mathf.Max(34f, countStr.Length * (cntFontSize * 0.66f) + 6f);
                float totalPillW = 16f + icoSize + 6f + estTextW;
                var ple = pill.GetComponent<LayoutElement>() ?? pill.gameObject.AddComponent<LayoutElement>();
                ple.minWidth = totalPillW;
                ple.preferredWidth = totalPillW;
                ple.minHeight = pillHeight;
                ple.preferredHeight = pillHeight;
                ple.flexibleWidth = 0f;
                if (pill is RectTransform pillRt) pillRt.sizeDelta = new Vector2(totalPillW, pillHeight);

                var iconTr = pill.Find("Icon");
                if (iconTr != null)
                {
                    if (iconTr is RectTransform irt) irt.sizeDelta = new Vector2(icoSize, icoSize);
                    var ile = iconTr.GetComponent<LayoutElement>() ?? iconTr.gameObject.AddComponent<LayoutElement>();
                    ile.minWidth = icoSize; ile.preferredWidth = icoSize;
                    ile.minHeight = icoSize; ile.preferredHeight = icoSize;
                    var iconImg = iconTr.GetComponent<Image>();
                    if (iconImg != null)
                    {
                        Sprite sp = inventory.GetIcon(c.resourceType);
                        iconImg.sprite = sp;
                        iconImg.color = sp != null ? Color.white : new Color(1f, 1f, 1f, 0.25f);
                    }
                }

                var cntTr = pill.Find("Count");
                if (cntTr != null)
                {
                    var tle = cntTr.GetComponent<LayoutElement>() ?? cntTr.gameObject.AddComponent<LayoutElement>();
                    tle.minWidth = estTextW; tle.preferredWidth = estTextW;
                    tle.minHeight = icoSize; tle.preferredHeight = icoSize;
                    var cntText = cntTr.GetComponent<Text>();
                    if (cntText != null)
                    {
                        cntText.fontSize = cntFontSize;
                        cntText.color = ok ? new Color(0.42f, 1.0f, 0.48f) : new Color(1.0f, 0.44f, 0.40f);
                        cntText.text = countStr;
                    }
                }
            }

            for (int i = needed; i < pillsRow.childCount; i++)
                pillsRow.GetChild(i).gameObject.SetActive(false);

            // Dynamic anti-overflow sizing for CostPills row + parent Card height & word-wrapping
            int approxRows = (needed >= 3 && scaleMgr != null && scaleMgr.EffectiveProfile == UIResolvedProfile.Large) ? 2 : 1;
            float pillsBlockH = approxRows * pillHeight + Mathf.Max(0, approxRows - 1) * 8f + 6f;
            var pillsLe = pillsRow.GetComponent<LayoutElement>() ?? pillsRow.gameObject.AddComponent<LayoutElement>();
            pillsLe.minHeight = pillsBlockH;
            pillsLe.preferredHeight = pillsBlockH;

            Transform cardRoot = pillsRow.parent;
            if (cardRoot != null && cardRoot.name.IndexOf("Info", System.StringComparison.OrdinalIgnoreCase) >= 0)
                cardRoot = cardRoot.parent;
            if (cardRoot != null && scaleMgr != null)
            {
                float cardH = Mathf.Max(scaleMgr.CardMinHeight, 68f + pillsBlockH + (approxRows > 1 ? 18f : 8f));
                var cardLe = cardRoot.GetComponent<LayoutElement>() ?? cardRoot.gameObject.AddComponent<LayoutElement>();
                cardLe.minHeight = cardH;
                cardLe.preferredHeight = cardH;
                foreach (var txt in cardRoot.GetComponentsInChildren<Text>(true))
                {
                    if (txt.transform.IsChildOf(pillsRow) || txt.GetComponentInParent<Button>() != null) continue;
                    txt.horizontalOverflow = HorizontalWrapMode.Wrap;
                    txt.verticalOverflow = VerticalWrapMode.Overflow;
                    if (txt.name.IndexOf("Title", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                        txt.name.IndexOf("Name", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        txt.fontSize = scaleMgr.CardTitleFontSize;
                    else if (txt.name.IndexOf("Desc", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                             txt.name.IndexOf("Sub", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        txt.fontSize = scaleMgr.CardDescFontSize;
                }
            }

            if (pillsRow is RectTransform prt)
                LayoutRebuilder.ForceRebuildLayoutImmediate(prt);
        }

        private string FormatCostLine(List<ResourceCost> costs)
        {
            if (costs == null || costs.Count == 0) return "";
            var parts = new string[costs.Count];
            for (int i = 0; i < costs.Count; i++)
            {
                var c = costs[i];
                int owned = GetScannedCount(c.resourceType);
                string hex = owned >= c.amount ? "#6DFF7C" : "#FF6E64";
                parts[i] = $"<color={hex}>{owned}/{c.amount} {ResourceNode.GetMaterialDisplayName(c.resourceType)}</color>";
            }
            return string.Join("  +  ", parts);
        }
    }
}
