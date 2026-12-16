using System;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Industrial Electric Furnace (cost: 20 Stone + 15 Copper + 10 Iron):
    /// Consumes 20 FE/t for 3.0 seconds (15 ticks at 5 Hz = 300 FE) per ingot:
    /// - 1 Copper -> 1 CopperIngot
    /// - 1 Iron -> 1 IronIngot
    /// - 1 IronIngot + 1 Coal (secondary slot) -> 1 SteelIngot
    /// Integrates seamlessly with Pipe_Energy (FE input) & Pipe_Item (ore/coal input, ingot output).
    /// </summary>
    public class ElectricFurnace : MonoBehaviour, IFactoryTickable, IEnergyContainer, IItemContainer
    {
        public const float FE_PER_TICK = 20f;
        public const float SMELT_DURATION = 3.0f; // 15 ticks at 5 Hz
        public const float SAND_SMELT_DURATION = 1.5f; // Fast glass smelting (1.5s)
        public const float TUNGSTEN_SMELT_DURATION = 5.0f; // High-temperature tungsten smelting (5.0s = 25 ticks)
        public const int MAX_SLOT_STACK = 20;

        public float energyCapacity = 2000f;

        public float EnergyStored { get; private set; }
        public float EnergyCapacity => energyCapacity;
        public bool CanReceiveEnergy => EnergyStored < energyCapacity - 0.01f;
        public bool CanExtractEnergy => false;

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

        public string GetInteractionPrompt()
        {
            int fe = Mathf.RoundToInt(EnergyStored);
            int pct = Mathf.RoundToInt(SmeltProgressNormalized * 100f);
            return $"Four à Énergie ({fe}/{energyCapacity:0} FE • {pct}%) [F / Clic]";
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
            if (!TryResolveCurrentRecipe(out ResourceType outType, out bool needsCoal))
            {
                if (SmeltProgress > 0f)
                {
                    SmeltProgress = 0f;
                    OnFurnaceChanged?.Invoke();
                }
                return;
            }

            // Check output slot capacity & type compatibility
            if (OutputCount >= MAX_SLOT_STACK || (OutputCount > 0 && OutputType != outType))
                return;

            // Consume 20 FE per tick while smelting
            if (EnergyStored < FE_PER_TICK)
                return;

            EnergyStored -= FE_PER_TICK;
            SmeltProgress += tickDelta;

            if (SmeltProgress >= CurrentSmeltDuration - 0.001f)
            {
                SmeltProgress = 0f;
                InputCount--;
                if (needsCoal) SecondaryCoalCount--;
                OutputType = outType;
                OutputCount++;
                SaveSystem.RequestImmediateSave();
            }

            OnFurnaceChanged?.Invoke();
        }

        public float ReceiveEnergy(float amount)
        {
            if (amount <= 0f || EnergyStored >= energyCapacity) return 0f;
            float add = Mathf.Min(amount, energyCapacity - EnergyStored);
            EnergyStored += add;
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
