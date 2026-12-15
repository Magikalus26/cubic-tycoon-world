using System;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Create-inspired Automatic Wood Sawmill (cost: 25 Wood + 15 IronIngot + 5 SteelIngot):
    /// Consumes 15 FE/t on FactoryTickManager (5 Hz) and automatically generates 2 Wood every 3.0 seconds
    /// into its internal buffer (extractable via Pipe_Item Orange or player click).
    /// </summary>
    public class AutoSawmill : MonoBehaviour, IFactoryTickable, IEnergyContainer, IItemContainer
    {
        public const float FE_PER_TICK = 15f;
        public const float CYCLE_DURATION = 3.0f;
        public const int WOOD_PER_CYCLE = 2;
        public const int MAX_WOOD_BUFFER = 40;

        public float energyCapacity = 2000f;
        public Transform sawBlade;

        public float EnergyStored { get; private set; }
        public float EnergyCapacity => energyCapacity;
        public bool CanReceiveEnergy => EnergyStored < energyCapacity - 0.01f;
        public bool CanExtractEnergy => false;

        public int WoodStored { get; private set; }
        public float Progress { get; private set; }
        public float ProgressNormalized => Mathf.Clamp01(Progress / CYCLE_DURATION);
        public bool IsRunning => EnergyStored >= FE_PER_TICK && WoodStored < MAX_WOOD_BUFFER;

        public event Action OnSawmillChanged;

        private void Awake()
        {
            if (sawBlade == null)
                sawBlade = FindChildRecursive(transform, "SawBlade");

            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.75f, 0f);
            col.size = new Vector3(1.82f, 1.50f, 1.82f);
            gameObject.layer = 0;
            NetworkNodeComponent.EnsureOn(gameObject);
        }

        private void OnEnable() => FactoryTickManager.Register(this);
        private void OnDisable() => FactoryTickManager.Unregister(this);

        private void Update()
        {
            if (GetComponent<MachineWorkingAnimator>() != null) return;
            if (sawBlade != null && IsRunning)
                sawBlade.Rotate(Vector3.right, 340f * Time.deltaTime, Space.Self);
        }

        public string GetInteractionPrompt()
        {
            return $"Scie Forestière ({Mathf.RoundToInt(EnergyStored)} FE • Bois: {WoodStored}/{MAX_WOOD_BUFFER}) [F / Clic]";
        }

        public void OnFactoryTick(float tickDelta)
        {
            if (WoodStored >= MAX_WOOD_BUFFER || EnergyStored < FE_PER_TICK)
                return;

            EnergyStored -= FE_PER_TICK;
            Progress += tickDelta;
            if (Progress >= CYCLE_DURATION - 0.001f)
            {
                Progress = 0f;
                WoodStored = Mathf.Min(MAX_WOOD_BUFFER, WoodStored + WOOD_PER_CYCLE);
                SaveSystem.RequestImmediateSave();
            }
            OnSawmillChanged?.Invoke();
        }

        public float ReceiveEnergy(float amount)
        {
            if (amount <= 0f || EnergyStored >= energyCapacity) return 0f;
            float add = Mathf.Min(amount, energyCapacity - EnergyStored);
            EnergyStored += add;
            OnSawmillChanged?.Invoke();
            return add;
        }

        public float ExtractEnergy(float maxAmount) => 0f;

        public int CollectWood(int maxAmount)
        {
            if (maxAmount <= 0 || WoodStored <= 0) return 0;
            int taken = Mathf.Min(WoodStored, maxAmount);
            WoodStored -= taken;
            OnSawmillChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public bool TryInsertItem(ResourceType type, int amount) => false;

        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            type = ResourceType.Wood;
            extracted = CollectWood(maxAmount);
            return extracted > 0;
        }

        public void RestoreState(float energy, int wood, float progress)
        {
            EnergyStored = Mathf.Clamp(energy, 0f, energyCapacity);
            WoodStored = Mathf.Clamp(wood, 0, MAX_WOOD_BUFFER);
            Progress = Mathf.Clamp(progress, 0f, CYCLE_DURATION);
            OnSawmillChanged?.Invoke();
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
