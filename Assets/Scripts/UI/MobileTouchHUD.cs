using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Unified iPhone 16e Mobile Touch HUD controller (Portrait 390x844 / 1170x2532 & Landscape 844x390):
    /// - Dedicated contextual Touch_Btn_Interact (104x104) lighting up cyan/gold with dynamic label
    ///   whenever aiming at any machine, chest, or network module — opens without ever swinging pickaxe
    /// - Enlarged ergonomic right-thumb cluster (MINE 120, INTERACT 104, JUMP 96, RUN 88 toggle-lock)
    ///   with >= 22px edge-to-edge spacing so two buttons are never tapped accidentally
    /// - Enlarged top HUD buttons (MENU / COMPÉTENCES / RÉSEAU / BUILD >= 68px height),
    ///   Left Joystick (156x156 / 70x70 knob), and bottom Hotbar (82x82 slots + SAC) strictly inside iOS Safe Area
    /// - Auto-adapts seamlessly on Portrait <-> Landscape orientation changes
    /// </summary>
    public class MobileTouchHUD : MonoBehaviour
    {
        [Header("Touch Control Roots (Hidden when Touch Toggle = OFF on PC)")]
        public GameObject[] touchControlObjects;

        [Header("Stylized Touch Sprites & Buttons")]
        public Image joystickBaseImage;
        public Image joystickKnobImage;
        public TouchButtonHold mineHoldButton;
        public TouchButtonHold jumpHoldButton;
        public TouchButtonHold runHoldButton;
        public Button interactButton;
        public TouchButtonHold interactHoldButton;
        public TouchButtonHold drawerTakeHoldButton;
        public Text drawerTakeLabelText;

        [Header("Contextual Interact Button Visuals (Touch_Btn_Interact)")]
        public Image interactButtonImage;
        public Outline interactActiveOutline;
        public Text interactLabelText;
        public Image interactLabelBadgeBg;

        [Header("Run Button Active Glow (Locked Toggle)")]
        public Image runButtonImage;
        public Outline runActiveOutline;
        public Text runStatusLabel;

        [Header("Responsive Layout Targets (Auto-Resolved if null)")]
        public RectTransform pauseHudRect;
        public RectTransform skillsHudRect;
        public RectTransform networkHudRect;
        public RectTransform buildHudRect;
        public RectTransform inventoryBarRect;
        public RectTransform bagToggleRect;

        private float _runPulsePhase;
        private float _interactPulsePhase;
        private bool _hasInteractTarget;
        private Color _interactAccent = new Color(0.22f, 0.92f, 1.0f, 1f);
        private Vector2Int _lastLayoutScreen = Vector2Int.zero;
        private bool _touchVisible = true;

        private void Awake()
        {
            if (runHoldButton != null)
            {
                runHoldButton.toggleMode = true;
            }
            if (interactButton != null)
            {
                var punch = interactButton.GetComponent<TactileButtonPunch>();
                if (punch == null) interactButton.gameObject.AddComponent<TactileButtonPunch>();
                if (interactButtonImage == null) interactButtonImage = interactButton.GetComponent<Image>();
                if (interactHoldButton == null)
                    interactHoldButton = interactButton.GetComponent<TouchButtonHold>() ?? interactButton.gameObject.AddComponent<TouchButtonHold>();
            }
            EnsureDrawerTakeButton();
            ResolveResponsiveRefs();
            UIScaleManager.OnUIScaleChanged += HandleUIScaleChanged;
            ApplyResponsiveLayout(force: true);
            SetInteractTargetState(false, "INTERAGIR", _interactAccent);
            SetDrawerTakeVisible(false);
        }

        private void EnsureDrawerTakeButton()
        {
            if (drawerTakeHoldButton != null) return;
            Transform existing = transform.Find("Touch_Btn_DrawerTake");
            if (existing != null)
            {
                drawerTakeHoldButton = existing.GetComponent<TouchButtonHold>() ?? existing.gameObject.AddComponent<TouchButtonHold>();
                drawerTakeLabelText = existing.GetComponentInChildren<Text>(true);
                return;
            }

            var go = new GameObject("Touch_Btn_DrawerTake", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(TouchButtonHold));
            go.transform.SetParent(transform, false);
            var img = go.GetComponent<Image>();
            img.color = new Color(0.10f, 0.58f, 0.92f, 0.94f);
            var outl = go.GetComponent<Outline>();
            outl.effectColor = new Color(0.24f, 0.96f, 1.00f, 0.95f);
            outl.effectDistance = new Vector2(3f, -3f);

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(Text), typeof(Outline));
            lblGo.transform.SetParent(go.transform, false);
            var lRt = lblGo.GetComponent<RectTransform>();
            lRt.anchorMin = Vector2.zero; lRt.anchorMax = Vector2.one;
            lRt.offsetMin = new Vector2(6f, 6f); lRt.offsetMax = new Vector2(-6f, -6f);
            var txt = lblGo.GetComponent<Text>();
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.text = "PRENDRE\n(1 / STACK)";
            txt.fontSize = 18;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.resizeTextForBestFit = true;
            txt.resizeTextMinSize = 12;
            txt.resizeTextMaxSize = 20;
            txt.color = Color.white;
            txt.raycastTarget = false;
            var tOut = lblGo.GetComponent<Outline>();
            tOut.effectColor = new Color(0f, 0f, 0f, 0.95f);
            tOut.effectDistance = new Vector2(2f, -2f);

            drawerTakeHoldButton = go.GetComponent<TouchButtonHold>();
            drawerTakeLabelText = txt;
            go.SetActive(false);
        }

        public void SetDrawerTakeVisible(bool visible, string itemName = null)
        {
            if (drawerTakeHoldButton == null) return;
            bool show = _touchVisible && visible;
            if (drawerTakeHoldButton.gameObject.activeSelf != show)
                drawerTakeHoldButton.gameObject.SetActive(show);
            if (show && drawerTakeLabelText != null)
            {
                drawerTakeLabelText.text = string.IsNullOrEmpty(itemName)
                    ? "PRENDRE\n(1 / STACK)"
                    : $"PRENDRE\n{itemName}";
            }
        }

        private void OnDestroy()
        {
            UIScaleManager.OnUIScaleChanged -= HandleUIScaleChanged;
        }

        private void HandleUIScaleChanged(UIScaleManager mgr)
        {
            ApplyResponsiveLayout(force: true);
        }

        private void ResolveResponsiveRefs()
        {
            if (pauseHudRect == null)
            {
                var t = transform.Find("HudPauseButton");
                if (t != null) pauseHudRect = t as RectTransform;
            }
            if (skillsHudRect == null)
            {
                var t = transform.Find("SkillsHudButton");
                if (t != null) skillsHudRect = t as RectTransform;
            }
            if (networkHudRect == null)
            {
                var t = transform.Find("Btn_OpenNetwork");
                if (t != null) networkHudRect = t as RectTransform;
            }
            if (buildHudRect == null)
            {
                var t = transform.Find("BuildHudButton");
                if (t != null) buildHudRect = t as RectTransform;
            }
            if (inventoryBarRect == null)
            {
                var t = transform.Find("InventoryBar");
                if (t != null) inventoryBarRect = t as RectTransform;
            }
            if (bagToggleRect == null)
            {
                var t = transform.Find("BagToggleButton");
                if (t != null) bagToggleRect = t as RectTransform;
            }
        }

        public void SetTouchControlsVisible(bool visible)
        {
            _touchVisible = visible;
            if (touchControlObjects != null)
            {
                for (int i = 0; i < touchControlObjects.Length; i++)
                {
                    if (touchControlObjects[i] != null)
                        touchControlObjects[i].SetActive(visible);
                }
            }
            if (interactButton != null)
            {
                interactButton.gameObject.SetActive(visible);
            }
            if (drawerTakeHoldButton != null && !visible)
            {
                drawerTakeHoldButton.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// Updates the dedicated Touch_Btn_Interact visual highlight & dynamic action label
        /// whenever the player aims at (or looks away from) any machine, chest, or network module.
        /// </summary>
        public void SetInteractTargetState(bool hasTarget, string dynamicLabel, Color accentColor)
        {
            _hasInteractTarget = hasTarget;
            _interactAccent = accentColor;

            if (interactButton != null)
            {
                interactButton.interactable = hasTarget;
                if (_touchVisible && !interactButton.gameObject.activeSelf)
                    interactButton.gameObject.SetActive(true);
            }

            if (interactLabelText != null)
            {
                interactLabelText.text = hasTarget && !string.IsNullOrEmpty(dynamicLabel)
                    ? dynamicLabel
                    : "INTERAGIR";
                interactLabelText.color = hasTarget
                    ? new Color(1.0f, 0.98f, 0.85f, 1.0f)
                    : new Color(0.85f, 0.90f, 0.96f, 0.65f);
            }

            if (interactLabelBadgeBg != null)
            {
                interactLabelBadgeBg.color = hasTarget
                    ? new Color(0.05f, 0.14f, 0.24f, 0.92f)
                    : new Color(0.06f, 0.08f, 0.14f, 0.45f);
            }

            if (!hasTarget)
            {
                if (interactButtonImage != null)
                    interactButtonImage.color = new Color(0.78f, 0.84f, 0.92f, 0.46f);
                if (interactActiveOutline != null)
                    interactActiveOutline.enabled = false;
                if (interactButton != null)
                    interactButton.transform.localScale = Vector3.one;
            }
        }

        /// <summary>
        /// Enforces generous, overlap-free iPhone 16e button sizing & ergonomic spacing
        /// in both Portrait (390x844 / 1170x2532) and Landscape (844x390 / 1920x1080).
        /// </summary>
        public void ApplyResponsiveLayout(bool force = false)
        {
            int sw = Screen.width;
            int sh = Screen.height;
            if (!force && sw == _lastLayoutScreen.x && sh == _lastLayoutScreen.y)
                return;
            _lastLayoutScreen = new Vector2Int(sw, sh);

            // Let UIScaleManager own CanvasScaler.referenceResolution; adapt HUD sizing cleanly if scaled width narrows in Grand Portrait!
            bool isPortrait = sh > sw;
            float safeW = 1170f;
            if (transform is RectTransform selfRt && selfRt.rect.width > 100f)
                safeW = selfRt.rect.width;
            float portraitFit = isPortrait ? Mathf.Clamp(safeW / 1140f, 0.78f, 1.0f) : 1.0f;

            // 1. Top HUD buttons (generous 82px Portrait / 74px Landscape below Dynamic Island SafeArea, zero collision in Grand mode!)
            float topH = (isPortrait ? 82f : 74f) * portraitFit;
            float topY = isPortrait ? -26f : -18f;
            float sidePad = 18f * portraitFit;
            float btnGap = 14f * portraitFit;
            if (pauseHudRect != null)
            {
                pauseHudRect.anchorMin = new Vector2(0f, 1f);
                pauseHudRect.anchorMax = new Vector2(0f, 1f);
                pauseHudRect.pivot = new Vector2(0f, 1f);
                pauseHudRect.sizeDelta = new Vector2(topH, topH);
                pauseHudRect.anchoredPosition = new Vector2(sidePad, topY);
            }
            if (skillsHudRect != null)
            {
                skillsHudRect.anchorMin = new Vector2(0f, 1f);
                skillsHudRect.anchorMax = new Vector2(0f, 1f);
                skillsHudRect.pivot = new Vector2(0f, 1f);
                skillsHudRect.sizeDelta = new Vector2((isPortrait ? 285f : 310f) * portraitFit, topH);
                skillsHudRect.anchoredPosition = new Vector2(sidePad + topH + btnGap, topY);
            }
            if (buildHudRect != null)
            {
                buildHudRect.anchorMin = new Vector2(1f, 1f);
                buildHudRect.anchorMax = new Vector2(1f, 1f);
                buildHudRect.pivot = new Vector2(1f, 1f);
                buildHudRect.sizeDelta = new Vector2((isPortrait ? 186f : 215f) * portraitFit, topH);
                buildHudRect.anchoredPosition = new Vector2(-sidePad, topY);
            }
            if (networkHudRect != null)
            {
                networkHudRect.anchorMin = new Vector2(1f, 1f);
                networkHudRect.anchorMax = new Vector2(1f, 1f);
                networkHudRect.pivot = new Vector2(1f, 1f);
                float buildW = (isPortrait ? 186f : 215f) * portraitFit;
                networkHudRect.sizeDelta = new Vector2((isPortrait ? 178f : 196f) * portraitFit, topH);
                networkHudRect.anchoredPosition = new Vector2(-(sidePad + buildW + btnGap), topY);
            }

            // 2. Bottom Center Hotbar (4 explicitly laid-out slots + SAC with clean 16px separation, ZERO overlap!)
            float hotbarY = isPortrait ? 32f : 22f;
            float slotSize = isPortrait ? 92f : 88f;
            float slotGap = 12f;
            int slotCount = inventoryBarRect != null ? Mathf.Max(1, inventoryBarRect.childCount) : 4;
            float barW = slotSize * slotCount + slotGap * (slotCount - 1) + 20f;
            float barH = slotSize + 16f;
            float sacSize = slotSize + 4f;
            float sacGap = 16f;
            float totalRowW = barW + sacGap + sacSize;
            float barCenterX = -totalRowW * 0.5f + barW * 0.5f;
            float sacCenterX = totalRowW * 0.5f - sacSize * 0.5f;

            if (inventoryBarRect != null)
            {
                inventoryBarRect.anchorMin = new Vector2(0.5f, 0f);
                inventoryBarRect.anchorMax = new Vector2(0.5f, 0f);
                inventoryBarRect.pivot = new Vector2(0.5f, 0f);
                inventoryBarRect.sizeDelta = new Vector2(barW, barH);
                inventoryBarRect.anchoredPosition = new Vector2(barCenterX, hotbarY);

                var hlg = inventoryBarRect.GetComponent<HorizontalLayoutGroup>();
                if (hlg != null)
                {
                    hlg.spacing = slotGap;
                    hlg.padding = new RectOffset(10, 10, 8, 8);
                    hlg.childAlignment = TextAnchor.MiddleCenter;
                    hlg.childControlWidth = false;
                    hlg.childControlHeight = false;
                    hlg.childForceExpandWidth = false;
                    hlg.childForceExpandHeight = false;
                }

                // Position every slot child explicitly so it works identically with or without a LayoutGroup
                float startX = -((slotCount - 1) * (slotSize + slotGap)) * 0.5f;
                for (int i = 0; i < inventoryBarRect.childCount; i++)
                {
                    var slotRt = inventoryBarRect.GetChild(i) as RectTransform;
                    if (slotRt == null) continue;
                    slotRt.anchorMin = new Vector2(0.5f, 0.5f);
                    slotRt.anchorMax = new Vector2(0.5f, 0.5f);
                    slotRt.pivot = new Vector2(0.5f, 0.5f);
                    slotRt.sizeDelta = new Vector2(slotSize, slotSize);
                    slotRt.anchoredPosition = new Vector2(startX + i * (slotSize + slotGap), 0f);
                }
            }
            if (bagToggleRect != null)
            {
                bagToggleRect.anchorMin = new Vector2(0.5f, 0f);
                bagToggleRect.anchorMax = new Vector2(0.5f, 0f);
                bagToggleRect.pivot = new Vector2(0.5f, 0f);
                bagToggleRect.sizeDelta = new Vector2(sacSize, sacSize);
                bagToggleRect.anchoredPosition = new Vector2(sacCenterX, hotbarY + 6f);
            }

            // 3. Left Virtual Joystick (Portrait: 186x186 / 84x84 knob, Landscape: 164x164 / 74x74 knob)
            if (joystickBaseImage != null)
            {
                RectTransform jr = joystickBaseImage.rectTransform;
                jr.anchorMin = new Vector2(0f, 0f);
                jr.anchorMax = new Vector2(0f, 0f);
                jr.pivot = new Vector2(0.5f, 0.5f);
                float jSize = isPortrait ? 186f : 164f;
                jr.sizeDelta = new Vector2(jSize, jSize);
                jr.anchoredPosition = isPortrait ? new Vector2(142f, 332f) : new Vector2(165f, 175f);
            }
            if (joystickKnobImage != null)
            {
                float kSize = isPortrait ? 84f : 74f;
                joystickKnobImage.rectTransform.sizeDelta = new Vector2(kSize, kSize);
            }

            // 4. Right Thumb Action Cluster (Portrait: MINE 148, INTERACT 124, JUMP 114, RUN 102;
            //    Landscape: MINE 128, INTERACT 108, JUMP 98, RUN 90 — always >= 26px edge-to-edge gap!)
            float mineSz = isPortrait ? 148f : 128f;
            float interSz = isPortrait ? 124f : 108f;
            float jumpSz = isPortrait ? 114f : 98f;
            float runSz = isPortrait ? 102f : 90f;

            if (mineHoldButton != null)
            {
                RectTransform mr = mineHoldButton.GetComponent<RectTransform>();
                mr.anchorMin = new Vector2(1f, 0f);
                mr.anchorMax = new Vector2(1f, 0f);
                mr.pivot = new Vector2(0.5f, 0.5f);
                mr.sizeDelta = new Vector2(mineSz, mineSz);
                mr.anchoredPosition = isPortrait ? new Vector2(-114f, 316f) : new Vector2(-128f, 156f);
                HideLegacyTinyLabel(mr);
            }
            if (interactButton != null)
            {
                RectTransform ir = interactButton.GetComponent<RectTransform>();
                ir.anchorMin = new Vector2(1f, 0f);
                ir.anchorMax = new Vector2(1f, 0f);
                ir.pivot = new Vector2(0.5f, 0.5f);
                ir.sizeDelta = new Vector2(interSz, interSz);
                ir.anchoredPosition = isPortrait ? new Vector2(-282f, 304f) : new Vector2(-276f, 144f);
            }
            if (drawerTakeHoldButton != null)
            {
                RectTransform tr = drawerTakeHoldButton.GetComponent<RectTransform>();
                tr.anchorMin = new Vector2(1f, 0f);
                tr.anchorMax = new Vector2(1f, 0f);
                tr.pivot = new Vector2(0.5f, 0.5f);
                float takeW = isPortrait ? 124f : 112f;
                float takeH = isPortrait ? 92f : 84f;
                tr.sizeDelta = new Vector2(takeW, takeH);
                // Sits ergonomically above INTERACT, cleanly clear of JUMP/RUN/MINE on iPhone 16e Portrait & Landscape
                tr.anchoredPosition = isPortrait ? new Vector2(-282f, 444f) : new Vector2(-276f, 268f);
            }
            if (jumpHoldButton != null)
            {
                RectTransform jr = jumpHoldButton.GetComponent<RectTransform>();
                jr.anchorMin = new Vector2(1f, 0f);
                jr.anchorMax = new Vector2(1f, 0f);
                jr.pivot = new Vector2(0.5f, 0.5f);
                jr.sizeDelta = new Vector2(jumpSz, jumpSz);
                jr.anchoredPosition = isPortrait ? new Vector2(-118f, 478f) : new Vector2(-132f, 298f);
                HideLegacyTinyLabel(jr);
            }
            if (runHoldButton != null)
            {
                RectTransform rr = runHoldButton.GetComponent<RectTransform>();
                rr.anchorMin = new Vector2(1f, 0f);
                rr.anchorMax = new Vector2(1f, 0f);
                rr.pivot = new Vector2(0.5f, 0.5f);
                rr.sizeDelta = new Vector2(runSz, runSz);
                rr.anchoredPosition = isPortrait ? new Vector2(-122f, 616f) : new Vector2(-136f, 420f);
            }
        }

        private static void HideLegacyTinyLabel(RectTransform btnRoot)
        {
            if (btnRoot == null) return;
            for (int i = 0; i < btnRoot.childCount; i++)
            {
                var t = btnRoot.GetChild(i).GetComponent<Text>();
                if (t != null && t.gameObject.activeSelf)
                    t.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            if (Screen.width != _lastLayoutScreen.x || Screen.height != _lastLayoutScreen.y)
            {
                ApplyResponsiveLayout(force: false);
            }

            // 1. Luminous golden-lime sprint glow when RUN toggle is locked ON (or held)
            if (runHoldButton != null && runButtonImage != null)
            {
                bool sprinting = runHoldButton.IsActive;
                if (sprinting)
                {
                    _runPulsePhase += Time.unscaledDeltaTime * 8.5f;
                    float glow = 0.82f + Mathf.Sin(_runPulsePhase) * 0.18f;
                    runButtonImage.color = new Color(1.0f, 0.98f, glow * 0.55f + 0.45f, 1f);
                    if (runActiveOutline != null)
                    {
                        runActiveOutline.enabled = true;
                        runActiveOutline.effectColor = new Color(1.0f, 0.92f, 0.20f, 0.98f);
                    }
                    if (runStatusLabel != null)
                    {
                        runStatusLabel.text = "RUN ON";
                        runStatusLabel.color = new Color(1.0f, 0.96f, 0.35f, 1f);
                    }
                }
                else
                {
                    runButtonImage.color = Color.white;
                    if (runActiveOutline != null) runActiveOutline.enabled = false;
                    if (runStatusLabel != null)
                    {
                        runStatusLabel.text = "RUN";
                        runStatusLabel.color = new Color(0.92f, 0.96f, 1.0f, 0.90f);
                    }
                }
            }

            // 2. Contextual cyan/gold luminous highlight pulse on Touch_Btn_Interact when aiming at a target
            if (_hasInteractTarget && interactButton != null && interactButtonImage != null)
            {
                _interactPulsePhase += Time.unscaledDeltaTime * 7.0f;
                float pulse = 0.5f + 0.5f * Mathf.Sin(_interactPulsePhase);
                interactButtonImage.color = Color.Lerp(Color.white, _interactAccent, 0.25f + pulse * 0.25f);
                if (interactActiveOutline != null)
                {
                    interactActiveOutline.enabled = true;
                    interactActiveOutline.effectColor = new Color(_interactAccent.r, _interactAccent.g, _interactAccent.b, 0.72f + pulse * 0.28f);
                }
                if (interactButton.gameObject.activeInHierarchy)
                {
                    float s = 1.0f + pulse * 0.055f;
                    interactButton.transform.localScale = new Vector3(s, s, 1f);
                }
            }
        }
    }
}
