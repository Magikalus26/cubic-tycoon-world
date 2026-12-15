using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Applied Energistics 2 Digital Network Controller (1.3 x 1.3 x 1.4m):
    /// - Inherits NetworkMachineBase (5 Hz FactoryTickManager + universal RÉSEAU button)
    /// - Receives FE from LogisticsNetworkManager / generators, buffers up to 20,000 FE,
    ///   stores surplus FE into mounted Energy Disks (1K..64K -> up to 6.4M FE/disk),
    ///   and feeds live Entrée/Consommation FE/t telemetry to AE_Terminal.
    /// </summary>
    public class AEController : NetworkMachineBase, IEnergyContainer
    {
        public float energyCapacity = 20000f;

        public float EnergyStored { get; private set; }
        public float EnergyCapacity => energyCapacity;
        public bool CanReceiveEnergy => EnergyStored < energyCapacity - 0.01f || HasEnergyDiskSpace();
        public bool CanExtractEnergy => EnergyStored > 0.01f;
        public bool IsOnline => EnergyStored >= 10f || (AENetworkManager.Instance != null && AENetworkManager.Instance.GetTotalStoredEnergy() >= 10d);

        protected override void Awake()
        {
            base.Awake();
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.70f, 0f);
            col.size = new Vector3(1.32f, 1.40f, 1.32f);
            gameObject.layer = 0;

            if (NetworkNode != null && NetworkNode.energyBinding.mode == NetworkTransferMode.Disabled)
                NetworkNode.energyBinding.mode = NetworkTransferMode.Input;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            AENetworkManager.EnsureInstance().RegisterController(this);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (AENetworkManager.Instance != null)
                AENetworkManager.Instance.UnregisterController(this);
        }

        public override string GetMachineDisplayName() => "Contrôleur AE2";

        public string GetInteractionPrompt()
        {
            var ae = AENetworkManager.Instance;
            double diskFe = ae != null ? ae.GetTotalStoredEnergy() : 0d;
            return $"Contrôleur AE2 ({Mathf.RoundToInt(EnergyStored):N0} FE • Disques: {StorageCellData.FormatCompact((long)diskFe)} FE) [F / Clic]";
        }

        public override void OnFactoryTick(float tickDelta)
        {
            var ae = AENetworkManager.EnsureInstance();

            // Overflow internal buffer above 50% into Energy Storage Disks (1K..64K)
            if (EnergyStored > energyCapacity * 0.5f)
            {
                float surplus = Mathf.Min(EnergyStored - energyCapacity * 0.5f, 800f);
                double stored = ae.InsertEnergy(surplus);
                EnergyStored -= (float)stored;
            }
            // Refill internal buffer from Energy Disks when low
            else if (EnergyStored < energyCapacity * 0.25f)
            {
                double pulled = ae.ExtractEnergy(Mathf.Min(energyCapacity * 0.25f - EnergyStored, 400f));
                EnergyStored += (float)pulled;
            }

            ae.CommitTickTelemetry();
        }

        private static bool HasEnergyDiskSpace()
        {
            var ae = AENetworkManager.Instance;
            if (ae == null) return false;
            ae.GetTotalEnergyStats(out double stored, out double cap);
            return cap > stored + 1d;
        }

        public float ReceiveEnergy(float amount)
        {
            if (amount <= 0f) return 0f;
            float accepted = 0f;

            float localSpace = Mathf.Max(0f, energyCapacity - EnergyStored);
            if (localSpace > 0.01f)
            {
                float add = Mathf.Min(localSpace, amount);
                EnergyStored += add;
                accepted += add;
                AENetworkManager.EnsureInstance().RecordEnergyIn(add);
            }

            float rem = amount - accepted;
            if (rem > 0.01f && AENetworkManager.Instance != null)
            {
                accepted += (float)AENetworkManager.Instance.InsertEnergy(rem);
            }
            return accepted;
        }

        public float ExtractEnergy(float maxAmount)
        {
            if (maxAmount <= 0f || EnergyStored <= 0f) return 0f;
            float take = Mathf.Min(EnergyStored, maxAmount);
            EnergyStored -= take;
            return take;
        }

        public void RestoreEnergy(float fe)
        {
            EnergyStored = Mathf.Clamp(fe, 0f, energyCapacity);
        }
    }
}
