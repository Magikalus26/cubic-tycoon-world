using System;
using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    public enum UISizeMode
    {
        Auto   = 0,
        Small  = 1,
        Medium = 2,
        Large  = 3
    }

    public enum UIResolvedProfile
    {
        Small  = 1,
        Medium = 2,
        Large  = 3
    }

    /// <summary>
    /// Persistent Global UI Scale Manager (Auto / Petit / Moyen / Grand):
    /// - Persists player choice immediately in PlayerPrefs ("UI_Size_Mode")
    /// - Auto-detects Mobile Portrait, Mobile Landscape, and Desktop PC in real time
    /// - Scales CanvasScaler reference resolution smoothly without restart, clamps modal panels safely
    ///   inside SafeArea (92%), updates typography/pill icon metrics, and forces LayoutRebuilder on all active windows
    /// </summary>
    public class UIScaleManager : MonoBehaviour
    {
        public const string PREF_UI_SIZE_MODE = "UI_Size_Mode";

        public const float BASE_REF_WIDTH  = 1170f;
        public const float BASE_REF_HEIGHT = 2532f;

        public const float SCALE_SMALL  = 0.85f;
        public const float SCALE_MEDIUM = 1.05f;
        public const float SCALE_LARGE  = 1.30f;

        public static UIScaleManager Instance { get; private set; }
        public static event Action<UIScaleManager> OnUIScaleChanged;

        public UISizeMode SelectedMode { get; private set; } = UISizeMode.Auto;
        public UIResolvedProfile EffectiveProfile { get; private set; } = UIResolvedProfile.Medium;
        public float ScaleMultiplier { get; private set; } = SCALE_MEDIUM;
        public bool IsPortrait { get; private set; }
        public bool IsMobileLayout { get; private set; }
        public int RecommendedColumns { get; private set; } = 1;
        public string ActiveStatusDescription { get; private set; } = "Mode actif : Automatique";

        // Dynamic recipe-card & pill metrics synchronized with EffectiveProfile
        public float PillIconSize
        {
            get
            {
                switch (EffectiveProfile)
                {
                    case UIResolvedProfile.Small:  return 20f;
                    case UIResolvedProfile.Large:  return 36f;
                    default:                       return 26f;
                }
            }
        }

        public int PillFontSize
        {
            get
            {
                switch (EffectiveProfile)
                {
                    case UIResolvedProfile.Small:  return 13;
                    case UIResolvedProfile.Large:  return 20;
                    default:                       return 15;
                }
            }
        }

        public float PillHeight
        {
            get
            {
                switch (EffectiveProfile)
                {
                    case UIResolvedProfile.Small:  return 26f;
                    case UIResolvedProfile.Large:  return 44f;
                    default:                       return 34f;
                }
            }
        }

        public int CardTitleFontSize
        {
            get
            {
                switch (EffectiveProfile)
                {
                    case UIResolvedProfile.Small:  return 16;
                    case UIResolvedProfile.Large:  return 22;
                    default:                       return 18;
                }
            }
        }

        public int CardDescFontSize
        {
            get
            {
                switch (EffectiveProfile)
                {
                    case UIResolvedProfile.Small:  return 12;
                    case UIResolvedProfile.Large:  return 16;
                    default:                       return 13;
                }
            }
        }

        public float CardMinHeight
        {
            get
            {
                switch (EffectiveProfile)
                {
                    case UIResolvedProfile.Small:  return 92f;
                    case UIResolvedProfile.Large:  return 154f;
                    default:                       return 116f;
                }
            }
        }

        private Vector2Int _lastScreen;
        private CanvasScaler _mainScaler;

        public static UIScaleManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<UIScaleManager>(FindObjectsInactive.Include);
            if (Instance == null)
            {
                var go = new GameObject("UIScaleManager");
                Instance = go.AddComponent<UIScaleManager>();
            }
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
            SelectedMode = (UISizeMode)Mathf.Clamp(PlayerPrefs.GetInt(PREF_UI_SIZE_MODE, (int)UISizeMode.Auto), 0, 3);
            ResolveMainScaler();
            ApplyScaleNow(force: true);
        }

        private void Start()
        {
            ResolveMainScaler();
            ApplyScaleNow(force: true);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (Screen.width != _lastScreen.x || Screen.height != _lastScreen.y)
            {
                ApplyScaleNow(force: true);
            }
        }

        private void ResolveMainScaler()
        {
            if (_mainScaler != null) return;
            var hud = FindAnyObjectByType<MobileTouchHUD>(FindObjectsInactive.Include);
            if (hud != null)
            {
                var c = hud.GetComponentInParent<Canvas>();
                if (c != null) _mainScaler = c.GetComponent<CanvasScaler>();
            }
            if (_mainScaler == null)
                _mainScaler = FindAnyObjectByType<CanvasScaler>(FindObjectsInactive.Include);
        }

        public void SetSizeMode(UISizeMode mode, bool saveToPrefs = true)
        {
            SelectedMode = mode;
            if (saveToPrefs)
            {
                PlayerPrefs.SetInt(PREF_UI_SIZE_MODE, (int)mode);
                PlayerPrefs.Save();
            }
            ApplyScaleNow(force: true);
        }

        public void ApplyScaleNow(bool force = false)
        {
            int sw = Mathf.Max(1, Screen.width);
            int sh = Mathf.Max(1, Screen.height);
            if (!force && sw == _lastScreen.x && sh == _lastScreen.y) return;
            _lastScreen = new Vector2Int(sw, sh);

            ResolveMainScaler();

            IsPortrait = sh > sw;
            bool touchOrMobile = Application.isMobilePlatform ||
                                 UnityEngine.InputSystem.Touchscreen.current != null ||
                                 Mathf.Min(sw, sh) <= 520;
            IsMobileLayout = IsPortrait || touchOrMobile;

            switch (SelectedMode)
            {
                case UISizeMode.Small:
                    EffectiveProfile = UIResolvedProfile.Small;
                    ScaleMultiplier = SCALE_SMALL;
                    RecommendedColumns = IsPortrait ? 1 : 2;
                    ActiveStatusDescription = "Mode actif : Petit (85 % — Compact PC)";
                    break;

                case UISizeMode.Medium:
                    EffectiveProfile = UIResolvedProfile.Medium;
                    ScaleMultiplier = SCALE_MEDIUM;
                    RecommendedColumns = IsPortrait ? 1 : 2;
                    ActiveStatusDescription = "Mode actif : Moyen (105 % — Équilibré)";
                    break;

                case UISizeMode.Large:
                    EffectiveProfile = UIResolvedProfile.Large;
                    ScaleMultiplier = SCALE_LARGE;
                    RecommendedColumns = IsPortrait ? 1 : 2;
                    ActiveStatusDescription = "Mode actif : Grand (130 % — Lisibilité Max)";
                    break;

                default: // Auto
                    if (IsPortrait)
                    {
                        EffectiveProfile = UIResolvedProfile.Large;
                        ScaleMultiplier = SCALE_LARGE;
                        RecommendedColumns = 1;
                        ActiveStatusDescription = "Mode actif : Automatique (Détecté : Mobile Portrait - Grand)";
                    }
                    else if (touchOrMobile)
                    {
                        EffectiveProfile = UIResolvedProfile.Large;
                        ScaleMultiplier = SCALE_LARGE;
                        RecommendedColumns = 2;
                        ActiveStatusDescription = "Mode actif : Automatique (Détecté : Mobile Paysage - Grand)";
                    }
                    else
                    {
                        EffectiveProfile = UIResolvedProfile.Medium;
                        ScaleMultiplier = SCALE_MEDIUM;
                        RecommendedColumns = 2;
                        ActiveStatusDescription = "Mode actif : Automatique (Détecté : PC - Moyen)";
                    }
                    break;
            }

            // Apply smooth CanvasScaler scaling without restart!
            // Dividing referenceResolution by ScaleMultiplier scales all Canvas elements cleanly while keeping SafeArea intact.
            // On very narrow Portrait screens in Large mode, gently cap canvas scale at 1.18x while letting cards/pills/text
            // boost to full 1.30x so top HUD & Hotbar NEVER overflow horizontally!
            float canvasMult = IsPortrait ? Mathf.Min(ScaleMultiplier, 1.15f) : ScaleMultiplier;
            if (_mainScaler != null)
            {
                _mainScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                _mainScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                _mainScaler.matchWidthOrHeight = 0.5f;
                _mainScaler.referenceResolution = new Vector2(BASE_REF_WIDTH / canvasMult, BASE_REF_HEIGHT / canvasMult);
            }

            // Clamp all modal windows cleanly within SafeArea (max 94% width / 92% height)
            ClampActiveModalWindows();

            // Notify all listeners (BuildMenuManager, UpgradeStationUIManager, MobileTouchHUD, DisplayOptionsPanel...)
            OnUIScaleChanged?.Invoke(this);

            // Force immediate rebuild of all active LayoutGroups so ZERO text or icon overlaps after switching!
            Canvas.ForceUpdateCanvases();
            var layouts = FindObjectsByType<LayoutGroup>();
            for (int i = 0; i < layouts.Length; i++)
            {
                var lg = layouts[i];
                if (lg != null && lg.isActiveAndEnabled && lg.transform is RectTransform lrt)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(lrt);
            }
        }

        private void ClampActiveModalWindows()
        {
            if (_mainScaler == null) return;
            var rootCanvas = _mainScaler.GetComponent<RectTransform>();
            if (rootCanvas == null) return;

            // Compute exact logical Canvas dimensions directly from current Screen & CanvasScaler (never stale rect!)
            float sw = Mathf.Max(1f, Screen.width);
            float sh = Mathf.Max(1f, Screen.height);
            Vector2 refRes = _mainScaler.referenceResolution;
            float logW = Mathf.Log(sw / Mathf.Max(1f, refRes.x), 2f);
            float logH = Mathf.Log(sh / Mathf.Max(1f, refRes.y), 2f);
            float scale = Mathf.Pow(2f, Mathf.Lerp(logW, logH, _mainScaler.matchWidthOrHeight));
            float canvasW = sw / Mathf.Max(0.01f, scale);
            float canvasH = sh / Mathf.Max(0.01f, scale);

            Rect safe = Screen.safeArea;
            float safeRatioW = sw > 0f ? (safe.width / sw) : 1f;
            float safeRatioH = sh > 0f ? (safe.height / sh) : 1f;
            float maxW = canvasW * safeRatioW * (IsMobileLayout ? 0.94f : 0.90f);
            float maxH = canvasH * safeRatioH * 0.90f;

            // Main big scrollable modal windows (ChestWindow & AEDriveBayWindow are managed by InventoryUI.DualWindowContainer!)
            string[] bigModalNames =
            {
                "BuildWindow", "SkillWindow", "NetworkWindow", "UpgradeWindow", "AETerminalWindow"
            };
            for (int i = 0; i < bigModalNames.Length; i++)
            {
                var go = FindInactiveOrActiveByName(rootCanvas, bigModalNames[i]);
                if (go == null) continue;
                var rt = go.GetComponent<RectTransform>();
                if (rt == null) continue;

                bool isSkillWindow = string.Equals(bigModalNames[i], "SkillWindow", StringComparison.Ordinal);
                bool isCenterAnchoredX = Mathf.Approximately(rt.anchorMin.x, rt.anchorMax.x);
                bool isCenterAnchoredY = Mathf.Approximately(rt.anchorMin.y, rt.anchorMax.y);
                if (!isSkillWindow && (!isCenterAnchoredX || !isCenterAnchoredY)) continue;

                // Ensure clean centered anchor inside SafeAreaRoot so top header & X button are NEVER pushed off-screen!
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;

                var rm = PortraitLayoutManager.GetMetrics();
                var compact = CompactWindowScaler.EnsureOn(go, isSkillWindow ? 484f : 496f, respectTopHud: true);
                rt.localScale = Vector3.one;
                if (go.activeInHierarchy && compact != null)
                {
                    compact.ApplyCompactNow();
                }
                else
                {
                    float targetW = CompactWindowScaler.ComputeCompactLogicalWidth(IsPortrait, canvasW * safeRatioW, isSkillWindow ? 484f : 496f);
                    float targetH = Mathf.Min(rm.usableHeight * 0.90f, Mathf.Round((IsPortrait ? 540f : 330f) * rm.uiUnit));
                    rt.sizeDelta = new Vector2(targetW, targetH);
                }
            }

            // Compact centered cards (SettingsCard, PauseCard): strictly within 460..500 pt compact ceiling (localScale = 1,1,1)
            string[] compactCards = { "SettingsCard", "PauseCard" };
            for (int i = 0; i < compactCards.Length; i++)
            {
                var go = FindInactiveOrActiveByName(rootCanvas, compactCards[i]);
                if (go == null) continue;
                var rt = go.GetComponent<RectTransform>();
                if (rt == null || !Mathf.Approximately(rt.anchorMin.x, rt.anchorMax.x)) continue;
                float wantW = compactCards[i] == "SettingsCard" ? 484f : 464f;
                rt.localScale = Vector3.one;
                var rm = PortraitLayoutManager.GetMetrics();
                var csc = CompactWindowScaler.EnsureOn(go, wantW, respectTopHud: true);
                if (go.activeInHierarchy && csc != null) csc.ApplyCompactNow();
                else rt.sizeDelta = new Vector2(CompactWindowScaler.ComputeCompactLogicalWidth(IsPortrait, canvasW * safeRatioW, wantW), Mathf.Min(Mathf.Round(360f * rm.uiUnit), maxH));
            }

            // Clamp all modal windows strictly inside SafeArea below top HUD bar via ResponsiveUIScaler
            ResponsiveUIScaler.EnsureInstance().ClampStandaloneModalWindows();
        }

        private static GameObject FindInactiveOrActiveByName(Transform root, string targetName)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                if (c.name == targetName) return c.gameObject;
                var f = FindInactiveOrActiveByName(c, targetName);
                if (f != null) return f;
            }
            return null;
        }
    }
}
