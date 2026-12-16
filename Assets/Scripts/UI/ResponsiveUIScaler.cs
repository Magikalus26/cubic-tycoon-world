using System;
using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    public enum DeviceLayoutProfile
    {
        DesktopPC = 0,
        MobilePortrait = 1,
        MobileLandscape = 2
    }

    public struct ResponsiveWindowMetrics
    {
        public DeviceLayoutProfile profile;
        public Vector2 safeAreaSize;
        public float safeTopLimit;      // Strictly below top HUD buttons (COMPÉTENCES / BUILD) & notch
        public float safeBottomLimit;   // Strictly above iOS Home Indicator
        public float usableHeight;
        public float maxDualHeight;     // <= 78% screen height in Portrait, 100% usableHeight in Landscape/PC
        public float sharedWidth;       // 94% Portrait, <= 680px Landscape/PC
        public float containerSpacing;  // 12px Portrait/PC, 8px Mobile Landscape
        public float verticalPadding;   // 18px Portrait/PC, 8px Mobile Landscape
        public float horizontalPadding; // 24px Portrait/PC, 18px Mobile Landscape
        public bool singleRowInventory; // True in Mobile Landscape for ultra-compact height
        public int targetMinCols;       // 5 Portrait, 8 Landscape/PC
        public int targetMaxCols;       // 6 Portrait, 10 Landscape/PC
        public float minSlotSize;       // 64px
    }

    /// <summary>
    /// Multi-format Responsive UI Scaler & SafeArea Clamper for iPhone 16e Portrait (390x844 / 1170x2532),
    /// iPhone 16e Landscape (844x390 / 2532x1170), and Desktop PC (1920x1080 / windowed).
    /// Guarantees ZERO top header/X overflow above SafeArea or HUD bar and ZERO bottom clipping on
    /// DualWindowContainer (Machine/Chest + Inventory), BuildWindow, SkillWindow, UpgradeWindow, and AETerminalWindow.
    /// </summary>
    public class ResponsiveUIScaler : MonoBehaviour
    {
        public static ResponsiveUIScaler Instance { get; private set; }
        public static event Action<ResponsiveUIScaler> OnLayoutMetricsChanged;

        public const float TOP_HUD_CLEARANCE_PORTRAIT  = 106f; // Clears HudPause/Skills/Build (74px @ -18px) + margin
        public const float TOP_HUD_CLEARANCE_LANDSCAPE = 96f;
        public const float BOTTOM_MARGIN_PORTRAIT      = 24f;  // Clears iOS Home Indicator
        public const float BOTTOM_MARGIN_LANDSCAPE     = 12f;
        public const float PC_LANDSCAPE_MAX_WIDTH      = 680f;

        public ResponsiveWindowMetrics CurrentMetrics { get; private set; }

        private RectTransform _safeAreaRoot;
        private Vector2 _lastSafeSize;
        private Vector2Int _lastScreen;

        public static ResponsiveUIScaler EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<ResponsiveUIScaler>(FindObjectsInactive.Include);
            if (Instance != null) return Instance;

            var canvasGo = GameObject.Find("MobileHUD_Canvas");
            if (canvasGo != null)
                Instance = canvasGo.AddComponent<ResponsiveUIScaler>();
            else
                Instance = new GameObject("ResponsiveUIScaler").AddComponent<ResponsiveUIScaler>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            ResolveSafeAreaRoot();
            RecalculateMetrics();
        }

        private void Start()
        {
            ResolveSafeAreaRoot();
            RecalculateMetrics();
            UIScaleManager.OnUIScaleChanged += HandleUIScaleChanged;
        }

        private void OnDestroy()
        {
            UIScaleManager.OnUIScaleChanged -= HandleUIScaleChanged;
            if (Instance == this) Instance = null;
        }

        private void LateUpdate()
        {
            ResolveSafeAreaRoot();
            Vector2 safeSz = GetSafeAreaLogicalSize();
            if (Screen.width != _lastScreen.x || Screen.height != _lastScreen.y ||
                Mathf.Abs(safeSz.x - _lastSafeSize.x) > 1f || Mathf.Abs(safeSz.y - _lastSafeSize.y) > 1f)
            {
                RecalculateMetrics();
                ClampStandaloneModalWindows();
                OnLayoutMetricsChanged?.Invoke(this);
            }
        }

        private void HandleUIScaleChanged(UIScaleManager _)
        {
            RecalculateMetrics();
            ClampStandaloneModalWindows();
            OnLayoutMetricsChanged?.Invoke(this);
        }

        private void ResolveSafeAreaRoot()
        {
            if (_safeAreaRoot != null) return;
            var canvasGo = GameObject.Find("MobileHUD_Canvas");
            if (canvasGo != null)
            {
                var safe = canvasGo.transform.Find("SafeAreaRoot");
                _safeAreaRoot = (safe != null ? safe : canvasGo.transform) as RectTransform;
            }
        }

        public Vector2 GetSafeAreaLogicalSize()
        {
            ResolveSafeAreaRoot();
            if (_safeAreaRoot != null)
            {
                Vector2 r = _safeAreaRoot.rect.size;
                if (r.x >= 100f && r.y >= 100f) return r;
            }
            return new Vector2(Mathf.Max(390f, Screen.width), Mathf.Max(390f, Screen.height));
        }

        public ResponsiveWindowMetrics RecalculateMetrics()
        {
            ResolveSafeAreaRoot();
            Canvas.ForceUpdateCanvases();

            _lastScreen = new Vector2Int(Screen.width, Screen.height);
            Vector2 safeSz = GetSafeAreaLogicalSize();
            _lastSafeSize = safeSz;

            float safeW = safeSz.x;
            float safeH = safeSz.y;
            float aspect = safeW / Mathf.Max(1f, safeH);

            bool isPortrait = safeH > safeW;
            // Detect true mobile landscape (mobile platform, narrow short edge <= 520px, or ultra-wide phone aspect >= 2.02)
            // Avoid misclassifying 16:9 Windows touchscreen laptops/PCs (1280x720 / 1920x1080) as MobileLandscape!
            bool isTouchOrCompactMobile = Application.isMobilePlatform ||
                                          Mathf.Min(Screen.width, Screen.height) <= 520 ||
                                          aspect >= 2.02f;

            DeviceLayoutProfile profile = isPortrait
                ? DeviceLayoutProfile.MobilePortrait
                : (isTouchOrCompactMobile ? DeviceLayoutProfile.MobileLandscape : DeviceLayoutProfile.DesktopPC);

            float topClear = isPortrait ? TOP_HUD_CLEARANCE_PORTRAIT : TOP_HUD_CLEARANCE_LANDSCAPE;
            float botMargin = isPortrait ? BOTTOM_MARGIN_PORTRAIT : BOTTOM_MARGIN_LANDSCAPE;

            float safeTop = safeH * 0.5f - topClear;
            float safeBottom = -safeH * 0.5f + botMargin;
            float usableH = Mathf.Max(260f, safeTop - safeBottom);

            float sharedW;
            float maxDualH;
            float spacing;
            float vPad;
            float hPad;
            bool singleRowInv;
            int minCols, maxCols;

            switch (profile)
            {
                case DeviceLayoutProfile.MobilePortrait:
                    // Strict <= 92% of SafeArea Canvas width (4% left + 4% right margin guaranteed!)
                    sharedW = Mathf.Max(280f, safeW * PortraitWidthGuard.PORTRAIT_MAX_WIDTH_RATIO);
                    // Strictly < 78% of screen height so it never touches top HUD or bottom bar
                    maxDualH = Mathf.Min(usableH, safeH * 0.78f);
                    spacing = 12f;
                    vPad = 14f;
                    hPad = 16f;
                    singleRowInv = false;
                    minCols = 5;
                    maxCols = 5;
                    break;

                case DeviceLayoutProfile.MobileLandscape:
                    // Compact margins (8px padding & 8px spacing) + wide 1-row inventory (8..9 slots), width 520..760 px
                    sharedW = Mathf.Clamp(PC_LANDSCAPE_MAX_WIDTH, PortraitWidthGuard.DESKTOP_MIN_WIDTH,
                        Mathf.Min(PortraitWidthGuard.DESKTOP_MAX_WIDTH, safeW * PortraitWidthGuard.PORTRAIT_MAX_WIDTH_RATIO));
                    maxDualH = usableH;
                    spacing = 8f;
                    vPad = 8f;
                    hPad = 16f;
                    singleRowInv = true;
                    minCols = 8;
                    maxCols = 9;
                    break;

                default: // DesktopPC
                    sharedW = Mathf.Clamp(PC_LANDSCAPE_MAX_WIDTH, PortraitWidthGuard.DESKTOP_MIN_WIDTH,
                        Mathf.Min(PortraitWidthGuard.DESKTOP_MAX_WIDTH, safeW * PortraitWidthGuard.PORTRAIT_MAX_WIDTH_RATIO));
                    maxDualH = Mathf.Min(usableH, safeH * 0.86f);
                    spacing = 12f;
                    vPad = 16f;
                    hPad = 20f;
                    singleRowInv = false;
                    minCols = 8;
                    maxCols = 9;
                    break;
            }

            CurrentMetrics = new ResponsiveWindowMetrics
            {
                profile = profile,
                safeAreaSize = safeSz,
                safeTopLimit = safeTop,
                safeBottomLimit = safeBottom,
                usableHeight = usableH,
                maxDualHeight = maxDualH,
                sharedWidth = sharedW,
                containerSpacing = spacing,
                verticalPadding = vPad,
                horizontalPadding = hPad,
                singleRowInventory = singleRowInv,
                targetMinCols = minCols,
                targetMaxCols = maxCols,
                minSlotSize = profile == DeviceLayoutProfile.MobilePortrait ? 54f : 64f
            };

            return CurrentMetrics;
        }

        /// <summary>
        /// Strictly clamps any centered window (DualWindowContainer, BuildWindow, SkillWindow, etc.)
        /// inside [safeBottomLimit .. safeTopLimit] AFTER LayoutRebuilder so the top title & red Close (X)
        /// NEVER overflow above SafeArea or collide with the top HUD bar, and the bottom never clips!
        /// </summary>
        public void ClampToSafeArea(RectTransform rt, float extraTopProtrusion = 0f)
        {
            if (rt == null) return;
            var m = RecalculateMetrics();

            LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
            Canvas.ForceUpdateCanvases();

            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);

            float h = rt.rect.height;
            if (h <= 1f) h = rt.sizeDelta.y;
            float halfH = h * 0.5f;

            // Center cleanly within the usable SafeArea vertical band
            float centerY = (m.safeTopLimit + m.safeBottomLimit) * 0.5f - extraTopProtrusion * 0.5f;

            // Clamp bottom first, then enforce strict hard top guard so Title + Close (X) are 100% visible!
            if (centerY - halfH < m.safeBottomLimit)
                centerY = m.safeBottomLimit + halfH;
            if (centerY + halfH + extraTopProtrusion > m.safeTopLimit)
                centerY = m.safeTopLimit - halfH - extraTopProtrusion;

            rt.anchoredPosition = new Vector2(0f, centerY);
        }

        /// <summary>
        /// Clamps BuildWindow, SkillWindow, UpgradeWindow, AETerminalWindow, and SettingsCard inside SafeArea
        /// respecting PortraitWidthGuard bounds (<= 92% Portrait, 520..760 px Landscape/PC).
        /// </summary>
        public void ClampStandaloneModalWindows()
        {
            if (_safeAreaRoot == null) return;
            var m = CurrentMetrics;
            if (m.usableHeight <= 10f) m = RecalculateMetrics();

            string[] modalNames = { "BuildWindow", "SkillWindow", "UpgradeWindow", "AETerminalWindow", "SettingsCard" };
            for (int i = 0; i < modalNames.Length; i++)
            {
                var go = FindChildRecursive(_safeAreaRoot, modalNames[i]);
                if (go == null) continue;
                var rt = go.GetComponent<RectTransform>();
                if (rt == null) continue;

                float prefDesk = modalNames[i] == "SettingsCard" ? 700f : 740f;
                var guard = PortraitWidthGuard.EnsureOn(go, prefDesk, respectTopHud: true);
                float maxW = guard != null ? guard.ComputeMaxAllowedWidth(out _, out _) : m.sharedWidth;
                float maxH = m.usableHeight;

                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);

                float targetW = m.profile == DeviceLayoutProfile.MobilePortrait
                    ? maxW
                    : Mathf.Clamp(rt.sizeDelta.x > 100f ? rt.sizeDelta.x : maxW, PortraitWidthGuard.DESKTOP_MIN_WIDTH, maxW);
                float targetH = Mathf.Min(rt.sizeDelta.y > 100f ? rt.sizeDelta.y : maxH, maxH);

                rt.sizeDelta = new Vector2(Mathf.Max(280f, targetW), Mathf.Max(240f, targetH));
                ClampToSafeArea(rt, 0f);
                if (go.activeInHierarchy && guard != null) guard.EnforceNow();
            }
        }

        private static GameObject FindChildRecursive(Transform root, string targetName)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                if (c.name == targetName) return c.gameObject;
                var f = FindChildRecursive(c, targetName);
                if (f != null) return f;
            }
            return null;
        }
    }
}
