using System;
using UnityEngine;

namespace CubicTycoon
{
    public enum WoodCutterMode
    {
        Planks = 0, // 1 Wood -> 4 WoodPlank + 1 Sawdust
        Beams = 1   // 2 Wood -> 1 ReinforcedBeam
    }

    /// <summary>
    /// Workshop Wood Cutter (Build cost: 15 Wood + 8 IronIngot):
    /// - Consumes 10 FE/t for fast 2.0s cutting (OR operates manually/slowly in 5.0s without power!).
    /// - Mode 0 (Planches): 1 Wood -> 4 WoodPlank + 1 Sawdust
    /// - Mode 1 (Poutres) : 2 Wood -> 1 ReinforcedBeam
    /// - Spins its child CircularSawBlade during active cutting.
    /// Inherits FactoryMachineBase (unlimited Network > Sub-Network > Channel routing).
    /// </summary>
    public class WoodCutter : FactoryMachineBase, IEnergyContainer, IItemContainer
    {
        public const float FE_PER_TICK = 10f;
        public const float POWERED_DURATION = 2.0f;
        public const float MANUAL_DURATION = 5.0f;
        public const int MAX_SLOT_STACK = 64;

        public float energyCapacity = 2000f;
        public Transform sawBladeTransform;

        public float EnergyStored { get; private set; }
        public float EnergyCapacity => energyCapacity;
        public bool CanReceiveEnergy => EnergyStored < energyCapacity - 0.01f;
        public bool CanExtractEnergy => false;

        public WoodCutterMode Mode { get; private set; } = WoodCutterMode.Planks;
        public int InputWoodCount { get; private set; }

        public ResourceType PrimaryOutputType => Mode == WoodCutterMode.Planks ? ResourceType.WoodPlank : ResourceType.ReinforcedBeam;
        public ResourceType StoredPrimaryType { get; private set; } = ResourceType.WoodPlank;
        public int PrimaryOutputCount { get; private set; }
        public int SawdustOutputCount { get; private set; }

        public float CraftProgress { get; private set; }
        public bool IsPoweredActive { get; private set; }
        private bool _isWorking;
        public override bool IsWorking => _isWorking;
        public override float WorkIntensity => IsPoweredActive ? 1.25f : 0.55f;
        public float CraftProgressNormalized => Mathf.Clamp01(CraftProgress / POWERED_DURATION);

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

            if (sawBladeTransform == null)
                sawBladeTransform = FindChildRecursive(transform, "CircularSawBlade");

            DismantleableBuilding.EnsureOn(gameObject);
        }

        private void Update()
        {
            if (WorkingAnimator != null) return;
            if (sawBladeTransform != null && _isWorking)
            {
                float rpm = IsPoweredActive ? 680f : 240f;
                sawBladeTransform.Rotate(Vector3.right, rpm * Time.deltaTime, Space.Self);
            }
        }

        public override string GetMachineDisplayName() => "Tailleuse de Bois";

        public string GetInteractionPrompt()
        {
            string modeTxt = Mode == WoodCutterMode.Planks ? "Planches" : "Poutres";
            string pwrTxt = EnergyStored >= FE_PER_TICK ? $"{Mathf.RoundToInt(EnergyStored)} FE" : "Manuel";
            return $"Tailleuse de Bois ({modeTxt} • {pwrTxt}) [E / F]";
        }

        public void SetMode(WoodCutterMode newMode)
        {
            if (Mode == newMode) return;
            Mode = newMode;
            CraftProgress = 0f;
            OnCutterChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
        }

        public override void OnFactoryTick(float tickDelta)
        {
            int requiredWood = Mode == WoodCutterMode.Planks ? 1 : 2;
            ResourceType targetOut = PrimaryOutputType;
            int outYield = Mode == WoodCutterMode.Planks ? 4 : 1;

            bool hasRoom = (PrimaryOutputCount == 0 || StoredPrimaryType == targetOut) &&
                           (PrimaryOutputCount + outYield <= MAX_SLOT_STACK) &&
                           (Mode != WoodCutterMode.Planks || SawdustOutputCount < MAX_SLOT_STACK);

            if (InputWoodCount < requiredWood || !hasRoom)
            {
                _isWorking = false;
                IsPoweredActive = false;
                if (CraftProgress > 0f)
                {
                    CraftProgress = 0f;
                    OnCutterChanged?.Invoke();
                }
                return;
            }

            _isWorking = true;
            if (EnergyStored >= FE_PER_TICK)
            {
                EnergyStored -= FE_PER_TICK;
                IsPoweredActive = true;
                CraftProgress += tickDelta; // 2.0s at 10 FE/t
            }
            else
            {
                IsPoweredActive = false;
                CraftProgress += tickDelta * (POWERED_DURATION / MANUAL_DURATION); // 5.0s manual mode
            }

            if (CraftProgress >= POWERED_DURATION - 0.001f)
            {
                CraftProgress = 0f;
                InputWoodCount -= requiredWood;
                StoredPrimaryType = targetOut;
                PrimaryOutputCount += outYield;
                if (Mode == WoodCutterMode.Planks)
                {
                    SawdustOutputCount = Mathf.Min(MAX_SLOT_STACK, SawdustOutputCount + 1);
                }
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

        public int AddWood(int amount)
        {
            if (amount <= 0) return 0;
            int add = Mathf.Min(MAX_SLOT_STACK - InputWoodCount, amount);
            if (add > 0)
            {
                InputWoodCount += add;
                OnCutterChanged?.Invoke();
                SaveSystem.RequestImmediateSave();
            }
            return add;
        }

        public int RemoveWood(int amount)
        {
            if (amount <= 0 || InputWoodCount <= 0) return 0;
            int taken = Mathf.Min(InputWoodCount, amount);
            InputWoodCount -= taken;
            OnCutterChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public int CollectPrimaryOutput(int amount, out ResourceType type)
        {
            type = StoredPrimaryType;
            if (amount <= 0 || PrimaryOutputCount <= 0) return 0;
            int taken = Mathf.Min(PrimaryOutputCount, amount);
            PrimaryOutputCount -= taken;
            OnCutterChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public int CollectSawdust(int amount)
        {
            if (amount <= 0 || SawdustOutputCount <= 0) return 0;
            int taken = Mathf.Min(SawdustOutputCount, amount);
            SawdustOutputCount -= taken;
            OnCutterChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public bool TryInsertItem(ResourceType type, int amount)
        {
            if (type != ResourceType.Wood || amount <= 0) return false;
            return AddWood(amount) > 0;
        }

        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            if (PrimaryOutputCount > 0)
            {
                extracted = CollectPrimaryOutput(maxAmount, out type);
                return extracted > 0;
            }
            if (SawdustOutputCount > 0)
            {
                type = ResourceType.Sawdust;
                extracted = CollectSawdust(maxAmount);
                return extracted > 0;
            }
            type = ResourceType.WoodPlank;
            extracted = 0;
            return false;
        }

        public void RestoreState(float energy, int modeIdx, int woodIn, ResourceType primaryType, int primaryCount, int sawdustCount, float progress)
        {
            EnergyStored = Mathf.Clamp(energy, 0f, energyCapacity);
            Mode = modeIdx == 1 ? WoodCutterMode.Beams : WoodCutterMode.Planks;
            InputWoodCount = Mathf.Clamp(woodIn, 0, MAX_SLOT_STACK);
            StoredPrimaryType = primaryType == ResourceType.ReinforcedBeam ? ResourceType.ReinforcedBeam : ResourceType.WoodPlank;
            PrimaryOutputCount = Mathf.Clamp(primaryCount, 0, MAX_SLOT_STACK);
            SawdustOutputCount = Mathf.Clamp(sawdustCount, 0, MAX_SLOT_STACK);
            CraftProgress = Mathf.Clamp(progress, 0f, POWERED_DURATION);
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
