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

        [SerializeField] private Color selectedFrameColor = new Color(1.00f, 0.85f, 0.22f, 0.98f);
        [SerializeField] private Color normalFrameColor = new Color(0.95f, 0.98f, 1.00f, 0.65f);
        [SerializeField] private float selectedScale = 1.12f;

        private InventorySystem _owner;
        private bool _isSelected;
        private Vector3 _targetScale = Vector3.one;

        public void Bind(InventorySystem owner, int index)
        {
            _owner = owner;
            slotIndex = index;
            if (keyHintText != null) keyHintText.text = (index + 1).ToString();
        }

        public void SetSelected(bool selected)
        {
            _isSelected = selected;
            _targetScale = selected ? Vector3.one * selectedScale : Vector3.one;
            if (frameImage != null)
            {
                frameImage.color = selected ? selectedFrameColor : normalFrameColor;
            }
        }

        public void SetVisual(Sprite icon, int count, bool isPickaxeSlot)
        {
            if (iconImage != null)
            {
                iconImage.sprite = icon;
                iconImage.enabled = icon != null;
                iconImage.color = Color.white;
            }

            if (countText != null)
            {
                if (isPickaxeSlot || count <= 0)
                {
                    countText.text = string.Empty;
                }
                else
                {
                    countText.text = $"x{count}";
                }
            }
        }

        private void Update()
        {
            transform.localScale = Vector3.Lerp(transform.localScale, _targetScale, Time.deltaTime * 14f);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_owner != null)
            {
                _owner.SelectSlot(slotIndex);
            }
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            var drag = GetComponent<DraggableSlotUI>();
            if (drag != null && drag.ShouldSuppressClick) return;
            if (_owner != null)
            {
                _owner.SelectSlot(slotIndex);
            }
        }
    }
}
