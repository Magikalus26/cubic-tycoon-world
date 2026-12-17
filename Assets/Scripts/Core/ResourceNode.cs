using System;
using System.Collections;
using UnityEngine;

namespace CubicTycoon
{
    public enum ResourceType
    {
        Wood,
        Stone,
        Coal,
        Copper,
        Iron,
        Diamond,
        CardCopper,
        CardIron,
        CardDiamond,
        CopperIngot,
        IronIngot,
        SteelIngot,
        CopperDust,
        IronDust,
        ChickenWood,
        ChickenStone,
        ChickenCoal,
        ChickenCopper,
        ChickenIron,
        ChickenDiamond,
        // 21 AE2 3D Storage Disks (7 tiers x 3 categories)
        DiskItem1K, DiskItem4K, DiskItem8K, DiskItem12K, DiskItem16K, DiskItem32K, DiskItem64K,
        DiskFluid1K, DiskFluid4K, DiskFluid8K, DiskFluid12K, DiskFluid16K, DiskFluid32K, DiskFluid64K,
        DiskEnergy1K, DiskEnergy4K, DiskEnergy8K, DiskEnergy12K, DiskEnergy16K, DiskEnergy32K, DiskEnergy64K,
        // 24 Recoverable / Placeable Building Items (Machines, Generators, AE2, Flux & 4 Chest Tiers)
        Building_Chest_Basic,
        Building_Chest_Copper,
        Building_Chest_Iron,
        Building_Chest_Diamond,
        Building_UpgradeStation,
        Building_ElectricFurnace,
        Building_OreCrusher,
        Building_CoalGenerator,
        Building_SolarGenerator,
        Building_WindGenerator,
        Building_WaterWheel,
        Building_AutoSawmill,
        Building_RoostSingle,
        Building_RoostBreeder,
        Building_RoostCollector,
        // Preserve exact enum integer IDs (skipping removed Flux slots 56..58) for 100% save backward compatibility!
        Building_AEController = 59,
        Building_AEDriveBay,
        Building_AETerminal,
        Building_AEImportBus,
        Building_AEExportBus,
        Building_AEInterfaceCraft,
        // Stage 8 Early/Mid-Game Materials & 3 Basic Machines
        Glass,
        Charcoal,
        WoodPlank,
        Sawdust,
        ReinforcedBeam,
        StoneBrick,
        Gravel,
        Sand,
        SteelPlate,
        Building_CoalFurnace,
        Building_WoodCutter,
        Building_StoneCutter,
        // Stage 9 Raw Ores (strictly separated from smelted CopperIngot & IronIngot!)
        RawCopper,
        RawIron,
        // Physical LaserIO Visual Laser Transfer Nodes & Laser Wrench (NO Wi-Fi!)
        Building_LaserNode = 80,
        Building_LaserAdvancedNode = 81,
        LaserWrench = 82,
        // Stage 23 Chickens / Roost Progression Overhaul (skipping removed WifiRemote ID 83)
        ChickenGravel = 84,
        Building_ChickenIncubator,
        Building_ChickenBreeder,
        // Stage 31 4th Starter Chicken (Sand Chicken)
        ChickenSand,
        // Stage 32 Storage Drawers (Wood & Framed Customizable + Capacity Upgrade Cards)
        Building_WoodDrawer,
        Building_FramedDrawer,
        DrawerCardCopper,
        DrawerCardIron,
        DrawerCardDiamond,
        // Stage 40 Tungsten Ore & Industrial Ingot
        RawTungsten,
        TungstenIngot,
        // Stage 42 CardAssembler & Mekanism-Style Multi-Slot SmeltingFactory
        SlotUpgradeCard,
        SpeedUpgradeCard,
        Building_CardAssembler,
        Building_SmeltingFactory,
        // Stage 43 Hydraulic System (WaterPump, WaterChicken & WaterCell)
        WaterCell,
        ChickenWater,
        Building_WaterPump,
        // Stage 46 Modular Architectural Construction Tool (BuildWrench)
        BuildWrench
    }

    /// <summary>
    /// Single unified resource cost entry shared by InventorySystem, BuildMenuManager,
    /// BuildPlacementController, and SkillTreeManager (zero string-based comparisons).
    /// </summary>
    [Serializable]
    public struct ResourceCost
    {
        public ResourceType resourceType;
        public int amount;

        public ResourceCost(ResourceType type, int amount)
        {
            this.resourceType = type;
            this.amount = amount;
        }
    }

    /// <summary>
    /// Harvestable world resource (Tree, Rock, or Ore) with:
    /// - Hit wobble (X/Z tilt + punch scale) & 0.08s bright white hit flash (zero material leak via MPB)
    /// - Destruction animation: 90-degree sideways timber fall (0.5s) for trees, elastic shatter shrink for rocks/ores
    /// - Spawning 2-3 parabolic ResourceDrops + automatic 30s Forager-style respawn with pop animation.
    /// </summary>
    public class ResourceNode : MonoBehaviour
    {
        [Header("Resource Identity")]
        public ResourceType resourceType = ResourceType.Stone;
        public string displayName = "Pierre";
        public Color hitParticleColor = new Color(0.55f, 0.58f, 0.65f, 1f);

        [Header("Health & Drops")]
        public GameObject dropPrefab;
        public int maxHealth = 3;
        public int currentHealth = 3;
        public int yieldPerHarvest = 1;
        public int minDrops = 2;
        public int maxDrops = 3;
        public float respawnDelay = 30f;

        [Header("Hit & Destruction Tuning")]
        [SerializeField] private float hitBounceDuration = 0.22f;
        [SerializeField] private float hitFlashDuration = 0.08f;
        [SerializeField] private float treeFallDuration = 0.50f;
        [SerializeField] private float rockBreakDuration = 0.18f;
        [SerializeField] private float popDuration = 0.35f;

        public bool IsDepleted => _isDepleted || _isBreaking;
        public float RespawnTimeRemaining => _respawnRemaining;

        private Vector3 _baseScale = Vector3.one;
        private Quaternion _baseRotation = Quaternion.identity;
        private float _bounceTimer;
        private float _flashTimer;
        private Vector3 _wobbleAxis = Vector3.right;
        private bool _isDepleted;
        private bool _isBreaking;
        private float _respawnRemaining;

        private Renderer[] _renderers;
        private Collider[] _colliders;
        private MaterialPropertyBlock _flashMpb;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            _baseScale = transform.localScale;
            if (_baseScale.sqrMagnitude < 0.0001f) _baseScale = Vector3.one;
            _baseRotation = transform.localRotation;
            currentHealth = maxHealth;
            _renderers = GetComponentsInChildren<Renderer>(true);
            _colliders = GetComponentsInChildren<Collider>(true);
            _flashMpb = new MaterialPropertyBlock();
        }

        public void SetBaseScale(Vector3 scale)
        {
            _baseScale = scale;
            transform.localScale = scale;
            _baseRotation = transform.localRotation;
        }

        private void Update()
        {
            if (_isDepleted || _isBreaking) return;

            // 1. Hit wobble (X/Z tilt + vertical punch scale squash/rebound)
            if (_bounceTimer > 0f)
            {
                _bounceTimer -= Time.deltaTime;
                float u = 1f - Mathf.Clamp01(_bounceTimer / hitBounceDuration);
                float damp = 1f - u;
                float osc = Mathf.Sin(u * Mathf.PI * 2.5f) * damp;
                float punch = Mathf.Sin(u * Mathf.PI) * damp;

                float tiltAngle = (resourceType == ResourceType.Wood ? 9.5f : 6.5f) * osc;
                transform.localRotation = Quaternion.AngleAxis(tiltAngle, _wobbleAxis) * _baseRotation;

                float squashY = 1f - 0.14f * punch;
                float stretchXZ = 1f + 0.09f * punch;
                transform.localScale = new Vector3(_baseScale.x * stretchXZ, _baseScale.y * squashY, _baseScale.z * stretchXZ);

                if (_bounceTimer <= 0f)
                {
                    transform.localRotation = _baseRotation;
                    transform.localScale = _baseScale;
                }
            }

            // 2. Fast 0.08s bright white flash via MaterialPropertyBlock (zero material leaks!)
            if (_flashTimer > 0f)
            {
                _flashTimer -= Time.deltaTime;
                if (_flashTimer <= 0f)
                {
                    ClearHitFlash();
                }
            }
        }

        /// <summary>
        /// Deals mining damage with directional wobble + white hit flash.
        /// Returns true if HP reached 0.
        /// </summary>
        public bool TakeDamage(int amount, Vector3 hitDirectionWorld)
        {
            if (_isDepleted || _isBreaking) return false;

            currentHealth = Mathf.Max(0, currentHealth - Mathf.Max(1, amount));
            _bounceTimer = hitBounceDuration;

            Vector3 flatDir = new Vector3(hitDirectionWorld.x, 0f, hitDirectionWorld.z);
            if (flatDir.sqrMagnitude < 0.01f) flatDir = Vector3.forward;
            _wobbleAxis = Vector3.Cross(Vector3.up, flatDir.normalized).normalized;

            ApplyHitFlash();
            return currentHealth <= 0;
        }

        public void DestroyAndSpawnDrops(Vector3 pushDirWorld, Action<Vector3, ResourceType, int> spawnDropsCallback)
        {
            if (_isDepleted || _isBreaking) return;
            _isBreaking = true;
            _bounceTimer = 0f;
            SetCollidersEnabled(false);

            int dropCount = UnityEngine.Random.Range(minDrops, maxDrops + 1);
            StartCoroutine(DestructionAndRespawnRoutine(pushDirWorld, dropCount, spawnDropsCallback));
        }

        private IEnumerator DestructionAndRespawnRoutine(Vector3 pushDirWorld, int dropCount, Action<Vector3, ResourceType, int> spawnDropsCallback)
        {
            // Keep bright flash briefly on final blow then clear
            yield return new WaitForSeconds(0.05f);
            ClearHitFlash();

            if (resourceType == ResourceType.Wood)
            {
                // TREE: 90-degree sideways timber fall around its base over 0.5s!
                Vector3 fallDir = new Vector3(pushDirWorld.x, 0f, pushDirWorld.z);
                if (fallDir.sqrMagnitude < 0.01f) fallDir = transform.forward;
                fallDir.Normalize();
                Vector3 fallAxis = Vector3.Cross(Vector3.up, fallDir).normalized;

                float elapsed = 0f;
                while (elapsed < treeFallDuration)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / treeFallDuration);
                    // Gravity acceleration curve (ease-in cubic)
                    float angle = 90f * (t * t * (0.4f + 0.6f * t));
                    transform.localRotation = Quaternion.AngleAxis(angle, fallAxis) * _baseRotation;
                    yield return null;
                }

                // Spawn 2-3 Drop_Wood logs along the fallen trunk!
                Vector3 dropOrigin = transform.position + fallDir * 1.4f + Vector3.up * 0.6f;
                spawnDropsCallback?.Invoke(dropOrigin, resourceType, dropCount);
            }
            else
            {
                // ROCK / ORE: immediate burst of drops + rapid elastic shatter shrink!
                Vector3 dropOrigin = transform.position + Vector3.up * 0.7f;
                spawnDropsCallback?.Invoke(dropOrigin, resourceType, dropCount);

                float elapsed = 0f;
                while (elapsed < rockBreakDuration)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / rockBreakDuration);
                    float s = t < 0.30f
                        ? Mathf.Lerp(1.0f, 1.16f, t / 0.30f)
                        : Mathf.Lerp(1.16f, 0.02f, (t - 0.30f) / 0.70f);
                    transform.localScale = _baseScale * s;
                    yield return null;
                }
            }

            // Hide and wait respawnDelay seconds for Forager-style respawn (tracking remaining time for SaveSystem!)
            _isBreaking = false;
            _isDepleted = true;
            _respawnRemaining = respawnDelay;
            SetRenderersEnabled(false);
            if (resourceType == ResourceType.RawTungsten)
                SaveSystem.RequestImmediateSave();

            while (_respawnRemaining > 0f)
            {
                _respawnRemaining = Mathf.Max(0f, _respawnRemaining - Time.deltaTime);
                yield return null;
            }

            // Respawn with elastic pop animation
            currentHealth = maxHealth;
            _isDepleted = false;
            _respawnRemaining = 0f;
            transform.localRotation = _baseRotation;
            transform.localScale = _baseScale * 0.01f;
            SetRenderersEnabled(true);
            SetCollidersEnabled(true);
            if (resourceType == ResourceType.RawTungsten)
                SaveSystem.RequestImmediateSave();

            float popElapsed = 0f;
            while (popElapsed < popDuration)
            {
                popElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(popElapsed / popDuration);
                float s = t < 0.65f
                    ? Mathf.Lerp(0.01f, 1.18f, Mathf.SmoothStep(0f, 1f, t / 0.65f))
                    : Mathf.Lerp(1.18f, 1.0f, (t - 0.65f) / 0.35f);
                transform.localScale = _baseScale * s;
                yield return null;
            }
            transform.localScale = _baseScale;
        }

        /// <summary>
        /// Restores a previously mined ore vein's depleted/respawning state from SaveSystem.
        /// </summary>
        public void RestoreDepletedState(float remainingSeconds)
        {
            if (remainingSeconds <= 0.1f) return;
            StopAllCoroutines();
            _isBreaking = false;
            _isDepleted = true;
            _respawnRemaining = Mathf.Min(remainingSeconds, respawnDelay);
            currentHealth = 0;
            SetCollidersEnabled(false);
            SetRenderersEnabled(false);
            StartCoroutine(ResumeRespawnRoutine());
        }

        private IEnumerator ResumeRespawnRoutine()
        {
            while (_respawnRemaining > 0f)
            {
                _respawnRemaining = Mathf.Max(0f, _respawnRemaining - Time.deltaTime);
                yield return null;
            }
            currentHealth = maxHealth;
            _isDepleted = false;
            _respawnRemaining = 0f;
            transform.localRotation = _baseRotation;
            transform.localScale = _baseScale;
            SetRenderersEnabled(true);
            SetCollidersEnabled(true);
            if (resourceType == ResourceType.RawTungsten)
                SaveSystem.RequestImmediateSave();
        }

        private void ApplyHitFlash()
        {
            _flashTimer = hitFlashDuration;
            if (_renderers == null) return;
            _flashMpb.SetColor(EmissionColorId, new Color(0.85f, 0.85f, 0.85f, 1f));
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null) _renderers[i].SetPropertyBlock(_flashMpb);
            }
        }

        private void ClearHitFlash()
        {
            if (_renderers == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null) _renderers[i].SetPropertyBlock(null);
            }
        }

        private void SetRenderersEnabled(bool active)
        {
            if (_renderers == null) return;
            for (int i = 0; i < _renderers.Length; i++)
                if (_renderers[i] != null) _renderers[i].enabled = active;
        }

        private void SetCollidersEnabled(bool active)
        {
            if (_colliders == null) return;
            for (int i = 0; i < _colliders.Length; i++)
                if (_colliders[i] != null) _colliders[i].enabled = active;
        }

        public static bool IsUpgradeCard(ResourceType type)
        {
            return type == ResourceType.CardCopper ||
                   type == ResourceType.CardIron ||
                   type == ResourceType.CardDiamond;
        }

        public static bool IsChicken(ResourceType type)
        {
            return type == ResourceType.ChickenWood ||
                   type == ResourceType.ChickenStone ||
                   type == ResourceType.ChickenGravel ||
                   type == ResourceType.ChickenSand ||
                   type == ResourceType.ChickenWater ||
                   type == ResourceType.ChickenCoal ||
                   type == ResourceType.ChickenCopper ||
                   type == ResourceType.ChickenIron ||
                   type == ResourceType.ChickenDiamond;
        }

        public static ResourceType GetChickenDropResource(ResourceType chickenType)
        {
            switch (chickenType)
            {
                case ResourceType.ChickenWood:    return ResourceType.Wood;
                case ResourceType.ChickenStone:   return ResourceType.Stone;
                case ResourceType.ChickenGravel:  return ResourceType.Gravel;
                case ResourceType.ChickenSand:    return ResourceType.Sand;
                case ResourceType.ChickenWater:   return ResourceType.WaterCell;
                case ResourceType.ChickenCoal:    return ResourceType.Coal;
                case ResourceType.ChickenCopper:  return ResourceType.RawCopper;
                case ResourceType.ChickenIron:    return ResourceType.RawIron;
                case ResourceType.ChickenDiamond: return ResourceType.Diamond;
                default:                          return ResourceType.Wood;
            }
        }

        public static bool IsAEDisk(ResourceType type, out AECellCategory category, out AECellTier tier)
        {
            int v = (int)type;
            int itemStart = (int)ResourceType.DiskItem1K;
            int fluidStart = (int)ResourceType.DiskFluid1K;
            int energyStart = (int)ResourceType.DiskEnergy1K;

            if (v >= itemStart && v < itemStart + 7)
            {
                category = AECellCategory.Items;
                tier = (AECellTier)(v - itemStart);
                return true;
            }
            if (v >= fluidStart && v < fluidStart + 7)
            {
                category = AECellCategory.Fluids;
                tier = (AECellTier)(v - fluidStart);
                return true;
            }
            if (v >= energyStart && v < energyStart + 7)
            {
                category = AECellCategory.Energy;
                tier = (AECellTier)(v - energyStart);
                return true;
            }
            category = AECellCategory.Items;
            tier = AECellTier.T1K;
            return false;
        }

        public static bool CanToolDismantleMachines(bool isPickaxeSlot, ResourceType heldItem)
        {
            // Slot 1 Pickaxe always dismantles machines; ready for future Copper/Iron/Diamond Pickaxes & Omni-Tool!
            return isPickaxeSlot;
        }

        public static bool IsBuildingItem(ResourceType type, out BuildableKind kind, out ChestTier chestTier)
        {
            chestTier = ChestTier.Basic;
            switch (type)
            {
                case ResourceType.Building_Chest_Basic:     kind = BuildableKind.SmallChest;       chestTier = ChestTier.Basic;   return true;
                case ResourceType.Building_Chest_Copper:    kind = BuildableKind.SmallChest;       chestTier = ChestTier.Copper;  return true;
                case ResourceType.Building_Chest_Iron:      kind = BuildableKind.SmallChest;       chestTier = ChestTier.Iron;    return true;
                case ResourceType.Building_Chest_Diamond:   kind = BuildableKind.SmallChest;       chestTier = ChestTier.Diamond; return true;
                case ResourceType.Building_UpgradeStation:  kind = BuildableKind.UpgradeStation;   return true;
                case ResourceType.Building_ElectricFurnace: kind = BuildableKind.ElectricFurnace;  return true;
                case ResourceType.Building_OreCrusher:      kind = BuildableKind.OreCrusher;       return true;
                case ResourceType.Building_CoalGenerator:   kind = BuildableKind.CoalGenerator;    return true;
                case ResourceType.Building_SolarGenerator:  kind = BuildableKind.SolarGenerator;   return true;
                case ResourceType.Building_WindGenerator:   kind = BuildableKind.WindGenerator;    return true;
                case ResourceType.Building_WaterWheel:      kind = BuildableKind.WaterWheel;       return true;
                case ResourceType.Building_AutoSawmill:     kind = BuildableKind.AutoSawmill;      return true;
                case ResourceType.Building_RoostSingle:     kind = BuildableKind.RoostSingle;      return true;
                case ResourceType.Building_RoostBreeder:    kind = BuildableKind.RoostBreeder;     return true;
                case ResourceType.Building_RoostCollector:  kind = BuildableKind.RoostCollector;   return true;
                case ResourceType.Building_AEController:    kind = BuildableKind.AEController;     return true;
                case ResourceType.Building_AEDriveBay:      kind = BuildableKind.AEDriveBay;       return true;
                case ResourceType.Building_AETerminal:      kind = BuildableKind.AETerminal;       return true;
                case ResourceType.Building_AEImportBus:     kind = BuildableKind.AEImportBus;      return true;
                case ResourceType.Building_AEExportBus:     kind = BuildableKind.AEExportBus;      return true;
                case ResourceType.Building_AEInterfaceCraft:kind = BuildableKind.AEInterfaceCraft; return true;
                case ResourceType.Building_CoalFurnace:     kind = BuildableKind.CoalFurnace;      return true;
                case ResourceType.Building_WoodCutter:      kind = BuildableKind.WoodCutter;       return true;
                case ResourceType.Building_StoneCutter:     kind = BuildableKind.StoneCutter;      return true;
                case ResourceType.Building_LaserNode:       kind = BuildableKind.LaserNode;        return true;
                case ResourceType.Building_LaserAdvancedNode: kind = BuildableKind.LaserAdvancedNode; return true;
                case ResourceType.Building_ChickenIncubator:  kind = BuildableKind.ChickenIncubator;  return true;
                case ResourceType.Building_ChickenBreeder:    kind = BuildableKind.ChickenBreeder;    return true;
                case ResourceType.Building_WoodDrawer:        kind = BuildableKind.WoodDrawer;        return true;
                case ResourceType.Building_FramedDrawer:      kind = BuildableKind.FramedDrawer;      return true;
                case ResourceType.Building_CardAssembler:     kind = BuildableKind.CardAssembler;     return true;
                case ResourceType.Building_SmeltingFactory:   kind = BuildableKind.SmeltingFactory;   return true;
                case ResourceType.Building_WaterPump:         kind = BuildableKind.WaterPump;         return true;
                default:
                    kind = BuildableKind.SmallChest;
                    return false;
            }
        }

        public static ResourceType GetBuildingItemType(BuildableKind kind, ChestTier chestTier = ChestTier.Basic)
        {
            switch (kind)
            {
                case BuildableKind.SmallChest:
                    switch (chestTier)
                    {
                        case ChestTier.Copper:  return ResourceType.Building_Chest_Copper;
                        case ChestTier.Iron:    return ResourceType.Building_Chest_Iron;
                        case ChestTier.Diamond: return ResourceType.Building_Chest_Diamond;
                        default:                return ResourceType.Building_Chest_Basic;
                    }
                case BuildableKind.UpgradeStation:   return ResourceType.Building_UpgradeStation;
                case BuildableKind.ElectricFurnace:  return ResourceType.Building_ElectricFurnace;
                case BuildableKind.OreCrusher:       return ResourceType.Building_OreCrusher;
                case BuildableKind.CoalGenerator:    return ResourceType.Building_CoalGenerator;
                case BuildableKind.SolarGenerator:   return ResourceType.Building_SolarGenerator;
                case BuildableKind.WindGenerator:    return ResourceType.Building_WindGenerator;
                case BuildableKind.WaterWheel:       return ResourceType.Building_WaterWheel;
                case BuildableKind.AutoSawmill:      return ResourceType.Building_AutoSawmill;
                case BuildableKind.RoostSingle:      return ResourceType.Building_RoostSingle;
                case BuildableKind.RoostBreeder:     return ResourceType.Building_RoostBreeder;
                case BuildableKind.RoostCollector:   return ResourceType.Building_RoostCollector;
                case BuildableKind.AEController:     return ResourceType.Building_AEController;
                case BuildableKind.AEDriveBay:       return ResourceType.Building_AEDriveBay;
                case BuildableKind.AETerminal:       return ResourceType.Building_AETerminal;
                case BuildableKind.AEImportBus:      return ResourceType.Building_AEImportBus;
                case BuildableKind.AEExportBus:      return ResourceType.Building_AEExportBus;
                case BuildableKind.AEInterfaceCraft: return ResourceType.Building_AEInterfaceCraft;
                case BuildableKind.CoalFurnace:      return ResourceType.Building_CoalFurnace;
                case BuildableKind.WoodCutter:       return ResourceType.Building_WoodCutter;
                case BuildableKind.StoneCutter:      return ResourceType.Building_StoneCutter;
                case BuildableKind.LaserNode:         return ResourceType.Building_LaserNode;
                case BuildableKind.LaserAdvancedNode: return ResourceType.Building_LaserAdvancedNode;
                case BuildableKind.ChickenIncubator:  return ResourceType.Building_ChickenIncubator;
                case BuildableKind.ChickenBreeder:    return ResourceType.Building_ChickenBreeder;
                case BuildableKind.WoodDrawer:        return ResourceType.Building_WoodDrawer;
                case BuildableKind.FramedDrawer:      return ResourceType.Building_FramedDrawer;
                case BuildableKind.CardAssembler:     return ResourceType.Building_CardAssembler;
                case BuildableKind.SmeltingFactory:   return ResourceType.Building_SmeltingFactory;
                case BuildableKind.WaterPump:         return ResourceType.Building_WaterPump;
                default:                              return ResourceType.Building_Chest_Basic;
            }
        }

        public static string GetMaterialDisplayName(ResourceType type)
        {
            if (IsAEDisk(type, out AECellCategory cat, out AECellTier tier))
            {
                string catLbl = cat == AECellCategory.Items ? "Items" : (cat == AECellCategory.Fluids ? "Fluides" : "Énergie");
                return $"Disque {catLbl} {StorageCellData.TierLabels[(int)tier]}";
            }

            switch (type)
            {
                case ResourceType.Wood:           return "Bois";
                case ResourceType.Stone:          return "Pierre";
                case ResourceType.Coal:           return "Charbon";
                case ResourceType.Copper:         return "Cuivre";
                case ResourceType.Iron:           return "Fer";
                case ResourceType.Diamond:        return "Diamant";
                case ResourceType.CardCopper:     return "Carte Cuivre";
                case ResourceType.CardIron:       return "Carte Fer";
                case ResourceType.CardDiamond:    return "Carte Diamant";
                case ResourceType.CopperIngot:    return "Lingot Cuivre";
                case ResourceType.IronIngot:      return "Lingot Fer";
                case ResourceType.SteelIngot:     return "Lingot Acier";
                case ResourceType.CopperDust:     return "Poudre Cuivre";
                case ResourceType.IronDust:       return "Poudre Fer";
                case ResourceType.ChickenWood:    return "Poule Bois";
                case ResourceType.ChickenStone:   return "Poule Pierre";
                case ResourceType.ChickenGravel:  return "Poule Gravier";
                case ResourceType.ChickenSand:    return "Poule de Sable";
                case ResourceType.ChickenWater:   return "Poule à Eau";
                case ResourceType.ChickenCoal:    return "Poule Charbon";
                case ResourceType.ChickenCopper:  return "Poule Cuivre";
                case ResourceType.ChickenIron:    return "Poule Fer";
                case ResourceType.ChickenDiamond: return "Poule Diamant";
                case ResourceType.Building_Chest_Basic:     return "Petit Coffre";
                case ResourceType.Building_Chest_Copper:    return "Coffre Cuivre";
                case ResourceType.Building_Chest_Iron:      return "Coffre Fer";
                case ResourceType.Building_Chest_Diamond:   return "Coffre Diamant";
                case ResourceType.Building_WoodDrawer:      return "Drawer en Bois";
                case ResourceType.Building_FramedDrawer:    return "Drawer Encadré";
                case ResourceType.DrawerCardCopper:         return "Carte Stockage Cuivre";
                case ResourceType.DrawerCardIron:           return "Carte Stockage Fer";
                case ResourceType.DrawerCardDiamond:        return "Carte Stockage Diamant";
                case ResourceType.Building_UpgradeStation:  return "Station d'Amélioration";
                case ResourceType.Building_ElectricFurnace: return "Four à Énergie";
                case ResourceType.Building_OreCrusher:      return "Broyeur x2";
                case ResourceType.Building_CoalGenerator:   return "Générateur Charbon";
                case ResourceType.Building_SolarGenerator:  return "Panneau Solaire";
                case ResourceType.Building_WindGenerator:   return "Éolienne";
                case ResourceType.Building_WaterWheel:      return "Roue à Eau";
                case ResourceType.Building_AutoSawmill:     return "Scie Forestière";
                case ResourceType.Building_RoostSingle:     return "Poulailler";
                case ResourceType.Building_RoostBreeder:    return "Éleveur Poules";
                case ResourceType.Building_RoostCollector:  return "Collecteur";
                case ResourceType.Building_AEController:    return "Contrôleur AE2";
                case ResourceType.Building_AEDriveBay:      return "Baie Disques AE2";
                case ResourceType.Building_AETerminal:      return "Terminal AE2";
                case ResourceType.Building_AEImportBus:     return "Bus Import AE2";
                case ResourceType.Building_AEExportBus:     return "Bus Export AE2";
                case ResourceType.Building_AEInterfaceCraft:return "Interface Stock AE2";
                case ResourceType.Glass:                    return "Verre";
                case ResourceType.Charcoal:                 return "Charbon de Bois";
                case ResourceType.WoodPlank:                return "Planche Cubique";
                case ResourceType.Sawdust:                  return "Sciure";
                case ResourceType.ReinforcedBeam:           return "Poutre Renforcée";
                case ResourceType.StoneBrick:               return "Brique de Pierre";
                case ResourceType.Gravel:                   return "Gravier";
                case ResourceType.Sand:                     return "Sable";
                case ResourceType.SteelPlate:               return "Plaque d'Acier";
                case ResourceType.Building_CoalFurnace:     return "Four à Charbon";
                case ResourceType.Building_WoodCutter:      return "Tailleuse de Bois";
                case ResourceType.Building_StoneCutter:     return "Tailleuse de Pierre";
                case ResourceType.RawCopper:                  return "Minerai Cuivre Brut";
                case ResourceType.RawIron:                    return "Minerai Fer Brut";
                case ResourceType.RawTungsten:                return "Minerai Tungstène Brut";
                case ResourceType.TungstenIngot:              return "Lingot de Tungstène";
                case ResourceType.SlotUpgradeCard:            return "Carte Extension Slot";
                case ResourceType.SpeedUpgradeCard:           return "Carte de Vitesse";
                case ResourceType.Building_CardAssembler:     return "Assembleur de Cartes";
                case ResourceType.Building_SmeltingFactory:   return "Fonderie Multi-Slots";
                case ResourceType.WaterCell:                  return "Cellule d'Eau";
                case ResourceType.Building_WaterPump:         return "Pompe à Eau";
                case ResourceType.Building_LaserNode:         return "Nœud Laser";
                case ResourceType.Building_LaserAdvancedNode: return "Nœud Laser Avancé";
                case ResourceType.LaserWrench:                return "Clé Laser";
                case ResourceType.BuildWrench:                return "Clé de Construction";
                case ResourceType.Building_ChickenIncubator:  return "Couveuse à Poules";
                case ResourceType.Building_ChickenBreeder:    return "Nid de Reproduction";
                default:                          return "Ressource";
            }
        }
    }
}
