using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Applied Energistics 2 Passive Import Bus (0.55 x 0.55 x 0.55m, Orange):
    /// Placed against or on top of any machine/chest; every 5 Hz tick passively pulls
    /// finished items (up to 4/tick) and fluids (up to 300 mB/tick) into AE Storage Disks!
    /// Safe against hot-unplugged disks (returns cleanly with zero errors if disks are full/removed).
    /// </summary>
    public class AEImportBus : NetworkMachineBase
    {
        public const int ITEMS_PER_TICK = 4;
        public const float FLUID_PER_TICK = 300f;

        private int _rescanTicks;

        protected override void Awake()
        {
            base.Awake();
            if (NetworkNode != null) NetworkNode.scanAdjacentBlock = true;

            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.28f, 0f);
            col.size = new Vector3(0.58f, 0.58f, 0.58f);
            gameObject.layer = 0;
        }

        public override string GetMachineDisplayName() => "Bus d'Import AE2";

        public string GetInteractionPrompt()
        {
            string target = NetworkNode != null ? NetworkNode.LinkedBlockLabel : "Aucun bloc";
            return $"Bus d'Import AE2 ({target} → Disques AE) [F / Clic]";
        }

        public override void OnFactoryTick(float tickDelta)
        {
            if (NetworkNode == null) return;
            _rescanTicks++;
            if (_rescanTicks >= 5) { _rescanTicks = 0; NetworkNode.RefreshContainerLinks(); }

            var ae = AENetworkManager.Instance;
            if (ae == null) return;

            // 1. Passively pull items from adjacent machine/chest -> AE Item Disks
            var srcItem = NetworkNode.LinkedItem;
            if (srcItem != null)
            {
                for (int i = 0; i < ITEMS_PER_TICK; i++)
                {
                    if (!srcItem.TryExtractItem(out ResourceType t, 1, out int qty) || qty <= 0) break;
                    long inserted = ae.InsertItem(t, qty);
                    if (inserted < qty)
                    {
                        // AE disks full or removed -> safely return remainder to source (ZERO loss, ZERO crash!)
                        srcItem.TryInsertItem(t, (int)(qty - inserted));
                        break;
                    }
                }
            }

            // 2. Passively pull fluids from adjacent tank/pump -> AE Fluid Disks
            var srcFluid = NetworkNode.LinkedFluid;
            if (srcFluid != null && srcFluid.CanExtractFluid)
            {
                float pulled = srcFluid.ExtractFluid(FLUID_PER_TICK, out string fluidId);
                if (pulled > 0.01f)
                {
                    double stored = ae.InsertFluid(fluidId, pulled);
                    float leftover = pulled - (float)stored;
                    if (leftover > 0.01f) srcFluid.ReceiveFluid(fluidId, leftover);
                }
            }
        }
    }
}
