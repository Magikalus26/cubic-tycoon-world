using System;
using System.Collections.Generic;
using UnityEngine;

namespace CubicTycoon
{
    public enum AECellCategory
    {
        Items = 0,
        Fluids = 1,
        Energy = 2
    }

    public enum AECellTier
    {
        T1K = 0,
        T4K = 1,
        T8K = 2,
        T12K = 3,
        T16K = 4,
        T32K = 5,
        T64K = 6
    }

    [Serializable]
    public struct CellItemEntry
    {
        public int resourceType;
        public long amount;
    }

    [Serializable]
    public struct CellFluidEntry
    {
        public string fluidId;
        public double amountMb;
    }

    /// <summary>
    /// Autonomous, JSON-serializable AE2 Storage Cell metadata carried inside each physical Disk item via UUID.
    /// Zero-crash guarantee: removing a disk from any AE_DriveBay mid-production preserves 100% of its stored
    /// Items / Fluids / Energy safely inside this object without ever causing a NullReferenceException!
    /// </summary>
    [Serializable]
    public class StorageCellData
    {
        public const int MAX_ITEM_TYPES_PER_DISK = 63;

        public static readonly long[] ItemCapacities =   { 1024L, 4096L, 8192L, 12288L, 16384L, 32768L, 65536L };
        public static readonly double[] FluidCapacities = { 10000d, 40000d, 80000d, 120000d, 160000d, 320000d, 640000d };
        public static readonly double[] EnergyCapacities = { 100000d, 400000d, 800000d, 1200000d, 1600000d, 3200000d, 6400000d };
        public static readonly string[] TierLabels = { "1K", "4K", "8K", "12K", "16K", "32K", "64K" };

        public string uuid;
        public AECellCategory category;
        public AECellTier tier;

        // Serialized backing lists (JsonUtility compatible!)
        public List<CellItemEntry> serializedItems = new List<CellItemEntry>();
        public List<CellFluidEntry> serializedFluids = new List<CellFluidEntry>();
        public double storedEnergyFe;

        [NonSerialized] private Dictionary<ResourceType, long> _items;
        [NonSerialized] private Dictionary<string, double> _fluids;
        [NonSerialized] private long _cachedItemTotal;
        [NonSerialized] private double _cachedFluidTotal;

        public StorageCellData() { }

        public StorageCellData(string id, AECellCategory cat, AECellTier t)
        {
            uuid = string.IsNullOrEmpty(id) ? Guid.NewGuid().ToString("N") : id;
            category = cat;
            tier = t;
            EnsureRuntimeDicts();
        }

        public void EnsureRuntimeDicts()
        {
            if (_items != null && _fluids != null) return;
            _items = new Dictionary<ResourceType, long>(16);
            _fluids = new Dictionary<string, double>(4, StringComparer.OrdinalIgnoreCase);
            _cachedItemTotal = 0;
            _cachedFluidTotal = 0;

            if (serializedItems != null)
            {
                for (int i = 0; i < serializedItems.Count; i++)
                {
                    var e = serializedItems[i];
                    if (e.amount <= 0) continue;
                    var rt = (ResourceType)e.resourceType;
                    if (_items.ContainsKey(rt)) _items[rt] += e.amount;
                    else _items[rt] = e.amount;
                    _cachedItemTotal += e.amount;
                }
            }
            if (serializedFluids != null)
            {
                for (int i = 0; i < serializedFluids.Count; i++)
                {
                    var f = serializedFluids[i];
                    if (f.amountMb <= 0.001d || string.IsNullOrEmpty(f.fluidId)) continue;
                    if (_fluids.ContainsKey(f.fluidId)) _fluids[f.fluidId] += f.amountMb;
                    else _fluids[f.fluidId] = f.amountMb;
                    _cachedFluidTotal += f.amountMb;
                }
            }
        }

        public void SyncBeforeSave()
        {
            EnsureRuntimeDicts();
            serializedItems.Clear();
            foreach (var kv in _items)
                if (kv.Value > 0) serializedItems.Add(new CellItemEntry { resourceType = (int)kv.Key, amount = kv.Value });

            serializedFluids.Clear();
            foreach (var kv in _fluids)
                if (kv.Value > 0.001d) serializedFluids.Add(new CellFluidEntry { fluidId = kv.Key, amountMb = kv.Value });
        }

        public long ItemCapacity => ItemCapacities[Mathf.Clamp((int)tier, 0, 6)];
        public double FluidCapacity => FluidCapacities[Mathf.Clamp((int)tier, 0, 6)];
        public double EnergyCapacity => EnergyCapacities[Mathf.Clamp((int)tier, 0, 6)];

        public long UsedItems { get { EnsureRuntimeDicts(); return _cachedItemTotal; } }
        public double UsedFluids { get { EnsureRuntimeDicts(); return _cachedFluidTotal; } }
        public int DistinctItemTypes { get { EnsureRuntimeDicts(); return _items.Count; } }

        public Dictionary<ResourceType, long> ItemsDict { get { EnsureRuntimeDicts(); return _items; } }
        public Dictionary<string, double> FluidsDict { get { EnsureRuntimeDicts(); return _fluids; } }

        public float FillRatio
        {
            get
            {
                switch (category)
                {
                    case AECellCategory.Items:  return Mathf.Clamp01((float)UsedItems / Mathf.Max(1L, ItemCapacity));
                    case AECellCategory.Fluids: return Mathf.Clamp01((float)(UsedFluids / Math.Max(1d, FluidCapacity)));
                    case AECellCategory.Energy: return Mathf.Clamp01((float)(storedEnergyFe / Math.Max(1d, EnergyCapacity)));
                    default: return 0f;
                }
            }
        }

        public string GetCapacitySummary()
        {
            switch (category)
            {
                case AECellCategory.Items:  return $"{FormatCompact(UsedItems)} / {FormatCompact(ItemCapacity)}";
                case AECellCategory.Fluids: return $"{FormatCompact((long)UsedFluids)} / {FormatCompact((long)FluidCapacity)} mB";
                case AECellCategory.Energy: return $"{FormatCompact((long)storedEnergyFe)} / {FormatCompact((long)EnergyCapacity)} FE";
                default: return "0 / 0";
            }
        }

        public ResourceType GetDiskResourceType()
        {
            return GetDiskResourceType(category, tier);
        }

        public static ResourceType GetDiskResourceType(AECellCategory cat, AECellTier t)
        {
            int idx = Mathf.Clamp((int)t, 0, 6);
            switch (cat)
            {
                case AECellCategory.Items:  return (ResourceType)((int)ResourceType.DiskItem1K + idx);
                case AECellCategory.Fluids: return (ResourceType)((int)ResourceType.DiskFluid1K + idx);
                case AECellCategory.Energy: return (ResourceType)((int)ResourceType.DiskEnergy1K + idx);
                default:                    return ResourceType.DiskItem1K;
            }
        }

        public static string FormatCompact(long val)
        {
            if (val >= 1000000L) return $"{val / 1000000.0:0.##}M";
            if (val >= 1000L) return $"{val / 1000.0:0.#}K";
            return val.ToString();
        }

        // --- Safe Atomic Item Operations ---
        public long InsertItem(ResourceType type, long amount)
        {
            if (category != AECellCategory.Items || amount <= 0) return 0;
            // Prevent storing AE disks inside AE disks (prevents recursive nested storage exploits)
            if (ResourceNode.IsAEDisk(type, out _, out _)) return 0;

            EnsureRuntimeDicts();
            long space = ItemCapacity - _cachedItemTotal;
            if (space <= 0) return 0;
            if (!_items.ContainsKey(type) && _items.Count >= MAX_ITEM_TYPES_PER_DISK) return 0;

            long add = Math.Min(space, amount);
            if (_items.ContainsKey(type)) _items[type] += add;
            else _items[type] = add;
            _cachedItemTotal += add;
            return add;
        }

        public long ExtractItem(ResourceType type, long maxAmount)
        {
            if (category != AECellCategory.Items || maxAmount <= 0) return 0;
            EnsureRuntimeDicts();
            if (!_items.TryGetValue(type, out long avail) || avail <= 0) return 0;

            long take = Math.Min(avail, maxAmount);
            long left = avail - take;
            if (left <= 0) _items.Remove(type);
            else _items[type] = left;
            _cachedItemTotal = Math.Max(0, _cachedItemTotal - take);
            return take;
        }

        public long GetItemCount(ResourceType type)
        {
            if (category != AECellCategory.Items) return 0;
            EnsureRuntimeDicts();
            return _items.TryGetValue(type, out long c) ? c : 0;
        }

        // --- Safe Atomic Fluid Operations ---
        public double InsertFluid(string fluidId, double amountMb)
        {
            if (category != AECellCategory.Fluids || amountMb <= 0.001d || string.IsNullOrEmpty(fluidId)) return 0d;
            EnsureRuntimeDicts();
            double space = FluidCapacity - _cachedFluidTotal;
            if (space <= 0.001d) return 0d;

            double add = Math.Min(space, amountMb);
            if (_fluids.ContainsKey(fluidId)) _fluids[fluidId] += add;
            else _fluids[fluidId] = add;
            _cachedFluidTotal += add;
            return add;
        }

        public double ExtractFluid(string fluidId, double maxAmountMb)
        {
            if (category != AECellCategory.Fluids || maxAmountMb <= 0.001d || string.IsNullOrEmpty(fluidId)) return 0d;
            EnsureRuntimeDicts();
            if (!_fluids.TryGetValue(fluidId, out double avail) || avail <= 0.001d) return 0d;

            double take = Math.Min(avail, maxAmountMb);
            double left = avail - take;
            if (left <= 0.001d) _fluids.Remove(fluidId);
            else _fluids[fluidId] = left;
            _cachedFluidTotal = Math.Max(0d, _cachedFluidTotal - take);
            return take;
        }

        // --- Safe Atomic Energy Operations ---
        public double InsertEnergy(double amountFe)
        {
            if (category != AECellCategory.Energy || amountFe <= 0.001d) return 0d;
            double space = EnergyCapacity - storedEnergyFe;
            if (space <= 0.001d) return 0d;
            double add = Math.Min(space, amountFe);
            storedEnergyFe += add;
            return add;
        }

        public double ExtractEnergy(double maxAmountFe)
        {
            if (category != AECellCategory.Energy || maxAmountFe <= 0.001d || storedEnergyFe <= 0.001d) return 0d;
            double take = Math.Min(storedEnergyFe, maxAmountFe);
            storedEnergyFe -= take;
            return take;
        }
    }
}
