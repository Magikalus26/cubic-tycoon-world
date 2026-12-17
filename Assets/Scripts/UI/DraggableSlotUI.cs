using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CubicTycoon
{
    public enum DragSlotKind
    {
        PlayerResource,       // InventorySystem._resourceSlots[slotIndex] (0..26)
        PlayerPickaxeLocked,  // Slot 1 Pickaxe (non-draggable, tap selects Slot 0)
        ChestSlot,            // ChestUIManager.ActiveChest._slots[slotIndex] (0..14)
        AEDriveBaySlot,       // AEUIManager.ActiveDriveBay slot (0..7) — disks ONLY
        FurnaceInput,         // ElectricFurnace primary input
        FurnaceCoal,          // ElectricFurnace secondary coal
        FurnaceOutput,        // ElectricFurnace output (drag out only)
        CrusherInput,         // OreCrusher input
        CrusherOutput,        // OreCrusher output (drag out only)
        CoalGenFuel,          // PowerGenerator (Coal) fuel slot
        RoostSingleChicken,   // RoostSingle chicken slot
        RoostSingleOutput,    // RoostSingle output (drag out only)
        RoostBreederParentA,  // RoostBreeder Parent A slot
        RoostBreederParentB,  // RoostBreeder Parent B slot
        RoostBreederOffspring,// RoostBreeder offspring output (drag out only)
        // Basic Early/Mid-Game Machines
        CoalFurnaceFuel,
        CoalFurnaceInput,
        CoalFurnaceOutput,
        WoodCutterInput,
        WoodCutterOutput,
        WoodCutterSawdust,
        StoneCutterInput,
        StoneCutterOutput,
        // Genetic Chicken Breeder + AutoSawmill + RoostCollector
        ChickenBreederParentA,
        ChickenBreederParentB,
        ChickenBreederBedding,
        ChickenBreederOutput,
        AutoSawmillOutput,
        RoostCollectorSlot,
        // Storage Drawers (Single-Item Massive Storage + Capacity Card + Framed Cosmetics)
        DrawerStorageSlot,
        DrawerUpgradeCard,
        DrawerCosmeticFront,
        DrawerCosmeticSides,
        // CardAssembler & Multi-Slot SmeltingFactory
        CardAssemblerInput,      // slotIndex 0=Copper, 1=Iron, 2=Glass, 3=Tungsten
        CardAssemblerOutput,     // crafted SlotUpgradeCard / SpeedUpgradeCard
        SmeltingFactorySlotCard, // 0..3 SlotUpgradeCard upgrade slots
        SmeltingFactorySpeedCard,// 0..1 SpeedUpgradeCard upgrade slots
        SmeltingFactoryInput,    // 0..4 parallel column input slots
        SmeltingFactoryOutput,   // 0..4 parallel column output slots
        // Hydraulic System (WaterPump)
        WaterPumpOutput          // Output-only WaterCell slot (drag out or click to collect)
    }

    /// <summary>
    /// Universal hybrid Mouse + iPhone 16e Touch Drag & Drop slot component attached to every
    /// Hotbar, Backpack, Chest, AE DriveBay, and Machine slot.
    /// Cleanly resolves ScrollRect vs Drag conflicts via 10px threshold / 0.15s short-hold,
    /// temporarily disabling the parent ScrollRect while dragging an item.
    /// </summary>
    public class DraggableSlotUI : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler,
        IDropHandler, IPointerClickHandler,
        IPointerEnterHandler, IPointerExitHandler
    {
        public DragSlotKind slotKind = DragSlotKind.PlayerResource;
        public int slotIndex = 0;

        [Header("Mobile Scroll Conflict Tuning")]
        [SerializeField] private float dragThresholdPx = 6f;
        [SerializeField] private float shortHoldSeconds = 0.12f;

        public bool IsDraggingItem => _isDraggingItem;
        public bool ShouldSuppressClick => Time.frameCount <= _suppressClickUntilFrame;

        private ScrollRect _parentScrollRect;
        private float _pointerDownTime;
        private Vector2 _pointerDownPos;
        private bool _isDraggingItem;
        private bool _forwardingToScroll;
        private int _suppressClickUntilFrame = -1;

        private Image _highlightImage;
        private Color _originalColor = Color.white;
        private bool _hasOriginalColor;
        private bool _isHighlighted;

        public static DraggableSlotUI Bind(GameObject go, DragSlotKind kind, int index = 0)
        {
            if (go == null) return null;
            var d = go.GetComponent<DraggableSlotUI>();
            if (d == null) d = go.AddComponent<DraggableSlotUI>();
            d.slotKind = kind;
            d.slotIndex = index;
            return d;
        }

        private void Awake()
        {
            _parentScrollRect = GetComponentInParent<ScrollRect>();
            _highlightImage = GetComponent<Image>();
        }

        private void OnDisable()
        {
            RestoreScrollRectIfNeeded();
            ClearHighlight();
            if (_isDraggingItem)
            {
                _isDraggingItem = false;
                InventoryDragDropManager.Instance?.CancelActiveDrag(this);
            }
            _forwardingToScroll = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_parentScrollRect == null) _parentScrollRect = GetComponentInParent<ScrollRect>();
            _pointerDownTime = Time.unscaledTime;
            _pointerDownPos = eventData.position;
            _isDraggingItem = false;
            _forwardingToScroll = false;
        }

        public void OnPointerUp(PointerEventData eventData) { }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (slotKind == DragSlotKind.PlayerPickaxeLocked)
            {
                ForwardBeginScroll(eventData);
                return;
            }

            var mgr = InventoryDragDropManager.EnsureInstance();
            bool hasItem = mgr != null && mgr.TryPeekSlot(this, out var stack) && stack.hasItem && stack.count > 0;

            if (!hasItem)
            {
                ForwardBeginScroll(eventData);
                return;
            }

            // Inside a scrollable list (Backpack / Chest / Dock): distinguish intentional item drag vs quick scroll swipe
            if (_parentScrollRect != null)
            {
                float heldTime = Time.unscaledTime - _pointerDownTime;
                Vector2 move = eventData.position - _pointerDownPos;
                float moveDist = move.magnitude;

                bool canScrollVert = _parentScrollRect.vertical;
                bool canScrollHoriz = _parentScrollRect.horizontal;

                // Short hold (>= 0.15s) always arms item drag immediately
                bool armedByHold = heldTime >= shortHoldSeconds;
                // Or movement >= 10px orthogonal to scroll axis (e.g. horizontal out of vertical grid, vertical out of horizontal dock)
                bool intentionalCrossDrag = moveDist >= dragThresholdPx &&
                    ((canScrollVert && !canScrollHoriz && Mathf.Abs(move.x) >= Mathf.Abs(move.y) * 0.65f) ||
                     (canScrollHoriz && !canScrollVert && Mathf.Abs(move.y) >= Mathf.Abs(move.x) * 0.65f) ||
                     (!canScrollVert && !canScrollHoriz));

                // If user swiped quickly along the scroll axis without holding, let the ScrollRect scroll smoothly
                if (!armedByHold && !intentionalCrossDrag && moveDist < dragThresholdPx * 3.5f &&
                    ((canScrollVert && Mathf.Abs(move.y) > Mathf.Abs(move.x) * 1.35f) ||
                     (canScrollHoriz && Mathf.Abs(move.x) > Mathf.Abs(move.y) * 1.35f)))
                {
                    ForwardBeginScroll(eventData);
                    return;
                }
            }

            StartItemDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_forwardingToScroll)
            {
                if (_parentScrollRect != null) _parentScrollRect.OnDrag(eventData);
                return;
            }

            if (!_isDraggingItem) return;

            InventoryDragDropManager.Instance?.UpdateDragPosition(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_forwardingToScroll)
            {
                if (_parentScrollRect != null) _parentScrollRect.OnEndDrag(eventData);
                _forwardingToScroll = false;
                return;
            }

            if (_isDraggingItem)
            {
                _isDraggingItem = false;
                _suppressClickUntilFrame = Time.frameCount + 2;
                RestoreScrollRectIfNeeded();
                InventoryDragDropManager.Instance?.EndActiveDrag(this, eventData);
            }
        }

        public void OnDrop(PointerEventData eventData)
        {
            ClearHighlight();
            InventoryDragDropManager.Instance?.HandleDropOn(this, eventData);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            // Keep fast tap behavior intact on all slots; suppress only right after a real drag release
            if (ShouldSuppressClick)
                return;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            var mgr = InventoryDragDropManager.Instance;
            if (mgr == null || !mgr.IsDragging || mgr.ActiveSource == this) return;
            if (slotKind == DragSlotKind.PlayerPickaxeLocked) return;

            bool compatible = true;
            if (mgr.TryPeekSlot(mgr.ActiveSource, out var draggedStack) && draggedStack.hasItem)
            {
                compatible = InventoryToMachineDragDrop.CanDropItemOnSlot(draggedStack.resourceType, mgr.ActiveSource.slotKind, slotKind);
            }

            if (compatible && slotKind == DragSlotKind.PlayerResource)
            {
                InventoryUI.Instance?.SetSlotDragHover(this, true);
            }

            if (_highlightImage != null && !_isHighlighted)
            {
                _originalColor = _highlightImage.color;
                _hasOriginalColor = true;
                Color tint = compatible
                    ? (slotKind == DragSlotKind.PlayerResource ? new Color(1.0f, 0.86f, 0.28f, 1.0f) : InventoryToMachineDragDrop.CompatibleTint)
                    : InventoryToMachineDragDrop.IncompatibleTint;
                _highlightImage.color = Color.Lerp(_originalColor, tint, 0.45f);
                _isHighlighted = true;
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            ClearHighlight();
        }

        private void StartItemDrag(PointerEventData eventData)
        {
            var mgr = InventoryDragDropManager.EnsureInstance();
            if (mgr == null || !mgr.BeginDrag(this, eventData))
                return;

            _isDraggingItem = true;
            _suppressClickUntilFrame = Time.frameCount + 2;

            // Temporarily disable parent ScrollRect so dragging never scrolls the window simultaneously!
            if (_parentScrollRect != null)
            {
                _parentScrollRect.StopMovement();
                _parentScrollRect.enabled = false;
            }
        }

        private void ForwardBeginScroll(PointerEventData eventData)
        {
            if (_parentScrollRect != null && _parentScrollRect.enabled)
            {
                _forwardingToScroll = true;
                _parentScrollRect.OnBeginDrag(eventData);
            }
        }

        private void RestoreScrollRectIfNeeded()
        {
            if (_parentScrollRect != null && !_parentScrollRect.enabled)
            {
                _parentScrollRect.enabled = true;
            }
        }

        private void ClearHighlight()
        {
            if (slotKind == DragSlotKind.PlayerResource)
                InventoryUI.Instance?.SetSlotDragHover(this, false);
            if (_isHighlighted && _highlightImage != null && _hasOriginalColor)
            {
                _highlightImage.color = _originalColor;
            }
            _isHighlighted = false;
        }
    }
}
