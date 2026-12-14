using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace CubicTycoon
{
    /// <summary>
    /// Stuck-proof responsive touch button for mobile Jump / Sprint / Mine with tactile press feedback.
    /// Automatically releases if the physical finger/mouse button is lifted off-screen or focus is lost.
    /// </summary>
    public class TouchButtonHold : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, ICancelHandler
    {
        [SerializeField] private float pressedScale = 0.90f;

        public bool IsHeld { get; private set; }
        public event Action Pressed;

        private Vector3 _initialScale = Vector3.one;
        private bool _justPressed;
        private int _activePointerId = int.MinValue;

        private void Awake()
        {
            _initialScale = transform.localScale;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            IsHeld = true;
            _justPressed = true;
            _activePointerId = eventData.pointerId;
            transform.localScale = _initialScale * pressedScale;
            Pressed?.Invoke();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!IsHeld || eventData.pointerId == _activePointerId)
                Release();
        }

        public void OnCancel(BaseEventData eventData)
        {
            Release();
        }

        private void OnDisable()
        {
            Release();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) Release();
        }

        private void Update()
        {
            if (!IsHeld) return;
            if (!IsPointerStillPressed())
                Release();
        }

        public void Release()
        {
            IsHeld = false;
            _activePointerId = int.MinValue;
            transform.localScale = _initialScale;
        }

        public bool ConsumePressed()
        {
            if (!_justPressed) return false;
            _justPressed = false;
            return true;
        }

        private bool IsPointerStillPressed()
        {
            if (_activePointerId == int.MinValue) return false;
            if (_activePointerId < 0)
            {
                Mouse m = Mouse.current;
                if (m == null) return false;
                if (_activePointerId == -1) return m.leftButton.isPressed;
                if (_activePointerId == -2) return m.rightButton.isPressed;
                if (_activePointerId == -3) return m.middleButton.isPressed;
                return false;
            }

            Touchscreen ts = Touchscreen.current;
            if (ts == null) return false;
            var touches = ts.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                if (!t.press.isPressed) continue;
                if (t.touchId.ReadValue() == _activePointerId || i == _activePointerId)
                    return true;
            }
            return false;
        }
    }
}
