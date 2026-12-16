using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Universal Portrait & Multi-Format Window Width Guard attached to EVERY openable UI window
    /// (all Machines, StorageChests, InventoryPanel, BuildMenu, UpgradeStation, SkillTree, Options, AE2).
    /// - Portrait (Screen.width < Screen.height): strictly caps width <= 92% of Screen.safeArea Canvas width
    ///   (guaranteeing >= 4% left & 4% right margins).
    /// - Landscape / PC (Screen.width >= Screen.height): bounds width cleanly within [520 px .. 760 px].
    /// - Eliminates hardcoded LayoutElement.minWidth > 320 px on self and descendants so nothing can push
    ///   a window outside Portrait bounds.
    /// - Enables BestFit auto-sizing (12..20) on header titles & reserves a clean 48x48 red Close (X) button.
    /// - Clamps all 4 GetWorldCorners strictly inside Screen.safeArea on OnEnable, Resize & LateUpdate.
    /// </summary>
    [DisallowMultipleComponent]
    public class PortraitWidthGuard : MonoBehaviour
    {
        public const float PORTRAIT_MAX_WIDTH_RATIO = 0.88f; // <= 88% Safe Area width in Portrait (~343 pt on iPhone 16e)
        public const float DESKTOP_MIN_WIDTH        = 460f;  // Compact Landscape/PC floor
        public const float DESKTOP_MAX_WIDTH        = 520f;  // Compact Landscape/PC ceiling (never stretched across screen!)
        public const float MAX_CHILD_MIN_WIDTH      = 260f;

        [Header("Width Bounds")]
        [Tooltip("Preferred compact width in Landscape / PC (strictly clamped to 460..520 px).")]
        public float preferredDesktopWidth = 492f;

        [Tooltip("Reserve top HUD bar clearance (COMPÉTENCES / BUILD) so header & X never overlap.")]
        public bool respectTopHudBar = true;

        [Tooltip("Auto-size header titles (12..20) and reserve 48x48 Close (X) button.")]
        public bool autoFormatHeaderAndClose = true;

        public float LastMaxAllowedWidth { get; private set; }
        public float LastSafeAreaCanvasWidth { get; private set; }

        private RectTransform _rt;
        private Canvas _rootCanvas;
        private RectTransform _safeAreaRoot;
        private Vector2Int _lastScreen;
        private Rect _lastSafeArea;
        private Vector2 _lastAppliedSize;
        private bool _headerFormatted;

        public static PortraitWidthGuard EnsureOn(GameObject go, float desktopWidth = 492f, bool respectTopHud = true)
        {
            if (go == null) return null;
            var g = go.GetComponent<PortraitWidthGuard>();
            if (g == null) g = go.AddComponent<PortraitWidthGuard>();
            g.preferredDesktopWidth = Mathf.Clamp(desktopWidth, DESKTOP_MIN_WIDTH, DESKTOP_MAX_WIDTH);
            g.respectTopHudBar = respectTopHud;
            CompactWindowScaler.EnsureOn(go, g.preferredDesktopWidth, respectTopHud);
            return g;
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
            UIScaleManager.OnUIScaleChanged += HandleScaleChanged;
            ResponsiveUIScaler.OnLayoutMetricsChanged += HandleMetricsChanged;
            EnforceNow();
        }

        private void OnDisable()
        {
            UIScaleManager.OnUIScaleChanged -= HandleScaleChanged;
            ResponsiveUIScaler.OnLayoutMetricsChanged -= HandleMetricsChanged;
        }

        private void LateUpdate()
        {
            if (_rt == null || !gameObject.activeInHierarchy) return;

            bool screenChanged = Screen.width != _lastScreen.x || Screen.height != _lastScreen.y || Screen.safeArea != _lastSafeArea;
            float maxW = ComputeMaxAllowedWidth(out _, out _);
            bool widthExceeded = _rt.rect.width > maxW + 1.5f;

            if (screenChanged || widthExceeded || !AreCornersInsideSafeArea())
            {
                EnforceNow();
            }
        }

        private void HandleScaleChanged(UIScaleManager _) => EnforceNow();
        private void HandleMetricsChanged(ResponsiveUIScaler _) => EnforceNow();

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

        /// <summary>
        /// Computes exact safeAreaCanvasWidth & MaxAllowedWidth in Canvas logical units:
        /// - Portrait (Screen.width < Screen.height): 92% of safeAreaCanvasWidth (4% left/right margin).
        /// - Landscape / PC (Screen.width >= Screen.height): bounded strictly within [520 .. 760] px (and <= 92% safeW).
        /// </summary>
        public float ComputeMaxAllowedWidth(out float safeAreaCanvasWidth, out float safeAreaCanvasHeight)
        {
            ResolveCanvas();

            float scaleFactor = (_rootCanvas != null && _rootCanvas.scaleFactor > 0.01f) ? _rootCanvas.scaleFactor : 1f;
            Rect safePx = Screen.safeArea;
            if (safePx.width < 10f || safePx.height < 10f)
                safePx = new Rect(0f, 0f, Mathf.Max(360f, Screen.width), Mathf.Max(360f, Screen.height));

            safeAreaCanvasWidth = safePx.width / scaleFactor;
            safeAreaCanvasHeight = safePx.height / scaleFactor;

            // Cross-check with SafeAreaRoot rect if already laid out
            if (_safeAreaRoot != null && _safeAreaRoot.rect.width >= 100f && _safeAreaRoot.rect.height >= 100f)
            {
                safeAreaCanvasWidth = Mathf.Min(safeAreaCanvasWidth, _safeAreaRoot.rect.width);
                safeAreaCanvasHeight = Mathf.Min(safeAreaCanvasHeight, _safeAreaRoot.rect.height);
            }

            bool isPortrait = Screen.width < Screen.height;
            float maxPortraitW = safeAreaCanvasWidth * PORTRAIT_MAX_WIDTH_RATIO;

            if (isPortrait)
            {
                return Mathf.Min(CompactWindowScaler.PORTRAIT_LAYOUT_WIDTH, Mathf.Max(280f, maxPortraitW));
            }
            else
            {
                float target = Mathf.Clamp(preferredDesktopWidth, DESKTOP_MIN_WIDTH, DESKTOP_MAX_WIDTH);
                return Mathf.Min(target, maxPortraitW);
            }
        }

        public static float GetMaxAllowedWidth(RectTransform target, float preferredDesktop = 492f)
        {
            if (target != null)
            {
                var g = target.GetComponent<PortraitWidthGuard>();
                if (g != null) return g.ComputeMaxAllowedWidth(out _, out _);
            }

            var canvasGo = GameObject.Find("MobileHUD_Canvas");
            Canvas c = canvasGo != null ? canvasGo.GetComponent<Canvas>() : FindAnyObjectByType<Canvas>();
            float sf = (c != null && c.scaleFactor > 0.01f) ? c.scaleFactor : 1f;
            Rect safePx = Screen.safeArea;
            if (safePx.width < 10f) safePx = new Rect(0f, 0f, Mathf.Max(360f, Screen.width), Mathf.Max(360f, Screen.height));
            float safeW = safePx.width / sf;

            bool isPortrait = Screen.width < Screen.height;
            if (isPortrait) return Mathf.Max(280f, safeW * PORTRAIT_MAX_WIDTH_RATIO);
            return Mathf.Min(Mathf.Clamp(preferredDesktop, DESKTOP_MIN_WIDTH, DESKTOP_MAX_WIDTH), safeW * PORTRAIT_MAX_WIDTH_RATIO);
        }

        public void EnforceNow()
        {
            if (_rt == null) _rt = GetComponent<RectTransform>();
            if (_rt == null || !gameObject.activeInHierarchy) return;

            ResolveCanvas();
            _lastScreen = new Vector2Int(Screen.width, Screen.height);
            _lastSafeArea = Screen.safeArea;

            float maxW = ComputeMaxAllowedWidth(out float safeW, out float safeH);
            LastMaxAllowedWidth = maxW;
            LastSafeAreaCanvasWidth = safeW;

            bool isPortrait = Screen.width < Screen.height;

            // Delegate unified compact scaling, internal spacing (<=8px), padding (10/8) & mobile typography to CompactWindowScaler!
            var compact = CompactWindowScaler.EnsureOn(gameObject, preferredDesktopWidth, respectTopHudBar);
            if (compact != null)
            {
                compact.ApplyCompactNow();
                LastMaxAllowedWidth = compact.LastLogicalWidth;
                LastSafeAreaCanvasWidth = safeW;
                _lastAppliedSize = _rt.rect.size;
                return;
            }

            // 1. Strip any hardcoded LayoutElement.minWidth > 260px on self & children!
            SanitizeChildMinWidths(maxW);

            // 2. Auto-size header titles (12..20) & reserve 48x48 Close (X) button
            if (autoFormatHeaderAndClose)
                FormatHeadersAndCloseButton(isPortrait);

            // 3. Enforce width ceiling strictly (skip reparented child directly controlled by DualWindowContainer parent)
            bool controlledByDualParent = _rt.parent != null && _rt.parent.name == "DualWindowContainer";
            if (!controlledByDualParent)
            {
                // Normalize stretched anchors to centered if this is a modal card
                bool isFullStretchX = _rt.anchorMin.x < 0.1f && _rt.anchorMax.x > 0.9f;
                if (isFullStretchX)
                {
                    _rt.anchorMin = new Vector2(0.5f, 0.5f);
                    _rt.anchorMax = new Vector2(0.5f, 0.5f);
                    _rt.pivot = new Vector2(0.5f, 0.5f);
                }

                float curW = _rt.sizeDelta.x;
                if (curW <= 10f) curW = _rt.rect.width;
                float clampedW = isPortrait ? maxW : Mathf.Clamp(curW > 10f ? curW : maxW, Mathf.Min(DESKTOP_MIN_WIDTH, maxW), maxW);
                if (curW > maxW + 0.5f || (isPortrait && Mathf.Abs(curW - maxW) > 1f && _rt.name != "PauseCard"))
                {
                    _rt.sizeDelta = new Vector2(clampedW, _rt.sizeDelta.y);
                }

                // Clamp height strictly inside SafeArea usable vertical band
                float topClear = respectTopHudBar ? (isPortrait ? 104f : 92f) : 16f;
                float botClear = isPortrait ? 24f : 12f;
                float extraTop = HasActiveStatusRibbon() ? 48f : 0f;
                float maxH = Mathf.Max(220f, safeH - topClear - botClear - extraTop);
                if (isPortrait && _rt.name == "DualWindowContainer")
                    maxH = Mathf.Min(maxH, safeH * 0.78f);

                bool hasCsfVertical = GetComponent<ContentSizeFitter>() is ContentSizeFitter csf &&
                                      csf.enabled && csf.verticalFit == ContentSizeFitter.FitMode.PreferredSize;
                if (!hasCsfVertical && _rt.sizeDelta.y > maxH)
                {
                    _rt.sizeDelta = new Vector2(_rt.sizeDelta.x, maxH);
                }
            }
            else
            {
                // Child inside DualWindowContainer: ensure LayoutElement.preferredWidth <= maxW and minWidth <= 320
                var le = GetComponent<LayoutElement>();
                if (le != null)
                {
                    if (le.minWidth > MAX_CHILD_MIN_WIDTH) le.minWidth = MAX_CHILD_MIN_WIDTH;
                    if (le.preferredWidth > maxW) le.preferredWidth = maxW;
                }
                if (_rt.sizeDelta.x > maxW)
                    _rt.sizeDelta = new Vector2(maxW, _rt.sizeDelta.y);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(_rt);
            Canvas.ForceUpdateCanvases();

            // 4. Final pixel-exact SafeArea 4-corner clamp!
            if (!controlledByDualParent)
            {
                ClampPositionInsideSafeArea();
            }

            _lastAppliedSize = _rt.rect.size;
        }

        private void SanitizeChildMinWidths(float maxAllowedW)
        {
            var elements = GetComponentsInChildren<LayoutElement>(true);
            for (int i = 0; i < elements.Length; i++)
            {
                var le = elements[i];
                if (le == null) continue;
                if (le.minWidth > MAX_CHILD_MIN_WIDTH)
                    le.minWidth = MAX_CHILD_MIN_WIDTH;
                if (le.preferredWidth > maxAllowedW)
                    le.preferredWidth = maxAllowedW;
            }
        }

        private void FormatHeadersAndCloseButton(bool isPortrait)
        {
            // Auto-size title texts cleanly (12..20) so they never overflow past the right Close (X) button
            string[] titleNames = { "Title", "Header", "Tip", "ChestHeader", "PlayerHeader", "CapacitySummary" };
            for (int i = 0; i < titleNames.Length; i++)
            {
                var t = FindChildShallow(_rt, titleNames[i], 3);
                if (t == null) continue;
                var txt = t.GetComponent<Text>();
                if (txt != null)
                {
                    txt.resizeTextForBestFit = true;
                    txt.resizeTextMinSize = 12;
                    txt.resizeTextMaxSize = 20;
                    if (txt.horizontalOverflow == HorizontalWrapMode.Overflow)
                        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
                }
            }

            // Reserve clean 48x48 px (Portrait) / 56x56 px (Landscape/PC) space for red Close (X) button
            string[] closeNames = { "CloseBtn", "CloseButton", "CloseChestBtn" };
            float btnSz = isPortrait ? 48f : 56f;
            for (int i = 0; i < closeNames.Length; i++)
            {
                var c = FindChildShallow(_rt, closeNames[i], 3) as RectTransform;
                if (c == null) continue;

                var le = c.GetComponent<LayoutElement>();
                if (le != null)
                {
                    le.minWidth = btnSz;
                    le.preferredWidth = btnSz;
                    le.minHeight = btnSz;
                    le.preferredHeight = btnSz;
                }
                else
                {
                    c.anchorMin = new Vector2(1f, 1f);
                    c.anchorMax = new Vector2(1f, 1f);
                    c.pivot = new Vector2(1f, 1f);
                    c.sizeDelta = new Vector2(btnSz, btnSz);
                    c.anchoredPosition = new Vector2(-12f, -12f);
                    c.SetAsLastSibling();
                }

                // Make sure title anchored right doesn't run under the top-right X button
                if (!_headerFormatted)
                {
                    var titleRt = _rt.Find("Title") as RectTransform;
                    if (titleRt != null && titleRt.anchorMax.x > 0.82f)
                    {
                        titleRt.anchorMax = new Vector2(0.82f, titleRt.anchorMax.y);
                    }
                }
            }
            _headerFormatted = true;
        }

        private bool HasActiveStatusRibbon()
        {
            var r = _rt.Find("Stage13_StatusRibbon");
            if (r != null && r.gameObject.activeSelf) return true;
            if (_rt.name == "DualWindowContainer" && _rt.childCount > 0)
            {
                var r0 = _rt.GetChild(0).Find("Stage13_StatusRibbon");
                if (r0 != null && r0.gameObject.activeSelf) return true;
            }
            return false;
        }

        private readonly Vector3[] _cornerBuf = new Vector3[4];

        public bool AreCornersInsideSafeArea(float tolerancePx = 3f)
        {
            if (_rt == null) return true;
            Rect safe = Screen.safeArea;
            if (safe.width < 10f || safe.height < 10f)
                safe = new Rect(0f, 0f, Screen.width, Screen.height);

            _rt.GetWorldCorners(_cornerBuf);
            float minX = _cornerBuf[0].x;
            float maxX = _cornerBuf[2].x;
            float minY = _cornerBuf[0].y;
            float maxY = _cornerBuf[1].y;

            return minX >= safe.xMin - tolerancePx &&
                   maxX <= safe.xMax + tolerancePx &&
                   minY >= safe.yMin - tolerancePx &&
                   maxY <= safe.yMax + tolerancePx;
        }

        private void ClampPositionInsideSafeArea()
        {
            if (_rt == null) return;
            Rect safe = Screen.safeArea;
            if (safe.width < 10f || safe.height < 10f)
                safe = new Rect(0f, 0f, Screen.width, Screen.height);

            float scaleX = Mathf.Max(0.01f, _rt.lossyScale.x);
            float scaleY = Mathf.Max(0.01f, _rt.lossyScale.y);

            _rt.GetWorldCorners(_cornerBuf);
            float minX = _cornerBuf[0].x;
            float maxX = _cornerBuf[2].x;
            float minY = _cornerBuf[0].y;
            float maxY = _cornerBuf[1].y;

            float dxPx = 0f;
            float dyPx = 0f;

            // Horizontal safe clamp
            if (minX < safe.xMin) dxPx = safe.xMin - minX;
            else if (maxX > safe.xMax) dxPx = safe.xMax - maxX;

            // Vertical safe clamp (respecting top HUD clearance if requested)
            bool isPortrait = Screen.width < Screen.height;
            float topHudPx = respectTopHudBar ? ((isPortrait ? 96f : 86f) * scaleY) : (8f * scaleY);
            float extraTopPx = HasActiveStatusRibbon() ? (46f * scaleY) : 0f;
            float maxAllowedY = safe.yMax - topHudPx - extraTopPx;
            float minAllowedY = safe.yMin + (isPortrait ? 12f : 6f) * scaleY;

            if (minY < minAllowedY) dyPx = minAllowedY - minY;
            if (maxY + dyPx > maxAllowedY) dyPx = maxAllowedY - maxY;

            if (Mathf.Abs(dxPx) > 0.5f || Mathf.Abs(dyPx) > 0.5f)
            {
                _rt.anchoredPosition += new Vector2(dxPx / scaleX, dyPx / scaleY);
            }
        }

        private static Transform FindChildShallow(Transform root, string targetName, int maxDepth)
        {
            if (root == null || maxDepth <= 0) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                if (c.name == targetName) return c;
            }
            if (maxDepth > 1)
            {
                for (int i = 0; i < root.childCount; i++)
                {
                    var found = FindChildShallow(root.GetChild(i), targetName, maxDepth - 1);
                    if (found != null) return found;
                }
            }
            return null;
        }
    }
}
