using UnityEngine;
using UnityEngine.EventSystems;

namespace CubicTycoon
{
    /// <summary>
    /// Stuck-proof mobile virtual thumbstick for left-thumb movement on iPhone 16e (Safari iOS / WebGL).
    /// Uses TouchPointerTracker (proper ExtendedPointerEventData.touchId matching) + live Touchscreen polling
    /// so movement is 60 FPS smooth and never resets prematurely or gets stuck when sliding off-screen.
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
        public bool IsTracking => _tracker.IsTracking;

        private TouchPointerTracker _tracker;
        private Camera _pressCamera;

        public void OnPointerDown(PointerEventData eventData)
        {
            _tracker.Begin(eventData);
            _pressCamera = eventData.pressEventCamera;
            UpdateFromScreenPosition(eventData.position);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_tracker.Matches(eventData)) return;
            UpdateFromScreenPosition(eventData.position);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_tracker.Matches(eventData))
                ResetJoystick();
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_tracker.Matches(eventData))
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

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus) ResetJoystick();
        }

        private void Update()
        {
            if (!_tracker.IsTracking) return;

            if (!_tracker.IsStillPhysicallyDown())
            {
                ResetJoystick();
                return;
            }

            // Live Touchscreen position sync for ultra-responsive iOS Safari WebGL tracking
            if (_tracker.TryGetLiveTouchPosition(out Vector2 livePos))
            {
                UpdateFromScreenPosition(livePos);
            }
        }

        private void UpdateFromScreenPosition(Vector2 screenPos)
        {
            if (background == null) return;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                background, screenPos, _pressCamera, out Vector2 localPoint))
            {
                Vector2 normalized = localPoint / Mathf.Max(1f, handleRange);
                if (normalized.magnitude > 1f)
                    normalized = normalized.normalized;

                InputVector = normalized.magnitude < deadZone ? Vector2.zero : normalized;

                if (handle != null)
                    handle.anchoredPosition = normalized * handleRange;
            }
        }

        public void ResetJoystick()
        {
            _tracker.Reset();
            _pressCamera = null;
            InputVector = Vector2.zero;
            if (handle != null)
                handle.anchoredPosition = Vector2.zero;
        }
    }
}
