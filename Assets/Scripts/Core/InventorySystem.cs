using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Dynamic Mobile Inventory System (iPhone 16e optimized):
    /// - Starts at 4 slots (Slot 1 = Pickaxe, Slots 2..4 = Resources)
    /// - Expands dynamically via SkillTreeManager up to 28 total slots (6 -> 10 -> 14 -> 18 -> 22 -> 28)
    /// - Keeps a crisp 4-slot hotbar at bottom-center + compact SAC (X/Max) toggle button opening
    ///   a scrollable 28-slot backpack grid so the FPS view is never obstructed on mobile.
    /// </summary>
    public class InventorySystem : MonoBehaviour
    {
        public struct ResourceStack
        {
            public bool hasItem;
            public ResourceType resourceType;
            public int count;
            public string cellUuid; // Autonomous AE2 Disk UUID (carries all stored items/fluids/energy safely!)
        }

        public const int BASE_SLOTS = 4;
        public const int MAX_POSSIBLE_SLOTS = 28;

        [Header("Capacity")]
        [SerializeField] private int maxStackPerSlot = 20;

        [Header("Bottom Hotbar UI (Length = 4)")]
        public InventorySlotUI[] slotWidgets;

        [Header("Compact Backpack Drawer UI (Up to 28 Slots)")]
        public Button bagToggleButton;
        public Text bagToggleLabel;
        public GameObject backpackPanel;
        public Button backpackCloseButton;
        public Text backpackHeaderText;
        public InventorySlotUI[] backpackSlotWidgets;

        [Header("Icons")]
        public Sprite pickaxeIcon;
        public Sprite woodIcon;
        public Sprite stoneIcon;
        public Sprite coalIcon;
        public Sprite copperIcon;
        public Sprite ironIcon;
        public Sprite diamondIcon;
        public Sprite cardCopperIcon;
        public Sprite cardIronIcon;
        public Sprite cardDiamondIcon;
        public Sprite copperIngotIcon;
        public Sprite ironIngotIcon;
        public Sprite steelIngotIcon;
        public Sprite copperDustIcon;
        public Sprite ironDustIcon;
        public Sprite chickenWoodIcon;
        public Sprite chickenStoneIcon;
        public Sprite chickenSandIcon;
        public Sprite chickenCoalIcon;
        public Sprite chickenCopperIcon;
        public Sprite chickenIronIcon;
        public Sprite chickenDiamondIcon;
        public Sprite[] diskItemIcons;   // 7 icons: 1K..64K
        public Sprite[] diskFluidIcons;  // 7 icons: 1K..64K
        public Sprite[] diskEnergyIcons; // 7 icons: 1K..64K
        public Sprite chestBasicIcon;
        public Sprite chestCopperIcon;
        public Sprite chestIronIcon;
        public Sprite chestDiamondIcon;
        public Sprite drawerWoodIcon;
        public Sprite drawerFramedIcon;
        public Sprite drawerCardCopperIcon;
        public Sprite drawerCardIronIcon;
        public Sprite drawerCardDiamondIcon;
        public Sprite machineGenericIcon;
        public Sprite aeMachineIcon;
        [Header("24 Nano Banana Building Icons (indexed by BuildableKind)")]
        public Sprite[] buildableIcons;

        public int MaxSlots { get; private set; } = BASE_SLOTS;
        public int ResourceSlotCapacity => Mathf.Max(0, MaxSlots - 1);
        public int SelectedSlotIndex { get; private set; } = 0;
        public bool IsPickaxeEquipped => SelectedSlotIndex == 0;
        public bool IsBackpackOpen =>
            (InventoryUI.Instance != null && InventoryUI.Instance.IsStandaloneOpen) ||
            (backpackPanel != null && backpackPanel.activeSelf);

        public event Action<int> OnSelectedSlotChanged;
        public event Action OnInventoryChanged;

        // Index 0..26 maps to Inventory Slot 2..28 (Slot 1 is always Pickaxe)
        private readonly ResourceStack[] _resourceSlots = new ResourceStack[MAX_POSSIBLE_SLOTS - 1];

        private void Awake()
        {
            MaxSlots = BASE_SLOTS;
        }

        private void Start()
        {
            if (slotWidgets != null)
            {
                for (int i = 0; i < slotWidgets.Length; i++)
                {
                    if (slotWidgets[i] != null) slotWidgets[i].Bind(this, i);
                }
            }

            if (backpackSlotWidgets != null)
            {
                for (int i = 0; i < backpackSlotWidgets.Length; i++)
                {
                    if (backpackSlotWidgets[i] != null) backpackSlotWidgets[i].Bind(this, i);
                }
            }

            if (bagToggleButton != null) bagToggleButton.onClick.AddListener(ToggleBackpack);
            if (backpackCloseButton != null) backpackCloseButton.onClick.AddListener(CloseBackpack);
            if (backpackPanel != null) backpackPanel.SetActive(false);

            RefreshAllUI();
            SelectSlot(0);
        }

        private void Update()
        {
            if (MainMenuController.IsBlockingGameplay) return;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.iKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame)
            {
                ToggleBackpack();
                return;
            }

            if (IsBackpackOpen && kb.escapeKey.wasPressedThisFrame)
            {
                CloseBackpack();
                return;
            }

            if (SkillTreeManager.IsAnyMenuOpen) return;

            if (!PlayerMining.IsWrenchConsumingDigitKeys)
            {
                if (kb.digit1Key.wasPressedThisFrame) SelectSlot(0);
                else if (kb.digit2Key.wasPressedThisFrame) SelectSlot(1);
                else if (kb.digit3Key.wasPressedThisFrame) SelectSlot(2);
                else if (kb.digit4Key.wasPressedThisFrame) SelectSlot(3);
            }
        }

        public void ToggleBackpack()
        {
            var ui = InventoryUI.EnsureInstance();
            if (ui != null)
            {
                if (backpackPanel != null && backpackPanel.activeSelf)
                    backpackPanel.SetActive(false);
                ui.ToggleStandalone();
                return;
            }

            if (backpackPanel == null) return;
            bool next = !backpackPanel.activeSelf;
            if (next)
            {
                SkillTreeManager.CloseAllMenusExcept(this);
            }
            backpackPanel.SetActive(next);
            SkillTreeManager.RefreshGlobalMenuState();
            if (next) RefreshAllUI();
        }

        public void CloseBackpack()
        {
            bool closedAny = false;
            if (InventoryUI.Instance != null && InventoryUI.Instance.IsStandaloneOpen)
            {
                InventoryUI.Instance.CloseStandalone();
                closedAny = true;
            }
            if (backpackPanel != null && backpackPanel.activeSelf)
            {
                backpackPanel.SetActive(false);
                closedAny = true;
            }
            if (closedAny)
                SkillTreeManager.RefreshGlobalMenuState();
        }

        /// <summary>
        /// Merges identical stackable resource stacks across all unlocked slots and sorts them cleanly
        /// by ResourceType (preserving unique AE2 Disk UUIDs without merging disks).
        /// </summary>
        public void SortInventory()
        {
            int cap = ResourceSlotCapacity;
            if (cap <= 0) return;

            var merged = new List<ResourceStack>(cap);
            for (int i = 0; i < cap; i++)
            {
                var st = _resourceSlots[i];
                if (!st.hasItem || st.count <= 0) continue;

                bool isUnique = ResourceNode.IsAEDisk(st.resourceType, out _, out _) || !string.IsNullOrEmpty(st.cellUuid);
                if (isUnique)
                {
                    merged.Add(st);
                    continue;
                }

                int remaining = st.count;
                for (int m = 0; m < merged.Count && remaining > 0; m++)
                {
                    if (merged[m].resourceType == st.resourceType &&
                        !ResourceNode.IsAEDisk(merged[m].resourceType, out _, out _) &&
                        string.IsNullOrEmpty(merged[m].cellUuid) &&
                        merged[m].count < maxStackPerSlot)
                    {
                        int add = Mathf.Min(maxStackPerSlot - merged[m].count, remaining);
                        var updated = merged[m];
                        updated.count += add;
                        merged[m] = updated;
                        remaining -= add;
                    }
                }
                while (remaining > 0 && merged.Count < cap)
                {
                    int chunk = Mathf.Min(maxStackPerSlot, remaining);
                    merged.Add(new ResourceStack
                    {
                        hasItem = true,
                        resourceType = st.resourceType,
                        count = chunk
                    });
                    remaining -= chunk;
                }
            }

            merged.Sort((a, b) =>
            {
                int cmp = ((int)a.resourceType).CompareTo((int)b.resourceType);
                if (cmp != 0) return cmp;
                return b.count.CompareTo(a.count);
            });

            for (int i = 0; i < cap; i++)
            {
                _resourceSlots[i] = i < merged.Count ? merged[i] : default;
            }

            RefreshAllUI();
            OnInventoryChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
        }

        public void SelectSlot(int index)
        {
            if (index < 0 || index >= MaxSlots) return;
            SelectedSlotIndex = index;

            if (slotWidgets != null)
            {
                for (int i = 0; i < slotWidgets.Length; i++)
                {
                    if (slotWidgets[i] != null) slotWidgets[i].SetSelected(i == SelectedSlotIndex);
                }
            }

            if (backpackSlotWidgets != null)
            {
                for (int i = 0; i < backpackSlotWidgets.Length; i++)
                {
                    if (backpackSlotWidgets[i] != null) backpackSlotWidgets[i].SetSelected(i == SelectedSlotIndex);
                }
            }

            OnSelectedSlotChanged?.Invoke(SelectedSlotIndex);
        }

        /// <summary>
        /// Expands inventory capacity immediately (up to 28 total slots).
        /// </summary>
        public void ExpandCapacity(int extraSlots)
        {
            if (extraSlots <= 0) return;
            MaxSlots = Mathf.Clamp(MaxSlots + extraSlots, BASE_SLOTS, MAX_POSSIBLE_SLOTS);
            RefreshAllUI();
            OnInventoryChanged?.Invoke();
        }

        /// <summary>
        /// Sets absolute capacity cleanly (used when restoring saved skill tiers).
        /// </summary>
        public void SetCapacity(int totalSlots)
        {
            MaxSlots = Mathf.Clamp(totalSlots, BASE_SLOTS, MAX_POSSIBLE_SLOTS);
            RefreshAllUI();
            OnInventoryChanged?.Invoke();
        }

        public int GetUsedSlotCount()
        {
            int used = 1; // Slot 1 = Pickaxe
            int cap = ResourceSlotCapacity;
            for (int i = 0; i < cap; i++)
            {
                if (_resourceSlots[i].hasItem && _resourceSlots[i].count > 0) used++;
            }
            return used;
        }

        public bool CanAddResource(ResourceType type)
        {
            bool isDisk = ResourceNode.IsAEDisk(type, out _, out _);
            int cap = ResourceSlotCapacity;
            for (int i = 0; i < cap; i++)
            {
                if (!_resourceSlots[i].hasItem) return true;
                if (!isDisk && string.IsNullOrEmpty(_resourceSlots[i].cellUuid) && _resourceSlots[i].resourceType == type && _resourceSlots[i].count < maxStackPerSlot) return true;
            }
            return false;
        }

        public bool TryAddResource(ResourceType type, int amount)
        {
            if (amount <= 0) return true;
            return TryAddResourcePartial(type, amount) == amount;
        }

        /// <summary>
        /// Adds up to 'amount' items into unlocked inventory slots and returns the EXACT count actually added (0..amount).
        /// Guarantees zero loss and zero duplication when splitting partial stacks during dismantle or drop pickup.
        /// </summary>
        public int TryAddResourcePartial(ResourceType type, int amount)
        {
            if (amount <= 0) return 0;

            // AE2 Storage Disks are unique non-stackable items carrying their own autonomous StorageCellData UUID!
            if (ResourceNode.IsAEDisk(type, out AECellCategory diskCat, out AECellTier diskTier))
            {
                int disksAdded = 0;
                for (int n = 0; n < amount; n++)
                {
                    var freshCell = AENetworkManager.EnsureInstance().CreateNewCell(diskCat, diskTier);
                    if (TryAddDiskWithCell(freshCell)) disksAdded++;
                    else break;
                }
                return disksAdded;
            }

            int remaining = amount;
            int cap = ResourceSlotCapacity;
            bool changed = false;

            // 1. Fill existing partial stacks of same resource (never merge into sealed/UUID slots!)
            for (int i = 0; i < cap && remaining > 0; i++)
            {
                if (_resourceSlots[i].hasItem && string.IsNullOrEmpty(_resourceSlots[i].cellUuid) && _resourceSlots[i].resourceType == type && _resourceSlots[i].count < maxStackPerSlot)
                {
                    int space = maxStackPerSlot - _resourceSlots[i].count;
                    int add = Mathf.Min(space, remaining);
                    _resourceSlots[i].count += add;
                    remaining -= add;
                    changed = true;
                }
            }

            // 2. Place remaining into free unlocked slots
            for (int i = 0; i < cap && remaining > 0; i++)
            {
                if (!_resourceSlots[i].hasItem)
                {
                    int add = Mathf.Min(maxStackPerSlot, remaining);
                    _resourceSlots[i].hasItem = true;
                    _resourceSlots[i].resourceType = type;
                    _resourceSlots[i].count = add;
                    _resourceSlots[i].cellUuid = null;
                    remaining -= add;
                    changed = true;
                }
            }

            if (changed)
            {
                RefreshAllUI();
                OnInventoryChanged?.Invoke();
            }

            return amount - remaining;
        }

        /// <summary>
        /// Single source of truth for counting any ResourceType across all unlocked inventory slots.
        /// </summary>
        public int GetResourceCount(ResourceType type)
        {
            int total = 0;
            int cap = ResourceSlotCapacity;
            for (int i = 0; i < cap; i++)
            {
                if (_resourceSlots[i].hasItem && _resourceSlots[i].count > 0 && _resourceSlots[i].resourceType == type)
                    total += _resourceSlots[i].count;
            }
            return total;
        }

        private readonly Dictionary<ResourceType, long> _aeScanScratch = new Dictionary<ResourceType, long>(32);

        /// <summary>
        /// Scans all unlocked inventory slots (and optionally the online AE2 digital network)
        /// into totalsOut. Returns true if an online AE2 network contributed at least 1 item.
        /// </summary>
        public bool ScanAllResources(Dictionary<ResourceType, int> totalsOut, bool includeAE2 = true)
        {
            if (totalsOut == null) return false;
            totalsOut.Clear();

            int cap = ResourceSlotCapacity;
            for (int i = 0; i < cap; i++)
            {
                if (_resourceSlots[i].hasItem && _resourceSlots[i].count > 0)
                {
                    ResourceType rt = _resourceSlots[i].resourceType;
                    totalsOut.TryGetValue(rt, out int cur);
                    long sum = (long)cur + _resourceSlots[i].count;
                    totalsOut[rt] = sum > int.MaxValue ? int.MaxValue : (int)sum;
                }
            }

            bool aeContributed = false;
            if (includeAE2 && AENetworkManager.Instance != null && AENetworkManager.Instance.HasPoweredController)
            {
                AENetworkManager.Instance.GetAllStoredItems(_aeScanScratch, out _, out _);
                foreach (var kv in _aeScanScratch)
                {
                    if (kv.Value <= 0) continue;
                    aeContributed = true;
                    totalsOut.TryGetValue(kv.Key, out int cur);
                    long sum = (long)cur + kv.Value;
                    totalsOut[kv.Key] = sum > int.MaxValue ? int.MaxValue : (int)sum;
                }
            }

            return aeContributed;
        }

        /// <summary>
        /// Total count of a ResourceType across unlocked inventory slots + online AE2 network.
        /// </summary>
        public int GetResourceCountIncludingAE(ResourceType type)
        {
            long total = GetResourceCount(type);
            if (AENetworkManager.Instance != null && AENetworkManager.Instance.HasPoweredController)
            {
                total += AENetworkManager.Instance.GetItemCount(type);
            }
            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        public bool HasResourcesIncludingAE(List<ResourceCost> costs)
        {
            if (costs == null || costs.Count == 0) return true;
            for (int i = 0; i < costs.Count; i++)
            {
                if (costs[i].amount > 0 && GetResourceCountIncludingAE(costs[i].resourceType) < costs[i].amount)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Consumes required resources from Player Inventory first, pulling any remainder
        /// seamlessly from the online AE2 digital network if available.
        /// </summary>
        public bool ConsumeResourcesIncludingAE(List<ResourceCost> costs)
        {
            if (!HasResourcesIncludingAE(costs)) return false;
            if (costs == null || costs.Count == 0) return true;

            bool aeOnline = AENetworkManager.Instance != null && AENetworkManager.Instance.HasPoweredController;

            for (int i = 0; i < costs.Count; i++)
            {
                int need = costs[i].amount;
                if (need <= 0) continue;
                ResourceType rt = costs[i].resourceType;

                int inBag = GetResourceCount(rt);
                int fromBag = Mathf.Min(inBag, need);
                if (fromBag > 0) DeductInternal(rt, fromBag);

                int fromAE = need - fromBag;
                if (fromAE > 0 && aeOnline)
                {
                    AENetworkManager.Instance.ExtractItem(rt, fromAE);
                }
            }

            RefreshAllUI();
            OnInventoryChanged?.Invoke();
            return true;
        }

        public int GetCount(ResourceType type) => GetResourceCount(type);

        public bool HasEnough(ResourceType type, int amount)
        {
            return GetResourceCount(type) >= amount;
        }

        /// <summary>
        /// Checks whether the player holds all required ResourceCost entries simultaneously.
        /// </summary>
        public bool HasResources(List<ResourceCost> costs)
        {
            if (costs == null || costs.Count == 0) return true;
            for (int i = 0; i < costs.Count; i++)
            {
                if (costs[i].amount > 0 && GetResourceCount(costs[i].resourceType) < costs[i].amount)
                    return false;
            }
            return true;
        }

        public bool HasResources(ResourceCost[] costs)
        {
            if (costs == null || costs.Length == 0) return true;
            for (int i = 0; i < costs.Length; i++)
            {
                if (costs[i].amount > 0 && GetResourceCount(costs[i].resourceType) < costs[i].amount)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Atomically verifies and consumes all ResourceCost entries in one batch.
        /// Returns false without modifying inventory if any single resource is insufficient.
        /// </summary>
        public bool ConsumeResources(List<ResourceCost> costs)
        {
            if (!HasResources(costs)) return false;
            if (costs == null || costs.Count == 0) return true;

            for (int i = 0; i < costs.Count; i++)
            {
                if (costs[i].amount > 0)
                    DeductInternal(costs[i].resourceType, costs[i].amount);
            }

            RefreshAllUI();
            OnInventoryChanged?.Invoke();
            return true;
        }

        public bool ConsumeResources(ResourceCost[] costs)
        {
            if (!HasResources(costs)) return false;
            if (costs == null || costs.Length == 0) return true;

            for (int i = 0; i < costs.Length; i++)
            {
                if (costs[i].amount > 0)
                    DeductInternal(costs[i].resourceType, costs[i].amount);
            }

            RefreshAllUI();
            OnInventoryChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Deducts exact resource amount across unlocked slots (starting from smallest/last stacks first).
        /// Returns false without modifying inventory if insufficient.
        /// </summary>
        public bool ConsumeResource(ResourceType type, int amount)
        {
            if (amount <= 0) return true;
            if (!HasEnough(type, amount)) return false;

            DeductInternal(type, amount);
            RefreshAllUI();
            OnInventoryChanged?.Invoke();
            return true;
        }

        private void DeductInternal(ResourceType type, int amount)
        {
            int remaining = amount;
            int cap = ResourceSlotCapacity;
            for (int i = cap - 1; i >= 0 && remaining > 0; i--)
            {
                if (_resourceSlots[i].hasItem && _resourceSlots[i].resourceType == type)
                {
                    int take = Mathf.Min(_resourceSlots[i].count, remaining);
                    _resourceSlots[i].count -= take;
                    remaining -= take;
                    if (_resourceSlots[i].count <= 0)
                    {
                        _resourceSlots[i].hasItem = false;
                        _resourceSlots[i].count = 0;
                    }
                }
            }
        }

        public void RefreshAllUI()
        {
            // 1. Update bottom 4-slot Hotbar
            if (slotWidgets != null)
            {
                for (int i = 0; i < slotWidgets.Length; i++)
                {
                    UpdateWidgetAtIndex(slotWidgets[i], i, true);
                }
            }

            // 2. Update collapsible 28-slot Backpack Grid (unlocked slots interactive, locked slots show padlock!)
            if (backpackSlotWidgets != null)
            {
                for (int i = 0; i < backpackSlotWidgets.Length; i++)
                {
                    var w = backpackSlotWidgets[i];
                    if (w == null) continue;
                    bool unlocked = i < MaxSlots;
                    w.gameObject.SetActive(true);
                    w.SetLocked(!unlocked);
                    if (unlocked)
                    {
                        UpdateWidgetAtIndex(w, i, false);
                        w.SetSelected(i == SelectedSlotIndex);
                    }
                }
            }

            // 3. Update compact SAC (X/Max) label & header
            int used = GetUsedSlotCount();
            if (bagToggleLabel != null)
            {
                bagToggleLabel.text = $"SAC\n{used}/{MaxSlots}";
            }
            if (backpackHeaderText != null)
            {
                backpackHeaderText.text = $"INVENTAIRE  ({used} / {MaxSlots} CASES)";
            }
        }

        private void UpdateWidgetAtIndex(InventorySlotUI widget, int slotIndex, bool showKeyNumber)
        {
            if (widget == null) return;
            if (slotIndex == 0)
            {
                widget.SetVisual(pickaxeIcon, 1, true);
            }
            else
            {
                int rIdx = slotIndex - 1;
                if (rIdx >= 0 && rIdx < _resourceSlots.Length && _resourceSlots[rIdx].hasItem && _resourceSlots[rIdx].count > 0)
                {
                    var st = _resourceSlots[rIdx];
                    string badge = null;
                    Sprite miniIcon = null;
                    if (SealedDrawerRegistry.TryGet(st.cellUuid, out SealedDrawerData sd))
                    {
                        badge = SealedDrawerRegistry.FormatSlotBadge(st.cellUuid);
                        if (sd.hasLockedItem) miniIcon = GetIcon((ResourceType)sd.lockedItemType);
                    }
                    widget.SetVisual(GetIcon(st.resourceType), st.count, false, badge, miniIcon);
                }
                else
                {
                    widget.SetVisual(null, 0, false);
                }
            }

            if (widget.keyHintText != null)
            {
                widget.keyHintText.text = showKeyNumber ? (slotIndex + 1).ToString() : string.Empty;
            }
        }

        public bool TryGetHeldItem(out ResourceType type)
        {
            type = ResourceType.Wood;
            if (SelectedSlotIndex <= 0) return false;
            int rIdx = SelectedSlotIndex - 1;
            if (rIdx < 0 || rIdx >= ResourceSlotCapacity) return false;
            if (!_resourceSlots[rIdx].hasItem || _resourceSlots[rIdx].count <= 0) return false;
            type = _resourceSlots[rIdx].resourceType;
            return true;
        }

        public bool IsHoldingUpgradeCard(out ResourceType cardType)
        {
            if (TryGetHeldItem(out cardType) && ResourceNode.IsUpgradeCard(cardType))
                return true;
            return false;
        }

        public bool IsHoldingBuildingItem(out BuildableKind kind, out ChestTier chestTier)
        {
            kind = BuildableKind.SmallChest;
            chestTier = ChestTier.Basic;
            if (TryGetHeldItem(out ResourceType held) && ResourceNode.IsBuildingItem(held, out kind, out chestTier))
                return true;
            return false;
        }

        public bool CanDismantleWithCurrentTool()
        {
            TryGetHeldItem(out ResourceType held);
            return ResourceNode.CanToolDismantleMachines(IsPickaxeEquipped, held);
        }

        public string GetSelectedSlotCellUuid()
        {
            if (SelectedSlotIndex <= 0) return null;
            int rIdx = SelectedSlotIndex - 1;
            if (rIdx < 0 || rIdx >= ResourceSlotCapacity) return null;
            if (!_resourceSlots[rIdx].hasItem || _resourceSlots[rIdx].count <= 0) return null;
            return _resourceSlots[rIdx].cellUuid;
        }

        public bool ConsumeOneFromSelectedSlot()
        {
            return ConsumeOneFromSelectedSlot(out _);
        }

        public bool ConsumeOneFromSelectedSlot(out string consumedCellUuid)
        {
            consumedCellUuid = null;
            if (SelectedSlotIndex <= 0) return false;
            int rIdx = SelectedSlotIndex - 1;
            if (rIdx < 0 || rIdx >= ResourceSlotCapacity) return false;
            if (!_resourceSlots[rIdx].hasItem || _resourceSlots[rIdx].count <= 0) return false;

            consumedCellUuid = _resourceSlots[rIdx].cellUuid;
            _resourceSlots[rIdx].count--;
            if (_resourceSlots[rIdx].count <= 0)
            {
                _resourceSlots[rIdx].hasItem = false;
                _resourceSlots[rIdx].count = 0;
                _resourceSlots[rIdx].cellUuid = null;
            }
            RefreshAllUI();
            OnInventoryChanged?.Invoke();
            OnSelectedSlotChanged?.Invoke(SelectedSlotIndex);
            return true;
        }

        public ResourceStack GetResourceSlot(int resourceSlotIndex)
        {
            if (resourceSlotIndex < 0 || resourceSlotIndex >= ResourceSlotCapacity)
                return default;
            return _resourceSlots[resourceSlotIndex];
        }

        public bool TryRemoveFromResourceSlot(int resourceSlotIndex, int amount, out ResourceType type, out int removed)
        {
            type = ResourceType.Wood;
            removed = 0;
            if (amount <= 0 || resourceSlotIndex < 0 || resourceSlotIndex >= ResourceSlotCapacity) return false;
            if (!_resourceSlots[resourceSlotIndex].hasItem || _resourceSlots[resourceSlotIndex].count <= 0) return false;

            type = _resourceSlots[resourceSlotIndex].resourceType;
            removed = Mathf.Min(amount, _resourceSlots[resourceSlotIndex].count);
            _resourceSlots[resourceSlotIndex].count -= removed;
            if (_resourceSlots[resourceSlotIndex].count <= 0)
            {
                _resourceSlots[resourceSlotIndex].hasItem = false;
                _resourceSlots[resourceSlotIndex].count = 0;
            }
            RefreshAllUI();
            OnInventoryChanged?.Invoke();
            OnSelectedSlotChanged?.Invoke(SelectedSlotIndex);
            return true;
        }

        public void ClearAllResourceSlots()
        {
            for (int i = 0; i < _resourceSlots.Length; i++)
            {
                _resourceSlots[i].hasItem = false;
                _resourceSlots[i].count = 0;
                _resourceSlots[i].cellUuid = null;
            }
            RefreshAllUI();
            OnInventoryChanged?.Invoke();
        }

        public bool TryAddSealedItem(ResourceType type, string sealedUuid)
        {
            if (string.IsNullOrEmpty(sealedUuid))
                return TryAddResource(type, 1);

            int cap = ResourceSlotCapacity;
            for (int i = 0; i < cap; i++)
            {
                if (!_resourceSlots[i].hasItem)
                {
                    _resourceSlots[i].hasItem = true;
                    _resourceSlots[i].resourceType = type;
                    _resourceSlots[i].count = 1;
                    _resourceSlots[i].cellUuid = sealedUuid;
                    RefreshAllUI();
                    OnInventoryChanged?.Invoke();
                    return true;
                }
            }
            return false;
        }

        public bool TryAddDiskWithCell(StorageCellData cell)
        {
            if (cell == null) return false;
            ResourceType diskType = cell.GetDiskResourceType();
            int cap = ResourceSlotCapacity;
            for (int i = 0; i < cap; i++)
            {
                if (!_resourceSlots[i].hasItem)
                {
                    _resourceSlots[i].hasItem = true;
                    _resourceSlots[i].resourceType = diskType;
                    _resourceSlots[i].count = 1;
                    _resourceSlots[i].cellUuid = cell.uuid;
                    RefreshAllUI();
                    OnInventoryChanged?.Invoke();
                    return true;
                }
            }
            return false;
        }

        public bool TryTakeDiskFromSlot(int resourceSlotIndex, out StorageCellData cell)
        {
            cell = null;
            if (resourceSlotIndex < 0 || resourceSlotIndex >= ResourceSlotCapacity) return false;
            var st = _resourceSlots[resourceSlotIndex];
            if (!st.hasItem || st.count <= 0 || !ResourceNode.IsAEDisk(st.resourceType, out var cat, out var tier)) return false;

            cell = AENetworkManager.EnsureInstance().GetOrCreateCell(st.cellUuid, cat, tier);
            _resourceSlots[resourceSlotIndex].count--;
            if (_resourceSlots[resourceSlotIndex].count <= 0)
            {
                _resourceSlots[resourceSlotIndex].hasItem = false;
                _resourceSlots[resourceSlotIndex].count = 0;
                _resourceSlots[resourceSlotIndex].cellUuid = null;
            }
            RefreshAllUI();
            OnInventoryChanged?.Invoke();
            return true;
        }

        public void SetResourceSlotRaw(int resourceSlotIndex, ResourceType type, int count, string cellUuid = null)
        {
            if (resourceSlotIndex < 0 || resourceSlotIndex >= _resourceSlots.Length) return;
            if (count <= 0)
            {
                _resourceSlots[resourceSlotIndex].hasItem = false;
                _resourceSlots[resourceSlotIndex].count = 0;
                _resourceSlots[resourceSlotIndex].cellUuid = null;
            }
            else
            {
                _resourceSlots[resourceSlotIndex].hasItem = true;
                _resourceSlots[resourceSlotIndex].resourceType = type;
                _resourceSlots[resourceSlotIndex].count = Mathf.Min(count, maxStackPerSlot);
                _resourceSlots[resourceSlotIndex].cellUuid = cellUuid;
            }
            OnInventoryChanged?.Invoke();
        }

        public void SetResourceSlotAndRefresh(int resourceSlotIndex, ResourceStack stack)
        {
            if (resourceSlotIndex < 0 || resourceSlotIndex >= ResourceSlotCapacity) return;
            if (!stack.hasItem || stack.count <= 0)
            {
                _resourceSlots[resourceSlotIndex] = default;
            }
            else
            {
                stack.count = Mathf.Min(stack.count, maxStackPerSlot);
                _resourceSlots[resourceSlotIndex] = stack;
            }
            RefreshAllUI();
            OnInventoryChanged?.Invoke();
            OnSelectedSlotChanged?.Invoke(SelectedSlotIndex);
        }

        public int MaxStackPerSlot => maxStackPerSlot;

        public Sprite GetIcon(ResourceType type)
        {
            var db = ResourceIconDatabase.FindOrGet();
            if (db != null)
            {
                Sprite dbSp = db.GetSprite(type);
                if (dbSp != null) return dbSp;
            }

            if (ResourceNode.IsAEDisk(type, out AECellCategory cat, out AECellTier tier))
            {
                int idx = Mathf.Clamp((int)tier, 0, 6);
                if (cat == AECellCategory.Items && diskItemIcons != null && idx < diskItemIcons.Length) return diskItemIcons[idx];
                if (cat == AECellCategory.Fluids && diskFluidIcons != null && idx < diskFluidIcons.Length) return diskFluidIcons[idx];
                if (cat == AECellCategory.Energy && diskEnergyIcons != null && idx < diskEnergyIcons.Length) return diskEnergyIcons[idx];
            }

            switch (type)
            {
                case ResourceType.Wood:        return woodIcon;
                case ResourceType.Stone:       return stoneIcon;
                case ResourceType.Coal:        return coalIcon;
                case ResourceType.Copper:      return copperIcon;
                case ResourceType.Iron:        return ironIcon;
                case ResourceType.Diamond:     return diamondIcon;
                case ResourceType.CardCopper:  return cardCopperIcon;
                case ResourceType.CardIron:    return cardIronIcon;
                case ResourceType.CardDiamond: return cardDiamondIcon;
                case ResourceType.CopperIngot:    return copperIngotIcon;
                case ResourceType.IronIngot:      return ironIngotIcon;
                case ResourceType.SteelIngot:     return steelIngotIcon;
                case ResourceType.CopperDust:     return copperDustIcon;
                case ResourceType.IronDust:       return ironDustIcon;
                case ResourceType.ChickenWood:    return chickenWoodIcon;
                case ResourceType.ChickenStone:   return chickenStoneIcon;
                case ResourceType.ChickenSand:    return chickenSandIcon;
                case ResourceType.ChickenCoal:    return chickenCoalIcon;
                case ResourceType.ChickenCopper:  return chickenCopperIcon;
                case ResourceType.ChickenIron:    return chickenIronIcon;
                case ResourceType.ChickenDiamond: return chickenDiamondIcon;
                case ResourceType.Building_Chest_Basic:     return chestBasicIcon != null ? chestBasicIcon : (GetBuildableIcon(BuildableKind.SmallChest) ?? woodIcon);
                case ResourceType.Building_Chest_Copper:    return chestCopperIcon != null ? chestCopperIcon : (cardCopperIcon != null ? cardCopperIcon : chestBasicIcon);
                case ResourceType.Building_Chest_Iron:      return chestIronIcon != null ? chestIronIcon : (cardIronIcon != null ? cardIronIcon : chestBasicIcon);
                case ResourceType.Building_Chest_Diamond:   return chestDiamondIcon != null ? chestDiamondIcon : (cardDiamondIcon != null ? cardDiamondIcon : chestBasicIcon);
                case ResourceType.Building_WoodDrawer:      return drawerWoodIcon != null ? drawerWoodIcon : chestBasicIcon;
                case ResourceType.Building_FramedDrawer:    return drawerFramedIcon != null ? drawerFramedIcon : chestBasicIcon;
                case ResourceType.DrawerCardCopper:         return drawerCardCopperIcon != null ? drawerCardCopperIcon : cardCopperIcon;
                case ResourceType.DrawerCardIron:           return drawerCardIronIcon != null ? drawerCardIronIcon : cardIronIcon;
                case ResourceType.DrawerCardDiamond:        return drawerCardDiamondIcon != null ? drawerCardDiamondIcon : cardDiamondIcon;
                case ResourceType.Building_AEController:
                case ResourceType.Building_AEDriveBay:
                case ResourceType.Building_AETerminal:
                case ResourceType.Building_AEImportBus:
                case ResourceType.Building_AEExportBus:
                case ResourceType.Building_AEInterfaceCraft:
                case ResourceType.Building_UpgradeStation:
                case ResourceType.Building_ElectricFurnace:
                case ResourceType.Building_OreCrusher:
                case ResourceType.Building_CoalGenerator:
                case ResourceType.Building_SolarGenerator:
                case ResourceType.Building_WindGenerator:
                case ResourceType.Building_WaterWheel:
                case ResourceType.Building_AutoSawmill:
                case ResourceType.Building_RoostSingle:
                case ResourceType.Building_RoostBreeder:
                case ResourceType.Building_RoostCollector:
                case ResourceType.Building_CoalFurnace:
                case ResourceType.Building_WoodCutter:
                case ResourceType.Building_StoneCutter:
                    if (ResourceNode.IsBuildingItem(type, out BuildableKind bk, out _))
                    {
                        Sprite bi = GetBuildableIcon(bk);
                        if (bi != null) return bi;
                    }
                    return machineGenericIcon != null ? machineGenericIcon : ironIngotIcon;
                case ResourceType.Glass:
                case ResourceType.Charcoal:
                case ResourceType.WoodPlank:
                case ResourceType.Sawdust:
                case ResourceType.ReinforcedBeam:
                case ResourceType.StoneBrick:
                case ResourceType.Gravel:
                case ResourceType.Sand:
                case ResourceType.SteelPlate:
                    return GetOrCreateProceduralMaterialIcon(type);
                case ResourceType.RawCopper:
                    return rawCopperIcon != null ? rawCopperIcon : GetOrCreateProceduralMaterialIcon(type);
                case ResourceType.RawIron:
                    return rawIronIcon != null ? rawIronIcon : GetOrCreateProceduralMaterialIcon(type);
                case ResourceType.RawTungsten:
                    return rawTungstenIcon != null ? rawTungstenIcon : GetOrCreateProceduralMaterialIcon(type);
                case ResourceType.TungstenIngot:
                    return tungstenIngotIcon != null ? tungstenIngotIcon : GetOrCreateProceduralMaterialIcon(type);
                default:                          return null;
            }
        }

        [Header("Raw Ore & Tungsten Icons")]
        public Sprite rawCopperIcon;
        public Sprite rawIronIcon;
        public Sprite rawTungstenIcon;
        public Sprite tungstenIngotIcon;

        private static readonly Dictionary<ResourceType, Sprite> _procIcons = new Dictionary<ResourceType, Sprite>();

        private Sprite GetBuildableIcon(BuildableKind kind)
        {
            int idx = (int)kind;
            if (buildableIcons != null && idx >= 0 && idx < buildableIcons.Length)
                return buildableIcons[idx];
            return null;
        }

        private static Sprite GetOrCreateProceduralMaterialIcon(ResourceType type)
        {
            if (_procIcons.TryGetValue(type, out Sprite cached) && cached != null) return cached;

            Color mainCol = Color.gray;
            Color accentCol = Color.white;
            switch (type)
            {
                case ResourceType.Glass:          mainCol = new Color(0.68f, 0.94f, 1.00f); accentCol = new Color(0.95f, 0.99f, 1.00f); break;
                case ResourceType.Charcoal:       mainCol = new Color(0.18f, 0.16f, 0.14f); accentCol = new Color(0.45f, 0.32f, 0.20f); break;
                case ResourceType.WoodPlank:      mainCol = new Color(0.76f, 0.52f, 0.26f); accentCol = new Color(0.56f, 0.36f, 0.16f); break;
                case ResourceType.Sawdust:        mainCol = new Color(0.88f, 0.74f, 0.44f); accentCol = new Color(0.72f, 0.56f, 0.28f); break;
                case ResourceType.ReinforcedBeam: mainCol = new Color(0.48f, 0.32f, 0.18f); accentCol = new Color(0.66f, 0.72f, 0.78f); break;
                case ResourceType.StoneBrick:     mainCol = new Color(0.56f, 0.60f, 0.66f); accentCol = new Color(0.36f, 0.40f, 0.46f); break;
                case ResourceType.Gravel:         mainCol = new Color(0.48f, 0.50f, 0.52f); accentCol = new Color(0.68f, 0.70f, 0.72f); break;
                case ResourceType.Sand:           mainCol = new Color(0.94f, 0.82f, 0.46f); accentCol = new Color(0.80f, 0.66f, 0.32f); break;
                case ResourceType.SteelPlate:     mainCol = new Color(0.62f, 0.72f, 0.82f); accentCol = new Color(0.88f, 0.94f, 1.00f); break;
                case ResourceType.RawCopper:      mainCol = new Color(0.46f, 0.50f, 0.56f); accentCol = new Color(0.96f, 0.48f, 0.16f); break;
                case ResourceType.RawIron:        mainCol = new Color(0.44f, 0.48f, 0.54f); accentCol = new Color(0.82f, 0.90f, 0.98f); break;
                case ResourceType.RawTungsten:    mainCol = new Color(0.17f, 0.19f, 0.24f); accentCol = new Color(0.42f, 0.54f, 0.68f); break;
                case ResourceType.TungstenIngot:  mainCol = new Color(0.42f, 0.52f, 0.62f); accentCol = new Color(0.72f, 0.80f, 0.92f); break;
            }

            const int sz = 48;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            Color outline = new Color(0.08f, 0.10f, 0.14f, 1f);
            Color clear = new Color(0f, 0f, 0f, 0f);
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    bool inBox = x >= 6 && x < sz - 6 && y >= 6 && y < sz - 6;
                    if (!inBox) { tex.SetPixel(x, y, clear); continue; }
                    bool border = x < 9 || x >= sz - 9 || y < 9 || y >= sz - 9;
                    if (border) { tex.SetPixel(x, y, outline); continue; }
                    bool stripe = (type == ResourceType.WoodPlank && (y == 20 || y == 30)) ||
                                  (type == ResourceType.StoneBrick && (y == 24 || (x == 24 && y > 24) || (x == 16 && y < 24))) ||
                                  (type == ResourceType.ReinforcedBeam && (x < 14 || x > sz - 15)) ||
                                  (type == ResourceType.Glass && Mathf.Abs((x - y) - 6) < 3) ||
                                  (type == ResourceType.SteelPlate && ((x < 13 && y < 13) || (x > sz - 14 && y > sz - 14) || (x < 13 && y > sz - 14) || (x > sz - 14 && y < 13))) ||
                                  ((type == ResourceType.RawCopper || type == ResourceType.RawIron) && (((x - 16) * (x - 16) + (y - 30) * (y - 30) < 42) || ((x - 31) * (x - 31) + (y - 22) * (y - 22) < 48) || ((x - 20) * (x - 20) + (y - 15) * (y - 15) < 30))) ||
                                  ((type == ResourceType.Sand || type == ResourceType.Gravel || type == ResourceType.Sawdust) && ((x * 7 + y * 13) % 11 < 3));
                    Color c = stripe ? accentCol : (y > sz * 0.62f ? Color.Lerp(mainCol, Color.white, 0.18f) : mainCol);
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 48f);
            _procIcons[type] = sp;
            return sp;
        }
    }
}
