using System;
using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    public struct RetinaLayoutMetrics
    {
        public bool isPortrait;
        public bool isMobileLandscape;
        public float safeW;
        public float safeH;
        public float uiUnit;          // Canvas units per 1 iOS logical point (on 390x844 iPhone 16e)

        // All values below are in native Canvas units (localScale = Vector3.one!)
        public float windowWidth;     // ~352 pt Portrait (~90% SafeArea), ~484 pt compact Landscape/PC
        public float slotSize;        // Exact 1:1 square: 56 pt Portrait & Landscape
        public float spacing;         // 8 pt horizontal & vertical
        public int   padding;         // 12 pt inner padding (keeps all text off golden borders)
        public float closeBtnSize;    // 44 x 44 pt red X
        public float headerHeight;    // 52 pt clean 2-line header
        public float barHeight;       // 26 pt progress/fire/energy bar
        public float iconBadgeSize;   // 40 x 40 pt header machine icon
        public float topClearance;
        public float bottomClearance;
        public float usableHeight;

        public int titleFontPx;       // 17 pt Bold
        public int statusFontPx;      // 12.5 pt Bold
        public int labelFontPx;       // 11.5 pt Bold (COMBUSTIBLE / ENTRÉE / SORTIE / FEU)
        public int counterFontPx;     // 14 pt Bold white bottom-right
        public int subtitleFontPx;    // 11 pt wrapped clean hint
        public int buttonFontPx;      // 13.5 pt Bold

        public int gridColumns;       // 5 Portrait, 7 Landscape/PC
    }

    /// <summary>
    /// Authoritative Mobile Portrait & Retina UI Layout Manager (iPhone 16e 390x844 pt / 1170x2532 px):
    /// - Strictly forbids non-uniform or zoomed localScale: enforces localScale = Vector3.one (1,1,1)
    ///   on EVERY window, container, card, and slot so text and icons render natively at full Retina DPI.
    /// - Computes exact Canvas-space dimensions from iOS point metrics (56x56 pt 1:1 square slots,
    ///   8 pt spacing, 12 pt inner padding, 17 pt Bold titles, 44x44 pt red X).
    /// - Upgrades all UI text under any window to Retina SDF TextMeshProUGUI (CubicUI_Bold_SDF, Sampling 80,
    ///   Outline 0.12 + Underlay) with preserveAspect = true on every item/machine icon.
    /// </summary>
    public class PortraitLayoutManager : MonoBehaviour
    {
        public static PortraitLayoutManager Instance { get; private set; }
        public static event Action<RetinaLayoutMetrics> OnRetinaMetricsChanged;

        // iOS logical point specifications (390 x 844 iPhone 16e Safe Area)
        public const float PORTRAIT_REF_WIDTH_PT   = 390f;
        public const float LANDSCAPE_REF_HEIGHT_PT = 390f;
        public const float PORTRAIT_WINDOW_PT      = 352f; // ~90% of 390pt (19pt clean margin L/R)
        public const float LANDSCAPE_WINDOW_PT     = 484f; // Compact centered (460..520pt, NEVER full-width!)
        public const float SLOT_SIZE_PT            = 56f;  // Exact 1:1 square slot
        public const float SPACING_PT              = 8f;   // Uniform H & V spacing
        public const float PADDING_PT              = 12f;  // Clean inner margin inside ornate borders
        public const float CLOSE_BTN_PT            = 44f;  // Detached red X button
        public const float TITLE_FONT_PT           = 17f;
        public const float STATUS_FONT_PT          = 12.5f;
        public const float LABEL_FONT_PT           = 11.5f;
        public const float COUNTER_FONT_PT         = 14f;
        public const float SUBTITLE_FONT_PT        = 11f;
        public const float BUTTON_FONT_PT          = 13.5f;

        public RetinaLayoutMetrics Current { get; private set; }

        private Canvas _rootCanvas;
        private RectTransform _safeAreaRoot;
        private Vector2Int _lastScreen;
        private Rect _lastSafeArea;

        public static PortraitLayoutManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<PortraitLayoutManager>(FindObjectsInactive.Include);
            if (Instance != null) return Instance;
            var canvasGo = GameObject.Find("MobileHUD_Canvas");
            if (canvasGo != null)
                Instance = canvasGo.AddComponent<PortraitLayoutManager>();
            else
                Instance = new GameObject("PortraitLayoutManager").AddComponent<PortraitLayoutManager>();
            return Instance;
        }

        public static RetinaLayoutMetrics GetMetrics()
        {
            return EnsureInstance().RecalculateMetrics();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            ResolveCanvas();
            RecalculateMetrics();
        }

        private void LateUpdate()
        {
            if (Screen.width != _lastScreen.x || Screen.height != _lastScreen.y || Screen.safeArea != _lastSafeArea)
            {
                var m = RecalculateMetrics();
                OnRetinaMetricsChanged?.Invoke(m);
            }
        }

        private void ResolveCanvas()
        {
            if (_rootCanvas == null)
            {
                var hud = FindAnyObjectByType<MobileTouchHUD>(FindObjectsInactive.Include);
                if (hud != null) _rootCanvas = hud.GetComponentInParent<Canvas>();
                if (_rootCanvas == null)
                {
                    var go = GameObject.Find("MobileHUD_Canvas");
                    if (go != null) _rootCanvas = go.GetComponent<Canvas>();
                }
                if (_rootCanvas == null) _rootCanvas = FindAnyObjectByType<Canvas>();
            }
            if (_safeAreaRoot == null && _rootCanvas != null)
            {
                var t = _rootCanvas.transform.Find("SafeAreaRoot");
                _safeAreaRoot = (t != null ? t : _rootCanvas.transform) as RectTransform;
            }
        }

        public RetinaLayoutMetrics RecalculateMetrics()
        {
            ResolveCanvas();
            _lastScreen = new Vector2Int(Screen.width, Screen.height);
            _lastSafeArea = Screen.safeArea;

            float sf = (_rootCanvas != null && _rootCanvas.scaleFactor > 0.01f) ? _rootCanvas.scaleFactor : 1f;
            Rect safePx = Screen.safeArea;
            if (safePx.width < 10f || safePx.height < 10f)
                safePx = new Rect(0f, 0f, Mathf.Max(390f, Screen.width), Mathf.Max(390f, Screen.height));

            float safeW = safePx.width / sf;
            float safeH = safePx.height / sf;
            if (_safeAreaRoot != null && _safeAreaRoot.rect.width >= 100f && _safeAreaRoot.rect.height >= 100f)
            {
                safeW = Mathf.Min(safeW, _safeAreaRoot.rect.width);
                safeH = Mathf.Min(safeH, _safeAreaRoot.rect.height);
            }

            bool isPortrait = Screen.height > Screen.width;
            float aspect = safeW / Mathf.Max(1f, safeH);
            bool isMobileLandscape = !isPortrait && (Application.isMobilePlatform ||
                                     Mathf.Min(Screen.width, Screen.height) <= 520 ||
                                     aspect >= 2.02f);

            // Convert iOS logical points (390x844) directly into native Canvas units with ZERO localScale zoom!
            float uiUnit;
            if (isPortrait)
            {
                uiUnit = Mathf.Clamp(safeW / PORTRAIT_REF_WIDTH_PT, 1.0f, 3.2f);
            }
            else if (isMobileLandscape)
            {
                // On iPhone 16e Landscape (844x390 -> safeH ~900), 1 pt ≈ 1.75 Canvas units so 484pt window ≈ 847px (~44% W)
                uiUnit = Mathf.Clamp((safeH / LANDSCAPE_REF_HEIGHT_PT) * 0.78f, 1.25f, 1.95f);
            }
            else
            {
                // Desktop PC (1920x1080 -> safeH ~1035): crisp centered compact modal (~725px, ~39% W)
                uiUnit = Mathf.Clamp((safeH / 680f), 1.25f, 1.60f);
            }

            float rawWinW = (isPortrait ? PORTRAIT_WINDOW_PT : LANDSCAPE_WINDOW_PT) * uiUnit;
            float maxWinW = isPortrait ? safeW * 0.90f : Mathf.Min(safeW * 0.62f, 520f * uiUnit);
            float winW = Mathf.Min(rawWinW, maxWinW);

            // Recompute exact slot size so 5 Portrait cols or 7 Landscape cols fit inside winW with 12pt padding & 8pt spacing
            int cols = isPortrait ? 5 : 7;
            int pad = Mathf.RoundToInt(PADDING_PT * uiUnit);
            float spacing = Mathf.Round(SPACING_PT * uiUnit);
            float innerAvail = Mathf.Max(100f, winW - pad * 2f - 12f * uiUnit);
            float fitSlot = Mathf.Floor((innerAvail - spacing * (cols - 1)) / cols);
            float slotSize = Mathf.Min(Mathf.Round(SLOT_SIZE_PT * uiUnit), fitSlot);
            slotSize = Mathf.Max(44f, slotSize);

            float topClear = isPortrait ? Mathf.Max(110f, 46f * uiUnit) : Mathf.Max(92f, 44f * uiUnit);
            float botClear = isPortrait ? Mathf.Max(28f, 14f * uiUnit) : Mathf.Max(16f, 10f * uiUnit);

            Current = new RetinaLayoutMetrics
            {
                isPortrait        = isPortrait,
                isMobileLandscape = isMobileLandscape,
                safeW             = safeW,
                safeH             = safeH,
                uiUnit            = uiUnit,
                windowWidth       = Mathf.Round(winW),
                slotSize          = slotSize,
                spacing           = spacing,
                padding           = pad,
                closeBtnSize      = Mathf.Round(CLOSE_BTN_PT * uiUnit),
                headerHeight      = Mathf.Round(52f * uiUnit),
                barHeight         = Mathf.Round(24f * uiUnit),
                iconBadgeSize     = Mathf.Round(40f * uiUnit),
                topClearance      = topClear,
                bottomClearance   = botClear,
                usableHeight      = Mathf.Max(260f, safeH - topClear - botClear),
                titleFontPx       = Mathf.RoundToInt(TITLE_FONT_PT * uiUnit),
                statusFontPx      = Mathf.RoundToInt(STATUS_FONT_PT * uiUnit),
                labelFontPx       = Mathf.RoundToInt(LABEL_FONT_PT * uiUnit),
                counterFontPx     = Mathf.RoundToInt(COUNTER_FONT_PT * uiUnit),
                subtitleFontPx    = Mathf.RoundToInt(SUBTITLE_FONT_PT * uiUnit),
                buttonFontPx      = Mathf.RoundToInt(BUTTON_FONT_PT * uiUnit),
                gridColumns       = cols
            };
            return Current;
        }

        /// <summary>
        /// Strictly enforces localScale = (1, 1, 1) on the window root and every descendant
        /// container, slot, icon, and text — zero asymmetrical stretching or blurry scaling.
        /// </summary>
        public static void EnforceUnityScale(Transform root)
        {
            if (root == null) return;
            var rts = root.GetComponentsInChildren<RectTransform>(true);
            for (int i = 0; i < rts.Length; i++)
            {
                if (rts[i] != null && rts[i].localScale != Vector3.one)
                    rts[i].localScale = Vector3.one;
            }
        }

        /// <summary>
        /// Ensures every item / machine / resource icon inside a window preserves its 1:1 aspect ratio.
        /// </summary>
        public static void EnforcePreserveAspectIcons(Transform root)
        {
            if (root == null) return;
            var imgs = root.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < imgs.Length; i++)
            {
                var img = imgs[i];
                if (img == null || img.type != Image.Type.Simple) continue;
                string n = img.gameObject.name;
                if (n == "Icon" || n.EndsWith("Icon") || n.Contains("Icon") || n == "StatusLED" || n == "FlameFill" || n == "ArrowFill")
                {
                    img.preserveAspect = true;
                }
            }
        }

        /// <summary>
        /// Applies full Retina layout hygiene to any modal window (procedural or legacy scene):
        /// 1. localScale = (1, 1, 1) everywhere (NEVER stretched, NEVER zoomed)
        /// 2. Upgrades all legacy UI.Text to Retina SDF TextMeshProUGUI (Sampling 80, Outline 0.12 + Underlay)
        /// 3. Preserves 1:1 aspect on all icons & enforces 44x44 pt red Close (X) button
        /// 4. Enforces clean 1:1 square slots on any DraggableSlotUI inside GridLayoutGroups
        /// </summary>
        public static void PolishWindowRetina(Transform root, RetinaLayoutMetrics m)
        {
            if (root == null) return;

            EnforceUnityScale(root);
            EnforcePreserveAspectIcons(root);

            // Normalize Close (X) button to crisp detached 44x44 pt square
            string[] closeNames = { "CloseBtn", "CloseButton", "CloseChestBtn", "Btn_X", "CloseStationBtn" };
            var allRts = root.GetComponentsInChildren<RectTransform>(true);
            for (int i = 0; i < allRts.Length; i++)
            {
                var crt = allRts[i];
                if (crt == null) continue;
                string n = crt.name;
                for (int c = 0; c < closeNames.Length; c++)
                {
                    if (n == closeNames[c])
                    {
                        var le = crt.GetComponent<LayoutElement>();
                        if (le != null)
                        {
                            le.minWidth = m.closeBtnSize; le.preferredWidth = m.closeBtnSize;
                            le.minHeight = m.closeBtnSize; le.preferredHeight = m.closeBtnSize;
                        }
                        else if (Mathf.Approximately(crt.anchorMin.x, crt.anchorMax.x) && Mathf.Approximately(crt.anchorMin.y, crt.anchorMax.y))
                        {
                            crt.sizeDelta = new Vector2(m.closeBtnSize, m.closeBtnSize);
                        }
                        var ct = crt.GetComponentInChildren<Text>(true);
                        if (ct != null)
                        {
                            ct.fontSize = Mathf.RoundToInt(20f * m.uiUnit);
                            ct.fontStyle = FontStyle.Bold;
                            ct.color = Color.white;
                        }
                        break;
                    }
                }
            }

            // Ensure every GridLayoutGroup uses exact 1:1 square cells
            var grids = root.GetComponentsInChildren<GridLayoutGroup>(true);
            for (int i = 0; i < grids.Length; i++)
            {
                var g = grids[i];
                if (g == null) continue;
                float sq = Mathf.Min(g.cellSize.x, g.cellSize.y);
                if (Mathf.Abs(g.cellSize.x - g.cellSize.y) > 0.5f && sq > 10f)
                    g.cellSize = new Vector2(sq, sq);
            }

            // Upgrade ALL UnityEngine.UI.Text inside this window to Retina SDF TextMeshProUGUI!
            RetinaTMPTextBridge.UpgradeHierarchy(root);
        }
    }
}
