using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Retina-Sharp Compact Window Scaler backed by PortraitLayoutManager:
    /// - STRICTLY forbids localScale != (1, 1, 1): EVERY window, container, card, and slot keeps
    ///   localScale = Vector3.one at all times so TextMeshPro SDF renders at native Retina DPI (zero blur!).
    /// - Sizes windows purely via RectTransform (sizeDelta / LayoutElement) using PortraitLayoutManager
    ///   native Canvas metrics: ~352 pt Portrait (~90% SafeArea) / ~484 pt compact centered Landscape.
    /// - Enforces clean 12 pt inner padding, 8 pt spacing, 44x44 pt red Close (X), preserveAspect icons,
    ///   and upgrades every legacy UI.Text to Retina SDF TextMeshProUGUI (Sampling 80, Outline 0.12 + Underlay).
    /// </summary>
    [DisallowMultipleComponent]
    public class CompactWindowScaler : MonoBehaviour
    {
        public const float PORTRAIT_MAX_SAFE_RATIO  = 0.90f;
        public const float LANDSCAPE_MIN_WIDTH      = 460f;
        public const float LANDSCAPE_MAX_WIDTH      = 520f;
        public const float PORTRAIT_LAYOUT_WIDTH    = 352f;
        public const float MAX_INTERNAL_SPACING     = 8f;
        public const int   MAX_PADDING_H            = 12;
        public const int   MAX_PADDING_V            = 12;
        public const float CLOSE_BUTTON_SIZE        = 44f;
        public const float MIN_SLOT_SIZE            = 56f;
        public const float MAX_SLOT_SIZE            = 64f;

        [Header("Compact Width Bounds (Logical Points)")]
        public float preferredLandscapeWidth = 484f;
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

        public static CompactWindowScaler EnsureOn(GameObject go, float landscapeWidth = 484f, bool respectTopHud = true)
        {
            if (go == null) return null;
            var s = go.GetComponent<CompactWindowScaler>();
            if (s == null) s = go.AddComponent<CompactWindowScaler>();
            s.preferredLandscapeWidth = Mathf.Clamp(landscapeWidth, LANDSCAPE_MIN_WIDTH, LANDSCAPE_MAX_WIDTH);
            s.respectTopHudBar = respectTopHud;
            return s;
        }

        /// <summary>
        /// Returns native Canvas-space compact window width (with localScale = Vector3.one!).
        /// </summary>
        public static float ComputeCompactLogicalWidth(bool isPortrait, float safeAreaCanvasWidth, float preferredLandscapePt = 484f)
        {
            var m = PortraitLayoutManager.GetMetrics();
            if (isPortrait)
                return Mathf.Min(m.windowWidth, safeAreaCanvasWidth * PORTRAIT_MAX_SAFE_RATIO);

            float clampedPt = Mathf.Clamp(preferredLandscapePt, LANDSCAPE_MIN_WIDTH, LANDSCAPE_MAX_WIDTH);
            float targetCanvasW = Mathf.Round(clampedPt * m.uiUnit);
            float maxCap = Mathf.Min(safeAreaCanvasWidth * 0.64f, LANDSCAPE_MAX_WIDTH * m.uiUnit);
            return Mathf.Min(targetCanvasW, Mathf.Max(320f, maxCap));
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
            PortraitLayoutManager.OnRetinaMetricsChanged += HandleRetinaChange;
            ApplyCompactNow();
        }

        private void OnDisable()
        {
            UIScaleManager.OnUIScaleChanged -= HandleGlobalChange;
            ResponsiveUIScaler.OnLayoutMetricsChanged -= HandleMetricsChange;
            PortraitLayoutManager.OnRetinaMetricsChanged -= HandleRetinaChange;
        }

        private void LateUpdate()
        {
            if (_rt == null || !gameObject.activeInHierarchy) return;
            if (_rt.localScale != Vector3.one) _rt.localScale = Vector3.one;
            if (Screen.width != _lastScreen.x || Screen.height != _lastScreen.y ||
                Screen.safeArea != _lastSafeArea || transform.childCount != _lastChildCount)
            {
                ApplyCompactNow();
            }
        }

        private void HandleGlobalChange(UIScaleManager _) => ApplyCompactNow();
        private void HandleMetricsChange(ResponsiveUIScaler _) => ApplyCompactNow();
        private void HandleRetinaChange(RetinaLayoutMetrics _) => ApplyCompactNow();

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

        public void ApplyCompactNow()
        {
            if (_rt == null) _rt = GetComponent<RectTransform>();
            if (_rt == null || !gameObject.activeInHierarchy) return;

            ResolveCanvas();
            var m = PortraitLayoutManager.GetMetrics();
            _lastScreen = new Vector2Int(Screen.width, Screen.height);
            _lastSafeArea = Screen.safeArea;
            _lastChildCount = transform.childCount;

            bool controlledByDualParent = _rt.parent != null && _rt.parent.name == "DualWindowContainer";
            float targetW = ComputeCompactLogicalWidth(m.isPortrait, m.safeW, preferredLandscapeWidth);
            LastLogicalWidth = targetW;

            // STRICT RULE: localScale MUST be (1, 1, 1) everywhere! Zero stretching, zero upscaling blur!
            _rt.localScale = Vector3.one;
            LastAppliedScale = 1f;

            // Polish internal icons, 1:1 grid cells, 44pt X button, localScale=(1,1,1) & upgrade all Text -> Retina TMP SDF
            PortraitLayoutManager.PolishWindowRetina(_rt, m);
            TightenInternalLayouts(_rt, targetW, m);

            if (controlledByDualParent)
            {
                var le = GetComponent<LayoutElement>();
                if (le != null)
                {
                    le.minWidth = Mathf.Min(le.minWidth, targetW);
                    le.preferredWidth = targetW;
                }
                _rt.sizeDelta = new Vector2(targetW, _rt.sizeDelta.y);
                LayoutRebuilder.ForceRebuildLayoutImmediate(_rt);
                return;
            }

            // Center anchor & set pure RectTransform sizeDelta (NEVER localScale!)
            _rt.anchorMin = new Vector2(0.5f, 0.5f);
            _rt.anchorMax = new Vector2(0.5f, 0.5f);
            _rt.pivot     = new Vector2(0.5f, 0.5f);

            float topClear = respectTopHudBar ? m.topClearance : Mathf.Round(12f * m.uiUnit);
            float botClear = m.bottomClearance;
            float extraTop = HasActiveStatusRibbon(_rt) ? Mathf.Round(36f * m.uiUnit) : 0f;
            float usableH  = Mathf.Max(260f, m.safeH - topClear - botClear - extraTop);

            bool hasVerticalCsf = GetComponent<ContentSizeFitter>() is ContentSizeFitter csf &&
                                  csf.enabled && csf.verticalFit == ContentSizeFitter.FitMode.PreferredSize;

            if (!hasVerticalCsf)
            {
                float maxH = Mathf.Min(usableH * 0.94f, (m.isPortrait ? 620f : 340f) * m.uiUnit);
                float curH = _rt.sizeDelta.y > 80f ? _rt.sizeDelta.y : _rt.rect.height;
                float wantH = Mathf.Clamp(curH < 140f ? maxH : curH, Mathf.Round(240f * m.uiUnit), maxH);
                _rt.sizeDelta = new Vector2(targetW, wantH);
            }
            else
            {
                _rt.sizeDelta = new Vector2(targetW, _rt.sizeDelta.y);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(_rt);
            Canvas.ForceUpdateCanvases();

            float measuredW = Mathf.Max(targetW, _rt.rect.width);
            float measuredH = Mathf.Max(160f, _rt.rect.height);

            // If a non-CSF window is still taller than usableH, shrink its RectTransform height cleanly (NEVER localScale!)
            if (!hasVerticalCsf && measuredH > usableH * 0.96f)
            {
                _rt.sizeDelta = new Vector2(targetW, usableH * 0.94f);
                LayoutRebuilder.ForceRebuildLayoutImmediate(_rt);
                measuredH = _rt.rect.height;
            }

            LastVisualWidthRatio = measuredW / Mathf.Max(1f, m.safeW);

            float halfH = measuredH * 0.5f;
            float safeTopLocal = m.safeH * 0.5f - topClear;
            float safeBotLocal = -m.safeH * 0.5f + botClear;
            float centerY = (safeTopLocal + safeBotLocal) * 0.5f - extraTop * 0.5f;
            if (centerY - halfH < safeBotLocal) centerY = safeBotLocal + halfH;
            if (centerY + halfH + extraTop > safeTopLocal) centerY = safeTopLocal - halfH - extraTop;

            _rt.anchoredPosition = new Vector2(0f, centerY);
            ClampWorldCornersInsideSafeArea(topClear, botClear, extraTop);
        }

        public static void TightenInternalLayouts(Transform root, float maxCanvasWidth, RetinaLayoutMetrics m)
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
                    lg.spacing = m.spacing;
                    continue;
                }

                if (lg.spacing > m.spacing * 1.35f)
                    lg.spacing = m.spacing;

                if (lg.padding != null)
                {
                    int maxPad = Mathf.RoundToInt(m.padding * 1.4f);
                    if (lg.padding.left   > maxPad) lg.padding.left   = m.padding;
                    if (lg.padding.right  > maxPad) lg.padding.right  = m.padding;
                    if (lg.padding.top    > maxPad) lg.padding.top    = m.padding;
                    if (lg.padding.bottom > maxPad) lg.padding.bottom = m.padding;
                }

                if (lg is HorizontalLayoutGroup hlg &&
                    (n == "Slots" || n == "SlotsRow" || n == "ProcessRow" || n == "BreederSlotsRow" || n == "CosmeticSlotsRow"))
                {
                    hlg.childAlignment = TextAnchor.MiddleCenter;
                    hlg.childForceExpandWidth = false;
                    hlg.childForceExpandHeight = false;
                    hlg.spacing = Mathf.Min(hlg.spacing, m.spacing);
                }
            }

            // Cap descendant LayoutElements so nothing pushes the window wider than maxCanvasWidth
            var les = root.GetComponentsInChildren<LayoutElement>(true);
            float childMaxW = Mathf.Max(220f, maxCanvasWidth - m.padding * 2f);
            for (int i = 0; i < les.Length; i++)
            {
                var le = les[i];
                if (le == null || le.transform == root) continue;
                if (le.minWidth > childMaxW) le.minWidth = childMaxW;
                if (le.preferredWidth > childMaxW) le.preferredWidth = childMaxW;
            }
        }

        private static bool HasActiveStatusRibbon(Transform root)
        {
            if (root == null) return false;
            var rib = root.Find("StatusRibbon");
            return rib != null && rib.gameObject.activeInHierarchy;
        }

        private void ClampWorldCornersInsideSafeArea(float topClear, float botClear, float extraTop)
        {
            if (_rt == null || _rootCanvas == null) return;
            float sf = Mathf.Max(0.01f, _rootCanvas.scaleFactor);
            Rect safePx = Screen.safeArea;
            if (safePx.width < 10f || safePx.height < 10f)
                safePx = new Rect(0f, 0f, Screen.width, Screen.height);

            float minX = safePx.xMin + 4f * sf;
            float maxX = safePx.xMax - 4f * sf;
            float minY = safePx.yMin + botClear * sf;
            float maxY = safePx.yMax - topClear * sf;

            Canvas.ForceUpdateCanvases();
            _rt.GetWorldCorners(_cornerBuf);

            float shiftX = 0f;
            float shiftY = 0f;
            if (_cornerBuf[0].x < minX) shiftX = (minX - _cornerBuf[0].x) / sf;
            else if (_cornerBuf[2].x > maxX) shiftX = (maxX - _cornerBuf[2].x) / sf;

            float topWithRibbon = _cornerBuf[1].y + extraTop * sf;
            if (_cornerBuf[0].y < minY) shiftY = (minY - _cornerBuf[0].y) / sf;
            if (topWithRibbon + shiftY * sf > maxY) shiftY = (maxY - topWithRibbon) / sf;

            if (Mathf.Abs(shiftX) > 0.25f || Mathf.Abs(shiftY) > 0.25f)
                _rt.anchoredPosition += new Vector2(shiftX, shiftY);
        }
    }
}
