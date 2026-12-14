using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CubicTycoon
{
    /// <summary>
    /// Mobile 4-slot inventory system optimized for iPhone 16e:
    /// - Slot 0 (UI Slot 1): Dedicated Pickaxe (equipped by default, golden border)
    /// - Slots 1..3 (UI Slots 2..4): Stackable harvested resources (Wood, Stone, Coal, Copper, Iron, Diamond)
    /// - Selectable via finger tap or keyboard keys 1, 2, 3, 4.
    /// </summary>
    public class InventorySystem : MonoBehaviour
    {
        public struct ResourceStack
        {
            public bool hasItem;
            public ResourceType resourceType;
            public int count;
        }

        [Header("UI Slots (Length = 4)")]
        public InventorySlotUI[] slotWidgets;

        [Header("Icons")]
        public Sprite pickaxeIcon;
        public Sprite woodIcon;
        public Sprite stoneIcon;
        public Sprite coalIcon;
        public Sprite copperIcon;
        public Sprite ironIcon;
        public Sprite diamondIcon;

        public int SelectedSlotIndex { get; private set; } = 0;
        public bool IsPickaxeEquipped => SelectedSlotIndex == 0;
        public event Action<int> OnSelectedSlotChanged;

        private readonly ResourceStack[] _resourceSlots = new ResourceStack[3]; // Slots 1, 2, 3

        private void Start()
        {
            if (slotWidgets != null)
            {
                for (int i = 0; i < slotWidgets.Length; i++)
                {
                    if (slotWidgets[i] != null) slotWidgets[i].Bind(this, i);
                }
            }

            RefreshAllUI();
            SelectSlot(0);
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.digit1Key.wasPressedThisFrame) SelectSlot(0);
            else if (kb.digit2Key.wasPressedThisFrame) SelectSlot(1);
            else if (kb.digit3Key.wasPressedThisFrame) SelectSlot(2);
            else if (kb.digit4Key.wasPressedThisFrame) SelectSlot(3);
        }

        public void SelectSlot(int index)
        {
            if (index < 0 || index > 3) return;
            SelectedSlotIndex = index;

            if (slotWidgets != null)
            {
                for (int i = 0; i < slotWidgets.Length; i++)
                {
                    if (slotWidgets[i] != null) slotWidgets[i].SetSelected(i == SelectedSlotIndex);
                }
            }

            OnSelectedSlotChanged?.Invoke(SelectedSlotIndex);
        }

        /// <summary>
        /// Checks whether at least 1 unit of the given resource can fit (matching stack or free slot).
        /// Used by ResourceDrop before initiating magnetic pickup.
        /// </summary>
        public bool CanAddResource(ResourceType type)
        {
            for (int i = 0; i < _resourceSlots.Length; i++)
            {
                if (!_resourceSlots[i].hasItem || _resourceSlots[i].resourceType == type)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Adds harvested resource into matching stack or first free slot (Slots 2..4).
        /// Returns false when all 3 resource slots are occupied by different resource types.
        /// </summary>
        public bool TryAddResource(ResourceType type, int amount)
        {
            if (amount <= 0) return true;

            // 1. Stack onto existing matching slot
            for (int i = 0; i < _resourceSlots.Length; i++)
            {
                if (_resourceSlots[i].hasItem && _resourceSlots[i].resourceType == type)
                {
                    _resourceSlots[i].count += amount;
                    RefreshSlotUI(i + 1);
                    return true;
                }
            }

            // 2. Place into first free slot
            for (int i = 0; i < _resourceSlots.Length; i++)
            {
                if (!_resourceSlots[i].hasItem)
                {
                    _resourceSlots[i].hasItem = true;
                    _resourceSlots[i].resourceType = type;
                    _resourceSlots[i].count = amount;
                    RefreshSlotUI(i + 1);
                    return true;
                }
            }

            // Inventory full (all 3 resource slots taken by other types)
            return false;
        }

        public int GetCount(ResourceType type)
        {
            for (int i = 0; i < _resourceSlots.Length; i++)
            {
                if (_resourceSlots[i].hasItem && _resourceSlots[i].resourceType == type)
                    return _resourceSlots[i].count;
            }
            return 0;
        }

        private void RefreshAllUI()
        {
            if (slotWidgets == null) return;
            if (slotWidgets.Length > 0 && slotWidgets[0] != null)
            {
                slotWidgets[0].SetVisual(pickaxeIcon, 1, true);
            }
            for (int i = 1; i < slotWidgets.Length; i++)
            {
                RefreshSlotUI(i);
            }
        }

        private void RefreshSlotUI(int uiIndex)
        {
            if (slotWidgets == null || uiIndex <= 0 || uiIndex >= slotWidgets.Length) return;
            var widget = slotWidgets[uiIndex];
            if (widget == null) return;

            ResourceStack stack = _resourceSlots[uiIndex - 1];
            if (stack.hasItem && stack.count > 0)
            {
                widget.SetVisual(GetIcon(stack.resourceType), stack.count, false);
            }
            else
            {
                widget.SetVisual(null, 0, false);
            }
        }

        public Sprite GetIcon(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Wood:    return woodIcon;
                case ResourceType.Stone:   return stoneIcon;
                case ResourceType.Coal:    return coalIcon;
                case ResourceType.Copper:  return copperIcon;
                case ResourceType.Iron:    return ironIcon;
                case ResourceType.Diamond: return diamondIcon;
                default:                   return null;
            }
        }
    }
}
