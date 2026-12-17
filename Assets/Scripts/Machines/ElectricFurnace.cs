using System;
using UnityEngine;

namespace CubicTycoon
{
    public enum FurnacePowerSource
    {
        None = 0,
        InternalCoal = 1,
        External = 2
    }

    /// <summary>
    /// Industrial Electric Furnace (cost: 20 Stone + 15 Copper + 10 Iron):
    /// Consumes 20 FE/t while smelting (RawCopper, RawIron, RawTungsten, Sand, Dusts, IronIngot+Coal->SteelIngot).
    /// Dual power priority (ZERO conflict):
    /// 1) External energy (Laser_Node linked to a Generator, adjacent PowerGenerator, or active factory PowerGenerator grid) recharges FE first.
    /// 2) Internal Coal slot (SecondaryCoalCount) automatically burns 1 Coal -> +500 FE whenever FE needs recharging and no external feed is active!
    /// </summary>
    public class ElectricFurnace : MonoBehaviour, IFactoryTickable, IEnergyContainer, IItemContainer
    {
        public const float FE_PER_TICK = 20f;
        public const float INTERNAL_COAL_FE = 500f; // 1 Coal = 500 FE (exact charge for 1 full 5.0s TungstenIngot smelt!)
        public const float EXTERNAL_PULL_PER_TICK = 60f;
        public const float SMELT_DURATION = 3.0f; // 15 ticks at 5 Hz
        public const float SAND_SMELT_DURATION = 1.5f; // Fast glass smelting (1.5s)
        public const float TUNGSTEN_SMELT_DURATION = 5.0f; // High-temperature tungsten smelting (5.0s = 25 ticks)
        public const int MAX_SLOT_STACK = 20;

        public float energyCapacity = 2000f;

        public float EnergyStored { get; private set; }
        public float EnergyCapacity => energyCapacity;
        public bool CanReceiveEnergy => EnergyStored < energyCapacity - 0.01f;
        public bool CanExtractEnergy => false;

        public FurnacePowerSource ActivePowerSource { get; private set; } = FurnacePowerSource.None;
        private float _externalFeedTimer;
        private float _internalCoalTimer;

        public bool HasInput => InputCount > 0;
        public ResourceType InputType { get; private set; } = ResourceType.RawCopper;
        public int InputCount { get; private set; }

        public int SecondaryCoalCount { get; private set; }

        public bool HasOutput => OutputCount > 0;
        public ResourceType OutputType { get; private set; } = ResourceType.CopperIngot;
        public int OutputCount { get; private set; }

        public float SmeltProgress { get; private set; } // 0..CurrentSmeltDuration
        public float CurrentSmeltDuration =>
            InputType == ResourceType.RawTungsten ? TUNGSTEN_SMELT_DURATION :
            (InputType == ResourceType.Sand ? SAND_SMELT_DURATION : SMELT_DURATION);
        public float SmeltProgressNormalized => Mathf.Clamp01(SmeltProgress / Mathf.Max(0.1f, CurrentSmeltDuration));

        public event Action OnFurnaceChanged;

        private void Awake()
        {
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.80f, 0f);
            col.size = new Vector3(1.42f, 1.60f, 1.42f);
            gameObject.layer = 0;
            FurnaceVisualIndicator.EnsureOn(gameObject);
        }

        private void OnEnable()
        {
            FactoryTickManager.Register(this);
        }

        private void OnDisable()
        {
            FactoryTickManager.Unregister(this);
        }

        public string GetPowerStatusLabel(out bool isPowered)
        {
            if (_externalFeedTimer > 0.01f)
            {
                isPowered = true;
                return "ALIMENTÉ EXTERNE";
            }
            if (_internalCoalTimer > 0.01f || (SecondaryCoalCount > 0 && EnergyStored >= FE_PER_TICK))
            {
                isPowered = true;
                return "CHARBON ACTIF";
            }
            if (EnergyStored >= FE_PER_TICK)
            {
                isPowered = true;
                return ActivePowerSource == FurnacePowerSource.InternalCoal ? "CHARBON ACTIF" : "ALIMENTÉ EXTERNE";
            }
            isPowered = false;
            return "ÉNERGIE MANQUANTE";
        }

        public string GetInteractionPrompt()
        {
            int fe = Mathf.RoundToInt(EnergyStored);
            int pct = Mathf.RoundToInt(SmeltProgressNormalized * 100f);
            string pwr = GetPowerStatusLabel(out _);
            return $"Four à Énergie ({fe}/{energyCapacity:0} FE • {pwr} • {pct}%) [F / Clic]";
        }

        public static bool CanAcceptPrimaryInput(ResourceType type)
        {
            return type == ResourceType.RawCopper ||
                   type == ResourceType.CopperDust ||
                   type == ResourceType.RawIron ||
                   type == ResourceType.IronDust ||
                   type == ResourceType.RawTungsten ||
                   type == ResourceType.IronIngot ||
                   type == ResourceType.Sand;
        }

        public bool TryResolveCurrentRecipe(out ResourceType resultType, out bool needsCoal)
        {
            resultType = ResourceType.CopperIngot;
            needsCoal = false;
            if (InputCount <= 0) return false;

            if (InputType == ResourceType.RawCopper || InputType == ResourceType.CopperDust)
            {
                resultType = ResourceType.CopperIngot;
                return true;
            }
            if (InputType == ResourceType.RawIron || InputType == ResourceType.IronDust)
            {
                resultType = ResourceType.IronIngot;
                return true;
            }
            if (InputType == ResourceType.RawTungsten)
            {
                resultType = ResourceType.TungstenIngot;
                return true;
            }
            if (InputType == ResourceType.Sand)
            {
                resultType = ResourceType.Glass;
                return true;
            }
            if (InputType == ResourceType.IronIngot)
            {
                needsCoal = true;
                resultType = ResourceType.SteelIngot;
                return SecondaryCoalCount > 0;
            }
            return false;
        }

        public void OnFactoryTick(float tickDelta)
        {
            bool changed = false;

            if (_externalFeedTimer > 0f) _externalFeedTimer = Mathf.Max(0f, _externalFeedTimer - tickDelta);
            if (_internalCoalTimer > 0f) _internalCoalTimer = Mathf.Max(0f, _internalCoalTimer - tickDelta);

            // 1. PRIORITY 1 — External Energy (Laser_Node push + adjacent PowerGenerator push + active PowerGenerator pool)
            bool receivedExternal = _externalFeedTimer > 0.01f;
            if (EnergyStored < energyCapacity - 0.5f)
            {
                float need = Mathf.Min(energyCapacity - EnergyStored, EXTERNAL_PULL_PER_TICK);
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
                        receivedExternal = true;
                        _externalFeedTimer = 0.85f;
                        ActivePowerSource = FurnacePowerSource.External;
                        changed = true;
                    }
                }
            }

            // 2. PRIORITY 2 — Internal Coal Fuel (takes over seamlessly whenever external power is absent/insufficient!)
            if (SecondaryCoalCount > 0 && EnergyStored < energyCapacity - 0.5f)
            {
                bool shouldBurnCoal = EnergyStored < FE_PER_TICK ||
                                      (!receivedExternal && EnergyStored <= energyCapacity - INTERNAL_COAL_FE + 0.5f);
                // If smelting IronIngot -> SteelIngot with only 1 Coal left and enough FE already, keep that Coal for the alloy!
                bool reserveLastCoalForSteel = HasInput && InputType == ResourceType.IronIngot && SecondaryCoalCount == 1 && EnergyStored >= FE_PER_TICK;
                if (shouldBurnCoal && !reserveLastCoalForSteel)
                {
                    SecondaryCoalCount--;
                    EnergyStored = Mathf.Min(energyCapacity, EnergyStored + INTERNAL_COAL_FE);
                    _internalCoalTimer = 2.5f;
                    ActivePowerSource = FurnacePowerSource.InternalCoal;
                    SaveSystem.RequestImmediateSave();
                    changed = true;
                }
            }

            // Update active power source status accurately
            if (_externalFeedTimer > 0.01f)
                ActivePowerSource = FurnacePowerSource.External;
            else if (_internalCoalTimer > 0.01f)
                ActivePowerSource = FurnacePowerSource.InternalCoal;
            else if (EnergyStored < FE_PER_TICK)
                ActivePowerSource = FurnacePowerSource.None;

            // 3. Smelting Recipe Resolution & Progress
            if (!TryResolveCurrentRecipe(out ResourceType outType, out bool needsCoal))
            {
                if (SmeltProgress > 0f)
                {
                    SmeltProgress = 0f;
                    changed = true;
                }
                if (changed) OnFurnaceChanged?.Invoke();
                return;
            }

            // Check output slot capacity & type compatibility
            if (OutputCount >= MAX_SLOT_STACK || (OutputCount > 0 && OutputType != outType))
            {
                if (changed) OnFurnaceChanged?.Invoke();
                return;
            }

            // Consume 20 FE per tick while smelting
            if (EnergyStored < FE_PER_TICK)
            {
                if (changed) OnFurnaceChanged?.Invoke();
                return;
            }

            EnergyStored -= FE_PER_TICK;
            SmeltProgress += tickDelta;
            changed = true;

            if (SmeltProgress >= CurrentSmeltDuration - 0.001f)
            {
                SmeltProgress = 0f;
                InputCount--;
                if (needsCoal && SecondaryCoalCount > 0) SecondaryCoalCount--;
                OutputType = outType;
                OutputCount++;
                SaveSystem.RequestImmediateSave();
            }

            if (changed) OnFurnaceChanged?.Invoke();
        }

        public float ReceiveEnergy(float amount)
        {
            if (amount <= 0f || EnergyStored >= energyCapacity) return 0f;
            float add = Mathf.Min(amount, energyCapacity - EnergyStored);
            EnergyStored += add;
            _externalFeedTimer = 0.85f;
            ActivePowerSource = FurnacePowerSource.External;
            OnFurnaceChanged?.Invoke();
            return add;
        }

        public float ExtractEnergy(float maxAmount) => 0f;

        public int AddPrimaryInput(ResourceType type, int amount)
        {
            if (!CanAcceptPrimaryInput(type) || amount <= 0) return 0;
            if (InputCount > 0 && InputType != type) return 0;

            int add = Mathf.Min(MAX_SLOT_STACK - InputCount, amount);
            if (add > 0)
            {
                InputType = type;
                InputCount += add;
                OnFurnaceChanged?.Invoke();
                SaveSystem.RequestImmediateSave();
            }
            return add;
        }

        public int AddSecondaryCoal(int amount)
        {
            if (amount <= 0) return 0;
            int add = Mathf.Min(MAX_SLOT_STACK - SecondaryCoalCount, amount);
            if (add > 0)
            {
                SecondaryCoalCount += add;
                // Ignite 1 Coal immediately if buffer is below threshold and no external power is feeding!
                if (_externalFeedTimer <= 0.05f && EnergyStored < FE_PER_TICK && SecondaryCoalCount > 0)
                {
                    SecondaryCoalCount--;
                    EnergyStored = Mathf.Min(energyCapacity, EnergyStored + INTERNAL_COAL_FE);
                    _internalCoalTimer = 2.5f;
                    ActivePowerSource = FurnacePowerSource.InternalCoal;
                }
                OnFurnaceChanged?.Invoke();
                SaveSystem.RequestImmediateSave();
            }
            return add;
        }

        public int RemovePrimaryInput(int amount, out ResourceType type)
        {
            type = InputType;
            if (amount <= 0 || InputCount <= 0) return 0;
            int taken = Mathf.Min(InputCount, amount);
            InputCount -= taken;
            if (InputCount <= 0) SmeltProgress = 0f;
            OnFurnaceChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public int RemoveSecondaryCoal(int amount)
        {
            if (amount <= 0 || SecondaryCoalCount <= 0) return 0;
            int taken = Mathf.Min(SecondaryCoalCount, amount);
            SecondaryCoalCount -= taken;
            OnFurnaceChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public int RemoveOutput(int amount, out ResourceType type)
        {
            type = OutputType;
            if (amount <= 0 || OutputCount <= 0) return 0;
            int taken = Mathf.Min(OutputCount, amount);
            OutputCount -= taken;
            OnFurnaceChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        // IItemContainer: Pipe_Item inserts raw ore / iron ingot / coal, and extracts finished ingots!
        public bool TryInsertItem(ResourceType type, int amount)
        {
            if (type == ResourceType.Coal)
                return AddSecondaryCoal(amount) > 0;
            if (CanAcceptPrimaryInput(type))
                return AddPrimaryInput(type, amount) > 0;
            return false;
        }

        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            type = OutputType;
            extracted = RemoveOutput(maxAmount, out type);
            return extracted > 0;
        }

        public void RestoreState(float energy, ResourceType inType, int inCount, int coalCount, ResourceType outType, int outCount, float progress)
        {
            EnergyStored = Mathf.Clamp(energy, 0f, energyCapacity);
            InputType = inType;
            InputCount = Mathf.Clamp(inCount, 0, MAX_SLOT_STACK);
            SecondaryCoalCount = Mathf.Clamp(coalCount, 0, MAX_SLOT_STACK);
            OutputType = outType;
            OutputCount = Mathf.Clamp(outCount, 0, MAX_SLOT_STACK);
            SmeltProgress = Mathf.Clamp(progress, 0f, CurrentSmeltDuration);
            OnFurnaceChanged?.Invoke();
        }
    }
}
