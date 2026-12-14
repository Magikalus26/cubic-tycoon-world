using UnityEngine;
using UnityEngine.EventSystems;

namespace CubicTycoon
{
    /// <summary>
    /// Full-height right-side touch drag pad for smooth FPS camera rotation on iOS.
    /// </summary>
    public class TouchLookArea : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        [SerializeField] private float sensitivity = 0.18f;

        private int _activePointerId = -1;
        private Vector2 _accumulatedDelta;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_activePointerId == -1)
            {
                _activePointerId = eventData.pointerId;
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId == _activePointerId)
            {
                _accumulatedDelta += eventData.delta * sensitivity;
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId == _activePointerId)
            {
                _activePointerId = -1;
            }
        }

        /// <summary>
        /// Reads and clears the accumulated touch look delta for this frame.
        /// </summary>
        public Vector2 ConsumeLookDelta()
        {
            Vector2 d = _accumulatedDelta;
            _accumulatedDelta = Vector2.zero;
            return d;
        }
    }
}
