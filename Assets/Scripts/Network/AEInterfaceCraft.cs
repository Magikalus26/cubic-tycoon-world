using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Applied Energistics 2 Passive Stock-Keeping Crafting Interface (0.55 x 0.55 x 0.55m, Emerald Green):
    /// Lets the player set a Target Item + Minimum Stock Threshold (e.g. "Always keep 500 Steel Ingots in AE").
    /// While AE stock < threshold, passively feeds required ingredients from AE disks into the adjacent
    /// ElectricFurnace / OreCrusher and pulls finished output straight back into AE Storage Disks!
    /// </summary>
    public class AEInterfaceCraft : NetworkMachineBase
    {
        public static readonly ResourceType[] MaintainableOutputs =
        {
            ResourceType.CopperIngot,
            ResourceType.IronIngot,
            ResourceType.SteelIngot,
            ResourceType.CopperDust,
            ResourceType.IronDust
        };

        public bool passiveEnabled = true;
        public ResourceType targetItem = ResourceType.SteelIngot;
        public int targetStockThreshold = 500;

        private ElectricFurnace _adjFurnace;
        private OreCrusher _adjCrusher;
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

        public override string GetMachineDisplayName() => "Interface Stock Passif AE2";

        public string GetInteractionPrompt()
        {
            long cur = AENetworkManager.Instance != null ? AENetworkManager.Instance.GetItemCount(targetItem) : 0;
            return $"Interface Stock ({ResourceNode.GetMaterialDisplayName(targetItem)} : {cur}/{targetStockThreshold}) [F / Clic]";
        }

        public void Configure(bool enabled, ResourceType target, int threshold)
        {
            passiveEnabled = enabled;
            targetItem = target;
            targetStockThreshold = Mathf.Clamp(threshold, 10, 50000);
            SaveSystem.RequestImmediateSave();
        }

        private void RefreshAdjacentMachines()
        {
            _adjFurnace = null;
            _adjCrusher = null;
            if (NetworkNode != null) NetworkNode.RefreshContainerLinks();

            Vector3 origin = transform.position + Vector3.up * 0.30f;
            var cols = Physics.OverlapSphere(origin, 1.95f, ~0, QueryTriggerInteraction.Ignore);
            float bestFurDist = float.MaxValue;
            float bestCrushDist = float.MaxValue;

            for (int i = 0; i < cols.Length; i++)
            {
                var c = cols[i];
                if (c == null || c.transform.IsChildOf(transform)) continue;
                var fur = c.GetComponentInParent<ElectricFurnace>();
                if (fur != null)
                {
                    float d = (fur.transform.position - transform.position).sqrMagnitude;
                    if (d < bestFurDist) { bestFurDist = d; _adjFurnace = fur; }
                }
                var crush = c.GetComponentInParent<OreCrusher>();
                if (crush != null)
                {
                    float d = (crush.transform.position - transform.position).sqrMagnitude;
                    if (d < bestCrushDist) { bestCrushDist = d; _adjCrusher = crush; }
                }
            }
        }

        public override void OnFactoryTick(float tickDelta)
        {
            _rescanTicks++;
            if (_rescanTicks >= 5 || (_adjFurnace == null && _adjCrusher == null))
            {
                _rescanTicks = 0;
                RefreshAdjacentMachines();
            }

            var ae = AENetworkManager.Instance;
            if (ae == null) return;

            // Always pull finished output back into AE disks first
            if (_adjFurnace != null && _adjFurnace.HasOutput)
            {
                if (_adjFurnace.TryExtractItem(out ResourceType outT, 2, out int q) && q > 0)
                {
                    long ins = ae.InsertItem(outT, q);
                    if (ins < q) _adjFurnace.AddPrimaryInput(outT, (int)(q - ins)); // safe fallback
                }
            }
            if (_adjCrusher != null && _adjCrusher.HasOutput)
            {
                if (_adjCrusher.TryExtractItem(out ResourceType outT, 2, out int q) && q > 0)
                {
                    ae.InsertItem(outT, q);
                }
            }

            if (!passiveEnabled) return;

            // Check if AE stock is below configured minimum threshold
            long currentStock = ae.GetItemCount(targetItem);
            if (currentStock >= targetStockThreshold) return;

            // Feed exact ingredients for the target recipe into adjacent Furnace or Crusher!
            if (_adjFurnace != null)
            {
                if (targetItem == ResourceType.SteelIngot)
                {
                    FeedIngredientToFurnace(ae, ResourceType.IronIngot, isCoal: false);
                    FeedIngredientToFurnace(ae, ResourceType.Coal, isCoal: true);
                }
                else if (targetItem == ResourceType.CopperIngot)
                {
                    if (ae.GetItemCount(ResourceType.CopperDust) > 0)
                        FeedIngredientToFurnace(ae, ResourceType.CopperDust, isCoal: false);
                    else
                        FeedIngredientToFurnace(ae, ResourceType.RawCopper, isCoal: false);
                }
                else if (targetItem == ResourceType.IronIngot)
                {
                    if (ae.GetItemCount(ResourceType.IronDust) > 0)
                        FeedIngredientToFurnace(ae, ResourceType.IronDust, isCoal: false);
                    else
                        FeedIngredientToFurnace(ae, ResourceType.RawIron, isCoal: false);
                }
            }
            else if (_adjCrusher != null)
            {
                if (targetItem == ResourceType.CopperDust && _adjCrusher.InputCount < 4)
                {
                    if (ae.ExtractItem(ResourceType.RawCopper, 1) == 1)
                        if (_adjCrusher.AddInput(ResourceType.RawCopper, 1) == 0) ae.InsertItem(ResourceType.RawCopper, 1);
                }
                else if (targetItem == ResourceType.IronDust && _adjCrusher.InputCount < 4)
                {
                    if (ae.ExtractItem(ResourceType.RawIron, 1) == 1)
                        if (_adjCrusher.AddInput(ResourceType.RawIron, 1) == 0) ae.InsertItem(ResourceType.RawIron, 1);
                }
            }
        }

        private void FeedIngredientToFurnace(AENetworkManager ae, ResourceType res, bool isCoal)
        {
            if (isCoal)
            {
                if (_adjFurnace.SecondaryCoalCount >= 4) return;
                if (ae.ExtractItem(ResourceType.Coal, 1) == 1)
                    if (_adjFurnace.AddSecondaryCoal(1) == 0) ae.InsertItem(ResourceType.Coal, 1);
            }
            else
            {
                if (_adjFurnace.InputCount >= 4) return;
                if (ae.ExtractItem(res, 1) == 1)
                    if (_adjFurnace.AddPrimaryInput(res, 1) == 0) ae.InsertItem(res, 1);
            }
        }
    }
}
