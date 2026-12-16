using UnityEngine;
using UnityEngine.EventSystems;

namespace CubicTycoon
{
    /// <summary>
    /// Zero-Inertia 1:1 Direct Touchpad Camera Controller for iPhone 16e (Safari iOS / WebGL):
    /// - ZERO inertia, ZERO Lerp/SmoothDamp, ZERO continuous velocity drift:
    ///   camera stops on the exact frame the thumb stops moving or lifts!
    /// - Resolution-normalized linear sensitivity (NO Time.deltaTime multiplication):
    ///   swiping across the right half of the screen rotates ~100 deg at default sensitivity (0.20).
    /// - 1.5px OLED deadzone prevents micro-jitter while holding thumb still.
    /// - Strict multi-touch fingerId isolation on the right half of the screen (never affected by
    ///   left VirtualJoystick, MINE, JUMP, or RUN taps).
    /// - Live adjustable sensitivity (0.05..0.50) persisted in PlayerPrefs.
    /// </summary>
    public class TouchLookArea : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IEndDragHandler, ICancelHandler
    {
        public const string PREF_TOUCH_SENSITIVITY = "CubicTycoon_TouchLookSensitivity";
        public const float MIN_SENSITIVITY = 0.05f;
        public const float MAX_SENSITIVITY = 0.50f;
        public const float DEFAULT_SENSITIVITY = 0.20f;

        [Header("1:1 Touch Look Calibration (iPhone 16e)")]
        [SerializeField, Range(MIN_SENSITIVITY, MAX_SENSITIVITY)] private float touchSensitivity = DEFAULT_SENSITIVITY;
        [SerializeField] private float pitchScale = 0.78f;
        [SerializeField] private float deadZonePixels = 1.5f;
        [SerializeField] private float rightZoneMinScreenXFraction = 0.42f;

        public bool IsActive => _tracker.IsTracking;
        public float TouchSensitivity => touchSensitivity;

        private TouchPointerTracker _tracker;
        private Vector2 _lastPos;
        private Vector2 _pendingLookDelta;

        private void Awake()
        {
            if (PlayerPrefs.HasKey(PREF_TOUCH_SENSITIVITY))
            {
                touchSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(PREF_TOUCH_SENSITIVITY, DEFAULT_SENSITIVITY), MIN_SENSITIVITY, MAX_SENSITIVITY);
            }
            else
            {
                touchSensitivity = Mathf.Clamp(touchSensitivity, MIN_SENSITIVITY, MAX_SENSITIVITY);
            }
        }

        public void SetSensitivity(float value, bool savePref = true)
        {
            touchSensitivity = Mathf.Clamp(value, MIN_SENSITIVITY, MAX_SENSITIVITY);
            if (savePref)
            {
                PlayerPrefs.SetFloat(PREF_TOUCH_SENSITIVITY, touchSensitivity);
                PlayerPrefs.Save();
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            // Never capture or interfere with touches while any UI menu / ScrollRect modal is open!
            if (MainMenuController.IsBlockingGameplay ||
                SkillTreeManager.IsAnyMenuOpen ||
                (BuildMenuManager.Instance != null && BuildMenuManager.Instance.IsBuildMenuOpen))
                return;

            // Reserve PC Left-Mouse for Mining & UI clicks; accept Touch pointers (and right-mouse if routed)
            if (TouchPointerTracker.IsLeftMouseClick(eventData))
                return;

            // Strict right-side isolation: never grab touches starting in the left joystick half
            if (Screen.width > 0 && eventData.position.x < Screen.width * rightZoneMinScreenXFraction)
                return;

            // If previous finger is no longer physically down, clear cleanly first
            if (_tracker.IsTracking && !_tracker.IsStillPhysicallyDown())
            {
                ResetState();
            }

            // Strict single-finger isolation: ignore additional fingers (e.g., MINE/JUMP taps) while already tracking!
            if (!_tracker.IsTracking)
            {
                _tracker.Begin(eventData);
                _lastPos = eventData.position;
                _pendingLookDelta = Vector2.zero;
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_tracker.Matches(eventData))
                return;

            AccumulateDirectDelta(eventData.position);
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
            _pendingLookDelta = Vector2.zero;
        }

        private void Update()
        {
            if (!_tracker.IsTracking) return;

            if (!_tracker.IsStillPhysicallyDown())
            {
                ResetState();
                return;
            }

            // Read exact live Touchscreen finger position directly for crisp 1:1 tracking on Safari iOS
            if (_tracker.TryGetLiveTouchPosition(out Vector2 livePos))
            {
                AccumulateDirectDelta(livePos);
            }
        }

        private void AccumulateDirectDelta(Vector2 newPos)
        {
            Vector2 rawDelta = newPos - _lastPos;
            _lastPos = newPos;

            float mag = rawDelta.magnitude;
            // OLED micro-tremor deadzone: stationary thumb produces exact 0 rotation!
            if (mag < deadZonePixels)
                return;

            // Subtract deadzone smoothly so onset has zero jump, and clamp single-frame focus spikes
            float maxFramePx = Mathf.Max(120f, Screen.width * 0.25f);
            float effectiveMag = Mathf.Min(mag - deadZonePixels, maxFramePx);
            Vector2 effectivePx = (rawDelta / mag) * effectiveMag;

            // Resolution-normalized 1:1 degrees (NO Time.deltaTime!):
            // At default touchSensitivity = 0.20, swiping across half Screen.width turns ~100 degrees linearly.
            float screenW = Mathf.Max(320f, Screen.width);
            float degPerPxYaw = (1000f / screenW) * touchSensitivity;
            float degPerPxPitch = degPerPxYaw * pitchScale;

            _pendingLookDelta.x += effectivePx.x * degPerPxYaw;
            _pendingLookDelta.y += effectivePx.y * degPerPxPitch;
        }

        /// <summary>
        /// Returns exact 1:1 look delta (in degrees) from this frame's finger displacement and
        /// clears the buffer immediately -> ZERO inertia when thumb stops or lifts!
        /// </summary>
        public Vector2 ConsumeLookDelta()
        {
            if (!_tracker.IsTracking)
            {
                _pendingLookDelta = Vector2.zero;
                return Vector2.zero;
            }

            if (!_tracker.IsStillPhysicallyDown())
            {
                ResetState();
                return Vector2.zero;
            }

            Vector2 result = _pendingLookDelta;
            _pendingLookDelta = Vector2.zero;
            return result;
        }
    }
}
