using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CubicTycoon
{
    /// <summary>
    /// Responsive touch button for mobile Jump / Sprint with tactile press feedback.
    /// </summary>
    public class TouchButtonHold : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField] private float pressedScale = 0.90f;

        public bool IsHeld { get; private set; }
        public event Action Pressed;

        private Vector3 _initialScale = Vector3.one;
        private bool _justPressed;

        private void Awake()
        {
            _initialScale = transform.localScale;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            IsHeld = true;
            _justPressed = true;
            transform.localScale = _initialScale * pressedScale;
            Pressed?.Invoke();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            IsHeld = false;
            transform.localScale = _initialScale;
        }

        public bool ConsumePressed()
        {
            if (!_justPressed) return false;
            _justPressed = false;
            return true;
        }
    }
}
