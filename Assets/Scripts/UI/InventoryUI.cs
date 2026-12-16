using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    public enum InventoryDisplayMode
    {
        Hidden = 0,
        MachineAttached = 1, // État A: Aligned 12px below active Machine / DriveBay with exact matching width
        StandaloneBag = 2    // État B: Centered standalone SAC inventory with TRIER + FERMER (X)
    }

    /// <summary>
    /// Unified Nano Banana 3 Player Inventory UI (État A: Machine-Attached + État B: Standalone SAC):
    /// - Styled with HUD_Machine_MechanicalFrame (beveled steel & gold border) + sculpted Inv_Slot_Normal / Inv_Slot_Selected.
    /// - Centered 78% item icons, crisp bold white count with black Outline (x17, x20), golden selection/hover rim.
    /// - In État A: Vertically groups Active Machine Window (top) + Inventory Panel (12px below, exact same width)
    ///   centered inside SafeAreaRoot on iPhone 16e Portrait, iPhone 16e Landscape, and PC, hiding the floating Hotbar.
    /// - In État B (SAC / I / Tab): Centered inside SafeAreaRoot with TRIER (merge & sort stacks) + 56x56 red FERMER (X).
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

        public const float DUAL_WINDOW_GAP = 12f;
        public const float MIN_SLOT_SIZE = 68f;

        public InventoryDisplayMode CurrentMode { get; private set; } = InventoryDisplayMode.Hidden;
        public bool IsStandaloneOpen => CurrentMode == InventoryDisplayMode.StandaloneBag;
        public bool IsMachineAttachedOpen => CurrentMode == InventoryDisplayMode.MachineAttached;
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
        private RectTransform _panelRt;
        private Image _panelFrameImg;

        private Text _titleText;
        private Text _subtitleText;
        private Button _sortButton;
        private Text _sortButtonLabel;
        private Button _closeButton;
        private ScrollRect _scrollRect;
        private RectTransform _gridContentRt;
        private GridLayoutGroup _gridLayout;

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
            public Vector2 anchorMin;
            public Vector2 anchorMax;
            public Vector2 pivot;
            public Vector2 sizeDelta;
            public Vector2 anchoredPosition;
        }

        private readonly Dictionary<RectTransform, SavedCardState> _savedCards = new Dictionary<RectTransform, SavedCardState>();
        private RectTransform _currentMachineCard;
        private Vector2 _lastSafeSize;
        private int _lastUnlockedCount = -1;
        private int _currentColumns = 8;
        private float _currentSlotSize = 72f;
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
            UIScaleManager.OnUIScaleChanged += OnUIScaleChanged;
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
            UIScaleManager.OnUIScaleChanged -= OnUIScaleChanged;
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

        private void OnSelectedSlotChanged(int idx)
        {
            if (CurrentMode != InventoryDisplayMode.Hidden)
                RefreshSlotsContent();
        }

        private void OnUIScaleChanged(UIScaleManager _)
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
        // LATE UPDATE: SYNCS ÉTAT A (MACHINE ATTACHED) & HOTBAR VISIBILITY
        // ==========================================================
        private void LateUpdate()
        {
            ResolveReferences();
            if (!_isBuilt) EnsureBuiltUI();

            RectTransform activeMachineCard = FindActiveMachineCard();

            if (activeMachineCard != null)
            {
                bool enteringOrChanged = CurrentMode != InventoryDisplayMode.MachineAttached || activeMachineCard != _currentMachineCard;
                if (enteringOrChanged)
                {
                    RestoreMachineCardIfNeeded();
                    _currentMachineCard = activeMachineCard;
                    SaveCardLayoutIfNeeded(_currentMachineCard);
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

                // Keep InventoryPanel cleanly above backdrop, and DragGhostIcon always on top of everything!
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
        // ACTIVE MACHINE WINDOW DISCOVERY & SAVE/RESTORE
        // ==========================================================
        private RectTransform FindActiveMachineCard()
        {
            if (BasicMachinesUIManager.Instance != null && BasicMachinesUIManager.Instance.IsOpen)
            {
                var ov = GameObject.Find("BasicMachinePanel_Overlay");
                if (ov != null && ov.activeInHierarchy)
                {
                    var card = ov.transform.Find("Card") as RectTransform;
                    if (card != null) return card;
                }
            }

            if (ChickenMachinesUIManager.Instance != null && ChickenMachinesUIManager.Instance.IsOpen)
            {
                var ov = GameObject.Find("ChickenMachinePanel_Overlay");
                if (ov != null && ov.activeInHierarchy)
                {
                    var card = ov.transform.Find("Card") as RectTransform;
                    if (card != null) return card;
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
                        if (win != null) return win;
                    }
                }
            }

            if (aeUI != null && aeUI.ActiveDriveBay != null && aeUI.driveBayPanelRoot != null && aeUI.driveBayPanelRoot.activeInHierarchy)
            {
                var win = aeUI.driveBayPanelRoot.transform.Find("AEDriveBayWindow") as RectTransform;
                if (win != null) return win;
            }

            return null;
        }

        private void SaveCardLayoutIfNeeded(RectTransform card)
        {
            if (card == null || _savedCards.ContainsKey(card)) return;
            _savedCards[card] = new SavedCardState
            {
                anchorMin = card.anchorMin,
                anchorMax = card.anchorMax,
                pivot = card.pivot,
                sizeDelta = card.sizeDelta,
                anchoredPosition = card.anchoredPosition
            };
        }

        private void RestoreMachineCardIfNeeded()
        {
            if (_currentMachineCard != null && _savedCards.TryGetValue(_currentMachineCard, out var saved))
            {
                _currentMachineCard.anchorMin = saved.anchorMin;
                _currentMachineCard.anchorMax = saved.anchorMax;
                _currentMachineCard.pivot = saved.pivot;
                _currentMachineCard.sizeDelta = saved.sizeDelta;
                _currentMachineCard.anchoredPosition = saved.anchoredPosition;
            }
            _currentMachineCard = null;
        }

        // ==========================================================
        // BUILD NANO BANANA 3 INVENTORY PANEL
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

            // Full SafeArea container (backdrop active only in StandaloneBag mode)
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

            // Styled Mechanical Frame Panel (HUD_Machine_MechanicalFrame)
            GameObject panel = new GameObject("InventoryPanel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(_overlayRoot.transform, false);
            _panelRt = panel.GetComponent<RectTransform>();
            _panelRt.anchorMin = new Vector2(0.5f, 0.5f);
            _panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            _panelRt.pivot = new Vector2(0.5f, 0.5f);
            _panelRt.anchoredPosition = Vector2.zero;
            _panelRt.sizeDelta = new Vector2(760f, 320f);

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

            // Inner layout container (padded cleanly inside the riveted steel border)
            GameObject inner = new GameObject("Inner", typeof(RectTransform), typeof(VerticalLayoutGroup));
            inner.transform.SetParent(panel.transform, false);
            var innerRt = inner.GetComponent<RectTransform>();
            innerRt.anchorMin = Vector2.zero;
            innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(28f, 24f);
            innerRt.offsetMax = new Vector2(-28f, -24f);

            var innerVlg = inner.GetComponent<VerticalLayoutGroup>();
            innerVlg.spacing = 8f;
            innerVlg.childControlWidth = true;
            innerVlg.childControlHeight = true;
            innerVlg.childForceExpandWidth = true;
            innerVlg.childForceExpandHeight = false;

            // 1. HEADER ROW (Title + Subtitle | TRIER + 56x56 Red FERMER X)
            GameObject header = new GameObject("HeaderRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            header.transform.SetParent(inner.transform, false);
            var hLe = header.GetComponent<LayoutElement>();
            hLe.minHeight = 56f;
            hLe.preferredHeight = 56f;
            var hlg = header.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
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
            titleGo.GetComponent<LayoutElement>().minHeight = 28f;
            _titleText = titleGo.GetComponent<Text>();
            _titleText.font = font;
            _titleText.text = "INVENTAIRE";
            _titleText.fontStyle = FontStyle.Bold;
            _titleText.fontSize = 22;
            _titleText.alignment = TextAnchor.MiddleLeft;
            _titleText.color = new Color(1.0f, 0.96f, 0.82f, 1f);
            _titleText.raycastTarget = false;
            var tOut = titleGo.AddComponent<Outline>();
            tOut.effectColor = new Color(0f, 0f, 0f, 0.98f);
            tOut.effectDistance = new Vector2(2f, -2f);

            GameObject subGo = new GameObject("Subtitle", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            subGo.transform.SetParent(titleCol.transform, false);
            subGo.GetComponent<LayoutElement>().minHeight = 18f;
            _subtitleText = subGo.GetComponent<Text>();
            _subtitleText.font = font;
            _subtitleText.text = "Glissez un objet vers une machine ou un coffre";
            _subtitleText.fontStyle = FontStyle.Normal;
            _subtitleText.fontSize = 13;
            _subtitleText.alignment = TextAnchor.MiddleLeft;
            _subtitleText.color = new Color(0.75f, 0.89f, 0.99f, 0.95f);
            _subtitleText.raycastTarget = false;
            var sSh = subGo.AddComponent<Shadow>();
            sSh.effectColor = new Color(0f, 0f, 0f, 0.85f);
            sSh.effectDistance = new Vector2(1f, -1f);

            // TRIER Button
            GameObject sortGo = new GameObject("SortButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            sortGo.transform.SetParent(header.transform, false);
            var sortLe = sortGo.GetComponent<LayoutElement>();
            sortLe.minWidth = 104f;
            sortLe.preferredWidth = 104f;
            sortLe.minHeight = 46f;
            sortLe.preferredHeight = 46f;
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
            _sortButtonLabel = sortTxtGo.GetComponent<Text>();
            _sortButtonLabel.font = font;
            _sortButtonLabel.text = "TRIER";
            _sortButtonLabel.fontStyle = FontStyle.Bold;
            _sortButtonLabel.fontSize = 16;
            _sortButtonLabel.alignment = TextAnchor.MiddleCenter;
            _sortButtonLabel.color = Color.white;
            _sortButtonLabel.raycastTarget = false;
            var stOut = sortTxtGo.AddComponent<Outline>();
            stOut.effectColor = new Color(0f, 0f, 0f, 0.95f);
            stOut.effectDistance = new Vector2(1.5f, -1.5f);

            // Red FERMER (X) Button (56 x 56 px — Standalone mode only)
            GameObject closeGo = new GameObject("CloseButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            closeGo.transform.SetParent(header.transform, false);
            var closeLe = closeGo.GetComponent<LayoutElement>();
            closeLe.minWidth = 56f;
            closeLe.preferredWidth = 56f;
            closeLe.minHeight = 56f;
            closeLe.preferredHeight = 56f;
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

            // 2. SCROLLABLE GRID CONTAINER (100% Safari iOS WebGL touch scroll + Drag & Drop compatible!)
            GameObject svGo = new GameObject("SlotsScrollView", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect), typeof(LayoutElement));
            svGo.transform.SetParent(inner.transform, false);
            var svLe = svGo.GetComponent<LayoutElement>();
            svLe.flexibleHeight = 1f;
            svLe.minHeight = 76f;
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
            _gridLayout.cellSize = new Vector2(72f, 72f);
            _gridLayout.spacing = new Vector2(8f, 8f);
            _gridLayout.padding = new RectOffset(6, 6, 6, 6);
            _gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            _gridLayout.constraintCount = 8;
            _gridLayout.childAlignment = TextAnchor.UpperCenter;

            var csf = gridGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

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

            // Create Slot 0 (Pickaxe — shown only in Standalone SAC mode)
            _pickaxeSlotView = CreateSlotWidget(gridGo.transform, "Slot_Pickaxe", -1, DragSlotKind.PlayerPickaxeLocked, font);

            // Create 27 Resource Slots (shown up to ResourceSlotCapacity in both modes)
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

            // Subtle golden hover/selection rim overlay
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

            // Centered 78% Item Icon (0.11 .. 0.89)
            GameObject icGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            icGo.transform.SetParent(sGo.transform, false);
            var icRt = icGo.GetComponent<RectTransform>();
            icRt.anchorMin = new Vector2(0.11f, 0.11f);
            icRt.anchorMax = new Vector2(0.89f, 0.89f);
            icRt.offsetMin = Vector2.zero;
            icRt.offsetMax = Vector2.zero;
            var icImg = icGo.GetComponent<Image>();
            icImg.preserveAspect = true;
            icImg.raycastTarget = false;
            icImg.enabled = false;

            // Crisp bold white quantity text with black Outline (bottom-right: x17, x20)
            GameObject cntGo = new GameObject("Count", typeof(RectTransform), typeof(Text));
            cntGo.transform.SetParent(sGo.transform, false);
            var cntRt = cntGo.GetComponent<RectTransform>();
            cntRt.anchorMin = new Vector2(0.04f, 0.04f);
            cntRt.anchorMax = new Vector2(0.94f, 0.48f);
            cntRt.offsetMin = Vector2.zero;
            cntRt.offsetMax = Vector2.zero;
            var cntTxt = cntGo.GetComponent<Text>();
            cntTxt.font = font;
            cntTxt.fontStyle = FontStyle.Bold;
            cntTxt.fontSize = 18;
            cntTxt.alignment = TextAnchor.LowerRight;
            cntTxt.color = Color.white;
            cntTxt.raycastTarget = false;
            var cntOut = cntGo.AddComponent<Outline>();
            cntOut.effectColor = new Color(0f, 0f, 0f, 0.98f);
            cntOut.effectDistance = new Vector2(1.8f, -1.8f);

            var drag = DraggableSlotUI.Bind(sGo, dragKind, Mathf.Max(0, resIdx));

            int invSlotIndex = resIdx + 1; // 0 = Pickaxe, 1..27 = Resource slots
            btn.onClick.AddListener(() =>
            {
                if (drag != null && drag.ShouldSuppressClick) return;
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

        // ==========================================================
        // REFRESH SLOT CONTENTS & GOLDEN SELECTION RIM
        // ==========================================================
        public void RefreshSlotsContent()
        {
            if (!_isBuilt || inventory == null) return;
            ResolveSprites();

            int cap = inventory.ResourceSlotCapacity;
            _lastUnlockedCount = inventory.MaxSlots;

            if (_titleText != null)
            {
                _titleText.text = CurrentMode == InventoryDisplayMode.StandaloneBag
                    ? $"INVENTAIRE  ({inventory.GetUsedSlotCount()}/{inventory.MaxSlots})"
                    : "INVENTAIRE";
            }

            // Pickaxe Slot (Standalone only)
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

            // Resource Slots
            for (int i = 0; i < _resourceSlotViews.Count; i++)
            {
                var v = _resourceSlotViews[i];
                bool unlocked = i < cap;
                if (v.root != null && v.root.activeSelf != unlocked)
                    v.root.SetActive(unlocked);
                if (!unlocked) continue;

                var st = inventory.GetResourceSlot(i);
                bool has = st.hasItem && st.count > 0;
                if (v.iconImg != null)
                {
                    v.iconImg.sprite = has ? inventory.GetIcon(st.resourceType) : null;
                    v.iconImg.enabled = has && v.iconImg.sprite != null;
                }
                if (v.countText != null)
                {
                    v.countText.text = has ? $"x{st.count}" : "";
                }
                ApplySlotFrameVisual(v, false);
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
        // RESPONSIVE POSITIONING ENGINE (PORTRAIT / LANDSCAPE / PC)
        // ==========================================================
        public void RefreshLayoutNow()
        {
            if (!_isBuilt || _safeAreaRoot == null || _panelRt == null || inventory == null) return;

            Canvas.ForceUpdateCanvases();
            Vector2 safeSize = _safeAreaRoot.rect.size;
            if (safeSize.x < 100f || safeSize.y < 100f)
                safeSize = new Vector2(Screen.width, Screen.height);
            _lastSafeSize = safeSize;

            float safeW = safeSize.x;
            float safeH = safeSize.y;
            bool isPortrait = safeH > safeW;

            const float FRAME_H_PAD = 56f; // 28 left + 28 right
            const float GRID_H_PAD = 12f;  // 6 left + 6 right
            const float GRID_SPACING = 8f;

            if (CurrentMode == InventoryDisplayMode.MachineAttached && _currentMachineCard != null)
            {
                SavedCardState baseState = _savedCards.TryGetValue(_currentMachineCard, out var s)
                    ? s
                    : new SavedCardState { sizeDelta = _currentMachineCard.sizeDelta };

                float maxW = safeW * (isPortrait ? 0.94f : 0.92f);
                float minW = Mathf.Min(maxW, isPortrait ? 430f : 680f);
                float sharedW = Mathf.Clamp(baseState.sizeDelta.x, minW, maxW);

                float innerW = Mathf.Max(220f, sharedW - FRAME_H_PAD - GRID_H_PAD);
                ComputeGridMetrics(innerW, isPortrait, GRID_SPACING, out int cols, out float cellSize);

                int unlockedCount = Mathf.Max(1, inventory.ResourceSlotCapacity);
                int totalRows = Mathf.Max(1, Mathf.CeilToInt((float)unlockedCount / cols));
                int targetVisibleRows = isPortrait ? Mathf.Min(totalRows, 3) : Mathf.Min(totalRows, 2);

                float chromeH = 112f; // Header (56) + inner vertical padding (36) + spacing (8) + grid vert pad (12)
                float desiredInvH = chromeH + targetVisibleRows * cellSize + Mathf.Max(0, targetVisibleRows - 1) * GRID_SPACING;
                float minInvH = chromeH + cellSize;

                float availH = safeH * 0.90f; // Generous SafeArea top + bottom clearance
                float machineH = Mathf.Min(baseState.sizeDelta.y, availH - DUAL_WINDOW_GAP - minInvH);
                float invH = desiredInvH;

                if (machineH + DUAL_WINDOW_GAP + invH > availH)
                {
                    invH = Mathf.Max(minInvH, availH - DUAL_WINDOW_GAP - machineH);
                }
                if (machineH + DUAL_WINDOW_GAP + invH > availH)
                {
                    machineH = Mathf.Max(280f, availH - DUAL_WINDOW_GAP - invH);
                }

                float totalH = machineH + DUAL_WINDOW_GAP + invH;
                // Center vertical pair inside SafeAreaRoot (slight -6px bias in Landscape for top status pills)
                float topY = totalH * 0.5f - (isPortrait ? 0f : 6f);
                float maxTopY = safeH * 0.46f;
                if (topY > maxTopY) topY = maxTopY;

                // Position active Machine window on top
                _currentMachineCard.anchorMin = new Vector2(0.5f, 0.5f);
                _currentMachineCard.anchorMax = new Vector2(0.5f, 0.5f);
                _currentMachineCard.pivot = new Vector2(0.5f, 0.5f);
                _currentMachineCard.sizeDelta = new Vector2(sharedW, machineH);
                _currentMachineCard.anchoredPosition = new Vector2(0f, topY - machineH * 0.5f);

                // Position Inventory Panel EXACTLY 12 px below Machine window with EXACT SAME WIDTH!
                _panelRt.anchorMin = new Vector2(0.5f, 0.5f);
                _panelRt.anchorMax = new Vector2(0.5f, 0.5f);
                _panelRt.pivot = new Vector2(0.5f, 0.5f);
                _panelRt.sizeDelta = new Vector2(sharedW, invH);
                _panelRt.anchoredPosition = new Vector2(0f, topY - machineH - DUAL_WINDOW_GAP - invH * 0.5f);

                ApplyGridMetrics(cols, cellSize, GRID_SPACING);
            }
            else if (CurrentMode == InventoryDisplayMode.StandaloneBag)
            {
                float maxW = safeW * (isPortrait ? 0.94f : 0.88f);
                float sharedW = isPortrait
                    ? Mathf.Clamp(maxW, Mathf.Min(maxW, 430f), 960f)
                    : Mathf.Clamp(maxW, Mathf.Min(maxW, 680f), 920f);

                float innerW = Mathf.Max(220f, sharedW - FRAME_H_PAD - GRID_H_PAD);
                ComputeGridMetrics(innerW, isPortrait, GRID_SPACING, out int cols, out float cellSize);

                int shownCount = Mathf.Max(1, inventory.MaxSlots); // Pickaxe + unlocked resource slots
                int totalRows = Mathf.Max(1, Mathf.CeilToInt((float)shownCount / cols));

                float chromeH = 120f;
                float desiredH = chromeH + totalRows * cellSize + Mathf.Max(0, totalRows - 1) * GRID_SPACING;
                float panelH = Mathf.Clamp(desiredH, 230f, safeH * 0.84f);

                _panelRt.anchorMin = new Vector2(0.5f, 0.5f);
                _panelRt.anchorMax = new Vector2(0.5f, 0.5f);
                _panelRt.pivot = new Vector2(0.5f, 0.5f);
                _panelRt.sizeDelta = new Vector2(sharedW, panelH);
                _panelRt.anchoredPosition = Vector2.zero;

                ApplyGridMetrics(cols, cellSize, GRID_SPACING);
            }

            if (_scrollRect != null)
                _scrollRect.verticalNormalizedPosition = 1f;

            LayoutRebuilder.ForceRebuildLayoutImmediate(_panelRt);
            if (_currentMachineCard != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(_currentMachineCard);
        }

        private void ComputeGridMetrics(float innerW, bool isPortrait, float spacing, out int cols, out float cellSize)
        {
            int maxFitAt68 = Mathf.Max(4, Mathf.FloorToInt((innerW + spacing) / (MIN_SLOT_SIZE + spacing)));
            if (isPortrait)
            {
                // Portrait iPhone 16e: 5 or 6 columns, >= 68x68 px
                cols = Mathf.Clamp(maxFitAt68, 5, 6);
                if (maxFitAt68 < 5) cols = maxFitAt68;
            }
            else
            {
                // Landscape / PC: 8 to 10 columns, >= 68x68 px
                cols = Mathf.Clamp(maxFitAt68, 6, 10);
                if (maxFitAt68 >= 8) cols = Mathf.Clamp(maxFitAt68, 8, 10);
            }

            float rawCell = Mathf.Floor((innerW - spacing * (cols - 1)) / cols);
            cellSize = Mathf.Clamp(rawCell, MIN_SLOT_SIZE, 86f);

            // If clamping up to 68px slightly overflows innerW on ultra-narrow displays, step down 1 column
            while (cols > 4 && (cols * cellSize + (cols - 1) * spacing) > innerW + 2f)
            {
                cols--;
                rawCell = Mathf.Floor((innerW - spacing * (cols - 1)) / cols);
                cellSize = Mathf.Clamp(rawCell, MIN_SLOT_SIZE, 86f);
            }
        }

        private void ApplyGridMetrics(int cols, float cellSize, float spacing)
        {
            _currentColumns = cols;
            _currentSlotSize = cellSize;
            if (_gridLayout == null) return;
            _gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            _gridLayout.constraintCount = cols;
            _gridLayout.cellSize = new Vector2(cellSize, cellSize);
            _gridLayout.spacing = new Vector2(spacing, spacing);

            int fontSz = cellSize >= 76f ? 19 : 17;
            for (int i = 0; i < _resourceSlotViews.Count; i++)
            {
                if (_resourceSlotViews[i].countText != null)
                    _resourceSlotViews[i].countText.fontSize = fontSz;
            }
        }
    }
}
