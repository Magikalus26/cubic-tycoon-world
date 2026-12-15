using System;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Mekanism-inspired Industrial Ore Crusher (cost: 20 IronIngot + 10 CopperIngot + 5 SteelIngot):
    /// Consumes 25 FE/t for 2.5 seconds to double raw ores into dusts:
    /// - 1 Copper -> 2 CopperDust (smelts into 2 CopperIngots in ElectricFurnace!)
    /// - 1 Iron   -> 2 IronDust   (smelts into 2 IronIngots in ElectricFurnace!)
    /// Spins RollerA & RollerB visibly while crushing and connects cleanly to Pipe_Energy & Pipe_Item.
    /// </summary>
    public class OreCrusher : MonoBehaviour, IFactoryTickable, IEnergyContainer, IItemContainer
    {
        public const float FE_PER_TICK = 25f;
        public const float CRUSH_DURATION = 2.5f;
        public const int MAX_SLOT_STACK = 40;

        public float energyCapacity = 2000f;
        public Transform rollerA;
        public Transform rollerB;

        public float EnergyStored { get; private set; }
        public float EnergyCapacity => energyCapacity;
        public bool CanReceiveEnergy => EnergyStored < energyCapacity - 0.01f;
        public bool CanExtractEnergy => false;

        public bool HasInput => InputCount > 0;
        public ResourceType InputType { get; private set; } = ResourceType.RawCopper;
        public int InputCount { get; private set; }

        public bool HasOutput => OutputCount > 0;
        public ResourceType OutputType { get; private set; } = ResourceType.CopperDust;
        public int OutputCount { get; private set; }

        public float CrushProgress { get; private set; }
        public float CrushProgressNormalized => Mathf.Clamp01(CrushProgress / CRUSH_DURATION);
        public bool IsCrushing => HasInput && EnergyStored >= FE_PER_TICK && TryGetOutputFor(InputType, out ResourceType o) && (OutputCount == 0 || OutputType == o) && OutputCount <= MAX_SLOT_STACK - 2;

        public event Action OnCrusherChanged;

        private void Awake()
        {
            if (rollerA == null) rollerA = FindChildRecursive(transform, "RollerA");
            if (rollerB == null) rollerB = FindChildRecursive(transform, "RollerB");

            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.80f, 0f);
            col.size = new Vector3(1.42f, 1.60f, 1.42f);
            gameObject.layer = 0;
            NetworkNodeComponent.EnsureOn(gameObject);
        }

        private void OnEnable() => FactoryTickManager.Register(this);
        private void OnDisable() => FactoryTickManager.Unregister(this);

        private void Update()
        {
            if (!IsCrushing || GetComponent<MachineWorkingAnimator>() != null) return;
            float delta = 260f * Time.deltaTime;
            if (rollerA != null) rollerA.Rotate(Vector3.forward, delta, Space.Self);
            if (rollerB != null) rollerB.Rotate(Vector3.forward, -delta, Space.Self);
        }

        public string GetInteractionPrompt()
        {
            int pct = Mathf.RoundToInt(CrushProgressNormalized * 100f);
            return $"Broyeur x2 ({Mathf.RoundToInt(EnergyStored)}/{energyCapacity:0} FE • {pct}%) [F / Clic]";
        }

        public static bool TryGetOutputFor(ResourceType input, out ResourceType dustOut)
        {
            if (input == ResourceType.RawCopper) { dustOut = ResourceType.CopperDust; return true; }
            if (input == ResourceType.RawIron)   { dustOut = ResourceType.IronDust;   return true; }
            dustOut = ResourceType.CopperDust;
            return false;
        }

        public void OnFactoryTick(float tickDelta)
        {
            if (!HasInput || !TryGetOutputFor(InputType, out ResourceType outDust))
            {
                if (CrushProgress > 0f) { CrushProgress = 0f; OnCrusherChanged?.Invoke(); }
                return;
            }

            if (OutputCount > MAX_SLOT_STACK - 2 || (OutputCount > 0 && OutputType != outDust))
                return;

            if (EnergyStored < FE_PER_TICK)
                return;

            EnergyStored -= FE_PER_TICK;
            CrushProgress += tickDelta;

            if (CrushProgress >= CRUSH_DURATION - 0.001f)
            {
                CrushProgress = 0f;
                InputCount--;
                OutputType = outDust;
                OutputCount += 2; // 1 Raw Ore -> 2 Dusts (2x Ore Doubling!)
                SaveSystem.RequestImmediateSave();
            }
            OnCrusherChanged?.Invoke();
        }

        public float ReceiveEnergy(float amount)
        {
            if (amount <= 0f || EnergyStored >= energyCapacity) return 0f;
            float add = Mathf.Min(amount, energyCapacity - EnergyStored);
            EnergyStored += add;
            OnCrusherChanged?.Invoke();
            return add;
        }

        public float ExtractEnergy(float maxAmount) => 0f;

        public int AddInput(ResourceType type, int amount)
        {
            if (!TryGetOutputFor(type, out _) || amount <= 0) return 0;
            if (InputCount > 0 && InputType != type) return 0;
            int add = Mathf.Min(MAX_SLOT_STACK - InputCount, amount);
            if (add > 0)
            {
                InputType = type;
                InputCount += add;
                OnCrusherChanged?.Invoke();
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
            if (InputCount <= 0) CrushProgress = 0f;
            OnCrusherChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public int RemoveOutput(int amount, out ResourceType type)
        {
            type = OutputType;
            if (amount <= 0 || OutputCount <= 0) return 0;
            int taken = Mathf.Min(OutputCount, amount);
            OutputCount -= taken;
            OnCrusherChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public bool TryInsertItem(ResourceType type, int amount) => AddInput(type, amount) > 0;
        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            extracted = RemoveOutput(maxAmount, out type);
            return extracted > 0;
        }

        public void RestoreState(float energy, ResourceType inType, int inCount, ResourceType outType, int outCount, float progress)
        {
            EnergyStored = Mathf.Clamp(energy, 0f, energyCapacity);
            InputType = inType;
            InputCount = Mathf.Clamp(inCount, 0, MAX_SLOT_STACK);
            OutputType = outType;
            OutputCount = Mathf.Clamp(outCount, 0, MAX_SLOT_STACK);
            CrushProgress = Mathf.Clamp(progress, 0f, CRUSH_DURATION);
            OnCrusherChanged?.Invoke();
        }

        private static Transform FindChildRecursive(Transform root, string name)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (c.name.Equals(name, StringComparison.OrdinalIgnoreCase) || c.name.EndsWith("_" + name))
                    return c;
                Transform f = FindChildRecursive(c, name);
                if (f != null) return f;
            }
            return null;
        }
    }
}
