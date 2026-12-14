using System;
using System.Collections.Generic;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Chickens/Roost Magnetic Collector (cost: 15 SteelIngot + 5 Diamond):
    /// Consumes 15 FE/t when vacuuming laid resources from ALL RoostSingle cages within a 12.0m radius,
    /// storing them in a 6-slot buffer ready for extraction via a single Pipe_Item (Orange) or player click.
    /// </summary>
    public class RoostCollector : MonoBehaviour, IFactoryTickable, IEnergyContainer, IItemContainer
    {
        public const float FE_PER_COLLECT_TICK = 15f;
        public const float COLLECT_RADIUS = 12.0f;
        public const int SLOT_COUNT = 6;
        public const int MAX_STACK = 40;

        public float energyCapacity = 2000f;

        public float EnergyStored { get; private set; }
        public float EnergyCapacity => energyCapacity;
        public bool CanReceiveEnergy => EnergyStored < energyCapacity - 0.01f;
        public bool CanExtractEnergy => false;

        public event Action OnCollectorChanged;

        private readonly InventorySystem.ResourceStack[] _slots = new InventorySystem.ResourceStack[SLOT_COUNT];

        private void Awake()
        {
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.60f, 0f);
            col.size = new Vector3(1.12f, 1.20f, 1.12f);
            gameObject.layer = 0;
        }

        private void OnEnable() => FactoryTickManager.Register(this);
        private void OnDisable() => FactoryTickManager.Unregister(this);

        public string GetInteractionPrompt()
        {
            return $"Collecteur ({Mathf.RoundToInt(EnergyStored)} FE • {GetTotalStoredCount()} items • Rayon 12m) [F / Clic]";
        }

        public int GetTotalStoredCount()
        {
            int sum = 0;
            for (int i = 0; i < SLOT_COUNT; i++)
                if (_slots[i].hasItem) sum += _slots[i].count;
            return sum;
        }

        public InventorySystem.ResourceStack GetSlot(int idx)
        {
            if (idx < 0 || idx >= SLOT_COUNT) return default;
            return _slots[idx];
        }

        public void OnFactoryTick(float tickDelta)
        {
            if (EnergyStored < FE_PER_COLLECT_TICK) return;

            float radSq = COLLECT_RADIUS * COLLECT_RADIUS;
            Vector3 myPos = transform.position;
            bool collectedAny = false;

            var roosts = RoostSingle.ActiveRoosts;
            for (int i = 0; i < roosts.Count; i++)
            {
                var r = roosts[i];
                if (r == null || r.OutputCount <= 0) continue;
                if ((r.transform.position - myPos).sqrMagnitude > radSq) continue;

                ResourceType outRes = r.OutputResourceType;
                if (!CanFit(outRes)) continue;

                int pulled = r.CollectOutput(r.OutputCount, out ResourceType resType);
                if (pulled > 0)
                {
                    int added = AddInternal(resType, pulled);
                    if (added < pulled) r.RestoreState(r.HasChicken, r.ChickenType, r.OutputCount + (pulled - added), r.LayProgress);
                    if (added > 0)
                    {
                        collectedAny = true;
                        PipeFlowVisualizer.SpawnPulse(r.transform.position + Vector3.up * 0.7f, myPos + Vector3.up * 1.1f, PipeKind.Item);
                    }
                }
            }

            if (collectedAny)
            {
                EnergyStored = Mathf.Max(0f, EnergyStored - FE_PER_COLLECT_TICK);
                OnCollectorChanged?.Invoke();
                SaveSystem.RequestImmediateSave();
            }
        }

        public float ReceiveEnergy(float amount)
        {
            if (amount <= 0f || EnergyStored >= energyCapacity) return 0f;
            float add = Mathf.Min(amount, energyCapacity - EnergyStored);
            EnergyStored += add;
            OnCollectorChanged?.Invoke();
            return add;
        }

        public float ExtractEnergy(float maxAmount) => 0f;

        public bool CanFit(ResourceType type)
        {
            for (int i = 0; i < SLOT_COUNT; i++)
            {
                if (!_slots[i].hasItem) return true;
                if (_slots[i].resourceType == type && _slots[i].count < MAX_STACK) return true;
            }
            return false;
        }

        private int AddInternal(ResourceType type, int amount)
        {
            int rem = amount;
            for (int i = 0; i < SLOT_COUNT && rem > 0; i++)
            {
                if (_slots[i].hasItem && _slots[i].resourceType == type && _slots[i].count < MAX_STACK)
                {
                    int a = Mathf.Min(MAX_STACK - _slots[i].count, rem);
                    _slots[i].count += a; rem -= a;
                }
            }
            for (int i = 0; i < SLOT_COUNT && rem > 0; i++)
            {
                if (!_slots[i].hasItem)
                {
                    int a = Mathf.Min(MAX_STACK, rem);
                    _slots[i].hasItem = true; _slots[i].resourceType = type; _slots[i].count = a; rem -= a;
                }
            }
            return amount - rem;
        }

        public bool TryInsertItem(ResourceType type, int amount) => false;

        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            type = ResourceType.Wood;
            extracted = 0;
            if (maxAmount <= 0) return false;
            for (int i = 0; i < SLOT_COUNT; i++)
            {
                if (_slots[i].hasItem && _slots[i].count > 0)
                {
                    type = _slots[i].resourceType;
                    extracted = Mathf.Min(_slots[i].count, maxAmount);
                    _slots[i].count -= extracted;
                    if (_slots[i].count <= 0) { _slots[i].hasItem = false; _slots[i].count = 0; }
                    OnCollectorChanged?.Invoke();
                    return true;
                }
            }
            return false;
        }

        public void RestoreState(float energy, List<SaveSystem.SavedSlotData> savedItems)
        {
            EnergyStored = Mathf.Clamp(energy, 0f, energyCapacity);
            for (int i = 0; i < SLOT_COUNT; i++) { _slots[i].hasItem = false; _slots[i].count = 0; }
            if (savedItems != null)
            {
                for (int i = 0; i < savedItems.Count; i++)
                {
                    var s = savedItems[i];
                    if (s.slotIndex >= 0 && s.slotIndex < SLOT_COUNT && s.count > 0)
                    {
                        _slots[s.slotIndex].hasItem = true;
                        _slots[s.slotIndex].resourceType = (ResourceType)s.resourceType;
                        _slots[s.slotIndex].count = Mathf.Min(s.count, MAX_STACK);
                    }
                }
            }
            OnCollectorChanged?.Invoke();
        }
    }
}
