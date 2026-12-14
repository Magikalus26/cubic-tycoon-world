using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CubicTycoon
{
    /// <summary>
    /// High-density GPU-instanced ground vegetation & pebble renderer (Graphics.DrawMeshInstanced).
    /// Covers the plain and forest massively while culling strictly beyond 45m with smooth progressive
    /// scale fadeout for locked 60 FPS on iPhone 16e (Safari iOS WebGL / Metal A18).
    /// </summary>
    public class GroundFoliageInstancer : MonoBehaviour
    {
        [Serializable]
        public class FoliageEntry
        {
            public string name;
            public Mesh mesh;
            public Material[] materials;
            public float minScale = 0.85f;
            public float maxScale = 1.35f;
            public float densityWeight = 1.0f;
            public bool allowInDesert = false;
            public bool allowInTaiga = false;
        }

        [Header("References")]
        public Terrain terrain;
        public Transform targetCamera;
        public FoliageEntry[] entries;

        [Header("Mobile 60 FPS Culling (iPhone 16e)")]
        [SerializeField] private float maxRenderDistance = 45f;
        [SerializeField] private float fadeStartDistance = 33f;
        [SerializeField] private float waterElevation = 8.0f;
        [SerializeField] private float cellSize = 25f;
        [SerializeField] private int instancesPerCell = 85;
        [SerializeField] private int worldSeed = 774219;

        private struct InstanceData
        {
            public Vector3 position;
            public Quaternion rotation;
            public float baseScale;
            public int entryIndex;
        }

        private int _gridDim;
        private List<InstanceData>[] _cells;
        private Matrix4x4[][] _batchBuffers;
        private int[] _batchCounts;
        private bool _initialized;

        private const int MAX_BATCH = 1023;
        private static readonly Vector2 PLAIN_CENTER = new Vector2(240f, 250f);

        private void OnEnable()
        {
            BuildSpatialGrid();
        }

        private void BuildSpatialGrid()
        {
            if (terrain == null) terrain = Terrain.activeTerrain;
            if (terrain == null || entries == null || entries.Length == 0) return;

            if (targetCamera == null && Camera.main != null)
            {
                targetCamera = Camera.main.transform;
            }

            TerrainData td = terrain.terrainData;
            float worldSize = td.size.x;
            _gridDim = Mathf.CeilToInt(worldSize / cellSize);
            int totalCells = _gridDim * _gridDim;
            _cells = new List<InstanceData>[totalCells];
            for (int i = 0; i < totalCells; i++)
            {
                _cells[i] = new List<InstanceData>(instancesPerCell);
            }

            _batchBuffers = new Matrix4x4[entries.Length][];
            _batchCounts = new int[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                _batchBuffers[i] = new Matrix4x4[MAX_BATCH];
            }

            float totalWeight = 0f;
            for (int i = 0; i < entries.Length; i++)
            {
                totalWeight += Mathf.Max(0.01f, entries[i].densityWeight);
            }

            var rng = new System.Random(worldSeed);
            Vector3 tPos = terrain.transform.position;

            for (int cz = 0; cz < _gridDim; cz++)
            {
                for (int cx = 0; cx < _gridDim; cx++)
                {
                    List<InstanceData> list = _cells[cz * _gridDim + cx];
                    float minX = cx * cellSize;
                    float minZ = cz * cellSize;

                    for (int k = 0; k < instancesPerCell; k++)
                    {
                        float wx = minX + (float)rng.NextDouble() * cellSize;
                        float wz = minZ + (float)rng.NextDouble() * cellSize;
                        if (wx < 8f || wx > worldSize - 8f || wz < 8f || wz > worldSize - 8f) continue;

                        float nx = wx / worldSize;
                        float nz = wz / worldSize;
                        float wy = td.GetInterpolatedHeight(nx, nz);
                        if (wy < waterElevation + 1.05f) continue;

                        float slope = td.GetSteepness(nx, nz);
                        if (slope > 32f) continue;

                        // Pick entry by weighted roll
                        double r = rng.NextDouble() * totalWeight;
                        int eIdx = 0;
                        float accum = 0f;
                        for (int i = 0; i < entries.Length; i++)
                        {
                            accum += Mathf.Max(0.01f, entries[i].densityWeight);
                            if (r <= accum) { eIdx = i; break; }
                        }

                        var entry = entries[eIdx];
                        if (entry.mesh == null || entry.materials == null || entry.materials.Length == 0) continue;

                        // Biome filtering via approximate splat regions
                        bool isDesert = (wz < 192f && Vector2.Distance(new Vector2(wx, wz), PLAIN_CENTER) > 85f);
                        bool isTaiga = (wx < 225f && wz > 280f && Vector2.Distance(new Vector2(wx, wz), PLAIN_CENTER) > 88f);
                        if (isDesert && !entry.allowInDesert) continue;
                        if (isTaiga && !entry.allowInTaiga) continue;

                        // Keep very tiny clear walking strip right at spawn feet (radius 3.5m) while dense all around!
                        float distSpawn = Vector2.Distance(new Vector2(wx, wz), new Vector2(236f, 248f));
                        if (distSpawn < 2.8f) continue;

                        // Natural clumping noise so meadows & flower beds look organic
                        float clump = Mathf.PerlinNoise(wx * 0.085f + eIdx * 17.3f, wz * 0.085f + 9.1f);
                        if (clump < 0.28f) continue;

                        Vector3 normal = td.GetInterpolatedNormal(nx, nz);
                        Quaternion align = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, normal, 0.55f));
                        Quaternion yaw = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
                        float scale = Mathf.Lerp(entry.minScale, entry.maxScale, (float)rng.NextDouble());

                        list.Add(new InstanceData
                        {
                            position = new Vector3(tPos.x + wx, tPos.y + wy - 0.03f, tPos.z + wz),
                            rotation = align * yaw,
                            baseScale = scale,
                            entryIndex = eIdx
                        });
                    }
                }
            }

            _initialized = true;
        }

        private void Update()
        {
            if (!_initialized)
            {
                BuildSpatialGrid();
                if (!_initialized) return;
            }

            if (targetCamera == null)
            {
                if (Camera.main != null) targetCamera = Camera.main.transform;
                else return;
            }

            Vector3 camPos = targetCamera.position;
            Vector3 camFwd = targetCamera.forward;
            float maxDistSq = maxRenderDistance * maxRenderDistance;
            float invFadeSpan = 1f / Mathf.Max(0.5f, maxRenderDistance - fadeStartDistance);

            int minCx = Mathf.Clamp(Mathf.FloorToInt((camPos.x - maxRenderDistance) / cellSize), 0, _gridDim - 1);
            int maxCx = Mathf.Clamp(Mathf.FloorToInt((camPos.x + maxRenderDistance) / cellSize), 0, _gridDim - 1);
            int minCz = Mathf.Clamp(Mathf.FloorToInt((camPos.z - maxRenderDistance) / cellSize), 0, _gridDim - 1);
            int maxCz = Mathf.Clamp(Mathf.FloorToInt((camPos.z + maxRenderDistance) / cellSize), 0, _gridDim - 1);

            for (int i = 0; i < _batchCounts.Length; i++) _batchCounts[i] = 0;

            for (int cz = minCz; cz <= maxCz; cz++)
            {
                for (int cx = minCx; cx <= maxCx; cx++)
                {
                    List<InstanceData> list = _cells[cz * _gridDim + cx];
                    int count = list.Count;
                    for (int i = 0; i < count; i++)
                    {
                        InstanceData inst = list[i];
                        Vector3 diff = inst.position - camPos;
                        float distSq = diff.x * diff.x + diff.y * diff.y + diff.z * diff.z;
                        if (distSq > maxDistSq) continue;

                        // Cheap behind-camera frustum rejection beyond 4m
                        if (distSq > 16f && (diff.x * camFwd.x + diff.y * camFwd.y + diff.z * camFwd.z) < -3.0f)
                            continue;

                        float s = inst.baseScale;
                        if (distSq > fadeStartDistance * fadeStartDistance)
                        {
                            float dist = Mathf.Sqrt(distSq);
                            float fade = 1f - Mathf.Clamp01((dist - fadeStartDistance) * invFadeSpan);
                            s *= fade;
                            if (s < 0.05f) continue;
                        }

                        int eIdx = inst.entryIndex;
                        int c = _batchCounts[eIdx];
                        _batchBuffers[eIdx][c] = Matrix4x4.TRS(inst.position, inst.rotation, new Vector3(s, s, s));
                        c++;
                        if (c == MAX_BATCH)
                        {
                            FlushEntry(eIdx, MAX_BATCH);
                            c = 0;
                        }
                        _batchCounts[eIdx] = c;
                    }
                }
            }

            for (int i = 0; i < entries.Length; i++)
            {
                if (_batchCounts[i] > 0)
                {
                    FlushEntry(i, _batchCounts[i]);
                }
            }
        }

        private void FlushEntry(int entryIdx, int count)
        {
            FoliageEntry entry = entries[entryIdx];
            int subCount = Mathf.Min(entry.mesh.subMeshCount, entry.materials.Length);
            for (int sub = 0; sub < subCount; sub++)
            {
                Material mat = entry.materials[sub];
                if (mat == null) continue;
                Graphics.DrawMeshInstanced(
                    entry.mesh,
                    sub,
                    mat,
                    _batchBuffers[entryIdx],
                    count,
                    null,
                    ShadowCastingMode.Off,
                    true,
                    0,
                    null,
                    LightProbeUsage.Off
                );
            }
        }
    }
}
