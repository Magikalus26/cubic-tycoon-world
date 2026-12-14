using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace CubicTycoon
{
    /// <summary>
    /// Invisible Floating Camera Joystick for iPhone 16e (iOS / WebGL):
    /// - Covers the right side of the screen invisibly (zero cluttered D-Pad arrows).
    /// - Touch anywhere on the right side to spawn an invisible joystick anchor at your thumb:
    ///   * Small thumb moves -> precise aiming (smooth response curve + deadzone)
    ///   * Larger push -> smooth continuous turning (maxYawSpeed / maxPitchSpeed)
    ///   * Dynamic soft-follow anchor when dragging past maxRadius -> reversing direction is instant!
    /// - 100% STUCK-PROOF: verifies every frame via InputSystem that the tracked finger is still physically down,
    ///   and resets immediately on PointerUp, EndDrag, Cancel, Disable, or Focus loss.
    /// </summary>
    public class TouchLookArea : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IEndDragHandler, ICancelHandler
    {
        [Header("Invisible Floating Joystick Tuning")]
        [SerializeField] private float radiusScreenFraction = 0.13f; // ~13% of screen height (~110px on iPhone 16e)
        [SerializeField] private float minRadiusPx = 65f;
        [SerializeField] private float maxRadiusPx = 155f;
        [SerializeField] private float deadZone = 0.07f;
        [SerializeField] private float maxYawSpeed = 165f;           // deg/sec at full horizontal push
        [SerializeField] private float maxPitchSpeed = 115f;         // deg/sec at full vertical push
        [SerializeField] private float directDragAssist = 0.08f;     // subtle 1:1 micro-aim responsiveness
        [SerializeField] private float followRatio = 1.00f;          // invisible center follows smoothly beyond 1.0x radius

        public bool IsActive => _isTracking;
        public Vector2 CurrentStickInput { get; private set; }

        private bool _isTracking;
        private int _activePointerId = int.MinValue;
        private Vector2 _originPos;
        private Vector2 _currentPos;
        private Vector2 _directDelta;

        private float EffectiveRadius => Mathf.Clamp(Screen.height * radiusScreenFraction, minRadiusPx, maxRadiusPx);

        public void OnPointerDown(PointerEventData eventData)
        {
            // Reserve TouchLookArea for touch pointers (and right-mouse if ever routed);
            // keep PC Left-Mouse (-1) completely free for Mining & UI clicks!
            if (eventData.pointerId == -1 && Touchscreen.current == null)
                return;

            // Always allow a fresh touch if previous pointer is no longer physically down
            if (_isTracking && !IsTrackedPointerStillDown())
            {
                ResetState();
            }

            if (!_isTracking)
            {
                _isTracking = true;
                _activePointerId = eventData.pointerId;
                _originPos = eventData.position;
                _currentPos = eventData.position;
                _directDelta = Vector2.zero;
                CurrentStickInput = Vector2.zero;
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_isTracking || eventData.pointerId != _activePointerId)
                return;

            _currentPos = eventData.position;

            // Clamp raw delta to prevent WebGL browser spike glitches
            Vector2 clampedDelta = Vector2.ClampMagnitude(eventData.delta, 60f);
            _directDelta += clampedDelta * directDragAssist;

            // Soft-follow invisible anchor if finger drags past followRatio * radius:
            // makes reversing camera direction instantaneous with zero dead travel!
            float radius = EffectiveRadius;
            Vector2 offset = _currentPos - _originPos;
            float dist = offset.magnitude;
            float maxAnchorDist = radius * followRatio;
            if (dist > maxAnchorDist && dist > 0.001f)
            {
                _originPos = _currentPos - (offset / dist) * maxAnchorDist;
                offset = _currentPos - _originPos;
            }

            UpdateStickVector(offset, radius);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_isTracking && eventData.pointerId == _activePointerId)
                ResetState();
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_isTracking && eventData.pointerId == _activePointerId)
                ResetState();
        }

        public void OnCancel(BaseEventData eventData)
        {
            ResetState();
        }

        private void OnDisable()
        {
            ResetState();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ResetState();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus) ResetState();
        }

        public void ResetState()
        {
            _isTracking = false;
            _activePointerId = int.MinValue;
            _directDelta = Vector2.zero;
            CurrentStickInput = Vector2.zero;
        }

        private void Update()
        {
            if (!_isTracking) return;

            // Critical stuck-proof safety net: if the physical finger/button was released
            // (e.g. Safari iOS touchcancel or sliding off-screen edge), stop rotation IMMEDIATELY!
            if (!IsTrackedPointerStillDown())
            {
                ResetState();
            }
        }

        private void UpdateStickVector(Vector2 offset, float radius)
        {
            Vector2 norm = offset / Mathf.Max(1f, radius);
            float mag = norm.magnitude;
            if (mag < deadZone)
            {
                CurrentStickInput = Vector2.zero;
                return;
            }

            Vector2 dir = norm / mag;
            float remapped = Mathf.Clamp01((mag - deadZone) / (1f - deadZone));
            // Smooth precision curve: gentle near center, crisp turning near edge
            float curved = remapped * (0.45f + 0.55f * remapped);
            CurrentStickInput = dir * curved;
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
                int tid = t.touchId.ReadValue();
                if (tid == _activePointerId || i == _activePointerId)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Computes this frame's look delta (in degrees) from the invisible floating joystick + micro-drag assist,
        /// and clears the accumulated micro-delta cleanly.
        /// </summary>
        public Vector2 ConsumeLookDelta()
        {
            if (!_isTracking)
            {
                _directDelta = Vector2.zero;
                CurrentStickInput = Vector2.zero;
                return Vector2.zero;
            }

            // Double-check physical press right before returning delta
            if (!IsTrackedPointerStillDown())
            {
                ResetState();
                return Vector2.zero;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Vector2 stickDelta = new Vector2(
                CurrentStickInput.x * maxYawSpeed * dt,
                CurrentStickInput.y * maxPitchSpeed * dt
            );

            Vector2 total = stickDelta + _directDelta;
            _directDelta = Vector2.zero;
            return total;
        }
    }
}
