using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Mobile-ergonomic Split-Screen Storage Chest UI:
    /// - Left column: Player Inventory slots (1-tap quick-transfer full stack to Chest)
    /// - Right column: Chest slots (6 / 9 / 12 / 15 slots depending on tier, 1-tap quick-transfer back to Player)
    /// Animates the StorageChest's articulated Lid open/shut automatically.
    /// </summary>
    public class ChestUIManager : MonoBehaviour
    {
        [Header("Core References")]
        public InventorySystem inventory;

        [Header("Split-Screen Panel")]
        public GameObject chestPanelRoot;
        public Button closeButton;
        public Button networkButton;
        public Text playerHeaderText;
        public Text chestHeaderText;

        [Header("Player Side Slots (Up to 27 resource slots)")]
        public Button[] playerSlotButtons;
        public Image[] playerSlotIcons;
        public Text[] playerSlotCounts;

        [Header("Chest Side Slots (Up to 15 slots)")]
        public Button[] chestSlotButtons;
        public Image[] chestSlotIcons;
        public Text[] chestSlotCounts;

        public bool IsChestUIOpen => chestPanelRoot != null && chestPanelRoot.activeSelf;
        public StorageChest ActiveChest { get; private set; }

        private void Start()
        {
            if (closeButton != null) closeButton.onClick.AddListener(CloseChest);
            // Direct Wi-Fi item transfer removed from Chests — physical LaserIO LaserNodes handle item transfer!
            if (networkButton != null) networkButton.gameObject.SetActive(false);

            if (playerSlotButtons != null)
            {
                for (int i = 0; i < playerSlotButtons.Length; i++)
                {
                    int idx = i;
                    if (playerSlotButtons[i] != null)
                        playerSlotButtons[i].onClick.AddListener(() => TransferPlayerSlotToChest(idx));
                }
            }

            if (chestSlotButtons != null)
            {
                for (int i = 0; i < chestSlotButtons.Length; i++)
                {
                    int idx = i;
                    if (chestSlotButtons[i] != null)
                        chestSlotButtons[i].onClick.AddListener(() => TransferChestSlotToPlayer(idx));
                }
            }

            if (chestPanelRoot != null) chestPanelRoot.SetActive(false);
        }

        private GridLayoutGroup _chestGrid;
        private Vector2Int _lastScreen;

        private void Update()
        {
            if (!IsChestUIOpen) return;
            if (Screen.width != _lastScreen.x || Screen.height != _lastScreen.y)
            {
                _lastScreen = new Vector2Int(Screen.width, Screen.height);
                ApplyResponsiveChestGrid();
            }
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                CloseChest();
            }
        }

        public void ApplyResponsiveChestGrid()
        {
            if (chestPanelRoot == null) return;
            var rm = PortraitLayoutManager.GetMetrics();
            if (_chestGrid == null)
            {
                var cp = chestPanelRoot.transform.Find("ChestWindow/ChestPane");
                if (cp == null) cp = InventoryUI.Instance?.ActiveMachineCardRect?.Find("ChestPane");
                if (cp != null) _chestGrid = cp.GetComponentInChildren<GridLayoutGroup>(true);
            }
            if (_chestGrid != null)
            {
                _chestGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                _chestGrid.constraintCount = rm.gridColumns; // 5 Portrait, 7 Landscape
                _chestGrid.cellSize = new Vector2(rm.slotSize, rm.slotSize); // Exact 1:1 square (56x56 pt)!
                _chestGrid.spacing = new Vector2(rm.spacing, rm.spacing);    // Uniform 8 pt spacing
                _chestGrid.childAlignment = TextAnchor.UpperCenter;
            }

            if (chestHeaderText != null)
            {
                chestHeaderText.fontSize = rm.titleFontPx;
                chestHeaderText.fontStyle = FontStyle.Bold;
            }

            // Enforce 80% preserveAspect icon fill & Retina TMP SDF counters on every chest slot!
            if (chestSlotIcons != null)
            {
                for (int i = 0; i < chestSlotIcons.Length; i++)
                {
                    if (chestSlotIcons[i] == null) continue;
                    chestSlotIcons[i].preserveAspect = true;
                    var rt = chestSlotIcons[i].rectTransform;
                    rt.anchorMin = new Vector2(0.12f, 0.12f);
                    rt.anchorMax = new Vector2(0.88f, 0.88f);
                    rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
                }
            }
            if (chestSlotCounts != null)
            {
                for (int i = 0; i < chestSlotCounts.Length; i++)
                {
                    if (chestSlotCounts[i] == null) continue;
                    chestSlotCounts[i].fontStyle = FontStyle.Bold;
                    chestSlotCounts[i].fontSize = rm.counterFontPx;
                    chestSlotCounts[i].alignment = TextAnchor.LowerRight;
                }
            }

            Transform win = InventoryUI.Instance?.ActiveMachineCardRect ?? chestPanelRoot.transform.Find("ChestWindow");
            if (win != null) PortraitLayoutManager.PolishWindowRetina(win, rm);
        }

        public void OpenChest(StorageChest chest)
        {
            if (chest == null || chestPanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);

            if (ActiveChest != null && ActiveChest != chest)
            {
                ActiveChest.SetOpen(false);
                ActiveChest.OnChestChanged -= RefreshUI;
            }

            ActiveChest = chest;
            ActiveChest.SetOpen(true);
            ActiveChest.OnChestChanged += RefreshUI;

            chestPanelRoot.SetActive(true);
            ApplyResponsiveChestGrid();
            RefreshUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenActiveChestNetwork()
        {
            if (ActiveChest == null) return;
            var node = NetworkNodeComponent.EnsureOn(ActiveChest.gameObject);
            var netUI = FindAnyObjectByType<LogisticsNetworkUIManager>();
            if (netUI != null) netUI.OpenForMachine(node);
        }

        public void CloseChest()
        {
            if (ActiveChest != null)
            {
                ActiveChest.SetOpen(false);
                ActiveChest.OnChestChanged -= RefreshUI;
                ActiveChest = null;
            }

            if (chestPanelRoot != null && chestPanelRoot.activeSelf)
            {
                chestPanelRoot.SetActive(false);
                SkillTreeManager.RefreshGlobalMenuState();
            }
        }

        public bool TransferPlayerSlotToChest(int playerResourceSlotIndex)
        {
            if (playerSlotButtons != null && playerResourceSlotIndex >= 0 && playerResourceSlotIndex < playerSlotButtons.Length && playerSlotButtons[playerResourceSlotIndex] != null)
            {
                var drag = playerSlotButtons[playerResourceSlotIndex].GetComponent<DraggableSlotUI>();
                if (drag != null && drag.ShouldSuppressClick) return false;
            }
            if (ActiveChest == null || inventory == null) return false;
            var stack = inventory.GetResourceSlot(playerResourceSlotIndex);
            if (!stack.hasItem || stack.count <= 0) return false;

            if (ResourceNode.IsAEDisk(stack.resourceType, out _, out _) || SealedDrawerRegistry.IsSealedDrawerUuid(stack.cellUuid))
            {
                if (!ActiveChest.TryAddDiskToChest(stack.resourceType, stack.cellUuid)) return false;
                inventory.TryRemoveFromResourceSlot(playerResourceSlotIndex, 1, out _, out _);
                SaveSystem.RequestImmediateSave();
                RefreshUI();
                return true;
            }

            int moved = ActiveChest.TryAddItems(stack.resourceType, stack.count);
            if (moved <= 0) return false;

            inventory.TryRemoveFromResourceSlot(playerResourceSlotIndex, moved, out _, out _);
            SaveSystem.RequestImmediateSave();
            RefreshUI();
            return true;
        }

        public bool TransferChestSlotToPlayer(int chestSlotIndex)
        {
            if (chestSlotButtons != null && chestSlotIndex >= 0 && chestSlotIndex < chestSlotButtons.Length && chestSlotButtons[chestSlotIndex] != null)
            {
                var drag = chestSlotButtons[chestSlotIndex].GetComponent<DraggableSlotUI>();
                if (drag != null && drag.ShouldSuppressClick) return false;
            }
            if (ActiveChest == null || inventory == null) return false;
            var stack = ActiveChest.GetSlot(chestSlotIndex);
            if (!stack.hasItem || stack.count <= 0) return false;

            if (ResourceNode.IsAEDisk(stack.resourceType, out var cat, out var tier))
            {
                var cell = AENetworkManager.EnsureInstance().GetOrCreateCell(stack.cellUuid, cat, tier);
                if (!inventory.TryAddDiskWithCell(cell)) return false;
                ActiveChest.TryRemoveFromSlot(chestSlotIndex, 1, out _, out _);
                SaveSystem.RequestImmediateSave();
                RefreshUI();
                return true;
            }

            if (SealedDrawerRegistry.IsSealedDrawerUuid(stack.cellUuid))
            {
                if (!inventory.TryAddSealedItem(stack.resourceType, stack.cellUuid)) return false;
                ActiveChest.TryRemoveFromSlot(chestSlotIndex, 1, out _, out _);
                SaveSystem.RequestImmediateSave();
                RefreshUI();
                return true;
            }

            // Move as many as fit into player inventory
            int moved = 0;
            for (int n = 0; n < stack.count; n++)
            {
                if (inventory.TryAddResource(stack.resourceType, 1)) moved++;
                else break;
            }
            if (moved <= 0) return false;

            ActiveChest.TryRemoveFromSlot(chestSlotIndex, moved, out _, out _);
            SaveSystem.RequestImmediateSave();
            RefreshUI();
            return true;
        }

        public void RefreshUI()
        {
            if (!IsChestUIOpen || ActiveChest == null || inventory == null) return;

            int pCap = inventory.ResourceSlotCapacity;
            int cCap = ActiveChest.SlotCapacity;

            if (playerHeaderText != null)
                playerHeaderText.text = $"INVENTAIRE JOUEUR ({inventory.GetUsedSlotCount() - 1}/{pCap})";

            if (chestHeaderText != null)
                chestHeaderText.text = $"{StorageChest.GetTierDisplayName(ActiveChest.CurrentTier).ToUpper()} ({ActiveChest.GetUsedSlotCount()}/{cCap} SLOTS)";

            // Refresh Player Slots
            if (playerSlotButtons != null)
            {
                for (int i = 0; i < playerSlotButtons.Length; i++)
                {
                    bool unlocked = i < pCap;
                    if (playerSlotButtons[i] != null) playerSlotButtons[i].gameObject.SetActive(unlocked);
                    if (!unlocked) continue;

                    var st = inventory.GetResourceSlot(i);
                    ApplySlotVisual(
                        playerSlotIcons != null && i < playerSlotIcons.Length ? playerSlotIcons[i] : null,
                        playerSlotCounts != null && i < playerSlotCounts.Length ? playerSlotCounts[i] : null,
                        st);
                }
            }

            // Refresh Chest Slots (6 / 9 / 12 / 15)
            if (chestSlotButtons != null)
            {
                for (int i = 0; i < chestSlotButtons.Length; i++)
                {
                    bool unlocked = i < cCap;
                    if (chestSlotButtons[i] != null) chestSlotButtons[i].gameObject.SetActive(unlocked);
                    if (!unlocked) continue;

                    var st = ActiveChest.GetSlot(i);
                    ApplySlotVisual(
                        chestSlotIcons != null && i < chestSlotIcons.Length ? chestSlotIcons[i] : null,
                        chestSlotCounts != null && i < chestSlotCounts.Length ? chestSlotCounts[i] : null,
                        st);
                }
            }
        }

        private void ApplySlotVisual(Image iconImg, Text countText, InventorySystem.ResourceStack stack)
        {
            bool filled = stack.hasItem && stack.count > 0;
            if (iconImg != null)
            {
                iconImg.sprite = filled ? inventory.GetIcon(stack.resourceType) : null;
                iconImg.enabled = filled && iconImg.sprite != null;
            }
            if (countText != null)
            {
                if (filled && SealedDrawerRegistry.IsSealedDrawerUuid(stack.cellUuid))
                {
                    countText.text = SealedDrawerRegistry.FormatSlotBadge(stack.cellUuid);
                    countText.color = new Color(0.38f, 0.96f, 1.00f, 1f);
                }
                else
                {
                    countText.text = filled ? $"x{stack.count}" : string.Empty;
                    countText.color = Color.white;
                }
            }
        }
    }
}
