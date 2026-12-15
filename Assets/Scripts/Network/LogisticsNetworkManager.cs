using System;
using System.Collections.Generic;
using UnityEngine;

namespace CubicTycoon
{
    [Serializable]
    public class LogisticsChannelData
    {
        public string id;
        public string name;
        public LogisticsChannelDomain domain;
    }

    [Serializable]
    public class LogisticsSubNetworkData
    {
        public string id;
        public string name;
        public List<LogisticsChannelData> channels = new List<LogisticsChannelData>();
    }

    [Serializable]
    public class LogisticsNetworkData
    {
        public string id;
        public string name;
        public int colorIndex;
        public List<LogisticsSubNetworkData> subNetworks = new List<LogisticsSubNetworkData>();
    }

    [Serializable]
    public class LogisticsHierarchySaveData
    {
        public int nextIdCounter = 100;
        public List<LogisticsNetworkData> networks = new List<LogisticsNetworkData>();
    }

    /// <summary>
    /// Unlimited Hierarchical Wireless Logistics Engine (Network -> Sub-Network -> Channels across Items / Energy / Fluids):
    /// - Runs strictly at 5 ticks/sec on FactoryTickManager (zero physics, zero flying GameObjects, 60 FPS iPhone 16e).
    /// - Pure O(1) dictionary-indexed routing by channelId with priority sorting (10 -> 1) and zero per-tick allocations.
    /// - Supports unlimited Networks, unlimited Sub-Networks, and unlimited Channels per domain!
    /// </summary>
    public class LogisticsNetworkManager : MonoBehaviour, IFactoryTickable
    {
        public const float ENERGY_RATE_PER_TICK = 400f;
        public const int ITEM_RATE_PER_TICK = 4;
        public const float FLUID_RATE_PER_TICK = 300f;

        public static readonly Color[] PaletteColors =
        {
            new Color(0.14f, 0.86f, 1.00f, 1f), // Cyan
            new Color(1.00f, 0.54f, 0.12f, 1f), // Orange
            new Color(0.24f, 0.86f, 0.38f, 1f), // Emerald
            new Color(0.98f, 0.80f, 0.16f, 1f), // Gold
            new Color(0.68f, 0.34f, 0.98f, 1f), // Violet
            new Color(1.00f, 0.26f, 0.56f, 1f), // Magenta
            new Color(0.24f, 0.54f, 1.00f, 1f), // Royal Blue
            new Color(0.96f, 0.34f, 0.24f, 1f), // Crimson
        };

        public static readonly string[] AllFluidTypes =
        {
            "Eau",
            "Vapeur",
            "Liquide de Refroidissement",
            "Carburant Nucléaire"
        };

        public static LogisticsNetworkManager Instance { get; private set; }

        /// <summary>
        /// End-game Wi-Fi Remote master switch (default OFF — physical LaserIO nodes handle item transfer).
        /// Toggled exclusively by holding & using the end-game WifiRemote item; persisted by SaveSystem.
        /// </summary>
        public static bool IsWifiRemoteActive { get; private set; } = false;
        public static event Action<bool> OnWifiRemoteStateChanged;

        public static void SetWifiRemoteActive(bool active, bool save = false)
        {
            IsWifiRemoteActive = active;
            OnWifiRemoteStateChanged?.Invoke(active);
            if (save) SaveSystem.RequestImmediateSave();
        }

        public static bool ToggleWifiRemote()
        {
            SetWifiRemoteActive(!IsWifiRemoteActive, save: true);
            return IsWifiRemoteActive;
        }

        public List<LogisticsNetworkData> Networks => _networks;
        public IReadOnlyList<NetworkNodeComponent> RegisteredNodes => _allNodes;
        public int NextIdCounter => _nextIdCounter;

        public event Action OnTopologyChanged;

        private readonly List<LogisticsNetworkData> _networks = new List<LogisticsNetworkData>();
        private readonly List<NetworkNodeComponent> _allNodes = new List<NetworkNodeComponent>(128);

        private class ChannelBucket
        {
            public LogisticsChannelDomain Domain;
            public readonly List<NetworkNodeComponent> Outputs = new List<NetworkNodeComponent>(16);
            public readonly List<NetworkNodeComponent> Inputs = new List<NetworkNodeComponent>(16);
        }

        // O(1) lookup tables rebuilt lazily ONLY when topology or bindings change!
        private readonly Dictionary<string, ChannelBucket> _bucketsByChannelId = new Dictionary<string, ChannelBucket>(64);
        private readonly List<ChannelBucket> _activeBuckets = new List<ChannelBucket>(64);
        private readonly Dictionary<string, Color> _channelColorCache = new Dictionary<string, Color>(64);
        private readonly Dictionary<string, string> _channelFullPathCache = new Dictionary<string, string>(64);

        private bool _indexDirty = true;
        private int _nextIdCounter = 100;

        public static LogisticsNetworkManager EnsureInstance()
        {
            if (Instance == null)
            {
                Instance = FindAnyObjectByType<LogisticsNetworkManager>();
                if (Instance == null)
                {
                    var go = new GameObject("LogisticsNetworkManager");
                    Instance = go.AddComponent<LogisticsNetworkManager>();
                }
            }
            return Instance;
        }

        public static Color GetPaletteColor(int idx)
        {
            if (PaletteColors.Length == 0) return Color.cyan;
            int safe = ((idx % PaletteColors.Length) + PaletteColors.Length) % PaletteColors.Length;
            return PaletteColors[safe];
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            EnsureDefaultHierarchy();
        }

        private void OnEnable()
        {
            FactoryTickManager.Register(this);
        }

        private void OnDisable()
        {
            FactoryTickManager.Unregister(this);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void EnsureDefaultHierarchy()
        {
            if (_networks.Count > 0) return;

            var baseNet = new LogisticsNetworkData
            {
                id = "net_1",
                name = "Base Centrale",
                colorIndex = 0
            };
            var mainSub = new LogisticsSubNetworkData
            {
                id = "sub_1",
                name = "Ligne Principale"
            };
            mainSub.channels.Add(new LogisticsChannelData { id = "ch_item_1",   name = "Items #1",   domain = LogisticsChannelDomain.Items });
            mainSub.channels.Add(new LogisticsChannelData { id = "ch_energy_1", name = "Énergie #1", domain = LogisticsChannelDomain.Energy });
            mainSub.channels.Add(new LogisticsChannelData { id = "ch_fluid_1",  name = "Fluides #1", domain = LogisticsChannelDomain.Fluids });
            baseNet.subNetworks.Add(mainSub);
            _networks.Add(baseNet);
            MarkDirty();
        }

        public void ResetToDefaultHierarchy()
        {
            _networks.Clear();
            _nextIdCounter = 100;
            EnsureDefaultHierarchy();
            MarkDirty();
            OnTopologyChanged?.Invoke();
        }

        private string GenerateId(string prefix)
        {
            _nextIdCounter++;
            return $"{prefix}_{_nextIdCounter}";
        }

        // ==========================================================
        // UNLIMITED CRUD: NETWORKS -> SUB-NETWORKS -> CHANNELS
        // ==========================================================
        public LogisticsNetworkData CreateNetwork(string customName = null, int colorIdx = -1)
        {
            int idx = _networks.Count + 1;
            string name = string.IsNullOrWhiteSpace(customName) ? $"Réseau {idx}" : customName.Trim();
            int cIdx = colorIdx >= 0 ? (colorIdx % PaletteColors.Length) : (_networks.Count % PaletteColors.Length);

            var net = new LogisticsNetworkData
            {
                id = GenerateId("net"),
                name = name,
                colorIndex = cIdx
            };
            _networks.Add(net);
            CreateSubNetwork(net.id, "Sous-Réseau 1", notify: false);
            MarkDirty();
            OnTopologyChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return net;
        }

        public void RenameNetwork(string netId, string newName)
        {
            var net = FindNetwork(netId);
            if (net == null || string.IsNullOrWhiteSpace(newName)) return;
            net.name = newName.Trim();
            MarkDirty();
            OnTopologyChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
        }

        public void CycleNetworkColor(string netId)
        {
            var net = FindNetwork(netId);
            if (net == null) return;
            net.colorIndex = (net.colorIndex + 1) % PaletteColors.Length;
            MarkDirty();
            OnTopologyChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
        }

        public bool DeleteNetwork(string netId)
        {
            if (_networks.Count <= 1) return false; // Always keep at least 1 network
            int idx = _networks.FindIndex(n => n.id == netId);
            if (idx < 0) return false;

            _networks.RemoveAt(idx);
            DetachDeletedReferences();
            MarkDirty();
            OnTopologyChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public LogisticsSubNetworkData CreateSubNetwork(string netId, string customName = null, bool notify = true)
        {
            var net = FindNetwork(netId);
            if (net == null) return null;

            int idx = net.subNetworks.Count + 1;
            string name = string.IsNullOrWhiteSpace(customName) ? $"Sous-Réseau {idx}" : customName.Trim();
            var sub = new LogisticsSubNetworkData
            {
                id = GenerateId("sub"),
                name = name
            };
            sub.channels.Add(new LogisticsChannelData { id = GenerateId("ch"), name = "Items #1",   domain = LogisticsChannelDomain.Items });
            sub.channels.Add(new LogisticsChannelData { id = GenerateId("ch"), name = "Énergie #1", domain = LogisticsChannelDomain.Energy });
            sub.channels.Add(new LogisticsChannelData { id = GenerateId("ch"), name = "Fluides #1", domain = LogisticsChannelDomain.Fluids });
            net.subNetworks.Add(sub);

            if (notify)
            {
                MarkDirty();
                OnTopologyChanged?.Invoke();
                SaveSystem.RequestImmediateSave();
            }
            return sub;
        }

        public void RenameSubNetwork(string netId, string subId, string newName)
        {
            var sub = FindSubNetwork(netId, subId);
            if (sub == null || string.IsNullOrWhiteSpace(newName)) return;
            sub.name = newName.Trim();
            MarkDirty();
            OnTopologyChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
        }

        public bool DeleteSubNetwork(string netId, string subId)
        {
            var net = FindNetwork(netId);
            if (net == null || net.subNetworks.Count <= 1) return false;
            int idx = net.subNetworks.FindIndex(s => s.id == subId);
            if (idx < 0) return false;

            net.subNetworks.RemoveAt(idx);
            DetachDeletedReferences();
            MarkDirty();
            OnTopologyChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public LogisticsChannelData CreateChannel(string netId, string subId, LogisticsChannelDomain domain, string customName = null)
        {
            var sub = FindSubNetwork(netId, subId);
            if (sub == null) return null;

            int countInDomain = 0;
            for (int i = 0; i < sub.channels.Count; i++)
                if (sub.channels[i].domain == domain) countInDomain++;

            string prefix = domain == LogisticsChannelDomain.Items ? "Items"
                : (domain == LogisticsChannelDomain.Energy ? "Énergie" : "Fluides");
            string name = string.IsNullOrWhiteSpace(customName) ? $"{prefix} #{countInDomain + 1}" : customName.Trim();

            var ch = new LogisticsChannelData
            {
                id = GenerateId("ch"),
                name = name,
                domain = domain
            };
            sub.channels.Add(ch);
            MarkDirty();
            OnTopologyChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return ch;
        }

        public bool DeleteChannel(string netId, string subId, string channelId)
        {
            var sub = FindSubNetwork(netId, subId);
            if (sub == null) return false;
            var target = sub.channels.Find(c => c.id == channelId);
            if (target == null) return false;

            int sameDomain = 0;
            for (int i = 0; i < sub.channels.Count; i++)
                if (sub.channels[i].domain == target.domain) sameDomain++;
            if (sameDomain <= 1) return false; // Keep at least 1 channel per domain

            sub.channels.Remove(target);
            DetachDeletedReferences();
            MarkDirty();
            OnTopologyChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public LogisticsNetworkData FindNetwork(string netId)
        {
            for (int i = 0; i < _networks.Count; i++)
                if (_networks[i].id == netId) return _networks[i];
            return null;
        }

        public LogisticsSubNetworkData FindSubNetwork(string netId, string subId)
        {
            var net = FindNetwork(netId);
            if (net == null) return null;
            for (int i = 0; i < net.subNetworks.Count; i++)
                if (net.subNetworks[i].id == subId) return net.subNetworks[i];
            return null;
        }

        public LogisticsChannelData FindChannel(string channelId, out LogisticsNetworkData ownerNet, out LogisticsSubNetworkData ownerSub)
        {
            ownerNet = null;
            ownerSub = null;
            if (string.IsNullOrEmpty(channelId)) return null;

            for (int n = 0; n < _networks.Count; n++)
            {
                var net = _networks[n];
                for (int s = 0; s < net.subNetworks.Count; s++)
                {
                    var sub = net.subNetworks[s];
                    for (int c = 0; c < sub.channels.Count; c++)
                    {
                        if (sub.channels[c].id == channelId)
                        {
                            ownerNet = net;
                            ownerSub = sub;
                            return sub.channels[c];
                        }
                    }
                }
            }
            return null;
        }

        public string GetDefaultChannelId(LogisticsChannelDomain domain, out string netId, out string subId)
        {
            EnsureDefaultHierarchy();
            var net = _networks[0];
            netId = net.id;
            var sub = net.subNetworks[0];
            subId = sub.id;
            for (int i = 0; i < sub.channels.Count; i++)
                if (sub.channels[i].domain == domain) return sub.channels[i].id;
            return CreateChannel(netId, subId, domain).id;
        }

        public Color GetChannelColor(string channelId)
        {
            EnsureIndexBuilt();
            if (!string.IsNullOrEmpty(channelId) && _channelColorCache.TryGetValue(channelId, out Color col))
                return col;
            return PaletteColors[0];
        }

        public string GetChannelFullPath(string channelId)
        {
            EnsureIndexBuilt();
            if (!string.IsNullOrEmpty(channelId) && _channelFullPathCache.TryGetValue(channelId, out string path))
                return path;
            return "Hors réseau";
        }

        public void GetChannelEndpointCounts(string channelId, out int outputs, out int inputs)
        {
            EnsureIndexBuilt();
            outputs = 0;
            inputs = 0;
            if (!string.IsNullOrEmpty(channelId) && _bucketsByChannelId.TryGetValue(channelId, out var bucket))
            {
                outputs = bucket.Outputs.Count;
                inputs = bucket.Inputs.Count;
            }
        }

        public void GetTotalBatteryEnergy(out float storedFe, out float capacityFe)
        {
            storedFe = 0f;
            capacityFe = 0f;
            for (int i = 0; i < _allNodes.Count; i++)
            {
                var n = _allNodes[i];
                if (n != null && n.IsGlobalEnergyBattery && n.LinkedEnergy != null)
                {
                    storedFe += n.LinkedEnergy.EnergyStored;
                    capacityFe += n.LinkedEnergy.EnergyCapacity;
                }
            }
        }

        // ==========================================================
        // NODE REGISTRATION & O(1) INDEXING
        // ==========================================================
        public void RegisterNode(NetworkNodeComponent node)
        {
            if (node == null || _allNodes.Contains(node)) return;
            _allNodes.Add(node);
            MarkDirty();
        }

        public void UnregisterNode(NetworkNodeComponent node)
        {
            if (node == null) return;
            if (_allNodes.Remove(node)) MarkDirty();
        }

        public void MarkDirty()
        {
            _indexDirty = true;
        }

        public static void RefreshAllNodeLinks()
        {
            if (Instance == null) return;
            for (int i = 0; i < Instance._allNodes.Count; i++)
            {
                if (Instance._allNodes[i] != null)
                    Instance._allNodes[i].RefreshContainerLinks();
            }
            Instance.MarkDirty();
        }

        private void DetachDeletedReferences()
        {
            for (int i = 0; i < _allNodes.Count; i++)
            {
                var n = _allNodes[i];
                if (n == null) continue;
                ValidateBinding(n.itemBinding);
                ValidateBinding(n.energyBinding);
                ValidateBinding(n.fluidBinding);
            }
        }

        private void ValidateBinding(NetworkChannelBinding b)
        {
            if (b == null || string.IsNullOrEmpty(b.channelId)) return;
            if (FindChannel(b.channelId, out _, out _) == null)
            {
                b.mode = NetworkTransferMode.Disabled;
                b.channelId = string.Empty;
            }
        }

        private void EnsureIndexBuilt()
        {
            if (!_indexDirty) return;
            _indexDirty = false;

            _bucketsByChannelId.Clear();
            _activeBuckets.Clear();
            _channelColorCache.Clear();
            _channelFullPathCache.Clear();

            for (int n = 0; n < _networks.Count; n++)
            {
                var net = _networks[n];
                Color netCol = GetPaletteColor(net.colorIndex);
                for (int s = 0; s < net.subNetworks.Count; s++)
                {
                    var sub = net.subNetworks[s];
                    for (int c = 0; c < sub.channels.Count; c++)
                    {
                        var ch = sub.channels[c];
                        _channelColorCache[ch.id] = netCol;
                        _channelFullPathCache[ch.id] = $"{net.name} > {sub.name} > {ch.name}";
                        var bucket = new ChannelBucket { Domain = ch.domain };
                        _bucketsByChannelId[ch.id] = bucket;
                    }
                }
            }

            for (int i = 0; i < _allNodes.Count; i++)
            {
                var node = _allNodes[i];
                if (node == null || !node.isActiveAndEnabled) continue;
                IndexBinding(node, node.itemBinding, LogisticsChannelDomain.Items);
                IndexBinding(node, node.energyBinding, LogisticsChannelDomain.Energy);
                IndexBinding(node, node.fluidBinding, LogisticsChannelDomain.Fluids);
                node.OnTopologyVisualRefresh();
            }

            // Sort Outputs & Inputs by Priority DESCENDING (10 -> 1) and collect non-empty buckets
            foreach (var kv in _bucketsByChannelId)
            {
                var b = kv.Value;
                if (b.Outputs.Count > 0 && b.Inputs.Count > 0)
                {
                    b.Outputs.Sort((a, c) => c.GetBinding(b.Domain).priority.CompareTo(a.GetBinding(b.Domain).priority));
                    b.Inputs.Sort((a, c) => c.GetBinding(b.Domain).priority.CompareTo(a.GetBinding(b.Domain).priority));
                    _activeBuckets.Add(b);
                }
            }
        }

        private void IndexBinding(NetworkNodeComponent node, NetworkChannelBinding binding, LogisticsChannelDomain domain)
        {
            if (binding == null || binding.mode == NetworkTransferMode.Disabled || string.IsNullOrEmpty(binding.channelId))
                return;

            if (!_bucketsByChannelId.TryGetValue(binding.channelId, out var bucket) || bucket.Domain != domain)
                return;

            if (binding.mode == NetworkTransferMode.Output || binding.mode == NetworkTransferMode.Bidirectional)
                bucket.Outputs.Add(node);
            if (binding.mode == NetworkTransferMode.Input || binding.mode == NetworkTransferMode.Bidirectional)
                bucket.Inputs.Add(node);
        }

        // ==========================================================
        // 5 Hz SIMULATION TICK (O(1) INDEXED, PRIORITY-ORDERED)
        // ==========================================================
        public void OnFactoryTick(float tickDelta)
        {
            EnsureIndexBuilt();

            for (int i = 0; i < _activeBuckets.Count; i++)
            {
                var bucket = _activeBuckets[i];
                switch (bucket.Domain)
                {
                    case LogisticsChannelDomain.Energy: TickEnergyBucket(bucket); break;
                    case LogisticsChannelDomain.Items:  TickItemBucket(bucket);   break;
                    case LogisticsChannelDomain.Fluids: TickFluidBucket(bucket);  break;
                }
            }
        }

        private void TickEnergyBucket(ChannelBucket bucket)
        {
            // Pass 1: Non-battery producers (Generators) -> Non-battery consumers (Priority 10 -> 1), surplus -> Batteries (Flux_Controller)
            // Pass 2: Batteries (Flux_Controller) -> Non-battery consumers (Priority 10 -> 1)
            for (int pass = 0; pass < 2; pass++)
            {
                bool batterySourcePass = pass == 1;
                for (int o = 0; o < bucket.Outputs.Count; o++)
                {
                    var outNode = bucket.Outputs[o];
                    if (outNode == null || outNode.IsGlobalEnergyBattery != batterySourcePass) continue;
                    var src = outNode.LinkedEnergy;
                    if (src == null || !src.CanExtractEnergy) continue;

                    float available = src.ExtractEnergy(ENERGY_RATE_PER_TICK);
                    if (available <= 0.01f) continue;

                    float remaining = available;

                    // Deliver to highest-priority machines FIRST, then to batteries if surplus (never battery -> battery loop)
                    for (int targetBattery = 0; targetBattery <= (batterySourcePass ? 0 : 1) && remaining > 0.01f; targetBattery++)
                    {
                        bool wantBatteryTarget = targetBattery == 1;
                        for (int n = 0; n < bucket.Inputs.Count && remaining > 0.01f; n++)
                        {
                            var inNode = bucket.Inputs[n];
                            if (inNode == null || inNode == outNode || inNode.IsGlobalEnergyBattery != wantBatteryTarget) continue;
                            var dst = inNode.LinkedEnergy;
                            if (dst == null || !dst.CanReceiveEnergy || ReferenceEquals(dst, src)) continue;

                            remaining -= dst.ReceiveEnergy(remaining);
                        }
                    }

                    // Return unused FE cleanly to source
                    if (remaining > 0.01f)
                    {
                        if (src is PowerGenerator pg)
                            pg.RestoreState(pg.EnergyStored + remaining, pg.CoalStored, pg.BurnTimeRemaining);
                        else
                            src.ReceiveEnergy(remaining);
                    }
                }
            }
        }

        private void TickItemBucket(ChannelBucket bucket)
        {
            // Wireless item transfer is strictly gated behind the End-Game Wi-Fi Remote!
            // Early/mid-game item logistics use physical LaserIO LaserNode beams.
            if (!IsWifiRemoteActive) return;

            for (int o = 0; o < bucket.Outputs.Count; o++)
            {
                var outNode = bucket.Outputs[o];
                if (outNode == null) continue;
                var src = outNode.LinkedItem;
                if (src == null) continue;
                var outBind = outNode.itemBinding;

                for (int step = 0; step < ITEM_RATE_PER_TICK; step++)
                {
                    bool moved = false;
                    for (int n = 0; n < bucket.Inputs.Count; n++)
                    {
                        var inNode = bucket.Inputs[n];
                        if (inNode == null || inNode == outNode) continue;
                        var dst = inNode.LinkedItem;
                        if (dst == null || ReferenceEquals(dst, src)) continue;
                        var inBind = inNode.itemBinding;

                        // Skip conflicting filters immediately
                        if (outBind.filterEnabled && inBind.filterEnabled && outBind.filterResource != inBind.filterResource)
                            continue;

                        bool hasSpecificFilter = outBind.filterEnabled || inBind.filterEnabled;
                        ResourceType filterRes = outBind.filterEnabled ? outBind.filterResource : inBind.filterResource;

                        ResourceType extractedType;
                        int qty;
                        bool got;
                        if (hasSpecificFilter && src is StorageChest chest)
                        {
                            got = chest.TryExtractSpecificItem(filterRes, 1, out qty);
                            extractedType = filterRes;
                        }
                        else
                        {
                            got = src.TryExtractItem(out extractedType, 1, out qty);
                        }

                        if (!got || qty <= 0) break;

                        if ((outBind.filterEnabled && extractedType != outBind.filterResource) ||
                            (inBind.filterEnabled && extractedType != inBind.filterResource))
                        {
                            src.TryInsertItem(extractedType, qty);
                            continue;
                        }

                        if (dst.TryInsertItem(extractedType, qty))
                        {
                            moved = true;
                            break;
                        }
                        else
                        {
                            src.TryInsertItem(extractedType, qty);
                        }
                    }
                    if (!moved) break;
                }
            }
        }

        private void TickFluidBucket(ChannelBucket bucket)
        {
            for (int o = 0; o < bucket.Outputs.Count; o++)
            {
                var outNode = bucket.Outputs[o];
                if (outNode == null) continue;
                var src = outNode.LinkedFluid;
                if (src == null || !src.CanExtractFluid) continue;
                var outBind = outNode.fluidBinding;

                float pulled = src.ExtractFluid(FLUID_RATE_PER_TICK, out string fluidId);
                if (pulled <= 0.01f) continue;

                float remaining = pulled;
                if (!outBind.filterEnabled || string.Equals(outBind.fluidFilter, fluidId, StringComparison.OrdinalIgnoreCase))
                {
                    for (int n = 0; n < bucket.Inputs.Count && remaining > 0.01f; n++)
                    {
                        var inNode = bucket.Inputs[n];
                        if (inNode == null || inNode == outNode) continue;
                        var dst = inNode.LinkedFluid;
                        if (dst == null || !dst.CanReceiveFluid || ReferenceEquals(dst, src)) continue;
                        var inBind = inNode.fluidBinding;
                        if (inBind.filterEnabled && !string.Equals(inBind.fluidFilter, fluidId, StringComparison.OrdinalIgnoreCase))
                            continue;

                        remaining -= dst.ReceiveFluid(fluidId, remaining);
                    }
                }

                if (remaining > 0.01f)
                    src.ReceiveFluid(fluidId, remaining);
            }
        }

        // ==========================================================
        // SAVE / RESTORE HIERARCHY
        // ==========================================================
        public LogisticsHierarchySaveData ExportSaveData()
        {
            return new LogisticsHierarchySaveData
            {
                nextIdCounter = _nextIdCounter,
                networks = new List<LogisticsNetworkData>(_networks)
            };
        }

        public void ImportSaveData(LogisticsHierarchySaveData data)
        {
            _networks.Clear();
            if (data != null && data.networks != null && data.networks.Count > 0)
            {
                _nextIdCounter = Mathf.Max(100, data.nextIdCounter);
                _networks.AddRange(data.networks);
            }
            EnsureDefaultHierarchy();
            MarkDirty();
            OnTopologyChanged?.Invoke();
        }
    }
}
