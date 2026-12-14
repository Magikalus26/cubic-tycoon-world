using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace CubicTycoon
{
    /// <summary>
    /// Stuck-proof mobile virtual thumbstick for left-thumb movement on iPhone 16e.
    /// Pushing beyond sprintThreshold triggers automatic mobile sprint.
    /// Verifies physical pointer press every frame so sliding off the screen edge never locks movement.
    /// </summary>
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IEndDragHandler, ICancelHandler
    {
        [Header("UI References")]
        public RectTransform background;
        public RectTransform handle;

        [Header("Tuning")]
        [SerializeField] private float handleRange = 95f;
        [SerializeField] private float deadZone = 0.08f;
        [SerializeField] private float sprintThreshold = 0.88f;

        public Vector2 InputVector { get; private set; }
        public bool IsSprinting => InputVector.magnitude >= sprintThreshold;

        private bool _isTracking;
        private int _activePointerId = int.MinValue;

        public void OnPointerDown(PointerEventData eventData)
        {
            _isTracking = true;
            _activePointerId = eventData.pointerId;
            OnDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_isTracking || eventData.pointerId != _activePointerId) return;
            if (background == null) return;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                background, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
            {
                Vector2 normalized = localPoint / Mathf.Max(1f, handleRange);
                if (normalized.magnitude > 1f)
                    normalized = normalized.normalized;

                InputVector = normalized.magnitude < deadZone ? Vector2.zero : normalized;

                if (handle != null)
                    handle.anchoredPosition = normalized * handleRange;
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_isTracking && eventData.pointerId == _activePointerId)
                ResetJoystick();
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_isTracking && eventData.pointerId == _activePointerId)
                ResetJoystick();
        }

        public void OnCancel(BaseEventData eventData)
        {
            ResetJoystick();
        }

        private void OnDisable()
        {
            ResetJoystick();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ResetJoystick();
        }

        private void Update()
        {
            if (!_isTracking) return;
            if (!IsTrackedPointerStillDown())
                ResetJoystick();
        }

        public void ResetJoystick()
        {
            _isTracking = false;
            _activePointerId = int.MinValue;
            InputVector = Vector2.zero;
            if (handle != null)
                handle.anchoredPosition = Vector2.zero;
        }

        private bool IsTrackedPointerStillDown()
        {
            if (!_isTracking) return false;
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
