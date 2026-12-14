using System;
using System.Collections.Generic;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Wireless Flux Networks orchestrator (inspired by Flux Networks mod):
    /// - Runs strictly at 5 ticks/second on FactoryTickManager (ZERO physics, ZERO flying GameObjects, 60 FPS iPhone 16e).
    /// - 8 color-coded wireless channels supporting Energy (FE), Items (with optional resource filter), and Fluids (mB).
    /// - Global Energy Battery: each placed Flux_Controller adds +100,000 FE capacity shared across ALL Flux_Points on the entire map!
    /// </summary>
    public class FluxNetworkManager : MonoBehaviour, IFactoryTickable
    {
        public const int CHANNEL_COUNT = 8;
        public const float CONTROLLER_CAPACITY_FE = 100000f;
        public const float ENERGY_RATE_PER_TICK = 200f;
        public const int ITEM_RATE_PER_TICK = 2;
        public const float FLUID_RATE_PER_TICK = 250f;

        public static readonly string[] ChannelNames =
        {
            "Canal 1 : Énergie",
            "Canal 2 : Minerais Bruts",
            "Canal 3 : Lingots Finis",
            "Canal 4 : Bois & Poules",
            "Canal 5 : Eau / Nucléaire",
            "Canal 6 : Charbon & Acier",
            "Canal 7 : Diamants & Rare",
            "Canal 8 : Stockage Libre"
        };

        public static readonly Color[] ChannelColors =
        {
            new Color(1.00f, 0.54f, 0.12f, 1f), // 0: Orange (Énergie)
            new Color(0.92f, 0.42f, 0.16f, 1f), // 1: Cuivre (Minerais)
            new Color(0.14f, 0.88f, 1.00f, 1f), // 2: Cyan (Lingots)
            new Color(0.24f, 0.86f, 0.36f, 1f), // 3: Vert (Bois & Poules)
            new Color(0.22f, 0.52f, 1.00f, 1f), // 4: Bleu (Eau / Nucléaire)
            new Color(0.68f, 0.34f, 0.98f, 1f), // 5: Violet (Charbon & Acier)
            new Color(1.00f, 0.24f, 0.62f, 1f), // 6: Magenta (Diamants)
            new Color(1.00f, 0.84f, 0.16f, 1f), // 7: Or (Stockage Libre)
        };

        public static FluxNetworkManager Instance { get; private set; }

        private readonly List<FluxNode> _plugs = new List<FluxNode>(64);
        private readonly List<FluxNode> _points = new List<FluxNode>(64);
        private readonly List<FluxNode> _controllers = new List<FluxNode>(16);

        public float GlobalEnergyStored { get; private set; }
        public float GlobalEnergyCapacity => _controllers.Count * CONTROLLER_CAPACITY_FE;
        public int ControllerCount => _controllers.Count;
        public int PlugCount => _plugs.Count;
        public int PointCount => _points.Count;

        public event Action OnNetworkChanged;

        public static FluxNetworkManager EnsureInstance()
        {
            if (Instance == null)
            {
                Instance = FindAnyObjectByType<FluxNetworkManager>();
                if (Instance == null)
                {
                    var go = new GameObject("FluxNetworkManager");
                    Instance = go.AddComponent<FluxNetworkManager>();
                }
            }
            return Instance;
        }

        public static string GetChannelName(int channelIdx)
        {
            return ChannelNames[Mathf.Clamp(channelIdx, 0, CHANNEL_COUNT - 1)];
        }

        public static Color GetChannelColor(int channelIdx)
        {
            return ChannelColors[Mathf.Clamp(channelIdx, 0, CHANNEL_COUNT - 1)];
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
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

        public void RegisterNode(FluxNode node)
        {
            if (node == null) return;
            switch (node.nodeKind)
            {
                case FluxNodeKind.Plug:       if (!_plugs.Contains(node)) _plugs.Add(node); break;
                case FluxNodeKind.Point:      if (!_points.Contains(node)) _points.Add(node); break;
                case FluxNodeKind.Controller: if (!_controllers.Contains(node)) _controllers.Add(node); break;
            }
            OnNetworkChanged?.Invoke();
        }

        public void UnregisterNode(FluxNode node)
        {
            if (node == null) return;
            _plugs.Remove(node);
            _points.Remove(node);
            _controllers.Remove(node);
            if (GlobalEnergyStored > GlobalEnergyCapacity)
                GlobalEnergyStored = GlobalEnergyCapacity;
            OnNetworkChanged?.Invoke();
        }

        public void RestoreGlobalEnergy(float fe)
        {
            float cap = GlobalEnergyCapacity;
            GlobalEnergyStored = cap > 0f ? Mathf.Clamp(fe, 0f, cap) : 0f;
            OnNetworkChanged?.Invoke();
        }

        public void ClearGlobalEnergy()
        {
            GlobalEnergyStored = 0f;
            OnNetworkChanged?.Invoke();
        }

        public static void RefreshAllNodeLinks()
        {
            if (Instance == null) return;
            for (int i = 0; i < Instance._plugs.Count; i++) if (Instance._plugs[i] != null) Instance._plugs[i].ScanAdjacentBlock();
            for (int i = 0; i < Instance._points.Count; i++) if (Instance._points[i] != null) Instance._points[i].ScanAdjacentBlock();
        }

        public void OnFactoryTick(float tickDelta)
        {
            TickEnergyWireless();
            TickItemsWireless();
            TickFluidsWireless();
        }

        // ==========================================================
        // 1. WIRELESS ENERGY TRANSFER (FAIR DISTRIBUTION + 100k FE GLOBAL BATTERY)
        // ==========================================================
        private void TickEnergyWireless()
        {
            float globalCap = GlobalEnergyCapacity;

            // A) Flux Plugs pull FE from adjacent PowerGenerators
            for (int i = 0; i < _plugs.Count; i++)
            {
                var plug = _plugs[i];
                if (plug == null) continue;
                var src = plug.LinkedEnergy;
                if (src == null || !src.CanExtractEnergy) continue;

                float available = src.ExtractEnergy(ENERGY_RATE_PER_TICK);
                if (available <= 0.01f) continue;

                float remaining = available;

                // When at least one Flux Controller exists, deposit into Global Battery first so ALL Flux Points share FE fairly!
                if (globalCap > GlobalEnergyStored)
                {
                    float toStore = Mathf.Min(remaining, globalCap - GlobalEnergyStored);
                    GlobalEnergyStored += toStore;
                    remaining -= toStore;
                }

                // Direct same-channel transfer when no Controller battery space remains (works even with 0 Controllers!)
                for (int j = 0; j < _points.Count && remaining > 0.01f; j++)
                {
                    var pt = _points[j];
                    if (pt == null || pt.channelIndex != plug.channelIndex) continue;
                    var dst = pt.LinkedEnergy;
                    if (dst == null || !dst.CanReceiveEnergy || ReferenceEquals(dst, src)) continue;

                    float accepted = dst.ReceiveEnergy(remaining);
                    remaining -= accepted;
                }

                // Return any unused FE cleanly back to source generator
                if (remaining > 0.01f && src is PowerGenerator pg)
                {
                    pg.RestoreState(pg.EnergyStored + remaining, pg.CoalStored, pg.BurnTimeRemaining);
                }
            }

            // B) Global Flux Controller Battery distributes FE fairly across ALL active Flux Points anywhere on the map!
            if (GlobalEnergyStored > 0.01f && _points.Count > 0)
            {
                int receivers = 0;
                for (int j = 0; j < _points.Count; j++)
                {
                    var dst = _points[j] != null ? _points[j].LinkedEnergy : null;
                    if (dst != null && dst.CanReceiveEnergy) receivers++;
                }

                if (receivers > 0)
                {
                    float share = Mathf.Min(ENERGY_RATE_PER_TICK, GlobalEnergyStored / receivers);
                    for (int j = 0; j < _points.Count && GlobalEnergyStored > 0.01f; j++)
                    {
                        var pt = _points[j];
                        if (pt == null) continue;
                        var dst = pt.LinkedEnergy;
                        if (dst == null || !dst.CanReceiveEnergy) continue;

                        float send = Mathf.Min(GlobalEnergyStored, share);
                        float accepted = dst.ReceiveEnergy(send);
                        GlobalEnergyStored -= accepted;
                    }
                }
            }
        }

        // ==========================================================
        // 2. WIRELESS ITEM TRANSFER (SAME CHANNEL + OPTIONAL RESOURCE FILTER)
        // ==========================================================
        private void TickItemsWireless()
        {
            for (int i = 0; i < _plugs.Count; i++)
            {
                var plug = _plugs[i];
                if (plug == null) continue;
                var src = plug.LinkedItem;
                if (src == null) continue;

                // Try up to ITEM_RATE_PER_TICK transfers per tick
                for (int step = 0; step < ITEM_RATE_PER_TICK; step++)
                {
                    bool movedThisStep = false;
                    for (int j = 0; j < _points.Count; j++)
                    {
                        var pt = _points[j];
                        if (pt == null || pt.channelIndex != plug.channelIndex) continue;
                        var dst = pt.LinkedItem;
                        if (dst == null || ReferenceEquals(dst, src)) continue;

                        // If both Plug & Point have conflicting filters, skip immediately
                        if (plug.filterEnabled && pt.filterEnabled && plug.filterResource != pt.filterResource)
                            continue;

                        bool hasSpecificFilter = plug.filterEnabled || pt.filterEnabled;
                        ResourceType targetFilter = plug.filterEnabled ? plug.filterResource : pt.filterResource;

                        ResourceType extractedType;
                        int qty;
                        bool got;

                        // If source is a StorageChest and a filter is active, extract that specific resource cleanly!
                        if (hasSpecificFilter && src is StorageChest chest)
                        {
                            got = chest.TryExtractSpecificItem(targetFilter, 1, out qty);
                            extractedType = targetFilter;
                        }
                        else
                        {
                            got = src.TryExtractItem(out extractedType, 1, out qty);
                        }

                        if (!got || qty <= 0) break; // Source empty

                        // Validate against active filters
                        if (!plug.AcceptsResource(extractedType) || !pt.AcceptsResource(extractedType))
                        {
                            src.TryInsertItem(extractedType, qty); // Rollback safely
                            continue;
                        }

                        if (dst.TryInsertItem(extractedType, qty))
                        {
                            movedThisStep = true;
                            break;
                        }
                        else
                        {
                            src.TryInsertItem(extractedType, qty); // Destination full -> rollback safely
                        }
                    }

                    if (!movedThisStep) break;
                }
            }
        }

        // ==========================================================
        // 3. WIRELESS FLUID TRANSFER (READY FOR WATER PUMPS & NUCLEAR REACTOR)
        // ==========================================================
        private void TickFluidsWireless()
        {
            for (int i = 0; i < _plugs.Count; i++)
            {
                var plug = _plugs[i];
                if (plug == null) continue;
                var src = plug.LinkedFluid;
                if (src == null || !src.CanExtractFluid) continue;

                float pulled = src.ExtractFluid(FLUID_RATE_PER_TICK);
                if (pulled <= 0.01f) continue;

                float remaining = pulled;
                for (int j = 0; j < _points.Count && remaining > 0.01f; j++)
                {
                    var pt = _points[j];
                    if (pt == null || pt.channelIndex != plug.channelIndex) continue;
                    var dst = pt.LinkedFluid;
                    if (dst == null || !dst.CanReceiveFluid || ReferenceEquals(dst, src)) continue;

                    remaining -= dst.ReceiveFluid(remaining);
                }

                if (remaining > 0.01f)
                    src.ReceiveFluid(remaining);
            }
        }
    }
}
