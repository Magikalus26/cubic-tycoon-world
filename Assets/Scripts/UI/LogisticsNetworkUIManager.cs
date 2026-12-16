using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Mobile-ergonomic & Desktop Unified Wireless Logistics Network Manager UI:
    /// - Accessible globally via HUD "RÉSEAU" button, Keyboard N, or Keyboard R (outside placement mode)
    /// - Accessible directly from EVERY machine & chest window via its top-right "RÉSEAU" button
    /// - 3 Dedicated Tabs: ITEMS | ÉNERGIE | FLUIDES
    /// - Unlimited scrollable hierarchy: Networks (+ / Rename / Color / Delete) -> Sub-Networks (+ / Rename / Delete) -> Channels (+ / Delete)
    /// - Per-machine binding: Disabled / Input / Output / Bidirectional, Priority 1-10, optional Resource/Fluid Filter!
    /// </summary>
    public class LogisticsNetworkUIManager : MonoBehaviour
    {
        [Header("Core References")]
        public BuildPlacementController placementController;
        public Font uiFont;

        [Header("HUD Quick-Access Button")]
        public Button openGlobalNetworkButton;

        [Header("Main Overlay Window")]
        public GameObject panelRoot;
        public Button closeButton;
        public Text headerTitleText;

        [Header("3 Domain Tabs (0:ITEMS, 1:ÉNERGIE, 2:FLUIDES)")]
        public Button[] domainTabButtons;
        public Image[] domainTabBackgrounds;

        [Header("Left Column — Scrollable Unlimited Hierarchy Lists")]
        public Transform networksListContent;
        public Button addNetworkBtn;
        public Button colorNetworkBtn;
        public Button deleteNetworkBtn;
        public InputField renameInputField;
        public Button applyRenameNetworkBtn;

        public Transform subNetworksListContent;
        public Button addSubNetworkBtn;
        public Button applyRenameSubBtn;
        public Button deleteSubNetworkBtn;

        public Transform channelsListContent;
        public Button addChannelBtn;
        public Button deleteChannelBtn;

        [Header("Right Column — Machine Connection & Settings")]
        public Text selectedMachineTitleText;
        public Button prevMachineBtn;
        public Button nextMachineBtn;
        public Text activeBindingSummaryText;
        public Button bindToSelectedChannelBtn;

        [Header("4 Connection Mode Buttons (0:Disabled, 1:Input, 2:Output, 3:Bidirectional)")]
        public Button[] modeButtons;
        public Image[] modeButtonImages;

        [Header("Priority (1..10)")]
        public Button priorityMinusBtn;
        public Button priorityPlusBtn;
        public Text priorityValueText;

        [Header("Optional Item / Fluid Filter")]
        public GameObject filterSectionRoot;
        public Button filterToggleBtn;
        public Text filterStatusText;
        public Button filterPrevBtn;
        public Button filterNextBtn;

        [Header("Global Energy Battery Readout (Energy Tab)")]
        public GameObject energyBarRoot;
        public Image energyBarFill;
        public Text energyBarText;

        public bool IsNetworkUIOpen => panelRoot != null && panelRoot.activeSelf;
        public LogisticsChannelDomain ActiveDomain { get; private set; } = LogisticsChannelDomain.Items;
        public NetworkNodeComponent ActiveMachine { get; private set; }

        public string SelectedNetworkId { get; private set; }
        public string SelectedSubNetworkId { get; private set; }
        public string SelectedChannelId { get; private set; }

        private readonly List<GameObject> _spawnedListItems = new List<GameObject>(64);

        private static readonly Color TabActiveCol  = new Color(0.14f, 0.78f, 0.96f, 1.0f);
        private static readonly Color TabIdleCol    = new Color(0.14f, 0.20f, 0.32f, 0.95f);
        private static readonly Color ModeActiveCol = new Color(0.18f, 0.76f, 0.36f, 1.0f);
        private static readonly Color ModeIdleCol   = new Color(0.18f, 0.24f, 0.36f, 0.94f);
        private static readonly Color RowSelCol     = new Color(0.24f, 0.44f, 0.68f, 1.0f);
        private static readonly Color RowIdleCol    = new Color(0.12f, 0.17f, 0.27f, 0.95f);

        private void Awake()
        {
            if (placementController == null) placementController = FindAnyObjectByType<BuildPlacementController>();
            if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void Start()
        {
            // HUD RÉSEAU button permanently removed (Wi-Fi logistics reserved exclusively for end-game WifiRemote!)
            if (openGlobalNetworkButton != null) openGlobalNetworkButton.gameObject.SetActive(false);
            if (closeButton != null) closeButton.onClick.AddListener(ClosePanel);

            if (domainTabButtons != null)
            {
                for (int i = 0; i < domainTabButtons.Length; i++)
                {
                    int idx = i;
                    if (domainTabButtons[i] != null)
                        domainTabButtons[i].onClick.AddListener(() => SelectDomain((LogisticsChannelDomain)idx));
                }
            }

            if (addNetworkBtn != null) addNetworkBtn.onClick.AddListener(OnAddNetwork);
            if (colorNetworkBtn != null) colorNetworkBtn.onClick.AddListener(OnCycleNetworkColor);
            if (deleteNetworkBtn != null) deleteNetworkBtn.onClick.AddListener(OnDeleteNetwork);
            if (applyRenameNetworkBtn != null) applyRenameNetworkBtn.onClick.AddListener(OnRenameSelectedNetwork);

            if (addSubNetworkBtn != null) addSubNetworkBtn.onClick.AddListener(OnAddSubNetwork);
            if (applyRenameSubBtn != null) applyRenameSubBtn.onClick.AddListener(OnRenameSelectedSubNetwork);
            if (deleteSubNetworkBtn != null) deleteSubNetworkBtn.onClick.AddListener(OnDeleteSubNetwork);

            if (addChannelBtn != null) addChannelBtn.onClick.AddListener(OnAddChannel);
            if (deleteChannelBtn != null) deleteChannelBtn.onClick.AddListener(OnDeleteChannel);

            if (prevMachineBtn != null) prevMachineBtn.onClick.AddListener(() => CycleSelectedMachine(-1));
            if (nextMachineBtn != null) nextMachineBtn.onClick.AddListener(() => CycleSelectedMachine(1));
            if (bindToSelectedChannelBtn != null) bindToSelectedChannelBtn.onClick.AddListener(BindActiveMachineToSelectedChannel);

            if (modeButtons != null)
            {
                for (int i = 0; i < modeButtons.Length; i++)
                {
                    int m = i;
                    if (modeButtons[i] != null)
                        modeButtons[i].onClick.AddListener(() => SetActiveMachineMode((NetworkTransferMode)m));
                }
            }

            if (priorityMinusBtn != null) priorityMinusBtn.onClick.AddListener(() => AdjustPriority(-1));
            if (priorityPlusBtn != null) priorityPlusBtn.onClick.AddListener(() => AdjustPriority(1));

            if (filterToggleBtn != null) filterToggleBtn.onClick.AddListener(ToggleFilter);
            if (filterPrevBtn != null) filterPrevBtn.onClick.AddListener(() => CycleFilter(-1));
            if (filterNextBtn != null) filterNextBtn.onClick.AddListener(() => CycleFilter(1));

            if (panelRoot != null) panelRoot.SetActive(false);
        }

        private void Update()
        {
            if (MainMenuController.IsBlockingGameplay) return;

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                bool typingInField = renameInputField != null && renameInputField.isFocused;
                if (!typingInField)
                {
                    bool placing = placementController != null && placementController.IsPlacing;
                    if (kb.nKey.wasPressedThisFrame || (!placing && kb.rKey.wasPressedThisFrame))
                    {
                        ToggleGlobalManager();
                        return;
                    }
                    if (IsNetworkUIOpen && kb.escapeKey.wasPressedThisFrame)
                    {
                        ClosePanel();
                        return;
                    }
                }
            }

            if (IsNetworkUIOpen && ActiveDomain == LogisticsChannelDomain.Energy)
            {
                RefreshEnergyBar();
            }
        }

        public void ToggleGlobalManager()
        {
            if (IsNetworkUIOpen) ClosePanel();
            else OpenGlobalManager();
        }

        public void OpenGlobalManager()
        {
            var mgr = LogisticsNetworkManager.EnsureInstance();
            NetworkNodeComponent first = mgr.RegisteredNodes.Count > 0 ? mgr.RegisteredNodes[0] : null;
            OpenForMachine(first, isGlobalEntry: true);
        }

        public void OpenForMachine(NetworkNodeComponent machine, bool isGlobalEntry = false)
        {
            if (panelRoot == null) return;
            var mgr = LogisticsNetworkManager.EnsureInstance();
            mgr.EnsureDefaultHierarchy();

            SkillTreeManager.CloseAllMenusExcept(this);
            ActiveMachine = machine;

            if (ActiveMachine != null)
            {
                ActiveMachine.EnsureValidDefaultBindings();
                ActiveMachine.RefreshContainerLinks();
                // Choose smart default domain tab for this machine if opened directly
                if (!isGlobalEntry)
                {
                    if (ActiveMachine.GetComponent<PowerGenerator>() != null || ActiveMachine.IsGlobalEnergyBattery)
                        ActiveDomain = LogisticsChannelDomain.Energy;
                    else if (ActiveMachine.LinkedFluid != null && ActiveMachine.LinkedItem == null)
                        ActiveDomain = LogisticsChannelDomain.Fluids;
                    else
                        ActiveDomain = LogisticsChannelDomain.Items;
                }
                SyncSelectionFromActiveMachine();
            }
            else
            {
                EnsureValidSelection();
            }

            panelRoot.SetActive(true);
            RefreshAllUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void ClosePanel()
        {
            if (panelRoot == null || !panelRoot.activeSelf) return;
            panelRoot.SetActive(false);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void SelectDomain(LogisticsChannelDomain domain)
        {
            ActiveDomain = domain;
            if (ActiveMachine != null) SyncSelectionFromActiveMachine();
            else EnsureValidSelection();
            RefreshAllUI();
        }

        private void SyncSelectionFromActiveMachine()
        {
            var mgr = LogisticsNetworkManager.EnsureInstance();
            if (ActiveMachine != null)
            {
                var b = ActiveMachine.GetBinding(ActiveDomain);
                if (!string.IsNullOrEmpty(b.channelId) && mgr.FindChannel(b.channelId, out var net, out var sub) != null)
                {
                    SelectedNetworkId = net.id;
                    SelectedSubNetworkId = sub.id;
                    SelectedChannelId = b.channelId;
                    return;
                }
            }
            EnsureValidSelection();
        }

        private void EnsureValidSelection()
        {
            var mgr = LogisticsNetworkManager.EnsureInstance();
            mgr.EnsureDefaultHierarchy();

            var net = mgr.FindNetwork(SelectedNetworkId) ?? mgr.Networks[0];
            SelectedNetworkId = net.id;

            var sub = mgr.FindSubNetwork(SelectedNetworkId, SelectedSubNetworkId) ?? (net.subNetworks.Count > 0 ? net.subNetworks[0] : mgr.CreateSubNetwork(net.id));
            SelectedSubNetworkId = sub.id;

            LogisticsChannelData match = null;
            for (int i = 0; i < sub.channels.Count; i++)
            {
                if (sub.channels[i].domain == ActiveDomain && sub.channels[i].id == SelectedChannelId)
                { match = sub.channels[i]; break; }
            }
            if (match == null)
            {
                for (int i = 0; i < sub.channels.Count; i++)
                    if (sub.channels[i].domain == ActiveDomain) { match = sub.channels[i]; break; }
            }
            if (match == null) match = mgr.CreateChannel(SelectedNetworkId, SelectedSubNetworkId, ActiveDomain);
            SelectedChannelId = match.id;
        }

        // ==========================================================
        // HIERARCHY CRUD ACTIONS
        // ==========================================================
        public void OnAddNetwork()
        {
            var mgr = LogisticsNetworkManager.EnsureInstance();
            string custom = renameInputField != null ? renameInputField.text : "";
            var created = mgr.CreateNetwork(string.IsNullOrWhiteSpace(custom) ? null : custom);
            if (renameInputField != null) renameInputField.text = "";
            SelectedNetworkId = created.id;
            SelectedSubNetworkId = created.subNetworks[0].id;
            EnsureValidSelection();
            RefreshAllUI();
        }

        public void OnRenameSelectedNetwork()
        {
            if (renameInputField == null || string.IsNullOrWhiteSpace(renameInputField.text)) return;
            LogisticsNetworkManager.EnsureInstance().RenameNetwork(SelectedNetworkId, renameInputField.text);
            renameInputField.text = "";
            RefreshAllUI();
        }

        public void OnCycleNetworkColor()
        {
            LogisticsNetworkManager.EnsureInstance().CycleNetworkColor(SelectedNetworkId);
            RefreshAllUI();
        }

        public void OnDeleteNetwork()
        {
            if (LogisticsNetworkManager.EnsureInstance().DeleteNetwork(SelectedNetworkId))
            {
                EnsureValidSelection();
                RefreshAllUI();
            }
        }

        public void OnAddSubNetwork()
        {
            var mgr = LogisticsNetworkManager.EnsureInstance();
            string custom = renameInputField != null ? renameInputField.text : "";
            var created = mgr.CreateSubNetwork(SelectedNetworkId, string.IsNullOrWhiteSpace(custom) ? null : custom);
            if (renameInputField != null) renameInputField.text = "";
            if (created != null)
            {
                SelectedSubNetworkId = created.id;
                EnsureValidSelection();
                RefreshAllUI();
            }
        }

        public void OnRenameSelectedSubNetwork()
        {
            if (renameInputField == null || string.IsNullOrWhiteSpace(renameInputField.text)) return;
            LogisticsNetworkManager.EnsureInstance().RenameSubNetwork(SelectedNetworkId, SelectedSubNetworkId, renameInputField.text);
            renameInputField.text = "";
            RefreshAllUI();
        }

        public void OnDeleteSubNetwork()
        {
            if (LogisticsNetworkManager.EnsureInstance().DeleteSubNetwork(SelectedNetworkId, SelectedSubNetworkId))
            {
                EnsureValidSelection();
                RefreshAllUI();
            }
        }

        public void OnAddChannel()
        {
            var mgr = LogisticsNetworkManager.EnsureInstance();
            string custom = renameInputField != null ? renameInputField.text : "";
            var created = mgr.CreateChannel(SelectedNetworkId, SelectedSubNetworkId, ActiveDomain, string.IsNullOrWhiteSpace(custom) ? null : custom);
            if (renameInputField != null) renameInputField.text = "";
            if (created != null)
            {
                SelectedChannelId = created.id;
                RefreshAllUI();
            }
        }

        public void OnDeleteChannel()
        {
            if (LogisticsNetworkManager.EnsureInstance().DeleteChannel(SelectedNetworkId, SelectedSubNetworkId, SelectedChannelId))
            {
                EnsureValidSelection();
                RefreshAllUI();
            }
        }

        // ==========================================================
        // MACHINE CONNECTION & FILTER ACTIONS
        // ==========================================================
        public void CycleSelectedMachine(int delta)
        {
            var nodes = LogisticsNetworkManager.EnsureInstance().RegisteredNodes;
            if (nodes.Count == 0) { ActiveMachine = null; RefreshAllUI(); return; }
            int idx = -1;
            for (int i = 0; i < nodes.Count; i++) if (nodes[i] == ActiveMachine) { idx = i; break; }
            idx = idx < 0 ? 0 : (idx + delta + nodes.Count) % nodes.Count;
            ActiveMachine = nodes[idx];
            SyncSelectionFromActiveMachine();
            RefreshAllUI();
        }

        public void BindActiveMachineToSelectedChannel()
        {
            if (ActiveMachine == null) return;
            EnsureValidSelection();
            var b = ActiveMachine.GetBinding(ActiveDomain);
            NetworkTransferMode nextMode = b.mode == NetworkTransferMode.Disabled ? NetworkTransferMode.Input : b.mode;
            ActiveMachine.ConfigureBinding(ActiveDomain, SelectedNetworkId, SelectedSubNetworkId, SelectedChannelId, nextMode, b.filterEnabled, b.filterResource, b.fluidFilter, b.priority);
            RefreshAllUI();
        }

        public void SetActiveMachineMode(NetworkTransferMode mode)
        {
            if (ActiveMachine == null) return;
            EnsureValidSelection();
            var b = ActiveMachine.GetBinding(ActiveDomain);
            ActiveMachine.ConfigureBinding(ActiveDomain, SelectedNetworkId, SelectedSubNetworkId, SelectedChannelId, mode, b.filterEnabled, b.filterResource, b.fluidFilter, b.priority);
            RefreshAllUI();
        }

        public void AdjustPriority(int delta)
        {
            if (ActiveMachine == null) return;
            var b = ActiveMachine.GetBinding(ActiveDomain);
            int p = Mathf.Clamp(b.priority + delta, 1, 10);
            ActiveMachine.ConfigureBinding(ActiveDomain, b.networkId, b.subNetworkId, b.channelId, b.mode, b.filterEnabled, b.filterResource, b.fluidFilter, p);
            RefreshAllUI();
        }

        public void ToggleFilter()
        {
            if (ActiveMachine == null) return;
            var b = ActiveMachine.GetBinding(ActiveDomain);
            ActiveMachine.ConfigureBinding(ActiveDomain, b.networkId, b.subNetworkId, b.channelId, b.mode, !b.filterEnabled, b.filterResource, b.fluidFilter, b.priority);
            RefreshAllUI();
        }

        public void CycleFilter(int delta)
        {
            if (ActiveMachine == null) return;
            var b = ActiveMachine.GetBinding(ActiveDomain);
            if (ActiveDomain == LogisticsChannelDomain.Fluids)
            {
                var fluids = LogisticsNetworkManager.AllFluidTypes;
                int idx = System.Array.IndexOf(fluids, b.fluidFilter);
                if (idx < 0) idx = 0;
                idx = (idx + delta + fluids.Length) % fluids.Length;
                ActiveMachine.ConfigureBinding(ActiveDomain, b.networkId, b.subNetworkId, b.channelId, b.mode, true, b.filterResource, fluids[idx], b.priority);
            }
            else
            {
                var resArr = MachineUIManager.AllFilterableResources;
                int idx = System.Array.IndexOf(resArr, b.filterResource);
                if (idx < 0) idx = 0;
                idx = (idx + delta + resArr.Length) % resArr.Length;
                ActiveMachine.ConfigureBinding(ActiveDomain, b.networkId, b.subNetworkId, b.channelId, b.mode, true, resArr[idx], b.fluidFilter, b.priority);
            }
            RefreshAllUI();
        }

        // ==========================================================
        // UI REFRESH
        // ==========================================================
        public void RefreshAllUI()
        {
            EnsureValidSelection();
            var mgr = LogisticsNetworkManager.EnsureInstance();

            if (headerTitleText != null)
            {
                headerTitleText.text = ActiveMachine != null
                    ? $"RÉSEAU LOGISTIQUE — {ActiveMachine.DisplayName.ToUpper()}"
                    : "GESTIONNAIRE GLOBAL DES RÉSEAUX (ILLIMITÉ)";
            }

            if (domainTabBackgrounds != null)
            {
                for (int i = 0; i < domainTabBackgrounds.Length; i++)
                    if (domainTabBackgrounds[i] != null)
                        domainTabBackgrounds[i].color = i == (int)ActiveDomain ? TabActiveCol : TabIdleCol;
            }

            RebuildHierarchyLists(mgr);
            RefreshMachineInspector(mgr);
            RefreshEnergyBar();
        }

        private void RebuildHierarchyLists(LogisticsNetworkManager mgr)
        {
            for (int i = 0; i < _spawnedListItems.Count; i++)
                if (_spawnedListItems[i] != null) Destroy(_spawnedListItems[i]);
            _spawnedListItems.Clear();

            // 1. Networks list
            if (networksListContent != null)
            {
                for (int i = 0; i < mgr.Networks.Count; i++)
                {
                    var net = mgr.Networks[i];
                    string id = net.id;
                    bool sel = id == SelectedNetworkId;
                    Color dotCol = LogisticsNetworkManager.GetPaletteColor(net.colorIndex);
                    CreateListRow(networksListContent, $"{net.name} ({net.subNetworks.Count})", sel, dotCol, () =>
                    {
                        SelectedNetworkId = id;
                        SelectedSubNetworkId = "";
                        SelectedChannelId = "";
                        EnsureValidSelection();
                        RefreshAllUI();
                    });
                }
            }

            // 2. Sub-Networks list
            var curNet = mgr.FindNetwork(SelectedNetworkId);
            if (subNetworksListContent != null && curNet != null)
            {
                Color netCol = LogisticsNetworkManager.GetPaletteColor(curNet.colorIndex);
                for (int i = 0; i < curNet.subNetworks.Count; i++)
                {
                    var sub = curNet.subNetworks[i];
                    string sId = sub.id;
                    bool sel = sId == SelectedSubNetworkId;
                    CreateListRow(subNetworksListContent, sub.name, sel, netCol, () =>
                    {
                        SelectedSubNetworkId = sId;
                        SelectedChannelId = "";
                        EnsureValidSelection();
                        RefreshAllUI();
                    });
                }
            }

            // 3. Channels list (filtered by active domain: Items / Energy / Fluids)
            var curSub = mgr.FindSubNetwork(SelectedNetworkId, SelectedSubNetworkId);
            if (channelsListContent != null && curSub != null)
            {
                Color netCol = curNet != null ? LogisticsNetworkManager.GetPaletteColor(curNet.colorIndex) : Color.cyan;
                for (int i = 0; i < curSub.channels.Count; i++)
                {
                    var ch = curSub.channels[i];
                    if (ch.domain != ActiveDomain) continue;
                    string cId = ch.id;
                    bool sel = cId == SelectedChannelId;
                    mgr.GetChannelEndpointCounts(cId, out int outs, out int ins);
                    CreateListRow(channelsListContent, $"{ch.name}  ({outs}↑ / {ins}↓)", sel, netCol, () =>
                    {
                        SelectedChannelId = cId;
                        if (ActiveMachine != null)
                        {
                            var b = ActiveMachine.GetBinding(ActiveDomain);
                            if (b.mode != NetworkTransferMode.Disabled)
                                ActiveMachine.ConfigureBinding(ActiveDomain, SelectedNetworkId, SelectedSubNetworkId, SelectedChannelId, b.mode, b.filterEnabled, b.filterResource, b.fluidFilter, b.priority);
                        }
                        RefreshAllUI();
                    });
                }
            }
        }

        private void RefreshMachineInspector(LogisticsNetworkManager mgr)
        {
            int count = mgr.RegisteredNodes.Count;
            if (selectedMachineTitleText != null)
            {
                if (ActiveMachine != null)
                {
                    string extra = ActiveMachine.scanAdjacentBlock ? $" ({ActiveMachine.LinkedBlockLabel})" : "";
                    selectedMachineTitleText.text = $"{ActiveMachine.DisplayName}{extra}  [{count} machines]";
                }
                else
                {
                    selectedMachineTitleText.text = count == 0
                        ? "Aucune machine posée (Construisez via BUILD)"
                        : $"Sélectionnez une machine ({count})";
                }
            }

            bool hasMachine = ActiveMachine != null;
            var b = hasMachine ? ActiveMachine.GetBinding(ActiveDomain) : null;

            if (activeBindingSummaryText != null)
            {
                if (!hasMachine) activeBindingSummaryText.text = "Posez une machine ou un coffre pour le connecter à un canal.";
                else if (b.mode == NetworkTransferMode.Disabled) activeBindingSummaryText.text = "Statut : HORS RÉSEAU — Choisissez Entrée / Sortie ci-dessous.";
                else activeBindingSummaryText.text = $"Connecté : {mgr.GetChannelFullPath(b.channelId)}";
            }

            if (modeButtons != null && modeButtonImages != null)
            {
                for (int i = 0; i < modeButtons.Length; i++)
                {
                    if (modeButtons[i] != null) modeButtons[i].interactable = hasMachine;
                    if (i < modeButtonImages.Length && modeButtonImages[i] != null)
                        modeButtonImages[i].color = (hasMachine && (int)b.mode == i) ? ModeActiveCol : ModeIdleCol;
                }
            }

            if (bindToSelectedChannelBtn != null) bindToSelectedChannelBtn.interactable = hasMachine;
            if (priorityMinusBtn != null) priorityMinusBtn.interactable = hasMachine;
            if (priorityPlusBtn != null) priorityPlusBtn.interactable = hasMachine;
            if (priorityValueText != null) priorityValueText.text = hasMachine ? $"PRIORITÉ : {b.priority} / 10" : "PRIORITÉ : -";

            bool showFilter = ActiveDomain != LogisticsChannelDomain.Energy;
            if (filterSectionRoot != null) filterSectionRoot.SetActive(showFilter);
            if (showFilter && filterStatusText != null)
            {
                if (!hasMachine) filterStatusText.text = "FILTRE : -";
                else if (!b.filterEnabled) filterStatusText.text = "FILTRE : TOUT TRANSPORTER";
                else filterStatusText.text = ActiveDomain == LogisticsChannelDomain.Fluids
                    ? $"FILTRE FLUIDE : {b.fluidFilter.ToUpper()}"
                    : $"FILTRE ITEM : {ResourceNode.GetMaterialDisplayName(b.filterResource).ToUpper()}";
            }
            if (filterToggleBtn != null) filterToggleBtn.interactable = hasMachine;
            if (filterPrevBtn != null) filterPrevBtn.interactable = hasMachine;
            if (filterNextBtn != null) filterNextBtn.interactable = hasMachine;
        }

        private void RefreshEnergyBar()
        {
            bool showEnergy = ActiveDomain == LogisticsChannelDomain.Energy;
            if (energyBarRoot != null) energyBarRoot.SetActive(showEnergy);
            if (!showEnergy) return;

            LogisticsNetworkManager.EnsureInstance().GetTotalBatteryEnergy(out float stored, out float cap);
            if (energyBarFill != null) energyBarFill.fillAmount = cap > 0f ? Mathf.Clamp01(stored / cap) : 0f;
            if (energyBarText != null)
                energyBarText.text = cap > 0f
                    ? $"BATTERIES RÉSEAU (FLUX CONTROLLERS) : {Mathf.RoundToInt(stored):N0} / {Mathf.RoundToInt(cap):N0} FE"
                    : "BATTERIES : 0 FE (Posez un Flux Controller sur un canal Énergie pour +100 000 FE)";
        }

        private void CreateListRow(Transform parent, string label, bool selected, Color accentCol, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("ListRow", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = 46f;
            le.preferredHeight = 46f;

            var bg = go.GetComponent<Image>();
            bg.color = selected ? RowSelCol : RowIdleCol;

            var btn = go.GetComponent<Button>();
            btn.onClick.AddListener(onClick);

            var stripe = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            stripe.transform.SetParent(go.transform, false);
            var srt = stripe.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0f, 0.12f);
            srt.anchorMax = new Vector2(0.035f, 0.88f);
            srt.offsetMin = Vector2.zero;
            srt.offsetMax = Vector2.zero;
            stripe.GetComponent<Image>().color = accentCol;
            stripe.GetComponent<Image>().raycastTarget = false;

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            var trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0.06f, 0f);
            trt.anchorMax = new Vector2(0.97f, 1f);
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            var t = txtGo.GetComponent<Text>();
            t.font = uiFont != null ? uiFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.text = label;
            t.fontSize = 15;
            t.fontStyle = selected ? FontStyle.Bold : FontStyle.Normal;
            t.alignment = TextAnchor.MiddleLeft;
            t.color = Color.white;
            t.raycastTarget = false;

            _spawnedListItems.Add(go);
        }
    }
}
