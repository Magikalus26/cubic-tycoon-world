using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Retina HD Nano Banana 3 HUD Manager for CardAssembler & Multi-Slot SmeltingFactory (1..5 slots):
    /// - Uses 9-Slice HUD_CardAssembler_BG & HUD_SmeltingFactory_BG with strict localScale = Vector3.one!
    /// - Docks cleanly inside InventoryUI's DualWindowContainer (92% SafeArea in Portrait, harmonized in Landscape/PC)
    ///   with exact matching Player Inventory stacked right below and full PC + iPhone 16e Drag & Drop.
    /// - CardAssembler: recipe switch (Carte Slot / Carte Vitesse), 4 square 1:1 ingredient slots,
    ///   central cyan laser engraving gauge (4.0s), square 1:1 output slot + quick-fill from bag.
    /// - SmeltingFactory: top upgrade strip (4x SlotUpgradeCard + 2x SpeedUpgradeCard) + 5 parallel
    ///   columns (Input -> Heat Gauge -> Output) with 48x48px 1:1 square slots in Portrait and live padlock lock state!
    /// </summary>
    public class FactoryMachinesUIManager : MonoBehaviour
    {
        public static FactoryMachinesUIManager Instance { get; private set; }

        [Header("Core References")]
        public InventorySystem inventory;
        public PlayerMining playerMining;

        [Header("Nano Banana 3 9-Slice HUD Backgrounds")]
        public Sprite cardAssemblerBgSprite;
        public Sprite smeltingFactoryBgSprite;
        public Sprite waterPumpBgSprite;

        public CardAssembler ActiveCardAssembler { get; private set; }
        public SmeltingFactory ActiveSmeltingFactory { get; private set; }
        public WaterPump ActiveWaterPump { get; private set; }
        public bool IsOpen => _overlayRoot != null && _overlayRoot.activeSelf;
        public RectTransform CardRect => _cardRt;
        public GameObject OverlayRoot => _overlayRoot;

        private GameObject _overlayRoot;
        private RectTransform _cardRt;
        private Image _cardBgImg;
        private bool _builtPortrait;
        private Font _font;

        // CardAssembler HUD sub-root & widgets
        private GameObject _assemblerBody;
        private Image _assemblerIconImg;
        private Text _assemblerTitleText;
        private Text _assemblerSubtitleText;
        private Button _btnRecipeSlot;
        private Button _btnRecipeSpeed;
        private Image _btnRecipeSlotImg;
        private Image _btnRecipeSpeedImg;
        private readonly Image[] _asmInIcons = new Image[4];
        private readonly Text[] _asmInCounts = new Text[4];
        private readonly GameObject[] _asmInSlotRoots = new GameObject[4];
        private Image _asmProgressFill;
        private Text _asmProgressText;
        private Image _asmOutIcon;
        private Text _asmOutCount;

        // SmeltingFactory HUD sub-root & widgets
        private GameObject _smelterBody;
        private Image _smelterIconImg;
        private Text _smelterTitleText;
        private Text _smelterSubtitleText;
        private readonly Image[] _slotCardIcons = new Image[SmeltingFactory.MAX_SLOT_CARDS];
        private readonly Text[] _slotCardLabels = new Text[SmeltingFactory.MAX_SLOT_CARDS];
        private readonly Image[] _speedCardIcons = new Image[SmeltingFactory.MAX_SPEED_CARDS];
        private readonly Text[] _speedCardLabels = new Text[SmeltingFactory.MAX_SPEED_CARDS];
        private readonly GameObject[] _colRoots = new GameObject[SmeltingFactory.MAX_COLUMNS];
        private readonly Image[] _colInIcons = new Image[SmeltingFactory.MAX_COLUMNS];
        private readonly Text[] _colInCounts = new Text[SmeltingFactory.MAX_COLUMNS];
        private readonly Image[] _colInFrames = new Image[SmeltingFactory.MAX_COLUMNS];
        private readonly Image[] _colProgressFills = new Image[SmeltingFactory.MAX_COLUMNS];
        private readonly Image[] _colOutIcons = new Image[SmeltingFactory.MAX_COLUMNS];
        private readonly Text[] _colOutCounts = new Text[SmeltingFactory.MAX_COLUMNS];
        private readonly Image[] _colOutFrames = new Image[SmeltingFactory.MAX_COLUMNS];
        private readonly Text[] _colLockOverlays = new Text[SmeltingFactory.MAX_COLUMNS];

        // WaterPump HUD sub-root & widgets
        private GameObject _pumpBody;
        private Image _pumpIconImg;
        private Text _pumpTitleText;
        private Text _pumpSubtitleText;
        private Image _pumpStatusBadgeImg;
        private Text _pumpStatusText;
        private Image _pumpWaterGaugeFill;
        private Text _pumpWaterPctText;
        private Image _pumpEnergyFill;
        private Text _pumpEnergyText;
        private Image _pumpOutIcon;
        private Text _pumpOutCount;

        public static FactoryMachinesUIManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<FactoryMachinesUIManager>(FindObjectsInactive.Include);
            if (Instance != null) return Instance;
            var go = new GameObject("FactoryMachinesUIManager");
            Instance = go.AddComponent<FactoryMachinesUIManager>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>(FindObjectsInactive.Include);
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>(FindObjectsInactive.Include);
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_font == null) _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        private void OnDestroy()
        {
            UnsubscribeActive();
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!IsOpen) return;
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
                CloseAll();
        }

        private void UnsubscribeActive()
        {
            if (ActiveCardAssembler != null)
            {
                ActiveCardAssembler.OnAssemblerChanged -= RefreshUI;
                ActiveCardAssembler = null;
            }
            if (ActiveSmeltingFactory != null)
            {
                ActiveSmeltingFactory.OnFactoryChanged -= RefreshUI;
                ActiveSmeltingFactory = null;
            }
            if (ActiveWaterPump != null)
            {
                ActiveWaterPump.OnPumpChanged -= RefreshUI;
                ActiveWaterPump = null;
            }
        }

        public void OpenCardAssembler(CardAssembler assembler)
        {
            if (assembler == null) return;
            EnsureBuiltUI();
            SkillTreeManager.CloseAllMenusExcept(this);
            UnsubscribeActive();

            ActiveCardAssembler = assembler;
            ActiveCardAssembler.OnAssemblerChanged += RefreshUI;

            ApplyChassisSprite(cardAssemblerBgSprite);
            _assemblerBody.SetActive(true);
            _smelterBody.SetActive(false);
            _pumpBody.SetActive(false);

            _overlayRoot.SetActive(true);
            _overlayRoot.transform.SetAsLastSibling();
            InventoryUI.EnsureInstance();
            RefreshUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenSmeltingFactory(SmeltingFactory factory)
        {
            if (factory == null) return;
            EnsureBuiltUI();
            SkillTreeManager.CloseAllMenusExcept(this);
            UnsubscribeActive();

            ActiveSmeltingFactory = factory;
            ActiveSmeltingFactory.OnFactoryChanged += RefreshUI;

            ApplyChassisSprite(smeltingFactoryBgSprite);
            _assemblerBody.SetActive(false);
            _smelterBody.SetActive(true);
            _pumpBody.SetActive(false);

            _overlayRoot.SetActive(true);
            _overlayRoot.transform.SetAsLastSibling();
            InventoryUI.EnsureInstance();
            RefreshUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenWaterPump(WaterPump pump)
        {
            if (pump == null) return;
            EnsureBuiltUI();
            SkillTreeManager.CloseAllMenusExcept(this);
            UnsubscribeActive();

            ActiveWaterPump = pump;
            ActiveWaterPump.OnPumpChanged += RefreshUI;

            ApplyChassisSprite(waterPumpBgSprite);
            _assemblerBody.SetActive(false);
            _smelterBody.SetActive(false);
            _pumpBody.SetActive(true);

            _overlayRoot.SetActive(true);
            _overlayRoot.transform.SetAsLastSibling();
            InventoryUI.EnsureInstance();
            RefreshUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void CloseAll()
        {
            UnsubscribeActive();
            if (_overlayRoot != null)
                _overlayRoot.SetActive(false);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        private void ApplyChassisSprite(Sprite sp)
        {
            if (_cardBgImg == null) return;
            if (sp != null)
            {
                _cardBgImg.sprite = sp;
                _cardBgImg.type = Image.Type.Sliced;
                _cardBgImg.color = Color.white;
            }
            else
            {
                var mh = MachineHUDController.FindOrGet();
                if (mh != null) mh.ApplyFrameToImage(_cardBgImg, MachineHUDCategory.Mechanical);
                else _cardBgImg.color = new Color(0.10f, 0.13f, 0.20f, 0.98f);
            }
        }

        private void EnsureBuiltUI()
        {
            bool curPortrait = Screen.height > Screen.width;
            if (_overlayRoot != null && _builtPortrait == curPortrait) return;
            if (_overlayRoot != null)
            {
                Destroy(_overlayRoot);
                _overlayRoot = null;
            }
            _builtPortrait = curPortrait;

            Canvas canvas = null;
            var inv = inventory != null ? inventory : FindAnyObjectByType<InventorySystem>(FindObjectsInactive.Include);
            if (inv != null && inv.slotWidgets != null && inv.slotWidgets.Length > 0 && inv.slotWidgets[0] != null)
                canvas = inv.slotWidgets[0].GetComponentInParent<Canvas>();
            if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null) return;

            _overlayRoot = new GameObject("FactoryMachinesOverlay", typeof(RectTransform), typeof(Image));
            _overlayRoot.transform.SetParent(canvas.transform, false);
            var ovRt = _overlayRoot.GetComponent<RectTransform>();
            ovRt.anchorMin = Vector2.zero; ovRt.anchorMax = Vector2.one;
            ovRt.offsetMin = Vector2.zero; ovRt.offsetMax = Vector2.zero;
            _overlayRoot.GetComponent<Image>().color = new Color(0.02f, 0.04f, 0.07f, 0.58f);

            var rm = PortraitLayoutManager.GetMetrics();
            float u = rm.uiUnit;
            float portraitMaxW = curPortrait ? Mathf.Round(rm.safeW * 0.92f) : rm.windowWidth;

            var cardGo = new GameObject("FactoryMachineCard", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            cardGo.transform.SetParent(_overlayRoot.transform, false);
            _cardRt = cardGo.GetComponent<RectTransform>();
            _cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            _cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            _cardRt.pivot = new Vector2(0.5f, 0.5f);
            _cardRt.localScale = Vector3.one; // STRICT 1:1 uniform scale (zero distortion!)
            _cardRt.sizeDelta = new Vector2(portraitMaxW, Mathf.Round(340f * u));

            _cardBgImg = cardGo.GetComponent<Image>();
            _cardBgImg.color = Color.white;

            var cardVlg = cardGo.GetComponent<VerticalLayoutGroup>();
            int padH = Mathf.RoundToInt(18f * u);
            int padTop = Mathf.RoundToInt(20f * u);
            int padBot = Mathf.RoundToInt(16f * u);
            cardVlg.padding = new RectOffset(padH, padH, padTop, padBot);
            cardVlg.spacing = Mathf.Round(8f * u);
            cardVlg.childAlignment = TextAnchor.UpperCenter;
            cardVlg.childControlWidth = true;
            cardVlg.childControlHeight = true;
            cardVlg.childForceExpandWidth = true;
            cardVlg.childForceExpandHeight = false;

            var csf = cardGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            CompactWindowScaler.EnsureOn(cardGo, PortraitLayoutManager.LANDSCAPE_WINDOW_PT);

            BuildCardAssemblerBody(cardGo.transform, rm, curPortrait);
            BuildSmeltingFactoryBody(cardGo.transform, rm, curPortrait);
            BuildWaterPumpBody(cardGo.transform, rm, curPortrait);

            PortraitLayoutManager.PolishWindowRetina(_cardRt, rm);
            _overlayRoot.SetActive(false);
        }

        private void BuildCardAssemblerBody(Transform parent, RetinaLayoutMetrics rm, bool isPortrait)
        {
            float u = rm.uiUnit;
            _assemblerBody = MakeVBox(parent, "CardAssemblerBody", Mathf.Round(8f * u));

            // 1. Header
            var header = MakeHBox(_assemblerBody.transform, "Header", rm.spacing, rm.headerHeight);
            _assemblerIconImg = MakeIconBadge(header.transform, rm.iconBadgeSize);
            var tCol = MakeVBox(header.transform, "TitleCol", Mathf.Round(2f * u));
            tCol.GetComponent<LayoutElement>().flexibleWidth = 1f;
            _assemblerTitleText = MakeText(tCol.transform, "ASSEMBLEUR DE CARTES", rm.titleFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, Mathf.Round(24f * u));
            _assemblerSubtitleText = MakeText(tCol.transform, "Gravure Laser (4.0s) • LaserIO", rm.subtitleFontPx, FontStyle.Bold, new Color(0.55f, 0.92f, 1.0f), TextAnchor.MiddleLeft, Mathf.Round(18f * u));
            var closeBtn = MakeButton(header.transform, "X", new Color(0.86f, 0.20f, 0.22f), rm.closeBtnSize, rm.closeBtnSize, CloseAll);
            closeBtn.name = "CloseBtn";

            // 2. Recipe Toggle Row
            var recRow = MakeHBox(_assemblerBody.transform, "RecipeRow", Mathf.Round(8f * u), Mathf.Round(38f * u));
            _btnRecipeSlot = MakeButton(recRow.transform, "CARTE SLOT (+1)", new Color(0.16f, 0.56f, 0.88f), 0f, Mathf.Round(38f * u),
                () => ActiveCardAssembler?.SetRecipe(CardAssemblerRecipe.SlotUpgradeCard), flexW: 1f);
            _btnRecipeSlotImg = _btnRecipeSlot.GetComponent<Image>();
            _btnRecipeSpeed = MakeButton(recRow.transform, "CARTE VITESSE (+35%)", new Color(0.82f, 0.58f, 0.14f), 0f, Mathf.Round(38f * u),
                () => ActiveCardAssembler?.SetRecipe(CardAssemblerRecipe.SpeedUpgradeCard), flexW: 1f);
            _btnRecipeSpeedImg = _btnRecipeSpeed.GetComponent<Image>();

            // 3. 4 Ingredient Square 1:1 Slots
            float slotSz = isPortrait ? Mathf.Round(52f * u) : rm.slotSize;
            var inBox = MakeSectionBox(_assemblerBody.transform, "IngredientsBox", new Color(0.06f, 0.09f, 0.14f, 0.86f));
            var inRow = MakeHBox(inBox.transform, "IngredientsRow", Mathf.Round(8f * u), slotSz);
            inRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                _asmInSlotRoots[i] = MakeSlotWidget(inRow.transform, $"AsmInSlot_{i}", slotSz, DragSlotKind.CardAssemblerInput, idx,
                    out _asmInIcons[i], out _asmInCounts[i], out _, () => OnAssemblerInputClicked(idx));
            }

            // 4. Central Cyan Laser Progress Bar + Output Slot + Quick Fill
            var botRow = MakeHBox(_assemblerBody.transform, "CraftOutputRow", Mathf.Round(10f * u), slotSz);
            var progCol = MakeVBox(botRow.transform, "ProgCol", Mathf.Round(5f * u));
            progCol.GetComponent<LayoutElement>().flexibleWidth = 1f;

            var barBg = new GameObject("LaserGaugeBg", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            barBg.transform.SetParent(progCol.transform, false);
            barBg.GetComponent<Image>().color = new Color(0.05f, 0.08f, 0.13f, 0.96f);
            var bLe = barBg.GetComponent<LayoutElement>();
            bLe.minHeight = Mathf.Round(24f * u); bLe.preferredHeight = Mathf.Round(24f * u);

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(barBg.transform, false);
            var fRt = fillGo.GetComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero; fRt.anchorMax = Vector2.one;
            fRt.offsetMin = new Vector2(2f, 2f); fRt.offsetMax = new Vector2(-2f, -2f);
            _asmProgressFill = fillGo.GetComponent<Image>();
            _asmProgressFill.color = new Color(0.14f, 0.90f, 1.00f, 1f);
            _asmProgressFill.type = Image.Type.Filled;
            _asmProgressFill.fillMethod = Image.FillMethod.Horizontal;

            _asmProgressText = MakeText(barBg.transform, "0% • 4.0s", rm.labelFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter, Mathf.Round(24f * u));
            StretchFull(_asmProgressText.rectTransform);

            MakeButton(progCol.transform, "CHARGER DU SAC", new Color(0.18f, 0.68f, 0.42f), 0f, Mathf.Round(28f * u), OnAssemblerLoadFromBagClicked, flexW: 1f);

            MakeSlotWidget(botRow.transform, "AsmOutSlot", slotSz, DragSlotKind.CardAssemblerOutput, 0,
                out _asmOutIcon, out _asmOutCount, out _, OnAssemblerOutputClicked);
        }

        private void BuildSmeltingFactoryBody(Transform parent, RetinaLayoutMetrics rm, bool isPortrait)
        {
            float u = rm.uiUnit;
            _smelterBody = MakeVBox(parent, "SmeltingFactoryBody", Mathf.Round(7f * u));

            // 1. Header
            var header = MakeHBox(_smelterBody.transform, "Header", rm.spacing, rm.headerHeight);
            _smelterIconImg = MakeIconBadge(header.transform, rm.iconBadgeSize);
            var tCol = MakeVBox(header.transform, "TitleCol", Mathf.Round(2f * u));
            tCol.GetComponent<LayoutElement>().flexibleWidth = 1f;
            _smelterTitleText = MakeText(tCol.transform, "FONDERIE MULTI-SLOTS", rm.titleFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, Mathf.Round(24f * u));
            _smelterSubtitleText = MakeText(tCol.transform, "1 / 5 Slots • Vitesse x1.00 (3.5s)", rm.subtitleFontPx, FontStyle.Bold, new Color(1.0f, 0.78f, 0.36f), TextAnchor.MiddleLeft, Mathf.Round(18f * u));
            var closeBtn = MakeButton(header.transform, "X", new Color(0.86f, 0.20f, 0.22f), rm.closeBtnSize, rm.closeBtnSize, CloseAll);
            closeBtn.name = "CloseBtn";

            // 2. Top Upgrade Strip: 4x SlotUpgradeCard + 2x SpeedUpgradeCard (strict 1:1 square slots!)
            float upgSlotSz = isPortrait ? Mathf.Round(44f * u) : Mathf.Round(50f * u);
            var upgBox = MakeSectionBox(_smelterBody.transform, "UpgradesStrip", new Color(0.06f, 0.09f, 0.14f, 0.88f));
            MakeText(upgBox.transform, "CARTES EXTENSION (4 SLOTS)  •  VITESSE (2 MAX)", rm.subtitleFontPx, FontStyle.Bold, new Color(0.45f, 0.92f, 1.0f), TextAnchor.MiddleCenter, Mathf.Round(16f * u));

            var upgRow = MakeHBox(upgBox.transform, "UpgradesRow", Mathf.Round(6f * u), upgSlotSz);
            upgRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;

            for (int i = 0; i < SmeltingFactory.MAX_SLOT_CARDS; i++)
            {
                int idx = i;
                MakeSlotWidget(upgRow.transform, $"SlotCardSlot_{i}", upgSlotSz, DragSlotKind.SmeltingFactorySlotCard, idx,
                    out _slotCardIcons[i], out _slotCardLabels[i], out _, () => OnSlotCardClicked(idx));
            }
            for (int i = 0; i < SmeltingFactory.MAX_SPEED_CARDS; i++)
            {
                int idx = i;
                MakeSlotWidget(upgRow.transform, $"SpeedCardSlot_{i}", upgSlotSz, DragSlotKind.SmeltingFactorySpeedCard, idx,
                    out _speedCardIcons[i], out _speedCardLabels[i], out _, () => OnSpeedCardClicked(idx));
            }

            // 3. Bottom 5 Parallel Columns Grid (48x48px strict 1:1 square slots in Portrait, 54x54px in Landscape!)
            float colSlotSz = isPortrait ? Mathf.Round(48f * u) : Mathf.Round(54f * u);
            var gridBox = MakeSectionBox(_smelterBody.transform, "ParallelColumnsBox", new Color(0.05f, 0.08f, 0.13f, 0.86f));
            var colsRow = MakeHBox(gridBox.transform, "FiveColumnsRow", Mathf.Round(6f * u), colSlotSz * 2f + Mathf.Round(24f * u));
            colsRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;

            for (int c = 0; c < SmeltingFactory.MAX_COLUMNS; c++)
            {
                int colIdx = c;
                var colGo = MakeVBox(colsRow.transform, $"SmeltCol_{c + 1}", Mathf.Round(4f * u));
                var colLe = colGo.GetComponent<LayoutElement>();
                colLe.minWidth = colSlotSz; colLe.preferredWidth = colSlotSz;
                colLe.flexibleWidth = 1f;
                colGo.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
                _colRoots[c] = colGo;

                // Input slot (square 1:1)
                MakeSlotWidget(colGo.transform, $"SmeltIn_{c}", colSlotSz, DragSlotKind.SmeltingFactoryInput, colIdx,
                    out _colInIcons[c], out _colInCounts[c], out _colInFrames[c], () => OnSmelterInputClicked(colIdx));

                // Compact heat progress bar (orange/cyan)
                var barBg = new GameObject($"HeatBar_{c}", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                barBg.transform.SetParent(colGo.transform, false);
                barBg.GetComponent<Image>().color = new Color(0.08f, 0.11f, 0.16f, 0.96f);
                var barLe = barBg.GetComponent<LayoutElement>();
                barLe.minWidth = colSlotSz; barLe.preferredWidth = colSlotSz;
                barLe.minHeight = Mathf.Round(10f * u); barLe.preferredHeight = Mathf.Round(10f * u);

                var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
                fill.transform.SetParent(barBg.transform, false);
                StretchFull(fill.GetComponent<RectTransform>(), 1f);
                _colProgressFills[c] = fill.GetComponent<Image>();
                _colProgressFills[c].color = new Color(1.0f, 0.52f, 0.12f, 1f);
                _colProgressFills[c].type = Image.Type.Filled;
                _colProgressFills[c].fillMethod = Image.FillMethod.Horizontal;

                // Output slot (square 1:1)
                var outSlotGo = MakeSlotWidget(colGo.transform, $"SmeltOut_{c}", colSlotSz, DragSlotKind.SmeltingFactoryOutput, colIdx,
                    out _colOutIcons[c], out _colOutCounts[c], out _colOutFrames[c], () => OnSmelterOutputClicked(colIdx));

                // Lock overlay badge on Input slot (shown when column is locked!)
                var lockTxt = MakeText(_colInFrames[c].transform, "VERR.", Mathf.RoundToInt(11f * u), FontStyle.Bold, new Color(0.95f, 0.45f, 0.35f), TextAnchor.MiddleCenter, colSlotSz);
                StretchFull(lockTxt.rectTransform);
                _colLockOverlays[c] = lockTxt;
            }
        }

        private void BuildWaterPumpBody(Transform parent, RetinaLayoutMetrics rm, bool isPortrait)
        {
            float u = rm.uiUnit;
            _pumpBody = MakeVBox(parent, "WaterPumpBody", Mathf.Round(8f * u));

            // 1. Header
            var header = MakeHBox(_pumpBody.transform, "Header", rm.spacing, rm.headerHeight);
            _pumpIconImg = MakeIconBadge(header.transform, rm.iconBadgeSize);
            var tCol = MakeVBox(header.transform, "TitleCol", Mathf.Round(2f * u));
            tCol.GetComponent<LayoutElement>().flexibleWidth = 1f;
            _pumpTitleText = MakeText(tCol.transform, "POMPE À EAU", rm.titleFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, Mathf.Round(24f * u));
            _pumpSubtitleText = MakeText(tCol.transform, "15 FE/t • 1 Cellule d'Eau / 4.0s • LaserIO", rm.subtitleFontPx, FontStyle.Bold, new Color(0.36f, 0.88f, 1.0f), TextAnchor.MiddleLeft, Mathf.Round(18f * u));
            var closeBtn = MakeButton(header.transform, "X", new Color(0.86f, 0.20f, 0.22f), rm.closeBtnSize, rm.closeBtnSize, CloseAll);
            closeBtn.name = "CloseBtn";

            // 2. Live Status Pill (ACTIVE / ÉNERGIE MANQUANTE / STOCK PLEIN)
            var statusGo = new GameObject("StatusBanner", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            statusGo.transform.SetParent(_pumpBody.transform, false);
            _pumpStatusBadgeImg = statusGo.GetComponent<Image>();
            _pumpStatusBadgeImg.color = new Color(0.10f, 0.56f, 0.42f, 0.96f);
            var stLe = statusGo.GetComponent<LayoutElement>();
            stLe.minHeight = Mathf.Round(26f * u); stLe.preferredHeight = Mathf.Round(26f * u);
            _pumpStatusText = MakeText(statusGo.transform, "ACTIVE • POMPAGE EN COURS", rm.labelFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter, Mathf.Round(26f * u));
            StretchFull(_pumpStatusText.rectTransform);

            // 3. Hydraulic Core Row: Vertical Blue Water Gauge | FE & Controls | Square 56x56 Output Slot
            float rowH = Mathf.Round(96f * u);
            var coreBox = MakeSectionBox(_pumpBody.transform, "HydraulicCoreBox", new Color(0.05f, 0.09f, 0.14f, 0.88f));
            var coreRow = MakeHBox(coreBox.transform, "HydraulicRow", Mathf.Round(12f * u), rowH);
            coreRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;

            // Vertical blue water tank gauge
            var tankBg = new GameObject("WaterGaugeBg", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            tankBg.transform.SetParent(coreRow.transform, false);
            tankBg.GetComponent<Image>().color = new Color(0.04f, 0.08f, 0.14f, 0.98f);
            var tankLe = tankBg.GetComponent<LayoutElement>();
            tankLe.minWidth = Mathf.Round(36f * u); tankLe.preferredWidth = Mathf.Round(36f * u);
            tankLe.minHeight = rowH; tankLe.preferredHeight = rowH;

            var waterFill = new GameObject("WaterFill", typeof(RectTransform), typeof(Image));
            waterFill.transform.SetParent(tankBg.transform, false);
            StretchFull(waterFill.GetComponent<RectTransform>(), 3f);
            _pumpWaterGaugeFill = waterFill.GetComponent<Image>();
            _pumpWaterGaugeFill.color = new Color(0.16f, 0.78f, 1.00f, 1f);
            _pumpWaterGaugeFill.type = Image.Type.Filled;
            _pumpWaterGaugeFill.fillMethod = Image.FillMethod.Vertical;
            _pumpWaterGaugeFill.fillOrigin = (int)Image.OriginVertical.Bottom;
            _pumpWaterGaugeFill.fillAmount = 0f;

            _pumpWaterPctText = MakeText(tankBg.transform, "0%", Mathf.RoundToInt(11f * u), FontStyle.Bold, Color.white, TextAnchor.MiddleCenter, rowH);
            StretchFull(_pumpWaterPctText.rectTransform);

            // Center FE bar + Collect All button
            var midCol = MakeVBox(coreRow.transform, "MidCol", Mathf.Round(8f * u));
            midCol.GetComponent<LayoutElement>().flexibleWidth = 1f;

            var feBg = new GameObject("EnergyBarBg", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            feBg.transform.SetParent(midCol.transform, false);
            feBg.GetComponent<Image>().color = new Color(0.06f, 0.09f, 0.15f, 0.96f);
            var feLe = feBg.GetComponent<LayoutElement>();
            feLe.minHeight = Mathf.Round(26f * u); feLe.preferredHeight = Mathf.Round(26f * u);

            var feFillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            feFillGo.transform.SetParent(feBg.transform, false);
            StretchFull(feFillGo.GetComponent<RectTransform>(), 2f);
            _pumpEnergyFill = feFillGo.GetComponent<Image>();
            _pumpEnergyFill.color = new Color(0.20f, 0.68f, 1.00f, 1f);
            _pumpEnergyFill.type = Image.Type.Filled;
            _pumpEnergyFill.fillMethod = Image.FillMethod.Horizontal;

            _pumpEnergyText = MakeText(feBg.transform, "0 / 1500 FE (-15 FE/t)", rm.labelFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter, Mathf.Round(26f * u));
            StretchFull(_pumpEnergyText.rectTransform);

            MakeButton(midCol.transform, "RÉCUPÉRER CELLULES", new Color(0.14f, 0.60f, 0.86f), 0f, Mathf.Round(34f * u), OnWaterPumpOutputClicked, flexW: 1f);

            // Exact 1:1 Square Output Slot (56x56 pt!) with full Drag & Drop
            float slotSz = rm.slotSize; // 56x56 pt strict 1:1 square
            var outCol = MakeVBox(coreRow.transform, "OutCol", Mathf.Round(4f * u));
            var outColLe = outCol.GetComponent<LayoutElement>();
            outColLe.minWidth = slotSz + 6f; outColLe.preferredWidth = slotSz + 6f;
            MakeText(outCol.transform, "SORTIE", Mathf.RoundToInt(10.5f * u), FontStyle.Bold, new Color(0.50f, 0.92f, 1.0f), TextAnchor.MiddleCenter, Mathf.Round(14f * u));
            MakeSlotWidget(outCol.transform, "WaterPumpOutSlot", slotSz, DragSlotKind.WaterPumpOutput, 0,
                out _pumpOutIcon, out _pumpOutCount, out _, OnWaterPumpOutputClicked);
        }

        public void RefreshUI()
        {
            if (_overlayRoot == null) return;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>(FindObjectsInactive.Include);
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>(FindObjectsInactive.Include);

            if (ActiveCardAssembler != null) RefreshAssemblerUI(ActiveCardAssembler);
            if (ActiveSmeltingFactory != null) RefreshSmelterUI(ActiveSmeltingFactory);
            if (ActiveWaterPump != null) RefreshWaterPumpUI(ActiveWaterPump);

            if (_cardRt != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(_cardRt);
        }

        private void RefreshWaterPumpUI(WaterPump p)
        {
            if (_pumpIconImg != null && inventory != null)
                _pumpIconImg.sprite = inventory.GetIcon(ResourceType.Building_WaterPump);

            if (p.IsOutputFull)
            {
                _pumpStatusBadgeImg.color = new Color(0.84f, 0.56f, 0.12f, 0.96f);
                _pumpStatusText.text = $"STOCK PLEIN ({p.WaterCellCount}/{WaterPump.MAX_OUTPUT_STACK})";
            }
            else if (p.IsPumpingNow)
            {
                _pumpStatusBadgeImg.color = new Color(0.10f, 0.62f, 0.46f, 0.96f);
                _pumpStatusText.text = "ACTIVE • POMPAGE EN COURS";
            }
            else
            {
                _pumpStatusBadgeImg.color = new Color(0.78f, 0.18f, 0.20f, 0.96f);
                _pumpStatusText.text = "ÉNERGIE MANQUANTE (15 FE/t REQUIS)";
            }

            float pct = p.PumpProgressNormalized;
            _pumpWaterGaugeFill.fillAmount = pct;
            _pumpWaterPctText.text = $"{Mathf.RoundToInt(pct * 100f)}%";

            float feNorm = Mathf.Clamp01(p.EnergyStored / Mathf.Max(1f, p.EnergyCapacity));
            _pumpEnergyFill.fillAmount = feNorm;
            _pumpEnergyText.text = $"{Mathf.RoundToInt(p.EnergyStored)} / {Mathf.RoundToInt(p.EnergyCapacity)} FE (-15 FE/t)";

            Sprite cellSp = inventory != null ? inventory.GetIcon(ResourceType.WaterCell) : null;
            _pumpOutIcon.sprite = cellSp;
            _pumpOutIcon.enabled = cellSp != null;
            _pumpOutIcon.color = p.WaterCellCount > 0 ? Color.white : new Color(1f, 1f, 1f, 0.28f);
            _pumpOutCount.text = p.WaterCellCount > 0 ? $"x{p.WaterCellCount}" : "0";
        }

        private void OnWaterPumpOutputClicked()
        {
            if (ActiveWaterPump == null || inventory == null || ActiveWaterPump.WaterCellCount <= 0) return;
            int fit = inventory.TryAddResourcePartial(ResourceType.WaterCell, ActiveWaterPump.WaterCellCount);
            if (fit > 0)
            {
                ActiveWaterPump.CollectOutput(fit, out _);
                playerMining?.ShowExternalToast($"+{fit} Cellule(s) d'Eau", new Color(0.28f, 0.88f, 1.0f));
            }
            else playerMining?.NotifyInventoryFull();
            RefreshUI();
        }

        private void RefreshAssemblerUI(CardAssembler a)
        {
            if (_assemblerIconImg != null && inventory != null)
                _assemblerIconImg.sprite = inventory.GetIcon(ResourceType.Building_CardAssembler);

            bool isSlotRec = a.SelectedRecipe == CardAssemblerRecipe.SlotUpgradeCard;
            if (_btnRecipeSlotImg != null)
                _btnRecipeSlotImg.color = isSlotRec ? new Color(0.14f, 0.72f, 0.96f) : new Color(0.22f, 0.28f, 0.38f);
            if (_btnRecipeSpeedImg != null)
                _btnRecipeSpeedImg.color = !isSlotRec ? new Color(0.95f, 0.68f, 0.14f) : new Color(0.22f, 0.28f, 0.38f);

            CardAssembler.GetRecipeRequirements(a.SelectedRecipe, out int rC, out int rI, out int rG, out int rT, out ResourceType outT);
            int[] reqs = { rC, rI, rG, rT };
            for (int i = 0; i < 4; i++)
            {
                ResourceType rt = CardAssembler.GetSlotResourceType(i);
                int have = a.GetIngredientCount(i);
                int req = reqs[i];
                Sprite sp = inventory != null ? inventory.GetIcon(rt) : null;
                _asmInIcons[i].sprite = sp;
                _asmInIcons[i].enabled = sp != null;
                _asmInIcons[i].color = req == 0 ? new Color(1f, 1f, 1f, 0.25f) : (have >= req ? Color.white : new Color(1f, 1f, 1f, 0.62f));
                _asmInCounts[i].text = req > 0 ? $"{have}/{req}" : (have > 0 ? $"x{have}" : "-");
                _asmInCounts[i].color = (req > 0 && have >= req) ? new Color(0.40f, 1.0f, 0.62f) : Color.white;
            }

            _asmProgressFill.fillAmount = a.CraftProgressNormalized;
            int pct = Mathf.RoundToInt(a.CraftProgressNormalized * 100f);
            _asmProgressText.text = a.IsCraftingNow
                ? $"GRAVURE LASER : {pct}%"
                : (a.OutputCount > 0 ? $"PRÊT : x{a.OutputCount}" : $"Cible : {ResourceNode.GetMaterialDisplayName(outT)} (4.0s)");

            Sprite outSp = inventory != null ? inventory.GetIcon(a.OutputCount > 0 ? a.OutputType : outT) : null;
            _asmOutIcon.sprite = outSp;
            _asmOutIcon.enabled = outSp != null;
            _asmOutIcon.color = a.OutputCount > 0 ? Color.white : new Color(1f, 1f, 1f, 0.30f);
            _asmOutCount.text = a.OutputCount > 0 ? $"x{a.OutputCount}" : "";
        }

        private void RefreshSmelterUI(SmeltingFactory f)
        {
            if (_smelterIconImg != null && inventory != null)
                _smelterIconImg.sprite = inventory.GetIcon(ResourceType.Building_SmeltingFactory);

            _smelterSubtitleText.text = $"{f.ActiveSlotCount}/5 Slots actifs  •  Vitesse x{f.SpeedMultiplier:0.00} ({f.EffectiveSmeltDuration:0.0}s)";

            Sprite slotCardSp = inventory != null ? inventory.GetIcon(ResourceType.SlotUpgradeCard) : null;
            for (int i = 0; i < SmeltingFactory.MAX_SLOT_CARDS; i++)
            {
                bool eq = i < f.EquippedSlotCards;
                _slotCardIcons[i].sprite = slotCardSp;
                _slotCardIcons[i].enabled = slotCardSp != null;
                _slotCardIcons[i].color = eq ? Color.white : new Color(1f, 1f, 1f, 0.20f);
                _slotCardLabels[i].text = eq ? $"S{i + 2}" : "+S";
            }

            Sprite speedCardSp = inventory != null ? inventory.GetIcon(ResourceType.SpeedUpgradeCard) : null;
            for (int i = 0; i < SmeltingFactory.MAX_SPEED_CARDS; i++)
            {
                bool eq = i < f.EquippedSpeedCards;
                _speedCardIcons[i].sprite = speedCardSp;
                _speedCardIcons[i].enabled = speedCardSp != null;
                _speedCardIcons[i].color = eq ? Color.white : new Color(1f, 1f, 1f, 0.20f);
                _speedCardLabels[i].text = eq ? "+35%" : "VIT";
            }

            for (int c = 0; c < SmeltingFactory.MAX_COLUMNS; c++)
            {
                bool unlocked = f.IsColumnUnlocked(c);
                var col = f.GetColumn(c);

                _colLockOverlays[c].enabled = !unlocked;
                _colInFrames[c].color = unlocked ? new Color(0.16f, 0.22f, 0.32f, 1f) : new Color(0.08f, 0.09f, 0.12f, 0.85f);
                _colOutFrames[c].color = unlocked ? new Color(0.14f, 0.24f, 0.28f, 1f) : new Color(0.08f, 0.09f, 0.12f, 0.85f);

                if (unlocked && col.inputCount > 0)
                {
                    Sprite inSp = inventory != null ? inventory.GetIcon(col.inputType) : null;
                    _colInIcons[c].sprite = inSp;
                    _colInIcons[c].enabled = inSp != null;
                    _colInIcons[c].color = Color.white;
                    _colInCounts[c].text = $"x{col.inputCount}";
                }
                else
                {
                    _colInIcons[c].enabled = false;
                    _colInCounts[c].text = "";
                }

                _colProgressFills[c].fillAmount = unlocked ? f.GetColumnProgressNormalized(c) : 0f;
                _colProgressFills[c].color = (unlocked && col.inputType == ResourceType.RawTungsten)
                    ? new Color(0.16f, 0.90f, 1.00f, 1f)
                    : new Color(1.00f, 0.50f, 0.12f, 1f);

                if (col.outputCount > 0)
                {
                    Sprite outSp = inventory != null ? inventory.GetIcon(col.outputType) : null;
                    _colOutIcons[c].sprite = outSp;
                    _colOutIcons[c].enabled = outSp != null;
                    _colOutIcons[c].color = Color.white;
                    _colOutCounts[c].text = $"x{col.outputCount}";
                }
                else
                {
                    _colOutIcons[c].enabled = false;
                    _colOutCounts[c].text = "";
                }
            }
        }

        // =========================================================================
        // CLICK HANDLERS (COMPLEMENTING FULL DRAG & DROP!)
        // =========================================================================
        private void OnAssemblerLoadFromBagClicked()
        {
            if (ActiveCardAssembler == null || inventory == null) return;
            CardAssembler.GetRecipeRequirements(ActiveCardAssembler.SelectedRecipe, out int rC, out int rI, out int rG, out int rT, out _);
            int[] reqs = { rC, rI, rG, rT };
            int totalLoaded = 0;
            for (int i = 0; i < 4; i++)
            {
                if (reqs[i] <= 0) continue;
                ResourceType rt = CardAssembler.GetSlotResourceType(i);
                int avail = inventory.GetResourceCount(rt);
                if (avail <= 0) continue;
                int want = Mathf.Min(avail, CardAssembler.MAX_SLOT_STACK - ActiveCardAssembler.GetIngredientCount(i));
                if (want <= 0) continue;
                int added = ActiveCardAssembler.AddIngredient(rt, want);
                if (added > 0)
                {
                    inventory.ConsumeResource(rt, added);
                    totalLoaded += added;
                }
            }
            if (totalLoaded > 0)
                playerMining?.ShowExternalToast($"+{totalLoaded} ingrédients chargés !", new Color(0.40f, 1.0f, 0.65f));
            else
                playerMining?.ShowExternalToast("Ingrédients requis manquants dans le sac", new Color(1.0f, 0.52f, 0.28f));
            RefreshUI();
        }

        private void OnAssemblerInputClicked(int slotIdx)
        {
            if (ActiveCardAssembler == null || inventory == null) return;
            int have = ActiveCardAssembler.GetIngredientCount(slotIdx);
            if (have <= 0) return;
            ResourceType rt = CardAssembler.GetSlotResourceType(slotIdx);
            int fit = inventory.TryAddResourcePartial(rt, have);
            if (fit > 0) ActiveCardAssembler.RemoveIngredient(slotIdx, fit, out _);
            else playerMining?.NotifyInventoryFull();
            RefreshUI();
        }

        private void OnAssemblerOutputClicked()
        {
            if (ActiveCardAssembler == null || inventory == null || ActiveCardAssembler.OutputCount <= 0) return;
            int fit = inventory.TryAddResourcePartial(ActiveCardAssembler.OutputType, ActiveCardAssembler.OutputCount);
            if (fit > 0)
            {
                ActiveCardAssembler.CollectOutput(fit, out ResourceType t);
                playerMining?.ShowExternalToast($"+{fit} {ResourceNode.GetMaterialDisplayName(t)}", new Color(0.40f, 1.0f, 0.72f));
            }
            else playerMining?.NotifyInventoryFull();
            RefreshUI();
        }

        private void OnSlotCardClicked(int idx)
        {
            if (ActiveSmeltingFactory == null || inventory == null) return;
            if (idx < ActiveSmeltingFactory.EquippedSlotCards)
            {
                // Remove equipped SlotUpgradeCard (with anti-loss guard!)
                if (!inventory.CanAddResource(ResourceType.SlotUpgradeCard)) { playerMining?.NotifyInventoryFull(); return; }
                if (!ActiveSmeltingFactory.TryRemoveSlotCard(out string err))
                {
                    if (!string.IsNullOrEmpty(err)) playerMining?.ShowExternalToast(err, new Color(1.0f, 0.36f, 0.28f));
                    return;
                }
                inventory.TryAddResourcePartial(ResourceType.SlotUpgradeCard, 1);
                playerMining?.ShowExternalToast("Carte Extension Slot retirée", new Color(0.55f, 0.90f, 1.0f));
            }
            else if (inventory.GetResourceCount(ResourceType.SlotUpgradeCard) > 0)
            {
                if (ActiveSmeltingFactory.TryAddSlotCard(out string msg))
                {
                    inventory.ConsumeResource(ResourceType.SlotUpgradeCard, 1);
                    playerMining?.ShowExternalToast(msg, new Color(0.32f, 0.96f, 0.72f));
                }
            }
            RefreshUI();
        }

        private void OnSpeedCardClicked(int idx)
        {
            if (ActiveSmeltingFactory == null || inventory == null) return;
            if (idx < ActiveSmeltingFactory.EquippedSpeedCards)
            {
                if (!inventory.CanAddResource(ResourceType.SpeedUpgradeCard)) { playerMining?.NotifyInventoryFull(); return; }
                if (ActiveSmeltingFactory.TryRemoveSpeedCard())
                {
                    inventory.TryAddResourcePartial(ResourceType.SpeedUpgradeCard, 1);
                    playerMining?.ShowExternalToast("Carte de Vitesse retirée", new Color(1.0f, 0.82f, 0.34f));
                }
            }
            else if (inventory.GetResourceCount(ResourceType.SpeedUpgradeCard) > 0)
            {
                if (ActiveSmeltingFactory.TryAddSpeedCard(out string msg))
                {
                    inventory.ConsumeResource(ResourceType.SpeedUpgradeCard, 1);
                    playerMining?.ShowExternalToast(msg, new Color(1.0f, 0.84f, 0.24f));
                }
            }
            RefreshUI();
        }

        private void OnSmelterInputClicked(int colIdx)
        {
            if (ActiveSmeltingFactory == null || inventory == null) return;
            var col = ActiveSmeltingFactory.GetColumn(colIdx);
            if (col.inputCount <= 0) return;
            int fit = inventory.TryAddResourcePartial(col.inputType, col.inputCount);
            if (fit > 0) ActiveSmeltingFactory.RemoveInputFromColumn(colIdx, fit, out _);
            else playerMining?.NotifyInventoryFull();
            RefreshUI();
        }

        private void OnSmelterOutputClicked(int colIdx)
        {
            if (ActiveSmeltingFactory == null || inventory == null) return;
            var col = ActiveSmeltingFactory.GetColumn(colIdx);
            if (col.outputCount <= 0) return;
            int fit = inventory.TryAddResourcePartial(col.outputType, col.outputCount);
            if (fit > 0) ActiveSmeltingFactory.CollectOutputFromColumn(colIdx, fit, out _);
            else playerMining?.NotifyInventoryFull();
            RefreshUI();
        }

        // =========================================================================
        // UI BUILDERS (STRICT 1:1 SQUARE SLOTS & ZERO LOCALSCALE DISTORTION!)
        // =========================================================================
        private GameObject MakeHBox(Transform parent, string name, float spacing, float minH)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var h = go.GetComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = minH; le.preferredHeight = minH;
            return go;
        }

        private GameObject MakeVBox(Transform parent, string name, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var v = go.GetComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.childAlignment = TextAnchor.UpperCenter;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            return go;
        }

        private GameObject MakeSectionBox(Transform parent, string name, Color bgCol)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bgCol;
            var v = go.GetComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(8, 8, 6, 6);
            v.spacing = 6f;
            v.childAlignment = TextAnchor.UpperCenter;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            return go;
        }

        private Image MakeIconBadge(Transform parent, float size)
        {
            var go = new GameObject("MachineIcon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.preserveAspect = true;
            img.raycastTarget = false;
            var le = go.GetComponent<LayoutElement>();
            le.minWidth = size; le.preferredWidth = size;
            le.minHeight = size; le.preferredHeight = size;
            return img;
        }

        private GameObject MakeSlotWidget(
            Transform parent, string name, float size, DragSlotKind kind, int slotIdx,
            out Image iconOut, out Text countOut, out Image frameOut, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement), typeof(DraggableSlotUI));
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one;
            var le = go.GetComponent<LayoutElement>();
            le.minWidth = size; le.preferredWidth = size;
            le.minHeight = size; le.preferredHeight = size;

            frameOut = go.GetComponent<Image>();
            frameOut.color = new Color(0.14f, 0.20f, 0.30f, 1f);
            var mh = MachineHUDController.FindOrGet();
            if (mh != null && mh.slotNormalSprite != null)
            {
                frameOut.sprite = mh.slotNormalSprite;
                frameOut.type = Image.Type.Simple;
                frameOut.color = Color.white;
            }

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = frameOut;
            btn.onClick.AddListener(() =>
            {
                var d = go.GetComponent<DraggableSlotUI>();
                if (d != null && d.ShouldSuppressClick) return;
                onClick?.Invoke();
            });

            var drag = go.GetComponent<DraggableSlotUI>();
            drag.slotKind = kind;
            drag.slotIndex = slotIdx;

            var icGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            icGo.transform.SetParent(go.transform, false);
            var icRt = icGo.GetComponent<RectTransform>();
            icRt.anchorMin = new Vector2(0.10f, 0.10f);
            icRt.anchorMax = new Vector2(0.90f, 0.90f);
            icRt.offsetMin = Vector2.zero; icRt.offsetMax = Vector2.zero;
            iconOut = icGo.GetComponent<Image>();
            iconOut.preserveAspect = true;
            iconOut.raycastTarget = false;
            iconOut.enabled = false;

            countOut = MakeText(go.transform, "", 13, FontStyle.Bold, Color.white, TextAnchor.LowerRight, size);
            StretchFull(countOut.rectTransform, 3f);
            return go;
        }

        private Button MakeButton(Transform parent, string label, Color bgCol, float width, float height, UnityEngine.Events.UnityAction onClick, float flexW = 0f)
        {
            var go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = bgCol;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);
            var le = go.GetComponent<LayoutElement>();
            if (width > 0f) { le.minWidth = width; le.preferredWidth = width; }
            if (flexW > 0f) le.flexibleWidth = flexW;
            le.minHeight = height; le.preferredHeight = height;

            var txt = MakeText(go.transform, label, 13, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter, height);
            txt.resizeTextForBestFit = true; txt.resizeTextMinSize = 10; txt.resizeTextMaxSize = 16;
            StretchFull(txt.rectTransform, 4f);
            return btn;
        }

        private Text MakeText(Transform parent, string text, int fontSize, FontStyle style, Color col, TextAnchor align, float height)
        {
            var go = new GameObject("Txt", typeof(RectTransform), typeof(Text), typeof(LayoutElement), typeof(Outline));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font;
            t.text = text;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = col;
            t.alignment = align;
            t.raycastTarget = false;
            var outl = go.GetComponent<Outline>();
            outl.effectColor = new Color(0f, 0f, 0f, 0.95f);
            outl.effectDistance = new Vector2(1.5f, -1.5f);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = height; le.preferredHeight = height;
            return t;
        }

        private static void StretchFull(RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }
    }
}
