using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Universal Compact Window Scaler & Mobile Legibility Enforcer for iPhone 16e (Portrait 390x844
    /// & Landscape 844x390) and Desktop PC:
    /// - Portrait: keeps visual width strictly <= 88% of Safe Area width (~343 pt on iPhone 16e)
    ///   using a tight compact logical frame (368..388 px) scaled crisply for maximum readability.
    /// - Landscape: caps compact logical width strictly inside [460 .. 520 px] centered in the screen
    ///   (NEVER stretched edge-to-edge!), scaling safely to fit inside SafeArea height below top HUD.
    /// - Tightens internal LayoutGroups (Spacing <= 8 px, Padding <= 10 px L/R, 8 px T/B) and centers
    ///   [Fuel] + [Input] -> [Output] rows so there is zero wasted empty gap.
    /// - Enforces minimum mobile typography: Titles 18..22 pt Bold + black outline + 48x48 red X button,
    ///   slot labels / status >= 13 pt Bold (forbids < 12 pt), item counters 15..17 pt Bold white with 2px black outline,
    ///   and ergonomic 56..64 px slots with 80% icon fill.
    /// </summary>
    [DisallowMultipleComponent]
    public class CompactWindowScaler : MonoBehaviour
    {
        public const float PORTRAIT_MAX_SAFE_RATIO  = 0.88f; // <= 88% Safe Area width in Portrait
        public const float LANDSCAPE_MIN_WIDTH      = 460f;  // Compact Landscape floor
        public const float LANDSCAPE_MAX_WIDTH      = 520f;  // Compact Landscape ceiling (NEVER stretched wide!)
        public const float PORTRAIT_LAYOUT_WIDTH    = 376f;  // Tight compact logical width in Portrait (fits 5x60px slots cleanly)
        public const float MAX_INTERNAL_SPACING     = 8f;
        public const int   MAX_PADDING_H            = 10;
        public const int   MAX_PADDING_V            = 8;
        public const float CLOSE_BUTTON_SIZE        = 48f;
        public const float MIN_SLOT_SIZE            = 56f;
        public const float MAX_SLOT_SIZE            = 64f;

        [Header("Compact Width Bounds")]
        [Tooltip("Compact logical width in Landscape/PC, strictly clamped to [460 .. 520] px.")]
        public float preferredLandscapeWidth = 492f;

        [Tooltip("Reserve top HUD bar clearance (COMPÉTENCES / BUILD) so Title & X never overlap.")]
        public bool respectTopHudBar = true;

        public float LastLogicalWidth { get; private set; }
        public float LastAppliedScale { get; private set; } = 1f;
        public float LastVisualWidthRatio { get; private set; }

        private RectTransform _rt;
        private Canvas _rootCanvas;
        private RectTransform _safeAreaRoot;
        private Vector2Int _lastScreen;
        private Rect _lastSafeArea;
        private int _lastChildCount = -1;
        private readonly Vector3[] _cornerBuf = new Vector3[4];

        public static CompactWindowScaler EnsureOn(GameObject go, float landscapeWidth = 492f, bool respectTopHud = true)
        {
            if (go == null) return null;
            var s = go.GetComponent<CompactWindowScaler>();
            if (s == null) s = go.AddComponent<CompactWindowScaler>();
            s.preferredLandscapeWidth = Mathf.Clamp(landscapeWidth, LANDSCAPE_MIN_WIDTH, LANDSCAPE_MAX_WIDTH);
            s.respectTopHudBar = respectTopHud;
            return s;
        }

        public static float ComputeCompactLogicalWidth(bool isPortrait, float safeAreaCanvasWidth, float preferredLandscape = 492f)
        {
            if (isPortrait)
            {
                float maxSafe = Mathf.Max(290f, safeAreaCanvasWidth * PORTRAIT_MAX_SAFE_RATIO);
                return Mathf.Min(PORTRAIT_LAYOUT_WIDTH, maxSafe);
            }
            float clamped = Mathf.Clamp(preferredLandscape, LANDSCAPE_MIN_WIDTH, LANDSCAPE_MAX_WIDTH);
            return Mathf.Min(clamped, Mathf.Max(320f, safeAreaCanvasWidth * PORTRAIT_MAX_SAFE_RATIO));
        }

        private void Awake()
        {
            _rt = GetComponent<RectTransform>();
            ResolveCanvas();
        }

        private void OnEnable()
        {
            if (_rt == null) _rt = GetComponent<RectTransform>();
            ResolveCanvas();
            UIScaleManager.OnUIScaleChanged += HandleGlobalChange;
            ResponsiveUIScaler.OnLayoutMetricsChanged += HandleMetricsChange;
            ApplyCompactNow();
        }

        private void OnDisable()
        {
            UIScaleManager.OnUIScaleChanged -= HandleGlobalChange;
            ResponsiveUIScaler.OnLayoutMetricsChanged -= HandleMetricsChange;
        }

        private void HandleGlobalChange(UIScaleManager _) => ApplyCompactNow();
        private void HandleMetricsChange(ResponsiveUIScaler _) => ApplyCompactNow();

        private void LateUpdate()
        {
            if (_rt == null || !gameObject.activeInHierarchy) return;
            bool screenChanged = Screen.width != _lastScreen.x || Screen.height != _lastScreen.y || Screen.safeArea != _lastSafeArea;
            bool childrenChanged = transform.childCount != _lastChildCount;
            if (screenChanged || childrenChanged || !AreCornersInsideSafeArea())
            {
                ApplyCompactNow();
            }
        }

        private void ResolveCanvas()
        {
            if (_rootCanvas == null)
            {
                var c = GetComponentInParent<Canvas>();
                _rootCanvas = c != null ? c.rootCanvas : FindAnyObjectByType<Canvas>();
            }
            if (_safeAreaRoot == null && _rootCanvas != null)
            {
                var t = _rootCanvas.transform.Find("SafeAreaRoot");
                _safeAreaRoot = (t != null ? t : _rootCanvas.transform) as RectTransform;
            }
        }

        private void GetSafeAreaCanvasSize(out float safeW, out float safeH)
        {
            ResolveCanvas();
            float sf = (_rootCanvas != null && _rootCanvas.scaleFactor > 0.01f) ? _rootCanvas.scaleFactor : 1f;
            Rect safePx = Screen.safeArea;
            if (safePx.width < 10f || safePx.height < 10f)
                safePx = new Rect(0f, 0f, Mathf.Max(360f, Screen.width), Mathf.Max(360f, Screen.height));

            safeW = safePx.width / sf;
            safeH = safePx.height / sf;
            if (_safeAreaRoot != null && _safeAreaRoot.rect.width >= 100f && _safeAreaRoot.rect.height >= 100f)
            {
                safeW = Mathf.Min(safeW, _safeAreaRoot.rect.width);
                safeH = Mathf.Min(safeH, _safeAreaRoot.rect.height);
            }
        }

        public void ApplyCompactNow()
        {
            if (_rt == null) _rt = GetComponent<RectTransform>();
            if (_rt == null || !gameObject.activeInHierarchy) return;

            ResolveCanvas();
            _lastScreen = new Vector2Int(Screen.width, Screen.height);
            _lastSafeArea = Screen.safeArea;
            _lastChildCount = transform.childCount;

            bool controlledByDualParent = _rt.parent != null && _rt.parent.name == "DualWindowContainer";
            bool isPortrait = Screen.width < Screen.height;
            GetSafeAreaCanvasSize(out float safeW, out float safeH);

            float targetLogicalW = ComputeCompactLogicalWidth(isPortrait, safeW, preferredLandscapeWidth);
            LastLogicalWidth = targetLogicalW;

            // 1. Tighten internal LayoutGroups (Spacing <= 8px, Padding <= 10/8 px) & center slot rows
            TightenInternalLayouts(_rt, targetLogicalW);

            // 2. Enforce legible mobile typography (>= 13pt labels, 18-22pt titles, 15-17pt counters + 2px outline, 48x48 X)
            EnforceTypographyAndSlots(_rt);

            if (controlledByDualParent)
            {
                // DualWindowContainer manages our exact width & scale as a unified stack
                _rt.localScale = Vector3.one;
                LastAppliedScale = 1f;
                var le = GetComponent<LayoutElement>();
                if (le != null)
                {
                    if (le.minWidth > 280f) le.minWidth = Mathf.Min(280f, targetLogicalW);
                    le.preferredWidth = targetLogicalW;
                }
                _rt.sizeDelta = new Vector2(targetLogicalW, _rt.sizeDelta.y);
                LayoutRebuilder.ForceRebuildLayoutImmediate(_rt);
                return;
            }

            // 3. Center anchor & set compact logical width
            _rt.anchorMin = new Vector2(0.5f, 0.5f);
            _rt.anchorMax = new Vector2(0.5f, 0.5f);
            _rt.pivot     = new Vector2(0.5f, 0.5f);

            float topClear = respectTopHudBar ? (isPortrait ? 104f : 94f) : 14f;
            float botClear = isPortrait ? 24f : 12f;
            float extraTop = HasActiveStatusRibbon(_rt) ? 46f : 0f;
            float usableH  = Mathf.Max(220f, safeH - topClear - botClear - extraTop);

            bool hasVerticalCsf = GetComponent<ContentSizeFitter>() is ContentSizeFitter csf &&
                                  csf.enabled && csf.verticalFit == ContentSizeFitter.FitMode.PreferredSize;

            float curH = _rt.sizeDelta.y;
            if (curH < 100f) curH = _rt.rect.height;
            if (!hasVerticalCsf)
            {
                // Keep standalone scrollable modals (Build/Skills/Upgrade/AE Terminal) nicely proportioned
                float maxLogicalH = isPortrait ? 620f : 430f;
                if (curH > maxLogicalH) curH = maxLogicalH;
                if (curH < 240f) curH = isPortrait ? 480f : 360f;
                _rt.sizeDelta = new Vector2(targetLogicalW, curH);
            }
            else
            {
                _rt.sizeDelta = new Vector2(targetLogicalW, _rt.sizeDelta.y);
            }

            // Reset scale to 1 to measure exact logical layout height cleanly
            _rt.localScale = Vector3.one;
            LayoutRebuilder.ForceRebuildLayoutImmediate(_rt);
            Canvas.ForceUpdateCanvases();

            float measuredW = Mathf.Max(targetLogicalW, _rt.rect.width);
            float measuredH = Mathf.Max(160f, _rt.rect.height);

            // 4. Compute crisp uniform visual scale so:
            //    - Portrait fills up to 88% of SafeArea width (~343 pt on iPhone 16e) with huge legible typography!
            //    - Landscape stays compact & centered (~56%..64% on iPhone 16e Landscape, ~36%..46% on 16:9 PC) — NEVER stretched wide!
            //    - Height NEVER exceeds usableH (below top HUD bar & above iOS Home Indicator).
            float targetVisualMaxW;
            if (isPortrait)
            {
                targetVisualMaxW = safeW * PORTRAIT_MAX_SAFE_RATIO;
            }
            else
            {
                bool isMobileLandscape = Application.isMobilePlatform ||
                                         Mathf.Min(Screen.width, Screen.height) <= 520 ||
                                         (safeW / Mathf.Max(1f, safeH)) >= 2.02f;
                // On iPhone 16e Landscape (844x390), keep visual width strictly compact (~58% of safeW ≈ 485 CSS pt)!
                // On Desktop PC (1920x1080), keep crisp centered ~38%..44% of safeW (never sprawling across screen).
                float landscapeRatioCap = isMobileLandscape ? 0.60f : 0.44f;
                targetVisualMaxW = Mathf.Min(safeW * landscapeRatioCap, safeW * PORTRAIT_MAX_SAFE_RATIO);
                // Ensure scale is at least 1.0 when safeW permits, and never shrinks below 0.72
                targetVisualMaxW = Mathf.Max(targetVisualMaxW, Mathf.Min(measuredW, safeW * PORTRAIT_MAX_SAFE_RATIO));
            }

            float scaleByW = targetVisualMaxW / Mathf.Max(1f, measuredW);
            float scaleByH = (usableH * 0.95f) / Mathf.Max(1f, measuredH);
            float finalScale = Mathf.Min(scaleByW, scaleByH);
            // Cap maximum zoom so text stays crisp & proportionate on ultra-tall screens
            float maxZoom = isPortrait ? 2.45f : 1.75f;
            finalScale = Mathf.Clamp(finalScale, 0.55f, maxZoom);

            _rt.localScale = Vector3.one * finalScale;
            LastAppliedScale = finalScale;
            LastVisualWidthRatio = (measuredW * finalScale) / Mathf.Max(1f, safeW);

            // 5. Center vertically inside usable SafeArea band & hard-clamp all 4 corners inside Screen.safeArea
            float scaledHalfH = (measuredH * finalScale) * 0.5f;
            float scaledExtraTop = extraTop * finalScale;
            float safeTopLocal = safeH * 0.5f - topClear;
            float safeBotLocal = -safeH * 0.5f + botClear;
            float centerY = (safeTopLocal + safeBotLocal) * 0.5f - scaledExtraTop * 0.5f;
            if (centerY - scaledHalfH < safeBotLocal) centerY = safeBotLocal + scaledHalfH;
            if (centerY + scaledHalfH + scaledExtraTop > safeTopLocal) centerY = safeTopLocal - scaledHalfH - scaledExtraTop;

            _rt.anchoredPosition = new Vector2(0f, centerY);
            ClampWorldCornersInsideSafeArea(topClear, botClear, scaledExtraTop);
        }

        public static void TightenInternalLayouts(Transform root, float maxLogicalWidth)
        {
            if (root == null) return;

            var layouts = root.GetComponentsInChildren<HorizontalOrVerticalLayoutGroup>(true);
            for (int i = 0; i < layouts.Length; i++)
            {
                var lg = layouts[i];
                if (lg == null) continue;
                string n = lg.gameObject.name;

                if (n == "DualWindowContainer")
                {
                    lg.spacing = MAX_INTERNAL_SPACING; // Exact 8px between Machine/Chest/Drawer & Inventory!
                    continue;
                }

                // Never crush Build/Skill/Upgrade card list padding below readable margins, just cap excess spacing/padding
                if (lg.spacing > MAX_INTERNAL_SPACING)
                    lg.spacing = MAX_INTERNAL_SPACING;

                if (lg.padding != null)
                {
                    if (lg.padding.left   > MAX_PADDING_H) lg.padding.left   = MAX_PADDING_H;
                    if (lg.padding.right  > MAX_PADDING_H) lg.padding.right  = MAX_PADDING_H;
                    if (lg.padding.top    > MAX_PADDING_V) lg.padding.top    = MAX_PADDING_V;
                    if (lg.padding.bottom > MAX_PADDING_V) lg.padding.bottom = MAX_PADDING_V;
                }

                // Pack machine slot rows ([Fuel] + [Input] -> [Output]) tightly at center — zero stretched gaps!
                if (lg is HorizontalLayoutGroup hlg &&
                    (n == "Slots" || n == "SlotsRow" || n == "ProcessRow" || n == "BreederSlotsRow" || n == "CosmeticSlotsRow"))
                {
                    hlg.childAlignment = TextAnchor.MiddleCenter;
                    hlg.childForceExpandWidth = false;
                    hlg.spacing = Mathf.Min(hlg.spacing, 8f);
                }
            }

            // Cap any descendant LayoutElement minWidth / preferredWidth so nothing pushes the compact frame wide
            var les = root.GetComponentsInChildren<LayoutElement>(true);
            float childMaxW = Mathf.Max(220f, maxLogicalWidth - MAX_PADDING_H * 2f);
            for (int i = 0; i < les.Length; i++)
            {
                var le = les[i];
                if (le == null || le.transform == root) continue;
                if (le.minWidth > 260f) le.minWidth = Mathf.Min(260f, childMaxW);
                if (le.preferredWidth > childMaxW) le.preferredWidth = childMaxW;
            }
        }

        public static void EnforceTypographyAndSlots(Transform root)
        {
            if (root == null) return;

            // 1. Enforce Close (X) button = crisp 48x48 px
            string[] closeNames = { "CloseBtn", "CloseButton", "CloseChestBtn", "Btn_X" };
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
                            le.minWidth = CLOSE_BUTTON_SIZE; le.preferredWidth = CLOSE_BUTTON_SIZE;
                            le.minHeight = CLOSE_BUTTON_SIZE; le.preferredHeight = CLOSE_BUTTON_SIZE;
                        }
                        else
                        {
                            crt.sizeDelta = new Vector2(CLOSE_BUTTON_SIZE, CLOSE_BUTTON_SIZE);
                        }
                        var ct = crt.GetComponentInChildren<Text>(true);
                        if (ct != null)
                        {
                            ct.fontSize = 22;
                            ct.fontStyle = FontStyle.Bold;
                            ct.color = Color.white;
                        }
                        break;
                    }
                }
            }

            // 2. Enforce legible typography on every Text in the window (ZERO tiny < 12pt text!)
            var texts = root.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                var t = texts[i];
                if (t == null) continue;
                string n = t.gameObject.name;
                string pn = t.transform.parent != null ? t.transform.parent.name : "";

                // Close button X already formatted
                if (n == "Label" && (pn == "CloseBtn" || pn == "CloseButton" || pn == "CloseChestBtn" || pn == "Btn_X"))
                    continue;

                bool isCardChild = pn.StartsWith("Card_");
                bool isTitle = !isCardChild && (n == "Title" || n == "Header" || n == "ChestHeader" || n == "PlayerHeader" ||
                               n == "TitleText" || n == "WindowTitle" || (n == "Txt" && pn == "TitleBox"));
                bool isCounter = n == "Count" || n == "CountText" || n.EndsWith("Count") ||
                                 (t.alignment == TextAnchor.LowerRight && pn.Contains("Slot"));

                if (isTitle)
                {
                    t.fontStyle = FontStyle.Bold;
                    t.fontSize = Mathf.Clamp(t.fontSize, 18, 22);
                    t.resizeTextForBestFit = true;
                    t.resizeTextMinSize = 15;
                    t.resizeTextMaxSize = 22;
                    EnsureBlackOutline(t.gameObject, 1.8f);
                }
                else if (isCounter)
                {
                    t.fontStyle = FontStyle.Bold;
                    t.fontSize = Mathf.Clamp(t.fontSize, 15, 17);
                    t.alignment = TextAnchor.LowerRight;
                    t.resizeTextForBestFit = false;
                    EnsureBlackOutline(t.gameObject, 2.0f);
                }
                else
                {
                    // Slot labels, status badges, subtitles & button labels: NEVER < 12pt, floor 13pt!
                    if (t.fontSize < 13) t.fontSize = 13;
                    if (t.resizeTextForBestFit)
                    {
                        if (t.resizeTextMinSize < 12) t.resizeTextMinSize = 12;
                        if (t.resizeTextMaxSize < 14) t.resizeTextMaxSize = 15;
                    }
                    if (n == "StatusTxt" || pn.StartsWith("Slot_"))
                    {
                        t.fontStyle = FontStyle.Bold;
                        EnsureBlackOutline(t.gameObject, 1.4f);
                    }
                }
            }

            // 3. Enforce 80% icon fill inside DraggableSlotUI slots (anchorMin 0.10..0.90)
            var slots = root.GetComponentsInChildren<DraggableSlotUI>(true);
            for (int i = 0; i < slots.Length; i++)
            {
                var sl = slots[i];
                if (sl == null) continue;
                var icoTr = sl.transform.Find("Icon") as RectTransform;
                if (icoTr != null && icoTr.GetComponent<LayoutElement>() == null)
                {
                    icoTr.anchorMin = new Vector2(0.10f, 0.10f);
                    icoTr.anchorMax = new Vector2(0.90f, 0.90f);
                    icoTr.offsetMin = Vector2.zero;
                    icoTr.offsetMax = Vector2.zero;
                }
            }
        }

        private static void EnsureBlackOutline(GameObject go, float dist)
        {
            var o = go.GetComponent<Outline>();
            if (o == null) o = go.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.96f);
            o.effectDistance = new Vector2(dist, -dist);
        }

        private static bool HasActiveStatusRibbon(RectTransform rt)
        {
            var r = rt.Find("Stage13_StatusRibbon");
            if (r != null && r.gameObject.activeSelf) return true;
            if (rt.name == "DualWindowContainer" && rt.childCount > 0)
            {
                var r0 = rt.GetChild(0).Find("Stage13_StatusRibbon");
                if (r0 != null && r0.gameObject.activeSelf) return true;
            }
            return false;
        }

        public bool AreCornersInsideSafeArea(float tolerancePx = 3f)
        {
            if (_rt == null) return true;
            Rect safe = Screen.safeArea;
            if (safe.width < 10f || safe.height < 10f)
                safe = new Rect(0f, 0f, Screen.width, Screen.height);

            _rt.GetWorldCorners(_cornerBuf);
            return _cornerBuf[0].x >= safe.xMin - tolerancePx &&
                   _cornerBuf[2].x <= safe.xMax + tolerancePx &&
                   _cornerBuf[0].y >= safe.yMin - tolerancePx &&
                   _cornerBuf[1].y <= safe.yMax + tolerancePx;
        }

        private void ClampWorldCornersInsideSafeArea(float topHudCanvas, float botCanvas, float extraTopCanvas)
        {
            if (_rt == null) return;
            Rect safe = Screen.safeArea;
            if (safe.width < 10f || safe.height < 10f)
                safe = new Rect(0f, 0f, Screen.width, Screen.height);

            float canvasScale = (_rootCanvas != null && _rootCanvas.scaleFactor > 0.01f) ? _rootCanvas.scaleFactor : 1f;
            _rt.GetWorldCorners(_cornerBuf);

            float minX = _cornerBuf[0].x;
            float maxX = _cornerBuf[2].x;
            float minY = _cornerBuf[0].y;
            float maxY = _cornerBuf[1].y;

            float dxPx = 0f, dyPx = 0f;
            if (minX < safe.xMin) dxPx = safe.xMin - minX;
            else if (maxX > safe.xMax) dxPx = safe.xMax - maxX;

            float maxAllowedY = safe.yMax - (topHudCanvas + extraTopCanvas) * canvasScale;
            float minAllowedY = safe.yMin + botCanvas * canvasScale;
            if (minY < minAllowedY) dyPx = minAllowedY - minY;
            if (maxY + dyPx > maxAllowedY) dyPx = maxAllowedY - maxY;

            if (Mathf.Abs(dxPx) > 0.5f || Mathf.Abs(dyPx) > 0.5f)
            {
                _rt.anchoredPosition += new Vector2(dxPx / canvasScale, dyPx / canvasScale);
            }
        }
    }
}
