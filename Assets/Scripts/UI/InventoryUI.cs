using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    public enum InventoryDisplayMode
    {
        Hidden = 0,
        MachineAttached = 1, // État A: Physically stacked inside DualWindowContainer (12px/8px below Machine/Chest)
        StandaloneBag = 2    // État B: Centered standalone SAC inventory with TRIER + 60x60 red FERMER (X)
    }

    /// <summary>
    /// Unified Nano Banana 3 Player Inventory & DualWindowContainer Architect:
    /// - Houses a single centered parent DualWindowContainer (VerticalLayoutGroup + Spacing 12px/8px +
    ///   Child Alignment UpperCenter + ContentSizeFitter Vertical PreferredSize) inside SafeAreaRoot.
    /// - When ANY Machine, StorageChest, or AE DriveBay opens, physically reparents its Window/Card as
    ///   Child 0 above InventoryPanel (Child 1) with synchronized exact width and zero empty gap.
    /// - Calls ResponsiveUIScaler.ClampToSafeArea after LayoutRebuilder so the top title & 60x60 red X
    ///   button NEVER overflow above SafeArea or top HUD bar, and the bottom never touches iOS Home bar.
    /// - Adapts automatically across iPhone 16e Portrait (5-6 cols, <=78% H), iPhone 16e Landscape
    ///   (8px compact margins, 1 wide horizontal row 8-10 cols), and Desktop PC (680px harmonized width).
    /// </summary>
    public class InventoryUI : MonoBehaviour
    {
        public static InventoryUI Instance { get; private set; }

        [Header("Core References")]
        public InventorySystem inventory;
        public MachineUIManager machineUI;
        public ChestUIManager chestUI;
        public AEUIManager aeUI;

        [Header("Nano Banana 3 Sprites")]
        public Sprite frameSprite;         // HUD_Machine_MechanicalFrame
        public Sprite slotNormalSprite;    // Inv_Slot_Normal
        public Sprite slotSelectedSprite;  // Inv_Slot_Selected
        public Sprite slotLockedSprite;    // Inv_Slot_Locked
        public Sprite sortButtonSprite;    // UI_Button_Secondary

        public InventoryDisplayMode CurrentMode { get; private set; } = InventoryDisplayMode.Hidden;
        public bool IsStandaloneOpen => CurrentMode == InventoryDisplayMode.StandaloneBag;
        public bool IsMachineAttachedOpen => CurrentMode == InventoryDisplayMode.MachineAttached;
        public RectTransform DualContainerRect => _dualContainerRt;
        public RectTransform PanelRect => _panelRt;
        public RectTransform ActiveMachineCardRect => _currentMachineCard;
        public int CurrentGridColumns => _currentColumns;
        public float CurrentSlotSize => _currentSlotSize;

        private Canvas _rootCanvas;
        private RectTransform _safeAreaRoot;
        private GameObject _hudHotbarGo;
        private GameObject _hudBagButtonGo;
        private bool _hotbarHiddenByUs;

        private GameObject _overlayRoot;
        private Image _backdropImg;
        private Button _backdropCloseBtn;

        // Unified vertical container holding [Machine/Chest Card (Child 0)] + [InventoryPanel (Child 1)]
        private RectTransform _dualContainerRt;
        private VerticalLayoutGroup _dualVlg;

        private RectTransform _panelRt;
        private LayoutElement _panelLe;
        private Image _panelFrameImg;
        private RectTransform _innerRt;
        private VerticalLayoutGroup _innerVlg;
        private LayoutElement _headerLe;

        private Text _titleText;
        private Text _subtitleText;
        private Button _sortButton;
        private Button _closeButton;
        private ScrollRect _scrollRect;
        private RectTransform _gridContentRt;
        private GridLayoutGroup _gridLayout;
        private ContentSizeFitter _gridCsf;

        private SlotView _pickaxeSlotView;
        private readonly List<SlotView> _resourceSlotViews = new List<SlotView>(InventorySystem.MAX_POSSIBLE_SLOTS - 1);

        private struct SlotView
        {
            public GameObject root;
            public Image frameImg;
            public Image hoverRimImg;
            public Image iconImg;
            public Text countText;
            public Button button;
            public DraggableSlotUI drag;
            public int resourceSlotIndex; // -1 for Pickaxe
        }

        private struct SavedCardState
        {
            public Transform originalParent;
            public int originalSiblingIndex;
            public Vector2 anchorMin;
            public Vector2 anchorMax;
            public Vector2 pivot;
            public Vector2 sizeDelta;
            public Vector2 anchoredPosition;
            public bool hadLayoutElement;
            public float prevMinW, prevPrefW, prevMinH, prevPrefH;
        }

        private readonly Dictionary<RectTransform, SavedCardState> _savedCards = new Dictionary<RectTransform, SavedCardState>();
        private RectTransform _currentMachineCard;
        private GameObject _currentOwnerPanel;
        private Vector2 _lastSafeSize;
        private int _lastUnlockedCount = -1;
        private int _currentColumns = 8;
        private float _currentSlotSize = 68f;
        private bool _isBuilt;

        public static InventoryUI EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<InventoryUI>(FindObjectsInactive.Include);
            if (Instance != null) return Instance;

            GameObject canvasGo = GameObject.Find("MobileHUD_Canvas");
            if (canvasGo != null)
                Instance = canvasGo.AddComponent<InventoryUI>();
            else
                Instance = new GameObject("InventoryUI").AddComponent<InventoryUI>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            ResolveReferences();
            ResolveSprites();
            ResponsiveUIScaler.EnsureInstance();
        }

        private void Start()
        {
            ResolveReferences();
            ResolveSprites();
            EnsureBuiltUI();

            if (inventory != null)
            {
                inventory.OnInventoryChanged += OnInventoryDataChanged;
                inventory.OnSelectedSlotChanged += OnSelectedSlotChanged;
            }
            UIScaleManager.OnUIScaleChanged += OnScaleChanged;
            ResponsiveUIScaler.OnLayoutMetricsChanged += OnResponsiveMetricsChanged;
        }

        private void OnDestroy()
        {
            RestoreMachineCardIfNeeded();
            SetFloatingHotbarHidden(false);
            if (inventory != null)
            {
                inventory.OnInventoryChanged -= OnInventoryDataChanged;
                inventory.OnSelectedSlotChanged -= OnSelectedSlotChanged;
            }
            UIScaleManager.OnUIScaleChanged -= OnScaleChanged;
            ResponsiveUIScaler.OnLayoutMetricsChanged -= OnResponsiveMetricsChanged;
            if (Instance == this) Instance = null;
        }

        private void ResolveReferences()
        {
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>(FindObjectsInactive.Include);
            if (machineUI == null) machineUI = FindAnyObjectByType<MachineUIManager>(FindObjectsInactive.Include);
            if (chestUI == null) chestUI = FindAnyObjectByType<ChestUIManager>(FindObjectsInactive.Include);
            if (aeUI == null) aeUI = FindAnyObjectByType<AEUIManager>(FindObjectsInactive.Include);

            if (_rootCanvas == null)
            {
                var go = GameObject.Find("MobileHUD_Canvas");
                if (go != null) _rootCanvas = go.GetComponent<Canvas>();
                if (_rootCanvas == null) _rootCanvas = FindAnyObjectByType<Canvas>();
            }
            if (_safeAreaRoot == null && _rootCanvas != null)
            {
                var t = _rootCanvas.transform.Find("SafeAreaRoot");
                _safeAreaRoot = (t != null ? t : _rootCanvas.transform) as RectTransform;
            }
            if (_hudHotbarGo == null && _safeAreaRoot != null)
            {
                var hb = _safeAreaRoot.Find("InventoryBar");
                if (hb != null) _hudHotbarGo = hb.gameObject;
            }
            if (_hudBagButtonGo == null && _safeAreaRoot != null)
            {
                var bb = _safeAreaRoot.Find("BagToggleButton");
                if (bb != null) _hudBagButtonGo = bb.gameObject;
            }
        }

        private void ResolveSprites()
        {
            var mh = MachineHUDController.FindOrGet();
            if (mh != null)
            {
                if (frameSprite == null) frameSprite = mh.mechanicalFrame;
                if (slotNormalSprite == null) slotNormalSprite = mh.slotNormalSprite;
                if (sortButtonSprite == null) sortButtonSprite = mh.btnActionNormal;
            }

            if (inventory != null && inventory.slotWidgets != null)
            {
                for (int i = 0; i < inventory.slotWidgets.Length; i++)
                {
                    var sw = inventory.slotWidgets[i];
                    if (sw == null) continue;
                    if (slotNormalSprite == null && sw.normalSlotSprite != null) slotNormalSprite = sw.normalSlotSprite;
                    if (slotSelectedSprite == null && sw.selectedSlotSprite != null) slotSelectedSprite = sw.selectedSlotSprite;
                    if (slotLockedSprite == null && sw.lockedSlotSprite != null) slotLockedSprite = sw.lockedSlotSprite;
                    break;
                }
            }
        }

        private void OnInventoryDataChanged()
        {
            if (CurrentMode != InventoryDisplayMode.Hidden)
            {
                RefreshSlotsContent();
                if (inventory != null && inventory.MaxSlots != _lastUnlockedCount)
                    RefreshLayoutNow();
            }
        }

        private void OnSelectedSlotChanged(int _)
        {
            if (CurrentMode != InventoryDisplayMode.Hidden)
                RefreshSlotsContent();
        }

        private void OnScaleChanged(UIScaleManager _)
        {
            if (CurrentMode != InventoryDisplayMode.Hidden)
                RefreshLayoutNow();
        }

        private void OnResponsiveMetricsChanged(ResponsiveUIScaler _)
        {
            if (CurrentMode != InventoryDisplayMode.Hidden)
                RefreshLayoutNow();
        }

        // ==========================================================
        // PUBLIC API (ÉTAT B STANDALONE SAC + SLOT LOOKUP)
        // ==========================================================
        public void ToggleStandalone()
        {
            EnsureBuiltUI();
            if (CurrentMode == InventoryDisplayMode.StandaloneBag)
                CloseStandalone();
            else
                OpenStandalone();
        }

        public void OpenStandalone()
        {
            ResolveReferences();
            ResolveSprites();
            EnsureBuiltUI();

            SkillTreeManager.CloseAllMenusExcept(inventory);
            RestoreMachineCardIfNeeded();

            CurrentMode = InventoryDisplayMode.StandaloneBag;
            ApplyModeVisuals();
            _overlayRoot.SetActive(true);
            _overlayRoot.transform.SetAsLastSibling();
            KeepGhostOnTop();

            RefreshSlotsContent();
            RefreshLayoutNow();
            SetFloatingHotbarHidden(true);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void CloseStandalone()
        {
            if (CurrentMode != InventoryDisplayMode.StandaloneBag) return;
            CurrentMode = InventoryDisplayMode.Hidden;
            if (_overlayRoot != null) _overlayRoot.SetActive(false);
            SetFloatingHotbarHidden(ShouldHideFloatingHotbar());
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public DraggableSlotUI GetResourceSlotDrag(int resourceSlotIndex)
        {
            EnsureBuiltUI();
            if (resourceSlotIndex < 0 || resourceSlotIndex >= _resourceSlotViews.Count) return null;
            return _resourceSlotViews[resourceSlotIndex].drag;
        }

        public void SetSlotDragHover(DraggableSlotUI slot, bool hovered)
        {
            if (slot == null) return;
            for (int i = 0; i < _resourceSlotViews.Count; i++)
            {
                if (_resourceSlotViews[i].drag == slot)
                {
                    ApplySlotFrameVisual(_resourceSlotViews[i], hovered);
                    return;
                }
            }
        }

        // ==========================================================
        // LATE UPDATE: ATTACHES ACTIVE MACHINE/CHEST INTO DualWindowContainer
        // ==========================================================
        private void LateUpdate()
        {
            ResolveReferences();
            if (!_isBuilt) EnsureBuiltUI();

            // If currently attached owner panel was closed, restore its card immediately first!
            if (_currentMachineCard != null && (_currentOwnerPanel == null || !_currentOwnerPanel.activeInHierarchy))
            {
                RestoreMachineCardIfNeeded();
            }

            RectTransform activeCard = FindActiveMachineOrChestCard(out GameObject ownerPanel);

            if (activeCard != null)
            {
                bool enteringOrChanged = CurrentMode != InventoryDisplayMode.MachineAttached || activeCard != _currentMachineCard;
                if (enteringOrChanged)
                {
                    RestoreMachineCardIfNeeded();
                    AttachCardToDualContainer(activeCard, ownerPanel);
                    CurrentMode = InventoryDisplayMode.MachineAttached;
                    ApplyModeVisuals();
                    _overlayRoot.SetActive(true);
                    RefreshSlotsContent();
                    RefreshLayoutNow();
                }
                else if (_safeAreaRoot != null && (Vector2)_safeAreaRoot.rect.size != _lastSafeSize)
                {
                    RefreshLayoutNow();
                }

                if (_overlayRoot != null && _overlayRoot.activeSelf)
                {
                    _overlayRoot.transform.SetAsLastSibling();
                    KeepGhostOnTop();
                }
            }
            else if (CurrentMode == InventoryDisplayMode.MachineAttached)
            {
                RestoreMachineCardIfNeeded();
                CurrentMode = InventoryDisplayMode.Hidden;
                if (_overlayRoot != null) _overlayRoot.SetActive(false);
            }
            else if (CurrentMode == InventoryDisplayMode.StandaloneBag)
            {
                if (_safeAreaRoot != null && (Vector2)_safeAreaRoot.rect.size != _lastSafeSize)
                    RefreshLayoutNow();
                if (_overlayRoot != null && _overlayRoot.activeSelf)
                    KeepGhostOnTop();
            }

            SetFloatingHotbarHidden(ShouldHideFloatingHotbar());
        }

        private bool ShouldHideFloatingHotbar()
        {
            if (CurrentMode != InventoryDisplayMode.Hidden) return true;
            if (chestUI != null && chestUI.IsChestUIOpen) return true;
            return false;
        }

        private void SetFloatingHotbarHidden(bool hide)
        {
            if (hide == _hotbarHiddenByUs) return;
            _hotbarHiddenByUs = hide;
            if (_hudHotbarGo != null) _hudHotbarGo.SetActive(!hide);
            if (_hudBagButtonGo != null) _hudBagButtonGo.SetActive(!hide);
        }

        private void KeepGhostOnTop()
        {
            var ddm = InventoryDragDropManager.Instance;
            if (ddm != null && ddm.GhostRect != null && ddm.GhostRect.gameObject.activeSelf)
                ddm.GhostRect.SetAsLastSibling();
        }

        // ==========================================================
        // DISCOVER & REPARENT ACTIVE MACHINE OR CHEST INTO DualWindowContainer
        // ==========================================================
        private RectTransform FindActiveMachineOrChestCard(out GameObject ownerPanel)
        {
            ownerPanel = null;

            // If we already hold an attached card whose owner panel is still open, keep it!
            if (_currentMachineCard != null && _currentOwnerPanel != null && _currentOwnerPanel.activeInHierarchy)
            {
                ownerPanel = _currentOwnerPanel;
                return _currentMachineCard;
            }

            if (BasicMachinesUIManager.Instance != null && BasicMachinesUIManager.Instance.IsOpen)
            {
                var ov = GameObject.Find("BasicMachinePanel_Overlay");
                if (ov != null && ov.activeInHierarchy)
                {
                    var card = ov.transform.Find("Card") as RectTransform;
                    if (card != null) { ownerPanel = ov; return card; }
                }
            }

            if (ChickenMachinesUIManager.Instance != null && ChickenMachinesUIManager.Instance.IsOpen)
            {
                var ov = GameObject.Find("ChickenMachinePanel_Overlay");
                if (ov != null && ov.activeInHierarchy)
                {
                    var card = ov.transform.Find("Card") as RectTransform;
                    if (card != null) { ownerPanel = ov; return card; }
                }
            }

            if (StorageDrawerUIManager.Instance != null && StorageDrawerUIManager.Instance.IsOpen)
            {
                var ov = StorageDrawerUIManager.Instance.OverlayRoot;
                var card = StorageDrawerUIManager.Instance.CardRect;
                if (ov != null && ov.activeInHierarchy && card != null)
                {
                    ownerPanel = ov;
                    return card;
                }
            }

            if (FactoryMachinesUIManager.Instance != null && FactoryMachinesUIManager.Instance.IsOpen)
            {
                var ov = FactoryMachinesUIManager.Instance.OverlayRoot;
                var card = FactoryMachinesUIManager.Instance.CardRect;
                if (ov != null && ov.activeInHierarchy && card != null)
                {
                    ownerPanel = ov;
                    return card;
                }
            }

            if (machineUI != null && machineUI.IsMachineUIOpen)
            {
                GameObject[] panels =
                {
                    machineUI.furnacePanelRoot,
                    machineUI.coalGenPanelRoot,
                    machineUI.crusherPanelRoot,
                    machineUI.sawmillPanelRoot,
                    machineUI.roostSinglePanelRoot,
                    machineUI.roostBreederPanelRoot,
                    machineUI.roostCollectorPanelRoot
                };
                for (int i = 0; i < panels.Length; i++)
                {
                    if (panels[i] != null && panels[i].activeInHierarchy)
                    {
                        var win = panels[i].transform.Find("Window") as RectTransform;
                        if (win != null) { ownerPanel = panels[i]; return win; }
                    }
                }
            }

            if (chestUI != null && chestUI.IsChestUIOpen && chestUI.chestPanelRoot != null && chestUI.chestPanelRoot.activeInHierarchy)
            {
                var win = chestUI.chestPanelRoot.transform.Find("ChestWindow") as RectTransform;
                if (win != null) { ownerPanel = chestUI.chestPanelRoot; return win; }
            }

            if (aeUI != null && aeUI.ActiveDriveBay != null && aeUI.driveBayPanelRoot != null && aeUI.driveBayPanelRoot.activeInHierarchy)
            {
                var win = aeUI.driveBayPanelRoot.transform.Find("AEDriveBayWindow") as RectTransform;
                if (win != null) { ownerPanel = aeUI.driveBayPanelRoot; return win; }
            }

            return null;
        }

        private void AttachCardToDualContainer(RectTransform card, GameObject ownerPanel)
        {
            if (card == null || _dualContainerRt == null) return;

            if (!_savedCards.ContainsKey(card))
            {
                var existingLe = card.GetComponent<LayoutElement>();
                _savedCards[card] = new SavedCardState
                {
                    originalParent = card.parent,
                    originalSiblingIndex = card.GetSiblingIndex(),
                    anchorMin = card.anchorMin,
                    anchorMax = card.anchorMax,
                    pivot = card.pivot,
                    sizeDelta = card.sizeDelta,
                    anchoredPosition = card.anchoredPosition,
                    hadLayoutElement = existingLe != null,
                    prevMinW = existingLe != null ? existingLe.minWidth : -1f,
                    prevPrefW = existingLe != null ? existingLe.preferredWidth : -1f,
                    prevMinH = existingLe != null ? existingLe.minHeight : -1f,
                    prevPrefH = existingLe != null ? existingLe.preferredHeight : -1f
                };
            }

            _currentMachineCard = card;
            _currentOwnerPanel = ownerPanel;

            // If StorageChest: hide redundant side PlayerPane and expand ChestPane to full clean top card!
            if (card.name == "ChestWindow")
                PrepareChestWindowAsTopCard(card);

            // Physically reparent Machine/Chest Card as Child 0 inside DualWindowContainer (above InventoryPanel!)
            card.SetParent(_dualContainerRt, false);
            card.SetSiblingIndex(0);
            if (_panelRt != null) _panelRt.SetSiblingIndex(1);
        }

        private void PrepareChestWindowAsTopCard(RectTransform chestWin)
        {
            var playerPane = chestWin.Find("PlayerPane");
            if (playerPane != null) playerPane.gameObject.SetActive(false);

            var chestPane = chestWin.Find("ChestPane") as RectTransform;
            if (chestPane != null)
            {
                chestPane.anchorMin = new Vector2(0.05f, 0.06f);
                chestPane.anchorMax = new Vector2(0.95f, 0.75f);
                chestPane.offsetMin = Vector2.zero;
                chestPane.offsetMax = Vector2.zero;
            }
            var tip = chestWin.Find("Tip") as RectTransform;
            if (tip != null)
            {
                tip.anchorMin = new Vector2(0.055f, 0.78f);
                tip.anchorMax = new Vector2(0.80f, 0.95f);
                tip.offsetMin = Vector2.zero;
                tip.offsetMax = Vector2.zero;
            }
            var closeBtn = chestWin.Find("CloseChestBtn");
            if (closeBtn != null) closeBtn.SetAsLastSibling();
        }

        private void RestoreMachineCardIfNeeded()
        {
            if (_currentMachineCard != null && _savedCards.TryGetValue(_currentMachineCard, out var saved))
            {
                if (saved.originalParent != null)
                {
                    _currentMachineCard.SetParent(saved.originalParent, false);
                    _currentMachineCard.SetSiblingIndex(saved.originalSiblingIndex);
                }
                _currentMachineCard.anchorMin = saved.anchorMin;
                _currentMachineCard.anchorMax = saved.anchorMax;
                _currentMachineCard.pivot = saved.pivot;
                _currentMachineCard.sizeDelta = saved.sizeDelta;
                _currentMachineCard.anchoredPosition = saved.anchoredPosition;

                var le = _currentMachineCard.GetComponent<LayoutElement>();
                if (le != null)
                {
                    if (!saved.hadLayoutElement) Destroy(le);
                    else
                    {
                        le.minWidth = saved.prevMinW;
                        le.preferredWidth = saved.prevPrefW;
                        le.minHeight = saved.prevMinH;
                        le.preferredHeight = saved.prevPrefH;
                    }
                }
            }
            _currentMachineCard = null;
            _currentOwnerPanel = null;
        }

        // ==========================================================
        // BUILD DualWindowContainer + NANO BANANA 3 InventoryPanel
        // ==========================================================
        private void EnsureBuiltUI()
        {
            if (_isBuilt) return;
            ResolveReferences();
            ResolveSprites();
            if (_safeAreaRoot == null) return;

            _isBuilt = true;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            // Full SafeArea overlay wrapper
            _overlayRoot = new GameObject("InventoryUI_Overlay", typeof(RectTransform), typeof(Image), typeof(Button));
            _overlayRoot.transform.SetParent(_safeAreaRoot, false);
            var rootRt = _overlayRoot.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            _backdropImg = _overlayRoot.GetComponent<Image>();
            _backdropImg.color = new Color(0.03f, 0.06f, 0.11f, 0.68f);
            _backdropCloseBtn = _overlayRoot.GetComponent<Button>();
            _backdropCloseBtn.transition = Selectable.Transition.None;
            _backdropCloseBtn.onClick.AddListener(() =>
            {
                if (CurrentMode == InventoryDisplayMode.StandaloneBag) CloseStandalone();
            });

            // Unified DualWindowContainer: VerticalLayoutGroup (Spacing 12px/8px, UpperCenter) + ContentSizeFitter (Vertical PreferredSize)
            GameObject dualGo = new GameObject("DualWindowContainer",
                typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            dualGo.transform.SetParent(_overlayRoot.transform, false);
            _dualContainerRt = dualGo.GetComponent<RectTransform>();
            _dualContainerRt.anchorMin = new Vector2(0.5f, 0.5f);
            _dualContainerRt.anchorMax = new Vector2(0.5f, 0.5f);
            _dualContainerRt.pivot = new Vector2(0.5f, 0.5f);
            _dualContainerRt.anchoredPosition = Vector2.zero;
            _dualContainerRt.sizeDelta = new Vector2(492f, 440f);
            CompactWindowScaler.EnsureOn(dualGo, 496f, respectTopHud: true);

            _dualVlg = dualGo.GetComponent<VerticalLayoutGroup>();
            _dualVlg.spacing = 8f;
            _dualVlg.childAlignment = TextAnchor.UpperCenter;
            _dualVlg.childControlWidth = true;
            _dualVlg.childControlHeight = true;
            _dualVlg.childForceExpandWidth = false;
            _dualVlg.childForceExpandHeight = false;

            var dualCsf = dualGo.GetComponent<ContentSizeFitter>();
            dualCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            dualCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Styled Nano Banana 3 Inventory Panel (Child of DualWindowContainer)
            GameObject panel = new GameObject("InventoryPanel", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            panel.transform.SetParent(dualGo.transform, false);
            _panelRt = panel.GetComponent<RectTransform>();
            _panelLe = panel.GetComponent<LayoutElement>();
            _panelLe.minWidth = 280f;
            _panelLe.preferredWidth = 680f;
            _panelLe.minHeight = 140f;
            _panelLe.preferredHeight = 240f;

            _panelFrameImg = panel.GetComponent<Image>();
            if (frameSprite != null)
            {
                _panelFrameImg.sprite = frameSprite;
                _panelFrameImg.type = Image.Type.Sliced;
                _panelFrameImg.pixelsPerUnitMultiplier = 1.55f;
                _panelFrameImg.color = Color.white;
            }
            else
            {
                _panelFrameImg.color = new Color(0.11f, 0.15f, 0.22f, 0.98f);
                var fallbackOut = panel.AddComponent<Outline>();
                fallbackOut.effectColor = new Color(0.95f, 0.78f, 0.30f, 0.96f);
                fallbackOut.effectDistance = new Vector2(3f, -3f);
            }

            // Inner layout container
            GameObject inner = new GameObject("Inner", typeof(RectTransform), typeof(VerticalLayoutGroup));
            inner.transform.SetParent(panel.transform, false);
            _innerRt = inner.GetComponent<RectTransform>();
            _innerRt.anchorMin = Vector2.zero;
            _innerRt.anchorMax = Vector2.one;
            _innerRt.offsetMin = new Vector2(24f, 18f);
            _innerRt.offsetMax = new Vector2(-24f, -18f);

            _innerVlg = inner.GetComponent<VerticalLayoutGroup>();
            _innerVlg.spacing = 6f;
            _innerVlg.childControlWidth = true;
            _innerVlg.childControlHeight = true;
            _innerVlg.childForceExpandWidth = true;
            _innerVlg.childForceExpandHeight = false;

            // 1. HEADER ROW (INVENTAIRE + full wrapped Subtitle | TRIER + 44pt Red FERMER X)
            GameObject header = new GameObject("HeaderRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            header.transform.SetParent(inner.transform, false);
            _headerLe = header.GetComponent<LayoutElement>();
            _headerLe.minHeight = 52f;
            _headerLe.preferredHeight = 52f;
            var hlg = header.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            GameObject titleCol = new GameObject("TitleCol", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            titleCol.transform.SetParent(header.transform, false);
            titleCol.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var tcVlg = titleCol.GetComponent<VerticalLayoutGroup>();
            tcVlg.spacing = 2f;
            tcVlg.childAlignment = TextAnchor.MiddleLeft;
            tcVlg.childControlWidth = true;
            tcVlg.childControlHeight = true;
            tcVlg.childForceExpandWidth = true;
            tcVlg.childForceExpandHeight = false;

            GameObject titleGo = new GameObject("Title", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            titleGo.transform.SetParent(titleCol.transform, false);
            titleGo.GetComponent<LayoutElement>().minHeight = 24f;
            _titleText = titleGo.GetComponent<Text>();
            _titleText.font = font;
            _titleText.text = "INVENTAIRE";
            _titleText.fontStyle = FontStyle.Bold;
            _titleText.fontSize = 20;
            _titleText.resizeTextForBestFit = false;
            _titleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _titleText.alignment = TextAnchor.MiddleLeft;
            _titleText.color = new Color(1.0f, 0.96f, 0.82f, 1f);
            _titleText.raycastTarget = false;

            GameObject subGo = new GameObject("Subtitle", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            subGo.transform.SetParent(inner.transform, false);
            var subLe = subGo.GetComponent<LayoutElement>();
            subLe.minHeight = 20f;
            subLe.preferredHeight = 22f;
            _subtitleText = subGo.GetComponent<Text>();
            _subtitleText.font = font;
            _subtitleText.text = "Glissez un objet vers une machine ou un coffre";
            _subtitleText.fontStyle = FontStyle.Normal;
            _subtitleText.fontSize = 12;
            _subtitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _subtitleText.verticalOverflow = VerticalWrapMode.Overflow;
            _subtitleText.alignment = TextAnchor.MiddleLeft;
            _subtitleText.color = new Color(0.82f, 0.93f, 1.0f, 0.98f);
            _subtitleText.raycastTarget = false;

            // TRIER Button
            GameObject sortGo = new GameObject("SortButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            sortGo.transform.SetParent(header.transform, false);
            var sortLe = sortGo.GetComponent<LayoutElement>();
            sortLe.minWidth = 96f;
            sortLe.preferredWidth = 96f;
            sortLe.minHeight = 42f;
            sortLe.preferredHeight = 42f;
            var sortImg = sortGo.GetComponent<Image>();
            if (sortButtonSprite != null)
            {
                sortImg.sprite = sortButtonSprite;
                sortImg.type = Image.Type.Sliced;
                sortImg.pixelsPerUnitMultiplier = 2.0f;
                sortImg.color = Color.white;
            }
            else
            {
                sortImg.color = new Color(0.16f, 0.52f, 0.86f, 1f);
                var so = sortGo.AddComponent<Outline>();
                so.effectColor = new Color(0.05f, 0.12f, 0.22f, 0.98f);
                so.effectDistance = new Vector2(2f, -2f);
            }
            _sortButton = sortGo.GetComponent<Button>();
            _sortButton.onClick.AddListener(OnClickSort);
            sortGo.AddComponent<TactileButtonPunch>();

            GameObject sortTxtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            sortTxtGo.transform.SetParent(sortGo.transform, false);
            var srt = sortTxtGo.GetComponent<RectTransform>();
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one;
            srt.offsetMin = Vector2.zero; srt.offsetMax = Vector2.zero;
            var sortLbl = sortTxtGo.GetComponent<Text>();
            sortLbl.font = font;
            sortLbl.text = "TRIER";
            sortLbl.fontStyle = FontStyle.Bold;
            sortLbl.fontSize = 15;
            sortLbl.alignment = TextAnchor.MiddleCenter;
            sortLbl.color = Color.white;
            sortLbl.raycastTarget = false;
            var stOut = sortTxtGo.AddComponent<Outline>();
            stOut.effectColor = new Color(0f, 0f, 0f, 0.95f);
            stOut.effectDistance = new Vector2(1.5f, -1.5f);

            // Red FERMER (X) Button (60 x 60 px — Standalone mode only)
            GameObject closeGo = new GameObject("CloseButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            closeGo.transform.SetParent(header.transform, false);
            var closeLe = closeGo.GetComponent<LayoutElement>();
            closeLe.minWidth = 60f;
            closeLe.preferredWidth = 60f;
            closeLe.minHeight = 60f;
            closeLe.preferredHeight = 60f;
            var closeImg = closeGo.GetComponent<Image>();
            closeImg.color = new Color(0.88f, 0.20f, 0.22f, 1f);
            var closeOut = closeGo.AddComponent<Outline>();
            closeOut.effectColor = new Color(0.08f, 0.04f, 0.04f, 0.98f);
            closeOut.effectDistance = new Vector2(2.2f, -2.2f);
            _closeButton = closeGo.GetComponent<Button>();
            _closeButton.onClick.AddListener(CloseStandalone);
            closeGo.AddComponent<TactileButtonPunch>();

            GameObject closeTxtGo = new GameObject("X", typeof(RectTransform), typeof(Text));
            closeTxtGo.transform.SetParent(closeGo.transform, false);
            var crt = closeTxtGo.GetComponent<RectTransform>();
            crt.anchorMin = Vector2.zero; crt.anchorMax = Vector2.one;
            crt.offsetMin = Vector2.zero; crt.offsetMax = Vector2.zero;
            var closeTxt = closeTxtGo.GetComponent<Text>();
            closeTxt.font = font;
            closeTxt.text = "X";
            closeTxt.fontStyle = FontStyle.Bold;
            closeTxt.fontSize = 26;
            closeTxt.alignment = TextAnchor.MiddleCenter;
            closeTxt.color = Color.white;
            closeTxt.raycastTarget = false;
            var cxOut = closeTxtGo.AddComponent<Outline>();
            cxOut.effectColor = new Color(0f, 0f, 0f, 0.95f);
            cxOut.effectDistance = new Vector2(1.8f, -1.8f);

            // 2. SCROLLABLE GRID CONTAINER (Vertical in Portrait/PC, Single Horizontal Row in Compact Mobile Landscape!)
            GameObject svGo = new GameObject("SlotsScrollView", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect), typeof(LayoutElement));
            svGo.transform.SetParent(inner.transform, false);
            var svLe = svGo.GetComponent<LayoutElement>();
            svLe.flexibleHeight = 1f;
            svLe.minHeight = 68f;
            svGo.GetComponent<Image>().color = new Color(0.04f, 0.07f, 0.12f, 0.35f);
            svGo.GetComponent<Mask>().showMaskGraphic = true;

            GameObject gridGo = new GameObject("SlotsGrid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            gridGo.transform.SetParent(svGo.transform, false);
            _gridContentRt = gridGo.GetComponent<RectTransform>();
            _gridContentRt.anchorMin = new Vector2(0f, 1f);
            _gridContentRt.anchorMax = new Vector2(1f, 1f);
            _gridContentRt.pivot = new Vector2(0.5f, 1f);
            _gridContentRt.anchoredPosition = Vector2.zero;
            _gridContentRt.sizeDelta = Vector2.zero;

            _gridLayout = gridGo.GetComponent<GridLayoutGroup>();
            _gridLayout.cellSize = new Vector2(68f, 68f);
            _gridLayout.spacing = new Vector2(6f, 6f);
            _gridLayout.padding = new RectOffset(4, 4, 4, 4);
            _gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            _gridLayout.constraintCount = 8;
            _gridLayout.childAlignment = TextAnchor.UpperCenter;

            _gridCsf = gridGo.GetComponent<ContentSizeFitter>();
            _gridCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            _gridCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _scrollRect = svGo.GetComponent<ScrollRect>();
            _scrollRect.content = _gridContentRt;
            _scrollRect.viewport = svGo.GetComponent<RectTransform>();
            _scrollRect.horizontal = false;
            _scrollRect.vertical = true;
            _scrollRect.movementType = ScrollRect.MovementType.Elastic;
            _scrollRect.elasticity = 0.1f;
            _scrollRect.inertia = true;
            _scrollRect.decelerationRate = 0.135f;
            _scrollRect.scrollSensitivity = 25f;

            // Slot 0 = Pickaxe (Standalone SAC only)
            _pickaxeSlotView = CreateSlotWidget(gridGo.transform, "Slot_Pickaxe", -1, DragSlotKind.PlayerPickaxeLocked, font);

            // 27 Resource Slots
            _resourceSlotViews.Clear();
            for (int i = 0; i < InventorySystem.MAX_POSSIBLE_SLOTS - 1; i++)
            {
                _resourceSlotViews.Add(CreateSlotWidget(gridGo.transform, $"InvSlot_{i}", i, DragSlotKind.PlayerResource, font));
            }

            _overlayRoot.SetActive(false);
        }

        private SlotView CreateSlotWidget(Transform parent, string name, int resIdx, DragSlotKind dragKind, Font font)
        {
            GameObject sGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            sGo.transform.SetParent(parent, false);

            var frameImg = sGo.GetComponent<Image>();
            if (slotNormalSprite != null)
            {
                frameImg.sprite = slotNormalSprite;
                frameImg.type = Image.Type.Simple;
                frameImg.color = Color.white;
            }
            else
            {
                frameImg.color = new Color(0.14f, 0.20f, 0.30f, 0.98f);
            }

            var btn = sGo.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;

            GameObject rimGo = new GameObject("GoldRim", typeof(RectTransform), typeof(Image));
            rimGo.transform.SetParent(sGo.transform, false);
            var rimRt = rimGo.GetComponent<RectTransform>();
            rimRt.anchorMin = Vector2.zero; rimRt.anchorMax = Vector2.one;
            rimRt.offsetMin = Vector2.zero; rimRt.offsetMax = Vector2.zero;
            var rimImg = rimGo.GetComponent<Image>();
            if (slotSelectedSprite != null)
            {
                rimImg.sprite = slotSelectedSprite;
                rimImg.type = Image.Type.Simple;
                rimImg.color = Color.white;
            }
            else
            {
                rimImg.color = new Color(1.0f, 0.86f, 0.24f, 0.25f);
            }
            rimImg.raycastTarget = false;
            rimImg.enabled = false;

            GameObject icGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            icGo.transform.SetParent(sGo.transform, false);
            var icRt = icGo.GetComponent<RectTransform>();
            icRt.anchorMin = new Vector2(0.10f, 0.10f);
            icRt.anchorMax = new Vector2(0.90f, 0.90f);
            icRt.offsetMin = Vector2.zero;
            icRt.offsetMax = Vector2.zero;
            var icImg = icGo.GetComponent<Image>();
            icImg.preserveAspect = true;
            icImg.raycastTarget = false;
            icImg.enabled = false;

            GameObject cntGo = new GameObject("Count", typeof(RectTransform), typeof(Text));
            cntGo.transform.SetParent(sGo.transform, false);
            var cntRt = cntGo.GetComponent<RectTransform>();
            cntRt.anchorMin = new Vector2(0.04f, 0.04f);
            cntRt.anchorMax = new Vector2(0.90f, 0.46f);
            cntRt.offsetMin = Vector2.zero;
            cntRt.offsetMax = Vector2.zero;
            var cntTxt = cntGo.GetComponent<Text>();
            cntTxt.font = font;
            cntTxt.fontStyle = FontStyle.Bold;
            cntTxt.fontSize = 17;
            cntTxt.alignment = TextAnchor.LowerRight;
            cntTxt.color = Color.white;
            cntTxt.raycastTarget = false;
            var cntOut = cntGo.AddComponent<Outline>();
            cntOut.effectColor = new Color(0f, 0f, 0f, 0.98f);
            cntOut.effectDistance = new Vector2(1.8f, -1.8f);

            var drag = DraggableSlotUI.Bind(sGo, dragKind, Mathf.Max(0, resIdx));

            int invSlotIndex = resIdx + 1;
            btn.onClick.AddListener(() =>
            {
                if (drag != null && drag.ShouldSuppressClick) return;
                // In Chest mode: 1-tap quick-transfers stack straight into the open Chest!
                if (resIdx >= 0 && chestUI != null && chestUI.IsChestUIOpen)
                {
                    chestUI.TransferPlayerSlotToChest(resIdx);
                    RefreshSlotsContent();
                    return;
                }
                if (inventory != null && invSlotIndex < inventory.MaxSlots)
                    inventory.SelectSlot(invSlotIndex);
            });

            return new SlotView
            {
                root = sGo,
                frameImg = frameImg,
                hoverRimImg = rimImg,
                iconImg = icImg,
                countText = cntTxt,
                button = btn,
                drag = drag,
                resourceSlotIndex = resIdx
            };
        }

        private void OnClickSort()
        {
            if (inventory == null) return;
            inventory.SortInventory();
            RefreshSlotsContent();
            if (InventoryDragDropManager.Instance != null)
                InventoryDragDropManager.Instance.RefreshAllOpenUIs();
        }

        private void ApplyModeVisuals()
        {
            bool standalone = CurrentMode == InventoryDisplayMode.StandaloneBag;

            if (_backdropImg != null)
            {
                _backdropImg.color = standalone ? new Color(0.03f, 0.06f, 0.11f, 0.68f) : new Color(0f, 0f, 0f, 0f);
                _backdropImg.raycastTarget = standalone;
            }
            if (_backdropCloseBtn != null)
                _backdropCloseBtn.interactable = standalone;

            if (_closeButton != null)
                _closeButton.gameObject.SetActive(standalone);

            if (_pickaxeSlotView.root != null)
                _pickaxeSlotView.root.SetActive(standalone);

            if (_subtitleText != null)
            {
                _subtitleText.text = standalone
                    ? "Glissez un objet pour réorganiser  •  Appuyez pour équiper"
                    : "Glissez un objet vers une machine ou un coffre";
            }
        }

        public void RefreshSlotsContent()
        {
            if (!_isBuilt || inventory == null) return;
            ResolveSprites();

            int cap = inventory.ResourceSlotCapacity;
            _lastUnlockedCount = inventory.MaxSlots;

            if (_titleText != null)
            {
                _titleText.text = CurrentMode == InventoryDisplayMode.StandaloneBag
                    ? $"INVENTAIRE ({inventory.GetUsedSlotCount()}/{inventory.MaxSlots})"
                    : "INVENTAIRE";
            }

            if (_pickaxeSlotView.root != null && _pickaxeSlotView.root.activeSelf)
            {
                if (_pickaxeSlotView.iconImg != null)
                {
                    _pickaxeSlotView.iconImg.sprite = inventory.pickaxeIcon;
                    _pickaxeSlotView.iconImg.enabled = inventory.pickaxeIcon != null;
                }
                if (_pickaxeSlotView.countText != null)
                    _pickaxeSlotView.countText.text = "";
                ApplySlotFrameVisual(_pickaxeSlotView, false);
            }

            for (int i = 0; i < _resourceSlotViews.Count; i++)
            {
                var v = _resourceSlotViews[i];
                bool unlocked = i < cap;
                if (v.root != null && v.root.activeSelf != unlocked)
                    v.root.SetActive(unlocked);
                if (!unlocked) continue;

                var st = inventory.GetResourceSlot(i);
                bool has = st.hasItem && st.count > 0;
                SealedDrawerData sd = null;
                bool isSealedDrawer = has && SealedDrawerRegistry.TryGet(st.cellUuid, out sd);

                if (v.iconImg != null)
                {
                    v.iconImg.sprite = has ? inventory.GetIcon(st.resourceType) : null;
                    v.iconImg.enabled = has && v.iconImg.sprite != null;
                }
                if (v.countText != null)
                {
                    if (isSealedDrawer)
                    {
                        v.countText.text = SealedDrawerRegistry.FormatSlotBadge(st.cellUuid);
                        v.countText.color = new Color(0.38f, 0.96f, 1.00f, 1f);
                    }
                    else
                    {
                        v.countText.text = has ? $"x{st.count}" : "";
                        v.countText.color = Color.white;
                    }
                }
                // Mini stored-item icon badge on sealed Drawers inside InventoryUI!
                if (v.root != null)
                {
                    Transform miniTr = v.root.transform.Find("SealedMiniIcon");
                    if (isSealedDrawer && sd.hasLockedItem)
                    {
                        Image miniImg;
                        if (miniTr == null)
                        {
                            var bGo = new GameObject("SealedMiniIcon", typeof(RectTransform), typeof(Image));
                            bGo.transform.SetParent(v.root.transform, false);
                            var brt = bGo.GetComponent<RectTransform>();
                            brt.anchorMin = new Vector2(0.06f, 0.50f);
                            brt.anchorMax = new Vector2(0.50f, 0.94f);
                            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
                            miniImg = bGo.GetComponent<Image>();
                            miniImg.preserveAspect = true;
                            miniImg.raycastTarget = false;
                        }
                        else miniImg = miniTr.GetComponent<Image>();
                        Sprite lockedSp = inventory.GetIcon((ResourceType)sd.lockedItemType);
                        miniImg.sprite = lockedSp;
                        miniImg.enabled = lockedSp != null;
                    }
                    else if (miniTr != null)
                    {
                        var mi = miniTr.GetComponent<Image>();
                        if (mi != null) mi.enabled = false;
                    }
                }
                ApplySlotFrameVisual(v, false);
            }

            // Show full sealed Drawer summary in Inventory header subtitle when selected (e.g. "Drawer [Lingot de Fer : 12 450]")!
            if (_subtitleText != null)
            {
                string selUuid = inventory.GetSelectedSlotCellUuid();
                if (SealedDrawerRegistry.IsSealedDrawerUuid(selUuid))
                {
                    _subtitleText.text = SealedDrawerRegistry.FormatInventoryLabel(selUuid);
                    _subtitleText.color = new Color(0.42f, 0.96f, 1.00f, 1f);
                }
                else
                {
                    _subtitleText.text = CurrentMode == InventoryDisplayMode.StandaloneBag
                        ? "Glissez un objet pour réorganiser  •  Appuyez pour équiper"
                        : "Glissez un objet vers une machine ou un coffre";
                    _subtitleText.color = new Color(0.75f, 0.89f, 0.99f, 0.95f);
                }
            }
        }

        private void ApplySlotFrameVisual(SlotView v, bool dragHovered)
        {
            bool isSelected = inventory != null && inventory.SelectedSlotIndex == (v.resourceSlotIndex + 1);
            bool highlight = isSelected || dragHovered;

            if (v.frameImg != null && slotNormalSprite != null)
            {
                v.frameImg.sprite = slotNormalSprite;
                v.frameImg.type = Image.Type.Simple;
                v.frameImg.color = Color.white;
            }
            if (v.hoverRimImg != null)
            {
                v.hoverRimImg.enabled = highlight;
                if (highlight && slotSelectedSprite != null)
                {
                    v.hoverRimImg.sprite = slotSelectedSprite;
                    v.hoverRimImg.color = Color.white;
                }
            }
        }

        // ==========================================================
        // UNIFIED DualWindowContainer LAYOUT + STRICT RETINA 1:1
        // ==========================================================
        public void RefreshLayoutNow()
        {
            if (!_isBuilt || _safeAreaRoot == null || _dualContainerRt == null || _panelRt == null || inventory == null) return;

            var scaler = ResponsiveUIScaler.EnsureInstance();
            var m = scaler.RecalculateMetrics();
            var rm = PortraitLayoutManager.GetMetrics();
            _lastSafeSize = m.safeAreaSize;

            bool isCompactLandscape = m.singleRowInventory && CurrentMode == InventoryDisplayMode.MachineAttached;
            float u = rm.uiUnit;
            float spacing = rm.spacing;       // Exact 8 pt
            float hPad    = rm.padding;       // Exact 12 pt
            float vPad    = rm.padding;       // Exact 12 pt

            // STRICT RULE: localScale = (1, 1, 1) everywhere!
            _dualContainerRt.localScale = Vector3.one;
            _panelRt.localScale = Vector3.one;
            _dualVlg.spacing = spacing;

            // Generous inner margin so frame border never overlaps slots or text
            float frameInset = Mathf.Round(6f * u);
            _innerRt.offsetMin = new Vector2(hPad + frameInset, vPad + frameInset);
            _innerRt.offsetMax = new Vector2(-(hPad + frameInset), -(vPad + frameInset));
            _innerVlg.spacing = Mathf.Round(6f * u);

            // Size Header, Title, Full-Width Subtitle, TRIER & 44pt Red Close (X) in native Retina Canvas units
            float headerH = Mathf.Round((CurrentMode == InventoryDisplayMode.StandaloneBag ? 44f : 38f) * u);
            _headerLe.minHeight = headerH;
            _headerLe.preferredHeight = headerH;

            if (_titleText != null)
            {
                _titleText.fontSize = rm.titleFontPx;
                _titleText.fontStyle = FontStyle.Bold;
                _titleText.resizeTextForBestFit = true;
                _titleText.resizeTextMinSize = Mathf.RoundToInt(12.5f * u);
                _titleText.resizeTextMaxSize = rm.titleFontPx;
                var tle = _titleText.GetComponent<LayoutElement>();
                if (tle != null) { tle.minHeight = Mathf.Round(24f * u); tle.preferredHeight = Mathf.Round(28f * u); }
            }
            if (_subtitleText != null)
            {
                _subtitleText.fontSize = rm.subtitleFontPx;
                _subtitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
                var sle = _subtitleText.GetComponent<LayoutElement>();
                float subH = Mathf.Round(18f * u);
                if (sle != null) { sle.minHeight = subH; sle.preferredHeight = subH; }
                _subtitleText.gameObject.SetActive(!isCompactLandscape);
            }
            if (_sortButton != null)
            {
                var sle = _sortButton.GetComponent<LayoutElement>();
                if (sle != null)
                {
                    sle.minWidth = Mathf.Round(78f * u); sle.preferredWidth = Mathf.Round(78f * u);
                    sle.minHeight = Mathf.Round(34f * u); sle.preferredHeight = Mathf.Round(34f * u);
                }
                var slbl = _sortButton.GetComponentInChildren<Text>(true);
                if (slbl != null) slbl.fontSize = rm.buttonFontPx;
            }
            if (_closeButton != null && _closeButton.GetComponent<LayoutElement>() is LayoutElement cLe)
            {
                cLe.minWidth = rm.closeBtnSize; cLe.preferredWidth = rm.closeBtnSize;
                cLe.minHeight = rm.closeBtnSize; cLe.preferredHeight = rm.closeBtnSize;
            }

            float sharedW = rm.windowWidth;
            _dualContainerRt.sizeDelta = new Vector2(sharedW, _dualContainerRt.sizeDelta.y);

            float gridSpacing = rm.spacing; // 8 pt H & V
            float gpadPx = Mathf.Round(5f * u);
            float innerW = Mathf.Max(160f, sharedW - (hPad + frameInset) * 2f - gpadPx * 2f - Mathf.Round(6f * u));
            ComputeGridMetrics(innerW, rm, gridSpacing, out int cols, out float cellSize);

            float subHeight = (_subtitleText != null && _subtitleText.gameObject.activeSelf) ? (Mathf.Round(18f * u) + _innerVlg.spacing) : 0f;
            float invChromeH = (vPad + frameInset) * 2f + headerH + subHeight + _innerVlg.spacing + Mathf.Round(10f * u);

            if (CurrentMode == InventoryDisplayMode.MachineAttached && _currentMachineCard != null)
            {
                float extraTop = 0f;
                var ribbon = _currentMachineCard.Find("Stage13_StatusRibbon");
                if (ribbon != null && ribbon.gameObject.activeSelf)
                    extraTop = Mathf.Round(36f * u);

                float maxBudgetH = Mathf.Max(260f, rm.usableHeight * 0.96f - extraTop);

                int unlockedCount = Mathf.Max(1, inventory.ResourceSlotCapacity);
                int totalRows = isCompactLandscape ? 1 : Mathf.Max(1, Mathf.CeilToInt((float)unlockedCount / cols));
                int visibleRows = isCompactLandscape ? 1 : (rm.isPortrait ? Mathf.Min(totalRows, 3) : Mathf.Min(totalRows, 2));

                float desiredInvH = invChromeH + visibleRows * cellSize + Mathf.Max(0, visibleRows - 1) * gridSpacing;
                float minInvH = invChromeH + cellSize;

                // Measure natural height of the attached Machine/Chest/Drawer card at native Retina width
                _currentMachineCard.localScale = Vector3.one;
                var mLe = _currentMachineCard.GetComponent<LayoutElement>();
                if (mLe == null) mLe = _currentMachineCard.gameObject.AddComponent<LayoutElement>();
                mLe.minWidth = sharedW;
                mLe.preferredWidth = sharedW;

                // Let VLG/CSF cards report their true Retina preferred height; give legacy anchored cards clean Retina height
                float baseMachineH;
                if (_currentMachineCard.name == "ChestWindow")
                {
                    int chestRows = rm.isPortrait ? 3 : 2;
                    baseMachineH = Mathf.Round((66f + chestRows * 56f + (chestRows - 1) * 8f + 30f) * u);
                }
                else if (_currentMachineCard.GetComponent<VerticalLayoutGroup>() != null)
                {
                    _currentMachineCard.sizeDelta = new Vector2(sharedW, _currentMachineCard.sizeDelta.y);
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_currentMachineCard);
                    float pref = LayoutUtility.GetPreferredHeight(_currentMachineCard);
                    baseMachineH = pref > 120f ? pref : Mathf.Round(290f * u);
                }
                else
                {
                    float fallbackPt = (_currentOwnerPanel != null && _currentOwnerPanel.name == "CoalGeneratorPanel") ? 290f : 275f;
                    baseMachineH = Mathf.Round((isCompactLandscape ? Mathf.Min(fallbackPt, 230f) : fallbackPt) * u);
                }

                float machineH = baseMachineH;
                float invH = desiredInvH;
                if (machineH + spacing + invH > maxBudgetH)
                    invH = Mathf.Max(minInvH, maxBudgetH - spacing - machineH);
                if (machineH + spacing + invH > maxBudgetH)
                    machineH = Mathf.Max(Mathf.Round(180f * u), maxBudgetH - spacing - invH);

                mLe.minHeight = machineH;
                mLe.preferredHeight = machineH;
                _currentMachineCard.sizeDelta = new Vector2(sharedW, machineH);

                _panelLe.minWidth = sharedW;
                _panelLe.preferredWidth = sharedW;
                _panelLe.minHeight = invH;
                _panelLe.preferredHeight = invH;
                _panelRt.sizeDelta = new Vector2(sharedW, invH);

                ConfigureScrollAndGrid(cols, cellSize, gridSpacing, isCompactLandscape, rm);

                LayoutRebuilder.ForceRebuildLayoutImmediate(_panelRt);
                LayoutRebuilder.ForceRebuildLayoutImmediate(_currentMachineCard);
                LayoutRebuilder.ForceRebuildLayoutImmediate(_dualContainerRt);

                var dualCompact = CompactWindowScaler.EnsureOn(_dualContainerRt.gameObject, PortraitLayoutManager.LANDSCAPE_WINDOW_PT, respectTopHud: true);
                if (dualCompact != null) dualCompact.ApplyCompactNow();
            }
            else if (CurrentMode == InventoryDisplayMode.StandaloneBag)
            {
                int shownCount = Mathf.Max(1, inventory.MaxSlots);
                int totalRows = Mathf.Max(1, Mathf.CeilToInt((float)shownCount / cols));
                float desiredH = invChromeH + totalRows * cellSize + Mathf.Max(0, totalRows - 1) * gridSpacing;
                float maxH = Mathf.Min(rm.usableHeight * 0.90f, Mathf.Round((rm.isPortrait ? 520f : 320f) * u));
                float panelH = Mathf.Clamp(desiredH, invChromeH + cellSize, maxH);

                _panelLe.minWidth = sharedW;
                _panelLe.preferredWidth = sharedW;
                _panelLe.minHeight = panelH;
                _panelLe.preferredHeight = panelH;
                _panelRt.sizeDelta = new Vector2(sharedW, panelH);

                ConfigureScrollAndGrid(cols, cellSize, gridSpacing, horizontalSingleRow: false, rm: rm);

                LayoutRebuilder.ForceRebuildLayoutImmediate(_panelRt);
                LayoutRebuilder.ForceRebuildLayoutImmediate(_dualContainerRt);
                var dualCompact = CompactWindowScaler.EnsureOn(_dualContainerRt.gameObject, PortraitLayoutManager.LANDSCAPE_WINDOW_PT, respectTopHud: true);
                if (dualCompact != null) dualCompact.ApplyCompactNow();
            }
        }

        private void ComputeGridMetrics(float innerW, RetinaLayoutMetrics rm, float spacing, out int cols, out float cellSize)
        {
            // Strict 1:1 square slots: 56x56 pt in Portrait (5 cols) & Landscape/PC (7 cols)
            cols = rm.gridColumns;
            float maxCell = rm.slotSize;
            float rawCell = Mathf.Floor((innerW - spacing * (cols - 1)) / cols);
            cellSize = Mathf.Clamp(rawCell, Mathf.Round(44f * rm.uiUnit), maxCell);

            while (cols > 4 && (cols * cellSize + (cols - 1) * spacing) > innerW + 2f)
            {
                cols--;
                rawCell = Mathf.Floor((innerW - spacing * (cols - 1)) / cols);
                cellSize = Mathf.Clamp(rawCell, Mathf.Round(44f * rm.uiUnit), maxCell);
            }
        }

        private void ConfigureScrollAndGrid(int cols, float cellSize, float spacing, bool horizontalSingleRow, RetinaLayoutMetrics rm)
        {
            _currentColumns = cols;
            _currentSlotSize = cellSize;
            if (_gridLayout == null || _scrollRect == null || _gridCsf == null) return;

            // Exact 1:1 square slots!
            _gridLayout.cellSize = new Vector2(cellSize, cellSize);
            _gridLayout.spacing = new Vector2(spacing, spacing);
            int gpad = Mathf.RoundToInt(4f * rm.uiUnit);
            _gridLayout.padding = new RectOffset(gpad, gpad, gpad, gpad);

            if (horizontalSingleRow)
            {
                _gridLayout.startAxis = GridLayoutGroup.Axis.Vertical;
                _gridLayout.constraint = GridLayoutGroup.Constraint.FixedRowCount;
                _gridLayout.constraintCount = 1;
                _gridLayout.childAlignment = TextAnchor.MiddleLeft;

                _gridContentRt.anchorMin = new Vector2(0f, 0f);
                _gridContentRt.anchorMax = new Vector2(0f, 1f);
                _gridContentRt.pivot = new Vector2(0f, 0.5f);
                _gridContentRt.anchoredPosition = Vector2.zero;

                _gridCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                _gridCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

                _scrollRect.horizontal = true;
                _scrollRect.vertical = false;
                _scrollRect.horizontalNormalizedPosition = 0f;
            }
            else
            {
                _gridLayout.startAxis = GridLayoutGroup.Axis.Horizontal;
                _gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                _gridLayout.constraintCount = cols;
                _gridLayout.childAlignment = TextAnchor.UpperCenter;

                _gridContentRt.anchorMin = new Vector2(0f, 1f);
                _gridContentRt.anchorMax = new Vector2(1f, 1f);
                _gridContentRt.pivot = new Vector2(0.5f, 1f);
                _gridContentRt.anchoredPosition = Vector2.zero;
                _gridContentRt.sizeDelta = Vector2.zero;

                _gridCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                _gridCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                _scrollRect.horizontal = false;
                _scrollRect.vertical = true;
                _scrollRect.verticalNormalizedPosition = 1f;
            }

            int fontSz = rm.counterFontPx;
            for (int i = 0; i < _resourceSlotViews.Count; i++)
            {
                if (_resourceSlotViews[i].countText != null)
                {
                    _resourceSlotViews[i].countText.fontSize = fontSz;
                    _resourceSlotViews[i].countText.fontStyle = FontStyle.Bold;
                }
            }
        }
    }
}
