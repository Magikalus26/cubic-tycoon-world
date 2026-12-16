using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Display Options Section embedded cleanly inside the shared Settings modal (accessible from BOTH
    /// Main Menu -> PARAMÈTRES and In-Game Pause Menu -> PARAMÈTRES):
    /// - 4 wide cel-shaded tactile buttons: AUTO | PETIT | MOYEN | GRAND (highlighted with Build_Tab_Selected)
    /// - Live detected mode readout ("Mode actif : Automatique (Détecté : Mobile Paysage - Grand)")
    /// - Live interactive preview mini-card (CopperIngot icon + "8/4" counter + sample text) updating immediately!
    /// </summary>
    public class DisplayOptionsPanel : MonoBehaviour
    {
        public Button[] modeButtons = new Button[4]; // 0:Auto, 1:Petit, 2:Moyen, 3:Grand
        public Image[] modeBackgrounds = new Image[4];
        public Outline[] modeOutlines = new Outline[4];
        public Text activeStatusText;

        // Live preview widgets
        public RectTransform previewCardRect;
        public Text previewTitleText;
        public Text previewDescText;
        public RectTransform previewPillRect;
        public RectTransform previewIconRect;
        public Image previewIconImage;
        public Text previewCountText;

        private Sprite _tabNormalSprite;
        private Sprite _tabSelectedSprite;
        private Sprite _cardNormalSprite;
        private bool _built;

        private static readonly string[] ModeLabels = { "AUTO", "PETIT", "MOYEN", "GRAND" };
        private static readonly Color ActiveFallbackCol = new Color(0.98f, 0.72f, 0.14f, 1f);
        private static readonly Color IdleFallbackCol   = new Color(0.16f, 0.24f, 0.38f, 0.96f);
        private static readonly Color ActiveOutlineCol  = new Color(0.20f, 0.94f, 1.00f, 1f);

        public static DisplayOptionsPanel EnsureInSettings(GameObject settingsPanelRoot)
        {
            if (settingsPanelRoot == null) return null;
            var existing = settingsPanelRoot.GetComponentInChildren<DisplayOptionsPanel>(true);
            if (existing != null) return existing;

            // Find the inner card inside settingsPanelRoot
            Transform cardRoot = settingsPanelRoot.transform.childCount > 0
                ? settingsPanelRoot.transform.GetChild(0)
                : settingsPanelRoot.transform;

            // Keep SettingsCard width responsive & strictly guarded by PortraitWidthGuard!
            var cardRt = cardRoot as RectTransform;
            if (cardRt != null)
            {
                cardRt.sizeDelta = new Vector2(Mathf.Min(cardRt.sizeDelta.x > 100f ? cardRt.sizeDelta.x : 700f, 700f), Mathf.Max(cardRt.sizeDelta.y, 640f));
                PortraitWidthGuard.EnsureOn(cardRoot.gameObject, 700f, respectTopHud: false);
            }

            var vlg = cardRoot.GetComponent<VerticalLayoutGroup>();
            if (vlg != null)
            {
                vlg.spacing = 12f;
                vlg.padding = new RectOffset(28, 28, 22, 22);
                vlg.childAlignment = TextAnchor.UpperCenter;
            }

            var hostGo = new GameObject("DisplayOptionsSection", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            hostGo.transform.SetParent(cardRoot, false);
            // Insert right after the Settings title header (index 1) so it's prominently visible!
            hostGo.transform.SetSiblingIndex(Mathf.Min(1, cardRoot.childCount - 1));
            var hostRt = hostGo.GetComponent<RectTransform>();
            hostRt.sizeDelta = new Vector2(660f, 232f);

            var panel = hostGo.AddComponent<DisplayOptionsPanel>();
            panel.BuildUI();
            return panel;
        }

        private void OnEnable()
        {
            UIScaleManager.OnUIScaleChanged += HandleScaleChanged;
            RefreshVisuals();
        }

        private void OnDisable()
        {
            UIScaleManager.OnUIScaleChanged -= HandleScaleChanged;
        }

        private void BuildUI()
        {
            if (_built) return;
            _built = true;

            // Borrow Nano Banana 3 9-slice sprites cleanly from BuildMenuManager if present
            var bm = FindAnyObjectByType<BuildMenuManager>(FindObjectsInactive.Include);
            if (bm != null)
            {
                _tabNormalSprite = bm.tabNormalSprite;
                _tabSelectedSprite = bm.tabSelectedSprite;
                _cardNormalSprite = bm.cardNormalSprite;
            }

            var vlg = GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 10f;
            vlg.padding = new RectOffset(12, 12, 10, 10);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var secBg = gameObject.AddComponent<Image>();
            secBg.color = new Color(0.06f, 0.11f, 0.20f, 0.88f);
            secBg.raycastTarget = false;
            var secOut = gameObject.AddComponent<Outline>();
            secOut.effectColor = new Color(0.18f, 0.72f, 0.96f, 0.65f);
            secOut.effectDistance = new Vector2(2f, -2f);

            var secLe = GetComponent<LayoutElement>();
            secLe.minWidth = 260f;
            secLe.preferredWidth = 640f;
            secLe.flexibleWidth = 1f;
            secLe.minHeight = 210f;
            secLe.preferredHeight = 224f;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // Section Title
            var titleGo = new GameObject("Header", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            titleGo.transform.SetParent(transform, false);
            var titleTxt = titleGo.GetComponent<Text>();
            titleTxt.font = font;
            titleTxt.text = "OPTIONS D'AFFICHAGE — TAILLE DE L'INTERFACE";
            titleTxt.fontSize = 18;
            titleTxt.resizeTextForBestFit = true;
            titleTxt.resizeTextMinSize = 12;
            titleTxt.resizeTextMaxSize = 18;
            titleTxt.fontStyle = FontStyle.Bold;
            titleTxt.alignment = TextAnchor.MiddleCenter;
            titleTxt.color = new Color(0.32f, 0.94f, 1.0f, 1f);
            titleTxt.raycastTarget = false;
            titleGo.GetComponent<LayoutElement>().preferredHeight = 26f;

            // Row of 4 wide cel-shaded tactile buttons: AUTO | PETIT | MOYEN | GRAND
            var rowGo = new GameObject("ModeButtonsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            rowGo.transform.SetParent(transform, false);
            var hlg = rowGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            var rowLe = rowGo.GetComponent<LayoutElement>();
            rowLe.minHeight = 56f;
            rowLe.preferredHeight = 58f;

            for (int i = 0; i < 4; i++)
            {
                int capturedIdx = i;
                var bGo = new GameObject($"Btn_UISize_{ModeLabels[i]}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline), typeof(TactileButtonPunch));
                bGo.transform.SetParent(rowGo.transform, false);

                var bImg = bGo.GetComponent<Image>();
                if (_tabNormalSprite != null)
                {
                    bImg.sprite = _tabNormalSprite;
                    bImg.type = Image.Type.Sliced;
                    bImg.pixelsPerUnitMultiplier = 2.6f;
                    bImg.color = Color.white;
                }
                else
                {
                    bImg.color = IdleFallbackCol;
                }

                var bOut = bGo.GetComponent<Outline>();
                bOut.effectColor = ActiveOutlineCol;
                bOut.effectDistance = new Vector2(3f, -3f);
                bOut.enabled = false;

                var btn = bGo.GetComponent<Button>();
                btn.targetGraphic = bImg;
                btn.onClick.AddListener(() => OnSelectMode((UISizeMode)capturedIdx));

                var lblGo = new GameObject("Label", typeof(RectTransform), typeof(Text), typeof(Outline));
                lblGo.transform.SetParent(bGo.transform, false);
                var lRt = lblGo.GetComponent<RectTransform>();
                lRt.anchorMin = Vector2.zero;
                lRt.anchorMax = Vector2.one;
                lRt.offsetMin = new Vector2(4f, 2f);
                lRt.offsetMax = new Vector2(-4f, -2f);
                var lbl = lblGo.GetComponent<Text>();
                lbl.font = font;
                lbl.text = ModeLabels[i];
                lbl.fontSize = 19;
                lbl.fontStyle = FontStyle.Bold;
                lbl.alignment = TextAnchor.MiddleCenter;
                lbl.resizeTextForBestFit = true;
                lbl.resizeTextMinSize = 13;
                lbl.resizeTextMaxSize = 20;
                lbl.color = Color.white;
                lbl.raycastTarget = false;
                var lOut = lblGo.GetComponent<Outline>();
                lOut.effectColor = new Color(0f, 0f, 0f, 0.9f);
                lOut.effectDistance = new Vector2(1.5f, -1.5f);

                modeButtons[i] = btn;
                modeBackgrounds[i] = bImg;
                modeOutlines[i] = bOut;
            }

            // Live detected status text
            var statusGo = new GameObject("ActiveStatusText", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            statusGo.transform.SetParent(transform, false);
            activeStatusText = statusGo.GetComponent<Text>();
            activeStatusText.font = font;
            activeStatusText.fontSize = 15;
            activeStatusText.fontStyle = FontStyle.Bold;
            activeStatusText.alignment = TextAnchor.MiddleCenter;
            activeStatusText.color = new Color(0.98f, 0.90f, 0.42f, 1f);
            activeStatusText.raycastTarget = false;
            statusGo.GetComponent<LayoutElement>().preferredHeight = 24f;

            // Live Recipe Preview Mini-Card (shows CopperIngot icon + 8/4 badge + sample text scaling live!)
            var prevGo = new GameObject("LivePreviewCard", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            prevGo.transform.SetParent(transform, false);
            previewCardRect = prevGo.GetComponent<RectTransform>();
            var prevImg = prevGo.GetComponent<Image>();
            if (_cardNormalSprite != null)
            {
                prevImg.sprite = _cardNormalSprite;
                prevImg.type = Image.Type.Sliced;
                prevImg.pixelsPerUnitMultiplier = 2.2f;
                prevImg.color = Color.white;
            }
            else
            {
                prevImg.color = new Color(0.11f, 0.16f, 0.27f, 0.95f);
            }
            prevImg.raycastTarget = false;

            var pHlg = prevGo.GetComponent<HorizontalLayoutGroup>();
            pHlg.padding = new RectOffset(14, 14, 8, 8);
            pHlg.spacing = 12f;
            pHlg.childAlignment = TextAnchor.MiddleLeft;
            pHlg.childControlWidth = false;
            pHlg.childControlHeight = false;

            var pLe = prevGo.GetComponent<LayoutElement>();
            pLe.minHeight = 76f;
            pLe.preferredHeight = 84f;

            // Preview info column
            var infoGo = new GameObject("Info", typeof(RectTransform), typeof(VerticalLayoutGroup));
            infoGo.transform.SetParent(prevGo.transform, false);
            var infoRt = infoGo.GetComponent<RectTransform>();
            infoRt.sizeDelta = new Vector2(430f, 68f);
            var infoVlg = infoGo.GetComponent<VerticalLayoutGroup>();
            infoVlg.spacing = 4f;
            infoVlg.childControlWidth = true;
            infoVlg.childControlHeight = true;
            infoVlg.childForceExpandWidth = true;
            infoVlg.childForceExpandHeight = false;

            var ptGo = new GameObject("Title", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            ptGo.transform.SetParent(infoGo.transform, false);
            previewTitleText = ptGo.GetComponent<Text>();
            previewTitleText.font = font;
            previewTitleText.text = "Aperçu en direct — Nœud Laser";
            previewTitleText.fontSize = 18;
            previewTitleText.fontStyle = FontStyle.Bold;
            previewTitleText.color = Color.white;
            previewTitleText.raycastTarget = false;
            ptGo.GetComponent<LayoutElement>().preferredHeight = 24f;

            var pdGo = new GameObject("Desc", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            pdGo.transform.SetParent(infoGo.transform, false);
            previewDescText = pdGo.GetComponent<Text>();
            previewDescText.font = font;
            previewDescText.text = "Exemple de texte, icône et compteur redimensionnés";
            previewDescText.fontSize = 13;
            previewDescText.color = new Color(0.76f, 0.86f, 0.98f, 1f);
            previewDescText.raycastTarget = false;
            pdGo.GetComponent<LayoutElement>().preferredHeight = 20f;

            // Preview Ingredient Pill (CopperIngot icon + 8/4)
            var pillGo = new GameObject("PreviewPill", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
            pillGo.transform.SetParent(prevGo.transform, false);
            previewPillRect = pillGo.GetComponent<RectTransform>();
            previewPillRect.sizeDelta = new Vector2(126f, 38f);
            pillGo.GetComponent<Image>().color = new Color(0.06f, 0.14f, 0.22f, 0.95f);
            var pillHlg = pillGo.GetComponent<HorizontalLayoutGroup>();
            pillHlg.padding = new RectOffset(8, 10, 4, 4);
            pillHlg.spacing = 8f;
            pillHlg.childAlignment = TextAnchor.MiddleCenter;
            pillHlg.childControlWidth = false;
            pillHlg.childControlHeight = false;

            var icoGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            icoGo.transform.SetParent(pillGo.transform, false);
            previewIconRect = icoGo.GetComponent<RectTransform>();
            previewIconRect.sizeDelta = new Vector2(28f, 28f);
            previewIconImage = icoGo.GetComponent<Image>();
            previewIconImage.preserveAspect = true;
            previewIconImage.raycastTarget = false;
            var iconDb = ResourceIconDatabase.FindOrGet();
            if (iconDb != null) previewIconImage.sprite = iconDb.GetSprite(ResourceType.CopperIngot);

            var cntGo = new GameObject("Count", typeof(RectTransform), typeof(Text));
            cntGo.transform.SetParent(pillGo.transform, false);
            cntGo.GetComponent<RectTransform>().sizeDelta = new Vector2(64f, 30f);
            previewCountText = cntGo.GetComponent<Text>();
            previewCountText.font = font;
            previewCountText.text = "<color=#6BFF8E>8/4</color>";
            previewCountText.fontSize = 16;
            previewCountText.fontStyle = FontStyle.Bold;
            previewCountText.supportRichText = true;
            previewCountText.alignment = TextAnchor.MiddleLeft;
            previewCountText.raycastTarget = false;

            RefreshVisuals();
        }

        private void OnSelectMode(UISizeMode mode)
        {
            UIScaleManager.EnsureInstance().SetSizeMode(mode, saveToPrefs: true);
            RefreshVisuals();
        }

        private void HandleScaleChanged(UIScaleManager mgr)
        {
            RefreshVisuals();
        }

        public void RefreshVisuals()
        {
            var mgr = UIScaleManager.EnsureInstance();
            int activeIdx = (int)mgr.SelectedMode;

            for (int i = 0; i < 4; i++)
            {
                bool active = i == activeIdx;
                if (modeBackgrounds[i] != null)
                {
                    if (_tabSelectedSprite != null && _tabNormalSprite != null)
                    {
                        modeBackgrounds[i].sprite = active ? _tabSelectedSprite : _tabNormalSprite;
                        modeBackgrounds[i].color = Color.white;
                    }
                    else
                    {
                        modeBackgrounds[i].color = active ? ActiveFallbackCol : IdleFallbackCol;
                    }
                    modeBackgrounds[i].transform.localScale = active ? new Vector3(1.05f, 1.05f, 1f) : Vector3.one;
                }
                if (modeOutlines[i] != null)
                    modeOutlines[i].enabled = active;
            }

            if (activeStatusText != null)
                activeStatusText.text = mgr.ActiveStatusDescription;

            // Live-scale preview card elements so the user sees the EXACT size change immediately!
            float icoSz = mgr.PillIconSize;
            float pillH = mgr.PillHeight;
            if (previewIconRect != null) previewIconRect.sizeDelta = new Vector2(icoSz, icoSz);
            if (previewPillRect != null) previewPillRect.sizeDelta = new Vector2(icoSz + 84f, pillH);
            if (previewCountText != null) previewCountText.fontSize = mgr.PillFontSize;
            if (previewTitleText != null) previewTitleText.fontSize = mgr.CardTitleFontSize;
            if (previewDescText != null) previewDescText.fontSize = mgr.CardDescFontSize;

            var pLe = previewCardRect != null ? previewCardRect.GetComponent<LayoutElement>() : null;
            if (pLe != null)
            {
                float h = Mathf.Max(78f, pillH + 54f);
                pLe.minHeight = h;
                pLe.preferredHeight = h;
            }
        }
    }
}
