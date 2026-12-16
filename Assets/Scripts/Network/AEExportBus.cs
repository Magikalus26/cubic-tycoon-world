using System;
using UnityEngine;

namespace CubicTycoon
{
    [Serializable]
    public struct AEExportFilterSlot
    {
        public bool enabled;
        public bool isFluid;
        public ResourceType resourceType;
        public string fluidId;
    }

    /// <summary>
    /// Applied Energistics 2 Passive Export Bus (0.55 x 0.55 x 0.55m, Blue):
    /// Placed directly against an adjacent machine/chest; supports up to 4 configurable filters
    /// and injects items/fluids from AE Storage Disks into the touching block at 5 Hz.
    /// </summary>
    public class AEExportBus : FactoryMachineBase
    {
        public const int MAX_FILTERS = 4;
        public AEExportFilterSlot[] filters = new AEExportFilterSlot[MAX_FILTERS];

        public string AdjacentBlockLabel => _adjLabel;

        private IItemContainer _adjItem;
        private IFluidContainer _adjFluid;
        private string _adjLabel = "Aucun bloc";
        private int _rescanTicks;

        protected override void Awake()
        {
            base.Awake();
            if (filters == null || filters.Length != MAX_FILTERS)
                filters = new AEExportFilterSlot[MAX_FILTERS];

            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.28f, 0f);
            col.size = new Vector3(0.58f, 0.58f, 0.58f);
            gameObject.layer = 0;
        }

        public override string GetMachineDisplayName() => "Bus d'Export AE2";

        public string GetInteractionPrompt()
        {
            int active = 0;
            for (int i = 0; i < MAX_FILTERS; i++) if (filters[i].enabled) active++;
            return $"Bus d'Export AE2 ({_adjLabel} • {active}/4 filtres) [F / Clic]";
        }

        public void SetFilterSlot(int index, bool enabled, bool isFluid, ResourceType res, string fluidId = "Eau")
        {
            if (index < 0 || index >= MAX_FILTERS) return;
            filters[index] = new AEExportFilterSlot
            {
                enabled = enabled,
                isFluid = isFluid,
                resourceType = res,
                fluidId = string.IsNullOrEmpty(fluidId) ? "Eau" : fluidId
            };
            SaveSystem.RequestImmediateSave();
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

            for (int i = 0; i < MAX_FILTERS; i++)
            {
                var f = filters[i];
                if (!f.enabled) continue;

                if (!f.isFluid && _adjItem != null)
                {
                    if (ae.GetItemCount(f.resourceType) <= 0) continue;
                    long taken = ae.ExtractItem(f.resourceType, 1);
                    if (taken > 0)
                    {
                        if (!_adjItem.TryInsertItem(f.resourceType, (int)taken))
                            ae.InsertItem(f.resourceType, taken);
                    }
                }
                else if (f.isFluid && _adjFluid != null && _adjFluid.CanReceiveFluid)
                {
                    double taken = ae.ExtractFluid(f.fluidId, 200d);
                    if (taken > 0.01d)
                    {
                        float accepted = _adjFluid.ReceiveFluid(f.fluidId, (float)taken);
                        double leftover = taken - accepted;
                        if (leftover > 0.01d) ae.InsertFluid(f.fluidId, leftover);
                    }
                }
            }
        }
    }
}
