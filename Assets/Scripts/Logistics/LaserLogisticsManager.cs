using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CubicTycoon
{
    [Serializable]
    public class SavedLaserLinkData
    {
        public string nodeIdA;
        public string nodeIdB;
    }

    /// <summary>
    /// Physical LaserIO Logistics Manager (60 FPS on iPhone 16e Safari WebGL):
    /// - Manages all LaserNode instances and undirected 3D laser beam links (max 24m per segment)
    /// - Renders lightweight 2-point LineRenderer beams colored Cyan (Extract) -> Orange (Insert)
    ///   with pooled zero-GC glowing light pulses traveling along beams during item transfers
    /// - Executes multi-hop BFS item transfer strictly at 5 ticks/sec on FactoryTickManager
    /// </summary>
    public class LaserLogisticsManager : MonoBehaviour, IFactoryTickable
    {
        public const float MAX_LASER_RANGE = 24.0f;
        private const int PULSE_POOL_SIZE = 32;

        public static LaserLogisticsManager Instance { get; private set; }

        private class LaserLink
        {
            public LaserNode A;
            public LaserNode B;
            public LineRenderer Beam;
            public GameObject BeamGo;
        }

        private struct BeamPulse
        {
            public Transform Tr;
            public Renderer Rend;
            public Vector3 StartPos;
            public Vector3 EndPos;
            public float Progress;
            public float Speed;
            public bool Active;
        }

        private readonly List<LaserNode> _nodes = new List<LaserNode>(64);
        private readonly Dictionary<string, LaserNode> _nodeById = new Dictionary<string, LaserNode>(64);
        private readonly List<LaserLink> _links = new List<LaserLink>(64);
        private readonly Dictionary<LaserNode, List<LaserLink>> _adj = new Dictionary<LaserNode, List<LaserLink>>(64);

        // Reusable zero-GC BFS buffers
        private readonly Queue<LaserNode> _bfsQueue = new Queue<LaserNode>(32);
        private readonly HashSet<LaserNode> _bfsVisited = new HashSet<LaserNode>();
        private readonly Dictionary<LaserNode, LaserNode> _bfsParent = new Dictionary<LaserNode, LaserNode>(32);
        private readonly List<LaserNode> _reachableInserts = new List<LaserNode>(16);

        private Material _beamMaterial;
        private Material _pulseMaterial;
        private BeamPulse[] _pulsePool;
        private int _pulseCursor;

        public IReadOnlyList<LaserNode> AllNodes => _nodes;
        public int ActiveLinkCount => _links.Count;

        public static LaserLogisticsManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<LaserLogisticsManager>();
            if (Instance == null)
            {
                var go = new GameObject("LaserLogisticsManager");
                Instance = go.AddComponent<LaserLogisticsManager>();
            }
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            InitSharedMaterialsAndPulsePool();
        }

        private void OnEnable()
        {
            FactoryTickManager.Register(this);
        }

        private void OnDisable()
        {
            FactoryTickManager.Unregister(this);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void InitSharedMaterialsAndPulsePool()
        {
            // Lightweight unlit vertex-colored material so LineRenderer gradients render brightly on URP Mobile/WebGL
            Shader beamSh = Shader.Find("Sprites/Default")
                         ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                         ?? Shader.Find("Universal Render Pipeline/Unlit");
            _beamMaterial = new Material(beamSh);
            _beamMaterial.color = Color.white;

            Shader pulseSh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _pulseMaterial = new Material(pulseSh);
            _pulseMaterial.color = new Color(0.75f, 0.96f, 1.0f, 1f);

            _pulsePool = new BeamPulse[PULSE_POOL_SIZE];
            for (int i = 0; i < PULSE_POOL_SIZE; i++)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                c.name = $"LaserPulse_{i}";
                c.transform.SetParent(transform, false);
                c.transform.localScale = Vector3.one * 0.11f;
                var col = c.GetComponent<Collider>();
                if (col != null) Destroy(col);
                var r = c.GetComponent<Renderer>();
                r.sharedMaterial = _pulseMaterial;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                c.SetActive(false);
                _pulsePool[i] = new BeamPulse { Tr = c.transform, Rend = r, Active = false };
            }
        }

        public void RegisterNode(LaserNode node)
        {
            if (node == null) return;
            if (!_nodes.Contains(node)) _nodes.Add(node);
            if (!string.IsNullOrEmpty(node.nodeId)) _nodeById[node.nodeId] = node;
            if (!_adj.ContainsKey(node)) _adj[node] = new List<LaserLink>(4);
        }

        public void UnregisterNode(LaserNode node)
        {
            if (node == null) return;
            _nodes.Remove(node);
            if (!string.IsNullOrEmpty(node.nodeId) && _nodeById.TryGetValue(node.nodeId, out var cur) && cur == node)
                _nodeById.Remove(node.nodeId);

            // Destroy all laser beams attached to this node cleanly
            for (int i = _links.Count - 1; i >= 0; i--)
            {
                var link = _links[i];
                if (link.A == node || link.B == node)
                    RemoveLinkInternal(i);
            }
            _adj.Remove(node);
        }

        public LaserNode FindNodeById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return _nodeById.TryGetValue(id, out var n) ? n : null;
        }

        public bool AreLinked(LaserNode a, LaserNode b)
        {
            return FindLinkIndex(a, b) >= 0;
        }

        public int CountLinksForNode(LaserNode node)
        {
            if (node == null) return 0;
            int count = 0;
            for (int i = 0; i < _links.Count; i++)
            {
                if (_links[i].A == node || _links[i].B == node) count++;
            }
            return count;
        }

        private int FindLinkIndex(LaserNode a, LaserNode b)
        {
            for (int i = 0; i < _links.Count; i++)
            {
                var l = _links[i];
                if ((l.A == a && l.B == b) || (l.A == b && l.B == a))
                    return i;
            }
            return -1;
        }

        /// <summary>
        /// Creates a 3D laser beam between node A and node B (<= 24m), or removes it if already linked.
        /// </summary>
        public bool ToggleLink(LaserNode a, LaserNode b, out string message, out bool linkedNow)
        {
            linkedNow = false;
            if (a == null || b == null || a == b)
            {
                message = "Sélectionnez deux nœuds laser distincts !";
                return false;
            }

            int existing = FindLinkIndex(a, b);
            if (existing >= 0)
            {
                RemoveLinkInternal(existing);
                SaveSystem.RequestImmediateSave();
                message = "Liaison laser supprimée.";
                return true;
            }

            float dist = Vector3.Distance(a.EmitterWorldPos, b.EmitterWorldPos);
            if (dist > MAX_LASER_RANGE + 0.05f)
            {
                message = $"Trop éloigné ({dist:F1}m > {MAX_LASER_RANGE:F0}m max) ! Posez un nœud relais.";
                return false;
            }

            CreateLink(a, b, save: true);
            linkedNow = true;
            message = $"Liaison laser active ({dist:F1}m) !";
            return true;
        }

        public bool CreateLink(LaserNode a, LaserNode b, bool save = false)
        {
            if (a == null || b == null || a == b) return false;
            if (FindLinkIndex(a, b) >= 0) return false;
            RegisterNode(a);
            RegisterNode(b);

            var beamGo = new GameObject($"LaserBeam_{a.nodeId}_{b.nodeId}");
            beamGo.transform.SetParent(transform, false);
            var lr = beamGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = 0.045f;
            lr.endWidth = 0.045f;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = _beamMaterial;
            lr.SetPosition(0, a.EmitterWorldPos);
            lr.SetPosition(1, b.EmitterWorldPos);

            var link = new LaserLink { A = a, B = b, Beam = lr, BeamGo = beamGo };
            _links.Add(link);
            _adj[a].Add(link);
            _adj[b].Add(link);
            UpdateBeamVisual(link);

            if (save) SaveSystem.RequestImmediateSave();
            return true;
        }

        private void RemoveLinkInternal(int idx)
        {
            if (idx < 0 || idx >= _links.Count) return;
            var link = _links[idx];
            if (link.A != null && _adj.TryGetValue(link.A, out var la)) la.Remove(link);
            if (link.B != null && _adj.TryGetValue(link.B, out var lb)) lb.Remove(link);
            if (link.BeamGo != null) Destroy(link.BeamGo);
            _links.RemoveAt(idx);
        }

        public void ClearAllLinks()
        {
            for (int i = _links.Count - 1; i >= 0; i--)
                RemoveLinkInternal(i);
        }

        public void RefreshLinkColorsFor(LaserNode node)
        {
            if (node == null || !_adj.TryGetValue(node, out var list)) return;
            for (int i = 0; i < list.Count; i++)
                UpdateBeamVisual(list[i]);
        }

        private void UpdateBeamVisual(LaserLink link)
        {
            if (link == null || link.Beam == null || link.A == null || link.B == null) return;
            link.Beam.SetPosition(0, link.A.EmitterWorldPos);
            link.Beam.SetPosition(1, link.B.EmitterWorldPos);

            Color colA = ResolveEndpointBeamColor(link.A, link.B);
            Color colB = ResolveEndpointBeamColor(link.B, link.A);
            link.Beam.startColor = colA;
            link.Beam.endColor = colB;
        }

        private static Color ResolveEndpointBeamColor(LaserNode self, LaserNode other)
        {
            if (self.mode == LaserNodeMode.Extract) return LaserNode.ExtractColor;
            if (self.mode == LaserNodeMode.Insert)  return LaserNode.InsertColor;
            // Neutral relay inherits a softer blend toward its active neighbor
            if (other.mode == LaserNodeMode.Extract) return Color.Lerp(LaserNode.NeutralColor, LaserNode.ExtractColor, 0.55f);
            if (other.mode == LaserNodeMode.Insert)  return Color.Lerp(LaserNode.NeutralColor, LaserNode.InsertColor, 0.55f);
            return new Color(0.85f, 0.94f, 1.0f, 0.85f);
        }

        private void Update()
        {
            // Animate pooled light pulses smoothly at 60 FPS (zero GC!)
            if (_pulsePool == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            for (int i = 0; i < _pulsePool.Length; i++)
            {
                if (!_pulsePool[i].Active) continue;
                _pulsePool[i].Progress += dt * _pulsePool[i].Speed;
                if (_pulsePool[i].Progress >= 1f)
                {
                    _pulsePool[i].Active = false;
                    if (_pulsePool[i].Tr != null) _pulsePool[i].Tr.gameObject.SetActive(false);
                }
                else if (_pulsePool[i].Tr != null)
                {
                    _pulsePool[i].Tr.position = Vector3.Lerp(_pulsePool[i].StartPos, _pulsePool[i].EndPos, _pulsePool[i].Progress);
                    _pulsePool[i].Tr.Rotate(Vector3.one, 360f * dt);
                }
            }
        }

        private void SpawnPulseAlongPath(LaserNode target)
        {
            if (_pulsePool == null) return;
            // Trace path backwards from target to source via _bfsParent
            LaserNode cur = target;
            int safety = 0;
            while (_bfsParent.TryGetValue(cur, out var prev) && prev != null && safety++ < 16)
            {
                SpawnSinglePulse(prev.EmitterWorldPos, cur.EmitterWorldPos);
                cur = prev;
            }
        }

        private void SpawnSinglePulse(Vector3 start, Vector3 end)
        {
            if (_pulsePool == null) return;
            Camera cam = Camera.main;
            if (cam != null && (cam.transform.position - start).sqrMagnitude > 55f * 55f) return;

            int idx = _pulseCursor;
            _pulseCursor = (_pulseCursor + 1) % _pulsePool.Length;
            ref var p = ref _pulsePool[idx];
            if (p.Tr == null) return;
            float dist = Mathf.Max(0.5f, Vector3.Distance(start, end));
            p.StartPos = start;
            p.EndPos = end;
            p.Progress = 0f;
            p.Speed = Mathf.Clamp(11.0f / dist, 1.4f, 4.5f);
            p.Active = true;
            p.Tr.position = start;
            p.Tr.gameObject.SetActive(true);
        }

        // ==========================================================
        // 5 Hz SIMULATION TICK — MULTI-HOP LASER ITEM TRANSFER
        // ==========================================================
        public void OnFactoryTick(float tickDelta)
        {
            if (_links.Count == 0) return;

            for (int i = 0; i < _nodes.Count; i++)
            {
                LaserNode srcNode = _nodes[i];
                if (srcNode == null || !srcNode.isActiveAndEnabled || srcNode.mode != LaserNodeMode.Extract)
                    continue;

                if (srcNode.HostContainer == null && srcNode.HostEnergyContainer == null)
                    srcNode.ResolveHostContainer();
                IItemContainer src = srcNode.HostContainer;
                IEnergyContainer srcEnergy = srcNode.HostEnergyContainer;
                if (src == null && srcEnergy == null) continue;

                // Find all Insert nodes reachable via connected laser beams (supports Neutral relays!)
                FindReachableInsertNodes(srcNode);
                if (_reachableInserts.Count == 0) continue;

                // 1. Transfer FE Energy along laser beams (PowerGenerator -> ElectricFurnace / OreCrusher / WaterPump)
                if (srcEnergy != null && srcEnergy.CanExtractEnergy)
                {
                    float feBudget = srcNode.isAdvancedNode ? 240f : 120f;
                    for (int t = 0; t < _reachableInserts.Count && feBudget > 0.5f && srcEnergy.CanExtractEnergy; t++)
                    {
                        LaserNode dstNode = _reachableInserts[t];
                        if (dstNode == null || !dstNode.isActiveAndEnabled) continue;
                        if (dstNode.HostContainer == null && dstNode.HostEnergyContainer == null) dstNode.ResolveHostContainer();
                        IEnergyContainer dstEnergy = dstNode.HostEnergyContainer;
                        if (dstEnergy == null || ReferenceEquals(dstEnergy, srcEnergy) || !dstEnergy.CanReceiveEnergy) continue;

                        float room = Mathf.Max(0f, dstEnergy.EnergyCapacity - dstEnergy.EnergyStored);
                        float want = Mathf.Min(feBudget, room);
                        if (want <= 0.1f) continue;

                        float pulled = srcEnergy.ExtractEnergy(want);
                        if (pulled > 0f)
                        {
                            float accepted = dstEnergy.ReceiveEnergy(pulled);
                            if (accepted > 0f)
                            {
                                feBudget -= accepted;
                                SpawnPulseAlongPath(dstNode);
                            }
                        }
                    }
                }

                // 2. Transfer Items along laser beams
                if (src != null)
                {
                    int budget = srcNode.ItemsPerTick;
                    for (int t = 0; t < _reachableInserts.Count && budget > 0; t++)
                    {
                        LaserNode dstNode = _reachableInserts[t];
                        if (dstNode == null || !dstNode.isActiveAndEnabled) continue;
                        if (dstNode.HostContainer == null && dstNode.HostEnergyContainer == null) dstNode.ResolveHostContainer();
                        IItemContainer dst = dstNode.HostContainer;
                        if (dst == null || ReferenceEquals(dst, src)) continue;

                        int moved = TransferItems(src, dst, budget);
                        if (moved > 0)
                        {
                            budget -= moved;
                            SpawnPulseAlongPath(dstNode);
                        }
                    }
                }
            }
        }

        private void FindReachableInsertNodes(LaserNode start)
        {
            _bfsQueue.Clear();
            _bfsVisited.Clear();
            _bfsParent.Clear();
            _reachableInserts.Clear();

            _bfsVisited.Add(start);
            _bfsQueue.Enqueue(start);

            while (_bfsQueue.Count > 0)
            {
                var cur = _bfsQueue.Dequeue();
                if (!_adj.TryGetValue(cur, out var edges)) continue;

                for (int i = 0; i < edges.Count; i++)
                {
                    var e = edges[i];
                    var next = e.A == cur ? e.B : e.A;
                    if (next == null || !_bfsVisited.Add(next)) continue;

                    _bfsParent[next] = cur;
                    if (next.mode == LaserNodeMode.Insert)
                        _reachableInserts.Add(next);
                    // Continue BFS through Neutral relays (and other linked nodes) to reach downstream Insert nodes
                    _bfsQueue.Enqueue(next);
                }
            }
        }

        /// <summary>
        /// Smart zero-loss transfer: when extracting from a StorageChest into a picky machine (e.g. CoalFurnace),
        /// scans all chest slots so incompatible items in slot 0 never block compatible ores/fuel in other slots!
        /// </summary>
        private static int TransferItems(IItemContainer src, IItemContainer dst, int maxAmount)
        {
            // Respect exact remaining room when targeting a StorageDrawer (80 -> 100,000) so zero items are lost at cap!
            int cappedMax = maxAmount;
            if (dst is StorageDrawer dstDrawer)
            {
                int room = dstDrawer.MaxCapacity - dstDrawer.StoredCount;
                if (room <= 0) return 0;
                cappedMax = Mathf.Min(cappedMax, room);
            }

            if (src is StorageChest chest)
            {
                int cap = chest.SlotCapacity;
                for (int s = 0; s < cap; s++)
                {
                    var slot = chest.GetSlot(s);
                    if (!slot.hasItem || slot.count <= 0) continue;
                    if (ResourceNode.IsAEDisk(slot.resourceType, out _, out _)) continue;

                    int want = Mathf.Min(cappedMax, slot.count);
                    if (dst.TryInsertItem(slot.resourceType, want))
                    {
                        chest.TryRemoveFromSlot(s, want, out _, out int removed);
                        if (removed > 0) return removed;
                    }
                }
                return 0;
            }

            if (src.TryExtractItem(out ResourceType extractedType, cappedMax, out int extracted) && extracted > 0)
            {
                if (dst.TryInsertItem(extractedType, extracted))
                    return extracted;

                // Target rejected item -> return cleanly to source so zero items are ever lost!
                src.TryInsertItem(extractedType, extracted);
            }
            return 0;
        }

        public List<SavedLaserLinkData> ExportSavedLinks()
        {
            var list = new List<SavedLaserLinkData>(_links.Count);
            for (int i = 0; i < _links.Count; i++)
            {
                var l = _links[i];
                if (l.A != null && l.B != null && !string.IsNullOrEmpty(l.A.nodeId) && !string.IsNullOrEmpty(l.B.nodeId))
                {
                    list.Add(new SavedLaserLinkData { nodeIdA = l.A.nodeId, nodeIdB = l.B.nodeId });
                }
            }
            return list;
        }

        public void RestoreSavedLinks(List<SavedLaserLinkData> savedLinks)
        {
            ClearAllLinks();
            if (savedLinks == null) return;
            for (int i = 0; i < savedLinks.Count; i++)
            {
                var s = savedLinks[i];
                if (s == null) continue;
                var a = FindNodeById(s.nodeIdA);
                var b = FindNodeById(s.nodeIdB);
                if (a != null && b != null)
                    CreateLink(a, b, save: false);
            }
        }
    }
}
