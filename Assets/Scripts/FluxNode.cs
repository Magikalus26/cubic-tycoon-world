using System;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Wireless Flux Network module placed against or on top of any industrial machine / chest:
    /// - Flux_Plug       : Extracts Energy / Items / Fluids from adjacent block into selected wireless channel
    /// - Flux_Point      : Inserts Energy / Items / Fluids from selected wireless channel into adjacent block
    /// - Flux_Controller : Adds +100,000 FE to the global wireless network battery
    /// Tints its glowing core material slot dynamically via MaterialPropertyBlock to match the active channel color!
    /// </summary>
    public class FluxNode : MonoBehaviour, IFactoryTickable
    {
        public const float LINK_SCAN_RADIUS = 1.95f;

        public FluxNodeKind nodeKind = FluxNodeKind.Plug;
        public int channelIndex = 0;
        public bool filterEnabled = false;
        public ResourceType filterResource = ResourceType.Copper;

        public IEnergyContainer LinkedEnergy { get; private set; }
        public IItemContainer LinkedItem { get; private set; }
        public IFluidContainer LinkedFluid { get; private set; }
        public string LinkedBlockLabel { get; private set; } = "Aucun bloc adjacent";

        public event Action OnFluxNodeChanged;

        private readonly Collider[] _scanBuf = new Collider[24];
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

            ApplyChannelVisualTint();
        }

        private void OnEnable()
        {
            FluxNetworkManager.EnsureInstance().RegisterNode(this);
            FactoryTickManager.Register(this);
            ScanAdjacentBlock();
            ApplyChannelVisualTint();
        }

        private void OnDisable()
        {
            FactoryTickManager.Unregister(this);
            if (FluxNetworkManager.Instance != null)
                FluxNetworkManager.Instance.UnregisterNode(this);
        }

        public void OnFactoryTick(float tickDelta)
        {
            if (nodeKind == FluxNodeKind.Controller) return;
            _rescanTicks++;
            if (_rescanTicks >= 5) // Rescan every 1.0s in case a machine was placed next to this Flux module
            {
                _rescanTicks = 0;
                ScanAdjacentBlock();
            }
        }

        public static string GetKindDisplayName(FluxNodeKind kind)
        {
            switch (kind)
            {
                case FluxNodeKind.Plug:       return "Flux Plug (Émetteur)";
                case FluxNodeKind.Point:      return "Flux Point (Récepteur)";
                case FluxNodeKind.Controller: return "Flux Controller (Batterie 100k FE)";
                default:                      return "Module Flux";
            }
        }

        public string GetInteractionPrompt()
        {
            string kind = GetKindDisplayName(nodeKind);
            if (nodeKind == FluxNodeKind.Controller)
            {
                var mgr = FluxNetworkManager.Instance;
                float fe = mgr != null ? mgr.GlobalEnergyStored : 0f;
                float cap = mgr != null ? mgr.GlobalEnergyCapacity : FluxNetworkManager.CONTROLLER_CAPACITY_FE;
                return $"{kind} • {Mathf.RoundToInt(fe)}/{Mathf.RoundToInt(cap)} FE [F / Clic]";
            }

            string ch = FluxNetworkManager.GetChannelName(channelIndex);
            string filt = filterEnabled ? $" • Filtre: {ResourceNode.GetMaterialDisplayName(filterResource)}" : "";
            return $"{kind} • {ch}{filt} [F / Clic]";
        }

        public bool AcceptsResource(ResourceType res)
        {
            if (!filterEnabled) return true;
            return res == filterResource;
        }

        public void SetChannel(int newChannel)
        {
            channelIndex = Mathf.Clamp(newChannel, 0, FluxNetworkManager.CHANNEL_COUNT - 1);
            ApplyChannelVisualTint();
            OnFluxNodeChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
        }

        public void SetFilter(bool enabled, ResourceType res)
        {
            filterEnabled = enabled;
            filterResource = res;
            OnFluxNodeChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
        }

        public void RestoreState(int savedChannel, bool savedFilterEnabled, ResourceType savedFilterRes)
        {
            channelIndex = Mathf.Clamp(savedChannel, 0, FluxNetworkManager.CHANNEL_COUNT - 1);
            filterEnabled = savedFilterEnabled;
            filterResource = savedFilterRes;
            ScanAdjacentBlock();
            ApplyChannelVisualTint();
            OnFluxNodeChanged?.Invoke();
        }

        public void ScanAdjacentBlock()
        {
            LinkedEnergy = null;
            LinkedItem = null;
            LinkedFluid = null;
            LinkedBlockLabel = nodeKind == FluxNodeKind.Controller ? "Réseau Global (Sans Fil)" : "Aucun bloc adjacent";

            if (nodeKind == FluxNodeKind.Controller) return;

            Vector3 origin = transform.position + Vector3.up * 0.30f;
            int hits = Physics.OverlapSphereNonAlloc(origin, LINK_SCAN_RADIUS, _scanBuf, ~0, QueryTriggerInteraction.Ignore);

            float bestDistSq = float.MaxValue;
            Component bestComp = null;

            for (int i = 0; i < hits; i++)
            {
                var c = _scanBuf[i];
                if (c == null || c.transform.IsChildOf(transform)) continue;
                if (c.GetComponentInParent<FluxNode>() != null) continue;

                var e = c.GetComponentInParent<IEnergyContainer>();
                var it = c.GetComponentInParent<IItemContainer>();
                var fl = c.GetComponentInParent<IFluidContainer>();
                if (e == null && it == null && fl == null) continue;

                Component comp = (e as Component) ?? (it as Component) ?? (fl as Component);
                float dSq = (comp.transform.position - transform.position).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestComp = comp;
                    LinkedEnergy = e;
                    LinkedItem = it;
                    LinkedFluid = fl;
                }
            }

            if (bestComp != null)
            {
                LinkedBlockLabel = ResolveFriendlyBlockName(bestComp);
            }
        }

        private static string ResolveFriendlyBlockName(Component comp)
        {
            if (comp.GetComponent<PowerGenerator>() is PowerGenerator pg) return PowerGenerator.GetDisplayName(pg.generatorKind);
            if (comp.GetComponent<ElectricFurnace>() != null) return "Four à Énergie";
            if (comp.GetComponent<OreCrusher>() != null) return "Broyeur x2";
            if (comp.GetComponent<AutoSawmill>() != null) return "Scie Forestière";
            if (comp.GetComponent<RoostSingle>() != null) return "Poulailler";
            if (comp.GetComponent<RoostBreeder>() != null) return "Éleveur";
            if (comp.GetComponent<RoostCollector>() != null) return "Collecteur";
            if (comp.GetComponent<StorageChest>() is StorageChest ch) return StorageChest.GetTierDisplayName(ch.CurrentTier);
            return comp.gameObject.name;
        }

        public void ApplyChannelVisualTint()
        {
            if (_cachedRenderer == null) _cachedRenderer = GetComponentInChildren<Renderer>();
            if (_cachedRenderer == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            Color col = FluxNetworkManager.GetChannelColor(channelIndex);
            _mpb.SetColor(BaseColorId, col);
            _mpb.SetColor(ColorId, col);
            _mpb.SetColor(EmissionColorId, col * 1.4f);

            // Slot 1 on Flux_Plug, Flux_Point & Flux_Controller FBX is the glowing core (M_Flux_Core_*)
            int slot = _cachedRenderer.sharedMaterials != null && _cachedRenderer.sharedMaterials.Length > 1 ? 1 : 0;
            _cachedRenderer.SetPropertyBlock(_mpb, slot);
        }
    }
}
