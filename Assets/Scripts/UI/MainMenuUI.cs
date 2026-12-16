using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Dedicated Responsive Main Menu Architect for Cubic Tycoon World:
    /// - Houses MainMenuSafeAreaContainer strictly inside Screen.safeArea (clears Dynamic Island & iOS Home bar).
    /// - Dynamically recalculates layout in Awake(), OnEnable(), OnRectTransformDimensionsChange(),
    ///   on orientation/window resize, and on UIScaleManager.OnUIScaleChanged (instant Portrait <-> Landscape switch!).
    /// - Portrait (iPhone 16e vertical — Screen.width < Screen.height):
    ///   * Logo & Title centered in upper third (86% SafeArea width, never clipped).
    ///   * Wide vertical touch button column (84% SafeArea width, >= 72pt physical height, Spacing = 16pt,
    ///     bold BestFit 18..28pt labels with crisp black Outline).
    /// - Landscape & PC (Screen.width >= Screen.height):
    ///   * Compact Logo & Title at top (<= 28% screen height so buttons are never crushed).
    ///   * Ergonomic centered button column (380..460px+ scaled width, >= 64px height, Spacing = 14px),
    ///     fitting 100% on-screen with zero scrolling and zero overlap.
    /// - Harmonized Nano Banana 3 cel-shaded frames & clean OPTIONS -> Display Scale modal integration.
    /// </summary>
    [DisallowMultipleComponent]
    public class MainMenuUI : MonoBehaviour
    {
        public static MainMenuUI Instance { get; private set; }

        [Header("References (Auto-Resolved)")]
        public MainMenuController controller;
        public RectTransform safeAreaContainer; // MainMenuSafeAreaContainer
        public RectTransform headerContainer;   // Logo + Title + Subtitle group
        public RectTransform logoRect;
        public Text titleText;
        public Text subtitleText;
        public RectTransform buttonsContainer;  // VerticalLayoutGroup of action buttons
        public Button continueButton;
        public Text continueSummaryText;
        public Button newGameButton;
        public Button optionsButton;
        public Text versionFooterText;

        [Header("Nano Banana 3 Button Sprites")]
        public Sprite primaryButtonSprite;   // UI_Button_Primary
        public Sprite secondaryButtonSprite; // UI_Button_Secondary

        public bool IsPortraitMode { get; private set; }
        public float LastButtonWidth { get; private set; }
        public float LastButtonHeight { get; private set; }
        public float LastHeaderHeightRatio { get; private set; }

        private Vector2Int _lastScreen;
        private Rect _lastSafeArea;
        private Vector2 _lastSafeContainerSize;
        private bool _structureNormalized;
        private bool _layoutDirty;
        private int _pendingTextRefreshFrames;

        public static MainMenuUI EnsureOn(GameObject mainMenuRoot)
        {
            if (mainMenuRoot == null) return null;
            var ui = mainMenuRoot.GetComponent<MainMenuUI>();
            if (ui == null) ui = mainMenuRoot.AddComponent<MainMenuUI>();
            return ui;
        }

        private void Awake()
        {
            Instance = this;
            ResolveReferences();
            NormalizeStructure();
            ApplyResponsiveLayout();
        }

        private void OnEnable()
        {
            Instance = this;
            ResolveReferences();
            NormalizeStructure();
            UIScaleManager.OnUIScaleChanged += HandleUIScaleChanged;
            ApplyResponsiveLayout();
        }

        private void OnDisable()
        {
            UIScaleManager.OnUIScaleChanged -= HandleUIScaleChanged;
        }

        private void RefreshAllMenuTextMeshes()
        {
            var texts = GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                var t = texts[i];
                if (t == null) continue;
                t.SetVerticesDirty();
                t.SetLayoutDirty();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void OnRectTransformDimensionsChange()
        {
            // Defer layout rebuild cleanly to LateUpdate (never call Canvas.ForceUpdateCanvases inside OnRectTransformDimensionsChange!)
            _layoutDirty = true;
        }

        private void LateUpdate()
        {
            if (!gameObject.activeInHierarchy) return;

            bool screenChanged = Screen.width != _lastScreen.x ||
                                 Screen.height != _lastScreen.y ||
                                 Screen.safeArea != _lastSafeArea;
            Vector2 curSafeSz = safeAreaContainer != null ? safeAreaContainer.rect.size : Vector2.zero;
            bool rectChanged = Mathf.Abs(curSafeSz.x - _lastSafeContainerSize.x) > 1f ||
                               Mathf.Abs(curSafeSz.y - _lastSafeContainerSize.y) > 1f;

            if (_layoutDirty || screenChanged || rectChanged)
            {
                _layoutDirty = false;
                ApplyResponsiveLayout();
                _pendingTextRefreshFrames = 2;
            }
            else if (_pendingTextRefreshFrames > 0)
            {
                _pendingTextRefreshFrames--;
                if (_pendingTextRefreshFrames == 0)
                    ForceRebindAllMenuTexts();
            }
        }

        private void ForceRebindAllMenuTexts()
        {
            var texts = GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                var t = texts[i];
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                t.enabled = false;
                t.enabled = true;
            }
        }

        private void HandleUIScaleChanged(UIScaleManager _)
        {
            if (isActiveAndEnabled)
                ApplyResponsiveLayout();
        }

        private void ResolveReferences()
        {
            if (controller == null)
                controller = FindAnyObjectByType<MainMenuController>(FindObjectsInactive.Include);

            if (safeAreaContainer == null)
            {
                var t = transform.Find("MainMenuSafeAreaContainer") ?? transform.Find("MainMenuSafeArea");
                if (t != null)
                {
                    t.name = "MainMenuSafeAreaContainer";
                    safeAreaContainer = t as RectTransform;
                }
            }

            if (controller != null)
            {
                if (logoRect == null) logoRect = controller.logoRect;
                if (continueButton == null) continueButton = controller.continueButton;
                if (continueSummaryText == null) continueSummaryText = controller.continueSummaryText;
                if (newGameButton == null) newGameButton = controller.newGameButton;
                if (optionsButton == null) optionsButton = controller.mainSettingsButton;
            }

            if (safeAreaContainer != null)
            {
                if (titleText == null) titleText = FindChildByName(safeAreaContainer, "TitleText")?.GetComponent<Text>();
                if (subtitleText == null) subtitleText = FindChildByName(safeAreaContainer, "SubtitleText")?.GetComponent<Text>();
                if (versionFooterText == null) versionFooterText = FindChildByName(safeAreaContainer, "VersionFooter")?.GetComponent<Text>();
                if (headerContainer == null) headerContainer = FindChildByName(safeAreaContainer, "HeaderBlock") as RectTransform;
                if (buttonsContainer == null) buttonsContainer = FindChildByName(safeAreaContainer, "ButtonsColumn") as RectTransform;
            }

            // Borrow Nano Banana 3 button sprites from existing buttons if not assigned
            if (primaryButtonSprite == null && newGameButton != null)
                primaryButtonSprite = newGameButton.GetComponent<Image>()?.sprite;
            if (secondaryButtonSprite == null && optionsButton != null)
                secondaryButtonSprite = optionsButton.GetComponent<Image>()?.sprite;
        }

        /// <summary>
        /// Cleans up legacy fixed-pixel CenterColumn into a structured 3-part responsive hierarchy inside
        /// MainMenuSafeAreaContainer: [HeaderBlock (Logo + Title + Subtitle)], [ButtonsColumn (VLG)], [VersionFooter].
        /// Preserves all existing MainMenuController button references & onClick bindings cleanly!
        /// </summary>
        public void NormalizeStructure()
        {
            if (_structureNormalized) return;
            ResolveReferences();
            if (safeAreaContainer == null) return;

            _structureNormalized = true;

            // Ensure SafeAreaFitter is strictly active on MainMenuSafeAreaContainer
            var fitter = safeAreaContainer.GetComponent<SafeAreaFitter>();
            if (fitter == null) fitter = safeAreaContainer.gameObject.AddComponent<SafeAreaFitter>();
            fitter.ApplySafeArea();

            // Ensure PanoramaBackground covers full screen cleanly without distortion
            var bg = transform.Find("PanoramaBackground") as RectTransform;
            if (bg != null)
            {
                bg.anchorMin = Vector2.zero;
                bg.anchorMax = Vector2.one;
                bg.offsetMin = new Vector2(-36f, -18f);
                bg.offsetMax = new Vector2(36f, 18f);
                var bgImg = bg.GetComponent<Image>();
                if (bgImg != null) bgImg.preserveAspect = false;
            }

            // Create clean HeaderBlock (Logo + Title + Subtitle) directly under MainMenuSafeAreaContainer
            if (headerContainer == null)
            {
                var hGo = new GameObject("HeaderBlock", typeof(RectTransform));
                hGo.transform.SetParent(safeAreaContainer, false);
                headerContainer = hGo.GetComponent<RectTransform>();
            }
            headerContainer.anchorMin = new Vector2(0.5f, 1f);
            headerContainer.anchorMax = new Vector2(0.5f, 1f);
            headerContainer.pivot = new Vector2(0.5f, 1f);

            // Reparent Logo, TitleText, SubtitleText cleanly into HeaderBlock
            if (logoRect != null) logoRect.SetParent(headerContainer, false);
            if (titleText != null) titleText.transform.SetParent(headerContainer, false);
            if (subtitleText != null) subtitleText.transform.SetParent(headerContainer, false);

            // Create clean ButtonsColumn (VerticalLayoutGroup) directly under MainMenuSafeAreaContainer
            if (buttonsContainer == null)
            {
                var bGo = new GameObject("ButtonsColumn", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
                bGo.transform.SetParent(safeAreaContainer, false);
                buttonsContainer = bGo.GetComponent<RectTransform>();
            }
            buttonsContainer.anchorMin = new Vector2(0.5f, 0.5f);
            buttonsContainer.anchorMax = new Vector2(0.5f, 0.5f);
            buttonsContainer.pivot = new Vector2(0.5f, 0.5f);

            var bvlg = buttonsContainer.GetComponent<VerticalLayoutGroup>();
            if (bvlg == null) bvlg = buttonsContainer.gameObject.AddComponent<VerticalLayoutGroup>();
            bvlg.childAlignment = TextAnchor.UpperCenter;
            bvlg.childControlWidth = true;
            bvlg.childControlHeight = true;
            bvlg.childForceExpandWidth = true;
            bvlg.childForceExpandHeight = false;

            var bCsf = buttonsContainer.GetComponent<ContentSizeFitter>();
            if (bCsf == null) bCsf = buttonsContainer.gameObject.AddComponent<ContentSizeFitter>();
            bCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            bCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Reparent Buttons & ContinueSummary cleanly in exact vertical order
            if (continueButton != null)
            {
                continueButton.transform.SetParent(buttonsContainer, false);
                continueButton.transform.SetSiblingIndex(0);
                StyleActionButton(continueButton, primaryButtonSprite, "JOUER / CONTINUER", new Color(0.16f, 0.78f, 0.36f, 1f));
            }
            if (continueSummaryText != null)
            {
                continueSummaryText.transform.SetParent(buttonsContainer, false);
                continueSummaryText.transform.SetSiblingIndex(1);
                StyleSummaryText(continueSummaryText);
            }
            if (newGameButton != null)
            {
                newGameButton.transform.SetParent(buttonsContainer, false);
                StyleActionButton(newGameButton, primaryButtonSprite, "NOUVELLE PARTIE", new Color(0.96f, 0.64f, 0.14f, 1f));
            }
            if (optionsButton != null)
            {
                optionsButton.transform.SetParent(buttonsContainer, false);
                StyleActionButton(optionsButton, secondaryButtonSprite, "OPTIONS D'AFFICHAGE", new Color(0.18f, 0.54f, 0.88f, 1f));
            }

            // Remove empty legacy CenterColumn if present so there are zero stray/duplicate containers!
            var oldCenter = safeAreaContainer.Find("CenterColumn");
            if (oldCenter != null && oldCenter.childCount == 0)
            {
                Destroy(oldCenter.gameObject);
            }

            // Style Title & Subtitle with crisp black Outline
            if (titleText != null)
            {
                titleText.text = "CUBIC TYCOON WORLD";
                titleText.fontStyle = FontStyle.Bold;
                titleText.alignment = TextAnchor.MiddleCenter;
                titleText.color = new Color(1.0f, 0.97f, 0.84f, 1f);
                titleText.resizeTextForBestFit = false;
                titleText.fontSize = 36;
                titleText.horizontalOverflow = HorizontalWrapMode.Overflow;
                titleText.verticalOverflow = VerticalWrapMode.Overflow;
                EnsureOutline(titleText.gameObject, new Color(0f, 0f, 0f, 0.98f), new Vector2(2.6f, -2.6f));
            }

            if (subtitleText != null)
            {
                subtitleText.text = "OPEN WORLD INDUSTRIEL  •  60 FPS iPHONE 16e & PC";
                subtitleText.fontStyle = FontStyle.Bold;
                subtitleText.alignment = TextAnchor.MiddleCenter;
                subtitleText.color = new Color(0.78f, 0.94f, 1.0f, 0.96f);
                subtitleText.resizeTextForBestFit = false;
                subtitleText.fontSize = 18;
                subtitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
                subtitleText.verticalOverflow = VerticalWrapMode.Overflow;
                EnsureOutline(subtitleText.gameObject, new Color(0f, 0f, 0f, 0.92f), new Vector2(1.5f, -1.5f));
            }

            // Crisp bottom version footer inside SafeArea
            if (versionFooterText == null)
            {
                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                var vGo = new GameObject("VersionFooter", typeof(RectTransform), typeof(Text));
                vGo.transform.SetParent(safeAreaContainer, false);
                versionFooterText = vGo.GetComponent<Text>();
                versionFooterText.font = font;
                versionFooterText.fontStyle = FontStyle.Bold;
                versionFooterText.alignment = TextAnchor.MiddleCenter;
                versionFooterText.color = new Color(0.84f, 0.92f, 1.0f, 0.86f);
                versionFooterText.raycastTarget = false;
                versionFooterText.resizeTextForBestFit = false;
                versionFooterText.fontSize = 15;
                EnsureOutline(vGo, new Color(0f, 0f, 0f, 0.88f), new Vector2(1.2f, -1.2f));
            }
            versionFooterText.text = "v0.54  •  Cubic Tycoon World  •  iPhone 16e & PC";
            var vRt = versionFooterText.rectTransform;
            vRt.anchorMin = new Vector2(0.05f, 0f);
            vRt.anchorMax = new Vector2(0.95f, 0f);
            vRt.pivot = new Vector2(0.5f, 0f);
            vRt.anchoredPosition = new Vector2(0f, 10f);
            vRt.sizeDelta = new Vector2(0f, 28f);
        }

        private void StyleActionButton(Button btn, Sprite sprite, string labelText, Color fallbackColor)
        {
            if (btn == null) return;

            var img = btn.GetComponent<Image>();
            if (img != null)
            {
                if (sprite != null)
                {
                    img.sprite = sprite;
                    img.type = Image.Type.Sliced;
                    img.pixelsPerUnitMultiplier = 2.0f;
                    img.color = Color.white;
                }
                else
                {
                    img.color = fallbackColor;
                }
            }

            if (btn.GetComponent<LayoutElement>() == null)
                btn.gameObject.AddComponent<LayoutElement>();
            if (btn.GetComponent<TactileButtonPunch>() == null)
                btn.gameObject.AddComponent<TactileButtonPunch>();

            var txt = btn.GetComponentInChildren<Text>(true);
            if (txt != null)
            {
                txt.text = labelText;
                txt.fontStyle = FontStyle.Bold;
                txt.alignment = TextAnchor.MiddleCenter;
                txt.color = Color.white;
                txt.resizeTextForBestFit = false;
                txt.fontSize = 24;
                txt.horizontalOverflow = HorizontalWrapMode.Overflow;
                txt.verticalOverflow = VerticalWrapMode.Overflow;
                var trt = txt.rectTransform;
                trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
                trt.offsetMin = new Vector2(16f, 6f); trt.offsetMax = new Vector2(-16f, -6f);
                EnsureOutline(txt.gameObject, new Color(0f, 0f, 0f, 0.98f), new Vector2(2.2f, -2.2f));
            }
        }

        private void StyleSummaryText(Text txt)
        {
            if (txt == null) return;
            var le = txt.GetComponent<LayoutElement>();
            if (le == null) le = txt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 26f;
            le.preferredHeight = 30f;

            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = new Color(0.86f, 0.98f, 0.84f, 0.96f);
            txt.resizeTextForBestFit = false;
            txt.fontSize = 16;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            EnsureOutline(txt.gameObject, new Color(0f, 0f, 0f, 0.92f), new Vector2(1.5f, -1.5f));
        }

        private static void EnsureOutline(GameObject go, Color col, Vector2 dist)
        {
            var o = go.GetComponent<Outline>();
            if (o == null) o = go.AddComponent<Outline>();
            o.effectColor = col;
            o.effectDistance = dist;
        }

        /// <summary>
        /// Refreshes primary play button text cleanly when save exists vs fresh game, then re-applies layout.
        /// </summary>
        public void OnSaveStateRefreshed(bool hasSave)
        {
            NormalizeStructure();
            if (newGameButton != null)
            {
                var lbl = newGameButton.GetComponentInChildren<Text>(true);
                if (lbl != null)
                    lbl.text = hasSave ? "NOUVELLE PARTIE" : "JOUER";
            }
            ApplyResponsiveLayout();
        }

        /// <summary>
        /// Dynamically adapts Main Menu layout for:
        /// - Portrait (iPhone 16e vertical): Logo in upper third (86% SafeArea width), wide buttons (84% width, >=72pt height, 16pt spacing).
        /// - Landscape & PC: Compact Logo <= 28% screen height, centered ergonomic buttons (380..460px+, >=64px height, 14px spacing).
        /// </summary>
        public void ApplyResponsiveLayout()
        {
            ResolveReferences();
            if (!_structureNormalized) NormalizeStructure();
            if (safeAreaContainer == null || headerContainer == null || buttonsContainer == null) return;

            var fitter = safeAreaContainer.GetComponent<SafeAreaFitter>();
            if (fitter != null) fitter.ApplySafeArea();

            Canvas.ForceUpdateCanvases();

            _lastScreen = new Vector2Int(Screen.width, Screen.height);
            _lastSafeArea = Screen.safeArea;

            Vector2 safeSz = safeAreaContainer.rect.size;
            if (safeSz.x < 100f || safeSz.y < 100f)
                safeSz = new Vector2(Mathf.Max(390f, Screen.width), Mathf.Max(390f, Screen.height));
            _lastSafeContainerSize = safeSz;

            float safeW = safeSz.x;
            float safeH = safeSz.y;
            IsPortraitMode = Screen.width < Screen.height;

            var bvlg = buttonsContainer.GetComponent<VerticalLayoutGroup>();

            if (IsPortraitMode)
            {
                // Exact physical scale mapping 390pt iPhone 16e Portrait -> live Canvas logical units
                float ptScale = Mathf.Clamp(safeW / 390f, 1.0f, 3.2f);

                // 1. HEADER / LOGO in upper third (86% SafeArea width!)
                float headerW = safeW * 0.86f;
                float topPad = Mathf.Max(24f, safeH * 0.045f);
                float maxHeaderH = safeH * 0.34f;

                float logoSz = Mathf.Clamp(Mathf.Min(headerW * 0.46f, maxHeaderH * 0.56f), 110f, 360f);
                float titleH = Mathf.Clamp(52f * ptScale * 0.72f, 44f, maxHeaderH * 0.24f);
                float subH   = Mathf.Clamp(22f * ptScale * 0.72f, 22f, maxHeaderH * 0.11f);
                float totalHeaderH = logoSz + 16f + titleH + 10f + subH;

                headerContainer.anchorMin = new Vector2(0.5f, 1f);
                headerContainer.anchorMax = new Vector2(0.5f, 1f);
                headerContainer.pivot = new Vector2(0.5f, 1f);
                headerContainer.sizeDelta = new Vector2(headerW, totalHeaderH);
                headerContainer.anchoredPosition = new Vector2(0f, -topPad);

                PositionHeaderChildrenStacked(headerW, logoSz, titleH, subH);
                if (titleText != null) titleText.fontSize = Mathf.RoundToInt(Mathf.Clamp(headerW * 0.068f, 24f, 44f));
                if (subtitleText != null) subtitleText.fontSize = Mathf.RoundToInt(Mathf.Clamp(headerW * 0.028f, 13f, 22f));
                LastHeaderHeightRatio = totalHeaderH / Mathf.Max(1f, safeH);

                // 2. WIDE PORTRAIT BUTTON COLUMN (84% SafeArea width, >= 72pt physical height, 16pt spacing!)
                float btnW = safeW * 0.84f;
                float spacing = Mathf.Round(16f * ptScale);
                float desiredBtnH = Mathf.Round(72f * ptScale);

                // Ensure buttons + summary stay 100% inside SafeArea below HeaderBlock & above VersionFooter
                float bottomClear = 48f * Mathf.Clamp(ptScale * 0.65f, 1f, 1.8f);
                float availButtonsH = Mathf.Max(220f, safeH - topPad - totalHeaderH - bottomClear - 28f);
                int activeBtnCount = CountActiveButtons();
                bool hasSummary = continueSummaryText != null && continueSummaryText.gameObject.activeSelf;
                float summaryH = hasSummary ? Mathf.Round(26f * ptScale * 0.78f) : 0f;
                int gapCount = Mathf.Max(0, activeBtnCount + (hasSummary ? 1 : 0) - 1);
                float maxBtnH = (availButtonsH - summaryH - gapCount * spacing) / Mathf.Max(1, activeBtnCount);
                float btnH = Mathf.Clamp(desiredBtnH, 72f, Mathf.Max(72f, maxBtnH));

                if (bvlg != null) bvlg.spacing = spacing;
                int btnFont = Mathf.RoundToInt(Mathf.Clamp(btnH * 0.24f, 20f, 34f));

                ApplyButtonMetrics(continueButton, btnW, btnH, btnFont);
                ApplyButtonMetrics(newGameButton,  btnW, btnH, btnFont);
                ApplyButtonMetrics(optionsButton,  btnW, btnH, btnFont);
                if (continueSummaryText != null && continueSummaryText.GetComponent<LayoutElement>() is LayoutElement sLe)
                {
                    sLe.minHeight = summaryH;
                    sLe.preferredHeight = summaryH;
                    continueSummaryText.fontSize = Mathf.Clamp(btnFont - 8, 14, 24);
                }

                buttonsContainer.anchorMin = new Vector2(0.5f, 0.5f);
                buttonsContainer.anchorMax = new Vector2(0.5f, 0.5f);
                buttonsContainer.pivot = new Vector2(0.5f, 0.5f);
                buttonsContainer.sizeDelta = new Vector2(btnW, buttonsContainer.sizeDelta.y);
                LayoutRebuilder.ForceRebuildLayoutImmediate(buttonsContainer);

                // Center ButtonsColumn cleanly in the vertical band between HeaderBlock bottom and VersionFooter top!
                float bandTop = safeH * 0.5f - topPad - totalHeaderH - 18f;
                float bandBot = -safeH * 0.5f + bottomClear;
                float centerY = (bandTop + bandBot) * 0.5f;
                float halfColH = buttonsContainer.rect.height * 0.5f;
                if (centerY + halfColH > bandTop) centerY = bandTop - halfColH;
                if (centerY - halfColH < bandBot) centerY = bandBot + halfColH;
                buttonsContainer.anchoredPosition = new Vector2(0f, centerY);

                LastButtonWidth = btnW;
                LastButtonHeight = btnH;
            }
            else
            {
                // LANDSCAPE & PC (iPhone 16e 844x390, PC 1920x1080 & narrow windowed)
                bool isMobileLandscape = Application.isMobilePlatform ||
                                         Mathf.Min(Screen.width, Screen.height) <= 520 ||
                                         (safeW / Mathf.Max(1f, safeH)) >= 2.02f;
                float lsScale = isMobileLandscape ? Mathf.Clamp(safeH / 390f, 1.0f, 2.4f) : 1.0f;

                float topPad = Mathf.Clamp(safeH * 0.04f, 14f, 38f);

                // 1. COMPACT HEADER <= 28% OF SCREEN HEIGHT (horizontal lockup: Logo left + Title/Subtitle right!)
                float maxHeaderH = safeH * 0.27f;
                float headerW = Mathf.Clamp(safeW * 0.72f, Mathf.Min(safeW * 0.90f, 480f), isMobileLandscape ? 1180f : 860f);
                float logoSz = Mathf.Clamp(maxHeaderH * 0.84f, 68f, 195f);
                float totalHeaderH = Mathf.Min(maxHeaderH, logoSz + 8f);

                headerContainer.anchorMin = new Vector2(0.5f, 1f);
                headerContainer.anchorMax = new Vector2(0.5f, 1f);
                headerContainer.pivot = new Vector2(0.5f, 1f);
                headerContainer.sizeDelta = new Vector2(headerW, totalHeaderH);
                headerContainer.anchoredPosition = new Vector2(0f, -topPad);

                PositionHeaderChildrenHorizontal(headerW, totalHeaderH, logoSz);
                if (titleText != null) titleText.fontSize = Mathf.RoundToInt(Mathf.Clamp(totalHeaderH * 0.28f, 22f, 40f));
                if (subtitleText != null) subtitleText.fontSize = Mathf.RoundToInt(Mathf.Clamp(totalHeaderH * 0.13f, 12f, 18f));
                LastHeaderHeightRatio = totalHeaderH / Mathf.Max(1f, safeH);

                // 2. CENTERED ACTION BUTTONS (PC: 380..460px, Mobile Landscape: scaled ergonomic width, >=64px height, 14px spacing)
                float maxAllowedW = safeW * 0.84f;
                float btnW = isMobileLandscape
                    ? Mathf.Clamp(420f * lsScale * 0.82f, 380f, Mathf.Min(safeW * 0.52f, 820f))
                    : Mathf.Clamp(Mathf.Lerp(400f, 460f, Mathf.InverseLerp(720f, 1600f, safeW)), 380f, Mathf.Min(460f, maxAllowedW));
                if (maxAllowedW < btnW) btnW = maxAllowedW;

                float bottomClear = Mathf.Clamp(safeH * 0.06f, 34f, 56f);
                float availButtonsH = Mathf.Max(200f, safeH - topPad - totalHeaderH - bottomClear - 24f);
                int activeBtnCount = CountActiveButtons();
                bool hasSummary = continueSummaryText != null && continueSummaryText.gameObject.activeSelf;
                float summaryH = hasSummary ? Mathf.Round(26f * Mathf.Clamp(lsScale * 0.72f, 1f, 1.5f)) : 0f;
                float spacing = Mathf.Round(14f * Mathf.Clamp(lsScale * 0.72f, 1f, 1.5f));
                int gapCount = Mathf.Max(0, activeBtnCount + (hasSummary ? 1 : 0) - 1);

                float desiredBtnH = isMobileLandscape ? Mathf.Round(66f * lsScale * 0.82f) : 78f;
                float maxFitBtnH = (availButtonsH - summaryH - gapCount * spacing) / Mathf.Max(1, activeBtnCount);
                float btnH = Mathf.Clamp(Mathf.Min(desiredBtnH, maxFitBtnH), 64f, Mathf.Max(64f, maxFitBtnH));
                if (maxFitBtnH < 64f)
                {
                    spacing = 10f;
                    btnH = Mathf.Max(56f, (availButtonsH - summaryH - gapCount * spacing) / Mathf.Max(1, activeBtnCount));
                }

                if (bvlg != null) bvlg.spacing = spacing;
                int btnFont = Mathf.RoundToInt(Mathf.Clamp(btnH * 0.34f, 18f, 28f));

                ApplyButtonMetrics(continueButton, btnW, btnH, btnFont);
                ApplyButtonMetrics(newGameButton,  btnW, btnH, btnFont);
                ApplyButtonMetrics(optionsButton,  btnW, btnH, btnFont);
                if (continueSummaryText != null && continueSummaryText.GetComponent<LayoutElement>() is LayoutElement sLe)
                {
                    sLe.minHeight = summaryH;
                    sLe.preferredHeight = summaryH;
                    continueSummaryText.fontSize = Mathf.Clamp(btnFont - 7, 13, 18);
                }

                buttonsContainer.anchorMin = new Vector2(0.5f, 0.5f);
                buttonsContainer.anchorMax = new Vector2(0.5f, 0.5f);
                buttonsContainer.pivot = new Vector2(0.5f, 0.5f);
                buttonsContainer.sizeDelta = new Vector2(btnW, buttonsContainer.sizeDelta.y);
                LayoutRebuilder.ForceRebuildLayoutImmediate(buttonsContainer);

                float bandTop = safeH * 0.5f - topPad - totalHeaderH - 12f;
                float bandBot = -safeH * 0.5f + bottomClear;
                float centerY = (bandTop + bandBot) * 0.5f;
                float halfColH = buttonsContainer.rect.height * 0.5f;
                if (centerY + halfColH > bandTop) centerY = bandTop - halfColH;
                if (centerY - halfColH < bandBot) centerY = bandBot + halfColH;
                buttonsContainer.anchoredPosition = new Vector2(0f, centerY);

                LastButtonWidth = btnW;
                LastButtonHeight = btnH;
            }

            if (versionFooterText != null)
            {
                var vrt = versionFooterText.rectTransform;
                vrt.anchoredPosition = new Vector2(0f, IsPortraitMode ? 14f : 8f);
                vrt.sizeDelta = new Vector2(0f, IsPortraitMode ? 32f : 24f);
            }

            RefreshAllMenuTextMeshes();
            Canvas.ForceUpdateCanvases();
        }

        private void PositionHeaderChildrenStacked(float headerW, float logoSz, float titleH, float subH)
        {
            if (logoRect != null)
            {
                logoRect.anchorMin = new Vector2(0.5f, 1f);
                logoRect.anchorMax = new Vector2(0.5f, 1f);
                logoRect.pivot = new Vector2(0.5f, 1f);
                logoRect.sizeDelta = new Vector2(logoSz, logoSz);
                logoRect.anchoredPosition = Vector2.zero;
            }
            if (titleText != null)
            {
                var trt = titleText.rectTransform;
                trt.anchorMin = new Vector2(0.5f, 1f);
                trt.anchorMax = new Vector2(0.5f, 1f);
                trt.pivot = new Vector2(0.5f, 1f);
                trt.sizeDelta = new Vector2(headerW, titleH);
                trt.anchoredPosition = new Vector2(0f, -(logoSz + 14f));
                titleText.alignment = TextAnchor.MiddleCenter;
            }
            if (subtitleText != null)
            {
                var srt = subtitleText.rectTransform;
                srt.anchorMin = new Vector2(0.5f, 1f);
                srt.anchorMax = new Vector2(0.5f, 1f);
                srt.pivot = new Vector2(0.5f, 1f);
                srt.sizeDelta = new Vector2(headerW, subH);
                srt.anchoredPosition = new Vector2(0f, -(logoSz + 14f + titleH + 8f));
                subtitleText.alignment = TextAnchor.MiddleCenter;
            }
        }

        private void PositionHeaderChildrenHorizontal(float headerW, float headerH, float logoSz)
        {
            float gap = 18f;
            float textW = Mathf.Max(220f, headerW - logoSz - gap);
            float totalLockupW = logoSz + gap + textW;
            float leftStart = -totalLockupW * 0.5f;

            if (logoRect != null)
            {
                logoRect.anchorMin = new Vector2(0.5f, 0.5f);
                logoRect.anchorMax = new Vector2(0.5f, 0.5f);
                logoRect.pivot = new Vector2(0.5f, 0.5f);
                logoRect.sizeDelta = new Vector2(logoSz, logoSz);
                logoRect.anchoredPosition = new Vector2(leftStart + logoSz * 0.5f, 0f);
            }

            float textCenterX = leftStart + logoSz + gap + textW * 0.5f;
            float titleH = headerH * 0.54f;
            float subH = headerH * 0.26f;

            if (titleText != null)
            {
                var trt = titleText.rectTransform;
                trt.anchorMin = new Vector2(0.5f, 0.5f);
                trt.anchorMax = new Vector2(0.5f, 0.5f);
                trt.pivot = new Vector2(0.5f, 0.5f);
                trt.sizeDelta = new Vector2(textW, titleH);
                trt.anchoredPosition = new Vector2(textCenterX, headerH * 0.14f);
                titleText.alignment = TextAnchor.MiddleLeft;
            }
            if (subtitleText != null)
            {
                var srt = subtitleText.rectTransform;
                srt.anchorMin = new Vector2(0.5f, 0.5f);
                srt.anchorMax = new Vector2(0.5f, 0.5f);
                srt.pivot = new Vector2(0.5f, 0.5f);
                srt.sizeDelta = new Vector2(textW, subH);
                srt.anchoredPosition = new Vector2(textCenterX, -headerH * 0.24f);
                subtitleText.alignment = TextAnchor.MiddleLeft;
            }
        }

        private int CountActiveButtons()
        {
            int c = 0;
            if (continueButton != null && continueButton.gameObject.activeSelf) c++;
            if (newGameButton != null && newGameButton.gameObject.activeSelf) c++;
            if (optionsButton != null && optionsButton.gameObject.activeSelf) c++;
            return Mathf.Max(1, c);
        }

        private static void ApplyButtonMetrics(Button btn, float width, float height, int fontSize)
        {
            if (btn == null) return;
            var le = btn.GetComponent<LayoutElement>();
            if (le == null) le = btn.gameObject.AddComponent<LayoutElement>();
            le.minWidth = Mathf.Min(280f, width);
            le.preferredWidth = width;
            le.minHeight = height;
            le.preferredHeight = height;

            var rt = btn.GetComponent<RectTransform>();
            if (rt != null) rt.sizeDelta = new Vector2(width, height);

            var txt = btn.GetComponentInChildren<Text>(true);
            if (txt != null)
            {
                txt.resizeTextForBestFit = false;
                txt.fontSize = Mathf.Clamp(fontSize, 18, 34);
            }
        }

        private static Transform FindChildByName(Transform root, string targetName)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                if (c.name == targetName) return c;
                var f = FindChildByName(c, targetName);
                if (f != null) return f;
            }
            return null;
        }
    }
}
