using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Forwards vertical touch/mouse drag & wheel events from clickable cards and Buttons
    /// up to the parent ScrollRect so swiping anywhere on a list scrolls smoothly on iPhone Safari WebGL
    /// while normal taps still trigger Button clicks without accidental triggers during a scroll.
    /// </summary>
    public class ForwardDragToScrollRect : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler,
        IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler,
        IScrollHandler
    {
        [SerializeField] private float dragCancelClickThresholdPx = 10f;

        private ScrollRect _parentScroll;
        private MobileScrollRectFixer _fixer;
        private bool _isForwardingDrag;
        private Vector2 _pointerDownPos;

        public bool IsForwardingDrag => _isForwardingDrag;

        private void ResolveParent()
        {
            if (_parentScroll == null)
                _parentScroll = GetComponentInParent<ScrollRect>();
            if (_parentScroll != null && _fixer == null)
                _fixer = _parentScroll.GetComponent<MobileScrollRectFixer>();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            ResolveParent();
            _isForwardingDrag = false;
            _pointerDownPos = eventData.position;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_isForwardingDrag)
            {
                eventData.eligibleForClick = false;
                eventData.pointerPress = null;
            }
            _isForwardingDrag = false;
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            ResolveParent();
            if (_parentScroll == null) return;
            _parentScroll.OnInitializePotentialDrag(eventData);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            ResolveParent();
            if (_parentScroll == null) return;

            _isForwardingDrag = true;
            eventData.eligibleForClick = false;
            eventData.pointerPress = null;
            _fixer?.NotifyNativeDragActive();
            _parentScroll.OnBeginDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            ResolveParent();
            if (_parentScroll == null) return;

            if (!_isForwardingDrag && Vector2.Distance(eventData.position, _pointerDownPos) >= dragCancelClickThresholdPx)
            {
                _isForwardingDrag = true;
                eventData.eligibleForClick = false;
                eventData.pointerPress = null;
                _parentScroll.OnBeginDrag(eventData);
            }

            if (_isForwardingDrag)
            {
                eventData.eligibleForClick = false;
                _fixer?.NotifyNativeDragActive();
                _parentScroll.OnDrag(eventData);
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            ResolveParent();
            if (_parentScroll == null) return;

            if (_isForwardingDrag)
            {
                eventData.eligibleForClick = false;
                eventData.pointerPress = null;
                _fixer?.NotifyNativeDragActive();
                _parentScroll.OnEndDrag(eventData);
            }
            _isForwardingDrag = false;
        }

        public void OnScroll(PointerEventData eventData)
        {
            ResolveParent();
            if (_parentScroll == null) return;
            _parentScroll.OnScroll(eventData);
        }
    }
}
