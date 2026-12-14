using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Unified async (< 7.5ms/frame) spawner for ALL interactive mineable trees, rocks,
    /// boulders, and ore deposits across all 5 biomes. Zero static unmineable trees remain on Terrain;
    /// every single tree, rock, boulder, and ore on the map has a primitive Collider + ResourceNode.
    /// </summary>
    public class WorldResourceSpawner : MonoBehaviour
    {
        [Header("Terrain & Spawn Protection")]
        public Terrain terrain;
        [SerializeField] private float waterElevation = 8.0f;
        [SerializeField] private Vector2 spawnPointXZ = new Vector2(236f, 248f);
        [SerializeField] private Vector2 plainCenterXZ = new Vector2(240f, 250f);
        [SerializeField] private float spawnClearRadius = 10.5f;
        [SerializeField] private float frameBudgetMs = 7.5f;

        [Header("All 8 Harvestable Tree Prefabs (CapsuleCollider + ResourceNode)")]
        public GameObject treeOak01;
        public GameObject treeOak02;
        public GameObject treeBirch01;
        public GameObject treeBirch02;
        public GameObject treePine01;
        public GameObject treePine02;
        public GameObject treeTaiga01;
        public GameObject treeCactus01;

        [Header("All 8 Harvestable Rock & Ore Prefabs (BoxCollider + ResourceNode)")]
        public GameObject rockPlain01;
        public GameObject rockPlain02;
        public GameObject boulderLarge01;
        public GameObject boulderLarge02;
        public GameObject oreCoal01;
        public GameObject oreCopper01;
        public GameObject oreIron01;
        public GameObject oreDiamond01;

        [Header("Unified Map Counts (60 FPS Mobile WebGL Budget with LOD Culling)")]
        [SerializeField] private int oakBirchCount = 145;
        [SerializeField] private int taigaPineCount = 115;
        [SerializeField] private int desertCactusCount = 42;
        [SerializeField] private int plainRockCount = 48;
        [SerializeField] private int largeBoulderCount = 26;
        [SerializeField] private int coalCount = 30;
        [SerializeField] private int copperCount = 28;
        [SerializeField] private int ironCount = 24;
        [SerializeField] private int diamondCount = 14;

        public bool IsFinishedSpawning { get; private set; }

        private readonly List<Vector2> _placed = new List<Vector2>(520);
        private Transform _container;
        private ResourceAutoBinder _autoBinder;

        private void Start()
        {
            if (terrain == null) terrain = Terrain.activeTerrain;
            if (terrain == null) return;

            _autoBinder = GetComponent<ResourceAutoBinder>();
            if (_autoBinder == null) _autoBinder = FindAnyObjectByType<ResourceAutoBinder>();
            if (_autoBinder == null) _autoBinder = gameObject.AddComponent<ResourceAutoBinder>();

            var go = new GameObject("Unified_Mineable_Resources");
            _container = go.transform;
            StartCoroutine(SpawnAllAsync());
        }

        private IEnumerator SpawnAllAsync()
        {
            var sw = Stopwatch.StartNew();
            var rng = new System.Random(Environment.TickCount ^ 20261214);

            // 1. Guaranteed scenic starter resources right in view of spawn (all 100% mineable!)
            TrySpawnExact(treeOak01,      248f, 256f, 0.88f, rng);
            TrySpawnExact(treeBirch01,    253f, 264f, 0.92f, rng);
            TrySpawnExact(rockPlain01,    247f, 246f, 0.96f, rng);
            TrySpawnExact(oreCoal01,      253f, 250f, 1.00f, rng);
            TrySpawnExact(oreCopper01,    245f, 238f, 1.00f, rng);
            TrySpawnExact(boulderLarge01, 260f, 266f, 1.00f, rng);
            TrySpawnExact(oreIron01,      231f, 266f, 1.00f, rng);

            if (sw.Elapsed.TotalMilliseconds >= frameBudgetMs) { yield return null; sw.Restart(); }

            // 2. Unified Harvestable Trees across all biomes (zero unmineable Terrain trees!)
            yield return SpawnBatchAsync(new[] { treeOak01, treeOak02, treeBirch01, treeBirch02 }, oakBirchCount, 7.2f, 0.84f, 1.22f,
                (x, z, h) =>
                {
                    ComputeBiomeWeights(x, z, out float p, out float f, out _, out _, out float w);
                    bool keepPlainClearing = Vector2.Distance(new Vector2(x, z), plainCenterXZ) < 34f;
                    return w < 0.15f && !keepPlainClearing && (f > 0.35f || p > 0.45f);
                }, rng, sw);

            yield return SpawnBatchAsync(new[] { treeTaiga01, treePine01, treePine02 }, taigaPineCount, 7.6f, 0.88f, 1.28f,
                (x, z, h) =>
                {
                    ComputeBiomeWeights(x, z, out _, out _, out float t, out _, out float w);
                    return w < 0.15f && t > 0.36f;
                }, rng, sw);

            yield return SpawnBatchAsync(new[] { treeCactus01 }, desertCactusCount, 10.0f, 0.82f, 1.20f,
                (x, z, h) =>
                {
                    ComputeBiomeWeights(x, z, out _, out _, out _, out float d, out float w);
                    return w < 0.15f && d > 0.42f;
                }, rng, sw);

            // 3. Plain Rocks (frequent everywhere) & Large Mossy Boulders
            yield return SpawnBatchAsync(new[] { rockPlain01, rockPlain02 }, plainRockCount, 9.5f, 0.88f, 1.22f,
                (x, z, h) => true, rng, sw);

            yield return SpawnBatchAsync(new[] { boulderLarge01, boulderLarge02 }, largeBoulderCount, 15.0f, 0.90f, 1.20f,
                (x, z, h) => Vector2.Distance(new Vector2(x, z), plainCenterXZ) > 26f, rng, sw);

            // 4. Coal & Copper (moderate in hills & plains)
            yield return SpawnBatchAsync(new[] { oreCoal01 }, coalCount, 12.0f, 0.92f, 1.20f,
                (x, z, h) =>
                {
                    ComputeBiomeWeights(x, z, out float p, out float f, out _, out _, out float w);
                    return w < 0.15f && (p + f) > 0.40f;
                }, rng, sw);

            yield return SpawnBatchAsync(new[] { oreCopper01 }, copperCount, 12.5f, 0.92f, 1.20f,
                (x, z, h) =>
                {
                    ComputeBiomeWeights(x, z, out float p, out _, out _, out float d, out float w);
                    return w < 0.15f && (d > 0.25f || p > 0.35f);
                }, rng, sw);

            // 5. Iron (rarer, rocky elevations & taiga)
            yield return SpawnBatchAsync(new[] { oreIron01 }, ironCount, 14.5f, 0.94f, 1.22f,
                (x, z, h) =>
                {
                    ComputeBiomeWeights(x, z, out _, out float f, out float t, out _, out float w);
                    return w < 0.15f && (t > 0.35f || (f > 0.38f && h > 15.0f));
                }, rng, sw);

            // 6. Diamond (rare, outer periphery & highlands — 12m spacing so 10-14 veins spawn reliably)
            yield return SpawnBatchAsync(new[] { oreDiamond01 }, diamondCount, 12.0f, 0.96f, 1.25f,
                (x, z, h) =>
                {
                    float distCenter = Vector2.Distance(new Vector2(x, z), plainCenterXZ);
                    return distCenter > 135f || h > 20f;
                }, rng, sw);

            IsFinishedSpawning = true;
            if (_autoBinder != null)
            {
                _autoBinder.BindSceneObjects(logAudit: true);
            }
        }

        private IEnumerator SpawnBatchAsync(
            GameObject[] pool, int targetCount, float minSpacing, float minScale, float maxScale,
            Func<float, float, float, bool> biomePredicate, System.Random rng, Stopwatch sw)
        {
            if (pool == null || pool.Length == 0) yield break;

            float worldSize = terrain.terrainData.size.x;
            int spawned = 0;
            int maxAttempts = targetCount * 32;

            for (int attempt = 0; attempt < maxAttempts && spawned < targetCount; attempt++)
            {
                float wx = Mathf.Lerp(16f, worldSize - 22f, (float)rng.NextDouble());
                float wz = Mathf.Lerp(16f, worldSize - 16f, (float)rng.NextDouble());

                if (Vector2.Distance(new Vector2(wx, wz), spawnPointXZ) < spawnClearRadius) continue;

                float nx = wx / worldSize;
                float nz = wz / worldSize;
                float wy = terrain.terrainData.GetInterpolatedHeight(nx, nz);
                if (wy < waterElevation + 1.10f) continue;

                float slope = terrain.terrainData.GetSteepness(nx, nz);
                if (slope > 34f) continue;

                if (!biomePredicate(wx, wz, wy)) continue;
                if (!HasClearance(wx, wz, minSpacing)) continue;

                GameObject prefab = pool[rng.Next(pool.Length)];
                if (prefab == null) continue;

                float scale = Mathf.Lerp(minScale, maxScale, (float)rng.NextDouble());
                InstantiateResource(prefab, wx, wy, wz, scale, (float)(rng.NextDouble() * 360.0));
                _placed.Add(new Vector2(wx, wz));
                spawned++;

                if (sw.Elapsed.TotalMilliseconds >= frameBudgetMs)
                {
                    yield return null;
                    sw.Restart();
                }
            }
        }

        private void TrySpawnExact(GameObject prefab, float wx, float wz, float scale, System.Random rng)
        {
            if (prefab == null) return;
            float worldSize = terrain.terrainData.size.x;
            float wy = terrain.terrainData.GetInterpolatedHeight(wx / worldSize, wz / worldSize);
            if (wy < waterElevation + 0.9f) return;

            InstantiateResource(prefab, wx, wy, wz, scale, (float)(rng.NextDouble() * 360.0));
            _placed.Add(new Vector2(wx, wz));
        }

        private void InstantiateResource(GameObject prefab, float wx, float wy, float wz, float scale, float rotY)
        {
            Vector3 pos = terrain.transform.position + new Vector3(wx, wy - 0.08f, wz);
            GameObject inst = Instantiate(prefab, pos, Quaternion.Euler(0f, rotY, 0f), _container);
            if (_autoBinder != null) _autoBinder.EnsureBound(inst);
            var node = inst.GetComponent<ResourceNode>();
            if (node != null) node.SetBaseScale(Vector3.one * scale);
            else inst.transform.localScale = Vector3.one * scale;
        }

        private bool HasClearance(float wx, float wz, float minDist)
        {
            float sq = minDist * minDist;
            for (int i = 0; i < _placed.Count; i++)
            {
                float dx = _placed[i].x - wx;
                float dz = _placed[i].y - wz;
                if (dx * dx + dz * dz < sq) return false;
            }
            return true;
        }

        private void ComputeBiomeWeights(float wx, float wz, out float wPlain, out float wForest, out float wTaiga, out float wDesert, out float wRiverOcean)
        {
            float distPlain = Vector2.Distance(new Vector2(wx, wz), plainCenterXZ);
            wPlain = Mathf.Clamp01(1f - Mathf.InverseLerp(58f, 118f, distPlain));

            float forestX = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(225f, 285f, wx));
            float forestZ = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(245f, 300f, wz));
            wForest = forestX * forestZ * (1f - wPlain * 0.85f);

            float taigaX = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(205f, 265f, wx));
            float taigaZ = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(255f, 315f, wz));
            wTaiga = taigaX * taigaZ * (1f - wPlain * 0.85f);

            float desertZ = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(165f, 225f, wz));
            wDesert = desertZ * (1f - wPlain * 0.75f);

            float oceanCoast = 406f + Mathf.Sin(wz * 0.024f) * 14f + Mathf.Cos(wz * 0.055f) * 6f;
            float oceanMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(oceanCoast - 14f, oceanCoast + 24f, wx));

            float t = Mathf.Clamp01(wx / 420f);
            float rz = Mathf.Lerp(325f, 232f, t) - Mathf.Sin(t * Mathf.PI) * 58f
                     + Mathf.Sin(wx * 0.022f + 0.6f) * 14f + Mathf.Cos(wx * 0.045f) * 5f;
            float rw = Mathf.Lerp(9.5f, 22.0f, t * t);
            float riverMask = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(rw * 0.65f, rw * 1.55f, Mathf.Abs(wz - rz)));
            if (wx < 18f) riverMask *= Mathf.InverseLerp(0f, 18f, wx);

            wRiverOcean = Mathf.Clamp01(Mathf.Max(oceanMask, riverMask));

            float landSum = wPlain + wForest + wTaiga + wDesert;
            if (landSum < 0.001f) { wPlain = 1f; landSum = 1f; }
            wPlain /= landSum; wForest /= landSum; wTaiga /= landSum; wDesert /= landSum;
        }
    }
}
