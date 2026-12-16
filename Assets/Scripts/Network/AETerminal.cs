using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Applied Energistics 2 Universal Digital Terminal (1.3 x 1.2 x 1.5m):
    /// - Consumes 20 FE/t via the linked AE_Controller / Energy Disks
    /// - Opens the unified 3-tab AE Terminal UI (ITEMS | FLUIDES | ÉNERGIE + RÉSEAU button).
    /// </summary>
    public class AETerminal : FactoryMachineBase
    {
        public const float FE_PER_TICK = 20f;
        public bool IsPowered { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.75f, 0f);
            col.size = new Vector3(1.30f, 1.50f, 1.22f);
            gameObject.layer = 0;
        }

        public override string GetMachineDisplayName() => "Terminal AE2";

        public string GetInteractionPrompt()
        {
            string status = IsPowered ? "EN LIGNE" : "HORS TENSION (20 FE/t)";
            return $"Terminal AE2 ({status}) [F / Clic]";
        }

        public override void OnFactoryTick(float tickDelta)
        {
            var ae = AENetworkManager.Instance;
            IsPowered = ae != null && ae.ConsumeNetworkPower(FE_PER_TICK);
        }
    }
}
