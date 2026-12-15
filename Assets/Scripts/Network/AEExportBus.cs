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
    /// Placed against or on top of any machine/chest; supports up to 4 configurable target resources/fluids
    /// and passively keeps injecting them from AE Storage Disks into the adjacent machine at 5 Hz!
    /// </summary>
    public class AEExportBus : NetworkMachineBase
    {
        public const int MAX_FILTERS = 4;
        public AEExportFilterSlot[] filters = new AEExportFilterSlot[MAX_FILTERS];

        private int _rescanTicks;

        protected override void Awake()
        {
            base.Awake();
            if (NetworkNode != null) NetworkNode.scanAdjacentBlock = true;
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
            string target = NetworkNode != null ? NetworkNode.LinkedBlockLabel : "Aucun bloc";
            return $"Bus d'Export AE2 ({target} • {active}/4 filtres) [F / Clic]";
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

        public override void OnFactoryTick(float tickDelta)
        {
            if (NetworkNode == null) return;
            _rescanTicks++;
            if (_rescanTicks >= 5) { _rescanTicks = 0; NetworkNode.RefreshContainerLinks(); }

            var ae = AENetworkManager.Instance;
            if (ae == null) return;

            var dstItem = NetworkNode.LinkedItem;
            var dstFluid = NetworkNode.LinkedFluid;

            for (int i = 0; i < MAX_FILTERS; i++)
            {
                var f = filters[i];
                if (!f.enabled) continue;

                if (!f.isFluid && dstItem != null)
                {
                    if (ae.GetItemCount(f.resourceType) <= 0) continue;
                    long taken = ae.ExtractItem(f.resourceType, 1);
                    if (taken > 0)
                    {
                        if (!dstItem.TryInsertItem(f.resourceType, (int)taken))
                            ae.InsertItem(f.resourceType, taken); // Machine full -> return safely to AE disk!
                    }
                }
                else if (f.isFluid && dstFluid != null && dstFluid.CanReceiveFluid)
                {
                    double taken = ae.ExtractFluid(f.fluidId, 200d);
                    if (taken > 0.01d)
                    {
                        float accepted = dstFluid.ReceiveFluid(f.fluidId, (float)taken);
                        double leftover = taken - accepted;
                        if (leftover > 0.01d) ae.InsertFluid(f.fluidId, leftover);
                    }
                }
            }
        }
    }
}
