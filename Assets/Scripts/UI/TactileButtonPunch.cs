using UnityEngine;
using UnityEngine.EventSystems;

namespace CubicTycoon
{
    /// <summary>
    /// Lightweight zero-allocation tactile scale punch (0.90x on pointer down) for standard Unity Buttons.
    /// Lives in its own matching file so Unity serializes it cleanly without Missing Script references.
    /// </summary>
    public class TactileButtonPunch : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField] private float pressedScale = 0.90f;
        private Vector3 _restScale = Vector3.one;
        private bool _captured;

        private void EnsureBase()
        {
            if (!_captured)
            {
                _restScale = transform.localScale;
                _captured = true;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            EnsureBase();
            transform.localScale = _restScale * pressedScale;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_captured) transform.localScale = _restScale;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (_captured) transform.localScale = _restScale;
        }

        private void OnDisable()
        {
            if (_captured) transform.localScale = _restScale;
        }
    }
}
