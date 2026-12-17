using System;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Strict mutually exclusive LaserNode mode (a LaserNode can NEVER be Extract & Insert at the same time!):
    /// - Neutral : White lens, long-range laser relay (up to 24m per hop)
    /// - Extract : Blue Cyan lens, extracts items from attached Chest or Machine (SORTIE)
    /// - Insert  : Orange lens, inserts received items into attached Chest or Machine (ENTRÉE)
    /// </summary>
    public enum LaserNodeMode
    {
        Neutral = 0,
        Extract = 1,
        Insert  = 2
    }

    /// <summary>
    /// Physical LaserIO-style Laser Node placeable on any face (top or sides) of a Chest or Machine
    /// (or freestanding as a relay). Uses MaterialPropertyBlock for zero-GC lens tinting at 60 FPS on iPhone 16e.
    /// </summary>
    public class LaserNode : MonoBehaviour
    {
        private static readonly int BaseColorId     = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId         = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public static readonly Color ExtractColor   = new Color(0.12f, 0.90f, 1.00f, 1f); // Blue Cyan (SORTIE)
        public static readonly Color InsertColor    = new Color(1.00f, 0.48f, 0.10f, 1f); // Orange (ENTRÉE)
        public static readonly Color NeutralColor   = new Color(0.92f, 0.96f, 1.00f, 1f); // White (RELAIS)
        public static readonly Color SelectedHalo   = new Color(1.00f, 0.88f, 0.14f, 1f); // Yellow Halo (Point A)

        [Header("Laser Node Config")]
        public string nodeId;
        public LaserNodeMode mode = LaserNodeMode.Neutral;
        public bool isAdvancedNode = false;
        public System.Collections.Generic.List<ResourceType> installedUpgradeCards = new System.Collections.Generic.List<ResourceType>();

        public void ExtractInstalledCards(System.Collections.Generic.List<ResourceType> outCards)
        {
            if (installedUpgradeCards == null || installedUpgradeCards.Count == 0) return;
            if (outCards != null) outCards.AddRange(installedUpgradeCards);
            installedUpgradeCards.Clear();
        }

        [Header("Visual Refs (Auto-Resolved if null)")]
        public Renderer lensRenderer;
        public GameObject selectionHaloObj;

        public IItemContainer HostContainer { get; private set; }
        public IEnergyContainer HostEnergyContainer { get; private set; }
        public string HostDisplayName { get; private set; } = "Relais";
        public bool IsSelectedAsPointA { get; private set; }
        public int ItemsPerTick => isAdvancedNode ? 8 : 2;

        /// <summary>
        /// World-space position of the top emitter turret where 3D laser beams connect.
        /// </summary>
        public Vector3 EmitterWorldPos => transform.TransformPoint(new Vector3(0f, isAdvancedNode ? 0.36f : 0.34f, 0f));

        private MaterialPropertyBlock _lensMpb;
        private MaterialPropertyBlock _haloMpb;
        private Renderer _haloRenderer;
        private float _haloPulse;
        private readonly Collider[] _hostHits = new Collider[12];

        private void Awake()
        {
            if (string.IsNullOrEmpty(nodeId))
                nodeId = "LN_" + Guid.NewGuid().ToString("N").Substring(0, 10);

            _lensMpb = new MaterialPropertyBlock();
            _haloMpb = new MaterialPropertyBlock();

            // Clean simple BoxCollider on Layer 0 so LaserWrench & Pickaxe detect cleanly
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.19f, 0f);
            col.size = new Vector3(0.46f, 0.38f, 0.46f);
            gameObject.layer = 0;

            ResolveLensRenderer();
            EnsureSelectionHalo();
            ApplyVisualState();
        }

        private void OnEnable()
        {
            ResolveHostContainer();
            LaserLogisticsManager.EnsureInstance().RegisterNode(this);
            ApplyVisualState();
        }

        private void OnDisable()
        {
            if (LaserLogisticsManager.Instance != null)
                LaserLogisticsManager.Instance.UnregisterNode(this);
        }

        private void Update()
        {
            if (IsSelectedAsPointA && selectionHaloObj != null && selectionHaloObj.activeSelf)
            {
                _haloPulse += Time.deltaTime * 6.5f;
                float s = 1.0f + Mathf.Sin(_haloPulse) * 0.08f;
                selectionHaloObj.transform.localScale = new Vector3(0.52f * s, 0.04f, 0.52f * s);
            }
        }

        private void ResolveLensRenderer()
        {
            if (lensRenderer != null) return;
            Transform lensTr = transform.Find("LaserLens");
            if (lensTr == null)
            {
                foreach (var t in GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.IndexOf("Lens", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        lensTr = t;
                        break;
                    }
                }
            }
            if (lensTr != null)
                lensRenderer = lensTr.GetComponent<Renderer>();
        }

        private void EnsureSelectionHalo()
        {
            if (selectionHaloObj == null)
            {
                Transform existing = transform.Find("SelectionHalo");
                if (existing != null)
                {
                    selectionHaloObj = existing.gameObject;
                }
                else
                {
                    var halo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    halo.name = "SelectionHalo";
                    halo.transform.SetParent(transform, false);
                    halo.transform.localPosition = new Vector3(0f, 0.20f, 0f);
                    halo.transform.localScale = new Vector3(0.52f, 0.04f, 0.52f);
                    var c = halo.GetComponent<Collider>();
                    if (c != null) Destroy(c);
                    var r = halo.GetComponent<Renderer>();
                    Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
                    var mat = new Material(sh);
                    mat.color = SelectedHalo;
                    r.sharedMaterial = mat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    selectionHaloObj = halo;
                }
            }
            _haloRenderer = selectionHaloObj.GetComponent<Renderer>();
            selectionHaloObj.SetActive(IsSelectedAsPointA);
        }

        /// <summary>
        /// Sets the node's STRICT exclusive mode (never both Extract and Insert at the same time!).
        /// </summary>
        public void SetMode(LaserNodeMode newMode, bool saveImmediately = true)
        {
            mode = newMode;
            ResolveHostContainer();
            ApplyVisualState();
            if (LaserLogisticsManager.Instance != null)
                LaserLogisticsManager.Instance.RefreshLinkColorsFor(this);
            if (saveImmediately)
                SaveSystem.RequestImmediateSave();
        }

        public void SetSelectedAsPointA(bool selected)
        {
            IsSelectedAsPointA = selected;
            if (selectionHaloObj != null)
                selectionHaloObj.SetActive(selected);
        }

        /// <summary>
        /// Automatically binds to the Chest or Machine directly underneath this node's mounting face (-transform.up)
        /// or parent hierarchy. Works on top & all 4 vertical faces of any building!
        /// </summary>
        public IItemContainer ResolveHostContainer()
        {
            HostContainer = null;
            HostEnergyContainer = null;
            HostDisplayName = "Relais";

            // 1. Check parent hierarchy first
            var parentContainer = GetComponentInParent<IItemContainer>();
            var parentEnergy = GetComponentInParent<IEnergyContainer>();
            if (parentContainer != null || parentEnergy != null)
            {
                GameObject hostGo = (parentContainer as Component)?.gameObject ?? (parentEnergy as Component)?.gameObject;
                BindHost(parentContainer, parentEnergy, hostGo);
                return HostContainer;
            }

            // 2. Probe behind the mounting base (-transform.up) for any Chest, Machine, or PowerGenerator
            Vector3 probeCenter = transform.position - transform.up * 0.24f;
            int count = Physics.OverlapSphereNonAlloc(probeCenter, 0.34f, _hostHits, ~0, QueryTriggerInteraction.Collide);
            float bestDist = float.MaxValue;
            IItemContainer bestContainer = null;
            IEnergyContainer bestEnergy = null;
            GameObject bestGo = null;

            for (int i = 0; i < count; i++)
            {
                Collider c = _hostHits[i];
                if (c == null || c.transform.IsChildOf(transform)) continue;
                var ic = c.GetComponentInParent<IItemContainer>() ?? c.GetComponentInChildren<IItemContainer>();
                var ec = c.GetComponentInParent<IEnergyContainer>() ?? c.GetComponentInChildren<IEnergyContainer>();
                if (ic == null && ec == null) continue;
                float d = Vector3.SqrMagnitude(c.ClosestPoint(probeCenter) - probeCenter);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestContainer = ic;
                    bestEnergy = ec;
                    bestGo = (ic as Component)?.gameObject ?? (ec as Component)?.gameObject;
                }
            }

            if (bestContainer != null || bestEnergy != null)
                BindHost(bestContainer, bestEnergy, bestGo);

            return HostContainer;
        }

        private void BindHost(IItemContainer container, IEnergyContainer energy, GameObject hostGo)
        {
            HostContainer = container;
            HostEnergyContainer = energy;
            if (hostGo == null) { HostDisplayName = "Machine"; return; }
            if (hostGo.GetComponent<StorageChest>() != null)      HostDisplayName = "Coffre";
            else if (hostGo.GetComponent<StorageDrawer>() is StorageDrawer dr) HostDisplayName = dr.GetMachineDisplayName();
            else if (hostGo.GetComponent<CoalFurnace>() != null)  HostDisplayName = "Four à Charbon";
            else if (hostGo.GetComponent<ElectricFurnace>() != null) HostDisplayName = "Four à Énergie";
            else if (hostGo.GetComponent<CardAssembler>() != null)   HostDisplayName = "Assembleur Cartes";
            else if (hostGo.GetComponent<SmeltingFactory>() != null) HostDisplayName = "Fonderie Multi-Slots";
            else if (hostGo.GetComponent<WaterPump>() != null)       HostDisplayName = "Pompe à Eau";
            else if (hostGo.GetComponent<OreCrusher>() != null)   HostDisplayName = "Broyeur";
            else if (hostGo.GetComponent<WoodCutter>() != null)   HostDisplayName = "Tailleuse Bois";
            else if (hostGo.GetComponent<StoneCutter>() != null)  HostDisplayName = "Tailleuse Pierre";
            else if (hostGo.GetComponent<AutoSawmill>() != null)  HostDisplayName = "Scie Auto";
            else if (hostGo.GetComponent<RoostSingle>() != null)  HostDisplayName = "Poulailler";
            else if (hostGo.GetComponent<RoostBreeder>() != null) HostDisplayName = "Éleveur";
            else if (hostGo.GetComponent<RoostCollector>() != null) HostDisplayName = "Collecteur";
            else if (hostGo.GetComponent<PowerGenerator>() != null) HostDisplayName = "Générateur";
            else HostDisplayName = hostGo.name.Replace("(Clone)", "").Trim();
        }

        public Color GetModeColor()
        {
            switch (mode)
            {
                case LaserNodeMode.Extract: return ExtractColor;
                case LaserNodeMode.Insert:  return InsertColor;
                default:                    return NeutralColor;
            }
        }

        public string GetModeLabelFr()
        {
            switch (mode)
            {
                case LaserNodeMode.Extract: return "SORTIE (Bleu)";
                case LaserNodeMode.Insert:  return "ENTRÉE (Orange)";
                default:                    return "NEUTRE / RELAIS (Blanc)";
            }
        }

        public string GetInteractionPrompt()
        {
            string title = isAdvancedNode ? "Nœud Laser Avancé" : "Nœud Laser";
            return $"{title} [{GetModeLabelFr()}] • {HostDisplayName}";
        }

        public void ApplyVisualState()
        {
            ResolveLensRenderer();
            if (lensRenderer == null) return;
            if (_lensMpb == null) _lensMpb = new MaterialPropertyBlock();

            Color col = GetModeColor();
            lensRenderer.GetPropertyBlock(_lensMpb);
            _lensMpb.SetColor(BaseColorId, col);
            _lensMpb.SetColor(ColorId, col);
            _lensMpb.SetColor(EmissionColorId, col * 2.1f);
            lensRenderer.SetPropertyBlock(_lensMpb);
        }
    }
}
