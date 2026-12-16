using System;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Early-game Stone Coal Furnace (Build cost: 12 Stone + 4 Wood — ZERO electricity required!):
    /// - Burns Coal / Charcoal (20s), Wood (5s), or Sawdust (4s).
    /// - Smelts in 4.0 seconds (20 ticks on FactoryTickManager at 5 Hz):
    ///     * Copper / CopperDust -> CopperIngot
    ///     * Iron / IronDust     -> IronIngot
    ///     * Sand                -> Glass
    ///     * Wood                -> Charcoal
    /// Inherits FactoryMachineBase (unlimited Network > Sub-Network > Channel routing).
    /// </summary>
    public class CoalFurnace : FactoryMachineBase, IItemContainer
    {
        public const float SMELT_DURATION = 4.0f;
        public const float SAND_SMELT_DURATION = 3.0f;
        public const int MAX_SLOT_STACK = 40;

        public bool HasFuel => FuelCount > 0;
        public ResourceType FuelType { get; private set; } = ResourceType.Coal;
        public int FuelCount { get; private set; }
        public float BurnTimeRemaining { get; private set; }
        public float CurrentFuelDuration { get; private set; } = 20f;
        public float BurnNormalized => CurrentFuelDuration > 0.01f ? Mathf.Clamp01(BurnTimeRemaining / CurrentFuelDuration) : 0f;
        public bool IsBurning => BurnTimeRemaining > 0.01f;
        public override bool IsWorking => IsBurning;

        public bool HasInput => InputCount > 0;
        public ResourceType InputType { get; private set; } = ResourceType.RawCopper;
        public int InputCount { get; private set; }

        public bool HasOutput => OutputCount > 0;
        public ResourceType OutputType { get; private set; } = ResourceType.CopperIngot;
        public int OutputCount { get; private set; }

        public float SmeltProgress { get; private set; }
        public float CurrentSmeltDuration => InputType == ResourceType.Sand ? SAND_SMELT_DURATION : SMELT_DURATION;
        public float SmeltProgressNormalized => Mathf.Clamp01(SmeltProgress / Mathf.Max(0.1f, CurrentSmeltDuration));

        public event Action OnFurnaceChanged;

        protected override void Awake()
        {
            base.Awake();
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.75f, 0f);
            col.size = new Vector3(1.32f, 1.50f, 1.32f);
            gameObject.layer = 0;
            DismantleableBuilding.EnsureOn(gameObject);
            FurnaceVisualIndicator.EnsureOn(gameObject);
        }

        public override string GetMachineDisplayName() => "Four à Charbon";

        public string GetInteractionPrompt()
        {
            string state = IsBurning ? $"Feu {BurnTimeRemaining:F0}s • {Mathf.RoundToInt(SmeltProgressNormalized * 100f)}%" : "Éteint";
            return $"Four à Charbon ({state}) [E / F]";
        }

        public static float GetFuelDuration(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Coal:     return 20f;
                case ResourceType.Charcoal: return 20f;
                case ResourceType.Wood:     return 5f;
                case ResourceType.Sawdust:  return 4f;
                default:                    return 0f;
            }
        }

        public static bool IsFuel(ResourceType type) => GetFuelDuration(type) > 0f;

        public const string TUNGSTEN_TOO_COLD_MSG = "Température insuffisante — Utilisez un Four à Énergie";

        public static string GetInputRejectionReason(ResourceType input)
        {
            if (input == ResourceType.RawTungsten)
                return TUNGSTEN_TOO_COLD_MSG;
            return null;
        }

        public static bool TryGetSmeltResult(ResourceType input, out ResourceType output)
        {
            switch (input)
            {
                case ResourceType.RawCopper:
                case ResourceType.CopperDust:
                    output = ResourceType.CopperIngot; return true;
                case ResourceType.RawIron:
                case ResourceType.IronDust:
                    output = ResourceType.IronIngot; return true;
                case ResourceType.Sand:
                    output = ResourceType.Glass; return true;
                case ResourceType.Wood:
                    output = ResourceType.Charcoal; return true;
                default:
                    output = ResourceType.CopperIngot; return false;
            }
        }

        public override void OnFactoryTick(float tickDelta)
        {
            bool changed = false;

            if (BurnTimeRemaining > 0f)
            {
                BurnTimeRemaining = Mathf.Max(0f, BurnTimeRemaining - tickDelta);
                changed = true;
            }

            ResourceType outType = ResourceType.CopperIngot;
            bool canSmelt = InputCount > 0 && TryGetSmeltResult(InputType, out outType)
                            && OutputCount < MAX_SLOT_STACK && (OutputCount == 0 || OutputType == outType);

            if (!canSmelt)
            {
                if (SmeltProgress > 0f)
                {
                    SmeltProgress = 0f;
                    changed = true;
                }
                if (changed) OnFurnaceChanged?.Invoke();
                return;
            }

            // Ignite next fuel piece automatically if needed
            if (BurnTimeRemaining <= 0.01f && FuelCount > 0)
            {
                float dur = GetFuelDuration(FuelType);
                if (dur > 0f)
                {
                    FuelCount--;
                    CurrentFuelDuration = dur;
                    BurnTimeRemaining = dur;
                    changed = true;
                    SaveSystem.RequestImmediateSave();
                }
            }

            if (BurnTimeRemaining > 0.01f)
            {
                SmeltProgress += tickDelta;
                changed = true;
                if (SmeltProgress >= CurrentSmeltDuration - 0.001f)
                {
                    SmeltProgress = 0f;
                    InputCount--;
                    OutputType = outType;
                    OutputCount++;
                    SaveSystem.RequestImmediateSave();
                }
            }

            if (changed) OnFurnaceChanged?.Invoke();
        }

        public int AddFuel(ResourceType type, int amount)
        {
            if (!IsFuel(type) || amount <= 0) return 0;
            if (FuelCount > 0 && FuelType != type) return 0;
            int add = Mathf.Min(MAX_SLOT_STACK - FuelCount, amount);
            if (add > 0)
            {
                FuelType = type;
                FuelCount += add;
                OnFurnaceChanged?.Invoke();
                SaveSystem.RequestImmediateSave();
            }
            return add;
        }

        public int RemoveFuel(int amount, out ResourceType type)
        {
            type = FuelType;
            if (amount <= 0 || FuelCount <= 0) return 0;
            int taken = Mathf.Min(FuelCount, amount);
            FuelCount -= taken;
            OnFurnaceChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public int AddInput(ResourceType type, int amount)
        {
            return TryAddInputWithFeedback(type, amount, out _);
        }

        public int TryAddInputWithFeedback(ResourceType type, int amount, out string errorMsg)
        {
            errorMsg = GetInputRejectionReason(type);
            if (!string.IsNullOrEmpty(errorMsg)) return 0;
            if (!TryGetSmeltResult(type, out _) || amount <= 0) return 0;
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

        public int RemoveInput(int amount, out ResourceType type)
        {
            type = InputType;
            if (amount <= 0 || InputCount <= 0) return 0;
            int taken = Mathf.Min(InputCount, amount);
            InputCount -= taken;
            if (InputCount == 0) SmeltProgress = 0f;
            OnFurnaceChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public int CollectOutput(int amount, out ResourceType type)
        {
            type = OutputType;
            if (amount <= 0 || OutputCount <= 0) return 0;
            int taken = Mathf.Min(OutputCount, amount);
            OutputCount -= taken;
            OnFurnaceChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public bool TryInsertItem(ResourceType type, int amount)
        {
            if (amount <= 0) return false;
            // Pure fuel items (Coal, Charcoal, Sawdust) always go to fuel slot
            if (type == ResourceType.Coal || type == ResourceType.Charcoal || type == ResourceType.Sawdust)
                return AddFuel(type, amount) > 0;
            // Smeltable ores/sand go to input slot; Wood prefers input if fuel already stocked else fuel
            if (type == ResourceType.Wood && FuelCount < 4)
                return AddFuel(type, amount) > 0;
            if (TryGetSmeltResult(type, out _))
                return AddInput(type, amount) > 0;
            if (IsFuel(type))
                return AddFuel(type, amount) > 0;
            return false;
        }

        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            extracted = CollectOutput(maxAmount, out type);
            return extracted > 0;
        }

        public void RestoreState(ResourceType fuelType, int fuelCount, float burnRemaining, ResourceType inType, int inCount, ResourceType outType, int outCount, float progress)
        {
            FuelType = IsFuel(fuelType) ? fuelType : ResourceType.Coal;
            FuelCount = Mathf.Clamp(fuelCount, 0, MAX_SLOT_STACK);
            CurrentFuelDuration = Mathf.Max(4f, GetFuelDuration(FuelType));
            BurnTimeRemaining = Mathf.Clamp(burnRemaining, 0f, CurrentFuelDuration);
            InputType = TryGetSmeltResult(inType, out _) ? inType : ResourceType.RawCopper;
            InputCount = Mathf.Clamp(inCount, 0, MAX_SLOT_STACK);
            OutputType = outType;
            OutputCount = Mathf.Clamp(outCount, 0, MAX_SLOT_STACK);
            SmeltProgress = Mathf.Clamp(progress, 0f, CurrentSmeltDuration);
            OnFurnaceChanged?.Invoke();
        }
    }
}
