using System;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Industrial Hydraulic Water Pump (Build cost: 10 CopperIngot + 6 IronIngot + 4 Glass):
    /// - Consumes 15 FE/t from the factory's power grid (adjacent PowerGenerators or active PowerGenerator pool, NO Wi-Fi).
    /// - Continuously spins its 3D blue turbine child (RotorWater) while actively pumping.
    /// - Produces 1 WaterCell every 4.0 seconds (20 ticks on FactoryTickManager at 5 Hz).
    /// - Full Laser_Node (IItemContainer) OUTPUT compatibility: automatically extracts WaterCells into Drawers, Chests, or future machines.
    /// </summary>
    public class WaterPump : FactoryMachineBase, IEnergyContainer, IItemContainer
    {
        public const float FE_PER_TICK = 15f;
        public const float PUMP_DURATION = 4.0f; // 20 ticks at 5 Hz = 4.0s per WaterCell
        public const int MAX_OUTPUT_STACK = 40;

        public float energyCapacity = 1500f;

        public float EnergyStored { get; private set; }
        public float EnergyCapacity => energyCapacity;
        public bool CanReceiveEnergy => EnergyStored < energyCapacity - 0.01f;
        public bool CanExtractEnergy => false;

        public int WaterCellCount { get; private set; }
        public float PumpProgress { get; private set; } // 0..PUMP_DURATION
        public float PumpProgressNormalized => Mathf.Clamp01(PumpProgress / PUMP_DURATION);
        public bool IsOutputFull => WaterCellCount >= MAX_OUTPUT_STACK;
        public bool HasEnoughEnergy { get; private set; }
        public bool IsPumpingNow { get; private set; }
        public override bool IsWorking => IsPumpingNow;

        public event Action OnPumpChanged;

        private Transform _rotorWater;

        protected override void Awake()
        {
            base.Awake();
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.62f, 0f);
            col.size = new Vector3(1.06f, 1.24f, 1.06f);
            gameObject.layer = 0;

            DismantleableBuilding.EnsureOn(gameObject);
            ResolveRotor();
        }

        private void ResolveRotor()
        {
            if (_rotorWater != null) return;
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name.IndexOf("RotorWater", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _rotorWater = t;
                    break;
                }
            }
        }

        private void Update()
        {
            if (_rotorWater == null) ResolveRotor();
            if (_rotorWater != null && IsPumpingNow)
            {
                _rotorWater.Rotate(Vector3.up, 290f * Time.deltaTime, Space.Self);
            }
        }

        public override string GetMachineDisplayName() => "Pompe à Eau";

        public string GetInteractionPrompt()
        {
            string status = IsOutputFull ? "STOCK PLEIN" : (IsPumpingNow ? $"ACTIVE ({Mathf.RoundToInt(PumpProgressNormalized * 100f)}%)" : "ÉNERGIE MANQUANTE");
            return $"Pompe à Eau ({status} • {WaterCellCount}/{MAX_OUTPUT_STACK} Cellules) [E / F]";
        }

        public override void OnFactoryTick(float tickDelta)
        {
            bool changed = false;

            // 1. Top up local FE buffer from the factory's active PowerGenerators (zero-GC list, no Wi-Fi cables needed)
            if (EnergyStored < FE_PER_TICK * 2f)
            {
                float need = Mathf.Min(energyCapacity - EnergyStored, FE_PER_TICK * 2f);
                var gens = PowerGenerator.ActiveGenerators;
                for (int i = 0; i < gens.Count && need > 0.01f; i++)
                {
                    var g = gens[i];
                    if (g == null || !g.CanExtractEnergy) continue;
                    float pulled = g.ExtractEnergy(need);
                    if (pulled > 0f)
                    {
                        EnergyStored = Mathf.Min(energyCapacity, EnergyStored + pulled);
                        need -= pulled;
                        changed = true;
                    }
                }
            }

            if (IsOutputFull)
            {
                if (IsPumpingNow) { IsPumpingNow = false; changed = true; }
                HasEnoughEnergy = EnergyStored >= FE_PER_TICK;
                if (changed) OnPumpChanged?.Invoke();
                return;
            }

            if (EnergyStored < FE_PER_TICK)
            {
                if (IsPumpingNow || HasEnoughEnergy)
                {
                    IsPumpingNow = false;
                    HasEnoughEnergy = false;
                    changed = true;
                }
                if (changed) OnPumpChanged?.Invoke();
                return;
            }

            // 2. Consume 15 FE/t and pump 1 WaterCell every 4.0s
            EnergyStored -= FE_PER_TICK;
            HasEnoughEnergy = true;
            IsPumpingNow = true;
            PumpProgress += tickDelta;
            changed = true;

            if (PumpProgress >= PUMP_DURATION - 0.001f)
            {
                PumpProgress = 0f;
                WaterCellCount = Mathf.Min(MAX_OUTPUT_STACK, WaterCellCount + 1);
                SaveSystem.RequestImmediateSave();
            }

            if (changed) OnPumpChanged?.Invoke();
        }

        public float ReceiveEnergy(float amount)
        {
            if (amount <= 0f || EnergyStored >= energyCapacity) return 0f;
            float accepted = Mathf.Min(amount, energyCapacity - EnergyStored);
            EnergyStored += accepted;
            if (EnergyStored >= FE_PER_TICK) HasEnoughEnergy = true;
            OnPumpChanged?.Invoke();
            return accepted;
        }

        public float ExtractEnergy(float maxAmount) => 0f;

        public int CollectOutput(int maxAmount, out ResourceType type)
        {
            type = ResourceType.WaterCell;
            if (maxAmount <= 0 || WaterCellCount <= 0) return 0;
            int taken = Mathf.Min(WaterCellCount, maxAmount);
            WaterCellCount -= taken;
            OnPumpChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        // IItemContainer: Laser_Node OUTPUT automatically extracts WaterCell!
        public bool TryInsertItem(ResourceType type, int amount) => false;

        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            extracted = CollectOutput(maxAmount, out type);
            return extracted > 0;
        }

        public void RestoreState(float energy, int cellCount, float progress)
        {
            EnergyStored = Mathf.Clamp(energy, 0f, energyCapacity);
            WaterCellCount = Mathf.Clamp(cellCount, 0, MAX_OUTPUT_STACK);
            PumpProgress = Mathf.Clamp(progress, 0f, PUMP_DURATION);
            HasEnoughEnergy = EnergyStored >= FE_PER_TICK;
            IsPumpingNow = HasEnoughEnergy && !IsOutputFull;
            OnPumpChanged?.Invoke();
        }
    }
}
