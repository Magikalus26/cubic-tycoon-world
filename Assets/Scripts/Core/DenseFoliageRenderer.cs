using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

namespace CubicTycoon
{
    /// <summary>
    /// Ultra-dense GPU-Instanced foliage renderer engineered for locked 60 FPS on iPhone 16e (Safari iOS / WebGL):
    /// - Streams 32m x 32m foliage chunks dynamically around the camera across the entire 1600m x 1600m world.
    /// - Renders 10,000+ wind-swaying grass clumps, 4 flower varieties, bushes & pebbles in pure
    ///   Graphics.DrawMeshInstanced batches (<= 1023 per batch, ZERO GameObjects, ZERO Colliders).
    /// - 0 ms CPU wind animation (handled 100% by Foliage_WindCel.shader GPU vertex shader) + smooth GPU fade (48m -> 68m).
    /// - Per-chunk Camera Frustum Culling (GeometryUtility.TestPlanesAABB) + distance culling (70m).
    /// - Automatic Building Clearance: whenever a chest, furnace, generator or AE2 machine is placed/loaded,
    ///   grass and flowers automatically clear beneath its footprint (and regrow when dismantled!).
    /// </summary>
    public class DenseFoliageRenderer : MonoBehaviour
    {
        [Serializable]
        public class FoliageLayer
        {
            public string name;
            public Mesh mesh;
            public Material material;
            public float minScale = 0.85f;
            public float maxScale = 1.40f;
            public float weight = 1.0f;
            public bool isGrass = true;
            public bool isFlower = false;
            public bool allowInDesert = false;
            public bool allowOnRock = false;
            public float yOffset = -0.04f;
        }

        [Header("References")]
        public Terrain terrain;
        public Camera targetCamera;
        public FoliageLayer[] layers;

        [Header("Streaming & Performance Tuning (iPhone 16e 60 FPS)")]
        [SerializeField] private float chunkSize = 32f;
        [SerializeField] private float renderRadius = 70f;
        [SerializeField] private int instancesPerChunk = 540;
        [SerializeField] private float waterElevation = 8.0f;
        [SerializeField] private float frameBuildBudgetMs = 5.0f;
        [SerializeField] private int maxCachedChunks = 48;
        [SerializeField] private int worldSeed = 884217;

        public int LastRenderedChunks { get; private set; }
        public int LastRenderedInstances { get; private set; }
        public int CachedChunkCount => _chunks.Count;
        public static int RegisteredFootprintCount => _footprints.Count;

        private struct BuildingFootprint
        {
            public Vector2 centerXZ;
            public float radiusSq;
            public float radius;
        }

        private class FoliageChunk
        {
            public Vector2Int coord;
            public Bounds worldBounds;
            public float lastUsedTime;
            // Per-layer pre-baked GPU batches (list of arrays <= 1023 ready for direct DrawMeshInstanced with 0 per-frame copy!)
            public List<Matrix4x4[]>[] layerBatches;
            public List<int>[] layerBatchCounts;
        }

        private static DenseFoliageRenderer _instance;
        private static readonly Dictionary<int, BuildingFootprint> _footprints = new Dictionary<int, BuildingFootprint>(64);
        private static readonly HashSet<Vector2Int> _dirtyChunks = new HashSet<Vector2Int>();

        private readonly Dictionary<Vector2Int, FoliageChunk> _chunks = new Dictionary<Vector2Int, FoliageChunk>(64);
        private readonly Plane[] _frustumPlanes = new Plane[6];
        private readonly Stopwatch _buildSw = new Stopwatch();
        private float _totalWeight;

        private const int MAX_BATCH = 1023;
        private static readonly Vector2 SPAWN_XZ = new Vector2(236f, 248f);

        private void OnEnable()
        {
            _instance = this;
        }

        private void OnDisable()
        {
            if (_instance == this) _instance = null;
        }

        private void Start()
        {
            if (terrain == null) terrain = Terrain.activeTerrain;
            if (targetCamera == null) targetCamera = Camera.main;

            // Ensure GPU Instancing is strictly enabled on every foliage material
            _totalWeight = 0f;
            if (layers != null)
            {
                for (int i = 0; i < layers.Length; i++)
                {
                    if (layers[i] == null) continue;
                    _totalWeight += Mathf.Max(0.01f, layers[i].weight);
                    if (layers[i].material != null)
                    {
                        layers[i].material.enableInstancing = true;
                    }
                }
            }
        }

        /// <summary>
        /// Automatically clears grass & flowers beneath a placed chest, machine, generator or AE2 block.
        /// Called automatically by DismantleableBuilding.OnEnable().
        /// </summary>
        public static void RegisterBuildingFootprint(int instanceId, Vector3 worldPos, float clearRadius = 1.65f)
        {
            var fp = new BuildingFootprint
            {
                centerXZ = new Vector2(worldPos.x, worldPos.z),
                radius = clearRadius,
                radiusSq = clearRadius * clearRadius
            };
            _footprints[instanceId] = fp;
            MarkFootprintDirty(fp);
        }

        /// <summary>
        /// Allows grass to regrow cleanly when a building is dismantled.
        /// Called automatically by DismantleableBuilding.OnDisable().
        /// </summary>
        public static void UnregisterBuildingFootprint(int instanceId)
        {
            if (_footprints.TryGetValue(instanceId, out BuildingFootprint fp))
            {
                _footprints.Remove(instanceId);
                MarkFootprintDirty(fp);
            }
        }

        private static void MarkFootprintDirty(BuildingFootprint fp)
        {
            float cs = _instance != null ? _instance.chunkSize : 32f;
            int minCx = Mathf.FloorToInt((fp.centerXZ.x - fp.radius - 1f) / cs);
            int maxCx = Mathf.FloorToInt((fp.centerXZ.x + fp.radius + 1f) / cs);
            int minCz = Mathf.FloorToInt((fp.centerXZ.y - fp.radius - 1f) / cs);
            int maxCz = Mathf.FloorToInt((fp.centerXZ.y + fp.radius + 1f) / cs);

            for (int cz = minCz; cz <= maxCz; cz++)
            {
                for (int cx = minCx; cx <= maxCx; cx++)
                {
                    _dirtyChunks.Add(new Vector2Int(cx, cz));
                }
            }
        }

        private void Update()
        {
            if (terrain == null) terrain = Terrain.activeTerrain;
            if (targetCamera == null) targetCamera = Camera.main;
            if (terrain == null || targetCamera == null || layers == null || layers.Length == 0 || _totalWeight <= 0f)
                return;

            LastRenderedChunks = 0;
            LastRenderedInstances = 0;

            // Rebuild any chunk dirtied by a newly placed or dismantled building
            if (_dirtyChunks.Count > 0)
            {
                foreach (var dc in _dirtyChunks)
                {
                    _chunks.Remove(dc);
                }
                _dirtyChunks.Clear();
            }

            Vector3 camPos = targetCamera.transform.position;
            GeometryUtility.CalculateFrustumPlanes(targetCamera, _frustumPlanes);

            int camCx = Mathf.FloorToInt(camPos.x / chunkSize);
            int camCz = Mathf.FloorToInt(camPos.z / chunkSize);
            int radChunks = Mathf.CeilToInt(renderRadius / chunkSize);
            float maxDistSq = (renderRadius + chunkSize * 0.85f) * (renderRadius + chunkSize * 0.85f);
            float now = Time.time;

            _buildSw.Restart();

            for (int dz = -radChunks; dz <= radChunks; dz++)
            {
                for (int dx = -radChunks; dx <= radChunks; dx++)
                {
                    Vector2Int cc = new Vector2Int(camCx + dx, camCz + dz);
                    float chunkCenterX = (cc.x + 0.5f) * chunkSize;
                    float chunkCenterZ = (cc.y + 0.5f) * chunkSize;
                    float ddx = chunkCenterX - camPos.x;
                    float ddz = chunkCenterZ - camPos.z;
                    if (ddx * ddx + ddz * ddz > maxDistSq) continue;

                    if (!_chunks.TryGetValue(cc, out FoliageChunk chunk))
                    {
                        // Respect strict < 4.5ms per-frame build budget so there is ZERO stutter!
                        if (_buildSw.Elapsed.TotalMilliseconds >= frameBuildBudgetMs)
                            continue;

                        chunk = BuildChunk(cc);
                        _chunks[cc] = chunk;
                    }

                    chunk.lastUsedTime = now;

                    // Per-chunk Frustum Culling -> chunks behind camera cost 0 GPU draw calls!
                    if (chunk.worldBounds.size.sqrMagnitude > 0.01f &&
                        !GeometryUtility.TestPlanesAABB(_frustumPlanes, chunk.worldBounds))
                    {
                        continue;
                    }

                    DrawChunk(chunk);
                    LastRenderedChunks++;
                }
            }

            // Trim LRU cache if player traveled far across the 1600m world
            if (_chunks.Count > maxCachedChunks)
            {
                EvictOldestChunks();
            }
        }

        private FoliageChunk BuildChunk(Vector2Int cc)
        {
            TerrainData td = terrain.terrainData;
            Vector3 tPos = terrain.transform.position;
            float tSizeX = td.size.x;
            float tSizeZ = td.size.z;

            int layerCount = layers.Length;
            var chunk = new FoliageChunk
            {
                coord = cc,
                lastUsedTime = Time.time,
                layerBatches = new List<Matrix4x4[]>[layerCount],
                layerBatchCounts = new List<int>[layerCount]
            };

            float minX = cc.x * chunkSize;
            float minZ = cc.y * chunkSize;

            // Skip chunks strictly outside terrain (infinite ocean)
            if (minX + chunkSize < tPos.x + 4f || minX > tPos.x + tSizeX - 4f ||
                minZ + chunkSize < tPos.z + 4f || minZ > tPos.z + tSizeZ - 4f)
            {
                chunk.worldBounds = new Bounds(Vector3.zero, Vector3.zero);
                return chunk;
            }

            // Collect building footprints overlapping this chunk for ultra-fast O(k) check
            List<BuildingFootprint> localFootprints = null;
            foreach (var kv in _footprints)
            {
                BuildingFootprint fp = kv.Value;
                if (fp.centerXZ.x + fp.radius >= minX && fp.centerXZ.x - fp.radius <= minX + chunkSize &&
                    fp.centerXZ.y + fp.radius >= minZ && fp.centerXZ.y - fp.radius <= minZ + chunkSize)
                {
                    if (localFootprints == null) localFootprints = new List<BuildingFootprint>(4);
                    localFootprints.Add(fp);
                }
            }

            var tempLists = new List<Matrix4x4>[layerCount];
            for (int i = 0; i < layerCount; i++) tempLists[i] = new List<Matrix4x4>(64);

            int seed = unchecked(worldSeed ^ (cc.x * 73856093) ^ (cc.y * 19349663));
            var rng = new System.Random(seed);

            float minY = float.MaxValue;
            float maxY = float.MinValue;
            int totalAdded = 0;

            for (int k = 0; k < instancesPerChunk; k++)
            {
                float wx = minX + (float)rng.NextDouble() * chunkSize;
                float wz = minZ + (float)rng.NextDouble() * chunkSize;

                float nx = (wx - tPos.x) / tSizeX;
                float nz = (wz - tPos.z) / tSizeZ;
                if (nx <= 0.005f || nx >= 0.995f || nz <= 0.005f || nz >= 0.995f) continue;

                float wy = tPos.y + td.GetInterpolatedHeight(nx, nz);
                if (wy < waterElevation + 1.05f) continue;

                float slope = td.GetSteepness(nx, nz);
                if (slope > 34f) continue;

                // Keep immediate spawn tile tidy
                float dsx = wx - SPAWN_XZ.x;
                float dsz = wz - SPAWN_XZ.y;
                if (dsx * dsx + dsz * dsz < 4.8f) continue;

                // Automatic Building Clearance: NEVER poke grass/flowers through chests or machines!
                if (localFootprints != null)
                {
                    bool blocked = false;
                    for (int f = 0; f < localFootprints.Count; f++)
                    {
                        float fx = wx - localFootprints[f].centerXZ.x;
                        float fz = wz - localFootprints[f].centerXZ.y;
                        if (fx * fx + fz * fz < localFootprints[f].radiusSq)
                        {
                            blocked = true;
                            break;
                        }
                    }
                    if (blocked) continue;
                }

                // Biome rules matching Terrain_StylizedCel.shader
                float biomeWarp = (Mathf.PerlinNoise(wx * 0.0045f + 11.3f, wz * 0.0045f + 4.7f) - 0.5f) * 100f;
                float nearDesertDist = Vector2.Distance(new Vector2(wx, wz), new Vector2(330f, 195f))
                                       + (Mathf.PerlinNoise(wx * 0.018f, wz * 0.018f) - 0.5f) * 26f;
                bool isDesert = (wz + biomeWarp < -65f) || (wy < waterElevation + 2.6f) || (nearDesertDist < 54f);
                bool isSnow = (wy > 40f) || (wz + biomeWarp > 540f && wy > 14f);
                bool isRocky = slope > 21f;

                int layerIdx = PickLayerIndex(rng);
                FoliageLayer layer = layers[layerIdx];
                if (layer == null || layer.mesh == null || layer.material == null) continue;

                if (isDesert && !layer.allowInDesert) continue;
                if (isSnow && !layer.allowOnRock) continue;
                if (isRocky && !layer.allowOnRock) continue;

                // Organic meadow clumping (flowers cluster in joyful colorful patches; grass covers richly!)
                if (layer.isFlower)
                {
                    float flowerCluster = Mathf.PerlinNoise(wx * 0.075f + layerIdx * 23.7f, wz * 0.075f + 13.1f);
                    if (flowerCluster < 0.56f) continue;
                }
                else if (layer.isGrass)
                {
                    float meadowDensity = Mathf.PerlinNoise(wx * 0.055f + 5.2f, wz * 0.055f + 19.8f);
                    if (meadowDensity < 0.20f) continue;
                }

                Vector3 normal = td.GetInterpolatedNormal(nx, nz);
                Quaternion align = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, normal, 0.45f));
                Quaternion yaw = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
                float scale = Mathf.Lerp(layer.minScale, layer.maxScale, (float)rng.NextDouble());

                Vector3 pos = new Vector3(wx, wy + layer.yOffset, wz);
                tempLists[layerIdx].Add(Matrix4x4.TRS(pos, align * yaw, new Vector3(scale, scale * Mathf.Lerp(0.88f, 1.18f, (float)rng.NextDouble()), scale)));

                if (wy < minY) minY = wy;
                if (wy > maxY) maxY = wy;
                totalAdded++;
            }

            if (totalAdded == 0)
            {
                chunk.worldBounds = new Bounds(Vector3.zero, Vector3.zero);
                return chunk;
            }

            chunk.worldBounds = new Bounds(
                new Vector3(minX + chunkSize * 0.5f, (minY + maxY) * 0.5f + 0.6f, minZ + chunkSize * 0.5f),
                new Vector3(chunkSize + 2f, (maxY - minY) + 3.0f, chunkSize + 2f));

            // Pack into ready-to-draw <= 1023 Matrix4x4 batches (0 allocation & 0 copy during LateUpdate!)
            for (int i = 0; i < layerCount; i++)
            {
                List<Matrix4x4> src = tempLists[i];
                int count = src.Count;
                if (count == 0) continue;

                var batches = new List<Matrix4x4[]>(1 + count / MAX_BATCH);
                var counts = new List<int>(1 + count / MAX_BATCH);
                int offset = 0;
                while (offset < count)
                {
                    int take = Mathf.Min(MAX_BATCH, count - offset);
                    var arr = new Matrix4x4[take];
                    src.CopyTo(offset, arr, 0, take);
                    batches.Add(arr);
                    counts.Add(take);
                    offset += take;
                }

                chunk.layerBatches[i] = batches;
                chunk.layerBatchCounts[i] = counts;
            }

            return chunk;
        }

        private int PickLayerIndex(System.Random rng)
        {
            double roll = rng.NextDouble() * _totalWeight;
            float accum = 0f;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i] == null) continue;
                accum += Mathf.Max(0.01f, layers[i].weight);
                if (roll <= accum) return i;
            }
            return 0;
        }

        private void DrawChunk(FoliageChunk chunk)
        {
            for (int i = 0; i < layers.Length; i++)
            {
                List<Matrix4x4[]> batches = chunk.layerBatches[i];
                if (batches == null) continue;

                FoliageLayer layer = layers[i];
                List<int> counts = chunk.layerBatchCounts[i];
                for (int b = 0; b < batches.Count; b++)
                {
                    LastRenderedInstances += counts[b];
                    Graphics.DrawMeshInstanced(
                        layer.mesh,
                        0,
                        layer.material,
                        batches[b],
                        counts[b],
                        null,
                        ShadowCastingMode.Off,
                        false,
                        0,
                        null,
                        LightProbeUsage.Off);
                }
            }
        }

        private void EvictOldestChunks()
        {
            int excess = _chunks.Count - maxCachedChunks;
            while (excess-- > 0)
            {
                Vector2Int oldestKey = default;
                float oldestTime = float.MaxValue;
                bool found = false;
                foreach (var kv in _chunks)
                {
                    if (kv.Value.lastUsedTime < oldestTime)
                    {
                        oldestTime = kv.Value.lastUsedTime;
                        oldestKey = kv.Key;
                        found = true;
                    }
                }
                if (!found) break;
                _chunks.Remove(oldestKey);
            }
        }
    }
}
