using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Asynchronously scatters interactive harvestable Trees, Rocks, and Ores across
    /// the entire 500x500m multi-biome terrain using an < 8ms Stopwatch frame budget
    /// (zero startup freeze on Safari iOS / WebGL, primitive colliders only).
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

        [Header("Harvestable Tree Prefabs (CapsuleCollider)")]
        public GameObject treeOak01;
        public GameObject treeOak02;
        public GameObject treeBirch01;
        public GameObject treeBirch02;
        public GameObject treePine01;
        public GameObject treeTaiga01;
        public GameObject treeCactus01;

        [Header("Harvestable Rock & Ore Prefabs (BoxCollider)")]
        public GameObject rockPlain01;
        public GameObject rockPlain02;
        public GameObject boulderLarge01;
        public GameObject boulderLarge02;
        public GameObject oreCoal01;
        public GameObject oreCopper01;
        public GameObject oreIron01;
        public GameObject oreDiamond01;

        [Header("Spawn Counts (Balanced for 60 FPS WebGL / iPhone 16e)")]
        [SerializeField] private int oakBirchCount = 68;
        [SerializeField] private int taigaPineCount = 42;
        [SerializeField] private int desertCactusCount = 24;
        [SerializeField] private int plainRockCount = 44;
        [SerializeField] private int largeBoulderCount = 22;
        [SerializeField] private int coalCount = 28;
        [SerializeField] private int copperCount = 26;
        [SerializeField] private int ironCount = 20;
        [SerializeField] private int diamondCount = 12;

        private readonly List<Vector2> _placed = new List<Vector2>(320);
        private Transform _container;

        private void Start()
        {
            if (terrain == null) terrain = Terrain.activeTerrain;
            if (terrain == null) return;

            var go = new GameObject("Dynamic_Harvestable_Resources");
            _container = go.transform;
            StartCoroutine(SpawnAllAsync());
        }

        private IEnumerator SpawnAllAsync()
        {
            var sw = Stopwatch.StartNew();
            var rng = new System.Random(Environment.TickCount ^ 20261214);

            // 1. Guaranteed nearby starter resources around spawn (13-22m away, right in front of the player!)
            TrySpawnExact(treeOak01,      248f, 256f, 0.85f, rng, true);
            TrySpawnExact(treeBirch01,    252f, 263f, 0.90f, rng, true);
            TrySpawnExact(rockPlain01,    247f, 246f, 0.95f, rng, true);
            TrySpawnExact(oreCoal01,      253f, 250f, 1.00f, rng, true);
            TrySpawnExact(oreCopper01,    245f, 238f, 1.00f, rng, true);
            TrySpawnExact(boulderLarge01, 259f, 265f, 1.00f, rng, true);
            TrySpawnExact(oreIron01,      231f, 266f, 1.00f, rng, true);

            if (sw.Elapsed.TotalMilliseconds >= frameBudgetMs) { yield return null; sw.Restart(); }

            // 2. Trees per biome (Oaks & Birches in plain/forest, Snowy Pines in taiga, Cacti in desert)
            yield return SpawnBatchAsync(new[] { treeOak01, treeOak02, treeBirch01, treeBirch02 }, oakBirchCount, 9.5f, 0.82f, 1.15f,
                (x, z, h) =>
                {
                    ComputeBiomeWeights(x, z, out float p, out float f, out _, out _, out float w);
                    return w < 0.15f && (p + f) > 0.55f;
                }, rng, sw);

            yield return SpawnBatchAsync(new[] { treeTaiga01, treePine01 }, taigaPineCount, 10.5f, 0.85f, 1.20f,
                (x, z, h) =>
                {
                    ComputeBiomeWeights(x, z, out _, out _, out float t, out _, out float w);
                    return w < 0.15f && t > 0.42f;
                }, rng, sw);

            yield return SpawnBatchAsync(new[] { treeCactus01 }, desertCactusCount, 12.0f, 0.80f, 1.15f,
                (x, z, h) =>
                {
                    ComputeBiomeWeights(x, z, out _, out _, out _, out float d, out float w);
                    return w < 0.15f && d > 0.48f;
                }, rng, sw);

            // 3. Rocks (frequent everywhere) & Large Mossy Boulders
            yield return SpawnBatchAsync(new[] { rockPlain01, rockPlain02 }, plainRockCount, 10.0f, 0.85f, 1.20f,
                (x, z, h) => true, rng, sw);

            yield return SpawnBatchAsync(new[] { boulderLarge01, boulderLarge02 }, largeBoulderCount, 16.0f, 0.90f, 1.18f,
                (x, z, h) => Vector2.Distance(new Vector2(x, z), plainCenterXZ) > 26f, rng, sw);

            // 4. Coal & Copper (moderate in hills & plains)
            yield return SpawnBatchAsync(new[] { oreCoal01 }, coalCount, 12.5f, 0.90f, 1.18f,
                (x, z, h) =>
                {
                    ComputeBiomeWeights(x, z, out float p, out float f, out _, out _, out float w);
                    return w < 0.15f && (p + f) > 0.40f;
                }, rng, sw);

            yield return SpawnBatchAsync(new[] { oreCopper01 }, copperCount, 13.0f, 0.90f, 1.18f,
                (x, z, h) =>
                {
                    ComputeBiomeWeights(x, z, out float p, out _, out _, out float d, out float w);
                    return w < 0.15f && (d > 0.25f || p > 0.35f);
                }, rng, sw);

            // 5. Iron (rarer, concentrated in rocky elevations & taiga)
            yield return SpawnBatchAsync(new[] { oreIron01 }, ironCount, 15.0f, 0.92f, 1.20f,
                (x, z, h) =>
                {
                    ComputeBiomeWeights(x, z, out _, out float f, out float t, out _, out float w);
                    return w < 0.15f && (t > 0.35f || (f > 0.40f && h > 15.5f));
                }, rng, sw);

            // 6. Diamond (rare, outer periphery & highlands)
            yield return SpawnBatchAsync(new[] { oreDiamond01 }, diamondCount, 26.0f, 0.95f, 1.25f,
                (x, z, h) =>
                {
                    float distCenter = Vector2.Distance(new Vector2(x, z), plainCenterXZ);
                    return distCenter > 155f || h > 24f;
                }, rng, sw);
        }

        private IEnumerator SpawnBatchAsync(
            GameObject[] pool, int targetCount, float minSpacing, float minScale, float maxScale,
            Func<float, float, float, bool> biomePredicate, System.Random rng, Stopwatch sw)
        {
            if (pool == null || pool.Length == 0) yield break;

            float worldSize = terrain.terrainData.size.x;
            int spawned = 0;
            int maxAttempts = targetCount * 28;

            for (int attempt = 0; attempt < maxAttempts && spawned < targetCount; attempt++)
            {
                float wx = Mathf.Lerp(18f, worldSize - 24f, (float)rng.NextDouble());
                float wz = Mathf.Lerp(18f, worldSize - 18f, (float)rng.NextDouble());

                if (Vector2.Distance(new Vector2(wx, wz), spawnPointXZ) < spawnClearRadius) continue;

                float nx = wx / worldSize;
                float nz = wz / worldSize;
                float wy = terrain.terrainData.GetInterpolatedHeight(nx, nz);
                if (wy < waterElevation + 1.15f) continue;

                float slope = terrain.terrainData.GetSteepness(nx, nz);
                if (slope > 33f) continue;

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

        private void TrySpawnExact(GameObject prefab, float wx, float wz, float scale, System.Random rng, bool ignoreClearRadius)
        {
            if (prefab == null) return;
            float worldSize = terrain.terrainData.size.x;
            if (!ignoreClearRadius && Vector2.Distance(new Vector2(wx, wz), spawnPointXZ) < spawnClearRadius) return;
            float wy = terrain.terrainData.GetInterpolatedHeight(wx / worldSize, wz / worldSize);
            if (wy < waterElevation + 0.9f) return;

            InstantiateResource(prefab, wx, wy, wz, scale, (float)(rng.NextDouble() * 360.0));
            _placed.Add(new Vector2(wx, wz));
        }

        private void InstantiateResource(GameObject prefab, float wx, float wy, float wz, float scale, float rotY)
        {
            Vector3 pos = terrain.transform.position + new Vector3(wx, wy - 0.08f, wz);
            GameObject inst = Instantiate(prefab, pos, Quaternion.Euler(0f, rotY, 0f), _container);
            var node = inst.GetComponent<ResourceNode>();
            if (node != null)
            {
                node.SetBaseScale(Vector3.one * scale);
            }
            else
            {
                inst.transform.localScale = Vector3.one * scale;
            }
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
