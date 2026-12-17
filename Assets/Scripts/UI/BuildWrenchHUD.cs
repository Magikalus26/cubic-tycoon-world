using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Compact Retina HD HUD for BuildWrench (iPhone 16e Portrait/Landscape & PC, strict localScale = Vector3.one!):
    /// - Shows 7 crisp Nano Banana 3 icon selector chips: SOL BOIS, SOL PIERRE, MUR BOIS, MUR PIERRE, PORTE, CADRE, FENÊTRE
    /// - Live cost & dimension pill (green when affordable, red when missing resources)
    /// - Ergonomic iPhone 16e tactile action buttons: CONSTRUIRE (Hold-to-Stretch & Release), PIVOTER, ANNULER.
    /// </summary>
    public class BuildWrenchHUD : MonoBehaviour
    {
        public static BuildWrenchHUD Instance { get; private set; }

        private GameObject _rootGo;
        private RectTransform _rootRt;
        private Text _costPillText;
        private Image _costPillBg;
        private readonly Image[] _chipBgs = new Image[7];
        private readonly Image[] _chipIcons = new Image[7];
        private GameObject _cancelBtnGo;

        private static readonly ModularPieceKind[] ChipOrder =
        {
            ModularPieceKind.FloorWood,
            ModularPieceKind.FloorStone,
            ModularPieceKind.WallWood,
            ModularPieceKind.WallStone,
            ModularPieceKind.Door,
            ModularPieceKind.DoorFrame,
            ModularPieceKind.WindowFrame
        };

        public static BuildWrenchHUD EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<BuildWrenchHUD>(FindObjectsInactive.Include);
            if (Instance != null) return Instance;
            var go = new GameObject("BuildWrenchHUD");
            Instance = go.AddComponent<BuildWrenchHUD>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_rootGo != null) Destroy(_rootGo);
        }

        private void LateUpdate()
        {
            var ctrl = BuildWrenchController.Instance;
            bool show = ctrl != null && ctrl.IsHoldingBuildWrench && !SkillTreeManager.IsAnyMenuOpen && !MainMenuController.IsBlockingGameplay;

            if (!show)
            {
                if (_rootGo != null && _rootGo.activeSelf) _rootGo.SetActive(false);
                return;
            }

            if (_rootGo == null) BuildUI();
            if (_rootGo == null) return;

            if (!_rootGo.activeSelf) _rootGo.SetActive(true);
            RefreshHUD(ctrl);
        }

        private void BuildUI()
        {
            Canvas canvas = GameObject.Find("MobileHUD_Canvas")?.GetComponent<Canvas>();
            if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null) return;

            Transform parent = canvas.transform.Find("SafeAreaRoot") ?? canvas.transform;
            var rm = PortraitLayoutManager.GetMetrics();
            float u = rm.uiUnit;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");

            _rootGo = new GameObject("BuildWrenchHUD_Root", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            _rootGo.transform.SetParent(parent, false);
            _rootRt = _rootGo.GetComponent<RectTransform>();
            _rootRt.anchorMin = new Vector2(0.5f, 1f);
            _rootRt.anchorMax = new Vector2(0.5f, 1f);
            _rootRt.pivot = new Vector2(0.5f, 1f);
            _rootRt.localScale = Vector3.one; // STRICT 1:1 Retina scale!
            _rootRt.anchoredPosition = new Vector2(0f, -Mathf.Round(56f * u));
            _rootRt.sizeDelta = new Vector2(Mathf.Min(rm.safeW * 0.94f, Mathf.Round(460f * u)), Mathf.Round(120f * u));

            var vlg = _rootGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = Mathf.Round(5f * u);
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;

            var csf = _rootGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // 1. Live Cost & Mode Pill
            var pillGo = new GameObject("CostPill", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            pillGo.transform.SetParent(_rootGo.transform, false);
            _costPillBg = pillGo.GetComponent<Image>();
            _costPillBg.color = new Color(0.08f, 0.14f, 0.22f, 0.92f);
            var pillLe = pillGo.GetComponent<LayoutElement>();
            pillLe.minWidth = Mathf.Round(290f * u); pillLe.preferredWidth = Mathf.Min(rm.safeW * 0.90f, Mathf.Round(430f * u));
            pillLe.minHeight = Mathf.Round(26f * u); pillLe.preferredHeight = Mathf.Round(26f * u);

            var pillTxtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            pillTxtGo.transform.SetParent(pillGo.transform, false);
            var pRt = pillTxtGo.GetComponent<RectTransform>();
            pRt.anchorMin = Vector2.zero; pRt.anchorMax = Vector2.one;
            pRt.offsetMin = new Vector2(6f, 0f); pRt.offsetMax = new Vector2(-6f, 0f);
            _costPillText = pillTxtGo.GetComponent<Text>();
            _costPillText.font = font;
            _costPillText.fontSize = Mathf.Max(12, Mathf.RoundToInt(12f * u));
            _costPillText.fontStyle = FontStyle.Bold;
            _costPillText.alignment = TextAnchor.MiddleCenter;
            _costPillText.color = Color.white;

            // 2. Compact 7-Chip Selector Strip (Retina Nano Banana 3 icons, 1:1 square!)
            float chipSz = rm.isPortrait ? Mathf.Round(44f * u) : Mathf.Round(52f * u);
            var stripGo = new GameObject("PieceSelectorStrip", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            stripGo.transform.SetParent(_rootGo.transform, false);
            var hlg = stripGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = Mathf.Round(4f * u);
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            var sLe = stripGo.GetComponent<LayoutElement>();
            sLe.minHeight = chipSz + Mathf.Round(12f * u);
            sLe.preferredHeight = chipSz + Mathf.Round(12f * u);

            var iconDb = ResourceIconDatabase.FindOrGet();
            for (int i = 0; i < ChipOrder.Length; i++)
            {
                ModularPieceKind k = ChipOrder[i];
                var chip = new GameObject($"Chip_{k}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                chip.transform.SetParent(stripGo.transform, false);
                chip.transform.localScale = Vector3.one;
                var cLe = chip.GetComponent<LayoutElement>();
                cLe.minWidth = chipSz; cLe.preferredWidth = chipSz;
                cLe.minHeight = chipSz + Mathf.Round(12f * u); cLe.preferredHeight = chipSz + Mathf.Round(12f * u);

                _chipBgs[i] = chip.GetComponent<Image>();
                _chipBgs[i].color = new Color(0.10f, 0.14f, 0.22f, 0.92f);

                var icGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                icGo.transform.SetParent(chip.transform, false);
                var icRt = icGo.GetComponent<RectTransform>();
                icRt.anchorMin = new Vector2(0.10f, 0.24f); icRt.anchorMax = new Vector2(0.90f, 0.96f);
                icRt.offsetMin = Vector2.zero; icRt.offsetMax = Vector2.zero;
                _chipIcons[i] = icGo.GetComponent<Image>();
                _chipIcons[i].preserveAspect = true;
                _chipIcons[i].raycastTarget = false;
                if (iconDb != null) _chipIcons[i].sprite = iconDb.GetModularPieceIcon(k);

                var lblGo = new GameObject("Lbl", typeof(RectTransform), typeof(Text));
                lblGo.transform.SetParent(chip.transform, false);
                var lRt = lblGo.GetComponent<RectTransform>();
                lRt.anchorMin = new Vector2(0f, 0f); lRt.anchorMax = new Vector2(1f, 0.26f);
                lRt.offsetMin = Vector2.zero; lRt.offsetMax = Vector2.zero;
                var lbl = lblGo.GetComponent<Text>();
                lbl.font = font;
                lbl.fontSize = Mathf.Max(8, Mathf.RoundToInt(8.5f * u));
                lbl.fontStyle = FontStyle.Bold;
                lbl.alignment = TextAnchor.MiddleCenter;
                lbl.color = Color.white;
                lbl.text = ModularBuildingPiece.GetShortChipLabel(k);
                lbl.raycastTarget = false;

                chip.GetComponent<Button>().onClick.AddListener(() => BuildWrenchController.Instance?.SetSelectedKind(k));
            }

            // 3. Mobile Touch Action Row: CONSTRUIRE (Hold-to-Stretch) | PIVOTER | ANNULER
            var actRow = new GameObject("ActionRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            actRow.transform.SetParent(_rootGo.transform, false);
            var ahlg = actRow.GetComponent<HorizontalLayoutGroup>();
            ahlg.spacing = Mathf.Round(8f * u);
            ahlg.childAlignment = TextAnchor.MiddleCenter;
            ahlg.childControlWidth = true;
            ahlg.childControlHeight = true;
            ahlg.childForceExpandWidth = false;
            ahlg.childForceExpandHeight = false;
            var aLe = actRow.GetComponent<LayoutElement>();
            aLe.minHeight = Mathf.Round(36f * u);
            aLe.preferredHeight = Mathf.Round(36f * u);

            var buildBtnGo = MakeActionBtn(actRow.transform, "CONSTRUIRE (MAINT.)", new Color(0.14f, 0.72f, 0.40f, 0.96f), Mathf.Round(168f * u), Mathf.Round(36f * u), font, u, null);
            var holdHandler = buildBtnGo.AddComponent<BuildStretchTouchButton>();
            holdHandler.Init();

            MakeActionBtn(actRow.transform, "PIVOTER (R)", new Color(0.20f, 0.50f, 0.84f, 0.94f), Mathf.Round(96f * u), Mathf.Round(36f * u), font, u,
                () => BuildWrenchController.Instance?.RotatePreview90());

            _cancelBtnGo = MakeActionBtn(actRow.transform, "ANNULER", new Color(0.84f, 0.22f, 0.22f, 0.96f), Mathf.Round(84f * u), Mathf.Round(36f * u), font, u,
                () => BuildWrenchController.Instance?.CancelStretch());

            PortraitLayoutManager.PolishWindowRetina(_rootRt, rm);
        }

        private GameObject MakeActionBtn(Transform parent, string label, Color bgCol, float w, float h, Font font, float u, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject($"Btn_{label}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one;
            go.GetComponent<Image>().color = bgCol;
            var le = go.GetComponent<LayoutElement>();
            le.minWidth = w; le.preferredWidth = w;
            le.minHeight = h; le.preferredHeight = h;

            var tGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            tGo.transform.SetParent(go.transform, false);
            var rt = tGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var t = tGo.GetComponent<Text>();
            t.font = font;
            t.fontSize = Mathf.Max(11, Mathf.RoundToInt(11.5f * u));
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            t.text = label;
            t.raycastTarget = false;

            if (onClick != null) go.GetComponent<Button>().onClick.AddListener(onClick);
            return go;
        }

        private void RefreshHUD(BuildWrenchController ctrl)
        {
            if (_costPillText != null) _costPillText.text = ctrl.LiveCostSummary;
            if (_costPillBg != null)
            {
                _costPillBg.color = ctrl.PreviewIsFullyAffordable
                    ? new Color(0.08f, 0.42f, 0.24f, 0.94f)
                    : (ctrl.PreviewCanPlaceAny
                        ? new Color(0.56f, 0.36f, 0.08f, 0.94f)
                        : new Color(0.58f, 0.14f, 0.16f, 0.94f));
            }

            var iconDb = ResourceIconDatabase.FindOrGet();
            for (int i = 0; i < ChipOrder.Length; i++)
            {
                bool sel = ctrl.SelectedKind == ChipOrder[i];
                if (_chipBgs[i] != null)
                    _chipBgs[i].color = sel ? new Color(0.92f, 0.68f, 0.10f, 0.98f) : new Color(0.10f, 0.14f, 0.22f, 0.90f);
                if (_chipIcons[i] != null && _chipIcons[i].sprite == null && iconDb != null)
                    _chipIcons[i].sprite = iconDb.GetModularPieceIcon(ChipOrder[i]);
            }

            if (_cancelBtnGo != null)
                _cancelBtnGo.SetActive(ctrl.IsDraggingStretch);
        }

        private class BuildStretchTouchButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
        {
            public void Init() { }
            public void OnPointerDown(PointerEventData eventData) => BuildWrenchController.Instance?.OnTouchBuildDown();
            public void OnPointerUp(PointerEventData eventData) => BuildWrenchController.Instance?.OnTouchBuildUp();
        }
    }
}
