using System;
using UnityEngine;

namespace CubicTycoon
{
    [Serializable]
    public class NetworkChannelBinding
    {
        public string networkId = "";
        public string subNetworkId = "";
        public string channelId = "";
        public NetworkTransferMode mode = NetworkTransferMode.Disabled;
        public bool filterEnabled = false;
        public ResourceType filterResource = ResourceType.Copper;
        public string fluidFilter = "Eau";
        public int priority = 5; // 1 (lowest) .. 10 (highest)
    }

    [Serializable]
    public class NetworkNodeSaveData
    {
        public NetworkChannelBinding itemBinding = new NetworkChannelBinding();
        public NetworkChannelBinding energyBinding = new NetworkChannelBinding();
        public NetworkChannelBinding fluidBinding = new NetworkChannelBinding();
    }

    /// <summary>
    /// Universal Logistics Network attachment automatically present on EVERY existing and future machine,
    /// generator, storage chest, and Flux module!
    /// Provides independent Items / Energy / Fluids channel bindings (Network > Sub-Network > Channel),
    /// Input / Output / Bidirectional / Disabled modes, Resource/Fluid filtering, and Priority (1-10).
    /// </summary>
    public class NetworkNodeComponent : MonoBehaviour
    {
        [Header("Machine Identity")]
        public string customDisplayName = "";
        public bool scanAdjacentBlock = false;     // True for Flux_Plug / Flux_Point relays
        public bool isGlobalEnergyBattery = false; // True for Flux_Controller (+100,000 FE)

        [Header("3-Domain Bindings (Items / Energy / Fluids)")]
        public NetworkChannelBinding itemBinding = new NetworkChannelBinding();
        public NetworkChannelBinding energyBinding = new NetworkChannelBinding();
        public NetworkChannelBinding fluidBinding = new NetworkChannelBinding();

        public IEnergyContainer LinkedEnergy { get; private set; }
        public IItemContainer LinkedItem { get; private set; }
        public IFluidContainer LinkedFluid { get; private set; }
        public string LinkedBlockLabel { get; private set; } = "";
        public bool IsGlobalEnergyBattery => isGlobalEnergyBattery;

        public event Action OnBindingChanged;

        private readonly Collider[] _scanBuf = new Collider[24];
        private FluxNode _fluxVisual;

        public static NetworkNodeComponent EnsureOn(GameObject go, string label = null)
        {
            var comp = go.GetComponent<NetworkNodeComponent>();
            if (comp == null) comp = go.AddComponent<NetworkNodeComponent>();
            if (!string.IsNullOrEmpty(label) && string.IsNullOrEmpty(comp.customDisplayName))
                comp.customDisplayName = label;
            return comp;
        }

        private void Awake()
        {
            _fluxVisual = GetComponent<FluxNode>();
            DismantleableBuilding.EnsureOn(gameObject);
            EnsureValidDefaultBindings();
            RefreshContainerLinks();
        }

        private void OnEnable()
        {
            EnsureValidDefaultBindings();
            RefreshContainerLinks();
            LogisticsNetworkManager.EnsureInstance().RegisterNode(this);
        }

        private void OnDisable()
        {
            if (LogisticsNetworkManager.Instance != null)
                LogisticsNetworkManager.Instance.UnregisterNode(this);
        }

        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrEmpty(customDisplayName)) return customDisplayName;
                if (GetComponent<PowerGenerator>() is PowerGenerator pg) return PowerGenerator.GetDisplayName(pg.generatorKind);
                if (GetComponent<ElectricFurnace>() != null) return "Four à Énergie";
                if (GetComponent<OreCrusher>() != null) return "Broyeur x2";
                if (GetComponent<AutoSawmill>() != null) return "Scie Forestière";
                if (GetComponent<RoostSingle>() != null) return "Poulailler";
                if (GetComponent<RoostBreeder>() != null) return "Éleveur";
                if (GetComponent<RoostCollector>() != null) return "Collecteur";
                if (GetComponent<StorageChest>() is StorageChest ch) return StorageChest.GetTierDisplayName(ch.CurrentTier);
                if (_fluxVisual != null) return FluxNode.GetKindDisplayName(_fluxVisual.nodeKind);
                return gameObject.name;
            }
        }

        public NetworkChannelBinding GetBinding(LogisticsChannelDomain domain)
        {
            switch (domain)
            {
                case LogisticsChannelDomain.Energy: return energyBinding;
                case LogisticsChannelDomain.Fluids: return fluidBinding;
                default:                            return itemBinding;
            }
        }

        public void EnsureValidDefaultBindings()
        {
            var mgr = LogisticsNetworkManager.EnsureInstance();
            InitBindingDefault(mgr, itemBinding, LogisticsChannelDomain.Items);
            InitBindingDefault(mgr, energyBinding, LogisticsChannelDomain.Energy);
            InitBindingDefault(mgr, fluidBinding, LogisticsChannelDomain.Fluids);

            // Auto-connect ALL generators & electric machines (new AND legacy saves) to the shared factory FE power grid!
            if (!scanAdjacentBlock && energyBinding.mode == NetworkTransferMode.Disabled)
            {
                if (isGlobalEnergyBattery)
                {
                    energyBinding.mode = NetworkTransferMode.Bidirectional;
                }
                else if (GetComponent<PowerGenerator>() != null)
                {
                    energyBinding.mode = NetworkTransferMode.Output;
                }
                else if (GetComponent<IEnergyContainer>() != null)
                {
                    energyBinding.mode = NetworkTransferMode.Input;
                }
            }
        }

        private static void InitBindingDefault(LogisticsNetworkManager mgr, NetworkChannelBinding b, LogisticsChannelDomain domain)
        {
            if (b.priority < 1 || b.priority > 10) b.priority = 5;
            if (string.IsNullOrEmpty(b.fluidFilter)) b.fluidFilter = "Eau";
            if (string.IsNullOrEmpty(b.channelId) || mgr.FindChannel(b.channelId, out _, out _) == null)
            {
                b.channelId = mgr.GetDefaultChannelId(domain, out string nId, out string sId);
                b.networkId = nId;
                b.subNetworkId = sId;
            }
        }

        public void ConfigureBinding(
            LogisticsChannelDomain domain,
            string networkId,
            string subNetworkId,
            string channelId,
            NetworkTransferMode mode,
            bool filterEnabled,
            ResourceType filterResource,
            string fluidFilter,
            int priority)
        {
            var b = GetBinding(domain);
            b.networkId = networkId;
            b.subNetworkId = subNetworkId;
            b.channelId = channelId;
            b.mode = mode;
            b.filterEnabled = filterEnabled;
            b.filterResource = filterResource;
            b.fluidFilter = string.IsNullOrEmpty(fluidFilter) ? "Eau" : fluidFilter;
            b.priority = Mathf.Clamp(priority, 1, 10);

            LogisticsNetworkManager.EnsureInstance().MarkDirty();
            OnTopologyVisualRefresh();
            OnBindingChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
        }

        public void RefreshContainerLinks()
        {
            if (!scanAdjacentBlock)
            {
                LinkedEnergy = GetComponent<IEnergyContainer>();
                LinkedItem   = GetComponent<IItemContainer>();
                LinkedFluid  = GetComponent<IFluidContainer>();
                LinkedBlockLabel = DisplayName;
                return;
            }

            // Flux Plug / Flux Point relay: link to closest adjacent machine/chest within 1.95m
            LinkedEnergy = null;
            LinkedItem = null;
            LinkedFluid = null;
            LinkedBlockLabel = "Aucun bloc adjacent";

            Vector3 origin = transform.position + Vector3.up * 0.30f;
            int hits = Physics.OverlapSphereNonAlloc(origin, 1.95f, _scanBuf, ~0, QueryTriggerInteraction.Ignore);

            float bestDistSq = float.MaxValue;
            Component bestComp = null;

            for (int i = 0; i < hits; i++)
            {
                var c = _scanBuf[i];
                if (c == null || c.transform.IsChildOf(transform)) continue;
                if (c.GetComponentInParent<FluxNode>() != null) continue;

                var e = c.GetComponentInParent<IEnergyContainer>();
                var it = c.GetComponentInParent<IItemContainer>();
                var fl = c.GetComponentInParent<IFluidContainer>();
                if (e == null && it == null && fl == null) continue;

                Component comp = (e as Component) ?? (it as Component) ?? (fl as Component);
                float dSq = (comp.transform.position - transform.position).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestComp = comp;
                    LinkedEnergy = e;
                    LinkedItem = it;
                    LinkedFluid = fl;
                }
            }

            if (bestComp != null)
            {
                var otherNode = bestComp.GetComponent<NetworkNodeComponent>();
                LinkedBlockLabel = otherNode != null ? otherNode.DisplayName : bestComp.gameObject.name;
            }
        }

        public void OnTopologyVisualRefresh()
        {
            if (_fluxVisual != null)
                _fluxVisual.ApplyActiveNetworkTint(this);
        }

        public NetworkNodeSaveData ExportSaveData()
        {
            return new NetworkNodeSaveData
            {
                itemBinding = CloneBinding(itemBinding),
                energyBinding = CloneBinding(energyBinding),
                fluidBinding = CloneBinding(fluidBinding)
            };
        }

        public void ImportSaveData(NetworkNodeSaveData data)
        {
            if (data == null) return;
            if (data.itemBinding != null)   itemBinding   = CloneBinding(data.itemBinding);
            if (data.energyBinding != null) energyBinding = CloneBinding(data.energyBinding);
            if (data.fluidBinding != null)  fluidBinding  = CloneBinding(data.fluidBinding);
            EnsureValidDefaultBindings();
            RefreshContainerLinks();
            LogisticsNetworkManager.EnsureInstance().MarkDirty();
            OnTopologyVisualRefresh();
            OnBindingChanged?.Invoke();
        }

        private static NetworkChannelBinding CloneBinding(NetworkChannelBinding s)
        {
            return new NetworkChannelBinding
            {
                networkId = s.networkId,
                subNetworkId = s.subNetworkId,
                channelId = s.channelId,
                mode = s.mode,
                filterEnabled = s.filterEnabled,
                filterResource = s.filterResource,
                fluidFilter = s.fluidFilter,
                priority = Mathf.Clamp(s.priority, 1, 10)
            };
        }
    }
}
