using UnityEngine;
using UnityEngine.EventSystems;

namespace CubicTycoon
{
    /// <summary>
    /// Mobile virtual thumbstick for left-thumb movement on iPhone 16e.
    /// Pushing beyond sprintThreshold triggers automatic mobile sprint.
    /// </summary>
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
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

        public void OnPointerDown(PointerEventData eventData)
        {
            OnDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (background == null) return;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                background, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
            {
                Vector2 normalized = localPoint / Mathf.Max(1f, handleRange);
                if (normalized.magnitude > 1f)
                {
                    normalized = normalized.normalized;
                }

                InputVector = normalized.magnitude < deadZone ? Vector2.zero : normalized;

                if (handle != null)
                {
                    handle.anchoredPosition = normalized * handleRange;
                }
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            InputVector = Vector2.zero;
            if (handle != null)
            {
                handle.anchoredPosition = Vector2.zero;
            }
        }
    }
}
