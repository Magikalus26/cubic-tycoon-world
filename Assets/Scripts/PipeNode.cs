using System;
using System.Collections.Generic;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Pipez-style logistic pipe node (Item / Energy / Fluid):
    /// - Runs strictly on FactoryTickManager (5 ticks/sec, ZERO per-frame Update)
    /// - Auto-connects dynamically to neighboring PipeNodes of the same PipeKind AND adjacent machines/chests
    /// - Configurable with the Wrench: Orange = Extract (Output), Blue = Insert (Input), Grey = Disconnected
    /// - Transfers items/FE directly by code with zero-GameObject PipeFlowVisualizer pulses!
    /// </summary>
    public class PipeNode : MonoBehaviour, IFactoryTickable
    {
        public const float LINK_RADIUS = 1.85f;
        public const float ENERGY_TRANSFER_PER_TICK = 80f;

        public PipeKind pipeKind = PipeKind.Item;
        public GameObject connectorPrefab;

        [Header("Configured Endpoint Mode (Saved & Wrench-Cyclable)")]
        public PipeEndpointMode endpointMode = PipeEndpointMode.Insert;

        private readonly List<PipeNode> _neighborPipes = new List<PipeNode>(6);
        private readonly List<Component> _neighborMachines = new List<Component>(4);
        private readonly List<GameObject> _connectorVisuals = new List<GameObject>(8);
        private readonly Collider[] _scanBuffer = new Collider[24];
        private MaterialPropertyBlock _mpb;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private static readonly Color ColExtract      = new Color(1.00f, 0.48f, 0.10f, 1f); // Orange
        private static readonly Color ColInsert       = new Color(0.18f, 0.60f, 1.00f, 1f); // Blue
        private static readonly Color ColDisconnected = new Color(0.45f, 0.48f, 0.54f, 1f); // Grey

        private static readonly Queue<PipeNode> BfsQueue = new Queue<PipeNode>(64);
        private static readonly HashSet<PipeNode> BfsVisited = new HashSet<PipeNode>();
        private static readonly List<PipeNode> ActivePipes = new List<PipeNode>(128);

        private int _rescanCounter;

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = Vector3.zero;
            col.size = new Vector3(0.55f, 0.55f, 0.55f);
            gameObject.layer = 0;

            TintCoreVisual();
        }

        private void OnEnable()
        {
            if (!ActivePipes.Contains(this)) ActivePipes.Add(this);
            FactoryTickManager.Register(this);
            RefreshConnectionsAndNotifyNeighbors();
        }

        private void OnDisable()
        {
            ActivePipes.Remove(this);
            FactoryTickManager.Unregister(this);
        }

        public static string GetPipeKindName(PipeKind kind)
        {
            switch (kind)
            {
                case PipeKind.Item:   return "Tuyau Objet";
                case PipeKind.Energy: return "Tuyau Énergie";
                case PipeKind.Fluid:  return "Tuyau Fluide";
                default:              return "Tuyau";
            }
        }

        public static string GetModeLabel(PipeEndpointMode mode)
        {
            switch (mode)
            {
                case PipeEndpointMode.Extract:      return "Extraction (Orange)";
                case PipeEndpointMode.Insert:       return "Insertion (Bleu)";
                case PipeEndpointMode.Disconnected: return "Déconnecté (Gris)";
                default:                            return "Déconnecté";
            }
        }

        public string GetInteractionPrompt(bool holdingWrench)
        {
            string kind = GetPipeKindName(pipeKind);
            string mode = GetModeLabel(endpointMode);
            if (holdingWrench)
                return $"{kind} — {mode} | Changer mode [F / Clic]";
            return $"{kind} — {mode} (Utilisez la Clé à molette)";
        }

        /// <summary>
        /// Cycles endpoint mode with the Wrench: Orange (Extract) -> Blue (Insert) -> Grey (Disconnected).
        /// </summary>
        public PipeEndpointMode CycleModeWithWrench(out string feedbackMsg)
        {
            switch (endpointMode)
            {
                case PipeEndpointMode.Extract:      endpointMode = PipeEndpointMode.Insert; break;
                case PipeEndpointMode.Insert:       endpointMode = PipeEndpointMode.Disconnected; break;
                case PipeEndpointMode.Disconnected:
                default:                            endpointMode = PipeEndpointMode.Extract; break;
            }

            RebuildConnectorVisuals();
            SaveSystem.RequestImmediateSave();
            feedbackMsg = $"{GetPipeKindName(pipeKind)} : {GetModeLabel(endpointMode)}";
            return endpointMode;
        }

        public void SetModeFromSave(PipeEndpointMode mode)
        {
            endpointMode = mode;
            RefreshConnectionsAndNotifyNeighbors();
        }

        public void RefreshConnectionsAndNotifyNeighbors()
        {
            ScanNeighbors();
            // Auto-choose smart default mode if touching a PowerGenerator (Extract) on fresh placement
            for (int i = 0; i < _neighborPipes.Count; i++)
            {
                if (_neighborPipes[i] != null)
                {
                    _neighborPipes[i].ScanNeighbors();
                    _neighborPipes[i].RebuildConnectorVisuals();
                }
            }
            RebuildConnectorVisuals();
        }

        public void ScanNeighbors()
        {
            _neighborPipes.Clear();
            _neighborMachines.Clear();

            Vector3 center = transform.position;
            int hits = Physics.OverlapSphereNonAlloc(center, LINK_RADIUS, _scanBuffer, ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hits; i++)
            {
                var c = _scanBuffer[i];
                if (c == null || c.transform.IsChildOf(transform)) continue;

                // 1. Neighboring PipeNode of same kind
                var otherPipe = c.GetComponentInParent<PipeNode>();
                if (otherPipe != null && otherPipe != this && otherPipe.pipeKind == pipeKind)
                {
                    if (!_neighborPipes.Contains(otherPipe))
                        _neighborPipes.Add(otherPipe);
                    continue;
                }

                // 2. Neighboring machine / chest compatible with this PipeKind
                if (pipeKind == PipeKind.Energy)
                {
                    var energyComp = c.GetComponentInParent<PowerGenerator>() as Component
                                  ?? c.GetComponentInParent<ElectricFurnace>() as Component;
                    if (energyComp != null && !_neighborMachines.Contains(energyComp))
                        _neighborMachines.Add(energyComp);
                }
                else if (pipeKind == PipeKind.Item)
                {
                    var itemComp = c.GetComponentInParent<StorageChest>() as Component
                                ?? c.GetComponentInParent<ElectricFurnace>() as Component
                                ?? c.GetComponentInParent<PowerGenerator>() as Component;
                    if (itemComp != null && !_neighborMachines.Contains(itemComp))
                        _neighborMachines.Add(itemComp);
                }
            }
        }

        private void TintCoreVisual()
        {
            Color tint = pipeKind == PipeKind.Energy
                ? new Color(0.96f, 0.78f, 0.16f, 1f)
                : (pipeKind == PipeKind.Fluid ? new Color(0.22f, 0.62f, 0.98f, 1f) : new Color(0.72f, 0.76f, 0.82f, 1f));

            var r = GetComponent<Renderer>() ?? GetComponentInChildren<Renderer>();
            if (r != null)
            {
                _mpb.SetColor(BaseColorId, tint);
                _mpb.SetColor(ColorId, tint);
                r.SetPropertyBlock(_mpb);
            }
        }

        public void RebuildConnectorVisuals()
        {
            for (int i = 0; i < _connectorVisuals.Count; i++)
                if (_connectorVisuals[i] != null) Destroy(_connectorVisuals[i]);
            _connectorVisuals.Clear();

            if (connectorPrefab == null) return;

            Color pipeLinkColor = pipeKind == PipeKind.Energy
                ? new Color(0.95f, 0.82f, 0.20f, 1f)
                : (pipeKind == PipeKind.Fluid ? new Color(0.24f, 0.64f, 1.0f, 1f) : new Color(0.66f, 0.70f, 0.76f, 1f));

            Color endpointColor = endpointMode == PipeEndpointMode.Extract
                ? ColExtract
                : (endpointMode == PipeEndpointMode.Insert ? ColInsert : ColDisconnected);

            // Pipe-to-pipe connector arms
            for (int i = 0; i < _neighborPipes.Count; i++)
            {
                if (_neighborPipes[i] == null) continue;
                SpawnConnectorToward(_neighborPipes[i].transform.position, pipeLinkColor, 0.50f);
            }

            // Pipe-to-machine colored flange connectors (Orange=Extract, Blue=Insert, Grey=Disconnected)
            for (int i = 0; i < _neighborMachines.Count; i++)
            {
                if (_neighborMachines[i] == null) continue;
                Vector3 targetPt = _neighborMachines[i].transform.position + Vector3.up * 0.65f;
                SpawnConnectorToward(targetPt, endpointColor, 0.65f);
            }
        }

        private void SpawnConnectorToward(Vector3 targetWorldPos, Color flangeColor, float lengthFraction)
        {
            Vector3 delta = targetWorldPos - transform.position;
            float dist = delta.magnitude;
            if (dist < 0.05f) return;

            GameObject arm = Instantiate(connectorPrefab, transform);
            arm.name = "PipeArm";
            arm.transform.localPosition = Vector3.zero;
            arm.transform.rotation = Quaternion.LookRotation(delta.normalized, Vector3.up);

            // Pipe_Connector extends ~0.50m along +Z -> scale Z cleanly to bridge to neighbor
            float zScale = Mathf.Clamp((dist * lengthFraction) / 0.50f, 0.6f, 3.2f);
            arm.transform.localScale = new Vector3(1f, 1f, zScale);

            foreach (var c in arm.GetComponentsInChildren<Collider>(true)) Destroy(c);

            var r = arm.GetComponentInChildren<Renderer>();
            if (r != null)
            {
                var mpb = new MaterialPropertyBlock();
                mpb.SetColor(BaseColorId, flangeColor);
                mpb.SetColor(ColorId, flangeColor);
                // Slot 1 is the colorable flange collar on Pipe_Connector.fbx
                int matIndex = r.sharedMaterials != null && r.sharedMaterials.Length > 1 ? 1 : 0;
                r.SetPropertyBlock(mpb, matIndex);
            }

            _connectorVisuals.Add(arm);
        }

        public void OnFactoryTick(float tickDelta)
        {
            // Periodically rescan neighbors (every 5 ticks = 1s) in case a machine was placed right next to an existing pipe
            _rescanCounter++;
            if (_rescanCounter >= 5)
            {
                _rescanCounter = 0;
                int prevCount = _neighborPipes.Count + _neighborMachines.Count;
                ScanNeighbors();
                if (_neighborPipes.Count + _neighborMachines.Count != prevCount)
                    RebuildConnectorVisuals();
            }

            if (endpointMode != PipeEndpointMode.Extract || _neighborMachines.Count == 0)
                return;

            if (pipeKind == PipeKind.Energy)
                ExecuteEnergyTransfer();
            else if (pipeKind == PipeKind.Item)
                ExecuteItemTransfer();
        }

        private void ExecuteEnergyTransfer()
        {
            // Find an extracting IEnergyContainer connected to this pipe
            IEnergyContainer source = null;
            for (int i = 0; i < _neighborMachines.Count; i++)
            {
                if (_neighborMachines[i] is IEnergyContainer ec && ec.CanExtractEnergy)
                {
                    source = ec;
                    break;
                }
            }
            if (source == null) return;

            // BFS across connected Energy pipes to find all Insert endpoints
            CollectConnectedNetwork();
            foreach (var node in BfsVisited)
            {
                if (node == null || node.endpointMode != PipeEndpointMode.Insert) continue;
                for (int m = 0; m < node._neighborMachines.Count; m++)
                {
                    if (node._neighborMachines[m] is IEnergyContainer sink && sink.CanReceiveEnergy)
                    {
                        float pulled = source.ExtractEnergy(ENERGY_TRANSFER_PER_TICK);
                        if (pulled <= 0f) return;

                        float accepted = sink.ReceiveEnergy(pulled);
                        if (accepted > 0f)
                        {
                            PipeFlowVisualizer.SpawnPulse(transform.position, node.transform.position, PipeKind.Energy);
                        }
                        // Return unused portion if sink filled up
                        float leftover = pulled - accepted;
                        if (leftover > 0.01f && source is PowerGenerator pg)
                            pg.RestoreState(pg.EnergyStored + leftover, pg.CoalStored, pg.BurnTimeRemaining);
                    }
                }
            }
        }

        private void ExecuteItemTransfer()
        {
            CollectConnectedNetwork();

            // Iterate over every attached IItemContainer source (so an adjacent empty container never blocks a non-empty one!)
            for (int s = 0; s < _neighborMachines.Count; s++)
            {
                if (!(_neighborMachines[s] is IItemContainer source)) continue;

                foreach (var node in BfsVisited)
                {
                    if (node == null || node.endpointMode != PipeEndpointMode.Insert) continue;
                    for (int m = 0; m < node._neighborMachines.Count; m++)
                    {
                        if (node._neighborMachines[m] is IItemContainer sink && !ReferenceEquals(sink, source))
                        {
                            if (source.TryExtractItem(out ResourceType itemType, 1, out int qty) && qty > 0)
                            {
                                if (sink.TryInsertItem(itemType, qty))
                                {
                                    PipeFlowVisualizer.SpawnPulse(transform.position, node.transform.position, PipeKind.Item);
                                    return; // 1 item per tick per extraction endpoint
                                }
                                else
                                {
                                    source.TryInsertItem(itemType, qty);
                                }
                            }
                        }
                    }
                }
            }
        }

        private void CollectConnectedNetwork()
        {
            BfsQueue.Clear();
            BfsVisited.Clear();
            BfsQueue.Enqueue(this);
            BfsVisited.Add(this);

            while (BfsQueue.Count > 0)
            {
                var cur = BfsQueue.Dequeue();
                for (int i = 0; i < cur._neighborPipes.Count; i++)
                {
                    var nxt = cur._neighborPipes[i];
                    if (nxt != null && !BfsVisited.Contains(nxt))
                    {
                        BfsVisited.Add(nxt);
                        BfsQueue.Enqueue(nxt);
                    }
                }
            }
        }

        public static void RefreshAllPipesInScene()
        {
            for (int i = 0; i < ActivePipes.Count; i++)
            {
                if (ActivePipes[i] != null)
                {
                    ActivePipes[i].ScanNeighbors();
                    ActivePipes[i].RebuildConnectorVisuals();
                }
            }
        }
    }
}
