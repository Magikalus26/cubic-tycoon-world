using System;
using System.Collections.Generic;
using UnityEngine;

namespace CubicTycoon
{
    public enum GeneratorKind
    {
        Coal = 0,       // 40 FE/t while burning Coal (15s per Coal)
        Solar = 1,      // 15 FE/t continuous free
        Wind = 2,       // 25 FE/t continuous free + spinning RotorBlades
        WaterWheel = 3  // 35 FE/t continuous free in/near water + spinning WheelRotor
    }

    /// <summary>
    /// Industrial FE Power Generator (Coal 40 FE/t, Solar 15 FE/t, Wind 25 FE/t).
    /// Ticks cleanly at 5 Hz on FactoryTickManager (0.2s/tick).
    /// Stores up to 2000 FE and pushes energy automatically to adjacent IEnergyContainers or Energy Pipes.
    /// Coal Generator also implements IItemContainer so Pipe_Item can auto-feed Coal!
    /// </summary>
    public class PowerGenerator : MonoBehaviour, IFactoryTickable, IEnergyContainer, IItemContainer
    {
        public static readonly List<PowerGenerator> ActiveGenerators = new List<PowerGenerator>(32);

        public GeneratorKind generatorKind = GeneratorKind.Coal;
        public float energyCapacity = 2000f;
        public float coalBurnDurationSeconds = 15f;
        public int maxCoalBuffer = 20;

        [Header("Wind Rotor Visual (Optional)")]
        public Transform rotorBlades;
        [SerializeField] private float rotorSpinSpeed = 145f;

        public float EnergyStored { get; private set; }
        public float EnergyCapacity => energyCapacity;
        public bool CanReceiveEnergy => false;
        public bool CanExtractEnergy => EnergyStored > 0.01f;

        public int CoalStored { get; private set; }
        public float BurnTimeRemaining { get; private set; }
        public bool IsGenerating =>
            generatorKind == GeneratorKind.Solar ||
            generatorKind == GeneratorKind.Wind ||
            generatorKind == GeneratorKind.WaterWheel ||
            BurnTimeRemaining > 0f;

        public float ProductionPerTick => GetFePerTick(generatorKind);

        public event Action OnGeneratorChanged;

        private readonly Collider[] _adjHits = new Collider[12];

        private void Awake()
        {
            if (rotorBlades == null && generatorKind == GeneratorKind.Wind)
                rotorBlades = FindChildRecursive(transform, "RotorBlades");
            else if (rotorBlades == null && generatorKind == GeneratorKind.WaterWheel)
                rotorBlades = FindChildRecursive(transform, "WheelRotor");
            EnsureBoxCollider();
        }

        private void OnEnable()
        {
            if (!ActiveGenerators.Contains(this)) ActiveGenerators.Add(this);
            FactoryTickManager.Register(this);
        }

        private void OnDisable()
        {
            ActiveGenerators.Remove(this);
            FactoryTickManager.Unregister(this);
        }

        private void Update()
        {
            if (GetComponent<MachineWorkingAnimator>() != null) return;
            // Lightweight visual spin for Wind Turbine & WaterWheel rotors
            if (rotorBlades != null)
            {
                if (generatorKind == GeneratorKind.Wind)
                    rotorBlades.Rotate(Vector3.forward, rotorSpinSpeed * Time.deltaTime, Space.Self);
                else if (generatorKind == GeneratorKind.WaterWheel)
                    rotorBlades.Rotate(Vector3.forward, 68f * Time.deltaTime, Space.Self);
            }
        }

        private void EnsureBoxCollider()
        {
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            gameObject.layer = 0;

            if (generatorKind == GeneratorKind.Wind)
            {
                col.center = new Vector3(0f, 2.25f, 0f);
                col.size = new Vector3(1.20f, 4.50f, 1.20f);
            }
            else if (generatorKind == GeneratorKind.WaterWheel)
            {
                col.center = new Vector3(0f, 1.40f, 0.10f);
                col.size = new Vector3(2.60f, 2.65f, 1.35f);
            }
            else if (generatorKind == GeneratorKind.Solar)
            {
                col.center = new Vector3(0f, 0.65f, 0f);
                col.size = new Vector3(1.42f, 1.30f, 1.42f);
            }
            else
            {
                col.center = new Vector3(0f, 0.75f, 0f);
                col.size = new Vector3(1.34f, 1.50f, 1.34f);
            }
        }

        public static float GetFePerTick(GeneratorKind kind)
        {
            switch (kind)
            {
                case GeneratorKind.Coal:       return 40f;
                case GeneratorKind.Solar:      return 15f;
                case GeneratorKind.Wind:       return 25f;
                case GeneratorKind.WaterWheel: return 35f;
                default:                       return 15f;
            }
        }

        public static string GetDisplayName(GeneratorKind kind)
        {
            switch (kind)
            {
                case GeneratorKind.Coal:       return "Générateur à Charbon";
                case GeneratorKind.Solar:      return "Panneau Solaire";
                case GeneratorKind.Wind:       return "Éolienne";
                case GeneratorKind.WaterWheel: return "Roue à Eau";
                default:                       return "Générateur";
            }
        }

        public string GetInteractionPrompt()
        {
            string title = GetDisplayName(generatorKind);
            int fe = Mathf.RoundToInt(EnergyStored);
            int cap = Mathf.RoundToInt(energyCapacity);
            if (generatorKind == GeneratorKind.Coal)
                return $"{title} ({fe}/{cap} FE • Charbon: {CoalStored}) [F / Clic]";
            return $"{title} ({fe}/{cap} FE • +{ProductionPerTick:0} FE/t)";
        }

        public void OnFactoryTick(float tickDelta)
        {
            bool changed = false;

            // 1. Produce FE
            if (generatorKind == GeneratorKind.Coal)
            {
                if (BurnTimeRemaining <= 0f && CoalStored > 0 && EnergyStored < energyCapacity - 0.5f)
                {
                    CoalStored--;
                    BurnTimeRemaining = coalBurnDurationSeconds;
                    changed = true;
                }

                if (BurnTimeRemaining > 0f)
                {
                    BurnTimeRemaining = Mathf.Max(0f, BurnTimeRemaining - tickDelta);
                    float added = Mathf.Min(ProductionPerTick, energyCapacity - EnergyStored);
                    if (added > 0f)
                    {
                        EnergyStored += added;
                        changed = true;
                    }
                }
            }
            else
            {
                float added = Mathf.Min(ProductionPerTick, energyCapacity - EnergyStored);
                if (added > 0f)
                {
                    EnergyStored += added;
                    changed = true;
                }
            }

            // 2. Auto-push FE directly to adjacent IEnergyContainer machines (within 3.0m)
            if (EnergyStored > 0.5f)
            {
                int count = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * 0.7f, 3.0f, _adjHits, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count && EnergyStored > 0.5f; i++)
                {
                    var c = _adjHits[i];
                    if (c == null || c.transform.IsChildOf(transform)) continue;
                    var target = c.GetComponentInParent<IEnergyContainer>();
                    if (target == null || !target.CanReceiveEnergy) continue;

                    float send = Mathf.Min(EnergyStored, 80f);
                    float accepted = target.ReceiveEnergy(send);
                    if (accepted > 0f)
                    {
                        EnergyStored -= accepted;
                        changed = true;
                    }
                }
            }

            if (changed) OnGeneratorChanged?.Invoke();
        }

        public float ReceiveEnergy(float amount) => 0f;

        public float ExtractEnergy(float maxAmount)
        {
            if (maxAmount <= 0f || EnergyStored <= 0f) return 0f;
            float taken = Mathf.Min(EnergyStored, maxAmount);
            EnergyStored -= taken;
            OnGeneratorChanged?.Invoke();
            return taken;
        }

        public int AddCoal(int amount)
        {
            if (generatorKind != GeneratorKind.Coal || amount <= 0) return 0;
            int space = Mathf.Max(0, maxCoalBuffer - CoalStored);
            int added = Mathf.Min(space, amount);
            if (added > 0)
            {
                CoalStored += added;
                // Ignite 1 coal immediately if internal tank is not full so status switches to EN PRODUCTION right away!
                if (BurnTimeRemaining <= 0.01f && CoalStored > 0 && EnergyStored < energyCapacity - 0.5f)
                {
                    CoalStored--;
                    BurnTimeRemaining = coalBurnDurationSeconds;
                }
                OnGeneratorChanged?.Invoke();
                SaveSystem.RequestImmediateSave();
            }
            return added;
        }

        public int RemoveCoal(int amount)
        {
            if (generatorKind != GeneratorKind.Coal || amount <= 0 || CoalStored <= 0) return 0;
            int taken = Mathf.Min(CoalStored, amount);
            CoalStored -= taken;
            OnGeneratorChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        // IItemContainer: allows Pipe_Item to automatically feed Coal into Coal Generator
        public bool TryInsertItem(ResourceType type, int amount)
        {
            if (generatorKind != GeneratorKind.Coal || type != ResourceType.Coal) return false;
            return AddCoal(amount) > 0;
        }

        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            type = ResourceType.Coal;
            extracted = 0;
            return false;
        }

        public void RestoreState(float energy, int coal, float burnRemaining)
        {
            EnergyStored = Mathf.Clamp(energy, 0f, energyCapacity);
            CoalStored = Mathf.Clamp(coal, 0, maxCoalBuffer);
            BurnTimeRemaining = Mathf.Max(0f, burnRemaining);
            OnGeneratorChanged?.Invoke();
        }

        private static Transform FindChildRecursive(Transform root, string matchName)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (c.name.Equals(matchName, StringComparison.OrdinalIgnoreCase) || c.name.EndsWith("_" + matchName))
                    return c;
                Transform f = FindChildRecursive(c, matchName);
                if (f != null) return f;
            }
            return null;
        }
    }
}
