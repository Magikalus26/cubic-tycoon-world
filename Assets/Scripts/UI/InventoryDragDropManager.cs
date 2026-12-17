using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Central Hybrid PC (Mouse) + iPhone 16e (Touch) Drag & Drop Manager:
    /// - Floating DragGhostIcon on top of MobileHUD_Canvas (CanvasGroup.blocksRaycasts = false, scale 1.15f,
    ///   +28px vertical touch offset so finger never hides the dragged icon on iPhone 16e).
    /// - Universal drop rules: Move (empty), Merge (same stackable item), Swap (different item), Cancel (outside).
    /// - Preserves AE2 Disk cellUuid and upgraded Chest tiers with ZERO item loss.
    /// - Automatically binds DraggableSlotUI to Hotbar, Backpack, Chests, AE_DriveBay, and all Machine slots,
    ///   plus provides a compact bottom Player Inventory Dock while any Machine / DriveBay window is open!
    /// - Triggers SaveSystem.SaveGame() automatically after every successful transfer.
    /// </summary>
    public class InventoryDragDropManager : MonoBehaviour
    {
        public static InventoryDragDropManager Instance { get; private set; }

        [Header("References")]
        public InventorySystem inventory;
        public ChestUIManager chestUI;
        public AEUIManager aeUI;
        public MachineUIManager machineUI;
        public PlayerMining playerMining;

        [Header("Floating Ghost Tuning")]
        [SerializeField] private float ghostScale = 1.15f;
        [SerializeField] private float touchVerticalOffsetPx = 28f;

        public bool IsDragging => ActiveSource != null;
        public DraggableSlotUI ActiveSource { get; private set; }
        public RectTransform GhostRect => _ghostRoot;

        private Canvas _rootCanvas;
        private RectTransform _ghostRoot;
        private Image _ghostIcon;
        private Text _ghostCountText;

        // Unused legacy dock fields removed — unified InventoryUI manages both État A & État B!

        public static InventoryDragDropManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<InventoryDragDropManager>();
            if (Instance != null) return Instance;

            GameObject canvasGo = GameObject.Find("MobileHUD_Canvas");
            if (canvasGo != null)
            {
                Instance = canvasGo.AddComponent<InventoryDragDropManager>();
            }
            else
            {
                var go = new GameObject("InventoryDragDropManager");
                Instance = go.AddComponent<InventoryDragDropManager>();
            }
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            ResolveReferences();
        }

        private void Start()
        {
            ResolveReferences();
            BuildGhostOverlay();
            InventoryUI.EnsureInstance();
            BindAllStaticSlots();
            InventoryToMachineDragDrop.EnsureInstance();

            if (inventory != null)
            {
                inventory.OnInventoryChanged += RefreshMachineDock;
            }
        }

        private void OnDisable()
        {
            FinishGhost();
        }

        private void OnDestroy()
        {
            if (inventory != null)
                inventory.OnInventoryChanged -= RefreshMachineDock;
            if (Instance == this) Instance = null;
        }

        private void ResolveReferences()
        {
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (chestUI == null) chestUI = FindAnyObjectByType<ChestUIManager>();
            if (aeUI == null) aeUI = FindAnyObjectByType<AEUIManager>();
            if (machineUI == null) machineUI = FindAnyObjectByType<MachineUIManager>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();
            if (_rootCanvas == null)
            {
                var go = GameObject.Find("MobileHUD_Canvas");
                if (go != null) _rootCanvas = go.GetComponent<Canvas>();
                if (_rootCanvas == null) _rootCanvas = FindAnyObjectByType<Canvas>();
            }
        }

        private void LateUpdate()
        {
            // Anti-stuck ghost safety: if drag source disappeared or became inactive, clean up ghost immediately!
            if (ActiveSource != null && (!ActiveSource || !ActiveSource.gameObject.activeInHierarchy))
            {
                FinishGhost();
            }

            if (_ghostRoot != null && _ghostRoot.gameObject.activeSelf)
            {
                _ghostRoot.SetAsLastSibling();
            }
        }

        public DraggableSlotUI GetDockSlot(int resourceSlotIndex)
        {
            var ui = InventoryUI.EnsureInstance();
            return ui != null ? ui.GetResourceSlotDrag(resourceSlotIndex) : null;
        }

        // ==========================================================
        // AUTO-BINDING ALL INVENTORY / CHEST / AE / MACHINE SLOTS
        // ==========================================================
        public void BindAllStaticSlots()
        {
            ResolveReferences();

            // 1. Hotbar (Slots 1..4) & Extended Backpack (Slots 1..28)
            if (inventory != null)
            {
                if (inventory.slotWidgets != null)
                {
                    for (int i = 0; i < inventory.slotWidgets.Length; i++)
                    {
                        if (inventory.slotWidgets[i] == null) continue;
                        if (i == 0)
                            DraggableSlotUI.Bind(inventory.slotWidgets[i].gameObject, DragSlotKind.PlayerPickaxeLocked, 0);
                        else
                            DraggableSlotUI.Bind(inventory.slotWidgets[i].gameObject, DragSlotKind.PlayerResource, i - 1);
                    }
                }
                if (inventory.backpackSlotWidgets != null)
                {
                    for (int i = 0; i < inventory.backpackSlotWidgets.Length; i++)
                    {
                        if (inventory.backpackSlotWidgets[i] == null) continue;
                        if (i == 0)
                            DraggableSlotUI.Bind(inventory.backpackSlotWidgets[i].gameObject, DragSlotKind.PlayerPickaxeLocked, 0);
                        else
                            DraggableSlotUI.Bind(inventory.backpackSlotWidgets[i].gameObject, DragSlotKind.PlayerResource, i - 1);
                    }
                }
            }

            // 2. Chest Split-Screen (Player 27 slots + Chest 15 slots)
            if (chestUI != null)
            {
                if (chestUI.playerSlotButtons != null)
                {
                    for (int i = 0; i < chestUI.playerSlotButtons.Length; i++)
                        if (chestUI.playerSlotButtons[i] != null)
                            DraggableSlotUI.Bind(chestUI.playerSlotButtons[i].gameObject, DragSlotKind.PlayerResource, i);
                }
                if (chestUI.chestSlotButtons != null)
                {
                    for (int i = 0; i < chestUI.chestSlotButtons.Length; i++)
                        if (chestUI.chestSlotButtons[i] != null)
                            DraggableSlotUI.Bind(chestUI.chestSlotButtons[i].gameObject, DragSlotKind.ChestSlot, i);
                }
            }

            // 3. AE Drive Bay (8 disk slots)
            if (aeUI != null && aeUI.baySlotButtons != null)
            {
                for (int i = 0; i < aeUI.baySlotButtons.Length; i++)
                    if (aeUI.baySlotButtons[i] != null)
                        DraggableSlotUI.Bind(aeUI.baySlotButtons[i].gameObject, DragSlotKind.AEDriveBaySlot, i);
            }

            // 4. Industrial Machines (Furnace, Crusher, CoalGen, RoostSingle, RoostBreeder)
            if (machineUI != null)
            {
                if (machineUI.furnaceInputSlotBtn != null)
                    DraggableSlotUI.Bind(machineUI.furnaceInputSlotBtn.gameObject, DragSlotKind.FurnaceInput, 0);
                if (machineUI.furnaceCoalSlotBtn != null)
                    DraggableSlotUI.Bind(machineUI.furnaceCoalSlotBtn.gameObject, DragSlotKind.FurnaceCoal, 0);
                if (machineUI.furnaceOutputSlotBtn != null)
                    DraggableSlotUI.Bind(machineUI.furnaceOutputSlotBtn.gameObject, DragSlotKind.FurnaceOutput, 0);

                if (machineUI.crusherInputSlotBtn != null)
                    DraggableSlotUI.Bind(machineUI.crusherInputSlotBtn.gameObject, DragSlotKind.CrusherInput, 0);
                if (machineUI.crusherOutputSlotBtn != null)
                    DraggableSlotUI.Bind(machineUI.crusherOutputSlotBtn.gameObject, DragSlotKind.CrusherOutput, 0);

                if (machineUI.coalGenDepositBtn != null)
                    DraggableSlotUI.Bind(machineUI.coalGenDepositBtn.gameObject, DragSlotKind.CoalGenFuel, 0);
                if (machineUI.coalGenWithdrawBtn != null)
                    DraggableSlotUI.Bind(machineUI.coalGenWithdrawBtn.gameObject, DragSlotKind.CoalGenFuel, 0);

                if (machineUI.roostSingleChickenSlotBtn != null)
                    DraggableSlotUI.Bind(machineUI.roostSingleChickenSlotBtn.gameObject, DragSlotKind.RoostSingleChicken, 0);
                if (machineUI.roostSingleOutputSlotBtn != null)
                    DraggableSlotUI.Bind(machineUI.roostSingleOutputSlotBtn.gameObject, DragSlotKind.RoostSingleOutput, 0);

                if (machineUI.roostBreederParentABtn != null)
                    DraggableSlotUI.Bind(machineUI.roostBreederParentABtn.gameObject, DragSlotKind.RoostBreederParentA, 0);
                if (machineUI.roostBreederParentBBtn != null)
                    DraggableSlotUI.Bind(machineUI.roostBreederParentBBtn.gameObject, DragSlotKind.RoostBreederParentB, 0);
                if (machineUI.roostBreederOffspringBtn != null)
                    DraggableSlotUI.Bind(machineUI.roostBreederOffspringBtn.gameObject, DragSlotKind.RoostBreederOffspring, 0);

                if (machineUI.sawmillCollectBtn != null)
                    DraggableSlotUI.Bind(machineUI.sawmillCollectBtn.gameObject, DragSlotKind.AutoSawmillOutput, 0);

                if (machineUI.roostCollectorSlotIcons != null)
                {
                    for (int i = 0; i < machineUI.roostCollectorSlotIcons.Length; i++)
                    {
                        var ic = machineUI.roostCollectorSlotIcons[i];
                        if (ic != null && ic.transform.parent != null)
                            DraggableSlotUI.Bind(ic.transform.parent.gameObject, DragSlotKind.RoostCollectorSlot, i);
                    }
                }
            }
        }

        // ==========================================================
        // DRAG LIFECYCLE & FLOATING GHOST ICON (+28px TOUCH OFFSET)
        // ==========================================================
        public bool BeginDrag(DraggableSlotUI source, PointerEventData eventData)
        {
            if (source == null || !TryPeekSlot(source, out var stack) || !stack.hasItem || stack.count <= 0)
                return false;

            ActiveSource = source;

            if (_ghostRoot == null) BuildGhostOverlay();
            if (_ghostRoot != null)
            {
                _ghostRoot.gameObject.SetActive(true);
                _ghostRoot.SetAsLastSibling();
                _ghostRoot.localScale = Vector3.one * ghostScale;

                Sprite sp = inventory != null ? inventory.GetIcon(stack.resourceType) : null;
                if (_ghostIcon != null)
                {
                    _ghostIcon.sprite = sp;
                    _ghostIcon.enabled = sp != null;
                    _ghostIcon.color = Color.white;
                }
                if (_ghostCountText != null)
                {
                    _ghostCountText.text = stack.count > 1 ? $"x{stack.count}" : "";
                }
                UpdateDragPosition(eventData);
            }
            InventoryToMachineDragDrop.NotifyDragStarted(source, stack.resourceType);
            return true;
        }

        public void UpdateDragPosition(PointerEventData eventData)
        {
            if (_ghostRoot == null || eventData == null) return;

            bool isTouch = Application.isMobilePlatform;
            if (eventData is ExtendedPointerEventData ext)
                isTouch = ext.pointerType == UIPointerType.Touch;

            float scaleFactor = _rootCanvas != null && _rootCanvas.scaleFactor > 0.01f ? _rootCanvas.scaleFactor : 1f;
            Vector2 pos = eventData.position;
            if (isTouch)
                pos.y += Mathf.Max(touchVerticalOffsetPx, touchVerticalOffsetPx * scaleFactor);

            _ghostRoot.position = pos;
        }

        public void HandleDropOn(DraggableSlotUI target, PointerEventData eventData)
        {
            if (ActiveSource == null || target == null) return;
            TryPerformDrop(ActiveSource, target);
            FinishGhost();
        }

        public void EndActiveDrag(DraggableSlotUI source, PointerEventData eventData)
        {
            if (ActiveSource != source) return;
            // If dropped outside any valid slot, nothing was mutated -> clean cancel with zero loss!
            FinishGhost();
        }

        public void CancelActiveDrag(DraggableSlotUI source)
        {
            if (ActiveSource != source) return;
            FinishGhost();
        }

        private void FinishGhost()
        {
            ActiveSource = null;
            if (_ghostRoot != null) _ghostRoot.gameObject.SetActive(false);
            InventoryToMachineDragDrop.NotifyDragEnded();
        }

        // ==========================================================
        // UNIVERSAL SLOT PEEK & ATOMIC DROP MATRIX
        // ==========================================================
        public bool TryPeekSlot(DraggableSlotUI slot, out InventorySystem.ResourceStack stack)
        {
            stack = default;
            if (slot == null) return false;
            ResolveReferences();

            switch (slot.slotKind)
            {
                case DragSlotKind.PlayerResource:
                    if (inventory == null) return false;
                    stack = inventory.GetResourceSlot(slot.slotIndex);
                    return true;

                case DragSlotKind.ChestSlot:
                    if (chestUI == null || chestUI.ActiveChest == null) return false;
                    stack = chestUI.ActiveChest.GetSlot(slot.slotIndex);
                    return true;

                case DragSlotKind.AEDriveBaySlot:
                    if (aeUI == null || aeUI.ActiveDriveBay == null) return false;
                    var cell = aeUI.ActiveDriveBay.GetMountedCell(slot.slotIndex);
                    if (cell != null)
                    {
                        stack = new InventorySystem.ResourceStack
                        {
                            hasItem = true,
                            resourceType = cell.GetDiskResourceType(),
                            count = 1,
                            cellUuid = cell.uuid
                        };
                    }
                    return true;

                case DragSlotKind.FurnaceInput:
                    if (machineUI == null || machineUI.ActiveFurnace == null) return false;
                    if (machineUI.ActiveFurnace.InputCount > 0)
                        stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = machineUI.ActiveFurnace.InputType, count = machineUI.ActiveFurnace.InputCount };
                    return true;

                case DragSlotKind.FurnaceCoal:
                    if (machineUI == null || machineUI.ActiveFurnace == null) return false;
                    if (machineUI.ActiveFurnace.SecondaryCoalCount > 0)
                        stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.Coal, count = machineUI.ActiveFurnace.SecondaryCoalCount };
                    return true;

                case DragSlotKind.FurnaceOutput:
                    if (machineUI == null || machineUI.ActiveFurnace == null) return false;
                    if (machineUI.ActiveFurnace.OutputCount > 0)
                        stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = machineUI.ActiveFurnace.OutputType, count = machineUI.ActiveFurnace.OutputCount };
                    return true;

                case DragSlotKind.CrusherInput:
                    if (machineUI == null || machineUI.ActiveCrusher == null) return false;
                    if (machineUI.ActiveCrusher.InputCount > 0)
                        stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = machineUI.ActiveCrusher.InputType, count = machineUI.ActiveCrusher.InputCount };
                    return true;

                case DragSlotKind.CrusherOutput:
                    if (machineUI == null || machineUI.ActiveCrusher == null) return false;
                    if (machineUI.ActiveCrusher.OutputCount > 0)
                        stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = machineUI.ActiveCrusher.OutputType, count = machineUI.ActiveCrusher.OutputCount };
                    return true;

                case DragSlotKind.CoalGenFuel:
                    if (machineUI == null || machineUI.ActiveCoalGen == null) return false;
                    if (machineUI.ActiveCoalGen.CoalStored > 0)
                        stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.Coal, count = machineUI.ActiveCoalGen.CoalStored };
                    return true;

                case DragSlotKind.RoostSingleChicken:
                    if (machineUI == null || machineUI.ActiveRoostSingle == null) return false;
                    if (machineUI.ActiveRoostSingle.HasChicken)
                        stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = machineUI.ActiveRoostSingle.ChickenType, count = 1 };
                    return true;

                case DragSlotKind.RoostSingleOutput:
                    if (machineUI == null || machineUI.ActiveRoostSingle == null) return false;
                    if (machineUI.ActiveRoostSingle.OutputCount > 0)
                        stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = machineUI.ActiveRoostSingle.OutputResourceType, count = machineUI.ActiveRoostSingle.OutputCount };
                    return true;

                case DragSlotKind.RoostBreederParentA:
                    if (machineUI == null || machineUI.ActiveRoostBreeder == null) return false;
                    if (machineUI.ActiveRoostBreeder.HasParentA)
                        stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = machineUI.ActiveRoostBreeder.ParentA, count = 1 };
                    return true;

                case DragSlotKind.RoostBreederParentB:
                    if (machineUI == null || machineUI.ActiveRoostBreeder == null) return false;
                    if (machineUI.ActiveRoostBreeder.HasParentB)
                        stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = machineUI.ActiveRoostBreeder.ParentB, count = 1 };
                    return true;

                case DragSlotKind.RoostBreederOffspring:
                    if (machineUI == null || machineUI.ActiveRoostBreeder == null) return false;
                    if (machineUI.ActiveRoostBreeder.OffspringCount > 0)
                        stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = machineUI.ActiveRoostBreeder.OffspringType, count = machineUI.ActiveRoostBreeder.OffspringCount };
                    return true;

                case DragSlotKind.CoalFurnaceFuel:
                    {
                        var cf = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveCoalFurnace : null;
                        if (cf == null) return false;
                        if (cf.FuelCount > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = cf.FuelType, count = cf.FuelCount };
                        return true;
                    }
                case DragSlotKind.CoalFurnaceInput:
                    {
                        var cf = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveCoalFurnace : null;
                        if (cf == null) return false;
                        if (cf.InputCount > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = cf.InputType, count = cf.InputCount };
                        return true;
                    }
                case DragSlotKind.CoalFurnaceOutput:
                    {
                        var cf = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveCoalFurnace : null;
                        if (cf == null) return false;
                        if (cf.OutputCount > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = cf.OutputType, count = cf.OutputCount };
                        return true;
                    }
                case DragSlotKind.WoodCutterInput:
                    {
                        var wc = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveWoodCutter : null;
                        if (wc == null) return false;
                        if (wc.InputWoodCount > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.Wood, count = wc.InputWoodCount };
                        return true;
                    }
                case DragSlotKind.WoodCutterOutput:
                    {
                        var wc = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveWoodCutter : null;
                        if (wc == null) return false;
                        if (wc.PrimaryOutputCount > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = wc.StoredPrimaryType, count = wc.PrimaryOutputCount };
                        return true;
                    }
                case DragSlotKind.WoodCutterSawdust:
                    {
                        var wc = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveWoodCutter : null;
                        if (wc == null) return false;
                        if (wc.SawdustOutputCount > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.Sawdust, count = wc.SawdustOutputCount };
                        return true;
                    }
                case DragSlotKind.StoneCutterInput:
                    {
                        var sc = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveStoneCutter : null;
                        if (sc == null) return false;
                        if (sc.InputCount > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = sc.InputType, count = sc.InputCount };
                        return true;
                    }
                case DragSlotKind.StoneCutterOutput:
                    {
                        var sc = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveStoneCutter : null;
                        if (sc == null) return false;
                        if (sc.OutputCount > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = sc.OutputType, count = sc.OutputCount };
                        return true;
                    }
                case DragSlotKind.ChickenBreederParentA:
                    {
                        var cb = ChickenMachinesUIManager.Instance != null ? ChickenMachinesUIManager.Instance.ActiveBreeder : null;
                        if (cb == null) return false;
                        if (cb.HasParentA) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = cb.ParentA, count = 1 };
                        return true;
                    }
                case DragSlotKind.ChickenBreederParentB:
                    {
                        var cb = ChickenMachinesUIManager.Instance != null ? ChickenMachinesUIManager.Instance.ActiveBreeder : null;
                        if (cb == null) return false;
                        if (cb.HasParentB) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = cb.ParentB, count = 1 };
                        return true;
                    }
                case DragSlotKind.ChickenBreederBedding:
                    {
                        var cb = ChickenMachinesUIManager.Instance != null ? ChickenMachinesUIManager.Instance.ActiveBreeder : null;
                        if (cb == null) return false;
                        if (cb.BeddingCount > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.Wood, count = cb.BeddingCount };
                        return true;
                    }
                case DragSlotKind.ChickenBreederOutput:
                    {
                        var cb = ChickenMachinesUIManager.Instance != null ? ChickenMachinesUIManager.Instance.ActiveBreeder : null;
                        if (cb == null) return false;
                        if (cb.OffspringCount > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = cb.OffspringType, count = cb.OffspringCount };
                        return true;
                    }
                case DragSlotKind.AutoSawmillOutput:
                    if (machineUI == null || machineUI.ActiveSawmill == null) return false;
                    if (machineUI.ActiveSawmill.WoodStored > 0)
                        stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.Wood, count = machineUI.ActiveSawmill.WoodStored };
                    return true;

                case DragSlotKind.RoostCollectorSlot:
                    if (machineUI == null || machineUI.ActiveRoostCollector == null) return false;
                    stack = machineUI.ActiveRoostCollector.GetSlot(slot.slotIndex);
                    return true;

                case DragSlotKind.DrawerStorageSlot:
                    {
                        var dr = StorageDrawerUIManager.Instance != null ? StorageDrawerUIManager.Instance.ActiveDrawer : null;
                        if (dr == null) return false;
                        if (dr.HasLockedItem && dr.StoredCount > 0)
                            stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = dr.LockedItemType, count = Mathf.Min(dr.StoredCount, inventory != null ? inventory.MaxStackPerSlot : 20) };
                        return true;
                    }
                case DragSlotKind.DrawerUpgradeCard:
                    {
                        var dr = StorageDrawerUIManager.Instance != null ? StorageDrawerUIManager.Instance.ActiveDrawer : null;
                        if (dr == null) return false;
                        if (dr.HasUpgradeCard)
                            stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = dr.EquippedCardType, count = 1 };
                        return true;
                    }
                case DragSlotKind.DrawerCosmeticFront:
                    {
                        var dr = StorageDrawerUIManager.Instance != null ? StorageDrawerUIManager.Instance.ActiveDrawer : null;
                        if (dr == null || !dr.isFramed) return false;
                        if (dr.HasFrontTexture)
                            stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = dr.FrontTextureResource, count = 1 };
                        return true;
                    }
                case DragSlotKind.DrawerCosmeticSides:
                    {
                        var dr = StorageDrawerUIManager.Instance != null ? StorageDrawerUIManager.Instance.ActiveDrawer : null;
                        if (dr == null || !dr.isFramed) return false;
                        if (dr.HasSideTexture)
                            stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = dr.SideTextureResource, count = 1 };
                        return true;
                    }
                case DragSlotKind.CardAssemblerInput:
                    {
                        var ca = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveCardAssembler : null;
                        if (ca == null) return false;
                        int cnt = ca.GetIngredientCount(slot.slotIndex);
                        if (cnt > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = CardAssembler.GetSlotResourceType(slot.slotIndex), count = cnt };
                        return true;
                    }
                case DragSlotKind.CardAssemblerOutput:
                    {
                        var ca = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveCardAssembler : null;
                        if (ca == null) return false;
                        if (ca.OutputCount > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = ca.OutputType, count = ca.OutputCount };
                        return true;
                    }
                case DragSlotKind.SmeltingFactorySlotCard:
                    {
                        var sf = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveSmeltingFactory : null;
                        if (sf == null) return false;
                        if (slot.slotIndex < sf.EquippedSlotCards) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.SlotUpgradeCard, count = 1 };
                        return true;
                    }
                case DragSlotKind.SmeltingFactorySpeedCard:
                    {
                        var sf = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveSmeltingFactory : null;
                        if (sf == null) return false;
                        if (slot.slotIndex < sf.EquippedSpeedCards) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.SpeedUpgradeCard, count = 1 };
                        return true;
                    }
                case DragSlotKind.SmeltingFactoryInput:
                    {
                        var sf = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveSmeltingFactory : null;
                        if (sf == null) return false;
                        var c = sf.GetColumn(slot.slotIndex);
                        if (c.inputCount > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = c.inputType, count = c.inputCount };
                        return true;
                    }
                case DragSlotKind.SmeltingFactoryOutput:
                    {
                        var sf = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveSmeltingFactory : null;
                        if (sf == null) return false;
                        var c = sf.GetColumn(slot.slotIndex);
                        if (c.outputCount > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = c.outputType, count = c.outputCount };
                        return true;
                    }
                case DragSlotKind.WaterPumpOutput:
                    {
                        var wp = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveWaterPump : null;
                        if (wp == null) return false;
                        if (wp.WaterCellCount > 0) stack = new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.WaterCell, count = wp.WaterCellCount };
                        return true;
                    }
            }
            return false;
        }

        public bool TryPerformDrop(DraggableSlotUI src, DraggableSlotUI dst)
        {
            if (src == null || dst == null) return false;
            if (src.slotKind == dst.slotKind && src.slotIndex == dst.slotIndex) return false;
            if (src.slotKind == DragSlotKind.PlayerPickaxeLocked || dst.slotKind == DragSlotKind.PlayerPickaxeLocked)
                return false;

            ResolveReferences();
            if (!TryPeekSlot(src, out var srcStack) || !srcStack.hasItem || srcStack.count <= 0)
                return false;

            bool moved = false;

            // 1. General Inventory / Chest Pair (supports Move, Merge, Swap + AE2 Disk UUID preservation!)
            if (IsGeneralStorageSlot(src.slotKind) && IsGeneralStorageSlot(dst.slotKind))
            {
                moved = TransferBetweenGeneralSlots(src, dst);
            }
            // 2. AE2 Drive Bay Pair (Player <-> DriveBay or DriveBay <-> DriveBay — strictly Disks only!)
            else if (src.slotKind == DragSlotKind.AEDriveBaySlot || dst.slotKind == DragSlotKind.AEDriveBaySlot)
            {
                moved = TransferInvolvingDriveBay(src, dst, srcStack);
            }
            // 3. Machine Input / Output Pair (Player <-> Furnace / Crusher / CoalGen / RoostSingle / RoostBreeder)
            else if (src.slotKind == DragSlotKind.PlayerResource && IsMachineSlot(dst.slotKind))
            {
                moved = TransferPlayerToMachine(src.slotIndex, srcStack, dst.slotKind, dst.slotIndex);
            }
            else if (IsMachineSlot(src.slotKind) && dst.slotKind == DragSlotKind.PlayerResource)
            {
                moved = TransferMachineToPlayer(src.slotKind, src.slotIndex, dst.slotIndex);
            }

            if (moved)
            {
                RefreshAllOpenUIs();
                SaveSystem.SaveGame();
            }
            return moved;
        }

        private static bool IsGeneralStorageSlot(DragSlotKind k) =>
            k == DragSlotKind.PlayerResource || k == DragSlotKind.ChestSlot;

        private static bool IsMachineSlot(DragSlotKind k) =>
            k == DragSlotKind.FurnaceInput || k == DragSlotKind.FurnaceCoal || k == DragSlotKind.FurnaceOutput ||
            k == DragSlotKind.CrusherInput || k == DragSlotKind.CrusherOutput ||
            k == DragSlotKind.CoalGenFuel ||
            k == DragSlotKind.RoostSingleChicken || k == DragSlotKind.RoostSingleOutput ||
            k == DragSlotKind.RoostBreederParentA || k == DragSlotKind.RoostBreederParentB || k == DragSlotKind.RoostBreederOffspring ||
            k == DragSlotKind.CoalFurnaceFuel || k == DragSlotKind.CoalFurnaceInput || k == DragSlotKind.CoalFurnaceOutput ||
            k == DragSlotKind.WoodCutterInput || k == DragSlotKind.WoodCutterOutput || k == DragSlotKind.WoodCutterSawdust ||
            k == DragSlotKind.StoneCutterInput || k == DragSlotKind.StoneCutterOutput ||
            k == DragSlotKind.ChickenBreederParentA || k == DragSlotKind.ChickenBreederParentB ||
            k == DragSlotKind.ChickenBreederBedding || k == DragSlotKind.ChickenBreederOutput ||
            k == DragSlotKind.AutoSawmillOutput || k == DragSlotKind.RoostCollectorSlot ||
            k == DragSlotKind.DrawerStorageSlot || k == DragSlotKind.DrawerUpgradeCard ||
            k == DragSlotKind.DrawerCosmeticFront || k == DragSlotKind.DrawerCosmeticSides ||
            k == DragSlotKind.CardAssemblerInput || k == DragSlotKind.CardAssemblerOutput ||
            k == DragSlotKind.SmeltingFactorySlotCard || k == DragSlotKind.SmeltingFactorySpeedCard ||
            k == DragSlotKind.SmeltingFactoryInput || k == DragSlotKind.SmeltingFactoryOutput ||
            k == DragSlotKind.WaterPumpOutput;

        private bool TransferBetweenGeneralSlots(DraggableSlotUI src, DraggableSlotUI dst)
        {
            if (!TryPeekSlot(src, out var s) || !s.hasItem || s.count <= 0) return false;
            if (!TryPeekSlot(dst, out var d)) return false;

            int dstMax = dst.slotKind == DragSlotKind.PlayerResource
                ? (inventory != null ? inventory.MaxStackPerSlot : 20)
                : (chestUI != null && chestUI.ActiveChest != null ? chestUI.ActiveChest.MaxStackPerSlot : 20);

            bool sIsUnique = ResourceNode.IsAEDisk(s.resourceType, out _, out _) || !string.IsNullOrEmpty(s.cellUuid);
            bool dIsUnique = ResourceNode.IsAEDisk(d.resourceType, out _, out _) || !string.IsNullOrEmpty(d.cellUuid);

            // Case 1: Target empty -> Move full stack (including cellUuid!)
            if (!d.hasItem || d.count <= 0)
            {
                WriteGeneralSlot(dst, s);
                WriteGeneralSlot(src, default);
                return true;
            }

            // Case 2: Same stackable item (never stack AE2 disks or sealed Drawers!) -> Merge
            if (!sIsUnique && !dIsUnique && d.resourceType == s.resourceType && d.count < dstMax)
            {
                int space = dstMax - d.count;
                int move = Mathf.Min(space, s.count);
                d.count += move;
                s.count -= move;
                WriteGeneralSlot(dst, d);
                WriteGeneralSlot(src, s.count > 0 ? s : default);
                return true;
            }

            // Case 3: Different item (or full stack / disk) -> Atomic Swap
            WriteGeneralSlot(dst, s);
            WriteGeneralSlot(src, d);
            return true;
        }

        private void WriteGeneralSlot(DraggableSlotUI slot, InventorySystem.ResourceStack stack)
        {
            if (slot.slotKind == DragSlotKind.PlayerResource && inventory != null)
            {
                inventory.SetResourceSlotAndRefresh(slot.slotIndex, stack);
            }
            else if (slot.slotKind == DragSlotKind.ChestSlot && chestUI != null && chestUI.ActiveChest != null)
            {
                chestUI.ActiveChest.SetSlotRaw(slot.slotIndex, stack);
            }
        }

        private bool TransferInvolvingDriveBay(DraggableSlotUI src, DraggableSlotUI dst, InventorySystem.ResourceStack srcStack)
        {
            if (aeUI == null || aeUI.ActiveDriveBay == null || inventory == null) return false;
            var bay = aeUI.ActiveDriveBay;

            // Bay -> Bay (move or swap disks cleanly between slots 0..7)
            if (src.slotKind == DragSlotKind.AEDriveBaySlot && dst.slotKind == DragSlotKind.AEDriveBaySlot)
            {
                var cellA = bay.RemoveCell(src.slotIndex);
                if (cellA == null) return false;
                var cellB = bay.RemoveCell(dst.slotIndex);
                bay.InsertCell(dst.slotIndex, cellA);
                if (cellB != null) bay.InsertCell(src.slotIndex, cellB);
                return true;
            }

            // Player -> Bay (STRICTLY AE2 disks only!)
            if (src.slotKind == DragSlotKind.PlayerResource && dst.slotKind == DragSlotKind.AEDriveBaySlot)
            {
                if (!ResourceNode.IsAEDisk(srcStack.resourceType, out var cat, out var tier))
                {
                    if (playerMining != null)
                        playerMining.ShowExternalToast("Seuls les disques AE2 vont dans la Baie !", new Color(1f, 0.42f, 0.28f));
                    return false;
                }

                var cellToInsert = AENetworkManager.EnsureInstance().GetOrCreateCell(srcStack.cellUuid, cat, tier);
                var existingBayCell = bay.RemoveCell(dst.slotIndex);

                if (!bay.InsertCell(dst.slotIndex, cellToInsert))
                {
                    // Rollback safely
                    if (existingBayCell != null) bay.InsertCell(dst.slotIndex, existingBayCell);
                    return false;
                }

                // Swap existing bay disk into the source player slot, or clear source player slot!
                if (existingBayCell != null)
                {
                    inventory.SetResourceSlotAndRefresh(src.slotIndex, new InventorySystem.ResourceStack
                    {
                        hasItem = true,
                        resourceType = existingBayCell.GetDiskResourceType(),
                        count = 1,
                        cellUuid = existingBayCell.uuid
                    });
                }
                else
                {
                    inventory.SetResourceSlotAndRefresh(src.slotIndex, default);
                }
                return true;
            }

            // Bay -> Player (empty target or swap with another disk in player slot!)
            if (src.slotKind == DragSlotKind.AEDriveBaySlot && dst.slotKind == DragSlotKind.PlayerResource)
            {
                var dstStack = inventory.GetResourceSlot(dst.slotIndex);
                if (dstStack.hasItem && dstStack.count > 0)
                {
                    // Swap only if player target slot ALSO holds an AE2 disk!
                    if (!ResourceNode.IsAEDisk(dstStack.resourceType, out var dCat, out var dTier))
                    {
                        if (playerMining != null)
                            playerMining.ShowExternalToast("Déposez le disque sur une case vide ou un autre disque !", new Color(1f, 0.72f, 0.28f));
                        return false;
                    }
                    var removedFromBay = bay.RemoveCell(src.slotIndex);
                    if (removedFromBay == null) return false;
                    var fromPlayerCell = AENetworkManager.EnsureInstance().GetOrCreateCell(dstStack.cellUuid, dCat, dTier);
                    bay.InsertCell(src.slotIndex, fromPlayerCell);
                    inventory.SetResourceSlotAndRefresh(dst.slotIndex, new InventorySystem.ResourceStack
                    {
                        hasItem = true,
                        resourceType = removedFromBay.GetDiskResourceType(),
                        count = 1,
                        cellUuid = removedFromBay.uuid
                    });
                    return true;
                }
                else
                {
                    var removedFromBay = bay.RemoveCell(src.slotIndex);
                    if (removedFromBay == null) return false;
                    inventory.SetResourceSlotAndRefresh(dst.slotIndex, new InventorySystem.ResourceStack
                    {
                        hasItem = true,
                        resourceType = removedFromBay.GetDiskResourceType(),
                        count = 1,
                        cellUuid = removedFromBay.uuid
                    });
                    return true;
                }
            }

            return false;
        }

        private bool TransferPlayerToMachine(int playerSlotIdx, InventorySystem.ResourceStack srcStack, DragSlotKind dstKind, int dstIndex = 0)
        {
            if (inventory == null) return false;
            if (!InventoryToMachineDragDrop.CanDropItemOnSlot(srcStack.resourceType, DragSlotKind.PlayerResource, dstKind))
            {
                if (dstKind == DragSlotKind.CoalFurnaceInput)
                {
                    string rejectMsg = CoalFurnace.GetInputRejectionReason(srcStack.resourceType);
                    if (!string.IsNullOrEmpty(rejectMsg))
                        FindAnyObjectByType<PlayerMining>()?.ShowExternalToast(rejectMsg, new Color(1.0f, 0.42f, 0.24f));
                }
                return false;
            }

            switch (dstKind)
            {
                case DragSlotKind.CoalFurnaceFuel:
                    {
                        var cf = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveCoalFurnace : null;
                        if (cf == null || !CoalFurnace.IsFuel(srcStack.resourceType)) return false;
                        int added = cf.AddFuel(srcStack.resourceType, srcStack.count);
                        if (added <= 0) return false;
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, added);
                        return true;
                    }
                case DragSlotKind.CoalFurnaceInput:
                    {
                        var cf = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveCoalFurnace : null;
                        if (cf == null || !CoalFurnace.TryGetSmeltResult(srcStack.resourceType, out _)) return false;
                        if (cf.InputCount > 0 && cf.InputType != srcStack.resourceType)
                        {
                            int oldCnt = cf.RemoveInput(cf.InputCount, out ResourceType oldType);
                            int addedSwap = cf.AddInput(srcStack.resourceType, srcStack.count);
                            if (addedSwap > 0)
                            {
                                inventory.SetResourceSlotAndRefresh(playerSlotIdx, new InventorySystem.ResourceStack { hasItem = true, resourceType = oldType, count = oldCnt });
                                return true;
                            }
                            cf.AddInput(oldType, oldCnt);
                            return false;
                        }
                        int added = cf.AddInput(srcStack.resourceType, srcStack.count);
                        if (added <= 0) return false;
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, added);
                        return true;
                    }
                case DragSlotKind.WoodCutterInput:
                    {
                        var wc = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveWoodCutter : null;
                        if (wc == null || srcStack.resourceType != ResourceType.Wood) return false;
                        int added = wc.AddWood(srcStack.count);
                        if (added <= 0) return false;
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, added);
                        return true;
                    }
                case DragSlotKind.StoneCutterInput:
                    {
                        var sc = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveStoneCutter : null;
                        if (sc == null) return false;
                        int added = sc.AddInput(srcStack.resourceType, srcStack.count);
                        if (added <= 0) return false;
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, added);
                        return true;
                    }
                case DragSlotKind.ChickenBreederParentA:
                    {
                        var cb = ChickenMachinesUIManager.Instance != null ? ChickenMachinesUIManager.Instance.ActiveBreeder : null;
                        if (cb == null || !ResourceNode.IsChicken(srcStack.resourceType)) return false;
                        if (cb.HasParentA)
                        {
                            if (srcStack.count != 1) return false;
                            cb.RemoveParentA(out ResourceType oldA);
                            cb.SetParentA(srcStack.resourceType);
                            inventory.SetResourceSlotAndRefresh(playerSlotIdx, new InventorySystem.ResourceStack { hasItem = true, resourceType = oldA, count = 1 });
                            return true;
                        }
                        if (!cb.SetParentA(srcStack.resourceType)) return false;
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, 1);
                        return true;
                    }
                case DragSlotKind.ChickenBreederParentB:
                    {
                        var cb = ChickenMachinesUIManager.Instance != null ? ChickenMachinesUIManager.Instance.ActiveBreeder : null;
                        if (cb == null || !ResourceNode.IsChicken(srcStack.resourceType)) return false;
                        if (cb.HasParentB)
                        {
                            if (srcStack.count != 1) return false;
                            cb.RemoveParentB(out ResourceType oldB);
                            cb.SetParentB(srcStack.resourceType);
                            inventory.SetResourceSlotAndRefresh(playerSlotIdx, new InventorySystem.ResourceStack { hasItem = true, resourceType = oldB, count = 1 });
                            return true;
                        }
                        if (!cb.SetParentB(srcStack.resourceType)) return false;
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, 1);
                        return true;
                    }
                case DragSlotKind.ChickenBreederBedding:
                    {
                        var cb = ChickenMachinesUIManager.Instance != null ? ChickenMachinesUIManager.Instance.ActiveBreeder : null;
                        if (cb == null) return false;
                        int added = cb.AddBedding(srcStack.resourceType, srcStack.count);
                        if (added <= 0) return false;
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, added);
                        return true;
                    }
                case DragSlotKind.FurnaceInput:
                    if (machineUI == null || machineUI.ActiveFurnace == null) return false;
                    if (!ElectricFurnace.CanAcceptPrimaryInput(srcStack.resourceType)) return false;
                    // If furnace has a different input item, swap cleanly!
                    if (machineUI.ActiveFurnace.InputCount > 0 && machineUI.ActiveFurnace.InputType != srcStack.resourceType)
                    {
                        int oldCnt = machineUI.ActiveFurnace.RemovePrimaryInput(machineUI.ActiveFurnace.InputCount, out ResourceType oldType);
                        int added = machineUI.ActiveFurnace.AddPrimaryInput(srcStack.resourceType, srcStack.count);
                        if (added > 0)
                        {
                            inventory.SetResourceSlotAndRefresh(playerSlotIdx, new InventorySystem.ResourceStack { hasItem = true, resourceType = oldType, count = oldCnt });
                            return true;
                        }
                        machineUI.ActiveFurnace.AddPrimaryInput(oldType, oldCnt);
                        return false;
                    }
                    {
                        int added = machineUI.ActiveFurnace.AddPrimaryInput(srcStack.resourceType, srcStack.count);
                        if (added <= 0) return false;
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, added);
                        return true;
                    }

                case DragSlotKind.FurnaceCoal:
                    if (machineUI.ActiveFurnace == null || srcStack.resourceType != ResourceType.Coal) return false;
                    {
                        int added = machineUI.ActiveFurnace.AddSecondaryCoal(srcStack.count);
                        if (added <= 0) return false;
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, added);
                        return true;
                    }

                case DragSlotKind.CrusherInput:
                    if (machineUI.ActiveCrusher == null || !OreCrusher.TryGetOutputFor(srcStack.resourceType, out _)) return false;
                    if (machineUI.ActiveCrusher.InputCount > 0 && machineUI.ActiveCrusher.InputType != srcStack.resourceType)
                    {
                        int oldCnt = machineUI.ActiveCrusher.RemoveInput(machineUI.ActiveCrusher.InputCount, out ResourceType oldType);
                        int added = machineUI.ActiveCrusher.AddInput(srcStack.resourceType, srcStack.count);
                        if (added > 0)
                        {
                            inventory.SetResourceSlotAndRefresh(playerSlotIdx, new InventorySystem.ResourceStack { hasItem = true, resourceType = oldType, count = oldCnt });
                            return true;
                        }
                        machineUI.ActiveCrusher.AddInput(oldType, oldCnt);
                        return false;
                    }
                    {
                        int added = machineUI.ActiveCrusher.AddInput(srcStack.resourceType, srcStack.count);
                        if (added <= 0) return false;
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, added);
                        return true;
                    }

                case DragSlotKind.CoalGenFuel:
                    if (machineUI.ActiveCoalGen == null || srcStack.resourceType != ResourceType.Coal) return false;
                    {
                        int added = machineUI.ActiveCoalGen.AddCoal(srcStack.count);
                        if (added <= 0) return false;
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, added);
                        return true;
                    }

                case DragSlotKind.RoostSingleChicken:
                    if (machineUI.ActiveRoostSingle == null || !ResourceNode.IsChicken(srcStack.resourceType)) return false;
                    if (machineUI.ActiveRoostSingle.HasChicken)
                    {
                        // Swap chickens if single count
                        if (srcStack.count != 1) return false;
                        machineUI.ActiveRoostSingle.RemoveChicken(out ResourceType oldC);
                        machineUI.ActiveRoostSingle.SetChicken(srcStack.resourceType);
                        inventory.SetResourceSlotAndRefresh(playerSlotIdx, new InventorySystem.ResourceStack { hasItem = true, resourceType = oldC, count = 1 });
                        return true;
                    }
                    if (!machineUI.ActiveRoostSingle.SetChicken(srcStack.resourceType)) return false;
                    DeductFromPlayerSlot(playerSlotIdx, srcStack, 1);
                    return true;

                case DragSlotKind.RoostBreederParentA:
                    if (machineUI.ActiveRoostBreeder == null || !ResourceNode.IsChicken(srcStack.resourceType)) return false;
                    if (machineUI.ActiveRoostBreeder.HasParentA)
                    {
                        if (srcStack.count != 1) return false;
                        machineUI.ActiveRoostBreeder.RemoveParentA(out ResourceType oldA);
                        machineUI.ActiveRoostBreeder.SetParentA(srcStack.resourceType);
                        inventory.SetResourceSlotAndRefresh(playerSlotIdx, new InventorySystem.ResourceStack { hasItem = true, resourceType = oldA, count = 1 });
                        return true;
                    }
                    if (!machineUI.ActiveRoostBreeder.SetParentA(srcStack.resourceType)) return false;
                    DeductFromPlayerSlot(playerSlotIdx, srcStack, 1);
                    return true;

                case DragSlotKind.RoostBreederParentB:
                    if (machineUI.ActiveRoostBreeder == null || !ResourceNode.IsChicken(srcStack.resourceType)) return false;
                    if (machineUI.ActiveRoostBreeder.HasParentB)
                    {
                        if (srcStack.count != 1) return false;
                        machineUI.ActiveRoostBreeder.RemoveParentB(out ResourceType oldB);
                        machineUI.ActiveRoostBreeder.SetParentB(srcStack.resourceType);
                        inventory.SetResourceSlotAndRefresh(playerSlotIdx, new InventorySystem.ResourceStack { hasItem = true, resourceType = oldB, count = 1 });
                        return true;
                    }
                    if (!machineUI.ActiveRoostBreeder.SetParentB(srcStack.resourceType)) return false;
                    DeductFromPlayerSlot(playerSlotIdx, srcStack, 1);
                    return true;

                case DragSlotKind.DrawerStorageSlot:
                    {
                        var dr = StorageDrawerUIManager.Instance != null ? StorageDrawerUIManager.Instance.ActiveDrawer : null;
                        if (dr == null) return false;
                        if (dr.TryDeposit(srcStack.resourceType, srcStack.count, out int accepted) && accepted > 0)
                        {
                            DeductFromPlayerSlot(playerSlotIdx, srcStack, accepted);
                            return true;
                        }
                        return false;
                    }

                case DragSlotKind.DrawerUpgradeCard:
                    {
                        var dr = StorageDrawerUIManager.Instance != null ? StorageDrawerUIManager.Instance.ActiveDrawer : null;
                        if (dr == null) return false;
                        if (!dr.TryEquipUpgradeCard(srcStack.resourceType, out bool hadPrev, out ResourceType prevCard, out string err))
                        {
                            if (!string.IsNullOrEmpty(err))
                                FindAnyObjectByType<PlayerMining>()?.ShowExternalToast(err, new Color(1.0f, 0.36f, 0.28f));
                            return false;
                        }
                        if (hadPrev && srcStack.count == 1)
                        {
                            inventory.SetResourceSlotAndRefresh(playerSlotIdx, new InventorySystem.ResourceStack { hasItem = true, resourceType = prevCard, count = 1 });
                        }
                        else
                        {
                            DeductFromPlayerSlot(playerSlotIdx, srcStack, 1);
                            if (hadPrev) inventory.TryAddResource(prevCard, 1);
                        }
                        return true;
                    }

                case DragSlotKind.DrawerCosmeticFront:
                    {
                        var dr = StorageDrawerUIManager.Instance != null ? StorageDrawerUIManager.Instance.ActiveDrawer : null;
                        if (dr == null || !dr.isFramed) return false;
                        if (!dr.TrySetFrontTexture(srcStack.resourceType, out bool hadPrev, out ResourceType prevMat)) return false;
                        if (hadPrev && srcStack.count == 1)
                            inventory.SetResourceSlotAndRefresh(playerSlotIdx, new InventorySystem.ResourceStack { hasItem = true, resourceType = prevMat, count = 1 });
                        else
                        {
                            DeductFromPlayerSlot(playerSlotIdx, srcStack, 1);
                            if (hadPrev) inventory.TryAddResource(prevMat, 1);
                        }
                        return true;
                    }

                case DragSlotKind.DrawerCosmeticSides:
                    {
                        var dr = StorageDrawerUIManager.Instance != null ? StorageDrawerUIManager.Instance.ActiveDrawer : null;
                        if (dr == null || !dr.isFramed) return false;
                        if (!dr.TrySetSideTexture(srcStack.resourceType, out bool hadPrev, out ResourceType prevMat)) return false;
                        if (hadPrev && srcStack.count == 1)
                            inventory.SetResourceSlotAndRefresh(playerSlotIdx, new InventorySystem.ResourceStack { hasItem = true, resourceType = prevMat, count = 1 });
                        else
                        {
                            DeductFromPlayerSlot(playerSlotIdx, srcStack, 1);
                            if (hadPrev) inventory.TryAddResource(prevMat, 1);
                        }
                        return true;
                    }

                case DragSlotKind.CardAssemblerInput:
                    {
                        var ca = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveCardAssembler : null;
                        if (ca == null) return false;
                        int added = ca.AddIngredient(srcStack.resourceType, srcStack.count);
                        if (added <= 0) return false;
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, added);
                        return true;
                    }

                case DragSlotKind.SmeltingFactorySlotCard:
                    {
                        var sf = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveSmeltingFactory : null;
                        if (sf == null || srcStack.resourceType != ResourceType.SlotUpgradeCard) return false;
                        if (!sf.TryAddSlotCard(out string msg))
                        {
                            if (!string.IsNullOrEmpty(msg)) FindAnyObjectByType<PlayerMining>()?.ShowExternalToast(msg, new Color(1.0f, 0.55f, 0.28f));
                            return false;
                        }
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, 1);
                        FindAnyObjectByType<PlayerMining>()?.ShowExternalToast(msg, new Color(0.32f, 0.96f, 0.72f));
                        return true;
                    }

                case DragSlotKind.SmeltingFactorySpeedCard:
                    {
                        var sf = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveSmeltingFactory : null;
                        if (sf == null || srcStack.resourceType != ResourceType.SpeedUpgradeCard) return false;
                        if (!sf.TryAddSpeedCard(out string msg))
                        {
                            if (!string.IsNullOrEmpty(msg)) FindAnyObjectByType<PlayerMining>()?.ShowExternalToast(msg, new Color(1.0f, 0.55f, 0.28f));
                            return false;
                        }
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, 1);
                        FindAnyObjectByType<PlayerMining>()?.ShowExternalToast(msg, new Color(1.0f, 0.84f, 0.24f));
                        return true;
                    }

                case DragSlotKind.SmeltingFactoryInput:
                    {
                        var sf = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveSmeltingFactory : null;
                        if (sf == null || !sf.IsColumnUnlocked(dstIndex)) return false;
                        int added = sf.AddInputToColumn(dstIndex, srcStack.resourceType, srcStack.count);
                        if (added <= 0) return false;
                        DeductFromPlayerSlot(playerSlotIdx, srcStack, added);
                        return true;
                    }
            }
            return false;
        }

        private bool TransferMachineToPlayer(DragSlotKind srcKind, int srcSlotIndex, int playerSlotIdx)
        {
            if (inventory == null) return false;
            var dst = inventory.GetResourceSlot(playerSlotIdx);
            int maxStack = inventory.MaxStackPerSlot;

            // Compute available capacity in the specific target player slot
            int CalcSpace(ResourceType itemType)
            {
                if (!dst.hasItem || dst.count <= 0) return maxStack;
                if (dst.resourceType == itemType && dst.count < maxStack) return maxStack - dst.count;
                return 0;
            }

            void DepositIntoTargetSlot(ResourceType itemType, int qty)
            {
                if (qty <= 0) return;
                if (!dst.hasItem || dst.count <= 0)
                    inventory.SetResourceSlotAndRefresh(playerSlotIdx, new InventorySystem.ResourceStack { hasItem = true, resourceType = itemType, count = qty });
                else
                {
                    dst.count += qty;
                    inventory.SetResourceSlotAndRefresh(playerSlotIdx, dst);
                }
            }

            switch (srcKind)
            {
                case DragSlotKind.CoalFurnaceFuel:
                    {
                        var cf = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveCoalFurnace : null;
                        if (cf == null || cf.FuelCount <= 0) return false;
                        int sp = CalcSpace(cf.FuelType);
                        if (sp <= 0) return false;
                        int taken = cf.RemoveFuel(sp, out ResourceType t);
                        DepositIntoTargetSlot(t, taken);
                        return taken > 0;
                    }
                case DragSlotKind.CoalFurnaceInput:
                    {
                        var cf = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveCoalFurnace : null;
                        if (cf == null || cf.InputCount <= 0) return false;
                        int sp = CalcSpace(cf.InputType);
                        if (sp <= 0) return false;
                        int taken = cf.RemoveInput(sp, out ResourceType t);
                        DepositIntoTargetSlot(t, taken);
                        return taken > 0;
                    }
                case DragSlotKind.CoalFurnaceOutput:
                    {
                        var cf = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveCoalFurnace : null;
                        if (cf == null || cf.OutputCount <= 0) return false;
                        int sp = CalcSpace(cf.OutputType);
                        if (sp <= 0) return false;
                        int taken = cf.CollectOutput(sp, out ResourceType t);
                        DepositIntoTargetSlot(t, taken);
                        return taken > 0;
                    }
                case DragSlotKind.WoodCutterInput:
                    {
                        var wc = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveWoodCutter : null;
                        if (wc == null || wc.InputWoodCount <= 0) return false;
                        int sp = CalcSpace(ResourceType.Wood);
                        if (sp <= 0) return false;
                        int taken = wc.RemoveWood(sp);
                        DepositIntoTargetSlot(ResourceType.Wood, taken);
                        return taken > 0;
                    }
                case DragSlotKind.WoodCutterOutput:
                    {
                        var wc = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveWoodCutter : null;
                        if (wc == null || wc.PrimaryOutputCount <= 0) return false;
                        int sp = CalcSpace(wc.StoredPrimaryType);
                        if (sp <= 0) return false;
                        int taken = wc.CollectPrimaryOutput(sp, out ResourceType t);
                        DepositIntoTargetSlot(t, taken);
                        return taken > 0;
                    }
                case DragSlotKind.WoodCutterSawdust:
                    {
                        var wc = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveWoodCutter : null;
                        if (wc == null || wc.SawdustOutputCount <= 0) return false;
                        int sp = CalcSpace(ResourceType.Sawdust);
                        if (sp <= 0) return false;
                        int taken = wc.CollectSawdust(sp);
                        DepositIntoTargetSlot(ResourceType.Sawdust, taken);
                        return taken > 0;
                    }
                case DragSlotKind.StoneCutterInput:
                    {
                        var sc = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveStoneCutter : null;
                        if (sc == null || sc.InputCount <= 0) return false;
                        int sp = CalcSpace(sc.InputType);
                        if (sp <= 0) return false;
                        int taken = sc.RemoveInput(sp, out ResourceType t);
                        DepositIntoTargetSlot(t, taken);
                        return taken > 0;
                    }
                case DragSlotKind.StoneCutterOutput:
                    {
                        var sc = BasicMachinesUIManager.Instance != null ? BasicMachinesUIManager.Instance.ActiveStoneCutter : null;
                        if (sc == null || sc.OutputCount <= 0) return false;
                        int sp = CalcSpace(sc.OutputType);
                        if (sp <= 0) return false;
                        int taken = sc.CollectOutput(sp, out ResourceType t);
                        DepositIntoTargetSlot(t, taken);
                        return taken > 0;
                    }
                case DragSlotKind.ChickenBreederParentA:
                    {
                        var cb = ChickenMachinesUIManager.Instance != null ? ChickenMachinesUIManager.Instance.ActiveBreeder : null;
                        if (cb == null || !cb.HasParentA || CalcSpace(cb.ParentA) <= 0) return false;
                        if (!cb.RemoveParentA(out ResourceType pA)) return false;
                        DepositIntoTargetSlot(pA, 1);
                        return true;
                    }
                case DragSlotKind.ChickenBreederParentB:
                    {
                        var cb = ChickenMachinesUIManager.Instance != null ? ChickenMachinesUIManager.Instance.ActiveBreeder : null;
                        if (cb == null || !cb.HasParentB || CalcSpace(cb.ParentB) <= 0) return false;
                        if (!cb.RemoveParentB(out ResourceType pB)) return false;
                        DepositIntoTargetSlot(pB, 1);
                        return true;
                    }
                case DragSlotKind.ChickenBreederBedding:
                    {
                        var cb = ChickenMachinesUIManager.Instance != null ? ChickenMachinesUIManager.Instance.ActiveBreeder : null;
                        if (cb == null || cb.BeddingCount <= 0) return false;
                        int sp = CalcSpace(ResourceType.Wood);
                        if (sp <= 0) return false;
                        int taken = cb.RemoveBedding(sp);
                        DepositIntoTargetSlot(ResourceType.Wood, taken);
                        return taken > 0;
                    }
                case DragSlotKind.ChickenBreederOutput:
                    {
                        var cb = ChickenMachinesUIManager.Instance != null ? ChickenMachinesUIManager.Instance.ActiveBreeder : null;
                        if (cb == null || cb.OffspringCount <= 0) return false;
                        int sp = CalcSpace(cb.OffspringType);
                        if (sp <= 0) return false;
                        int taken = cb.CollectOffspring(sp, out ResourceType t);
                        DepositIntoTargetSlot(t, taken);
                        return taken > 0;
                    }
                case DragSlotKind.AutoSawmillOutput:
                    if (machineUI == null || machineUI.ActiveSawmill == null || machineUI.ActiveSawmill.WoodStored <= 0) return false;
                    {
                        int sp = CalcSpace(ResourceType.Wood);
                        if (sp <= 0) return false;
                        int taken = machineUI.ActiveSawmill.CollectWood(sp);
                        DepositIntoTargetSlot(ResourceType.Wood, taken);
                        return taken > 0;
                    }
                case DragSlotKind.RoostCollectorSlot:
                    if (machineUI == null || machineUI.ActiveRoostCollector == null) return false;
                    {
                        var sl = machineUI.ActiveRoostCollector.GetSlot(srcSlotIndex);
                        if (!sl.hasItem || sl.count <= 0) return false;
                        int sp = CalcSpace(sl.resourceType);
                        if (sp <= 0) return false;
                        if (!machineUI.ActiveRoostCollector.TryExtractItem(out ResourceType t, sp, out int taken) || taken <= 0) return false;
                        DepositIntoTargetSlot(t, taken);
                        return true;
                    }
                case DragSlotKind.FurnaceInput:
                    if (machineUI == null || machineUI.ActiveFurnace == null || machineUI.ActiveFurnace.InputCount <= 0) return false;
                    {
                        int sp = CalcSpace(machineUI.ActiveFurnace.InputType);
                        if (sp <= 0) return false;
                        int taken = machineUI.ActiveFurnace.RemovePrimaryInput(sp, out ResourceType t);
                        DepositIntoTargetSlot(t, taken);
                        return taken > 0;
                    }
                case DragSlotKind.FurnaceCoal:
                    if (machineUI.ActiveFurnace == null || machineUI.ActiveFurnace.SecondaryCoalCount <= 0) return false;
                    {
                        int sp = CalcSpace(ResourceType.Coal);
                        if (sp <= 0) return false;
                        int taken = machineUI.ActiveFurnace.RemoveSecondaryCoal(sp);
                        DepositIntoTargetSlot(ResourceType.Coal, taken);
                        return taken > 0;
                    }
                case DragSlotKind.FurnaceOutput:
                    if (machineUI.ActiveFurnace == null || machineUI.ActiveFurnace.OutputCount <= 0) return false;
                    {
                        int sp = CalcSpace(machineUI.ActiveFurnace.OutputType);
                        if (sp <= 0) return false;
                        int taken = machineUI.ActiveFurnace.RemoveOutput(sp, out ResourceType t);
                        DepositIntoTargetSlot(t, taken);
                        return taken > 0;
                    }
                case DragSlotKind.CrusherInput:
                    if (machineUI.ActiveCrusher == null || machineUI.ActiveCrusher.InputCount <= 0) return false;
                    {
                        int sp = CalcSpace(machineUI.ActiveCrusher.InputType);
                        if (sp <= 0) return false;
                        int taken = machineUI.ActiveCrusher.RemoveInput(sp, out ResourceType t);
                        DepositIntoTargetSlot(t, taken);
                        return taken > 0;
                    }
                case DragSlotKind.CrusherOutput:
                    if (machineUI.ActiveCrusher == null || machineUI.ActiveCrusher.OutputCount <= 0) return false;
                    {
                        int sp = CalcSpace(machineUI.ActiveCrusher.OutputType);
                        if (sp <= 0) return false;
                        int taken = machineUI.ActiveCrusher.RemoveOutput(sp, out ResourceType t);
                        DepositIntoTargetSlot(t, taken);
                        return taken > 0;
                    }
                case DragSlotKind.CoalGenFuel:
                    if (machineUI.ActiveCoalGen == null || machineUI.ActiveCoalGen.CoalStored <= 0) return false;
                    {
                        int sp = CalcSpace(ResourceType.Coal);
                        if (sp <= 0) return false;
                        int taken = machineUI.ActiveCoalGen.RemoveCoal(sp);
                        DepositIntoTargetSlot(ResourceType.Coal, taken);
                        return taken > 0;
                    }
                case DragSlotKind.RoostSingleChicken:
                    if (machineUI.ActiveRoostSingle == null || !machineUI.ActiveRoostSingle.HasChicken) return false;
                    {
                        if (CalcSpace(machineUI.ActiveRoostSingle.ChickenType) <= 0) return false;
                        if (!machineUI.ActiveRoostSingle.RemoveChicken(out ResourceType c)) return false;
                        DepositIntoTargetSlot(c, 1);
                        return true;
                    }
                case DragSlotKind.RoostSingleOutput:
                    if (machineUI.ActiveRoostSingle == null || machineUI.ActiveRoostSingle.OutputCount <= 0) return false;
                    {
                        int sp = CalcSpace(machineUI.ActiveRoostSingle.OutputResourceType);
                        if (sp <= 0) return false;
                        int taken = machineUI.ActiveRoostSingle.CollectOutput(sp, out ResourceType t);
                        DepositIntoTargetSlot(t, taken);
                        return taken > 0;
                    }
                case DragSlotKind.RoostBreederParentA:
                    if (machineUI.ActiveRoostBreeder == null || !machineUI.ActiveRoostBreeder.HasParentA) return false;
                    {
                        if (CalcSpace(machineUI.ActiveRoostBreeder.ParentA) <= 0) return false;
                        if (!machineUI.ActiveRoostBreeder.RemoveParentA(out ResourceType pA)) return false;
                        DepositIntoTargetSlot(pA, 1);
                        return true;
                    }
                case DragSlotKind.RoostBreederParentB:
                    if (machineUI.ActiveRoostBreeder == null || !machineUI.ActiveRoostBreeder.HasParentB) return false;
                    {
                        if (CalcSpace(machineUI.ActiveRoostBreeder.ParentB) <= 0) return false;
                        if (!machineUI.ActiveRoostBreeder.RemoveParentB(out ResourceType pB)) return false;
                        DepositIntoTargetSlot(pB, 1);
                        return true;
                    }
                case DragSlotKind.RoostBreederOffspring:
                    if (machineUI.ActiveRoostBreeder == null || machineUI.ActiveRoostBreeder.OffspringCount <= 0) return false;
                    {
                        int sp = CalcSpace(machineUI.ActiveRoostBreeder.OffspringType);
                        if (sp <= 0) return false;
                        int taken = machineUI.ActiveRoostBreeder.CollectOffspring(sp, out ResourceType t);
                        DepositIntoTargetSlot(t, taken);
                        return taken > 0;
                    }

                case DragSlotKind.DrawerStorageSlot:
                    {
                        var dr = StorageDrawerUIManager.Instance != null ? StorageDrawerUIManager.Instance.ActiveDrawer : null;
                        if (dr == null || !dr.HasLockedItem || dr.StoredCount <= 0) return false;
                        int sp = CalcSpace(dr.LockedItemType);
                        if (sp <= 0) return false;
                        if (dr.TryWithdraw(sp, out ResourceType t, out int taken) && taken > 0)
                        {
                            DepositIntoTargetSlot(t, taken);
                            return true;
                        }
                        return false;
                    }

                case DragSlotKind.DrawerUpgradeCard:
                    {
                        var dr = StorageDrawerUIManager.Instance != null ? StorageDrawerUIManager.Instance.ActiveDrawer : null;
                        if (dr == null || !dr.HasUpgradeCard || CalcSpace(dr.EquippedCardType) <= 0) return false;
                        if (!dr.TryRemoveUpgradeCard(out ResourceType removed, out string err))
                        {
                            if (!string.IsNullOrEmpty(err))
                                FindAnyObjectByType<PlayerMining>()?.ShowExternalToast(err, new Color(1.0f, 0.36f, 0.28f));
                            return false;
                        }
                        DepositIntoTargetSlot(removed, 1);
                        return true;
                    }

                case DragSlotKind.DrawerCosmeticFront:
                    {
                        var dr = StorageDrawerUIManager.Instance != null ? StorageDrawerUIManager.Instance.ActiveDrawer : null;
                        if (dr == null || !dr.HasFrontTexture || CalcSpace(dr.FrontTextureResource) <= 0) return false;
                        if (!dr.TryClearFrontTexture(out ResourceType removed)) return false;
                        DepositIntoTargetSlot(removed, 1);
                        return true;
                    }

                case DragSlotKind.DrawerCosmeticSides:
                    {
                        var dr = StorageDrawerUIManager.Instance != null ? StorageDrawerUIManager.Instance.ActiveDrawer : null;
                        if (dr == null || !dr.HasSideTexture || CalcSpace(dr.SideTextureResource) <= 0) return false;
                        if (!dr.TryClearSideTexture(out ResourceType removed)) return false;
                        DepositIntoTargetSlot(removed, 1);
                        return true;
                    }

                case DragSlotKind.CardAssemblerInput:
                    {
                        var ca = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveCardAssembler : null;
                        if (ca == null) return false;
                        ResourceType rt = CardAssembler.GetSlotResourceType(srcSlotIndex);
                        int sp = CalcSpace(rt);
                        if (sp <= 0) return false;
                        int taken = ca.RemoveIngredient(srcSlotIndex, sp, out ResourceType t);
                        if (taken > 0) { DepositIntoTargetSlot(t, taken); return true; }
                        return false;
                    }

                case DragSlotKind.CardAssemblerOutput:
                    {
                        var ca = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveCardAssembler : null;
                        if (ca == null || ca.OutputCount <= 0) return false;
                        int sp = CalcSpace(ca.OutputType);
                        if (sp <= 0) return false;
                        int taken = ca.CollectOutput(sp, out ResourceType t);
                        if (taken > 0) { DepositIntoTargetSlot(t, taken); return true; }
                        return false;
                    }

                case DragSlotKind.SmeltingFactorySlotCard:
                    {
                        var sf = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveSmeltingFactory : null;
                        if (sf == null || sf.EquippedSlotCards <= 0 || CalcSpace(ResourceType.SlotUpgradeCard) <= 0) return false;
                        if (!sf.TryRemoveSlotCard(out string err))
                        {
                            if (!string.IsNullOrEmpty(err)) FindAnyObjectByType<PlayerMining>()?.ShowExternalToast(err, new Color(1.0f, 0.36f, 0.28f));
                            return false;
                        }
                        DepositIntoTargetSlot(ResourceType.SlotUpgradeCard, 1);
                        return true;
                    }

                case DragSlotKind.SmeltingFactorySpeedCard:
                    {
                        var sf = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveSmeltingFactory : null;
                        if (sf == null || sf.EquippedSpeedCards <= 0 || CalcSpace(ResourceType.SpeedUpgradeCard) <= 0) return false;
                        if (!sf.TryRemoveSpeedCard()) return false;
                        DepositIntoTargetSlot(ResourceType.SpeedUpgradeCard, 1);
                        return true;
                    }

                case DragSlotKind.SmeltingFactoryInput:
                    {
                        var sf = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveSmeltingFactory : null;
                        if (sf == null) return false;
                        var c = sf.GetColumn(srcSlotIndex);
                        if (c.inputCount <= 0) return false;
                        int sp = CalcSpace(c.inputType);
                        if (sp <= 0) return false;
                        int taken = sf.RemoveInputFromColumn(srcSlotIndex, sp, out ResourceType t);
                        if (taken > 0) { DepositIntoTargetSlot(t, taken); return true; }
                        return false;
                    }

                case DragSlotKind.SmeltingFactoryOutput:
                    {
                        var sf = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveSmeltingFactory : null;
                        if (sf == null) return false;
                        var c = sf.GetColumn(srcSlotIndex);
                        if (c.outputCount <= 0) return false;
                        int sp = CalcSpace(c.outputType);
                        if (sp <= 0) return false;
                        int taken = sf.CollectOutputFromColumn(srcSlotIndex, sp, out ResourceType t);
                        if (taken > 0) { DepositIntoTargetSlot(t, taken); return true; }
                        return false;
                    }

                case DragSlotKind.WaterPumpOutput:
                    {
                        var wp = FactoryMachinesUIManager.Instance != null ? FactoryMachinesUIManager.Instance.ActiveWaterPump : null;
                        if (wp == null || wp.WaterCellCount <= 0) return false;
                        int sp = CalcSpace(ResourceType.WaterCell);
                        if (sp <= 0) return false;
                        int taken = wp.CollectOutput(sp, out ResourceType t);
                        if (taken > 0) { DepositIntoTargetSlot(t, taken); return true; }
                        return false;
                    }
            }
            return false;
        }

        private void DeductFromPlayerSlot(int playerSlotIdx, InventorySystem.ResourceStack srcStack, int deducted)
        {
            srcStack.count -= deducted;
            inventory.SetResourceSlotAndRefresh(playerSlotIdx, srcStack.count > 0 ? srcStack : default);
        }

        public void RefreshAllOpenUIs()
        {
            if (inventory != null) inventory.RefreshAllUI();
            if (chestUI != null && chestUI.IsChestUIOpen) chestUI.RefreshUI();
            if (aeUI != null && aeUI.ActiveDriveBay != null) aeUI.RefreshDriveBayUI();
            if (machineUI != null && machineUI.IsMachineUIOpen) machineUI.RefreshActiveUI();
            if (BasicMachinesUIManager.Instance != null && BasicMachinesUIManager.Instance.IsOpen) BasicMachinesUIManager.Instance.RefreshActiveUI();
            if (ChickenMachinesUIManager.Instance != null && ChickenMachinesUIManager.Instance.IsOpen) ChickenMachinesUIManager.Instance.RefreshActiveUI();
            if (StorageDrawerUIManager.Instance != null && StorageDrawerUIManager.Instance.IsOpen) StorageDrawerUIManager.Instance.RefreshUI();
            if (FactoryMachinesUIManager.Instance != null && FactoryMachinesUIManager.Instance.IsOpen) FactoryMachinesUIManager.Instance.RefreshUI();
            RefreshMachineDock();
        }

        // ==========================================================
        // FLOATING DRAG GHOST ICON + MACHINE INVENTORY DOCK UI
        // ==========================================================
        private void BuildGhostOverlay()
        {
            if (_rootCanvas == null || _ghostRoot != null) return;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            GameObject go = new GameObject("DragGhostIcon", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            go.transform.SetParent(_rootCanvas.transform, false);
            _ghostRoot = go.GetComponent<RectTransform>();
            _ghostRoot.sizeDelta = new Vector2(86f, 86f);
            _ghostRoot.pivot = new Vector2(0.5f, 0.5f);

            var cg = go.GetComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;
            cg.alpha = 0.94f;

            var bg = go.GetComponent<Image>();
            Sprite ghostFrame = null;
            if (InventoryUI.Instance != null && InventoryUI.Instance.slotSelectedSprite != null)
                ghostFrame = InventoryUI.Instance.slotSelectedSprite;
            else if (inventory != null && inventory.slotWidgets != null && inventory.slotWidgets.Length > 0 && inventory.slotWidgets[0] != null)
                ghostFrame = inventory.slotWidgets[0].selectedSlotSprite;

            if (ghostFrame != null)
            {
                bg.sprite = ghostFrame;
                bg.type = Image.Type.Simple;
                bg.color = Color.white;
            }
            else
            {
                bg.color = new Color(0.10f, 0.18f, 0.30f, 0.92f);
                var outline = go.AddComponent<Outline>();
                outline.effectColor = new Color(1.0f, 0.86f, 0.24f, 0.98f);
                outline.effectDistance = new Vector2(3f, -3f);
            }
            bg.raycastTarget = false;

            GameObject icGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            icGo.transform.SetParent(go.transform, false);
            var irt = icGo.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0.11f, 0.11f);
            irt.anchorMax = new Vector2(0.89f, 0.89f);
            irt.offsetMin = Vector2.zero;
            irt.offsetMax = Vector2.zero;
            _ghostIcon = icGo.GetComponent<Image>();
            _ghostIcon.preserveAspect = true;
            _ghostIcon.raycastTarget = false;

            GameObject cntGo = new GameObject("Count", typeof(RectTransform), typeof(Text));
            cntGo.transform.SetParent(go.transform, false);
            var crt = cntGo.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.04f, 0.04f);
            crt.anchorMax = new Vector2(0.94f, 0.48f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;
            _ghostCountText = cntGo.GetComponent<Text>();
            _ghostCountText.font = font;
            _ghostCountText.fontStyle = FontStyle.Bold;
            _ghostCountText.fontSize = 22;
            _ghostCountText.alignment = TextAnchor.LowerRight;
            _ghostCountText.color = Color.white;
            _ghostCountText.raycastTarget = false;
            var cntOut = cntGo.AddComponent<Outline>();
            cntOut.effectColor = new Color(0f, 0f, 0f, 0.98f);
            cntOut.effectDistance = new Vector2(1.8f, -1.8f);

            go.SetActive(false);
        }

        public void RefreshMachineDock()
        {
            if (InventoryUI.Instance != null)
                InventoryUI.Instance.RefreshSlotsContent();
        }
    }
}
