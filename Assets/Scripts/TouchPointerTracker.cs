using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;

namespace CubicTycoon
{
    /// <summary>
    /// iPhone 16e (Safari iOS / WebGL) & Desktop stuck-proof pointer tracker for Unity InputSystemUIInputModule.
    /// Properly extracts ExtendedPointerEventData.touchId instead of comparing the 32-bit encoded
    /// EventSystem pointerId ((deviceId << 16) | touchId) against Touchscreen.touches[].touchId!
    /// </summary>
    public struct TouchPointerTracker
    {
        public bool IsTracking { get; private set; }
        public int EventPointerId { get; private set; }
        public int TouchId { get; private set; }
        public bool IsTouch { get; private set; }

        private PointerEventData.InputButton _mouseButton;
        private int _downFrame;

        public static bool IsLeftMouseClick(PointerEventData eventData)
        {
            if (eventData == null) return false;
            if (eventData is ExtendedPointerEventData ext)
            {
                return ext.pointerType == UIPointerType.MouseOrPen &&
                       eventData.button == PointerEventData.InputButton.Left;
            }
            return eventData.pointerId == -1 && Touchscreen.current == null;
        }

        public void Begin(PointerEventData eventData)
        {
            IsTracking = true;
            EventPointerId = eventData.pointerId;
            _downFrame = Time.frameCount;
            _mouseButton = eventData.button;

            if (eventData is ExtendedPointerEventData ext)
            {
                if (ext.pointerType == UIPointerType.Touch)
                {
                    IsTouch = true;
                    TouchId = ext.touchId;
                }
                else
                {
                    IsTouch = false;
                    TouchId = -1;
                }
            }
            else
            {
                IsTouch = eventData.pointerId >= 0;
                TouchId = IsTouch ? eventData.pointerId : -1;
            }
        }

        public bool Matches(PointerEventData eventData)
        {
            if (!IsTracking || eventData == null) return false;
            if (eventData.pointerId == EventPointerId) return true;
            if (IsTouch && eventData is ExtendedPointerEventData ext && ext.pointerType == UIPointerType.Touch)
                return ext.touchId == TouchId;
            return false;
        }

        public void Reset()
        {
            IsTracking = false;
            EventPointerId = int.MinValue;
            TouchId = -1;
            IsTouch = false;
            _downFrame = -1;
        }

        public bool IsStillPhysicallyDown()
        {
            if (!IsTracking) return false;

            // Allow 1 frame of grace right after OnPointerDown while InputSystem synchronizes Touchscreen state
            if (Time.frameCount <= _downFrame + 1)
                return true;

            if (IsTouch)
            {
                return TryFindActiveTouch(out _);
            }

            Mouse m = Mouse.current;
            if (m == null) return true; // Synthetic event without physical mouse
            if (_mouseButton == PointerEventData.InputButton.Left) return m.leftButton.isPressed;
            if (_mouseButton == PointerEventData.InputButton.Right) return m.rightButton.isPressed;
            if (_mouseButton == PointerEventData.InputButton.Middle) return m.middleButton.isPressed;
            return false;
        }

        public bool TryGetLiveTouchPosition(out Vector2 screenPos)
        {
            screenPos = Vector2.zero;
            if (!IsTracking || !IsTouch) return false;
            if (TryFindActiveTouch(out TouchControl tc))
            {
                screenPos = tc.position.ReadValue();
                return true;
            }
            return false;
        }

        private bool TryFindActiveTouch(out TouchControl matched)
        {
            matched = null;
            Touchscreen ts = Touchscreen.current;
            if (ts == null) return true; // Synthetic Play Mode test without Touchscreen device

            var touches = ts.touches;
            int low16 = EventPointerId >= 0 ? (EventPointerId & 0xFFFF) : -1;

            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                var phase = t.phase.ReadValue();
                bool active = t.press.isPressed ||
                              t.isInProgress ||
                              phase == UnityEngine.InputSystem.TouchPhase.Began ||
                              phase == UnityEngine.InputSystem.TouchPhase.Moved ||
                              phase == UnityEngine.InputSystem.TouchPhase.Stationary;
                if (!active) continue;

                int tid = t.touchId.ReadValue();
                if ((TouchId > 0 && tid == TouchId) ||
                    tid == EventPointerId ||
                    (low16 > 0 && tid == low16) ||
                    (TouchId >= 0 && tid == 0 && i == TouchId))
                {
                    matched = t;
                    return true;
                }
            }

            return false;
        }

        public static bool IsAnyTouchActive()
        {
            Touchscreen ts = Touchscreen.current;
            if (ts == null) return false;
            var touches = ts.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                if (t.press.isPressed || t.isInProgress) return true;
            }
            return false;
        }
    }
}
