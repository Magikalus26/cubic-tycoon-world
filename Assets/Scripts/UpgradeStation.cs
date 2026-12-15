using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Placeable Industrial Upgrade Station (built from Machine tab: 15 Wood + 5 Stone).
    /// Registers with FactoryTickManager (5 Hz) instead of using Update() per instance.
    /// Interacting with F / Click / MINE opens UpgradeStationUIManager to craft the 3 Chest Upgrade Cards.
    /// </summary>
    public class UpgradeStation : MonoBehaviour, IFactoryTickable
    {
        public long TicksReceived { get; private set; }

        private void Awake()
        {
            EnsureBoxCollider();
            DismantleableBuilding.EnsureOn(gameObject);
        }

        private void OnEnable()
        {
            FactoryTickManager.Register(this);
        }

        private void OnDisable()
        {
            FactoryTickManager.Unregister(this);
        }

        private void EnsureBoxCollider()
        {
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.61f, 0f);
            col.size = new Vector3(1.42f, 1.22f, 1.02f);
            gameObject.layer = 0; // Default
        }

        public void OnFactoryTick(float tickDelta)
        {
            // Lightweight 5 Hz factory heartbeat (ready for future queued crafting / energy draw)
            TicksReceived++;
        }

        public string GetInteractionPrompt()
        {
            return "Ouvrir Station d'Amélioration [F / Clic]";
        }
    }
}
