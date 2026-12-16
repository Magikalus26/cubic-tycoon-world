using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Dedicated Bio-themed mobile HUD (MachineHUDController) for the Chickens/Roost Overhaul:
    /// 1) Couveuse à Poules (ChickenIncubator) : Craft ONLY the 3 starter chickens (Wood, Stone, Gravel)
    ///    inside a true IncubatorScrollView -> Viewport (RectMask2D + raycastable Image) -> Content
    ///    (top-anchored VLG + ContentSizeFitter PreferredSize) + permanent styled right-side Scrollbar,
    ///    ForwardDragToScrollRect on every recipe card & button (ZERO DraggableSlotUI conflict!),
    ///    in-place updates (NEVER destroys cards during scroll/drag!), and Up/Down Arrow keyboard scrolling!
    /// 2) Nid de Reproduction (ChickenBreederBlock) : 2 Parent Slots + Heart Progress Gauge (10s) + Live Odds + Output Slot
    ///    with live in-place progress bar updates so Drag & Drop is never interrupted.
    /// </summary>
    public class ChickenMachinesUIManager : MonoBehaviour
    {
        public static ChickenMachinesUIManager Instance { get; private set; }

        public InventorySystem inventory;
        public PlayerMining playerMining;

        public ChickenIncubator ActiveIncubator { get; private set; }
        public ChickenBreederBlock ActiveBreeder { get; private set; }
        public ScrollRect ScrollView => _scrollRect;
        public Scrollbar VerticalScrollbar => _verticalScrollbar;

        public bool IsOpen => _overlayRoot != null && _overlayRoot.activeSelf;

        private struct IncubatorCardView
        {
            public ResourceType chicken;
            public Text costText;
            public Button craftButton;
            public Image craftBtnImg;
            public Text craftBtnLabel;
        }

        private GameObject _overlayRoot;
        private RectTransform _cardRt;
        private Image _cardFrameImg;
        private Image _machineIconImg;
        private Image _statusLedImg;
        private Text _statusText;
        private Text _titleText;
        private Text _subtitleText;
        private RectTransform _viewportRt;
        private RectTransform _contentRoot;
        private ScrollRect _scrollRect;
        private Scrollbar _verticalScrollbar;
        private Font _font;
        private float _refreshTimer;

        // Cached Incubator card views (updated IN-PLACE so scrolling/dragging is NEVER cancelled!)
        private readonly List<IncubatorCardView> _incubatorCards = new List<IncubatorCardView>(4);
        private bool _incubatorCardsBuilt;

        // Cached Breeder progress bar widgets (updated IN-PLACE during ticks!)
        private Image _breederBarFill;
        private Text _breederBarLabel;
        private Image _breederHeartFill;
        private Image _breederArrowFill;
        private int _lastBreederSlotHash = -1;

        private const float KEYBOARD_SCROLL_PX_PER_SEC = 440f;

        public static ChickenMachinesUIManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<ChickenMachinesUIManager>();
            if (Instance != null) return Instance;
            var go = new GameObject("ChickenMachinesUIManager");
            Instance = go.AddComponent<ChickenMachinesUIManager>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_font == null) _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        private void Start()
        {
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (inventory != null)
                inventory.OnInventoryChanged += HandleInventoryChanged;
        }

        private void OnDestroy()
        {
            if (inventory != null)
                inventory.OnInventoryChanged -= HandleInventoryChanged;
            if (Instance == this) Instance = null;
        }

        private void HandleInventoryChanged()
        {
            if (!IsOpen) return;
            if (ActiveIncubator != null)
                RefreshIncubatorCardsInPlace();
        }

        private void Update()
        {
            if (!IsOpen) return;

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    CloseAll();
                    return;
                }

                // Bonus PC keyboard navigation: smooth Up / Down Arrow scrolling!
                if (_scrollRect != null && _contentRoot != null && _viewportRt != null)
                {
                    float dir = 0f;
                    if (kb.upArrowKey.isPressed) dir += 1f;
                    if (kb.downArrowKey.isPressed) dir -= 1f;
                    if (Mathf.Abs(dir) > 0.01f)
                    {
                        float overflowH = Mathf.Max(1f, _contentRoot.rect.height - _viewportRt.rect.height);
                        float normDelta = (dir * KEYBOARD_SCROLL_PX_PER_SEC * Time.unscaledDeltaTime) / overflowH;
                        _scrollRect.verticalNormalizedPosition = Mathf.Clamp01(_scrollRect.verticalNormalizedPosition + normDelta);
                    }
                }
            }

            _refreshTimer -= Time.deltaTime;
            if (_refreshTimer <= 0f)
            {
                _refreshTimer = 0.20f;
                if (ActiveIncubator != null)
                    RefreshIncubatorCardsInPlace(); // Never destroys cards while scrolling!
                else if (ActiveBreeder != null)
                    RefreshBreederSmart();
            }
        }

        public void OpenIncubator(ChickenIncubator inc)
        {
            if (inc == null) return;
            EnsureBuiltUI();
            SkillTreeManager.CloseAllMenusExcept(this);
            ClearActive();
            ActiveIncubator = inc;
            ActiveIncubator.OnIncubatorChanged += RefreshIncubatorCardsInPlace;

            _overlayRoot.SetActive(true);
            _overlayRoot.transform.SetAsLastSibling();

            RebuildIncubatorOnce();
            ResetScrollToTop();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenBreeder(ChickenBreederBlock breeder)
        {
            if (breeder == null) return;
            EnsureBuiltUI();
            SkillTreeManager.CloseAllMenusExcept(this);
            ClearActive();
            ActiveBreeder = breeder;
            ActiveBreeder.OnBreederChanged += RefreshBreederSmart;

            _overlayRoot.SetActive(true);
            _overlayRoot.transform.SetAsLastSibling();

            _incubatorCardsBuilt = false;
            _lastBreederSlotHash = -1;
            RebuildBreederFull();
            ResetScrollToTop();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void CloseAll()
        {
            ClearActive();
            if (_overlayRoot != null) _overlayRoot.SetActive(false);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void RefreshActiveUI()
        {
            if (!IsOpen) return;
            if (ActiveIncubator != null)
            {
                if (!_incubatorCardsBuilt) RebuildIncubatorOnce();
                else RefreshIncubatorCardsInPlace();
            }
            else if (ActiveBreeder != null)
            {
                RefreshBreederSmart();
            }
        }

        private void ClearActive()
        {
            if (ActiveIncubator != null) ActiveIncubator.OnIncubatorChanged -= RefreshIncubatorCardsInPlace;
            if (ActiveBreeder != null) ActiveBreeder.OnBreederChanged -= RefreshBreederSmart;
            ActiveIncubator = null;
            ActiveBreeder = null;
        }

        private void ResetScrollToTop()
        {
            if (_scrollRect == null || _contentRoot == null) return;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_contentRoot);
            if (_cardRt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_cardRt);
            _scrollRect.StopMovement();
            _scrollRect.verticalNormalizedPosition = 1f;
            if (_verticalScrollbar != null) _verticalScrollbar.value = 1f;
        }

        private bool _builtPortrait;

        private void EnsureBuiltUI()
        {
            bool curPortrait = Screen.height > Screen.width;
            if (_overlayRoot != null && _builtPortrait == curPortrait) return;
            if (_overlayRoot != null)
            {
                Destroy(_overlayRoot);
                _overlayRoot = null;
                _incubatorCardsBuilt = false;
            }
            _builtPortrait = curPortrait;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();

            Canvas canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null) return;
            Transform parent = canvas.transform.Find("SafeAreaRoot") ?? canvas.transform;

            var rm = PortraitLayoutManager.GetMetrics();
            float u = rm.uiUnit;

            _overlayRoot = new GameObject("ChickenMachinePanel_Overlay", typeof(RectTransform), typeof(Image));
            _overlayRoot.transform.SetParent(parent, false);
            var rootRt = _overlayRoot.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero; rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero; rootRt.offsetMax = Vector2.zero;
            _overlayRoot.GetComponent<Image>().color = new Color(0.04f, 0.07f, 0.11f, 0.72f);

            var card = new GameObject("Card", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            card.transform.SetParent(_overlayRoot.transform, false);
            _cardRt = card.GetComponent<RectTransform>();
            _cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            _cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            _cardRt.pivot = new Vector2(0.5f, 0.5f);
            _cardRt.anchoredPosition = Vector2.zero;
            _cardRt.localScale = Vector3.one;
            _cardRt.sizeDelta = new Vector2(rm.windowWidth, Mathf.Round((rm.isPortrait ? 310f : 230f) * u));
            PortraitWidthGuard.EnsureOn(card, PortraitLayoutManager.LANDSCAPE_WINDOW_PT, respectTopHud: true);
            CompactWindowScaler.EnsureOn(card, PortraitLayoutManager.LANDSCAPE_WINDOW_PT, respectTopHud: true);
            _cardFrameImg = card.GetComponent<Image>();
            _cardFrameImg.color = new Color(0.14f, 0.19f, 0.14f, 0.98f);

            var vlg = card.GetComponent<VerticalLayoutGroup>();
            int padH = rm.padding + Mathf.RoundToInt(6f * u);
            int padV = rm.padding + Mathf.RoundToInt(4f * u);
            vlg.padding = new RectOffset(padH, padH, padV, padV);
            vlg.spacing = rm.spacing;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

            // Header (Clean 2-line header + detached 44x44pt Red Close X)
            var header = CreateRow(card.transform, "Header", rm.headerHeight, rm.spacing);
            var icoBox = new GameObject("IconBadge", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            icoBox.transform.SetParent(header, false);
            icoBox.GetComponent<Image>().color = new Color(0.08f, 0.12f, 0.09f, 0.94f);
            var ibLe = icoBox.GetComponent<LayoutElement>();
            ibLe.minWidth = rm.iconBadgeSize; ibLe.preferredWidth = rm.iconBadgeSize;
            ibLe.minHeight = rm.iconBadgeSize; ibLe.preferredHeight = rm.iconBadgeSize;
            var icoGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            icoGo.transform.SetParent(icoBox.transform, false);
            var irt = icoGo.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0.08f, 0.08f); irt.anchorMax = new Vector2(0.92f, 0.92f);
            irt.offsetMin = Vector2.zero; irt.offsetMax = Vector2.zero;
            _machineIconImg = icoGo.GetComponent<Image>();
            _machineIconImg.preserveAspect = true;

            var titleBox = new GameObject("TitleBox", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            titleBox.transform.SetParent(header, false);
            titleBox.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var tvlg = titleBox.GetComponent<VerticalLayoutGroup>();
            tvlg.spacing = Mathf.Round(3f * u); tvlg.childControlWidth = true; tvlg.childControlHeight = true;
            tvlg.childForceExpandWidth = true; tvlg.childForceExpandHeight = false;
            tvlg.childAlignment = TextAnchor.MiddleLeft;
            _titleText = CreateText(titleBox.transform, "POULES", rm.titleFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, Mathf.Round(24f * u));
            _titleText.resizeTextForBestFit = false;

            var statusRow = new GameObject("StatusRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            statusRow.transform.SetParent(titleBox.transform, false);
            var srLe = statusRow.GetComponent<LayoutElement>(); srLe.minHeight = Mathf.Round(18f * u); srLe.preferredHeight = Mathf.Round(20f * u);
            var shlg = statusRow.GetComponent<HorizontalLayoutGroup>();
            shlg.spacing = Mathf.Round(5f * u); shlg.childAlignment = TextAnchor.MiddleLeft;
            shlg.childControlWidth = true; shlg.childControlHeight = true;
            shlg.childForceExpandWidth = false; shlg.childForceExpandHeight = false;
            var ledGo = new GameObject("LED", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            ledGo.transform.SetParent(statusRow.transform, false);
            float ledSz = Mathf.Round(14f * u);
            var lLe = ledGo.GetComponent<LayoutElement>(); lLe.minWidth = ledSz; lLe.preferredWidth = ledSz; lLe.minHeight = ledSz; lLe.preferredHeight = ledSz;
            _statusLedImg = ledGo.GetComponent<Image>(); _statusLedImg.preserveAspect = true;
            var stGo = new GameObject("StatusTxt", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            stGo.transform.SetParent(statusRow.transform, false);
            stGo.GetComponent<LayoutElement>().flexibleWidth = 1f;
            _statusText = stGo.GetComponent<Text>();
            _statusText.font = _font; _statusText.fontSize = rm.statusFontPx; _statusText.fontStyle = FontStyle.Bold;
            _statusText.alignment = TextAnchor.MiddleLeft;

            var closeBtn = CreateButton(header, "X", new Color(0.88f, 0.20f, 0.22f), rm.closeBtnSize, rm.closeBtnSize, CloseAll);
            closeBtn.name = "CloseBtn";
            var cTxt = closeBtn.GetComponentInChildren<Text>();
            if (cTxt != null) cTxt.fontSize = Mathf.RoundToInt(20f * u);

            _subtitleText = CreateText(card.transform, "", rm.subtitleFontPx, FontStyle.Bold, new Color(0.95f, 0.90f, 0.65f), TextAnchor.MiddleLeft, Mathf.Round(18f * u));
            _subtitleText.gameObject.SetActive(!rm.isPortrait);

            // =========================================================================
            // IncubatorScrollView -> Viewport (RectMask2D + Raycast Image) -> Content
            //                     -> IncubatorScrollbar (Visible right-edge Scrollbar)
            // =========================================================================
            var svGo = new GameObject("IncubatorScrollView", typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(LayoutElement));
            svGo.transform.SetParent(card.transform, false);
            var svBg = svGo.GetComponent<Image>();
            svBg.color = new Color(0.04f, 0.08f, 0.06f, 0.45f);
            svBg.raycastTarget = true;
            var svLe = svGo.GetComponent<LayoutElement>();
            svLe.flexibleHeight = 1f;
            svLe.minHeight = 160f;

            // Viewport child (RectMask2D + alpha=0.01 raycastable Image, leaves 20px on right for Scrollbar)
            var vpGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            vpGo.transform.SetParent(svGo.transform, false);
            _viewportRt = vpGo.GetComponent<RectTransform>();
            _viewportRt.anchorMin = Vector2.zero;
            _viewportRt.anchorMax = Vector2.one;
            _viewportRt.offsetMin = Vector2.zero;
            _viewportRt.offsetMax = new Vector2(-20f, 0f);
            var vpImg = vpGo.GetComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0.01f);
            vpImg.raycastTarget = true;

            // Content child (Top-anchored 0,1..1,1, Pivot 0.5,1 + VLG Spacing=10, Padding=8 + CSF PreferredSize)
            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(vpGo.transform, false);
            _contentRoot = contentGo.GetComponent<RectTransform>();
            _contentRoot.anchorMin = new Vector2(0f, 1f);
            _contentRoot.anchorMax = new Vector2(1f, 1f);
            _contentRoot.pivot = new Vector2(0.5f, 1f);
            _contentRoot.anchoredPosition = Vector2.zero;
            _contentRoot.sizeDelta = Vector2.zero;

            var cvlg = contentGo.GetComponent<VerticalLayoutGroup>();
            cvlg.spacing = 10f;
            cvlg.padding = new RectOffset(8, 8, 8, 12);
            cvlg.childControlWidth = true;
            cvlg.childControlHeight = true;
            cvlg.childForceExpandWidth = true;
            cvlg.childForceExpandHeight = false;

            var csf = contentGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Visible styled vertical Scrollbar on the right edge (draggable on PC & mobile!)
            var sbGo = new GameObject("IncubatorScrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(svGo.transform, false);
            var sbRt = sbGo.GetComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(1f, 0.5f);
            sbRt.anchoredPosition = new Vector2(-2f, 0f);
            sbRt.sizeDelta = new Vector2(16f, -4f);
            var sbTrack = sbGo.GetComponent<Image>();
            sbTrack.color = new Color(0.08f, 0.12f, 0.10f, 0.92f);

            var slideArea = new GameObject("SlidingArea", typeof(RectTransform));
            slideArea.transform.SetParent(sbGo.transform, false);
            var saRt = slideArea.GetComponent<RectTransform>();
            saRt.anchorMin = Vector2.zero; saRt.anchorMax = Vector2.one;
            saRt.offsetMin = new Vector2(2f, 4f); saRt.offsetMax = new Vector2(-2f, -4f);

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(slideArea.transform, false);
            var handleRt = handleGo.GetComponent<RectTransform>();
            handleRt.anchorMin = Vector2.zero; handleRt.anchorMax = Vector2.one;
            handleRt.offsetMin = Vector2.zero; handleRt.offsetMax = Vector2.zero;
            var handleImg = handleGo.GetComponent<Image>();
            handleImg.color = new Color(0.95f, 0.78f, 0.24f, 0.96f);
            var hOut = handleGo.AddComponent<Outline>();
            hOut.effectColor = new Color(0.05f, 0.08f, 0.05f, 0.95f);
            hOut.effectDistance = new Vector2(1.2f, -1.2f);

            _verticalScrollbar = sbGo.GetComponent<Scrollbar>();
            _verticalScrollbar.direction = Scrollbar.Direction.BottomToTop;
            _verticalScrollbar.handleRect = handleRt;
            _verticalScrollbar.targetGraphic = handleImg;
            _verticalScrollbar.size = 0.45f;
            _verticalScrollbar.value = 1f;

            // Wire ScrollRect strictly (vertical = true, horizontal = false, Elastic, scrollSensitivity = 35)
            _scrollRect = svGo.GetComponent<ScrollRect>();
            _scrollRect.viewport = _viewportRt;
            _scrollRect.content = _contentRoot;
            _scrollRect.vertical = true;
            _scrollRect.horizontal = false;
            _scrollRect.movementType = ScrollRect.MovementType.Elastic;
            _scrollRect.elasticity = 0.1f;
            _scrollRect.inertia = true;
            _scrollRect.decelerationRate = 0.135f;
            _scrollRect.scrollSensitivity = 35f;
            _scrollRect.verticalScrollbar = _verticalScrollbar;
            _scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

            MobileScrollRectFixer.EnsureOn(_scrollRect);
            _overlayRoot.SetActive(false);
        }

        // =========================================================================
        // COUVEUSE À POULES (BUILD ONCE + IN-PLACE UPDATES — ZERO SCROLL CANCEL!)
        // =========================================================================
        private void RebuildIncubatorOnce()
        {
            if (ActiveIncubator == null || _contentRoot == null) return;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();

            ClearChildren(_contentRoot);
            _incubatorCards.Clear();

            var hud = MachineHUDController.FindOrGet();
            if (hud != null) hud.ApplyFrameToImage(_cardFrameImg, MachineHUDCategory.Bio);

            _titleText.text = "COUVEUSE À POULES";
            _subtitleText.text = "Faites éclore les 4 poules de départ (Bois, Pierre, Gravier, Sable) :";
            if (_machineIconImg != null && inventory != null)
                _machineIconImg.sprite = inventory.GetIcon(ResourceType.Building_ChickenIncubator);
            hud?.UpdateStatusBadge(_statusLedImg, _statusText, true, "Chaleur active • Prêt à éclore");

            var rm = PortraitLayoutManager.GetMetrics();
            float u = rm.uiUnit;
            foreach (ResourceType chicken in ChickenIncubator.StarterChickens)
            {
                var row = new GameObject($"Card_{chicken}", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                row.transform.SetParent(_contentRoot, false);
                var rowBg = row.GetComponent<Image>();
                rowBg.color = new Color(0.11f, 0.17f, 0.13f, 0.96f);
                rowBg.raycastTarget = true;
                row.AddComponent<ForwardDragToScrollRect>();

                var rLe = row.GetComponent<LayoutElement>();
                rLe.minHeight = Mathf.Round(74f * u);
                rLe.preferredHeight = Mathf.Round(78f * u);

                var hlg = row.GetComponent<HorizontalLayoutGroup>();
                int cp = Mathf.RoundToInt(8f * u);
                hlg.padding = new RectOffset(cp, cp, cp, cp);
                hlg.spacing = rm.spacing;
                hlg.childAlignment = TextAnchor.MiddleLeft;
                hlg.childControlWidth = true; hlg.childControlHeight = true;
                hlg.childForceExpandWidth = false; hlg.childForceExpandHeight = false;

                var icGo = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                icGo.transform.SetParent(row.transform, false);
                var icImg = icGo.GetComponent<Image>();
                icImg.sprite = inventory != null ? inventory.GetIcon(chicken) : null;
                icImg.preserveAspect = true;
                icImg.raycastTarget = false;
                var icLe = icGo.GetComponent<LayoutElement>();
                icLe.minWidth = rm.slotSize; icLe.preferredWidth = rm.slotSize;
                icLe.minHeight = rm.slotSize; icLe.preferredHeight = rm.slotSize;

                var info = new GameObject("Info", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
                info.transform.SetParent(row.transform, false);
                info.GetComponent<LayoutElement>().flexibleWidth = 1f;
                var ivlg = info.GetComponent<VerticalLayoutGroup>();
                ivlg.spacing = Mathf.Round(3f * u); ivlg.childControlWidth = true; ivlg.childControlHeight = true;

                var nameTxt = CreateText(info.transform, ResourceNode.GetMaterialDisplayName(chicken), rm.statusFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, Mathf.Round(20f * u));
                nameTxt.raycastTarget = false;

                var costTxt = CreateText(info.transform, "", rm.subtitleFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, Mathf.Round(20f * u));
                costTxt.supportRichText = true;
                costTxt.raycastTarget = false;

                ResourceType captured = chicken;
                var btn = CreateButton(row.transform, "ÉCLORE", new Color(0.18f, 0.78f, 0.36f), Mathf.Round(78f * u), Mathf.Round(38f * u),
                    () =>
                    {
                        if (ActiveIncubator != null)
                        {
                            ActiveIncubator.TryCraftStarterChicken(captured, inventory, playerMining);
                            RefreshIncubatorCardsInPlace();
                        }
                    });
                var bTxt = btn.GetComponentInChildren<Text>(true);
                if (bTxt != null) bTxt.fontSize = rm.labelFontPx;
                btn.gameObject.AddComponent<ForwardDragToScrollRect>();

                _incubatorCards.Add(new IncubatorCardView
                {
                    chicken = chicken,
                    costText = costTxt,
                    craftButton = btn,
                    craftBtnImg = btn.GetComponent<Image>(),
                    craftBtnLabel = btn.GetComponentInChildren<Text>()
                });
            }
            if (_cardRt != null) PortraitLayoutManager.PolishWindowRetina(_cardRt, rm);

            // Helpful Genetics progression tip card at bottom of list (ensures rich scrollable content!)
            var tipCard = new GameObject("Tip_GeneticsProgression", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            tipCard.transform.SetParent(_contentRoot, false);
            var tipImg = tipCard.GetComponent<Image>();
            tipImg.color = new Color(0.08f, 0.13f, 0.16f, 0.90f);
            tipImg.raycastTarget = true;
            tipCard.AddComponent<ForwardDragToScrollRect>();
            var tipLe = tipCard.GetComponent<LayoutElement>();
            tipLe.minHeight = 68f; tipLe.preferredHeight = 72f;
            var tipTxt = CreateText(tipCard.transform,
                "Astuce Génétique : Croisez vos poules dans le Nid de Reproduction pour découvrir Charbon, Cuivre, Fer et Diamant !",
                13, FontStyle.Italic, new Color(0.84f, 0.95f, 0.88f), TextAnchor.MiddleCenter);
            var tipRt = tipTxt.GetComponent<RectTransform>();
            tipRt.anchorMin = Vector2.zero; tipRt.anchorMax = Vector2.one;
            tipRt.offsetMin = new Vector2(12f, 6f); tipRt.offsetMax = new Vector2(-12f, -6f);
            tipTxt.raycastTarget = false;

            _incubatorCardsBuilt = true;
            RefreshIncubatorCardsInPlace();
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_contentRoot);
            MobileScrollRectFixer.EnsureOn(_scrollRect);
        }

        private void RefreshIncubatorCardsInPlace()
        {
            if (ActiveIncubator == null || !_incubatorCardsBuilt) return;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();

            for (int c = 0; c < _incubatorCards.Count; c++)
            {
                var card = _incubatorCards[c];
                List<ResourceCost> costs = ChickenIncubator.GetStarterChickenCosts(card.chicken);
                bool canAfford = inventory != null && inventory.HasResources(costs);

                if (card.costText != null && costs != null)
                {
                    var parts = new string[costs.Count];
                    for (int i = 0; i < costs.Count; i++)
                    {
                        int owned = inventory != null ? inventory.GetResourceCount(costs[i].resourceType) : 0;
                        string hex = owned >= costs[i].amount ? "#6DFF7C" : "#FF6E64";
                        parts[i] = $"<color={hex}>{owned}/{costs[i].amount} {ResourceNode.GetMaterialDisplayName(costs[i].resourceType)}</color>";
                    }
                    card.costText.text = string.Join("  +  ", parts);
                }

                if (card.craftButton != null)
                    card.craftButton.interactable = canAfford;
                if (card.craftBtnImg != null)
                    card.craftBtnImg.color = canAfford ? new Color(0.18f, 0.78f, 0.36f) : new Color(0.32f, 0.35f, 0.40f);
                if (card.craftBtnLabel != null)
                    card.craftBtnLabel.text = canAfford ? "ÉCLORE" : "MANQUANT";
            }
        }

        // =========================================================================
        // NID DE REPRODUCTION GÉNÉTIQUE (SMART IN-PLACE PROGRESS REFRESH!)
        // =========================================================================
        private int ComputeBreederSlotHash(ChickenBreederBlock br)
        {
            if (br == null) return 0;
            unchecked
            {
                int h = 17;
                h = h * 31 + (br.HasParentA ? ((int)br.ParentA + 1) : 0);
                h = h * 31 + (br.HasParentB ? ((int)br.ParentB + 1) : 0);
                h = h * 31 + (br.HasOutput ? ((int)br.OffspringType * 100 + br.OffspringCount) : 0);
                h = h * 31 + br.BeddingCount;
                return h;
            }
        }

        private void RefreshBreederSmart()
        {
            if (ActiveBreeder == null || _contentRoot == null) return;
            var br = ActiveBreeder;
            int slotHash = ComputeBreederSlotHash(br);
            if (slotHash != _lastBreederSlotHash)
            {
                RebuildBreederFull();
                return;
            }

            // Slots unchanged -> update ONLY progress gauges & status text in-place (zero drag interruption!)
            var hud = MachineHUDController.FindOrGet();
            string st = br.CanBreedNow
                ? $"Reproduction ({Mathf.RoundToInt(br.BreedProgressNormalized * 100f)}% • {br.ActiveCycleDuration:F0}s)"
                : (!br.HasParentA || !br.HasParentB ? "Placez 2 Poules Parents" : "Sortie pleine");
            hud?.UpdateStatusBadge(_statusLedImg, _statusText, br.CanBreedNow, st);

            if (_breederBarFill != null) _breederBarFill.fillAmount = br.BreedProgressNormalized;
            if (_breederBarLabel != null)
                _breederBarLabel.text = $"CYCLE : {Mathf.RoundToInt(br.BreedProgressNormalized * 100f)}%  •  Litière boost : {br.BeddingCount}/{ChickenBreederBlock.MAX_BEDDING_STACK}";
            if (_breederHeartFill != null) _breederHeartFill.fillAmount = br.BreedProgressNormalized;
            if (_breederArrowFill != null) _breederArrowFill.fillAmount = br.BreedProgressNormalized;
        }

        private void RebuildBreederFull()
        {
            if (ActiveBreeder == null || _contentRoot == null) return;
            var br = ActiveBreeder;
            _lastBreederSlotHash = ComputeBreederSlotHash(br);

            ClearChildren(_contentRoot);
            _breederBarFill = null;
            _breederBarLabel = null;
            _breederHeartFill = null;
            _breederArrowFill = null;

            var hud = MachineHUDController.FindOrGet();
            if (hud != null) hud.ApplyFrameToImage(_cardFrameImg, MachineHUDCategory.Bio);

            _titleText.text = "NID DE REPRODUCTION GÉNÉTIQUE";
            _subtitleText.text = ChickenBreederBlock.DescribeOdds(br.HasParentA, br.ParentA, br.HasParentB, br.ParentB);
            if (_machineIconImg != null && inventory != null)
                _machineIconImg.sprite = inventory.GetIcon(ResourceType.Building_ChickenBreeder);

            string st = br.CanBreedNow
                ? $"Reproduction ({Mathf.RoundToInt(br.BreedProgressNormalized * 100f)}% • {br.ActiveCycleDuration:F0}s)"
                : (!br.HasParentA || !br.HasParentB ? "Placez 2 Poules Parents" : "Sortie pleine");
            hud?.UpdateStatusBadge(_statusLedImg, _statusText, br.CanBreedNow, st);

            // Progress Bar
            var barBg = new GameObject("ProgressBarBg", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            barBg.transform.SetParent(_contentRoot, false);
            barBg.GetComponent<Image>().color = new Color(0.08f, 0.11f, 0.14f, 0.95f);
            barBg.GetComponent<LayoutElement>().minHeight = 30f;

            var barFillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            barFillGo.transform.SetParent(barBg.transform, false);
            var bfrt = barFillGo.GetComponent<RectTransform>();
            bfrt.anchorMin = Vector2.zero; bfrt.anchorMax = Vector2.one;
            bfrt.offsetMin = new Vector2(3f, 3f); bfrt.offsetMax = new Vector2(-3f, -3f);
            _breederBarFill = barFillGo.GetComponent<Image>();
            _breederBarFill.color = new Color(0.95f, 0.28f, 0.44f);
            _breederBarFill.type = Image.Type.Filled;
            _breederBarFill.fillMethod = Image.FillMethod.Horizontal;
            _breederBarFill.fillAmount = br.BreedProgressNormalized;

            _breederBarLabel = CreateText(barBg.transform,
                $"CYCLE : {Mathf.RoundToInt(br.BreedProgressNormalized * 100f)}%  •  Litière boost : {br.BeddingCount}/{ChickenBreederBlock.MAX_BEDDING_STACK}",
                13, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            var blRt = _breederBarLabel.GetComponent<RectTransform>();
            blRt.anchorMin = Vector2.zero; blRt.anchorMax = Vector2.one;
            blRt.offsetMin = Vector2.zero; blRt.offsetMax = Vector2.zero;

            bool isPortrait = Screen.width < Screen.height;
            var slotsRow = CreateRow(_contentRoot, "BreederSlots", isPortrait ? 110f : 132f, isPortrait ? 6f : 10f);

            CreateSlotBox(slotsRow, "PARENT A", DragSlotKind.ChickenBreederParentA, br.HasParentA, br.ParentA, br.HasParentA ? 1 : 0, () =>
            {
                if (inventory != null && br.HasParentA && inventory.CanAddResource(br.ParentA))
                {
                    if (br.RemoveParentA(out ResourceType t)) inventory.TryAddResource(t, 1);
                    RebuildBreederFull();
                }
            });

            if (hud != null && hud.heartEmpty != null)
            {
                hud.CreateHeartGauge(slotsRow, isPortrait ? new Vector2(36f, 36f) : new Vector2(54f, 54f), out _breederHeartFill);
                _breederHeartFill.fillAmount = br.BreedProgressNormalized;
            }

            CreateSlotBox(slotsRow, "PARENT B", DragSlotKind.ChickenBreederParentB, br.HasParentB, br.ParentB, br.HasParentB ? 1 : 0, () =>
            {
                if (inventory != null && br.HasParentB && inventory.CanAddResource(br.ParentB))
                {
                    if (br.RemoveParentB(out ResourceType t)) inventory.TryAddResource(t, 1);
                    RebuildBreederFull();
                }
            });

            if (hud != null && hud.arrowEmpty != null)
            {
                hud.CreateArrowGauge(slotsRow, isPortrait ? new Vector2(36f, 28f) : new Vector2(48f, 38f), out _breederArrowFill);
                _breederArrowFill.fillAmount = br.BreedProgressNormalized;
            }

            CreateSlotBox(slotsRow, "SORTIE", DragSlotKind.ChickenBreederOutput, br.HasOutput, br.OffspringType, br.OffspringCount, () =>
            {
                if (inventory != null && br.HasOutput && inventory.CanAddResource(br.OffspringType))
                {
                    int taken = br.CollectOffspring(br.OffspringCount, out ResourceType t);
                    if (taken > 0) inventory.TryAddResource(t, taken);
                    RebuildBreederFull();
                }
            });

            CreateSlotBox(slotsRow, "LITIÈRE", DragSlotKind.ChickenBreederBedding, br.BeddingCount > 0, ResourceType.Wood, br.BeddingCount, () =>
            {
                if (inventory != null && br.BeddingCount > 0 && inventory.CanAddResource(ResourceType.Wood))
                {
                    int taken = br.RemoveBedding(br.BeddingCount);
                    if (taken > 0) inventory.TryAddResource(ResourceType.Wood, taken);
                    RebuildBreederFull();
                }
            });

            CreateText(_contentRoot, "Glissez 2 poules depuis votre inventaire ci-dessous vers Parent A & Parent B (et Bois/Gravier en Litière)",
                12, FontStyle.Italic, new Color(0.84f, 0.96f, 0.86f), TextAnchor.MiddleCenter, 28f);

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_contentRoot);
            MobileScrollRectFixer.EnsureOn(_scrollRect);
        }

        private void CreateSlotBox(Transform parent, string label, DragSlotKind dragKind, bool hasItem, ResourceType type, int count, UnityEngine.Events.UnityAction onClick)
        {
            bool isPortrait = Screen.width < Screen.height;
            var box = new GameObject($"Slot_{label}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            box.transform.SetParent(parent, false);
            box.GetComponent<Image>().color = hasItem ? new Color(0.18f, 0.28f, 0.20f, 0.96f) : new Color(0.10f, 0.13f, 0.16f, 0.92f);
            var le = box.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minWidth = 54f;
            le.preferredWidth = isPortrait ? 76f : 120f;
            le.minHeight = isPortrait ? 104f : 124f;
            var vlg = box.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4); vlg.spacing = 2f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

            var hdr = CreateText(box.transform, label, 11, FontStyle.Bold, new Color(0.86f, 0.92f, 0.80f), TextAnchor.MiddleCenter, 16f);
            hdr.resizeTextForBestFit = true; hdr.resizeTextMinSize = 8; hdr.resizeTextMaxSize = 12;

            var icoGo = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            icoGo.transform.SetParent(box.transform, false);
            var img = icoGo.GetComponent<Image>();
            img.preserveAspect = true;
            img.sprite = (hasItem && inventory != null) ? inventory.GetIcon(type) : null;
            img.enabled = img.sprite != null;
            var ile = icoGo.GetComponent<LayoutElement>();
            ile.minHeight = isPortrait ? 44f : 56f; ile.preferredHeight = isPortrait ? 44f : 56f;

            string sub = hasItem ? $"{ResourceNode.GetMaterialDisplayName(type)} x{count}" : "(Vide)";
            var subTxt = CreateText(box.transform, sub, 11, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter, 20f);
            subTxt.resizeTextForBestFit = true; subTxt.resizeTextMinSize = 8; subTxt.resizeTextMaxSize = 12;

            var dragComp = DraggableSlotUI.Bind(box, dragKind, 0);
            box.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (dragComp != null && dragComp.ShouldSuppressClick) return;
                onClick?.Invoke();
            });
        }

        private Transform CreateRow(Transform parent, string name, float height, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing; hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true; hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false; hlg.childForceExpandHeight = false;
            var le = go.GetComponent<LayoutElement>(); le.minHeight = height; le.preferredHeight = height;
            return go.transform;
        }

        private Text CreateText(Transform parent, string text, int size, FontStyle style, Color col, TextAnchor align, float height = 0f)
        {
            var go = new GameObject("Txt", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font; t.text = text; t.fontSize = size; t.fontStyle = style; t.color = col; t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            if (height > 0f)
            {
                var le = go.AddComponent<LayoutElement>();
                le.minHeight = height; le.preferredHeight = height;
            }
            return t;
        }

        private Button CreateButton(Transform parent, string label, Color bg, float width, float height, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject($"Btn_{label}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bg;
            var le = go.GetComponent<LayoutElement>();
            le.minWidth = width; le.preferredWidth = width; le.minHeight = height; le.preferredHeight = height;
            var btn = go.GetComponent<Button>();
            btn.onClick.AddListener(onClick);
            var txt = CreateText(go.transform, label, 15, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            var trt = txt.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(6f, 2f); trt.offsetMax = new Vector2(-6f, -2f);
            return btn;
        }

        private static void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
                Destroy(t.GetChild(i).gameObject);
        }
    }
}
