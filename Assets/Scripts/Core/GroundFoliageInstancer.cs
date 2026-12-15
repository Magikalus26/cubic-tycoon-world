using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Zero-freeze async GPU-instanced foliage, flower, pebble, bush, and river-flora system.
    /// - Generates all spatial chunks in a Coroutine with a strict 8ms Stopwatch budget per frame
    ///   (zero startup freeze on Safari iOS / WebGL!), updating a simple progress bar overlay.
    /// - Renders 100% via Graphics.DrawMeshInstanced (batches <= 1023, ZERO GameObjects).
    /// - Strict per-layer culling distances for locked 60 FPS on iPhone 16e:
    ///     * Grass & Flowers: 28m (progressive scale fade 20m -> 28m)
    ///     * Pebbles, Bushes & River Flora: 55m (progressive scale fade 44m -> 55m)
    /// - Cast Shadows = Off & Receive Shadows = Off on all instanced ground props.
    /// </summary>
    public class GroundFoliageInstancer : MonoBehaviour
    {
        public enum PlacementMode
        {
            MeadowAndForest,
            EverywhereLand,
            RiverBank,
            RiverWaterEdge
        }

        [Serializable]
        public class FoliageEntry
        {
            public string name;
            public Mesh mesh;
            public Material[] materials;
            public PlacementMode placementMode = PlacementMode.MeadowAndForest;
            public float minScale = 0.85f;
            public float maxScale = 1.35f;
            public float densityWeight = 1.0f;
            public float maxRenderDistance = 28f;
            public float fadeStartDistance = 20f;
            public bool allowInDesert = false;
            public bool allowInTaiga = false;
        }

        [Header("References")]
        public Terrain terrain;
        public Transform targetCamera;
        public FoliageEntry[] entries;

        [Header("Loading Screen UI (Optional)")]
        public GameObject loadingOverlayRoot;
        public Image loadingProgressFill;
        public Text loadingProgressText;

        [Header("Async Generation Budget (Anti-Freeze)")]
        [SerializeField] private float frameBudgetMs = 8.0f;
        [SerializeField] private float waterElevation = 8.0f;
        [SerializeField] private float cellSize = 25f;
        [SerializeField] private int instancesPerCell = 60;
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
        private float _globalMaxDist;
        private bool _readyToDraw;

        private const int MAX_BATCH = 1023;
        private static readonly Vector2 PLAIN_CENTER = new Vector2(240f, 250f);

        private void Start()
        {
            StartCoroutine(BuildSpatialGridAsync());
        }

        private static float RiverCenterZ(float x)
        {
            float t = Mathf.Clamp01(x / 420f);
            float baseCurve = Mathf.Lerp(325f, 232f, t) - Mathf.Sin(t * Mathf.PI) * 58f;
            float meander = Mathf.Sin(x * 0.022f + 0.6f) * 14f + Mathf.Cos(x * 0.045f) * 5f;
            return baseCurve + meander;
        }

        private static float RiverHalfWidth(float x)
        {
            float t = Mathf.Clamp01(x / 420f);
            return Mathf.Lerp(9.5f, 22.0f, t * t);
        }

        private IEnumerator BuildSpatialGridAsync()
        {
            if (terrain == null) terrain = Terrain.activeTerrain;
            if (terrain == null || entries == null || entries.Length == 0)
            {
                HideLoadingOverlay();
                yield break;
            }

            if (targetCamera == null && Camera.main != null)
            {
                targetCamera = Camera.main.transform;
            }

            if (loadingOverlayRoot != null) loadingOverlayRoot.SetActive(true);
            UpdateLoadingUI(0.02f);

            TerrainData td = terrain.terrainData;
            float worldSize = td.size.x;
            _gridDim = Mathf.CeilToInt(worldSize / cellSize);
            int totalCells = _gridDim * _gridDim;

            _cells = new List<InstanceData>[totalCells];
            for (int i = 0; i < totalCells; i++)
            {
                _cells[i] = new List<InstanceData>(32);
            }

            _batchBuffers = new Matrix4x4[entries.Length][];
            _batchCounts = new int[entries.Length];
            _globalMaxDist = 28f;

            var landEntryIndices = new List<int>();
            float landTotalWeight = 0f;
            int reedEntryIdx = -1;
            int lilyEntryIdx = -1;

            for (int i = 0; i < entries.Length; i++)
            {
                _batchBuffers[i] = new Matrix4x4[MAX_BATCH];

                // Safeguard: NEVER render mineable trees, rocks, boulders, or ores via collider-less DrawMeshInstanced
                if (ResourceAutoBinder.TryDeduceResourceSpec(entries[i].name, out _, out _, out _, out _))
                    continue;

                if (entries[i].maxRenderDistance > _globalMaxDist)
                    _globalMaxDist = entries[i].maxRenderDistance;

                if (entries[i].placementMode == PlacementMode.RiverBank)
                    reedEntryIdx = i;
                else if (entries[i].placementMode == PlacementMode.RiverWaterEdge)
                    lilyEntryIdx = i;
                else
                {
                    landEntryIndices.Add(i);
                    landTotalWeight += Mathf.Max(0.01f, entries[i].densityWeight);
                }
            }

            // Sort cells closest to spawn/camera first so immediate surroundings appear almost instantly!
            Vector3 startPos = targetCamera != null ? targetCamera.position : new Vector3(236f, 12f, 248f);
            var cellOrder = new List<int>(totalCells);
            for (int i = 0; i < totalCells; i++) cellOrder.Add(i);
            cellOrder.Sort((a, b) =>
            {
                float ax = ((a % _gridDim) + 0.5f) * cellSize - startPos.x;
                float az = ((a / _gridDim) + 0.5f) * cellSize - startPos.z;
                float bx = ((b % _gridDim) + 0.5f) * cellSize - startPos.x;
                float bz = ((b / _gridDim) + 0.5f) * cellSize - startPos.z;
                return (ax * ax + az * az).CompareTo(bx * bx + bz * bz);
            });

            var sw = Stopwatch.StartNew();
            Vector3 tPos = terrain.transform.position;
            _readyToDraw = true; // Draw completed chunks progressively while remaining far chunks finish

            // Step 1: Populate land foliage/flower/pebble/bush chunks within strict 8ms frame budget
            for (int orderIdx = 0; orderIdx < totalCells; orderIdx++)
            {
                int cellId = cellOrder[orderIdx];
                int cx = cellId % _gridDim;
                int cz = cellId / _gridDim;
                List<InstanceData> list = _cells[cellId];
                var rng = new System.Random(worldSeed + cellId * 31);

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

                    double roll = rng.NextDouble() * landTotalWeight;
                    int eIdx = landEntryIndices[0];
                    float accum = 0f;
                    for (int j = 0; j < landEntryIndices.Count; j++)
                    {
                        int idx = landEntryIndices[j];
                        accum += Mathf.Max(0.01f, entries[idx].densityWeight);
                        if (roll <= accum) { eIdx = idx; break; }
                    }

                    FoliageEntry entry = entries[eIdx];
                    if (entry.mesh == null || entry.materials == null || entry.materials.Length == 0) continue;

                    bool isDesert = (wz < 192f && Vector2.Distance(new Vector2(wx, wz), PLAIN_CENTER) > 85f);
                    bool isTaiga = (wx < 225f && wz > 280f && Vector2.Distance(new Vector2(wx, wz), PLAIN_CENTER) > 88f);
                    if (isDesert && !entry.allowInDesert) continue;
                    if (isTaiga && !entry.allowInTaiga) continue;

                    float distSpawn = Vector2.Distance(new Vector2(wx, wz), new Vector2(236f, 248f));
                    if (distSpawn < 2.8f) continue;

                    float clump = Mathf.PerlinNoise(wx * 0.085f + eIdx * 17.3f, wz * 0.085f + 9.1f);
                    if (clump < 0.30f) continue;

                    Vector3 normal = td.GetInterpolatedNormal(nx, nz);
                    Quaternion align = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, normal, 0.50f));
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

                // Yield immediately once frame budget exceeds 8 ms!
                if (sw.Elapsed.TotalMilliseconds >= frameBudgetMs)
                {
                    UpdateLoadingUI(Mathf.Lerp(0.05f, 0.90f, (float)(orderIdx + 1) / totalCells));
                    yield return null;
                    sw.Restart();
                }
            }

            // Step 2: Populate instanced River Reeds & LilyPads (ZERO GameObjects!) within same 8ms budget
            if (reedEntryIdx >= 0 || lilyEntryIdx >= 0)
            {
                var rng = new System.Random(314159);
                for (float wx = 32f; wx < 405f; wx += 4.2f)
                {
                    float rz = RiverCenterZ(wx);
                    float rw = RiverHalfWidth(wx);

                    for (int sIdx = 0; sIdx < 2; sIdx++)
                    {
                        float side = sIdx == 0 ? -1f : 1f;
                        if (reedEntryIdx >= 0 && rng.NextDouble() < 0.70)
                        {
                            float wz = rz + side * rw * Mathf.Lerp(0.88f, 1.18f, (float)rng.NextDouble());
                            if (wz > 14f && wz < worldSize - 14f)
                            {
                                float h = td.GetInterpolatedHeight(wx / worldSize, wz / worldSize);
                                if (h >= waterElevation - 0.55f && h <= waterElevation + 0.85f)
                                {
                                    AddInstanceToCell(wx, wz, new InstanceData
                                    {
                                        position = new Vector3(tPos.x + wx, tPos.y + h - 0.08f, tPos.z + wz),
                                        rotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f),
                                        baseScale = Mathf.Lerp(entries[reedEntryIdx].minScale, entries[reedEntryIdx].maxScale, (float)rng.NextDouble()),
                                        entryIndex = reedEntryIdx
                                    });
                                }
                            }
                        }

                        if (lilyEntryIdx >= 0 && rng.NextDouble() < 0.45)
                        {
                            float wz = rz + side * rw * Mathf.Lerp(0.38f, 0.78f, (float)rng.NextDouble());
                            if (wz > 14f && wz < worldSize - 14f)
                            {
                                float h = td.GetInterpolatedHeight(wx / worldSize, wz / worldSize);
                                if (h < waterElevation - 0.25f)
                                {
                                    AddInstanceToCell(wx, wz, new InstanceData
                                    {
                                        position = new Vector3(tPos.x + wx, tPos.y + waterElevation + 0.03f, tPos.z + wz),
                                        rotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f),
                                        baseScale = Mathf.Lerp(entries[lilyEntryIdx].minScale, entries[lilyEntryIdx].maxScale, (float)rng.NextDouble()),
                                        entryIndex = lilyEntryIdx
                                    });
                                }
                            }
                        }
                    }

                    if (sw.Elapsed.TotalMilliseconds >= frameBudgetMs)
                    {
                        UpdateLoadingUI(0.95f);
                        yield return null;
                        sw.Restart();
                    }
                }
            }

            UpdateLoadingUI(1.0f);
            yield return null;
            HideLoadingOverlay();
        }

        private void AddInstanceToCell(float wx, float wz, InstanceData data)
        {
            int cx = Mathf.Clamp(Mathf.FloorToInt(wx / cellSize), 0, _gridDim - 1);
            int cz = Mathf.Clamp(Mathf.FloorToInt(wz / cellSize), 0, _gridDim - 1);
            _cells[cz * _gridDim + cx].Add(data);
        }

        private void UpdateLoadingUI(float progress01)
        {
            float p = Mathf.Clamp01(progress01);
            if (loadingProgressFill != null) loadingProgressFill.fillAmount = p;
            if (loadingProgressText != null) loadingProgressText.text = $"Génération du monde... {Mathf.RoundToInt(p * 100f)}%";
        }

        private void HideLoadingOverlay()
        {
            if (loadingOverlayRoot != null) loadingOverlayRoot.SetActive(false);
        }

        private void Update()
        {
            if (!_readyToDraw || _cells == null || entries == null) return;

            if (targetCamera == null)
            {
                if (Camera.main != null) targetCamera = Camera.main.transform;
                else return;
            }

            Vector3 camPos = targetCamera.position;
            Vector3 camFwd = targetCamera.forward;

            int minCx = Mathf.Clamp(Mathf.FloorToInt((camPos.x - _globalMaxDist) / cellSize), 0, _gridDim - 1);
            int maxCx = Mathf.Clamp(Mathf.FloorToInt((camPos.x + _globalMaxDist) / cellSize), 0, _gridDim - 1);
            int minCz = Mathf.Clamp(Mathf.FloorToInt((camPos.z - _globalMaxDist) / cellSize), 0, _gridDim - 1);
            int maxCz = Mathf.Clamp(Mathf.FloorToInt((camPos.z + _globalMaxDist) / cellSize), 0, _gridDim - 1);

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
                        int eIdx = inst.entryIndex;
                        FoliageEntry entry = entries[eIdx];

                        Vector3 diff = inst.position - camPos;
                        float distSq = diff.x * diff.x + diff.y * diff.y + diff.z * diff.z;
                        float maxD = entry.maxRenderDistance;
                        if (distSq > maxD * maxD) continue;

                        // Fast behind-camera frustum rejection beyond 3.5m
                        if (distSq > 12.25f && (diff.x * camFwd.x + diff.y * camFwd.y + diff.z * camFwd.z) < -2.5f)
                            continue;

                        float s = inst.baseScale;
                        float fadeStart = entry.fadeStartDistance;
                        if (distSq > fadeStart * fadeStart)
                        {
                            float dist = Mathf.Sqrt(distSq);
                            float fade = 1f - Mathf.Clamp01((dist - fadeStart) / Mathf.Max(0.5f, maxD - fadeStart));
                            s *= fade;
                            if (s < 0.05f) continue;
                        }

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
                if (_batchCounts[i] > 0) FlushEntry(i, _batchCounts[i]);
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
                // Cast Shadows = Off, Receive Shadows = Off, LightProbes = Off -> ultra-fast A18/WebGL draw!
                Graphics.DrawMeshInstanced(
                    entry.mesh,
                    sub,
                    mat,
                    _batchBuffers[entryIdx],
                    count,
                    null,
                    ShadowCastingMode.Off,
                    false,
                    0,
                    null,
                    LightProbeUsage.Off
                );
            }
        }
    }
}
