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

            // Centered card strictly matching ElectricFurnace (Anchor Middle Center, Pivot 0.5/0.5, Pos (0, 20))
            var card = new GameObject("Card", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            card.transform.SetParent(_overlayRoot.transform, false);
            var cardRt = card.GetComponent<RectTransform>();
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.anchoredPosition = new Vector2(0f, 20f);
            cardRt.sizeDelta = new Vector2(492f, 340f);
            PortraitWidthGuard.EnsureOn(card, 492f, respectTopHud: true);
            CompactWindowScaler.EnsureOn(card, 492f, respectTopHud: true);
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
            var vlg = card.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 8, 8);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Header Row: Machine Icon + Title/Status LED + 60x60 Red Close X
            var header = CreateRow(card.transform, "Header", 60f, 10f);

            var icoBox = new GameObject("MachineIconBadge", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            icoBox.transform.SetParent(header, false);
            icoBox.GetComponent<Image>().color = new Color(0.06f, 0.09f, 0.15f, 0.92f);
            var ibLe = icoBox.GetComponent<LayoutElement>();
            ibLe.minWidth = 54f; ibLe.preferredWidth = 54f; ibLe.minHeight = 54f; ibLe.preferredHeight = 54f;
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
            tvlg.spacing = 2f;
            tvlg.childControlWidth = true; tvlg.childControlHeight = true;

            _titleText = CreateText(titleBox.transform, "MACHINE", 20, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft);
            _titleText.resizeTextForBestFit = true;
            _titleText.resizeTextMinSize = 12;
            _titleText.resizeTextMaxSize = 20;
            _titleText.horizontalOverflow = HorizontalWrapMode.Wrap;

            // Live Status LED + Status text row
            var statusRow = new GameObject("StatusRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            statusRow.transform.SetParent(titleBox.transform, false);
            var shlg = statusRow.GetComponent<HorizontalLayoutGroup>();
            shlg.spacing = 6f; shlg.childAlignment = TextAnchor.MiddleLeft;
            shlg.childControlWidth = false; shlg.childControlHeight = false;

            var ledGo = new GameObject("StatusLED", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            ledGo.transform.SetParent(statusRow.transform, false);
            ledGo.GetComponent<RectTransform>().sizeDelta = new Vector2(18f, 18f);
            var ledLe = ledGo.GetComponent<LayoutElement>();
            ledLe.minWidth = 18f; ledLe.preferredWidth = 18f; ledLe.minHeight = 18f; ledLe.preferredHeight = 18f;
            _statusLedImg = ledGo.GetComponent<Image>();
            _statusLedImg.preserveAspect = true;

            var stGo = new GameObject("StatusTxt", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            stGo.transform.SetParent(statusRow.transform, false);
            stGo.GetComponent<RectTransform>().sizeDelta = new Vector2(180f, 18f);
            _statusText = stGo.GetComponent<Text>();
            _statusText.font = _font; _statusText.fontSize = 12; _statusText.fontStyle = FontStyle.Bold;
            _statusText.alignment = TextAnchor.MiddleLeft;

            _subtitleText = CreateText(card.transform, "", 12, FontStyle.Normal, new Color(0.76f, 0.88f, 0.98f), TextAnchor.MiddleLeft, 18f);

            // Direct Wi-Fi item transfer removed from machines — physical LaserIO LaserNodes handle item transfer!
            _networkBtn = CreateButton(header, "RÉSEAU", new Color(0.10f, 0.62f, 0.88f), 104f, 48f, OpenNetworkForCurrent);
            if (_networkBtn != null) _networkBtn.gameObject.SetActive(false);
            var closeBtn = CreateButton(header, "X", new Color(0.88f, 0.20f, 0.22f), 48f, 48f, CloseAll);
            if (closeBtn != null)
            {
                closeBtn.name = "CloseBtn";
                closeBtn.transition = Selectable.Transition.ColorTint;
                var cImg = closeBtn.GetComponent<Image>();
                if (cImg != null)
                {
                    cImg.sprite = null;
                    cImg.color = new Color(0.88f, 0.20f, 0.22f, 1f);
                }
                var cOut = closeBtn.gameObject.AddComponent<Outline>();
                cOut.effectColor = new Color(0.06f, 0.03f, 0.03f, 0.98f);
                cOut.effectDistance = new Vector2(2.2f, -2.2f);
                var cTxt = closeBtn.GetComponentInChildren<Text>();
                if (cTxt != null) cTxt.fontSize = 26;
            }

            // Bars Row (Flame/Energy + Progress)
            var barsRow = CreateRow(card.transform, "Bars", 28f, 8f);
            (_bar1Fill, _bar1Label) = CreateBar(barsRow, new Color(0.96f, 0.48f, 0.12f));
            (_bar2Fill, _bar2Label) = CreateBar(barsRow, new Color(0.24f, 0.84f, 0.42f));

            // Modes Row (for WoodCutter / StoneCutter)
            _modesRow = CreateRow(card.transform, "Modes", 36f, 6f);

            // Tightly centered Slots + Gauges Row (zero stretched gaps!)
            _slotsRow = CreateRow(card.transform, "Slots", 104f, 6f);
            var sHlg = _slotsRow.GetComponent<HorizontalLayoutGroup>();
            if (sHlg != null) { sHlg.childAlignment = TextAnchor.MiddleCenter; sHlg.childForceExpandWidth = false; }

            // Drag & Drop Hint Row (ZERO resource-deposit buttons!)
            _actionsRow = CreateRow(card.transform, "DragHintRow", 32f, 8f);
            CreateText(_actionsRow, "Glissez-déposez vos ressources depuis votre inventaire ci-dessous vers les slots", 13, FontStyle.Italic, new Color(0.76f, 0.94f, 1.0f), TextAnchor.MiddleCenter);

            _overlayRoot.SetActive(false);
        }

        public void RefreshActiveUI() => RefreshActivePanel();

        private void RefreshActivePanel()
        {
            if (!IsOpen) return;
            ClearChildren(_modesRow);
            ClearChildren(_slotsRow);

            bool isPortrait = Screen.width < Screen.height;
            var slotsHlg = _slotsRow != null ? _slotsRow.GetComponent<HorizontalLayoutGroup>() : null;
            if (slotsHlg != null)
            {
                slotsHlg.spacing = 6f;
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
                    ? (f.HasInput ? "En cours (Cuisson)" : "Feu allumé • Entrée vide")
                    : (!f.HasFuel ? "Sans carburant" : (!f.HasInput ? "Entrée vide" : (f.OutputCount >= CoalFurnace.MAX_SLOT_STACK ? "Sortie pleine" : "En veille")));
                if (hud != null) hud.UpdateStatusBadge(_statusLedImg, _statusText, f.IsBurning && f.HasInput, status);

                _titleText.text = "FOUR À CHARBON (0 FE)";
                _subtitleText.text = "Cuisson : Sable → Verre (3s) • Cuivre/Fer → Lingots (4s) • Bois → Charbon";
                _bar1Fill.color = new Color(0.98f, 0.45f, 0.12f);
                _bar1Fill.fillAmount = f.BurnNormalized;
                _bar1Label.text = f.IsBurning ? $"FEU : {f.BurnTimeRemaining:F1}s" : "FEU : ÉTEINT";
                _bar2Fill.fillAmount = f.SmeltProgressNormalized;
                _bar2Label.text = $"CUISSON : {Mathf.RoundToInt(f.SmeltProgressNormalized * 100f)}%";
                _modesRow.gameObject.SetActive(false);

                CreateSlotCard(_slotsRow, "COMBUSTIBLE", DragSlotKind.CoalFurnaceFuel, f.HasFuel, f.FuelType, f.FuelCount, () =>
                {
                    if (inventory == null) return;
                    int taken = f.RemoveFuel(10, out ResourceType t);
                    if (taken > 0) inventory.TryAddResource(t, taken);
                });
                if (hud != null && hud.flameEmpty != null)
                {
                    hud.CreateFlameGauge(_slotsRow, isPortrait ? new Vector2(36f, 44f) : new Vector2(56f, 64f), out Image flameFill);
                    flameFill.fillAmount = f.BurnNormalized;
                }
                CreateSlotCard(_slotsRow, "ENTRÉE", DragSlotKind.CoalFurnaceInput, f.HasInput, f.InputType, f.InputCount, () =>
                {
                    if (inventory == null) return;
                    int taken = f.RemoveInput(10, out ResourceType t);
                    if (taken > 0) inventory.TryAddResource(t, taken);
                });
                if (hud != null && hud.arrowEmpty != null)
                {
                    hud.CreateArrowGauge(_slotsRow, isPortrait ? new Vector2(44f, 34f) : new Vector2(74f, 54f), out Image arrowFill);
                    arrowFill.fillAmount = f.SmeltProgressNormalized;
                }
                CreateSlotCard(_slotsRow, "SORTIE", DragSlotKind.CoalFurnaceOutput, f.HasOutput, f.OutputType, f.OutputCount, () =>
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
                _subtitleText.text = "10 FE/t (2s) ou Mode Manuel sans électricité (5s)";
                float feNorm = wc.EnergyCapacity > 0f ? wc.EnergyStored / wc.EnergyCapacity : 0f;
                _bar1Fill.color = new Color(0.96f, 0.78f, 0.16f);
                _bar1Fill.fillAmount = feNorm;
                _bar1Label.text = wc.EnergyStored >= WoodCutter.FE_PER_TICK
                    ? $"ÉNERGIE : {Mathf.RoundToInt(wc.EnergyStored)}/{wc.EnergyCapacity:0} FE"
                    : "MODE MANUEL (0 FE)";
                _bar2Fill.fillAmount = wc.CraftProgressNormalized;
                _bar2Label.text = $"DÉCOUPE : {Mathf.RoundToInt(wc.CraftProgressNormalized * 100f)}%";

                _modesRow.gameObject.SetActive(true);
                CreateModeBtn(_modesRow, "1 Bois → 4 Planches + 1 Sciure", wc.Mode == WoodCutterMode.Planks, () => wc.SetMode(WoodCutterMode.Planks));
                CreateModeBtn(_modesRow, "2 Bois → 1 Poutre Renforcée", wc.Mode == WoodCutterMode.Beams, () => wc.SetMode(WoodCutterMode.Beams));

                if (hud != null && hud.energyBarEmpty != null)
                {
                    hud.CreateEnergyGauge(_slotsRow, new Vector2(44f, 102f), out Image enFill);
                    enFill.fillAmount = feNorm;
                }
                CreateSlotCard(_slotsRow, "BOIS BRUT", DragSlotKind.WoodCutterInput, wc.InputWoodCount > 0, ResourceType.Wood, wc.InputWoodCount, () =>
                {
                    if (inventory == null) return;
                    int taken = wc.RemoveWood(10);
                    if (taken > 0) inventory.TryAddResource(ResourceType.Wood, taken);
                });
                if (hud != null && hud.arrowEmpty != null)
                {
                    hud.CreateArrowGauge(_slotsRow, new Vector2(74f, 54f), out Image arrowFill);
                    arrowFill.fillAmount = wc.CraftProgressNormalized;
                }
                CreateSlotCard(_slotsRow, "SORTIE", DragSlotKind.WoodCutterOutput, wc.PrimaryOutputCount > 0, wc.StoredPrimaryType, wc.PrimaryOutputCount, () =>
                {
                    if (inventory == null) return;
                    int taken = wc.CollectPrimaryOutput(64, out ResourceType t);
                    if (taken > 0) inventory.TryAddResource(t, taken);
                });
                CreateSlotCard(_slotsRow, "SCIURE", DragSlotKind.WoodCutterSawdust, wc.SawdustOutputCount > 0, ResourceType.Sawdust, wc.SawdustOutputCount, () =>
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
                _subtitleText.text = "12 FE/t (2s) • Briques, Gravier, Sable ou Plaques d'Acier";
                float feNorm = sc.EnergyCapacity > 0f ? sc.EnergyStored / sc.EnergyCapacity : 0f;
                _bar1Fill.color = new Color(0.96f, 0.78f, 0.16f);
                _bar1Fill.fillAmount = feNorm;
                _bar1Label.text = $"ÉNERGIE : {Mathf.RoundToInt(sc.EnergyStored)}/{sc.EnergyCapacity:0} FE";
                _bar2Fill.fillAmount = sc.CutProgressNormalized;
                _bar2Label.text = $"TAILLE : {Mathf.RoundToInt(sc.CutProgressNormalized * 100f)}%";

                _modesRow.gameObject.SetActive(true);
                CreateModeBtn(_modesRow, "Briques (x2)", sc.Mode == StoneCutterMode.StoneBricks, () => sc.SetMode(StoneCutterMode.StoneBricks));
                CreateModeBtn(_modesRow, "Gravier (x2)", sc.Mode == StoneCutterMode.Gravel, () => sc.SetMode(StoneCutterMode.Gravel));
                CreateModeBtn(_modesRow, "Sable (x2)", sc.Mode == StoneCutterMode.Sand, () => sc.SetMode(StoneCutterMode.Sand));
                CreateModeBtn(_modesRow, "2 Acier→4 Plq", sc.Mode == StoneCutterMode.SteelPlates, () => sc.SetMode(StoneCutterMode.SteelPlates));

                if (hud != null && hud.energyBarEmpty != null)
                {
                    hud.CreateEnergyGauge(_slotsRow, new Vector2(44f, 102f), out Image enFill);
                    enFill.fillAmount = feNorm;
                }
                CreateSlotCard(_slotsRow, "ENTRÉE", DragSlotKind.StoneCutterInput, sc.InputCount > 0, sc.InputType, sc.InputCount, () =>
                {
                    if (inventory == null) return;
                    int taken = sc.RemoveInput(10, out ResourceType t);
                    if (taken > 0) inventory.TryAddResource(t, taken);
                });
                if (hud != null && hud.arrowEmpty != null)
                {
                    hud.CreateArrowGauge(_slotsRow, new Vector2(74f, 54f), out Image arrowFill);
                    arrowFill.fillAmount = sc.CutProgressNormalized;
                }
                CreateSlotCard(_slotsRow, "SORTIE", DragSlotKind.StoneCutterOutput, sc.OutputCount > 0, sc.OutputType, sc.OutputCount, () =>
                {
                    if (inventory == null) return;
                    int taken = sc.CollectOutput(64, out ResourceType t);
                    if (taken > 0) inventory.TryAddResource(t, taken);
                });
            }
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

        private (Image, Text) CreateBar(Transform parent, Color fillCol)
        {
            var bg = new GameObject("BarBg", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            bg.transform.SetParent(parent, false);
            var ble = bg.GetComponent<LayoutElement>();
            ble.flexibleWidth = 1f;
            ble.minHeight = 28f;
            ble.preferredHeight = 28f;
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

            var lbl = CreateText(bg.transform, "", 13, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            var lrt = lbl.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;
            return (fill, lbl);
        }

        private void CreateSlotCard(Transform parent, string header, DragSlotKind dragKind, bool hasItem, ResourceType type, int count, Action onClick)
        {
            bool isPortrait = Screen.width < Screen.height;
            var go = new GameObject("Slot_" + header, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var sle = go.GetComponent<LayoutElement>();
            float cardW = isPortrait ? 86f : 96f;
            sle.flexibleWidth = 0f;
            sle.minWidth = cardW;
            sle.preferredWidth = cardW;
            sle.minHeight = 96f;
            sle.preferredHeight = 100f;
            go.GetComponent<Image>().color = hasItem ? new Color(0.18f, 0.27f, 0.38f) : new Color(0.14f, 0.19f, 0.27f);
            var dragComp = DraggableSlotUI.Bind(go, dragKind, 0);
            go.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (dragComp != null && dragComp.ShouldSuppressClick) return;
                onClick?.Invoke();
            });

            var slotBg = go.GetComponent<Image>();
            if (slotNormalSprite != null)
            {
                slotBg.sprite = slotNormalSprite;
                slotBg.type = Image.Type.Sliced;
                slotBg.pixelsPerUnitMultiplier = 2.0f;
                slotBg.color = Color.white;
            }
            var vlg = go.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 5, 5);
            vlg.spacing = 3f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandHeight = false;

            var hdrTxt = CreateText(go.transform, header, 13, FontStyle.Bold, new Color(0.86f, 0.94f, 1.00f), TextAnchor.MiddleCenter, 18f);
            hdrTxt.resizeTextForBestFit = true; hdrTxt.resizeTextMinSize = 12; hdrTxt.resizeTextMaxSize = 14;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            iconGo.transform.SetParent(go.transform, false);
            var ile = iconGo.GetComponent<LayoutElement>();
            ile.minWidth = 50f; ile.preferredWidth = 50f;
            ile.minHeight = 50f; ile.preferredHeight = 50f;
            var img = iconGo.GetComponent<Image>();
            img.preserveAspect = true;
            if (hasItem && inventory != null)
            {
                img.sprite = inventory.GetIcon(type);
                img.color = Color.white;
            }
            else
            {
                img.color = new Color(1f, 1f, 1f, 0.12f);
            }

            string desc = hasItem ? $"x{count}" : "Vide";
            var cntTxt = CreateText(go.transform, desc, 15, FontStyle.Bold, hasItem ? Color.white : new Color(0.62f, 0.68f, 0.78f), TextAnchor.MiddleCenter, 20f);
            var cntOut = cntTxt.GetComponent<Outline>() ?? cntTxt.gameObject.AddComponent<Outline>();
            cntOut.effectColor = new Color(0f, 0f, 0f, 0.98f);
            cntOut.effectDistance = new Vector2(2f, -2f);
        }

        private void CreateModeBtn(Transform parent, string label, bool selected, Action onClick)
        {
            Color col = selected ? new Color(0.16f, 0.68f, 0.36f) : new Color(0.20f, 0.26f, 0.36f);
            var btn = CreateButton(parent, label, col, 0f, 40f, onClick);
            btn.GetComponent<LayoutElement>().flexibleWidth = 1f;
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
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = Mathf.Max(9, size - 6);
            t.resizeTextMaxSize = Mathf.Clamp(size, 12, 20);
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
