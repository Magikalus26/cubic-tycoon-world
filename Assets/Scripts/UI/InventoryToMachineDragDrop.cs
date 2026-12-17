using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Universal Inventory <-> Machine Drag & Drop controller (Safari iOS WebGL & PC Mouse):
    /// - Validates item compatibility against every machine slot in the game (CoalFurnace, ElectricFurnace,
    ///   OreCrusher, WoodCutter, StoneCutter, CoalGen, RoostSingle, RoostBreeder, ChickenBreederBlock,
    ///   AutoSawmill, RoostCollector, AE DriveBay & Player Inventory).
    /// - Illuminates all compatible target machine slots in bright green/cyan the instant a drag begins,
    ///   and restores all slot frames cleanly on OnEndDrag / OnDisable (zero stuck highlights or ghosts).
    /// - Sets EventSystem.pixelDragThreshold = 6 while a machine window is open for crisp immediate dragging.
    /// </summary>
    public class InventoryToMachineDragDrop : MonoBehaviour
    {
        public static InventoryToMachineDragDrop Instance { get; private set; }

        private struct HighlightedSlot
        {
            public Image image;
            public Color originalColor;
            public Outline addedOutline;
        }

        private readonly List<HighlightedSlot> _highlighted = new List<HighlightedSlot>(16);
        private bool _wasMachineDockOpen;

        public static readonly Color CompatibleTint = new Color(0.22f, 0.96f, 0.68f, 1.0f);
        public static readonly Color CompatibleOutline = new Color(0.24f, 1.00f, 0.78f, 0.98f);
        public static readonly Color IncompatibleTint = new Color(0.96f, 0.30f, 0.26f, 1.0f);

        public static InventoryToMachineDragDrop EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<InventoryToMachineDragDrop>(FindObjectsInactive.Include);
            if (Instance != null) return Instance;

            var mgr = InventoryDragDropManager.EnsureInstance();
            if (mgr != null)
                Instance = mgr.gameObject.AddComponent<InventoryToMachineDragDrop>();
            else
                Instance = new GameObject("InventoryToMachineDragDrop").AddComponent<InventoryToMachineDragDrop>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        private void OnDisable()
        {
            ClearAllCompatibilityHighlights();
        }

        private void OnDestroy()
        {
            ClearAllCompatibilityHighlights();
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            bool machineOpen = IsAnyMachineModalOpen();
            if (machineOpen != _wasMachineDockOpen)
            {
                _wasMachineDockOpen = machineOpen;
                if (EventSystem.current != null)
                    EventSystem.current.pixelDragThreshold = machineOpen ? 6 : 12;
                if (!machineOpen)
                    ClearAllCompatibilityHighlights();
            }
        }

        public static bool IsAnyMachineModalOpen()
        {
            var mu = FindAnyObjectByType<MachineUIManager>();
            if (mu != null && mu.IsMachineUIOpen) return true;
            if (BasicMachinesUIManager.Instance != null && BasicMachinesUIManager.Instance.IsOpen) return true;
            if (ChickenMachinesUIManager.Instance != null && ChickenMachinesUIManager.Instance.IsOpen) return true;
            if (StorageDrawerUIManager.Instance != null && StorageDrawerUIManager.Instance.IsOpen) return true;
            if (FactoryMachinesUIManager.Instance != null && FactoryMachinesUIManager.Instance.IsOpen) return true;
            var ae = FindAnyObjectByType<AEUIManager>();
            if (ae != null && ae.ActiveDriveBay != null && ae.driveBayPanelRoot != null && ae.driveBayPanelRoot.activeSelf) return true;
            return false;
        }

        /// <summary>
        /// Single source of truth for item -> target slot compatibility across ALL machines & inventories.
        /// </summary>
        public static bool CanDropItemOnSlot(ResourceType itemType, DragSlotKind srcKind, DragSlotKind dstKind)
        {
            if (dstKind == DragSlotKind.PlayerPickaxeLocked) return false;

            // Dragging OUT of any machine / chest / drive bay -> Player Inventory slot is always allowed (except non-disk checks handled in DriveBay)
            if (dstKind == DragSlotKind.PlayerResource || dstKind == DragSlotKind.ChestSlot)
                return true;

            if (dstKind == DragSlotKind.AEDriveBaySlot)
                return ResourceNode.IsAEDisk(itemType, out _, out _);

            // Output-only machine slots NEVER accept drops from inventory
            switch (dstKind)
            {
                case DragSlotKind.FurnaceOutput:
                case DragSlotKind.CrusherOutput:
                case DragSlotKind.RoostSingleOutput:
                case DragSlotKind.RoostBreederOffspring:
                case DragSlotKind.CoalFurnaceOutput:
                case DragSlotKind.WoodCutterOutput:
                case DragSlotKind.WoodCutterSawdust:
                case DragSlotKind.StoneCutterOutput:
                case DragSlotKind.ChickenBreederOutput:
                case DragSlotKind.AutoSawmillOutput:
                case DragSlotKind.RoostCollectorSlot:
                case DragSlotKind.CardAssemblerOutput:
                case DragSlotKind.SmeltingFactoryOutput:
                case DragSlotKind.WaterPumpOutput:
                    return false;
            }

            // Player -> Machine Input / Fuel / Parent compatibility matrix
            switch (dstKind)
            {
                case DragSlotKind.CoalFurnaceFuel:
                    return CoalFurnace.IsFuel(itemType);

                case DragSlotKind.CoalFurnaceInput:
                    return CoalFurnace.TryGetSmeltResult(itemType, out _);

                case DragSlotKind.FurnaceInput:
                    return ElectricFurnace.CanAcceptPrimaryInput(itemType);

                case DragSlotKind.FurnaceCoal:
                case DragSlotKind.CoalGenFuel:
                    return itemType == ResourceType.Coal;

                case DragSlotKind.CrusherInput:
                    return OreCrusher.TryGetOutputFor(itemType, out _);

                case DragSlotKind.WoodCutterInput:
                    return itemType == ResourceType.Wood;

                case DragSlotKind.StoneCutterInput:
                    return itemType == ResourceType.Stone || itemType == ResourceType.SteelIngot;

                case DragSlotKind.RoostSingleChicken:
                case DragSlotKind.RoostBreederParentA:
                case DragSlotKind.RoostBreederParentB:
                case DragSlotKind.ChickenBreederParentA:
                case DragSlotKind.ChickenBreederParentB:
                    return ResourceNode.IsChicken(itemType);

                case DragSlotKind.ChickenBreederBedding:
                    return itemType == ResourceType.Wood || itemType == ResourceType.Gravel;

                case DragSlotKind.DrawerStorageSlot:
                    {
                        var dr = StorageDrawerUIManager.Instance != null ? StorageDrawerUIManager.Instance.ActiveDrawer : null;
                        if (dr == null || !StorageDrawer.CanStoreResource(itemType)) return false;
                        return !dr.HasLockedItem || dr.LockedItemType == itemType;
                    }

                case DragSlotKind.DrawerUpgradeCard:
                    return StorageDrawer.IsDrawerUpgradeCard(itemType);

                case DragSlotKind.DrawerCosmeticFront:
                case DragSlotKind.DrawerCosmeticSides:
                    {
                        var dr = StorageDrawerUIManager.Instance != null ? StorageDrawerUIManager.Instance.ActiveDrawer : null;
                        return dr != null && dr.isFramed && StorageDrawer.IsValidCosmeticMaterial(itemType);
                    }

                case DragSlotKind.CardAssemblerInput:
                    return CardAssembler.IsValidIngredient(itemType);

                case DragSlotKind.SmeltingFactorySlotCard:
                    return itemType == ResourceType.SlotUpgradeCard;

                case DragSlotKind.SmeltingFactorySpeedCard:
                    return itemType == ResourceType.SpeedUpgradeCard;

                case DragSlotKind.SmeltingFactoryInput:
                    return SmeltingFactory.TryGetSmeltResult(itemType, out _);

                default:
                    return false;
            }
        }

        public static void NotifyDragStarted(DraggableSlotUI source, ResourceType draggedItem)
        {
            var inst = EnsureInstance();
            if (inst != null) inst.HighlightCompatibleSlots(source, draggedItem);
        }

        public static void NotifyDragEnded()
        {
            if (Instance != null) Instance.ClearAllCompatibilityHighlights();
        }

        private void HighlightCompatibleSlots(DraggableSlotUI source, ResourceType draggedItem)
        {
            ClearAllCompatibilityHighlights();
            if (source == null) return;

            var allSlots = FindObjectsByType<DraggableSlotUI>(FindObjectsInactive.Exclude);
            for (int i = 0; i < allSlots.Length; i++)
            {
                var slot = allSlots[i];
                if (slot == null || slot == source || !slot.isActiveAndEnabled) continue;

                // When dragging from player inventory, illuminate compatible MACHINE slots in bright green/cyan!
                // When dragging from a machine slot, illuminate Player Inventory dock slots so the player sees where to drop!
                bool shouldGlow = false;
                if (source.slotKind == DragSlotKind.PlayerResource && slot.slotKind != DragSlotKind.PlayerResource)
                {
                    shouldGlow = CanDropItemOnSlot(draggedItem, source.slotKind, slot.slotKind);
                }
                else if (source.slotKind != DragSlotKind.PlayerResource && slot.slotKind == DragSlotKind.PlayerResource)
                {
                    shouldGlow = true;
                }

                if (!shouldGlow) continue;

                var img = slot.GetComponent<Image>();
                if (img == null) continue;

                bool isPlayerTarget = slot.slotKind == DragSlotKind.PlayerResource;
                var entry = new HighlightedSlot
                {
                    image = img,
                    originalColor = img.color
                };
                Color glowTint = isPlayerTarget ? new Color(1.0f, 0.88f, 0.34f, 1.0f) : CompatibleTint;
                Color glowOutline = isPlayerTarget ? new Color(1.0f, 0.84f, 0.22f, 0.96f) : CompatibleOutline;
                img.color = Color.Lerp(img.color, glowTint, isPlayerTarget ? 0.28f : 0.42f);

                var existingOutline = slot.GetComponent<Outline>();
                if (existingOutline == null)
                {
                    var o = slot.gameObject.AddComponent<Outline>();
                    o.effectColor = glowOutline;
                    o.effectDistance = new Vector2(2.5f, -2.5f);
                    entry.addedOutline = o;
                }
                _highlighted.Add(entry);
            }
        }

        public void ClearAllCompatibilityHighlights()
        {
            for (int i = 0; i < _highlighted.Count; i++)
            {
                var h = _highlighted[i];
                if (h.image != null) h.image.color = h.originalColor;
                if (h.addedOutline != null) Destroy(h.addedOutline);
            }
            _highlighted.Clear();
        }
    }
}
