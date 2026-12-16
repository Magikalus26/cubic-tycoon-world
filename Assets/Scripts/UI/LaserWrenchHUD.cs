using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Dedicated ergonomic touch bar shown automatically whenever the player holds the LaserWrench
    /// (iPhone 16e Portrait & Landscape safe above the Hotbar, plus PC keyboard shortcuts):
    /// 1. RELIER           (PC: Left Click / F) -> Select Point A (yellow halo) -> Click Point B (<= 24m) to Link / Unlink
    /// 2. RÉCUPÉRER LASER  (Orange/Cyan, shown when aiming a LaserNode; PC: R / Middle-Click / Right-Click tap) -> Cuts all links & returns node + cards to inventory
    /// 3. MODE : ENTRÉE    (Orange, PC: 1 / E) -> Exclusively sets aimed LaserNode to INSERT (Orange)
    /// 4. MODE : SORTIE    (Blue Cyan, PC: 2 / T) -> Exclusively sets aimed LaserNode to EXTRACT (Cyan)
    /// </summary>
    public class LaserWrenchHUD : MonoBehaviour
    {
        public static LaserWrenchHUD Instance { get; private set; }

        public GameObject barRoot;
        public Button linkButton;
        public Button retrieveButton;
        public Button insertModeButton;
        public Button extractModeButton;
        public Text linkButtonLabel;
        public Text retrieveButtonLabel;
        public Text statusHintText;

        private PlayerMining _mining;
        private bool _built;

        public static LaserWrenchHUD EnsureOnSafeArea(PlayerMining mining)
        {
            if (Instance != null)
            {
                Instance._mining = mining;
                return Instance;
            }
            Instance = FindAnyObjectByType<LaserWrenchHUD>(FindObjectsInactive.Include);
            if (Instance != null)
            {
                Instance._mining = mining;
                return Instance;
            }

            var hud = FindAnyObjectByType<MobileTouchHUD>(FindObjectsInactive.Include);
            Transform parent = hud != null ? hud.transform : FindAnyObjectByType<Canvas>()?.transform;
            if (parent == null) return null;

            var go = new GameObject("LaserWrenchHudBar", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var comp = go.AddComponent<LaserWrenchHUD>();
            comp._mining = mining;
            comp.BuildUI();
            return comp;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void BuildUI()
        {
            if (_built) return;
            _built = true;
            barRoot = gameObject;

            var rt = GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 152f);
            rt.sizeDelta = new Vector2(610f, 110f);

            var bg = gameObject.AddComponent<Image>();
            bg.color = new Color(0.05f, 0.09f, 0.16f, 0.86f);
            bg.raycastTarget = false;
            var bgOut = gameObject.AddComponent<Outline>();
            bgOut.effectColor = new Color(0.18f, 0.86f, 1.0f, 0.78f);
            bgOut.effectDistance = new Vector2(2.5f, -2.5f);

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // Top mini status line inside bar
            var hintGo = new GameObject("StatusHint", typeof(RectTransform), typeof(Text));
            hintGo.transform.SetParent(transform, false);
            var hRt = hintGo.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 1f);
            hRt.anchorMax = new Vector2(1f, 1f);
            hRt.pivot = new Vector2(0.5f, 1f);
            hRt.anchoredPosition = new Vector2(0f, -4f);
            hRt.sizeDelta = new Vector2(-16f, 24f);
            statusHintText = hintGo.GetComponent<Text>();
            statusHintText.font = font;
            statusHintText.fontSize = 15;
            statusHintText.fontStyle = FontStyle.Bold;
            statusHintText.alignment = TextAnchor.MiddleCenter;
            statusHintText.color = new Color(0.84f, 0.96f, 1.0f, 1f);
            statusHintText.text = "CLÉ LASER — Visez un Nœud Laser";
            statusHintText.raycastTarget = false;

            // Row of 3 ergonomic buttons
            var rowGo = new GameObject("ButtonsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            rowGo.transform.SetParent(transform, false);
            var rRt = rowGo.GetComponent<RectTransform>();
            rRt.anchorMin = new Vector2(0f, 0f);
            rRt.anchorMax = new Vector2(1f, 1f);
            rRt.offsetMin = new Vector2(10f, 8f);
            rRt.offsetMax = new Vector2(-10f, -30f);
            var hlg = rowGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            (linkButton, linkButtonLabel) = CreateActionBtn(
                rowGo.transform, "Btn_LaserLink", "RELIER\n[Clic]",
                new Color(0.92f, 0.72f, 0.14f, 1f), new Color(0.04f, 0.06f, 0.10f, 0.95f), font,
                () => _mining?.LaserWrenchLinkAction());

            // Dedicated quick-retrieve button (vivid orange/cyan) shown right next to Link when aiming a LaserNode!
            (retrieveButton, retrieveButtonLabel) = CreateActionBtn(
                rowGo.transform, "Btn_LaserRetrieve", "RÉCUPÉRER\nLASER [R]",
                new Color(0.96f, 0.42f, 0.10f, 1f), new Color(0.18f, 0.96f, 1.00f, 1f), font,
                () => _mining?.LaserWrenchRetrieveAction());
            retrieveButton.gameObject.SetActive(false);

            (insertModeButton, _) = CreateActionBtn(
                rowGo.transform, "Btn_LaserInsert", "MODE : ENTRÉE\n[1 / E]",
                new Color(0.92f, 0.48f, 0.14f, 1f), new Color(0.04f, 0.06f, 0.10f, 0.95f), font,
                () => _mining?.LaserWrenchSetMode(LaserNodeMode.Insert));

            (extractModeButton, _) = CreateActionBtn(
                rowGo.transform, "Btn_LaserExtract", "MODE : SORTIE\n[2 / T]",
                new Color(0.10f, 0.74f, 0.95f, 1f), new Color(0.04f, 0.06f, 0.10f, 0.95f), font,
                () => _mining?.LaserWrenchSetMode(LaserNodeMode.Extract));

            gameObject.SetActive(false);
        }

        private static (Button, Text) CreateActionBtn(Transform parent, string name, string label, Color bgCol, Color outlineCol, Font font, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline), typeof(TactileButtonPunch));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = bgCol;
            var outline = go.GetComponent<Outline>();
            outline.effectColor = outlineCol;
            outline.effectDistance = new Vector2(2.5f, -2.5f);

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);

            var tGo = new GameObject("Label", typeof(RectTransform), typeof(Text), typeof(Outline));
            tGo.transform.SetParent(go.transform, false);
            var tRt = tGo.GetComponent<RectTransform>();
            tRt.anchorMin = Vector2.zero;
            tRt.anchorMax = Vector2.one;
            tRt.offsetMin = new Vector2(4f, 2f);
            tRt.offsetMax = new Vector2(-4f, -2f);
            var txt = tGo.GetComponent<Text>();
            txt.font = font;
            txt.text = label;
            txt.fontSize = 17;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.resizeTextForBestFit = true;
            txt.resizeTextMinSize = 12;
            txt.resizeTextMaxSize = 18;
            txt.color = Color.white;
            txt.raycastTarget = false;
            var tOut = tGo.GetComponent<Outline>();
            tOut.effectColor = new Color(0f, 0f, 0f, 0.90f);
            tOut.effectDistance = new Vector2(1.5f, -1.5f);

            return (btn, txt);
        }

        public void UpdateState(bool visible, LaserNode aimedNode, LaserNode selectedPointA)
        {
            if (barRoot == null) return;
            if (barRoot.activeSelf != visible)
                barRoot.SetActive(visible);
            if (!visible) return;

            bool showRetrieve = aimedNode != null;
            if (retrieveButton != null && retrieveButton.gameObject.activeSelf != showRetrieve)
                retrieveButton.gameObject.SetActive(showRetrieve);

            bool isPortrait = Screen.height > Screen.width;
            var rt = barRoot.GetComponent<RectTransform>();
            if (rt != null)
            {
                // Keep bar compact and strictly within SafeArea in Portrait & Landscape (even with 4 buttons visible!)
                var parentRt = rt.parent as RectTransform;
                float parentW = parentRt != null && parentRt.rect.width > 100f ? parentRt.rect.width : 640f;
                float desiredW = isPortrait ? (showRetrieve ? 590f : 540f) : (showRetrieve ? 700f : 610f);
                float clampedW = Mathf.Min(desiredW, parentW * 0.94f);
                rt.anchoredPosition = new Vector2(0f, isPortrait ? 156f : 138f);
                rt.sizeDelta = new Vector2(clampedW, 110f);
            }

            if (linkButtonLabel != null)
            {
                linkButtonLabel.text = selectedPointA != null
                    ? "RELIER → B\n[Clic]"
                    : "SÉLECT. A\n[Clic]";
            }

            if (statusHintText != null)
            {
                if (selectedPointA != null && aimedNode != null && aimedNode != selectedPointA)
                {
                    float d = Vector3.Distance(selectedPointA.EmitterWorldPos, aimedNode.EmitterWorldPos);
                    bool already = LaserLogisticsManager.Instance != null && LaserLogisticsManager.Instance.AreLinked(selectedPointA, aimedNode);
                    statusHintText.text = already
                        ? $"DÉJA RELIÉ ({d:F1}m) — Appuyez sur RELIER pour couper"
                        : (d <= LaserLogisticsManager.MAX_LASER_RANGE
                            ? $"PRÊT À RELIER ({d:F1}m) → {aimedNode.HostDisplayName}"
                            : $"TROP LOIN ({d:F1}m > 24m) — Posez un relais !");
                    statusHintText.color = d <= LaserLogisticsManager.MAX_LASER_RANGE
                        ? new Color(0.45f, 1.0f, 0.65f)
                        : new Color(1.0f, 0.42f, 0.32f);
                }
                else if (selectedPointA != null)
                {
                    statusHintText.text = $"POINT A SÉLECTIONNÉ ({selectedPointA.HostDisplayName}) — Visez le nœud cible";
                    statusHintText.color = new Color(1.0f, 0.92f, 0.32f);
                }
                else if (aimedNode != null)
                {
                    statusHintText.text = aimedNode.GetInteractionPrompt();
                    statusHintText.color = aimedNode.GetModeColor();
                }
                else
                {
                    statusHintText.text = "CLÉ LASER — Visez un Nœud Laser (Entrée / Sortie / Relier)";
                    statusHintText.color = new Color(0.84f, 0.96f, 1.0f);
                }
            }
        }
    }
}
