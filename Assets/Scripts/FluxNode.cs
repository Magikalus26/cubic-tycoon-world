using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Wireless Flux hardware module powered by the unlimited LogisticsNetworkManager:
    /// - Flux_Plug       : Relay attached to/against a machine or chest (defaults to Output on Base Centrale)
    /// - Flux_Point      : Relay attached to/against a machine or chest (defaults to Input on Base Centrale)
    /// - Flux_Controller : High-capacity 100,000 FE Global Network Energy Battery (defaults to Bidirectional Energy)
    /// Tints its glowing core automatically to match its assigned Network's color!
    /// </summary>
    [RequireComponent(typeof(NetworkNodeComponent))]
    public class FluxNode : MonoBehaviour, IFactoryTickable, IEnergyContainer
    {
        public const float CONTROLLER_CAPACITY_FE = 100000f;

        public FluxNodeKind nodeKind = FluxNodeKind.Plug;
        public NetworkNodeComponent NetworkNode { get; private set; }

        // IEnergyContainer (active ONLY for Flux_Controller 100,000 FE Battery!)
        public float EnergyStored { get; private set; }
        public float EnergyCapacity => nodeKind == FluxNodeKind.Controller ? CONTROLLER_CAPACITY_FE : 0f;
        public bool CanReceiveEnergy => nodeKind == FluxNodeKind.Controller && EnergyStored < CONTROLLER_CAPACITY_FE - 0.01f;
        public bool CanExtractEnergy => nodeKind == FluxNodeKind.Controller && EnergyStored > 0.01f;

        private MaterialPropertyBlock _mpb;
        private Renderer _cachedRenderer;
        private int _rescanTicks;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            _cachedRenderer = GetComponentInChildren<Renderer>();

            NetworkNode = NetworkNodeComponent.EnsureOn(gameObject, GetKindDisplayName(nodeKind));
            NetworkNode.scanAdjacentBlock = nodeKind != FluxNodeKind.Controller;
            NetworkNode.isGlobalEnergyBattery = nodeKind == FluxNodeKind.Controller;

            // Smart initial modes so Flux Plug / Point / Controller work out of the box on Base Centrale!
            if (nodeKind == FluxNodeKind.Plug)
            {
                if (NetworkNode.energyBinding.mode == NetworkTransferMode.Disabled) NetworkNode.energyBinding.mode = NetworkTransferMode.Output;
                if (NetworkNode.itemBinding.mode == NetworkTransferMode.Disabled) NetworkNode.itemBinding.mode = NetworkTransferMode.Output;
                if (NetworkNode.fluidBinding.mode == NetworkTransferMode.Disabled) NetworkNode.fluidBinding.mode = NetworkTransferMode.Output;
            }
            else if (nodeKind == FluxNodeKind.Point)
            {
                if (NetworkNode.energyBinding.mode == NetworkTransferMode.Disabled) NetworkNode.energyBinding.mode = NetworkTransferMode.Input;
                if (NetworkNode.itemBinding.mode == NetworkTransferMode.Disabled) NetworkNode.itemBinding.mode = NetworkTransferMode.Input;
                if (NetworkNode.fluidBinding.mode == NetworkTransferMode.Disabled) NetworkNode.fluidBinding.mode = NetworkTransferMode.Input;
            }
            else if (nodeKind == FluxNodeKind.Controller)
            {
                if (NetworkNode.energyBinding.mode == NetworkTransferMode.Disabled) NetworkNode.energyBinding.mode = NetworkTransferMode.Bidirectional;
            }

            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            gameObject.layer = 0;

            if (nodeKind == FluxNodeKind.Controller)
            {
                col.center = new Vector3(0f, 0.70f, 0f);
                col.size = new Vector3(1.22f, 1.40f, 1.22f);
            }
            else
            {
                col.center = new Vector3(0f, 0.30f, 0f);
                col.size = new Vector3(0.62f, 0.62f, 0.62f);
            }
        }

        private void OnEnable()
        {
            FactoryTickManager.Register(this);
            ApplyActiveNetworkTint(NetworkNode);
        }

        private void OnDisable()
        {
            FactoryTickManager.Unregister(this);
        }

        public void OnFactoryTick(float tickDelta)
        {
            if (nodeKind == FluxNodeKind.Controller || NetworkNode == null) return;
            _rescanTicks++;
            if (_rescanTicks >= 5)
            {
                _rescanTicks = 0;
                NetworkNode.RefreshContainerLinks();
            }
        }

        public float ReceiveEnergy(float amount)
        {
            if (nodeKind != FluxNodeKind.Controller || amount <= 0f || EnergyStored >= CONTROLLER_CAPACITY_FE) return 0f;
            float add = Mathf.Min(amount, CONTROLLER_CAPACITY_FE - EnergyStored);
            EnergyStored += add;
            return add;
        }

        public float ExtractEnergy(float maxAmount)
        {
            if (nodeKind != FluxNodeKind.Controller || maxAmount <= 0f || EnergyStored <= 0f) return 0f;
            float take = Mathf.Min(EnergyStored, maxAmount);
            EnergyStored -= take;
            return take;
        }

        public void RestoreBatteryEnergy(float fe)
        {
            EnergyStored = nodeKind == FluxNodeKind.Controller ? Mathf.Clamp(fe, 0f, CONTROLLER_CAPACITY_FE) : 0f;
        }

        public static string GetKindDisplayName(FluxNodeKind kind)
        {
            switch (kind)
            {
                case FluxNodeKind.Plug:       return "Flux Plug (Relais Sortie)";
                case FluxNodeKind.Point:      return "Flux Point (Relais Entrée)";
                case FluxNodeKind.Controller: return "Flux Controller (Batterie 100k FE)";
                default:                      return "Module Flux";
            }
        }

        public string GetInteractionPrompt()
        {
            string kind = GetKindDisplayName(nodeKind);
            if (nodeKind == FluxNodeKind.Controller)
                return $"{kind} • {Mathf.RoundToInt(EnergyStored):N0}/{Mathf.RoundToInt(CONTROLLER_CAPACITY_FE):N0} FE [F / Clic]";

            var mgr = LogisticsNetworkManager.Instance;
            string path = mgr != null && NetworkNode != null ? mgr.GetChannelFullPath(NetworkNode.energyBinding.channelId) : "Réseau";
            return $"{kind} • {path} [F / Clic]";
        }

        public void ApplyActiveNetworkTint(NetworkNodeComponent node)
        {
            if (_cachedRenderer == null) _cachedRenderer = GetComponentInChildren<Renderer>();
            if (_cachedRenderer == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            var mgr = LogisticsNetworkManager.Instance;
            string activeCh = node != null
                ? (node.energyBinding.mode != NetworkTransferMode.Disabled ? node.energyBinding.channelId
                  : (node.itemBinding.mode != NetworkTransferMode.Disabled ? node.itemBinding.channelId : node.fluidBinding.channelId))
                : "";

            Color col = mgr != null && !string.IsNullOrEmpty(activeCh)
                ? mgr.GetChannelColor(activeCh)
                : (nodeKind == FluxNodeKind.Plug ? new Color(1f, 0.50f, 0.10f) : (nodeKind == FluxNodeKind.Point ? new Color(0.14f, 0.88f, 1f) : new Color(0.98f, 0.80f, 0.16f)));

            _mpb.SetColor(BaseColorId, col);
            _mpb.SetColor(ColorId, col);
            _mpb.SetColor(EmissionColorId, col * 1.4f);

            int slot = _cachedRenderer.sharedMaterials != null && _cachedRenderer.sharedMaterials.Length > 1 ? 1 : 0;
            _cachedRenderer.SetPropertyBlock(_mpb, slot);
        }
    }
}
