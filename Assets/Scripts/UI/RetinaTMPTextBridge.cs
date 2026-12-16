using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Upgrades any legacy UnityEngine.UI.Text into a razor-sharp Retina TextMeshProUGUI backed by
    /// CubicUI_Bold_SDF (Sampling 80, 1024x1024 uncompressed SDFAA, Outline 0.12 + subtle Underlay):
    /// - Keeps the original UnityEngine.UI.Text alive solely as a silent data holder (enabled = false,
    ///   zero legacy bitmap draw calls) so 100% of existing scripts keep updating .text/.color/.fontSize
    ///   with zero broken references.
    /// - Strips blurry legacy UnityEngine.UI.Outline / Shadow components.
    /// - Implements ILayoutElement delegating directly to TextMeshProUGUI so Vertical/HorizontalLayoutGroups
    ///   and ContentSizeFitters measure exact wrapped TMP bounds with zero clipping or cut-off sentences.
    /// </summary>
    [DisallowMultipleComponent]
    public class RetinaTMPTextBridge : MonoBehaviour, ILayoutElement
    {
        private static TMP_FontAsset _cachedFont;

        private Text _source;
        private TextMeshProUGUI _tmp;
        private RectTransform _tmpRt;

        private string _lastText;
        private Color _lastColor;
        private int _lastFontSize = -1;
        private TextAnchor _lastAlign = (TextAnchor)(-1);
        private FontStyle _lastStyle = (FontStyle)(-1);
        private bool _lastBestFit;
        private int _lastMinSize = -1;
        private int _lastMaxSize = -1;
        private bool _lastWrap;
        private bool _allowOverflow;
        private bool _initialized;

        public TextMeshProUGUI Tmp => _tmp;

        public static TMP_FontAsset GetRetinaFont()
        {
            if (_cachedFont != null) return _cachedFont;
            _cachedFont = Resources.Load<TMP_FontAsset>("Fonts/CubicUI_Bold_SDF");
            if (_cachedFont == null && TMP_Settings.instance != null)
                _cachedFont = TMP_Settings.defaultFontAsset;
            return _cachedFont;
        }

        public static RetinaTMPTextBridge Upgrade(Text uiText, bool wrap = true, bool allowOverflow = false)
        {
            if (uiText == null) return null;
            var bridge = uiText.GetComponent<RetinaTMPTextBridge>();
            if (bridge == null) bridge = uiText.gameObject.AddComponent<RetinaTMPTextBridge>();
            bridge.Configure(uiText, wrap, allowOverflow);
            return bridge;
        }

        public static void UpgradeHierarchy(Transform root)
        {
            if (root == null) return;
            var texts = root.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                var t = texts[i];
                if (t == null) continue;
                string n = t.gameObject.name;
                string pn = t.transform.parent != null ? t.transform.parent.name : "";
                bool isCounter = n == "Count" || n == "CountText" || n.EndsWith("Count") ||
                                 (t.alignment == TextAnchor.LowerRight && (pn.Contains("Slot") || pn.Contains("Card")));
                bool isCloseX = n == "Label" && (pn == "CloseBtn" || pn == "CloseButton" || pn == "CloseChestBtn" || pn == "Btn_X" || pn == "CloseStationBtn");
                bool wrap = !isCounter && !isCloseX;
                bool overflow = isCounter || isCloseX;
                Upgrade(t, wrap, overflow);
            }
        }

        public void Configure(Text uiText, bool wrap, bool allowOverflow)
        {
            _source = uiText;
            _allowOverflow = allowOverflow;
            if (_source == null) return;

            // Remove blurry legacy bitmap Outline & Shadow effects that smear small mobile text
            var outlines = _source.GetComponents<Outline>();
            for (int i = 0; i < outlines.Length; i++)
            {
                if (outlines[i] != null) Destroy(outlines[i]);
            }
            var shadows = _source.GetComponents<Shadow>();
            for (int i = 0; i < shadows.Length; i++)
            {
                if (shadows[i] != null) Destroy(shadows[i]);
            }

            // Disable legacy UI.Text rendering (0 draw calls, data-only holder!)
            _source.enabled = false;

            EnsureTMPChild();
            if (_tmp != null)
            {
                _tmp.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
                _tmp.overflowMode = allowOverflow ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
                _lastWrap = wrap;
            }
            _initialized = true;
            SyncNow(force: true);
        }

        private void EnsureTMPChild()
        {
            if (_tmp != null) return;

            Transform existing = transform.Find("__TMP_HD");
            GameObject childGo;
            if (existing != null)
            {
                childGo = existing.gameObject;
                _tmp = childGo.GetComponent<TextMeshProUGUI>() ?? childGo.AddComponent<TextMeshProUGUI>();
            }
            else
            {
                childGo = new GameObject("__TMP_HD", typeof(RectTransform), typeof(TextMeshProUGUI));
                childGo.transform.SetParent(transform, false);
                _tmp = childGo.GetComponent<TextMeshProUGUI>();
            }

            _tmpRt = childGo.GetComponent<RectTransform>();
            _tmpRt.anchorMin = Vector2.zero;
            _tmpRt.anchorMax = Vector2.one;
            _tmpRt.offsetMin = Vector2.zero;
            _tmpRt.offsetMax = Vector2.zero;
            _tmpRt.localScale = Vector3.one;

            TMP_FontAsset font = GetRetinaFont();
            if (font != null)
            {
                _tmp.font = font;
                if (font.material != null) _tmp.fontSharedMaterial = font.material;
            }

            _tmp.raycastTarget = false;
            _tmp.extraPadding = true;
            _tmp.richText = true;
            _tmp.parseCtrlCharacters = true;
        }

        private void OnEnable()
        {
            if (_initialized) SyncNow(force: true);
        }

        private void LateUpdate()
        {
            if (!_initialized)
            {
                var t = GetComponent<Text>();
                if (t != null) Configure(t, true, false);
                return;
            }
            SyncNow(force: false);
        }

        public void SyncNow(bool force = false)
        {
            if (_source == null) return;
            if (_source.enabled) _source.enabled = false;
            if (_tmp == null) EnsureTMPChild();
            if (_tmp == null) return;

            if (_tmpRt != null && _tmpRt.localScale != Vector3.one)
                _tmpRt.localScale = Vector3.one;

            string srcText = _source.text ?? string.Empty;
            if (force || !ReferenceEquals(srcText, _lastText) && srcText != _lastText)
            {
                _lastText = srcText;
                _tmp.text = srcText;
            }

            Color srcCol = _source.color;
            if (force || srcCol != _lastColor)
            {
                _lastColor = srcCol;
                _tmp.color = srcCol;
            }

            int srcSize = Mathf.Max(10, _source.fontSize);
            bool srcBestFit = _source.resizeTextForBestFit;
            int srcMin = Mathf.Max(10, _source.resizeTextMinSize);
            int srcMax = Mathf.Max(srcMin, _source.resizeTextMaxSize);

            if (force || srcSize != _lastFontSize || srcBestFit != _lastBestFit || srcMin != _lastMinSize || srcMax != _lastMaxSize)
            {
                _lastFontSize = srcSize;
                _lastBestFit = srcBestFit;
                _lastMinSize = srcMin;
                _lastMaxSize = srcMax;

                _tmp.enableAutoSizing = srcBestFit;
                if (srcBestFit)
                {
                    _tmp.fontSizeMin = srcMin;
                    _tmp.fontSizeMax = srcMax;
                }
                _tmp.fontSize = srcSize;
            }

            if (force || _source.alignment != _lastAlign)
            {
                _lastAlign = _source.alignment;
                _tmp.alignment = ConvertAlignment(_source.alignment);
            }

            if (force || _source.fontStyle != _lastStyle)
            {
                _lastStyle = _source.fontStyle;
                _tmp.fontStyle = ConvertFontStyle(_source.fontStyle);
            }

            bool wantWrap = !_allowOverflow && _source.horizontalOverflow == HorizontalWrapMode.Wrap;
            if (force || wantWrap != _lastWrap)
            {
                _lastWrap = wantWrap;
                _tmp.textWrappingMode = wantWrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
                _tmp.overflowMode = _allowOverflow ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            }
        }

        private static TextAlignmentOptions ConvertAlignment(TextAnchor a)
        {
            switch (a)
            {
                case TextAnchor.UpperLeft:    return TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter:  return TextAlignmentOptions.Top;
                case TextAnchor.UpperRight:   return TextAlignmentOptions.TopRight;
                case TextAnchor.MiddleLeft:   return TextAlignmentOptions.MidlineLeft;
                case TextAnchor.MiddleCenter: return TextAlignmentOptions.Center;
                case TextAnchor.MiddleRight:  return TextAlignmentOptions.MidlineRight;
                case TextAnchor.LowerLeft:    return TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter:  return TextAlignmentOptions.Bottom;
                case TextAnchor.LowerRight:   return TextAlignmentOptions.BottomRight;
                default:                      return TextAlignmentOptions.Center;
            }
        }

        private static FontStyles ConvertFontStyle(FontStyle s)
        {
            switch (s)
            {
                case FontStyle.Bold:          return FontStyles.Bold;
                case FontStyle.Italic:        return FontStyles.Italic;
                case FontStyle.BoldAndItalic: return FontStyles.Bold | FontStyles.Italic;
                default:                      return FontStyles.Normal;
            }
        }

        // --- ILayoutElement delegation so LayoutGroups measure crisp TMP bounds accurately ---
        public void CalculateLayoutInputHorizontal() { if (_tmp != null) _tmp.CalculateLayoutInputHorizontal(); }
        public void CalculateLayoutInputVertical()   { if (_tmp != null) _tmp.CalculateLayoutInputVertical(); }
        public float minWidth       => _tmp != null ? _tmp.minWidth : 0f;
        public float preferredWidth => _tmp != null ? _tmp.preferredWidth : 0f;
        public float flexibleWidth  => -1f;
        public float maxWidth       => -1f;
        public float minHeight      => _tmp != null ? _tmp.minHeight : 0f;
        public float preferredHeight=> _tmp != null ? _tmp.preferredHeight : 0f;
        public float flexibleHeight => -1f;
        public float maxHeight      => -1f;
        public int layoutPriority   => 1;
    }
}
