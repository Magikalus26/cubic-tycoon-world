using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Unified Mobile-Ergonomic UI Manager for all Applied Energistics 2 blocks:
    /// 1) AE_DriveBay       : 8 physical disk slots (tier, fill bar, 1-tap extract) + player disk 1-tap insert + RÉSEAU
    /// 2) AE_Terminal       : 3 Tabs (ITEMS with search + x1/x16/x64 withdraw + deposit | FLUIDES | ÉNERGIE FE/t) + RÉSEAU
    /// 3) AE_ExportBus      : 4 configurable target item/fluid filter slots + RÉSEAU
    /// 4) AE_InterfaceCraft : Target item + minimum stock threshold (-/+ & presets) + RÉSEAU
    /// </summary>
    public class AEUIManager : MonoBehaviour
    {
        [Header("Core References")]
        public InventorySystem inventory;
        public Font uiFont;

        [Header("1) AE Drive Bay Panel")]
        public GameObject driveBayPanelRoot;
        public Button driveBayCloseBtn;
        public Button driveBayNetworkBtn;
        public Button[] baySlotButtons;       // 8
        public Image[] baySlotIcons;          // 8
        public Image[] baySlotFillBars;       // 8
        public Text[] baySlotLabels;          // 8
        public Transform playerDisksContent;  // Horizontal/vertical strip of player disks for 1-tap insert

        [Header("2) AE Terminal Panel")]
        public GameObject terminalPanelRoot;
        public Button terminalCloseBtn;
        public Button terminalNetworkBtn;
        public Text terminalPowerStatusText;
        public Button[] terminalTabButtons;     // 0:ITEMS, 1:FLUIDES, 2:ÉNERGIE
        public Image[] terminalTabBackgrounds;
        public GameObject[] terminalTabPages;
        // Items Tab
        public InputField terminalSearchInput;
        public Button terminalQtyToggleBtn;
        public Text terminalQtyToggleLabel;
        public Text terminalItemSummaryText;
        public Transform terminalItemsGridContent;
        public Transform terminalDepositStripContent;
        // Fluids Tab
        public Text terminalFluidSummaryText;
        public Transform terminalFluidsListContent;
        // Energy Tab
        public Image terminalEnergyFill;
        public Text terminalEnergyTotalText;
        public Text terminalEnergyFlowText;

        [Header("3) AE Export Bus Panel")]
        public GameObject exportBusPanelRoot;
        public Button exportBusCloseBtn;
        public Button exportBusNetworkBtn;
        public Text exportBusTargetText;
        public Button[] exportFilterToggleBtns; // 4
        public Button[] exportFilterPrevBtns;   // 4
        public Button[] exportFilterNextBtns;   // 4
        public Button[] exportFilterTypeBtns;   // 4 (Item <-> Fluid)
        public Text[] exportFilterLabels;       // 4

        [Header("4) AE Interface Craft Panel")]
        public GameObject interfacePanelRoot;
        public Button interfaceCloseBtn;
        public Button interfaceNetworkBtn;
        public Button interfaceEnableToggleBtn;
        public Text interfaceEnableLabel;
        public Button interfacePrevItemBtn;
        public Button interfaceNextItemBtn;
        public Text interfaceTargetItemText;
        public Text interfaceStockStatusText;
        public Button interfaceMinusBtn;
        public Button interfacePlusBtn;
        public Button[] interfacePresetBtns; // 50, 250, 500, 1000

        public bool IsAEUIOpen =>
            (driveBayPanelRoot != null && driveBayPanelRoot.activeSelf) ||
            (terminalPanelRoot != null && terminalPanelRoot.activeSelf) ||
            (exportBusPanelRoot != null && exportBusPanelRoot.activeSelf) ||
            (interfacePanelRoot != null && interfacePanelRoot.activeSelf);

        public AEDriveBay ActiveDriveBay { get; private set; }
        public AETerminal ActiveTerminal { get; private set; }
        public AEExportBus ActiveExportBus { get; private set; }
        public AEInterfaceCraft ActiveInterface { get; private set; }

        public int TerminalTabIndex { get; private set; } = 0;
        private int _withdrawAmount = 16; // Cycles 1 -> 16 -> 64

        private readonly List<GameObject> _spawnedBayPlayerDisks = new List<GameObject>(16);
        private readonly List<GameObject> _spawnedTerminalItems = new List<GameObject>(32);
        private readonly List<GameObject> _spawnedDepositItems = new List<GameObject>(28);
        private readonly List<GameObject> _spawnedFluidRows = new List<GameObject>(8);
        private readonly Dictionary<ResourceType, long> _itemCache = new Dictionary<ResourceType, long>(32);
        private readonly Dictionary<string, double> _fluidCache = new Dictionary<string, double>(8);
        private float _liveRefreshTimer;

        private static readonly Color TabActiveCol = new Color(0.14f, 0.78f, 0.96f, 1.0f);
        private static readonly Color TabIdleCol   = new Color(0.14f, 0.20f, 0.32f, 0.95f);

        private void Awake()
        {
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void Start()
        {
            if (driveBayCloseBtn != null) driveBayCloseBtn.onClick.AddListener(CloseAll);
            if (terminalCloseBtn != null) terminalCloseBtn.onClick.AddListener(CloseAll);
            if (exportBusCloseBtn != null) exportBusCloseBtn.onClick.AddListener(CloseAll);
            if (interfaceCloseBtn != null) interfaceCloseBtn.onClick.AddListener(CloseAll);

            if (driveBayNetworkBtn != null) driveBayNetworkBtn.onClick.AddListener(() => OpenNetworkFor(ActiveDriveBay));
            if (terminalNetworkBtn != null) terminalNetworkBtn.onClick.AddListener(() => OpenNetworkFor(ActiveTerminal));
            if (exportBusNetworkBtn != null) exportBusNetworkBtn.onClick.AddListener(() => OpenNetworkFor(ActiveExportBus));
            if (interfaceNetworkBtn != null) interfaceNetworkBtn.onClick.AddListener(() => OpenNetworkFor(ActiveInterface));

            if (baySlotButtons != null)
            {
                for (int i = 0; i < baySlotButtons.Length; i++)
                {
                    int idx = i;
                    if (baySlotButtons[i] != null)
                        baySlotButtons[i].onClick.AddListener(() => OnBaySlotClicked(idx));
                }
            }

            if (terminalTabButtons != null)
            {
                for (int i = 0; i < terminalTabButtons.Length; i++)
                {
                    int t = i;
                    if (terminalTabButtons[i] != null)
                        terminalTabButtons[i].onClick.AddListener(() => SelectTerminalTab(t));
                }
            }

            if (terminalSearchInput != null)
                terminalSearchInput.onValueChanged.AddListener(_ => RefreshTerminalUI());

            if (terminalQtyToggleBtn != null)
                terminalQtyToggleBtn.onClick.AddListener(CycleWithdrawQty);

            if (exportFilterToggleBtns != null)
            {
                for (int i = 0; i < exportFilterToggleBtns.Length; i++)
                {
                    int idx = i;
                    if (exportFilterToggleBtns[i] != null) exportFilterToggleBtns[i].onClick.AddListener(() => ToggleExportFilter(idx));
                    if (exportFilterPrevBtns != null && i < exportFilterPrevBtns.Length && exportFilterPrevBtns[i] != null)
                        exportFilterPrevBtns[i].onClick.AddListener(() => CycleExportFilter(idx, -1));
                    if (exportFilterNextBtns != null && i < exportFilterNextBtns.Length && exportFilterNextBtns[i] != null)
                        exportFilterNextBtns[i].onClick.AddListener(() => CycleExportFilter(idx, 1));
                    if (exportFilterTypeBtns != null && i < exportFilterTypeBtns.Length && exportFilterTypeBtns[i] != null)
                        exportFilterTypeBtns[i].onClick.AddListener(() => ToggleExportFilterDomain(idx));
                }
            }

            if (interfaceEnableToggleBtn != null) interfaceEnableToggleBtn.onClick.AddListener(ToggleInterfaceEnabled);
            if (interfacePrevItemBtn != null) interfacePrevItemBtn.onClick.AddListener(() => CycleInterfaceTarget(-1));
            if (interfaceNextItemBtn != null) interfaceNextItemBtn.onClick.AddListener(() => CycleInterfaceTarget(1));
            if (interfaceMinusBtn != null) interfaceMinusBtn.onClick.AddListener(() => AdjustInterfaceThreshold(-50));
            if (interfacePlusBtn != null) interfacePlusBtn.onClick.AddListener(() => AdjustInterfaceThreshold(50));

            int[] presets = { 50, 250, 500, 1000 };
            if (interfacePresetBtns != null)
            {
                for (int i = 0; i < interfacePresetBtns.Length && i < presets.Length; i++)
                {
                    int p = presets[i];
                    if (interfacePresetBtns[i] != null)
                        interfacePresetBtns[i].onClick.AddListener(() => SetInterfaceThreshold(p));
                }
            }

            HideAllPanels();
        }

        private void HideAllPanels()
        {
            if (driveBayPanelRoot != null) driveBayPanelRoot.SetActive(false);
            if (terminalPanelRoot != null) terminalPanelRoot.SetActive(false);
            if (exportBusPanelRoot != null) exportBusPanelRoot.SetActive(false);
            if (interfacePanelRoot != null) interfacePanelRoot.SetActive(false);
        }

        private void Update()
        {
            if (!IsAEUIOpen) return;

            Keyboard kb = Keyboard.current;
            bool typing = terminalSearchInput != null && terminalSearchInput.isFocused;
            if (!typing && kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                CloseAll();
                return;
            }

            _liveRefreshTimer += Time.deltaTime;
            if (_liveRefreshTimer >= 0.40f)
            {
                _liveRefreshTimer = 0f;
                if (ActiveTerminal != null && terminalPanelRoot.activeSelf && TerminalTabIndex == 2) RefreshTerminalEnergyTab();
                if (ActiveInterface != null && interfacePanelRoot.activeSelf) RefreshInterfaceUI();
            }
        }

        private void OpenNetworkFor(Component comp)
        {
            if (comp == null) return;
            var netUI = FindAnyObjectByType<LogisticsNetworkUIManager>();
            if (netUI != null) netUI.OpenForMachine(NetworkNodeComponent.EnsureOn(comp.gameObject));
        }

        public void OpenDriveBay(AEDriveBay bay)
        {
            if (bay == null || driveBayPanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            CloseAll();
            ActiveDriveBay = bay;
            driveBayPanelRoot.SetActive(true);
            RefreshDriveBayUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenTerminal(AETerminal term)
        {
            if (term == null || terminalPanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            CloseAll();
            ActiveTerminal = term;
            terminalPanelRoot.SetActive(true);
            SelectTerminalTab(TerminalTabIndex);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenExportBus(AEExportBus bus)
        {
            if (bus == null || exportBusPanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            CloseAll();
            ActiveExportBus = bus;
            exportBusPanelRoot.SetActive(true);
            RefreshExportBusUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenInterfaceCraft(AEInterfaceCraft iface)
        {
            if (iface == null || interfacePanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            CloseAll();
            ActiveInterface = iface;
            interfacePanelRoot.SetActive(true);
            RefreshInterfaceUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void CloseAll()
        {
            ActiveDriveBay = null;
            ActiveTerminal = null;
            ActiveExportBus = null;
            ActiveInterface = null;
            HideAllPanels();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        // ==========================================================
        // 1) DRIVE BAY UI (8 SLOTS + SAFE HOT-SWAP)
        // ==========================================================
        public void OnBaySlotClicked(int slotIdx)
        {
            if (baySlotButtons != null && slotIdx >= 0 && slotIdx < baySlotButtons.Length && baySlotButtons[slotIdx] != null)
            {
                var drag = baySlotButtons[slotIdx].GetComponent<DraggableSlotUI>();
                if (drag != null && drag.ShouldSuppressClick) return;
            }
            if (ActiveDriveBay == null || inventory == null) return;
            var mounted = ActiveDriveBay.GetMountedCell(slotIdx);
            if (mounted != null)
            {
                // Safely hot-unplug disk into player inventory (ZERO crash, ZERO data loss!)
                if (!inventory.CanAddResource(mounted.GetDiskResourceType())) return;
                var removed = ActiveDriveBay.RemoveCell(slotIdx);
                if (removed != null) inventory.TryAddDiskWithCell(removed);
                RefreshDriveBayUI();
            }
        }

        public void InsertPlayerDiskIntoBay(int playerResSlotIdx)
        {
            if (ActiveDriveBay == null || inventory == null) return;
            if (!inventory.TryTakeDiskFromSlot(playerResSlotIdx, out StorageCellData cell) || cell == null) return;
            if (!ActiveDriveBay.InsertCellInFirstFreeSlot(cell))
            {
                // Bay full -> return disk safely to player inventory!
                inventory.TryAddDiskWithCell(cell);
            }
            RefreshDriveBayUI();
        }

        public void RefreshDriveBayUI()
        {
            if (ActiveDriveBay == null || inventory == null) return;

            for (int i = 0; i < AEDriveBay.SLOT_COUNT; i++)
            {
                var cell = ActiveDriveBay.GetMountedCell(i);
                bool has = cell != null;
                if (baySlotIcons != null && i < baySlotIcons.Length && baySlotIcons[i] != null)
                {
                    baySlotIcons[i].sprite = has ? inventory.GetIcon(cell.GetDiskResourceType()) : null;
                    baySlotIcons[i].enabled = has && baySlotIcons[i].sprite != null;
                }
                if (baySlotFillBars != null && i < baySlotFillBars.Length && baySlotFillBars[i] != null)
                {
                    baySlotFillBars[i].fillAmount = has ? cell.FillRatio : 0f;
                    baySlotFillBars[i].color = !has ? Color.gray : (cell.FillRatio >= 0.999f ? Color.red : (cell.FillRatio >= 0.80f ? new Color(1f, 0.56f, 0.1f) : new Color(0.18f, 0.92f, 0.42f)));
                }
                if (baySlotLabels != null && i < baySlotLabels.Length && baySlotLabels[i] != null)
                {
                    baySlotLabels[i].text = has
                        ? $"{ResourceNode.GetMaterialDisplayName(cell.GetDiskResourceType())}\n{cell.GetCapacitySummary()}"
                        : $"Slot #{i + 1}\n(Vide)";
                }
            }

            // Populate player inventory disks strip for 1-tap insertion
            ClearList(_spawnedBayPlayerDisks);
            if (playerDisksContent != null)
            {
                int cap = inventory.ResourceSlotCapacity;
                for (int i = 0; i < cap; i++)
                {
                    var st = inventory.GetResourceSlot(i);
                    if (!st.hasItem || !ResourceNode.IsAEDisk(st.resourceType, out var cat, out var tier)) continue;
                    int captured = i;
                    var cell = AENetworkManager.EnsureInstance().GetOrCreateCell(st.cellUuid, cat, tier);
                    string lbl = $"{ResourceNode.GetMaterialDisplayName(st.resourceType)} ({cell.GetCapacitySummary()})";
                    CreateQuickPill(playerDisksContent, _spawnedBayPlayerDisks, lbl, inventory.GetIcon(st.resourceType), new Color(0.16f, 0.46f, 0.72f, 1f), () =>
                    {
                        if (InventoryDragDropManager.Instance != null && InventoryDragDropManager.Instance.IsDragging) return;
                        InsertPlayerDiskIntoBay(captured);
                    });
                    if (_spawnedBayPlayerDisks.Count > 0)
                    {
                        var pillGo = _spawnedBayPlayerDisks[_spawnedBayPlayerDisks.Count - 1];
                        DraggableSlotUI.Bind(pillGo, DragSlotKind.PlayerResource, captured);
                    }
                }
            }
        }

        // ==========================================================
        // 2) TERMINAL UI (3 TABS: ITEMS | FLUIDES | ÉNERGIE)
        // ==========================================================
        public void SelectTerminalTab(int tabIdx)
        {
            TerminalTabIndex = Mathf.Clamp(tabIdx, 0, 2);
            if (terminalTabPages != null)
            {
                for (int i = 0; i < terminalTabPages.Length; i++)
                {
                    if (terminalTabPages[i] != null) terminalTabPages[i].SetActive(i == TerminalTabIndex);
                    if (terminalTabBackgrounds != null && i < terminalTabBackgrounds.Length && terminalTabBackgrounds[i] != null)
                        terminalTabBackgrounds[i].color = i == TerminalTabIndex ? TabActiveCol : TabIdleCol;
                }
            }
            RefreshTerminalUI();
        }

        public void CycleWithdrawQty()
        {
            _withdrawAmount = _withdrawAmount == 1 ? 16 : (_withdrawAmount == 16 ? 64 : 1);
            if (terminalQtyToggleLabel != null) terminalQtyToggleLabel.text = $"RETRAIT : x{_withdrawAmount}";
        }

        public void RefreshTerminalUI()
        {
            if (ActiveTerminal == null) return;
            var ae = AENetworkManager.EnsureInstance();

            if (terminalPowerStatusText != null)
            {
                bool on = ActiveTerminal.IsPowered || ae.HasPoweredController;
                terminalPowerStatusText.text = on ? "RÉSEAU AE2 EN LIGNE (20 FE/t)" : "HORS TENSION — Alimentez un AE_Controller !";
                terminalPowerStatusText.color = on ? new Color(0.40f, 1.0f, 0.56f) : new Color(1.0f, 0.42f, 0.34f);
            }
            if (terminalQtyToggleLabel != null) terminalQtyToggleLabel.text = $"RETRAIT : x{_withdrawAmount}";

            if (TerminalTabIndex == 0) RefreshTerminalItemsTab(ae);
            else if (TerminalTabIndex == 1) RefreshTerminalFluidsTab(ae);
            else RefreshTerminalEnergyTab();
        }

        private void RefreshTerminalItemsTab(AENetworkManager ae)
        {
            ae.GetAllStoredItems(_itemCache, out long used, out long cap);
            if (terminalItemSummaryText != null)
                terminalItemSummaryText.text = $"STOCKAGE ITEMS : {StorageCellData.FormatCompact(used)} / {StorageCellData.FormatCompact(cap)}";

            // Sort stored items descending by quantity & filter by search bar
            var sorted = new List<KeyValuePair<ResourceType, long>>(_itemCache);
            sorted.Sort((a, b) => b.Value.CompareTo(a.Value));
            string query = terminalSearchInput != null ? terminalSearchInput.text.Trim().ToLowerInvariant() : "";

            ClearList(_spawnedTerminalItems);
            if (terminalItemsGridContent != null)
            {
                for (int i = 0; i < sorted.Count; i++)
                {
                    var kv = sorted[i];
                    string name = ResourceNode.GetMaterialDisplayName(kv.Key);
                    if (!string.IsNullOrEmpty(query) && !name.ToLowerInvariant().Contains(query)) continue;

                    ResourceType rt = kv.Key;
                    string label = $"{name}\n<color=#FFE675>{StorageCellData.FormatCompact(kv.Value)}</color>";
                    CreateQuickPill(terminalItemsGridContent, _spawnedTerminalItems, label, inventory != null ? inventory.GetIcon(rt) : null, new Color(0.13f, 0.20f, 0.32f, 1f), () => WithdrawItemFromAE(rt));
                }
            }

            // Player inventory deposit strip
            ClearList(_spawnedDepositItems);
            if (terminalDepositStripContent != null && inventory != null)
            {
                int rCap = inventory.ResourceSlotCapacity;
                for (int i = 0; i < rCap; i++)
                {
                    var st = inventory.GetResourceSlot(i);
                    if (!st.hasItem || st.count <= 0 || ResourceNode.IsAEDisk(st.resourceType, out _, out _)) continue;
                    int slotIdx = i;
                    string lbl = $"+ {ResourceNode.GetMaterialDisplayName(st.resourceType)} x{st.count}";
                    CreateQuickPill(terminalDepositStripContent, _spawnedDepositItems, lbl, inventory.GetIcon(st.resourceType), new Color(0.16f, 0.56f, 0.32f, 1f), () => DepositSlotToAE(slotIdx));
                }
            }
        }

        private void WithdrawItemFromAE(ResourceType type)
        {
            if (inventory == null) return;
            var ae = AENetworkManager.EnsureInstance();
            long taken = ae.ExtractItem(type, _withdrawAmount);
            if (taken <= 0) return;

            int moved = 0;
            for (int i = 0; i < taken; i++)
            {
                if (inventory.TryAddResource(type, 1)) moved++;
                else break;
            }
            if (moved < taken) ae.InsertItem(type, taken - moved); // Inventory full -> return remainder safely!
            SaveSystem.RequestImmediateSave();
            RefreshTerminalUI();
        }

        private void DepositSlotToAE(int playerResSlotIdx)
        {
            if (inventory == null) return;
            var st = inventory.GetResourceSlot(playerResSlotIdx);
            if (!st.hasItem || st.count <= 0) return;

            long inserted = AENetworkManager.EnsureInstance().InsertItem(st.resourceType, st.count);
            if (inserted > 0)
            {
                inventory.TryRemoveFromResourceSlot(playerResSlotIdx, (int)inserted, out _, out _);
                SaveSystem.RequestImmediateSave();
                RefreshTerminalUI();
            }
        }

        private void RefreshTerminalFluidsTab(AENetworkManager ae)
        {
            ae.GetAllStoredFluids(_fluidCache, out double used, out double cap);
            if (terminalFluidSummaryText != null)
                terminalFluidSummaryText.text = $"STOCKAGE FLUIDES : {StorageCellData.FormatCompact((long)used)} / {StorageCellData.FormatCompact((long)cap)} mB";

            ClearList(_spawnedFluidRows);
            if (terminalFluidsListContent != null)
            {
                if (_fluidCache.Count == 0)
                {
                    CreateQuickPill(terminalFluidsListContent, _spawnedFluidRows, "Aucun fluide stocké (Insérez un Disque Fluides 1K..64K)", null, new Color(0.10f, 0.18f, 0.30f, 1f), () => { });
                }
                else
                {
                    foreach (var kv in _fluidCache)
                    {
                        string lbl = $"{kv.Key}  —  {StorageCellData.FormatCompact((long)kv.Value)} mB";
                        CreateQuickPill(terminalFluidsListContent, _spawnedFluidRows, lbl, null, new Color(0.10f, 0.44f, 0.72f, 1f), () => { });
                    }
                }
            }
        }

        private void RefreshTerminalEnergyTab()
        {
            var ae = AENetworkManager.EnsureInstance();
            ae.GetTotalEnergyStats(out double stored, out double cap);
            if (terminalEnergyFill != null) terminalEnergyFill.fillAmount = cap > 0.01d ? Mathf.Clamp01((float)(stored / cap)) : 0f;
            if (terminalEnergyTotalText != null)
                terminalEnergyTotalText.text = $"ÉNERGIE NUMÉRIQUE (DISQUES) : {StorageCellData.FormatCompact((long)stored)} / {StorageCellData.FormatCompact((long)cap)} FE";
            if (terminalEnergyFlowText != null)
                terminalEnergyFlowText.text = $"ENTRÉE : +{Mathf.RoundToInt(ae.LastTickEnergyIn)} FE/t   •   CONSOMMATION : -{Mathf.RoundToInt(ae.LastTickEnergyOut)} FE/t";
        }

        // ==========================================================
        // 3) EXPORT BUS UI (4 TARGET FILTERS)
        // ==========================================================
        private void ToggleExportFilter(int i)
        {
            if (ActiveExportBus == null) return;
            var f = ActiveExportBus.filters[i];
            ActiveExportBus.SetFilterSlot(i, !f.enabled, f.isFluid, f.resourceType, f.fluidId);
            RefreshExportBusUI();
        }

        private void ToggleExportFilterDomain(int i)
        {
            if (ActiveExportBus == null) return;
            var f = ActiveExportBus.filters[i];
            ActiveExportBus.SetFilterSlot(i, true, !f.isFluid, f.resourceType, f.fluidId);
            RefreshExportBusUI();
        }

        private void CycleExportFilter(int i, int delta)
        {
            if (ActiveExportBus == null) return;
            var f = ActiveExportBus.filters[i];
            if (f.isFluid)
            {
                var arr = LogisticsNetworkManager.AllFluidTypes;
                int idx = System.Array.IndexOf(arr, f.fluidId);
                idx = (idx < 0 ? 0 : idx + delta + arr.Length) % arr.Length;
                ActiveExportBus.SetFilterSlot(i, true, true, f.resourceType, arr[idx]);
            }
            else
            {
                var arr = MachineUIManager.AllFilterableResources;
                int idx = System.Array.IndexOf(arr, f.resourceType);
                idx = (idx < 0 ? 0 : idx + delta + arr.Length) % arr.Length;
                ActiveExportBus.SetFilterSlot(i, true, false, arr[idx], f.fluidId);
            }
            RefreshExportBusUI();
        }

        private void RefreshExportBusUI()
        {
            if (ActiveExportBus == null) return;
            if (exportBusTargetText != null)
                exportBusTargetText.text = $"Machine cible : {ActiveExportBus.NetworkNode?.LinkedBlockLabel ?? "Aucune"}";

            for (int i = 0; i < AEExportBus.MAX_FILTERS; i++)
            {
                var f = ActiveExportBus.filters[i];
                if (exportFilterLabels != null && i < exportFilterLabels.Length && exportFilterLabels[i] != null)
                {
                    if (!f.enabled) exportFilterLabels[i].text = $"Filtre #{i + 1} : INACTIF";
                    else exportFilterLabels[i].text = f.isFluid
                        ? $"[FLUIDE] {f.fluidId}"
                        : $"[ITEM] {ResourceNode.GetMaterialDisplayName(f.resourceType)}";
                }
            }
        }

        // ==========================================================
        // 4) INTERFACE CRAFT UI (PASSIVE STOCK KEEPER)
        // ==========================================================
        private void ToggleInterfaceEnabled()
        {
            if (ActiveInterface == null) return;
            ActiveInterface.Configure(!ActiveInterface.passiveEnabled, ActiveInterface.targetItem, ActiveInterface.targetStockThreshold);
            RefreshInterfaceUI();
        }

        private void CycleInterfaceTarget(int delta)
        {
            if (ActiveInterface == null) return;
            var arr = AEInterfaceCraft.MaintainableOutputs;
            int idx = System.Array.IndexOf(arr, ActiveInterface.targetItem);
            idx = (idx < 0 ? 0 : idx + delta + arr.Length) % arr.Length;
            ActiveInterface.Configure(ActiveInterface.passiveEnabled, arr[idx], ActiveInterface.targetStockThreshold);
            RefreshInterfaceUI();
        }

        private void AdjustInterfaceThreshold(int delta)
        {
            if (ActiveInterface == null) return;
            ActiveInterface.Configure(ActiveInterface.passiveEnabled, ActiveInterface.targetItem, ActiveInterface.targetStockThreshold + delta);
            RefreshInterfaceUI();
        }

        private void SetInterfaceThreshold(int val)
        {
            if (ActiveInterface == null) return;
            ActiveInterface.Configure(ActiveInterface.passiveEnabled, ActiveInterface.targetItem, val);
            RefreshInterfaceUI();
        }

        private void RefreshInterfaceUI()
        {
            if (ActiveInterface == null) return;
            if (interfaceEnableLabel != null)
                interfaceEnableLabel.text = ActiveInterface.passiveEnabled ? "MAINTIEN PASSIF : ACTIF" : "MAINTIEN PASSIF : PAUSE";
            if (interfaceTargetItemText != null)
                interfaceTargetItemText.text = ResourceNode.GetMaterialDisplayName(ActiveInterface.targetItem).ToUpper();
            long stock = AENetworkManager.Instance != null ? AENetworkManager.Instance.GetItemCount(ActiveInterface.targetItem) : 0;
            if (interfaceStockStatusText != null)
                interfaceStockStatusText.text = $"STOCK AE ACTUEL : {stock}  /  SEUIL MINIMUM : {ActiveInterface.targetStockThreshold}";
        }

        private void CreateQuickPill(Transform parent, List<GameObject> trackList, string label, Sprite icon, Color bgCol, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("Pill", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = 52f; le.preferredHeight = 52f;
            go.GetComponent<Image>().color = bgCol;
            go.GetComponent<Button>().onClick.AddListener(onClick);

            float textLeft = 0.04f;
            if (icon != null)
            {
                var ic = new GameObject("Ic", typeof(RectTransform), typeof(Image));
                ic.transform.SetParent(go.transform, false);
                var irt = ic.GetComponent<RectTransform>();
                irt.anchorMin = new Vector2(0.03f, 0.12f); irt.anchorMax = new Vector2(0.18f, 0.88f);
                irt.offsetMin = Vector2.zero; irt.offsetMax = Vector2.zero;
                var img = ic.GetComponent<Image>(); img.sprite = icon; img.preserveAspect = true; img.raycastTarget = false;
                textLeft = 0.21f;
            }

            var txtGo = new GameObject("Txt", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            var trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(textLeft, 0.04f); trt.anchorMax = new Vector2(0.97f, 0.96f);
            trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
            var t = txtGo.GetComponent<Text>();
            t.font = uiFont != null ? uiFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.text = label;
            t.fontSize = 15;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleLeft;
            t.color = Color.white;
            t.supportRichText = true;
            t.raycastTarget = false;

            trackList.Add(go);
        }

        private static void ClearList(List<GameObject> list)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] != null) Destroy(list[i]);
            list.Clear();
        }
    }
}
