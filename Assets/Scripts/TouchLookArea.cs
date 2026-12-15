using UnityEngine;
using UnityEngine.EventSystems;

namespace CubicTycoon
{
    /// <summary>
    /// Invisible Floating Camera Joystick for iPhone 16e (iOS / WebGL):
    /// - Covers the free background viewport behind all HUD buttons & left joystick.
    /// - Touch anywhere on the free viewport to spawn an invisible joystick anchor at your thumb:
    ///   * Small thumb moves -> precise aiming (smooth response curve + deadzone + 1:1 micro-drag assist)
    ///   * Larger push -> smooth continuous turning (maxYawSpeed / maxPitchSpeed)
    ///   * Dynamic soft-follow anchor beyond maxRadius -> reversing camera direction is instantaneous!
    /// - 100% STUCK-PROOF & iOS SAFARI COMPATIBLE via TouchPointerTracker (proper ExtendedPointerEventData.touchId).
    /// </summary>
    public class TouchLookArea : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IEndDragHandler, ICancelHandler
    {
        [Header("Invisible Floating Joystick Tuning")]
        [SerializeField] private float radiusScreenFraction = 0.13f; // ~13% of screen height
        [SerializeField] private float minRadiusPx = 65f;
        [SerializeField] private float maxRadiusPx = 155f;
        [SerializeField] private float deadZone = 0.06f;
        [SerializeField] private float maxYawSpeed = 165f;           // deg/sec at full horizontal push
        [SerializeField] private float maxPitchSpeed = 115f;         // deg/sec at full vertical push
        [SerializeField] private float directDragAssist = 0.12f;     // crisp 1:1 micro-aim responsiveness
        [SerializeField] private float followRatio = 1.00f;          // invisible center follows smoothly beyond 1.0x radius

        public bool IsActive => _tracker.IsTracking;
        public Vector2 CurrentStickInput { get; private set; }

        private TouchPointerTracker _tracker;
        private Vector2 _originPos;
        private Vector2 _currentPos;
        private Vector2 _directDelta;

        private float EffectiveRadius => Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) * 0.22f, minRadiusPx, maxRadiusPx);

        public void OnPointerDown(PointerEventData eventData)
        {
            // Keep PC Left-Mouse completely free for Mining & UI clicks; accept ALL Touch pointers + right-mouse!
            if (TouchPointerTracker.IsLeftMouseClick(eventData))
                return;

            // Always allow a fresh touch if previous pointer is no longer physically down
            if (_tracker.IsTracking && !_tracker.IsStillPhysicallyDown())
            {
                ResetState();
            }

            if (!_tracker.IsTracking)
            {
                _tracker.Begin(eventData);
                _originPos = eventData.position;
                _currentPos = eventData.position;
                _directDelta = Vector2.zero;
                CurrentStickInput = Vector2.zero;
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_tracker.Matches(eventData))
                return;

            UpdateFromScreenPosition(eventData.position);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_tracker.Matches(eventData))
                ResetState();
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_tracker.Matches(eventData))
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
            _tracker.Reset();
            _directDelta = Vector2.zero;
            CurrentStickInput = Vector2.zero;
        }

        private void Update()
        {
            if (!_tracker.IsTracking) return;

            if (!_tracker.IsStillPhysicallyDown())
            {
                ResetState();
                return;
            }

            // Live Touchscreen position sync for ultra-smooth 60 FPS aiming on iPhone Safari WebGL
            if (_tracker.TryGetLiveTouchPosition(out Vector2 livePos))
            {
                UpdateFromScreenPosition(livePos);
            }
        }

        private void UpdateFromScreenPosition(Vector2 newPos)
        {
            Vector2 rawDelta = newPos - _currentPos;
            _currentPos = newPos;

            if (rawDelta.sqrMagnitude > 0.0001f)
            {
                Vector2 clampedDelta = Vector2.ClampMagnitude(rawDelta, 60f);
                _directDelta += clampedDelta * directDragAssist;
            }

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

        /// <summary>
        /// Computes this frame's look delta (in degrees) from the invisible floating joystick + micro-drag assist,
        /// and clears the accumulated micro-delta cleanly.
        /// </summary>
        public Vector2 ConsumeLookDelta()
        {
            if (!_tracker.IsTracking)
            {
                _directDelta = Vector2.zero;
                CurrentStickInput = Vector2.zero;
                return Vector2.zero;
            }

            if (!_tracker.IsStillPhysicallyDown())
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
