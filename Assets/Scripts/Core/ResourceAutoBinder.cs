using System;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Universal startup & runtime auto-binder guaranteeing that EVERY tree, rock, boulder,
    /// and ore deposit anywhere in the scene has:
    /// - A properly configured ResourceNode (ResourceType, displayName, HP, Drop_* prefab)
    /// - An active non-trigger Collider encompassing its mesh bounds (BoxCollider fallback if missing)
    /// Also logs a clear [Audit] summary of all ready-to-mine trees, rocks, and ores in the Unity Console.
    /// </summary>
    public class ResourceAutoBinder : MonoBehaviour
    {
        [Header("Drop Prefab Fallbacks (Optional — auto-resolved from PlayerMining if null)")]
        public GameObject dropWoodPrefab;
        public GameObject dropStonePrefab;
        public GameObject dropCoalPrefab;
        public GameObject dropCopperPrefab;
        public GameObject dropIronPrefab;
        public GameObject dropRawCopperPrefab;
        public GameObject dropRawIronPrefab;
        public GameObject dropDiamondPrefab;
        public GameObject dropSandPrefab;
        public GameObject dropGravelPrefab;
        public GameObject dropRawTungstenPrefab;

        private bool _hasLoggedAudit;

        private static readonly string[] TreeKeywords = { "tree", "oak", "pine", "birch", "taiga", "cactus" };
        private static readonly string[] SandKeywords = { "sanddeposit", "sand_deposit", "sand" };
        private static readonly string[] GravelKeywords = { "graveldeposit", "gravel_deposit", "gravel" };
        private static readonly string[] OreCoalKeywords = { "coal" };
        private static readonly string[] OreCopperKeywords = { "copper" };
        private static readonly string[] OreIronKeywords = { "iron" };
        private static readonly string[] OreDiamondKeywords = { "diamond" };
        private static readonly string[] OreTungstenKeywords = { "tungsten" };
        private static readonly string[] RockKeywords = { "rock", "boulder", "stone", "ore" };

        private static readonly string[] ExcludedKeywords =
        {
            "drop_", "pickaxe", "terrain", "water", "ocean", "river", "cloud",
            "pebble", "grass", "flower", "bush", "reed", "lily", "canvas",
            "player", "camera", "light", "spawner", "instancer", "eventsystem", "bootstrap"
        };

        private void Awake()
        {
            ResolveDropFallbacks();
        }

        private void Start()
        {
            // Immediate bind for any pre-placed scene objects
            BindSceneObjects(logAudit: false);

            // If no WorldResourceSpawner exists in the scene, log audit right away
            if (FindAnyObjectByType<WorldResourceSpawner>() == null)
            {
                LogActiveResourceAudit();
            }
        }

        public void ResolveDropFallbacks()
        {
            var mining = FindAnyObjectByType<PlayerMining>();
            if (mining == null) return;

            if (dropWoodPrefab == null) dropWoodPrefab = mining.dropWoodPrefab;
            if (dropStonePrefab == null) dropStonePrefab = mining.dropStonePrefab;
            if (dropCoalPrefab == null) dropCoalPrefab = mining.dropCoalPrefab;
            if (dropCopperPrefab == null) dropCopperPrefab = mining.dropCopperPrefab;
            if (dropIronPrefab == null) dropIronPrefab = mining.dropIronPrefab;
            if (dropRawCopperPrefab == null) dropRawCopperPrefab = mining.dropRawCopperPrefab;
            if (dropRawIronPrefab == null) dropRawIronPrefab = mining.dropRawIronPrefab;
            if (dropDiamondPrefab == null) dropDiamondPrefab = mining.dropDiamondPrefab;
            if (dropSandPrefab == null) dropSandPrefab = mining.dropSandPrefab;
            if (dropGravelPrefab == null) dropGravelPrefab = mining.dropGravelPrefab;
            if (dropRawTungstenPrefab == null) dropRawTungstenPrefab = mining.dropRawTungstenPrefab;
        }

        /// <summary>
        /// Ensures a single spawned/scene GameObject has ResourceNode + active Collider + Drop prefab.
        /// Safe to call directly from WorldResourceSpawner immediately after Instantiate().
        /// </summary>
        public bool EnsureBound(GameObject go)
        {
            if (go == null) return false;
            if (!TryDeduceResourceSpec(go.name, out ResourceType type, out string displayName, out int hp, out Color hitColor))
                return false;

            ResolveDropFallbacks();

            var node = go.GetComponent<ResourceNode>();
            if (node == null)
            {
                node = go.AddComponent<ResourceNode>();
                node.resourceType = type;
                node.displayName = displayName;
                node.maxHealth = hp;
                node.currentHealth = hp;
                node.hitParticleColor = hitColor;
                node.minDrops = 2;
                node.maxDrops = (type == ResourceType.Sand || type == ResourceType.Gravel) ? 4 : 3;
                node.respawnDelay = 30f;
            }
            else
            {
                if (string.IsNullOrEmpty(node.displayName)) node.displayName = displayName;
                if (node.maxHealth <= 0) node.maxHealth = hp;
                if (node.currentHealth <= 0 && !node.IsDepleted) node.currentHealth = node.maxHealth;
            }

            if (node.dropPrefab == null)
            {
                node.dropPrefab = GetDropPrefab(node.resourceType);
            }

            // Ensure at least one active Collider encompassing Renderer.bounds
            bool hasActiveCollider = false;
            var cols = go.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null && cols[i].enabled)
                {
                    hasActiveCollider = true;
                    break;
                }
            }

            if (!hasActiveCollider)
            {
                AddFittedBoxCollider(go);
            }

            return true;
        }

        /// <summary>
        /// Sweeps the entire active scene to bind any unconfigured Tree/Rock/Boulder/Ore objects
        /// and optionally logs the full [Audit] summary.
        /// </summary>
        public void BindSceneObjects(bool logAudit = true)
        {
            ResolveDropFallbacks();

            // Strip any accidental static Terrain treeInstances (none should exist)
            Terrain terrain = Terrain.activeTerrain;
            if (terrain != null && terrain.terrainData != null && terrain.terrainData.treeInstanceCount > 0)
            {
                terrain.terrainData.SetTreeInstances(Array.Empty<TreeInstance>(), false);
            }

            var renderers = FindObjectsByType<MeshRenderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;

                // If already inside a ResourceNode hierarchy, just make sure dropPrefab & collider exist
                var existingNode = r.GetComponentInParent<ResourceNode>();
                if (existingNode != null)
                {
                    EnsureBound(existingNode.gameObject);
                    continue;
                }

                // Walk up to the meaningful object root (top-level or direct child of a container)
                Transform target = r.transform;
                while (target.parent != null && target.parent.parent != null)
                {
                    if (MatchesMineableName(target.name)) break;
                    target = target.parent;
                }

                if (MatchesMineableName(target.name))
                {
                    EnsureBound(target.gameObject);
                }
            }

            if (logAudit)
            {
                LogActiveResourceAudit();
            }
        }

        /// <summary>
        /// Logs the exact count of ready-to-mine trees, rocks, and ores with active colliders.
        /// </summary>
        public void LogActiveResourceAudit()
        {
            var nodes = FindObjectsByType<ResourceNode>();
            int trees = 0;
            int rocks = 0;
            int ores = 0;
            int sands = 0;
            int missingCol = 0;

            for (int i = 0; i < nodes.Length; i++)
            {
                var n = nodes[i];
                if (n == null || !n.gameObject.activeInHierarchy) continue;

                bool hasCol = false;
                var cols = n.GetComponentsInChildren<Collider>(false);
                for (int c = 0; c < cols.Length; c++)
                {
                    if (cols[c] != null && cols[c].enabled) { hasCol = true; break; }
                }
                if (!hasCol)
                {
                    AddFittedBoxCollider(n.gameObject);
                    hasCol = true;
                }
                if (!hasCol) { missingCol++; continue; }

                switch (n.resourceType)
                {
                    case ResourceType.Wood:
                        trees++;
                        break;
                    case ResourceType.Stone:
                        rocks++;
                        break;
                    case ResourceType.Sand:
                        sands++;
                        break;
                    case ResourceType.Coal:
                    case ResourceType.Copper:
                    case ResourceType.Iron:
                    case ResourceType.RawCopper:
                    case ResourceType.RawIron:
                    case ResourceType.Diamond:
                        ores++;
                        break;
                }
            }

            _hasLoggedAudit = true;
            Debug.Log($"[Audit] {trees} arbres, {rocks} roches, {ores} minerais et {sands} gisements de sable prêts à être minés (Total: {trees + rocks + ores + sands} ResourceNodes actifs avec Collider, sansCollider={missingCol})");
        }

        public bool HasLoggedAudit => _hasLoggedAudit;

        private GameObject GetDropPrefab(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Wood:    return dropWoodPrefab;
                case ResourceType.Stone:   return dropStonePrefab;
                case ResourceType.Coal:      return dropCoalPrefab;
                case ResourceType.Copper:    return dropCopperPrefab;
                case ResourceType.Iron:      return dropIronPrefab;
                case ResourceType.RawCopper: return dropRawCopperPrefab != null ? dropRawCopperPrefab : dropCopperPrefab;
                case ResourceType.RawIron:   return dropRawIronPrefab != null ? dropRawIronPrefab : dropIronPrefab;
                case ResourceType.Diamond:   return dropDiamondPrefab;
                case ResourceType.Sand:        return dropSandPrefab;
                case ResourceType.Gravel:      return dropGravelPrefab;
                case ResourceType.RawTungsten: return dropRawTungstenPrefab != null ? dropRawTungstenPrefab : dropIronPrefab;
                default:                       return dropStonePrefab;
            }
        }

        private static bool MatchesMineableName(string objName)
        {
            return TryDeduceResourceSpec(objName, out _, out _, out _, out _);
        }

        public static bool TryDeduceResourceSpec(string objName, out ResourceType type, out string displayName, out int hp, out Color hitColor)
        {
            type = ResourceType.Stone;
            displayName = "Rocher";
            hp = 3;
            hitColor = new Color(0.60f, 0.63f, 0.68f);

            if (string.IsNullOrEmpty(objName)) return false;
            string low = objName.ToLowerInvariant();

            for (int i = 0; i < ExcludedKeywords.Length; i++)
            {
                if (low.Contains(ExcludedKeywords[i])) return false;
            }

            if (ContainsAny(low, GravelKeywords))
            {
                type = ResourceType.Gravel;
                displayName = "Gisement de Gravier";
                hp = 2;
                hitColor = new Color(0.64f, 0.58f, 0.49f);
                return true;
            }
            if (ContainsAny(low, SandKeywords))
            {
                type = ResourceType.Sand;
                displayName = "Tas de Sable";
                hp = 2;
                hitColor = new Color(0.95f, 0.79f, 0.42f);
                return true;
            }
            if (ContainsAny(low, OreTungstenKeywords))
            {
                type = ResourceType.RawTungsten;
                displayName = "Filon de Tungstène";
                hp = 5;
                hitColor = new Color(0.36f, 0.46f, 0.56f);
                return true;
            }
            if (ContainsAny(low, OreDiamondKeywords))
            {
                type = ResourceType.Diamond;
                displayName = "Diamant";
                hp = 5;
                hitColor = new Color(0.18f, 0.90f, 1.00f);
                return true;
            }
            if (ContainsAny(low, OreIronKeywords))
            {
                type = ResourceType.RawIron;
                displayName = "Filon de Fer";
                hp = 4;
                hitColor = new Color(0.68f, 0.78f, 0.88f);
                return true;
            }
            if (ContainsAny(low, OreCopperKeywords))
            {
                type = ResourceType.RawCopper;
                displayName = "Filon de Cuivre";
                hp = 4;
                hitColor = new Color(0.92f, 0.48f, 0.16f);
                return true;
            }
            if (ContainsAny(low, OreCoalKeywords))
            {
                type = ResourceType.Coal;
                displayName = "Charbon";
                hp = 4;
                hitColor = new Color(0.18f, 0.19f, 0.22f);
                return true;
            }
            if (ContainsAny(low, TreeKeywords))
            {
                type = ResourceType.Wood;
                if (low.Contains("birch")) { displayName = "Bouleau"; hp = 3; hitColor = new Color(0.82f, 0.78f, 0.68f); }
                else if (low.Contains("taiga")) { displayName = "Sapin Enneigé"; hp = 4; hitColor = new Color(0.70f, 0.78f, 0.86f); }
                else if (low.Contains("pine")) { displayName = "Sapin"; hp = 3; hitColor = new Color(0.45f, 0.28f, 0.14f); }
                else if (low.Contains("cactus")) { displayName = "Cactus"; hp = 3; hitColor = new Color(0.26f, 0.68f, 0.30f); }
                else { displayName = "Chêne"; hp = 3; hitColor = new Color(0.55f, 0.34f, 0.16f); }
                return true;
            }
            if (ContainsAny(low, RockKeywords))
            {
                type = ResourceType.Stone;
                if (low.Contains("boulder"))
                {
                    displayName = low.Contains("02") ? "Falaise Cubique" : "Grand Rocher";
                    hp = low.Contains("02") ? 6 : 5;
                }
                else
                {
                    displayName = "Rocher";
                    hp = 3;
                }
                hitColor = new Color(0.58f, 0.61f, 0.66f);
                return true;
            }

            return false;
        }

        private static bool ContainsAny(string text, string[] keywords)
        {
            for (int i = 0; i < keywords.Length; i++)
            {
                if (text.Contains(keywords[i])) return true;
            }
            return false;
        }

        private static void AddFittedBoxCollider(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds worldBounds = new Bounds(go.transform.position, Vector3.one * 1.5f);

            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                if (!hasBounds)
                {
                    worldBounds = renderers[i].bounds;
                    hasBounds = true;
                }
                else
                {
                    worldBounds.Encapsulate(renderers[i].bounds);
                }
            }

            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = false;

            if (hasBounds)
            {
                Vector3 localCenter = go.transform.InverseTransformPoint(worldBounds.center);
                Vector3 ls = go.transform.lossyScale;
                Vector3 invScale = new Vector3(
                    Mathf.Abs(ls.x) > 0.0001f ? 1f / Mathf.Abs(ls.x) : 1f,
                    Mathf.Abs(ls.y) > 0.0001f ? 1f / Mathf.Abs(ls.y) : 1f,
                    Mathf.Abs(ls.z) > 0.0001f ? 1f / Mathf.Abs(ls.z) : 1f
                );
                Vector3 localSize = Vector3.Scale(worldBounds.size, invScale);
                box.center = localCenter;
                box.size = Vector3.Max(localSize, new Vector3(1.2f, 1.4f, 1.2f));
            }
            else
            {
                box.center = new Vector3(0f, 1.0f, 0f);
                box.size = new Vector3(1.5f, 2.0f, 1.5f);
            }
        }
    }
}
