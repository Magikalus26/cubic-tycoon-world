using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Applied Energistics 2 Passive Import Bus (0.55 x 0.55 x 0.55m, Orange):
    /// Placed directly against or on top of an adjacent machine/chest; passively pulls
    /// finished items and fluids from the touching block into AE Storage Disks.
    /// </summary>
    public class AEImportBus : FactoryMachineBase
    {
        public const int ITEMS_PER_TICK = 4;
        public const float FLUID_PER_TICK = 300f;

        private IItemContainer _adjItem;
        private IFluidContainer _adjFluid;
        private string _adjLabel = "Aucun bloc";
        private int _rescanTicks;

        protected override void Awake()
        {
            base.Awake();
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
            return $"Bus d'Import AE2 ({_adjLabel} → Disques AE)";
        }

        private void RefreshAdjacentContainer()
        {
            _adjItem = null;
            _adjFluid = null;
            _adjLabel = "Aucun bloc";

            Vector3 origin = transform.position + Vector3.up * 0.28f;
            var cols = Physics.OverlapSphere(origin, 1.25f, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            for (int i = 0; i < cols.Length; i++)
            {
                var c = cols[i];
                if (c == null || c.transform.IsChildOf(transform)) continue;
                var item = c.GetComponentInParent<IItemContainer>();
                var fluid = c.GetComponentInParent<IFluidContainer>();
                if (item == null && fluid == null) continue;
                float d = (c.transform.position - transform.position).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    _adjItem = item;
                    _adjFluid = fluid;
                    var mb = (item as MonoBehaviour) ?? (fluid as MonoBehaviour);
                    _adjLabel = mb != null ? mb.gameObject.name.Replace("_Saved", "") : "Machine";
                }
            }
        }

        public override void OnFactoryTick(float tickDelta)
        {
            _rescanTicks++;
            if (_rescanTicks >= 5 || (_adjItem == null && _adjFluid == null))
            {
                _rescanTicks = 0;
                RefreshAdjacentContainer();
            }

            var ae = AENetworkManager.Instance;
            if (ae == null) return;

            if (_adjItem != null)
            {
                for (int i = 0; i < ITEMS_PER_TICK; i++)
                {
                    if (!_adjItem.TryExtractItem(out ResourceType t, 1, out int qty) || qty <= 0) break;
                    long inserted = ae.InsertItem(t, qty);
                    if (inserted < qty)
                    {
                        _adjItem.TryInsertItem(t, (int)(qty - inserted));
                        break;
                    }
                }
            }

            if (_adjFluid != null && _adjFluid.CanExtractFluid)
            {
                float pulled = _adjFluid.ExtractFluid(FLUID_PER_TICK, out string fluidId);
                if (pulled > 0.01f)
                {
                    double stored = ae.InsertFluid(fluidId, pulled);
                    float leftover = pulled - (float)stored;
                    if (leftover > 0.01f) _adjFluid.ReceiveFluid(fluidId, leftover);
                }
            }
        }
    }
}
