using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CubicTycoon
{
    /// <summary>
    /// Stuck-proof responsive touch button for mobile Jump / Sprint / Mine with tactile press feedback.
    /// Uses TouchPointerTracker (proper ExtendedPointerEventData.touchId matching) so holding MINE / RUN / JUMP
    /// works reliably on iPhone 16e Safari WebGL and releases cleanly if lifted off-screen or focus is lost.
    /// </summary>
    public class TouchButtonHold : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, ICancelHandler
    {
        [SerializeField] private float pressedScale = 0.90f;
        [Tooltip("When enabled (e.g. RUN / SPRINT button), tapping toggles locked sprint ON/OFF instead of requiring hold.")]
        public bool toggleMode = false;

        public bool IsHeld { get; private set; }
        public bool IsToggledOn { get; private set; }
        public bool IsActive => toggleMode ? (IsToggledOn || IsHeld) : IsHeld;
        public event Action Pressed;

        private Vector3 _initialScale = Vector3.one;
        private bool _justPressed;
        private TouchPointerTracker _tracker;

        private void Awake()
        {
            _initialScale = transform.localScale;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            IsHeld = true;
            _justPressed = true;
            if (toggleMode) IsToggledOn = !IsToggledOn;
            _tracker.Begin(eventData);
            transform.localScale = _initialScale * pressedScale;
            Pressed?.Invoke();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!IsHeld || _tracker.Matches(eventData))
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

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus) Release();
        }

        private void Update()
        {
            if (!IsHeld) return;
            if (!_tracker.IsStillPhysicallyDown())
                Release();
        }

        public void Release()
        {
            IsHeld = false;
            _tracker.Reset();
            transform.localScale = _initialScale;
        }

        public void ResetToggle()
        {
            IsToggledOn = false;
            Release();
        }

        public void SetToggled(bool state)
        {
            IsToggledOn = state;
        }

        public bool ConsumePressed()
        {
            if (!_justPressed) return false;
            _justPressed = false;
            return true;
        }
    }
}
