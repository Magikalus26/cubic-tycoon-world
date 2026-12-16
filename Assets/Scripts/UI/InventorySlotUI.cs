using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Individual clickable slot widget for the 4-slot mobile HUD inventory bar.
    /// Displays cel-shaded frame, item icon, bottom-right quantity text (e.g. x12),
    /// golden highlight border and smooth selection zoom.
    /// </summary>
    public class InventorySlotUI : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
    {
        public int slotIndex;
        public Image frameImage;
        public Image iconImage;
        public Text countText;
        public Text keyHintText;

        [Header("Custom Cel-Shaded Slot Sprites")]
        public Sprite normalSlotSprite;
        public Sprite selectedSlotSprite;
        public Sprite lockedSlotSprite;

        [SerializeField] private Color selectedFrameColor = new Color(1.00f, 0.85f, 0.22f, 0.98f);
        [SerializeField] private Color normalFrameColor = new Color(0.95f, 0.98f, 1.00f, 0.65f);
        [SerializeField] private float selectedScale = 1.10f;

        private InventorySystem _owner;
        private bool _isSelected;
        private bool _isLocked;
        private Vector3 _targetScale = Vector3.one;
        private Image _miniBadgeImg;

        public void Bind(InventorySystem owner, int index)
        {
            _owner = owner;
            slotIndex = index;
            if (keyHintText != null) keyHintText.text = (index + 1).ToString();
            EnsureHighLegibilityStyle();
            ApplyFrameVisual();
        }

        private void EnsureHighLegibilityStyle()
        {
            if (iconImage != null)
            {
                var irt = iconImage.rectTransform;
                irt.anchorMin = new Vector2(0.10f, 0.10f);
                irt.anchorMax = new Vector2(0.90f, 0.90f);
                irt.offsetMin = Vector2.zero;
                irt.offsetMax = Vector2.zero;
                iconImage.preserveAspect = true;
            }
            if (countText != null)
            {
                countText.fontStyle = FontStyle.Bold;
                countText.fontSize = Mathf.Clamp(countText.fontSize, 15, 17);
                countText.color = Color.white;
                countText.alignment = TextAnchor.LowerRight;
                var outline = countText.GetComponent<Outline>();
                if (outline == null) outline = countText.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0f, 0f, 0f, 0.98f);
                outline.effectDistance = new Vector2(2.0f, -2.0f);
            }
        }

        public void SetLocked(bool locked)
        {
            _isLocked = locked;
            if (locked)
            {
                _isSelected = false;
                _targetScale = Vector3.one;
                if (iconImage != null) iconImage.enabled = false;
                if (_miniBadgeImg != null) _miniBadgeImg.enabled = false;
                if (countText != null) countText.text = string.Empty;
                if (keyHintText != null) keyHintText.text = string.Empty;
            }
            ApplyFrameVisual();
        }

        public void SetSelected(bool selected)
        {
            _isSelected = !_isLocked && selected;
            _targetScale = _isSelected ? Vector3.one * selectedScale : Vector3.one;
            ApplyFrameVisual();
        }

        private void ApplyFrameVisual()
        {
            if (frameImage == null) return;
            if (_isLocked && lockedSlotSprite != null)
            {
                frameImage.sprite = lockedSlotSprite;
                frameImage.type = Image.Type.Simple;
                frameImage.color = Color.white;
            }
            else if (_isSelected && selectedSlotSprite != null)
            {
                frameImage.sprite = selectedSlotSprite;
                frameImage.type = Image.Type.Simple;
                frameImage.color = Color.white;
            }
            else if (normalSlotSprite != null)
            {
                frameImage.sprite = normalSlotSprite;
                frameImage.type = Image.Type.Simple;
                frameImage.color = Color.white;
            }
            else
            {
                frameImage.color = _isSelected ? selectedFrameColor : normalFrameColor;
            }
        }

        public void SetVisual(Sprite icon, int count, bool isPickaxeSlot, string customBadgeText = null, Sprite miniBadgeIcon = null)
        {
            if (_isLocked) return;
            if (iconImage != null)
            {
                iconImage.sprite = icon;
                iconImage.enabled = icon != null;
                iconImage.color = Color.white;
            }

            if (miniBadgeIcon != null)
            {
                if (_miniBadgeImg == null)
                {
                    var badgeGo = new GameObject("SealedMiniIcon", typeof(RectTransform), typeof(Image));
                    badgeGo.transform.SetParent(transform, false);
                    var rt = badgeGo.GetComponent<RectTransform>();
                    rt.anchorMin = new Vector2(0.06f, 0.50f);
                    rt.anchorMax = new Vector2(0.50f, 0.94f);
                    rt.offsetMin = Vector2.zero;
                    rt.offsetMax = Vector2.zero;
                    _miniBadgeImg = badgeGo.GetComponent<Image>();
                    _miniBadgeImg.preserveAspect = true;
                    _miniBadgeImg.raycastTarget = false;
                }
                _miniBadgeImg.sprite = miniBadgeIcon;
                _miniBadgeImg.enabled = true;
            }
            else if (_miniBadgeImg != null)
            {
                _miniBadgeImg.enabled = false;
            }

            if (countText != null)
            {
                if (isPickaxeSlot || count <= 0)
                {
                    countText.text = string.Empty;
                    countText.color = Color.white;
                }
                else if (!string.IsNullOrEmpty(customBadgeText))
                {
                    countText.text = customBadgeText;
                    countText.color = new Color(0.38f, 0.96f, 1.00f, 1f);
                }
                else
                {
                    countText.text = $"x{count}";
                    countText.color = Color.white;
                }
            }
        }

        private void Update()
        {
            Vector3 desired = _targetScale;
            if (_isSelected && !_isLocked)
            {
                // Subtle soft golden pulse on the active equipped slot
                float pulse = 1f + Mathf.Sin(Time.unscaledTime * 4.5f) * 0.03f;
                desired = Vector3.one * (selectedScale * pulse);
            }
            transform.localScale = Vector3.Lerp(transform.localScale, desired, Time.unscaledDeltaTime * 14f);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_isLocked) return;
            if (_owner != null)
            {
                _owner.SelectSlot(slotIndex);
            }
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_isLocked) return;
            var drag = GetComponent<DraggableSlotUI>();
            if (drag != null && drag.ShouldSuppressClick) return;
            if (_owner != null)
            {
                _owner.SelectSlot(slotIndex);
            }
        }
    }
}
