using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Universal iPhone 16e (Safari iOS / WebGL) & Desktop ScrollRect stabilizer:
    /// 1. Guarantees raycastable background Images (alpha >= 0.01f, raycastTarget = true) on ScrollRect & Viewport.
    /// 2. Applies crisp mobile physics (vertical = true, horizontal = false, Elastic, elasticity = 0.1f,
    ///    inertia = true, decelerationRate = 0.135f, scrollSensitivity = 25f).
    /// 3. Automatically attaches ForwardDragToScrollRect to every child card/Button (skipping DraggableSlotUI & Slider).
    /// 4. Provides a zero-conflict Safari iOS WebGL live-touch fallback when InputSystemUIInputModule misses touch drags,
    ///    giving native-grade smooth scrolling + elastic bounce + inertia without ever double-scrolling!
    /// </summary>
    [RequireComponent(typeof(ScrollRect))]
    public class MobileScrollRectFixer : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private ScrollRect _scrollRect;
        private Canvas _rootCanvas;
        private int _lastChildCount = -1;
        private int _lastNativeDragFrame = -10;

        // Direct Safari iOS WebGL live-touch tracking (only steps in if Unity native OnDrag did not fire)
        private bool _touchTracking;
        private int _trackedTouchId = -1;
        private Vector2 _touchStartPos;
        private Vector2 _lastTouchPos;
        private bool _isVerticalScrolling;
        private bool _lockedOutHorizontal;
        private float _smoothedVelY;

        private const float START_DRAG_PX = 8f;

        public static MobileScrollRectFixer EnsureOn(ScrollRect sr)
        {
            if (sr == null) return null;
            var fixer = sr.GetComponent<MobileScrollRectFixer>();
            if (fixer == null) fixer = sr.gameObject.AddComponent<MobileScrollRectFixer>();
            fixer.ConfigureScrollRect();
            return fixer;
        }

        public static void EnsureOnAllInScene()
        {
            var scrolls = FindObjectsByType<ScrollRect>(FindObjectsInactive.Include);
            for (int i = 0; i < scrolls.Length; i++)
            {
                if (scrolls[i] != null) EnsureOn(scrolls[i]);
            }
        }

        private void Awake()
        {
            _scrollRect = GetComponent<ScrollRect>();
            _rootCanvas = GetComponentInParent<Canvas>();
            ConfigureScrollRect();
        }

        private void OnEnable()
        {
            if (_scrollRect == null) _scrollRect = GetComponent<ScrollRect>();
            if (_rootCanvas == null) _rootCanvas = GetComponentInParent<Canvas>();
            ConfigureScrollRect();
            ResetTouchTracking();
        }

        private void OnDisable()
        {
            ResetTouchTracking();
        }

        public void NotifyNativeDragActive()
        {
            _lastNativeDragFrame = Time.frameCount;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            _lastNativeDragFrame = Time.frameCount;
        }

        public void OnDrag(PointerEventData eventData)
        {
            _lastNativeDragFrame = Time.frameCount;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            _lastNativeDragFrame = Time.frameCount;
        }

        public void ConfigureScrollRect()
        {
            if (_scrollRect == null) _scrollRect = GetComponent<ScrollRect>();
            if (_scrollRect == null) return;

            // 1. Mobile-optimized vertical Elastic ScrollRect physics (preserve intentionally horizontal-only strips)
            bool horizontalOnly = _scrollRect.horizontal && !_scrollRect.vertical;
            if (!horizontalOnly)
            {
                _scrollRect.vertical = true;
                _scrollRect.horizontal = false;
            }
            _scrollRect.movementType = ScrollRect.MovementType.Elastic;
            _scrollRect.elasticity = 0.1f;
            _scrollRect.inertia = true;
            _scrollRect.decelerationRate = 0.135f;
            if (_scrollRect.scrollSensitivity < 35f)
                _scrollRect.scrollSensitivity = 35f;

            // 2. Ensure ScrollRect and Viewport BOTH have a raycastable Image (alpha >= 0.01f)
            //    so touching in the gap between cards ALWAYS triggers drag on iPhone Safari WebGL!
            EnsureRaycastImage(_scrollRect.gameObject);
            if (_scrollRect.viewport == null)
                _scrollRect.viewport = _scrollRect.GetComponent<RectTransform>();
            if (_scrollRect.viewport != null && _scrollRect.viewport.gameObject != _scrollRect.gameObject)
                EnsureRaycastImage(_scrollRect.viewport.gameObject);

            // 3. Attach ForwardDragToScrollRect to every interactive card/Button inside content
            BindChildDragForwarders();
        }

        private static void EnsureRaycastImage(GameObject go)
        {
            if (go == null) return;
            var img = go.GetComponent<Image>();
            if (img == null)
            {
                img = go.AddComponent<Image>();
                img.color = new Color(0f, 0f, 0f, 0.01f);
            }
            else if (img.color.a < 0.008f)
            {
                Color c = img.color;
                c.a = 0.01f;
                img.color = c;
            }
            img.raycastTarget = true;
        }

        public void BindChildDragForwarders()
        {
            if (_scrollRect == null || _scrollRect.content == null) return;
            Transform content = _scrollRect.content;
            _lastChildCount = content.childCount;

            // Forward from all Buttons / Selectables (except DraggableSlotUI & Slider)
            var selectables = content.GetComponentsInChildren<Selectable>(true);
            for (int i = 0; i < selectables.Length; i++)
            {
                var s = selectables[i];
                if (s == null) continue;
                if (s is Slider) continue;
                if (s.GetComponent<DraggableSlotUI>() != null) continue;
                if (s.GetComponent<ForwardDragToScrollRect>() == null)
                    s.gameObject.AddComponent<ForwardDragToScrollRect>();
            }

            // Forward from all card-level raycastable Images inside content
            var images = content.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                var img = images[i];
                if (img == null || !img.raycastTarget) continue;
                if (img.gameObject == _scrollRect.gameObject) continue;
                if (_scrollRect.viewport != null && img.gameObject == _scrollRect.viewport.gameObject) continue;
                if (img.GetComponent<Slider>() != null || img.GetComponentInParent<Slider>() != null) continue;
                if (img.GetComponent<DraggableSlotUI>() != null) continue;
                if (img.GetComponent<ForwardDragToScrollRect>() == null)
                    img.gameObject.AddComponent<ForwardDragToScrollRect>();
            }
        }

        private void Update()
        {
            if (_scrollRect == null || !_scrollRect.isActiveAndEnabled || _scrollRect.content == null)
                return;

            // Keep dynamically added list items (Build cards, Disks, Networks, Options...) wired
            if (_scrollRect.content.childCount != _lastChildCount)
                BindChildDragForwarders();

            ProcessSafariTouchScrollFallback();
        }

        private void ProcessSafariTouchScrollFallback()
        {
            Touchscreen ts = Touchscreen.current;
            if (ts == null) return;

            // Never interfere while an inventory Drag & Drop item ghost is active
            if (InventoryDragDropManager.Instance != null && InventoryDragDropManager.Instance.IsDragging)
            {
                ResetTouchTracking();
                return;
            }

            RectTransform vp = _scrollRect.viewport != null ? _scrollRect.viewport : _scrollRect.GetComponent<RectTransform>();
            if (vp == null) return;

            // Must actually be visible & interactable (not hidden behind alpha=0 CanvasGroup)
            if (!IsVisibleAndInteractable())
            {
                ResetTouchTracking();
                return;
            }

            Camera uiCam = (_rootCanvas != null && _rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? _rootCanvas.worldCamera
                : null;

            var touches = ts.touches;

            if (!_touchTracking)
            {
                for (int i = 0; i < touches.Count; i++)
                {
                    var t = touches[i];
                    var phase = t.phase.ReadValue();
                    if (phase != UnityEngine.InputSystem.TouchPhase.Began) continue;

                    Vector2 pos = t.position.ReadValue();
                    if (!RectTransformUtility.RectangleContainsScreenPoint(vp, pos, uiCam)) continue;

                    // Ignore if touch began on a Slider or DraggableSlotUI
                    if (IsTouchStartingOnSliderOrDraggable(pos)) continue;

                    _touchTracking = true;
                    _trackedTouchId = t.touchId.ReadValue();
                    _touchStartPos = pos;
                    _lastTouchPos = pos;
                    _isVerticalScrolling = false;
                    _lockedOutHorizontal = false;
                    _smoothedVelY = 0f;
                    break;
                }
                return;
            }

            // Locate the tracked finger
            TouchControl activeTouch = null;
            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                if (t.touchId.ReadValue() == _trackedTouchId)
                {
                    activeTouch = t;
                    break;
                }
            }

            if (activeTouch == null)
            {
                FinishTouchScroll();
                return;
            }

            var curPhase = activeTouch.phase.ReadValue();
            bool ended = curPhase == UnityEngine.InputSystem.TouchPhase.Ended ||
                         curPhase == UnityEngine.InputSystem.TouchPhase.Canceled ||
                         (!activeTouch.press.isPressed && !activeTouch.isInProgress);

            if (ended)
            {
                FinishTouchScroll();
                return;
            }

            Vector2 curPos = activeTouch.position.ReadValue();
            Vector2 frameDelta = curPos - _lastTouchPos;
            _lastTouchPos = curPos;

            if (_lockedOutHorizontal) return;

            if (!_isVerticalScrolling)
            {
                Vector2 total = curPos - _touchStartPos;
                if (total.magnitude < START_DRAG_PX) return;

                if (Mathf.Abs(total.x) > Mathf.Abs(total.y) * 1.35f)
                {
                    _lockedOutHorizontal = true;
                    return;
                }

                _isVerticalScrolling = true;
            }

            // If Unity's native EventSystem OnDrag already scrolled this frame, let native handle it (ZERO double-scroll!)
            if (Time.frameCount - _lastNativeDragFrame <= 1)
                return;

            // Safari iOS WebGL fallback: smoothly scroll content by exact finger delta!
            float scaleFactor = (_rootCanvas != null && _rootCanvas.scaleFactor > 0.01f) ? _rootCanvas.scaleFactor : 1f;
            float deltaY = frameDelta.y / scaleFactor;
            if (Mathf.Abs(deltaY) < 0.01f) return;

            // Cancel any pending button click while user is finger-scrolling
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
                EventSystem.current.SetSelectedGameObject(null);

            RectTransform content = _scrollRect.content;
            float contentH = content.rect.height;
            float vpH = vp.rect.height;
            float maxScroll = Mathf.Max(0f, contentH - vpH);

            Vector2 ap = content.anchoredPosition;
            float nextY = ap.y + deltaY;

            // Soft elastic resistance past top (0) and bottom (maxScroll)
            if (nextY < 0f)
                nextY = ap.y + deltaY * 0.35f;
            else if (nextY > maxScroll)
                nextY = ap.y + deltaY * 0.35f;

            content.anchoredPosition = new Vector2(ap.x, nextY);
            _scrollRect.velocity = Vector2.zero;

            float dt = Mathf.Max(0.004f, Time.unscaledDeltaTime);
            float instVel = deltaY / dt;
            _smoothedVelY = Mathf.Lerp(_smoothedVelY, instVel, 0.45f);
        }

        private void FinishTouchScroll()
        {
            if (_isVerticalScrolling && Time.frameCount - _lastNativeDragFrame > 1 && _scrollRect != null)
            {
                // Hand off smooth inertia velocity to Unity's ScrollRect!
                _scrollRect.velocity = new Vector2(0f, Mathf.Clamp(_smoothedVelY, -2800f, 2800f));
            }
            ResetTouchTracking();
        }

        private void ResetTouchTracking()
        {
            _touchTracking = false;
            _trackedTouchId = -1;
            _isVerticalScrolling = false;
            _lockedOutHorizontal = false;
            _smoothedVelY = 0f;
        }

        private bool IsVisibleAndInteractable()
        {
            Transform cur = transform;
            while (cur != null)
            {
                var cg = cur.GetComponent<CanvasGroup>();
                if (cg != null && (cg.alpha <= 0.01f || !cg.blocksRaycasts || !cg.interactable))
                    return false;
                cur = cur.parent;
            }
            return true;
        }

        private static bool IsTouchStartingOnSliderOrDraggable(Vector2 screenPos)
        {
            if (EventSystem.current == null) return false;
            var ped = new PointerEventData(EventSystem.current) { position = screenPos };
            var hits = new System.Collections.Generic.List<RaycastResult>(8);
            EventSystem.current.RaycastAll(ped, hits);
            for (int i = 0; i < hits.Count; i++)
            {
                var go = hits[i].gameObject;
                if (go == null) continue;
                if (go.GetComponentInParent<Slider>() != null) return true;
                if (go.GetComponentInParent<DraggableSlotUI>() != null) return true;
                break; // Only inspect top-most hit element
            }
            return false;
        }
    }
}
