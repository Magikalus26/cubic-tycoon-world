using System;
using UnityEngine;

namespace CubicTycoon
{
    public enum StoneCutterMode
    {
        StoneBricks = 0, // 1 Stone      -> 2 StoneBrick
        Gravel = 1,      // 1 Stone      -> 2 Gravel
        Sand = 2,        // 1 Stone      -> 2 Sand
        SteelPlates = 3  // 2 SteelIngot -> 4 SteelPlate
    }

    /// <summary>
    /// Precision Industrial Stone & Plate Cutter (Build cost: 15 Stone + 8 IronIngot + 2 CopperIngot):
    /// - Consumes 12 FE/t for 2.0s cutting (10 ticks at 5 Hz):
    ///     * Mode 0: 1 Stone      -> 2 StoneBrick
    ///     * Mode 1: 1 Stone      -> 2 Gravel
    ///     * Mode 2: 1 Stone      -> 2 Sand (smelts into Glass in CoalFurnace!)
    ///     * Mode 3: 2 SteelIngot -> 4 SteelPlate
    /// - Spins its child DiamondBlade during active cutting.
    /// Inherits FactoryMachineBase (unlimited Network > Sub-Network > Channel routing).
    /// </summary>
    public class StoneCutter : FactoryMachineBase, IEnergyContainer, IItemContainer
    {
        public const float FE_PER_TICK = 12f;
        public const float CUT_DURATION = 2.0f;
        public const int MAX_SLOT_STACK = 64;

        public float energyCapacity = 2400f;
        public Transform diamondBladeTransform;

        public float EnergyStored { get; private set; }
        public float EnergyCapacity => energyCapacity;
        public bool CanReceiveEnergy => EnergyStored < energyCapacity - 0.01f;
        public bool CanExtractEnergy => false;

        public StoneCutterMode Mode { get; private set; } = StoneCutterMode.StoneBricks;
        public ResourceType InputType { get; private set; } = ResourceType.Stone;
        public int InputCount { get; private set; }

        public ResourceType OutputType { get; private set; } = ResourceType.StoneBrick;
        public int OutputCount { get; private set; }

        public float CutProgress { get; private set; }
        private bool _isWorking;
        public override bool IsWorking => _isWorking;
        public float CutProgressNormalized => Mathf.Clamp01(CutProgress / CUT_DURATION);

        public event Action OnCutterChanged;

        protected override void Awake()
        {
            base.Awake();
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.65f, 0f);
            col.size = new Vector3(1.42f, 1.30f, 1.22f);
            gameObject.layer = 0;

            if (diamondBladeTransform == null)
                diamondBladeTransform = FindChildRecursive(transform, "DiamondBlade");

            DismantleableBuilding.EnsureOn(gameObject);
        }

        private void Update()
        {
            if (WorkingAnimator != null) return;
            if (diamondBladeTransform != null && _isWorking)
            {
                diamondBladeTransform.Rotate(Vector3.right, 760f * Time.deltaTime, Space.Self);
            }
        }

        public override string GetMachineDisplayName() => "Tailleuse de Pierre";

        public static void GetModeRecipe(StoneCutterMode mode, out ResourceType reqIn, out int reqQty, out ResourceType outRes, out int outQty)
        {
            switch (mode)
            {
                case StoneCutterMode.Gravel:
                    reqIn = ResourceType.Stone; reqQty = 1; outRes = ResourceType.Gravel; outQty = 2; return;
                case StoneCutterMode.Sand:
                    reqIn = ResourceType.Stone; reqQty = 1; outRes = ResourceType.Sand; outQty = 2; return;
                case StoneCutterMode.SteelPlates:
                    reqIn = ResourceType.SteelIngot; reqQty = 2; outRes = ResourceType.SteelPlate; outQty = 4; return;
                default:
                    reqIn = ResourceType.Stone; reqQty = 1; outRes = ResourceType.StoneBrick; outQty = 2; return;
            }
        }

        public static string GetModeLabel(StoneCutterMode mode)
        {
            switch (mode)
            {
                case StoneCutterMode.Gravel:      return "Gravier";
                case StoneCutterMode.Sand:        return "Sable";
                case StoneCutterMode.SteelPlates: return "Plaques Acier";
                default:                          return "Briques";
            }
        }

        public string GetInteractionPrompt()
        {
            return $"Tailleuse de Pierre ({GetModeLabel(Mode)} • {Mathf.RoundToInt(EnergyStored)} FE) [E / F]";
        }

        public void SetMode(StoneCutterMode newMode)
        {
            if (Mode == newMode) return;
            Mode = newMode;
            CutProgress = 0f;
            OnCutterChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
        }

        public override void OnFactoryTick(float tickDelta)
        {
            GetModeRecipe(Mode, out ResourceType reqIn, out int reqQty, out ResourceType outRes, out int outQty);

            bool validIn = InputCount >= reqQty && InputType == reqIn;
            bool hasRoom = (OutputCount == 0 || OutputType == outRes) && (OutputCount + outQty <= MAX_SLOT_STACK);

            if (!validIn || !hasRoom || EnergyStored < FE_PER_TICK)
            {
                _isWorking = false;
                if (!validIn && CutProgress > 0f)
                {
                    CutProgress = 0f;
                    OnCutterChanged?.Invoke();
                }
                return;
            }

            _isWorking = true;
            EnergyStored -= FE_PER_TICK;
            CutProgress += tickDelta;

            if (CutProgress >= CUT_DURATION - 0.001f)
            {
                CutProgress = 0f;
                InputCount -= reqQty;
                OutputType = outRes;
                OutputCount += outQty;
                SaveSystem.RequestImmediateSave();
            }

            OnCutterChanged?.Invoke();
        }

        public float ReceiveEnergy(float amount)
        {
            if (amount <= 0f || EnergyStored >= energyCapacity) return 0f;
            float add = Mathf.Min(amount, energyCapacity - EnergyStored);
            EnergyStored += add;
            OnCutterChanged?.Invoke();
            return add;
        }

        public float ExtractEnergy(float maxAmount) => 0f;

        public int AddInput(ResourceType type, int amount)
        {
            if ((type != ResourceType.Stone && type != ResourceType.SteelIngot) || amount <= 0) return 0;
            if (InputCount > 0 && InputType != type) return 0;

            // Auto-switch to SteelPlates mode if player/network deposits SteelIngot!
            if (type == ResourceType.SteelIngot && Mode != StoneCutterMode.SteelPlates)
                Mode = StoneCutterMode.SteelPlates;
            else if (type == ResourceType.Stone && Mode == StoneCutterMode.SteelPlates)
                Mode = StoneCutterMode.StoneBricks;

            int add = Mathf.Min(MAX_SLOT_STACK - InputCount, amount);
            if (add > 0)
            {
                InputType = type;
                InputCount += add;
                OnCutterChanged?.Invoke();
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
            if (InputCount == 0) CutProgress = 0f;
            OnCutterChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public int CollectOutput(int amount, out ResourceType type)
        {
            type = OutputType;
            if (amount <= 0 || OutputCount <= 0) return 0;
            int taken = Mathf.Min(OutputCount, amount);
            OutputCount -= taken;
            OnCutterChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public bool TryInsertItem(ResourceType type, int amount)
        {
            if (amount <= 0) return false;
            GetModeRecipe(Mode, out ResourceType reqIn, out _, out _, out _);
            if (type != reqIn && type != ResourceType.Stone && type != ResourceType.SteelIngot) return false;
            return AddInput(type, amount) > 0;
        }

        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            extracted = CollectOutput(maxAmount, out type);
            return extracted > 0;
        }

        public void RestoreState(float energy, int modeIdx, ResourceType inType, int inCount, ResourceType outType, int outCount, float progress)
        {
            EnergyStored = Mathf.Clamp(energy, 0f, energyCapacity);
            Mode = (StoneCutterMode)Mathf.Clamp(modeIdx, 0, 3);
            InputType = inType == ResourceType.SteelIngot ? ResourceType.SteelIngot : ResourceType.Stone;
            InputCount = Mathf.Clamp(inCount, 0, MAX_SLOT_STACK);
            OutputType = outType;
            OutputCount = Mathf.Clamp(outCount, 0, MAX_SLOT_STACK);
            CutProgress = Mathf.Clamp(progress, 0f, CUT_DURATION);
            OnCutterChanged?.Invoke();
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (c.name == targetName) return c;
                Transform found = FindChildRecursive(c, targetName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
