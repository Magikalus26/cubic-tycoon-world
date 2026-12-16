using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Self-building mobile-friendly cel-shaded UI for the 3 Early/Mid-Game Basic Machines:
    /// 1) Four à Charbon (CoalFurnace — 0 FE, burns Coal/Charcoal/Wood/Sawdust, smelts Copper/Iron/Sand->Glass/Wood->Charcoal)
    /// 2) Tailleuse de Bois (WoodCutter — 10 FE/t or Manual, 1 Wood -> 4 WoodPlank + 1 Sawdust | 2 Wood -> 1 ReinforcedBeam)
    /// 3) Tailleuse de Pierre (StoneCutter — 12 FE/t, 1 Stone -> 2 Bricks/Gravel/Sand | 2 SteelIngot -> 4 SteelPlate)
    /// Every window has a dedicated top-right RÉSEAU button connected to LogisticsNetworkUIManager.
    /// </summary>
    public class BasicMachinesUIManager : MonoBehaviour
    {
        public static BasicMachinesUIManager Instance { get; private set; }

        public InventorySystem inventory;
        public PlayerMining playerMining;

        [Header("Custom Cel-Shaded UI Sprites")]
        public Sprite windowFrameSprite;
        public Sprite slotNormalSprite;

        public CoalFurnace ActiveCoalFurnace { get; private set; }
        public WoodCutter ActiveWoodCutter { get; private set; }
        public StoneCutter ActiveStoneCutter { get; private set; }

        public bool IsOpen => _overlayRoot != null && _overlayRoot.activeSelf;

        private GameObject _overlayRoot;
        private RectTransform _cardRt;
        private VerticalLayoutGroup _cardVlg;
        private LayoutElement _headerLe;
        private LayoutElement _iconBadgeLe;
        private LayoutElement _ledLe;
        private LayoutElement _barsLe;
        private LayoutElement _modesLe;
        private LayoutElement _slotsLe;
        private Button _closeBtn;
        private Image _cardFrameImg;
        private Image _machineIconImg;
        private Image _statusLedImg;
        private Text _statusText;
        private Text _titleText;
        private Text _subtitleText;
        private Button _networkBtn;
        private Image _bar1Fill;
        private Text _bar1Label;
        private Image _bar2Fill;
        private Text _bar2Label;
        private Transform _slotsRow;
        private Transform _modesRow;
        private Transform _actionsRow;

        private Font _font;
        private float _uiRefreshTimer;

        public static BasicMachinesUIManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<BasicMachinesUIManager>();
            if (Instance != null) return Instance;
            var go = new GameObject("BasicMachinesUIManager");
            Instance = go.AddComponent<BasicMachinesUIManager>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!IsOpen) return;

            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                CloseAll();
                return;
            }

            _uiRefreshTimer -= Time.deltaTime;
            if (_uiRefreshTimer <= 0f)
            {
                _uiRefreshTimer = 0.20f;
                RefreshActivePanel();
            }
        }

        public void OpenCoalFurnace(CoalFurnace furnace)
        {
            if (furnace == null) return;
            EnsureBuiltUI();
            SkillTreeManager.CloseAllMenusExcept(this);
            ClearActive();
            ActiveCoalFurnace = furnace;
            ActiveCoalFurnace.OnFurnaceChanged += RefreshActivePanel;
            _overlayRoot.SetActive(true);
            RefreshActivePanel();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenWoodCutter(WoodCutter cutter)
        {
            if (cutter == null) return;
            EnsureBuiltUI();
            SkillTreeManager.CloseAllMenusExcept(this);
            ClearActive();
            ActiveWoodCutter = cutter;
            ActiveWoodCutter.OnCutterChanged += RefreshActivePanel;
            _overlayRoot.SetActive(true);
            RefreshActivePanel();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenStoneCutter(StoneCutter cutter)
        {
            if (cutter == null) return;
            EnsureBuiltUI();
            SkillTreeManager.CloseAllMenusExcept(this);
            ClearActive();
            ActiveStoneCutter = cutter;
            ActiveStoneCutter.OnCutterChanged += RefreshActivePanel;
            _overlayRoot.SetActive(true);
            RefreshActivePanel();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void CloseAll()
        {
            ClearActive();
            if (_overlayRoot != null) _overlayRoot.SetActive(false);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        private void ClearActive()
        {
            if (ActiveCoalFurnace != null) ActiveCoalFurnace.OnFurnaceChanged -= RefreshActivePanel;
            if (ActiveWoodCutter != null) ActiveWoodCutter.OnCutterChanged -= RefreshActivePanel;
            if (ActiveStoneCutter != null) ActiveStoneCutter.OnCutterChanged -= RefreshActivePanel;
            ActiveCoalFurnace = null;
            ActiveWoodCutter = null;
            ActiveStoneCutter = null;
        }

        private void OpenNetworkForCurrent()
        {
            Component target = (Component)ActiveCoalFurnace ?? (Component)ActiveWoodCutter ?? ActiveStoneCutter;
            if (target == null) return;
            var node = NetworkNodeComponent.EnsureOn(target.gameObject);
            var netUI = FindAnyObjectByType<LogisticsNetworkUIManager>();
            if (netUI != null) netUI.OpenForMachine(node);
        }

        private void EnsureBuiltUI()
        {
            if (_overlayRoot != null) return;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();

            Canvas canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null) return;
            Transform overlayParent = canvas.transform.Find("SafeAreaRoot") ?? canvas.transform;

            _overlayRoot = new GameObject("BasicMachinePanel_Overlay", typeof(RectTransform), typeof(Image));
            _overlayRoot.transform.SetParent(overlayParent, false);
            var rootRt = _overlayRoot.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;
            _overlayRoot.GetComponent<Image>().color = new Color(0.04f, 0.07f, 0.12f, 0.72f);

            // Centered card strictly sized in native Retina Canvas units (localScale = Vector3.one!)
            var rm = PortraitLayoutManager.GetMetrics();
            float u = rm.uiUnit;
            var card = new GameObject("Card", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            card.transform.SetParent(_overlayRoot.transform, false);
            _cardRt = card.GetComponent<RectTransform>();
            _cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            _cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            _cardRt.pivot = new Vector2(0.5f, 0.5f);
            _cardRt.anchoredPosition = Vector2.zero;
            _cardRt.localScale = Vector3.one;
            _cardRt.sizeDelta = new Vector2(rm.windowWidth, Mathf.Round(290f * u));
            PortraitWidthGuard.EnsureOn(card, PortraitLayoutManager.LANDSCAPE_WINDOW_PT, respectTopHud: true);
            CompactWindowScaler.EnsureOn(card, PortraitLayoutManager.LANDSCAPE_WINDOW_PT, respectTopHud: true);
            _cardFrameImg = card.GetComponent<Image>();
            if (windowFrameSprite != null)
            {
                _cardFrameImg.sprite = windowFrameSprite;
                _cardFrameImg.type = Image.Type.Sliced;
                _cardFrameImg.pixelsPerUnitMultiplier = 1.55f;
                _cardFrameImg.color = Color.white;
            }
            else
            {
                _cardFrameImg.color = new Color(0.11f, 0.16f, 0.24f, 0.98f);
            }
            _cardVlg = card.GetComponent<VerticalLayoutGroup>();
            int padH = rm.padding + Mathf.RoundToInt(6f * u);
            int padV = rm.padding + Mathf.RoundToInt(4f * u);
            _cardVlg.padding = new RectOffset(padH, padH, padV, padV);
            _cardVlg.spacing = rm.spacing;
            _cardVlg.childControlWidth = true;
            _cardVlg.childControlHeight = true;
            _cardVlg.childForceExpandWidth = true;
            _cardVlg.childForceExpandHeight = false;

            // Header Row: Machine Icon + 2-Line Title/Status + detached 44x44pt Red Close X
            var header = CreateRow(card.transform, "Header", rm.headerHeight, rm.spacing);
            _headerLe = header.GetComponent<LayoutElement>();

            var icoBox = new GameObject("MachineIconBadge", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            icoBox.transform.SetParent(header, false);
            icoBox.GetComponent<Image>().color = new Color(0.06f, 0.09f, 0.15f, 0.92f);
            _iconBadgeLe = icoBox.GetComponent<LayoutElement>();
            _iconBadgeLe.minWidth = rm.iconBadgeSize; _iconBadgeLe.preferredWidth = rm.iconBadgeSize;
            _iconBadgeLe.minHeight = rm.iconBadgeSize; _iconBadgeLe.preferredHeight = rm.iconBadgeSize;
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
            tvlg.spacing = Mathf.Round(3f * u);
            tvlg.childAlignment = TextAnchor.MiddleLeft;
            tvlg.childControlWidth = true; tvlg.childControlHeight = true;
            tvlg.childForceExpandWidth = true; tvlg.childForceExpandHeight = false;

            _titleText = CreateText(titleBox.transform, "MACHINE", rm.titleFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft);
            _titleText.resizeTextForBestFit = false;
            _titleText.horizontalOverflow = HorizontalWrapMode.Wrap;

            // Live Status LED + compact Status badge (Line 2 of the 2-line header)
            var statusRow = new GameObject("StatusRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            statusRow.transform.SetParent(titleBox.transform, false);
            var statusRowLe = statusRow.GetComponent<LayoutElement>();
            statusRowLe.minHeight = Mathf.Round(18f * u); statusRowLe.preferredHeight = Mathf.Round(20f * u);
            var shlg = statusRow.GetComponent<HorizontalLayoutGroup>();
            shlg.spacing = Mathf.Round(5f * u); shlg.childAlignment = TextAnchor.MiddleLeft;
            shlg.childControlWidth = true; shlg.childControlHeight = true;
            shlg.childForceExpandWidth = false; shlg.childForceExpandHeight = false;

            var ledGo = new GameObject("StatusLED", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            ledGo.transform.SetParent(statusRow.transform, false);
            float ledSz = Mathf.Round(14f * u);
            _ledLe = ledGo.GetComponent<LayoutElement>();
            _ledLe.minWidth = ledSz; _ledLe.preferredWidth = ledSz; _ledLe.minHeight = ledSz; _ledLe.preferredHeight = ledSz;
            _statusLedImg = ledGo.GetComponent<Image>();
            _statusLedImg.preserveAspect = true;

            var stGo = new GameObject("StatusTxt", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            stGo.transform.SetParent(statusRow.transform, false);
            stGo.GetComponent<LayoutElement>().flexibleWidth = 1f;
            _statusText = stGo.GetComponent<Text>();
            _statusText.font = _font; _statusText.fontSize = rm.statusFontPx; _statusText.fontStyle = FontStyle.Bold;
            _statusText.alignment = TextAnchor.MiddleLeft;
            _statusText.horizontalOverflow = HorizontalWrapMode.Wrap;

            _subtitleText = CreateText(card.transform, "", rm.subtitleFontPx, FontStyle.Normal, new Color(0.80f, 0.90f, 0.99f), TextAnchor.MiddleLeft, Mathf.Round(18f * u));

            // Direct Wi-Fi item transfer removed from machines — physical LaserIO LaserNodes handle item transfer!
            _networkBtn = CreateButton(header, "RÉSEAU", new Color(0.10f, 0.62f, 0.88f), 104f, 48f, OpenNetworkForCurrent);
            if (_networkBtn != null) _networkBtn.gameObject.SetActive(false);
            _closeBtn = CreateButton(header, "X", new Color(0.88f, 0.20f, 0.22f), rm.closeBtnSize, rm.closeBtnSize, CloseAll);
            if (_closeBtn != null)
            {
                _closeBtn.name = "CloseBtn";
                _closeBtn.transition = Selectable.Transition.ColorTint;
                var cImg = _closeBtn.GetComponent<Image>();
                if (cImg != null)
                {
                    cImg.sprite = null;
                    cImg.color = new Color(0.88f, 0.20f, 0.22f, 1f);
                }
                var cTxt = _closeBtn.GetComponentInChildren<Text>();
                if (cTxt != null) cTxt.fontSize = Mathf.RoundToInt(20f * u);
            }

            // Bars Row (Flame/Energy + Progress)
            var barsRow = CreateRow(card.transform, "Bars", rm.barHeight, rm.spacing);
            _barsLe = barsRow.GetComponent<LayoutElement>();
            (_bar1Fill, _bar1Label) = CreateBar(barsRow, new Color(0.96f, 0.48f, 0.12f), rm);
            (_bar2Fill, _bar2Label) = CreateBar(barsRow, new Color(0.24f, 0.84f, 0.42f), rm);

            // Modes Row (for WoodCutter / StoneCutter)
            _modesRow = CreateRow(card.transform, "Modes", Mathf.Round(34f * u), rm.spacing);
            _modesLe = _modesRow.GetComponent<LayoutElement>();

            // Tightly centered 1:1 Square Slots + Gauges Row (label above, exact 56x56pt square slot below!)
            float slotsRowH = rm.slotSize + Mathf.Round(24f * u);
            _slotsRow = CreateRow(card.transform, "Slots", slotsRowH, rm.spacing);
            _slotsLe = _slotsRow.GetComponent<LayoutElement>();
            var sHlg = _slotsRow.GetComponent<HorizontalLayoutGroup>();
            if (sHlg != null) { sHlg.childAlignment = TextAnchor.MiddleCenter; sHlg.childForceExpandWidth = false; }

            // Redundant Drag hint hidden in Portrait (Inventory panel below already shows full clean hint!)
            _actionsRow = CreateRow(card.transform, "DragHintRow", Mathf.Round(20f * u), rm.spacing);
            CreateText(_actionsRow, "Glissez vos ressources depuis l'inventaire ci-dessous", rm.subtitleFontPx, FontStyle.Italic, new Color(0.76f, 0.94f, 1.0f), TextAnchor.MiddleCenter);
            _actionsRow.gameObject.SetActive(false);

            _overlayRoot.SetActive(false);
        }

        public void RefreshActiveUI() => RefreshActivePanel();

        private void RefreshActivePanel()
        {
            if (!IsOpen) return;
            ClearChildren(_modesRow);
            ClearChildren(_slotsRow);

            var rm = PortraitLayoutManager.GetMetrics();
            float u = rm.uiUnit;
            bool isPortrait = rm.isPortrait;

            // Keep native Retina padding, spacing, header & font sizes synchronized on orientation change
            if (_cardVlg != null)
            {
                int padH = rm.padding + Mathf.RoundToInt(6f * u);
                int padV = rm.padding + Mathf.RoundToInt(4f * u);
                _cardVlg.padding = new RectOffset(padH, padH, padV, padV);
                _cardVlg.spacing = rm.spacing;
            }
            if (_headerLe != null) { _headerLe.minHeight = rm.headerHeight; _headerLe.preferredHeight = rm.headerHeight; }
            if (_iconBadgeLe != null)
            {
                _iconBadgeLe.minWidth = rm.iconBadgeSize; _iconBadgeLe.preferredWidth = rm.iconBadgeSize;
                _iconBadgeLe.minHeight = rm.iconBadgeSize; _iconBadgeLe.preferredHeight = rm.iconBadgeSize;
            }
            if (_ledLe != null)
            {
                float ledSz = Mathf.Round(14f * u);
                _ledLe.minWidth = ledSz; _ledLe.preferredWidth = ledSz; _ledLe.minHeight = ledSz; _ledLe.preferredHeight = ledSz;
            }
            if (_closeBtn != null && _closeBtn.GetComponent<LayoutElement>() is LayoutElement closeLe)
            {
                closeLe.minWidth = rm.closeBtnSize; closeLe.preferredWidth = rm.closeBtnSize;
                closeLe.minHeight = rm.closeBtnSize; closeLe.preferredHeight = rm.closeBtnSize;
            }
            if (_barsLe != null) { _barsLe.minHeight = rm.barHeight; _barsLe.preferredHeight = rm.barHeight; }
            if (_modesLe != null) { float mh = Mathf.Round(32f * u); _modesLe.minHeight = mh; _modesLe.preferredHeight = mh; }
            if (_slotsLe != null)
            {
                float sh = rm.slotSize + Mathf.Round(24f * u);
                _slotsLe.minHeight = sh; _slotsLe.preferredHeight = sh;
            }
            if (_titleText != null) _titleText.fontSize = rm.titleFontPx;
            if (_statusText != null) _statusText.fontSize = rm.statusFontPx;
            if (_bar1Label != null) _bar1Label.fontSize = rm.labelFontPx;
            if (_bar2Label != null) _bar2Label.fontSize = rm.labelFontPx;
            if (_subtitleText != null)
            {
                _subtitleText.fontSize = rm.subtitleFontPx;
                // Strict 2-line clean header in Portrait: hide cramped recipe subtitle wall!
                _subtitleText.gameObject.SetActive(!isPortrait);
            }

            var slotsHlg = _slotsRow != null ? _slotsRow.GetComponent<HorizontalLayoutGroup>() : null;
            if (slotsHlg != null)
            {
                slotsHlg.spacing = Mathf.Round(6f * u);
                slotsHlg.childAlignment = TextAnchor.MiddleCenter;
                slotsHlg.childForceExpandWidth = false;
            }

            var hud = MachineHUDController.FindOrGet();

            if (ActiveCoalFurnace != null)
            {
                var f = ActiveCoalFurnace;
                if (hud != null) hud.ApplyFrameToImage(_cardFrameImg, MachineHUDCategory.Thermal);
                if (_machineIconImg != null && inventory != null) _machineIconImg.sprite = inventory.GetIcon(ResourceType.Building_CoalFurnace);

                string status = f.IsBurning
                    ? (f.HasInput ? "En cuisson" : "Feu allumé • Entrée vide")
                    : (!f.HasFuel ? "Sans carburant" : (!f.HasInput ? "Entrée vide" : (f.OutputCount >= CoalFurnace.MAX_SLOT_STACK ? "Sortie pleine" : "En veille")));
                if (hud != null) hud.UpdateStatusBadge(_statusLedImg, _statusText, f.IsBurning && f.HasInput, status);

                // Clean concise title — NO "(0 FE)" clutter!
                _titleText.text = "FOUR À CHARBON";
                _subtitleText.text = "Sable → Verre • Cuivre/Fer → Lingots • Bois → Charbon";
                _bar1Fill.color = new Color(0.98f, 0.45f, 0.12f);
                _bar1Fill.fillAmount = f.BurnNormalized;
                _bar1Label.text = f.IsBurning ? $"FEU : {f.BurnTimeRemaining:F1}s" : "FEU : ÉTEINT";
                _bar2Fill.fillAmount = f.SmeltProgressNormalized;
                _bar2Label.text = $"CUISSON : {Mathf.RoundToInt(f.SmeltProgressNormalized * 100f)}%";
                _modesRow.gameObject.SetActive(false);

                CreateSlotCard(_slotsRow, "COMBUSTIBLE", DragSlotKind.CoalFurnaceFuel, f.HasFuel, f.FuelType, f.FuelCount, rm, () =>
                {
                    if (inventory == null) return;
                    int taken = f.RemoveFuel(10, out ResourceType t);
                    if (taken > 0) inventory.TryAddResource(t, taken);
                });
                if (hud != null && hud.flameEmpty != null)
                {
                    hud.CreateFlameGauge(_slotsRow, new Vector2(Mathf.Round(28f * u), Mathf.Round(34f * u)), out Image flameFill);
                    flameFill.fillAmount = f.BurnNormalized;
                }
                CreateSlotCard(_slotsRow, "ENTRÉE", DragSlotKind.CoalFurnaceInput, f.HasInput, f.InputType, f.InputCount, rm, () =>
                {
                    if (inventory == null) return;
                    int taken = f.RemoveInput(10, out ResourceType t);
                    if (taken > 0) inventory.TryAddResource(t, taken);
                });
                if (hud != null && hud.arrowEmpty != null)
                {
                    hud.CreateArrowGauge(_slotsRow, new Vector2(Mathf.Round(34f * u), Mathf.Round(26f * u)), out Image arrowFill);
                    arrowFill.fillAmount = f.SmeltProgressNormalized;
                }
                CreateSlotCard(_slotsRow, "SORTIE", DragSlotKind.CoalFurnaceOutput, f.HasOutput, f.OutputType, f.OutputCount, rm, () =>
                {
                    if (inventory == null) return;
                    int taken = f.CollectOutput(40, out ResourceType t);
                    if (taken > 0) inventory.TryAddResource(t, taken);
                });
            }
            else if (ActiveWoodCutter != null)
            {
                var wc = ActiveWoodCutter;
                if (hud != null) hud.ApplyFrameToImage(_cardFrameImg, MachineHUDCategory.Mechanical);
                if (_machineIconImg != null && inventory != null) _machineIconImg.sprite = inventory.GetIcon(ResourceType.Building_WoodCutter);

                string status = wc.IsWorking
                    ? (wc.IsPoweredActive ? "En cours (Électrique)" : "En cours (Manuel)")
                    : (wc.InputWoodCount == 0 ? "Entrée vide" : "Sortie pleine");
                if (hud != null) hud.UpdateStatusBadge(_statusLedImg, _statusText, wc.IsWorking, status);

                _titleText.text = "TAILLEUSE DE BOIS";
                _subtitleText.text = "10 FE/t (2s) ou Mode Manuel (5s)";
                float feNorm = wc.EnergyCapacity > 0f ? wc.EnergyStored / wc.EnergyCapacity : 0f;
                _bar1Fill.color = new Color(0.96f, 0.78f, 0.16f);
                _bar1Fill.fillAmount = feNorm;
                _bar1Label.text = wc.EnergyStored >= WoodCutter.FE_PER_TICK
                    ? $"ÉNERGIE : {Mathf.RoundToInt(wc.EnergyStored)}/{wc.EnergyCapacity:0} FE"
                    : "MODE MANUEL";
                _bar2Fill.fillAmount = wc.CraftProgressNormalized;
                _bar2Label.text = $"DÉCOUPE : {Mathf.RoundToInt(wc.CraftProgressNormalized * 100f)}%";

                _modesRow.gameObject.SetActive(true);
                CreateModeBtn(_modesRow, "Planches + Sciure", wc.Mode == WoodCutterMode.Planks, rm, () => wc.SetMode(WoodCutterMode.Planks));
                CreateModeBtn(_modesRow, "Poutre Renforcée", wc.Mode == WoodCutterMode.Beams, rm, () => wc.SetMode(WoodCutterMode.Beams));

                CreateSlotCard(_slotsRow, "BOIS BRUT", DragSlotKind.WoodCutterInput, wc.InputWoodCount > 0, ResourceType.Wood, wc.InputWoodCount, rm, () =>
                {
                    if (inventory == null) return;
                    int taken = wc.RemoveWood(10);
                    if (taken > 0) inventory.TryAddResource(ResourceType.Wood, taken);
                });
                if (hud != null && hud.arrowEmpty != null)
                {
                    hud.CreateArrowGauge(_slotsRow, new Vector2(Mathf.Round(34f * u), Mathf.Round(26f * u)), out Image arrowFill);
                    arrowFill.fillAmount = wc.CraftProgressNormalized;
                }
                CreateSlotCard(_slotsRow, "SORTIE", DragSlotKind.WoodCutterOutput, wc.PrimaryOutputCount > 0, wc.StoredPrimaryType, wc.PrimaryOutputCount, rm, () =>
                {
                    if (inventory == null) return;
                    int taken = wc.CollectPrimaryOutput(64, out ResourceType t);
                    if (taken > 0) inventory.TryAddResource(t, taken);
                });
                CreateSlotCard(_slotsRow, "SCIURE", DragSlotKind.WoodCutterSawdust, wc.SawdustOutputCount > 0, ResourceType.Sawdust, wc.SawdustOutputCount, rm, () =>
                {
                    if (inventory == null) return;
                    int taken = wc.CollectSawdust(64);
                    if (taken > 0) inventory.TryAddResource(ResourceType.Sawdust, taken);
                });
            }
            else if (ActiveStoneCutter != null)
            {
                var sc = ActiveStoneCutter;
                if (hud != null) hud.ApplyFrameToImage(_cardFrameImg, MachineHUDCategory.Mechanical);
                if (_machineIconImg != null && inventory != null) _machineIconImg.sprite = inventory.GetIcon(ResourceType.Building_StoneCutter);

                string status = sc.IsWorking
                    ? "En cours (Taille)"
                    : (sc.EnergyStored < StoneCutter.FE_PER_TICK ? "Manque d'énergie" : (sc.InputCount == 0 ? "Entrée vide" : "Sortie pleine"));
                if (hud != null) hud.UpdateStatusBadge(_statusLedImg, _statusText, sc.IsWorking, status);

                _titleText.text = "TAILLEUSE DE PIERRE";
                _subtitleText.text = "12 FE/t • Briques, Gravier, Sable ou Plaques";
                float feNorm = sc.EnergyCapacity > 0f ? sc.EnergyStored / sc.EnergyCapacity : 0f;
                _bar1Fill.color = new Color(0.96f, 0.78f, 0.16f);
                _bar1Fill.fillAmount = feNorm;
                _bar1Label.text = $"ÉNERGIE : {Mathf.RoundToInt(sc.EnergyStored)}/{sc.EnergyCapacity:0} FE";
                _bar2Fill.fillAmount = sc.CutProgressNormalized;
                _bar2Label.text = $"TAILLE : {Mathf.RoundToInt(sc.CutProgressNormalized * 100f)}%";

                _modesRow.gameObject.SetActive(true);
                CreateModeBtn(_modesRow, "Briques", sc.Mode == StoneCutterMode.StoneBricks, rm, () => sc.SetMode(StoneCutterMode.StoneBricks));
                CreateModeBtn(_modesRow, "Gravier", sc.Mode == StoneCutterMode.Gravel, rm, () => sc.SetMode(StoneCutterMode.Gravel));
                CreateModeBtn(_modesRow, "Sable", sc.Mode == StoneCutterMode.Sand, rm, () => sc.SetMode(StoneCutterMode.Sand));
                CreateModeBtn(_modesRow, "Plaques", sc.Mode == StoneCutterMode.SteelPlates, rm, () => sc.SetMode(StoneCutterMode.SteelPlates));

                CreateSlotCard(_slotsRow, "ENTRÉE", DragSlotKind.StoneCutterInput, sc.InputCount > 0, sc.InputType, sc.InputCount, rm, () =>
                {
                    if (inventory == null) return;
                    int taken = sc.RemoveInput(10, out ResourceType t);
                    if (taken > 0) inventory.TryAddResource(t, taken);
                });
                if (hud != null && hud.arrowEmpty != null)
                {
                    hud.CreateArrowGauge(_slotsRow, new Vector2(Mathf.Round(34f * u), Mathf.Round(26f * u)), out Image arrowFill);
                    arrowFill.fillAmount = sc.CutProgressNormalized;
                }
                CreateSlotCard(_slotsRow, "SORTIE", DragSlotKind.StoneCutterOutput, sc.OutputCount > 0, sc.OutputType, sc.OutputCount, rm, () =>
                {
                    if (inventory == null) return;
                    int taken = sc.CollectOutput(64, out ResourceType t);
                    if (taken > 0) inventory.TryAddResource(t, taken);
                });
            }

            if (_cardRt != null) PortraitLayoutManager.PolishWindowRetina(_cardRt, rm);
        }

        private void DepositCoalFurnaceFuel(ResourceType fuelType)
        {
            if (ActiveCoalFurnace == null || inventory == null) return;
            int avail = inventory.GetResourceCount(fuelType);
            if (avail <= 0) return;
            int amt = Mathf.Min(avail, 5);
            int added = ActiveCoalFurnace.AddFuel(fuelType, amt);
            if (added > 0) inventory.ConsumeResource(fuelType, added);
        }

        private void DepositCoalFurnaceInput(ResourceType resType)
        {
            if (ActiveCoalFurnace == null || inventory == null) return;
            int avail = inventory.GetResourceCount(resType);
            if (avail <= 0) return;
            int amt = Mathf.Min(avail, 5);
            int added = ActiveCoalFurnace.AddInput(resType, amt);
            if (added > 0) inventory.ConsumeResource(resType, added);
        }

        private void DepositWoodToCutter(int maxAmt)
        {
            if (ActiveWoodCutter == null || inventory == null) return;
            int avail = inventory.GetResourceCount(ResourceType.Wood);
            if (avail <= 0) return;
            int added = ActiveWoodCutter.AddWood(Mathf.Min(avail, maxAmt));
            if (added > 0) inventory.ConsumeResource(ResourceType.Wood, added);
        }

        private void DepositToStoneCutter(ResourceType type, int maxAmt)
        {
            if (ActiveStoneCutter == null || inventory == null) return;
            int avail = inventory.GetResourceCount(type);
            if (avail <= 0) return;
            int added = ActiveStoneCutter.AddInput(type, Mathf.Min(avail, maxAmt));
            if (added > 0) inventory.ConsumeResource(type, added);
        }

        // --- Compact UI Factory Helpers ---
        private Transform CreateRow(Transform parent, string name, float height, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            le.flexibleHeight = 0f;
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(640f, height);
            return go.transform;
        }

        private (Image, Text) CreateBar(Transform parent, Color fillCol, RetinaLayoutMetrics rm)
        {
            var bg = new GameObject("BarBg", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            bg.transform.SetParent(parent, false);
            var ble = bg.GetComponent<LayoutElement>();
            ble.flexibleWidth = 1f;
            ble.minHeight = rm.barHeight;
            ble.preferredHeight = rm.barHeight;
            bg.GetComponent<Image>().color = new Color(0.06f, 0.09f, 0.14f, 1f);

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(bg.transform, false);
            var frt = fillGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
            frt.offsetMin = new Vector2(2, 2); frt.offsetMax = new Vector2(-2, -2);
            var fill = fillGo.GetComponent<Image>();
            fill.color = fillCol;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;

            var lbl = CreateText(bg.transform, "", rm.labelFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            lbl.resizeTextForBestFit = false;
            var lrt = lbl.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(4, 0); lrt.offsetMax = new Vector2(-4, 0);
            return (fill, lbl);
        }

        /// <summary>
        /// Clean 2-part slot column: crisp label ABOVE + exact 1:1 square (56x56 pt) slot frame BELOW!
        /// Guarantees machine slots are NEVER stretched vertically and labels NEVER touch borders.
        /// </summary>
        private void CreateSlotCard(Transform parent, string header, DragSlotKind dragKind, bool hasItem, ResourceType type, int count, RetinaLayoutMetrics rm, Action onClick)
        {
            float u = rm.uiUnit;
            float sq = rm.slotSize; // Exact 1:1 square (56x56 pt in native Canvas units)
            float colW = Mathf.Max(sq, Mathf.Round(72f * u));
            float lblH = Mathf.Round(18f * u);
            float colH = sq + lblH + Mathf.Round(4f * u);

            var colGo = new GameObject("SlotCol_" + header, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            colGo.transform.SetParent(parent, false);
            var colLe = colGo.GetComponent<LayoutElement>();
            colLe.flexibleWidth = 0f;
            colLe.minWidth = colW; colLe.preferredWidth = colW;
            colLe.minHeight = colH; colLe.preferredHeight = colH;

            var vlg = colGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = Mathf.Round(4f * u);
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = false;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;

            // Crisp label cleanly ABOVE the square slot
            var hdrTxt = CreateText(colGo.transform, header, Mathf.RoundToInt(10.5f * u), FontStyle.Bold, new Color(0.90f, 0.96f, 1.00f), TextAnchor.MiddleCenter);
            hdrTxt.resizeTextForBestFit = false;
            hdrTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            var hrt = hdrTxt.GetComponent<RectTransform>();
            hrt.sizeDelta = new Vector2(colW + Mathf.Round(10f * u), lblH);

            // Exact 1:1 square Slot button (56x56 pt)
            var slotGo = new GameObject("Slot_" + header, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            slotGo.transform.SetParent(colGo.transform, false);
            var srt = slotGo.GetComponent<RectTransform>();
            srt.sizeDelta = new Vector2(sq, sq);
            var sle = slotGo.GetComponent<LayoutElement>();
            sle.minWidth = sq; sle.preferredWidth = sq;
            sle.minHeight = sq; sle.preferredHeight = sq;

            var slotBg = slotGo.GetComponent<Image>();
            if (slotNormalSprite != null)
            {
                slotBg.sprite = slotNormalSprite;
                slotBg.type = Image.Type.Simple;
                slotBg.color = Color.white;
            }
            else
            {
                slotBg.color = hasItem ? new Color(0.18f, 0.27f, 0.38f) : new Color(0.14f, 0.19f, 0.27f);
            }

            var dragComp = DraggableSlotUI.Bind(slotGo, dragKind, 0);
            slotGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (dragComp != null && dragComp.ShouldSuppressClick) return;
                onClick?.Invoke();
            });

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(slotGo.transform, false);
            var irt = iconGo.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0.12f, 0.12f);
            irt.anchorMax = new Vector2(0.88f, 0.88f);
            irt.offsetMin = Vector2.zero; irt.offsetMax = Vector2.zero;
            var img = iconGo.GetComponent<Image>();
            img.preserveAspect = true;
            img.raycastTarget = false;
            if (hasItem && inventory != null)
            {
                img.sprite = inventory.GetIcon(type);
                img.color = Color.white;
            }
            else
            {
                img.color = new Color(1f, 1f, 1f, 0f);
            }

            // Crisp bottom-right white counter inside the 1:1 square (or subtle "Vide" when empty)
            var cntGo = new GameObject("Count", typeof(RectTransform), typeof(Text));
            cntGo.transform.SetParent(slotGo.transform, false);
            var crt = cntGo.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.06f, 0.04f);
            crt.anchorMax = new Vector2(0.94f, 0.46f);
            crt.offsetMin = Vector2.zero; crt.offsetMax = Vector2.zero;
            var cntTxt = cntGo.GetComponent<Text>();
            cntTxt.font = _font;
            cntTxt.text = hasItem ? $"x{count}" : "Vide";
            cntTxt.fontSize = hasItem ? rm.counterFontPx : Mathf.RoundToInt(11f * u);
            cntTxt.fontStyle = FontStyle.Bold;
            cntTxt.color = hasItem ? Color.white : new Color(0.66f, 0.74f, 0.84f, 0.88f);
            cntTxt.alignment = hasItem ? TextAnchor.LowerRight : TextAnchor.MiddleCenter;
            cntTxt.raycastTarget = false;
        }

        private void CreateModeBtn(Transform parent, string label, bool selected, RetinaLayoutMetrics rm, Action onClick)
        {
            Color col = selected ? new Color(0.16f, 0.68f, 0.36f) : new Color(0.20f, 0.26f, 0.36f);
            var btn = CreateButton(parent, label, col, 0f, Mathf.Round(32f * rm.uiUnit), onClick);
            btn.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var t = btn.GetComponentInChildren<Text>(true);
            if (t != null) t.fontSize = rm.labelFontPx;
        }

        private void CreateQuickDepositBtn(Transform parent, string label, ResourceType type, Color col, Action onClick)
        {
            int count = inventory != null ? inventory.GetResourceCount(type) : 0;
            var btn = CreateButton(parent, $"{label} ({count})", count > 0 ? col : new Color(0.18f, 0.21f, 0.26f), 0f, 44f, onClick);
            btn.interactable = count > 0;
            btn.GetComponent<LayoutElement>().flexibleWidth = 1f;
        }

        private Button CreateButton(Transform parent, string label, Color bg, float width, float height, Action onClick)
        {
            var go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement), typeof(TactileButtonPunch));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            var btn = go.GetComponent<Button>();

            var hud = MachineHUDController.FindOrGet();
            if (hud != null && hud.btnActionNormal != null && label != "✕")
            {
                img.sprite = hud.btnActionNormal;
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 2.4f;
                // Subtle tint blend so action buttons stay vibrant while keeping category readability
                img.color = Color.Lerp(Color.white, bg, 0.28f);
                if (hud.btnActionPressed != null)
                {
                    btn.transition = Selectable.Transition.SpriteSwap;
                    var ss = btn.spriteState;
                    ss.pressedSprite = hud.btnActionPressed;
                    btn.spriteState = ss;
                }
            }
            else
            {
                img.color = bg;
            }

            var le = go.GetComponent<LayoutElement>();
            if (width > 0f) { le.preferredWidth = width; le.minWidth = width; }
            le.preferredHeight = height; le.minHeight = height;

            var txt = CreateText(go.transform, label, 12, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            var trt = txt.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(4, 2); trt.offsetMax = new Vector2(-4, -2);

            btn.onClick.AddListener(() => onClick?.Invoke());
            return btn;
        }

        private Text CreateText(Transform parent, string text, int size, FontStyle style, Color col, TextAnchor align, float prefHeight = 0f)
        {
            var go = new GameObject("Txt", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = col;
            t.alignment = align;
            t.resizeTextForBestFit = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            if (prefHeight > 0f)
            {
                var le = go.AddComponent<LayoutElement>();
                le.preferredHeight = prefHeight;
            }
            return t;
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
                Destroy(parent.GetChild(i).gameObject);
        }
    }
}
