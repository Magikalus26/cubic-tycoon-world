using System.Collections.Generic;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Universal building dismantle component automatically present on EVERY placed machine, chest,
    /// generator, Flux module, Upgrade Station, and AE2 device:
    /// - 3 HP with hit wobble, 0.08s bright flash (zero material leak via MPB), particles & hit SFX.
    /// - Auto-regenerates back to 3/3 HP after 3.0s without hits so accidental taps never break machines.
    /// - At 0 HP: cleanly unregisters from FactoryTickManager, LogisticsNetworkManager & AENetworkManager
    ///   BEFORE destruction (zero MissingReferenceException!), transfers ALL stored items, chickens &
    ///   AE2 disks (preserving UUID data!) to inventory (or drops magnetically if full), and returns the
    ///   exact building (including Chest Copper/Iron/Diamond tier!) into the player's inventory.
    /// </summary>
    public class DismantleableBuilding : MonoBehaviour
    {
        [Header("Dismantle Tuning")]
        public int maxHealth = 3;
        public int currentHealth = 3;
        public float regenDelay = 3.0f;
        [SerializeField] private float hitBounceDuration = 0.22f;
        [SerializeField] private float hitFlashDuration = 0.08f;

        public bool IsDismantled { get; private set; }

        private Vector3 _baseScale = Vector3.one;
        private Quaternion _baseRotation = Quaternion.identity;
        private float _bounceTimer;
        private float _flashTimer;
        private float _lastHitTime = -999f;
        private Vector3 _wobbleAxis = Vector3.right;
        private MaterialPropertyBlock _flashMpb;
        private Renderer[] _renderers;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public static DismantleableBuilding EnsureOn(GameObject go)
        {
            if (go == null) return null;
            var d = go.GetComponent<DismantleableBuilding>();
            if (d == null) d = go.AddComponent<DismantleableBuilding>();
            return d;
        }

        private void Awake()
        {
            _baseScale = transform.localScale;
            if (_baseScale.sqrMagnitude < 0.0001f) _baseScale = Vector3.one;
            _baseRotation = transform.localRotation;
            currentHealth = maxHealth;
            _flashMpb = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            // Automatically clear GPU-instanced grass & flowers beneath every placed chest/machine!
            DenseFoliageRenderer.RegisterBuildingFootprint(GetHashCode(), transform.position, 1.75f);
        }

        private void Start()
        {
            DenseFoliageRenderer.RegisterBuildingFootprint(GetHashCode(), transform.position, 1.75f);
        }

        private void OnDisable()
        {
            DenseFoliageRenderer.UnregisterBuildingFootprint(GetHashCode());
        }

        public ResourceType GetBuildingItemType()
        {
            if (GetComponent<StorageChest>() is StorageChest chest)
                return ResourceNode.GetBuildingItemType(BuildableKind.SmallChest, chest.CurrentTier);
            if (GetComponent<UpgradeStation>() != null)
                return ResourceType.Building_UpgradeStation;
            if (GetComponent<ElectricFurnace>() != null)
                return ResourceType.Building_ElectricFurnace;
            if (GetComponent<OreCrusher>() != null)
                return ResourceType.Building_OreCrusher;
            if (GetComponent<PowerGenerator>() is PowerGenerator pg)
            {
                switch (pg.generatorKind)
                {
                    case GeneratorKind.Solar:      return ResourceType.Building_SolarGenerator;
                    case GeneratorKind.Wind:       return ResourceType.Building_WindGenerator;
                    case GeneratorKind.WaterWheel: return ResourceType.Building_WaterWheel;
                    default:                       return ResourceType.Building_CoalGenerator;
                }
            }
            if (GetComponent<AutoSawmill>() != null)    return ResourceType.Building_AutoSawmill;
            if (GetComponent<RoostSingle>() != null)    return ResourceType.Building_RoostSingle;
            if (GetComponent<RoostBreeder>() != null)   return ResourceType.Building_RoostBreeder;
            if (GetComponent<RoostCollector>() != null) return ResourceType.Building_RoostCollector;
            if (GetComponent<AEController>() != null)     return ResourceType.Building_AEController;
            if (GetComponent<AEDriveBay>() != null)       return ResourceType.Building_AEDriveBay;
            if (GetComponent<AETerminal>() != null)       return ResourceType.Building_AETerminal;
            if (GetComponent<AEImportBus>() != null)      return ResourceType.Building_AEImportBus;
            if (GetComponent<AEExportBus>() != null)      return ResourceType.Building_AEExportBus;
            if (GetComponent<AEInterfaceCraft>() != null) return ResourceType.Building_AEInterfaceCraft;
            if (GetComponent<CoalFurnace>() != null)      return ResourceType.Building_CoalFurnace;
            if (GetComponent<WoodCutter>() != null)       return ResourceType.Building_WoodCutter;
            if (GetComponent<StoneCutter>() != null)      return ResourceType.Building_StoneCutter;
            if (GetComponent<LaserNode>() is LaserNode ln)
                return ln.isAdvancedNode ? ResourceType.Building_LaserAdvancedNode : ResourceType.Building_LaserNode;
            if (GetComponent<ChickenIncubator>() != null)    return ResourceType.Building_ChickenIncubator;
            if (GetComponent<ChickenBreederBlock>() != null) return ResourceType.Building_ChickenBreeder;
            if (GetComponent<StorageDrawer>() is StorageDrawer dr)
                return dr.isFramed ? ResourceType.Building_FramedDrawer : ResourceType.Building_WoodDrawer;
            if (GetComponent<CardAssembler>() != null)   return ResourceType.Building_CardAssembler;
            if (GetComponent<SmeltingFactory>() != null) return ResourceType.Building_SmeltingFactory;
            if (GetComponent<WaterPump>() != null)       return ResourceType.Building_WaterPump;

            return ResourceType.Building_Chest_Basic;
        }

        public string DisplayName => ResourceNode.GetMaterialDisplayName(GetBuildingItemType());

        public bool IsWoodMaterial
        {
            get
            {
                ResourceType t = GetBuildingItemType();
                return t == ResourceType.Building_Chest_Basic ||
                       t == ResourceType.Building_Chest_Copper ||
                       t == ResourceType.Building_Chest_Iron ||
                       t == ResourceType.Building_Chest_Diamond ||
                       t == ResourceType.Building_WaterWheel ||
                       t == ResourceType.Building_RoostSingle ||
                       t == ResourceType.Building_RoostBreeder ||
                       t == ResourceType.Building_ChickenIncubator ||
                       t == ResourceType.Building_ChickenBreeder ||
                       t == ResourceType.Building_WoodDrawer ||
                       t == ResourceType.Building_WoodCutter;
            }
        }

        public Color HitParticleColor
        {
            get
            {
                ResourceType t = GetBuildingItemType();
                switch (t)
                {
                    case ResourceType.Building_Chest_Basic:    return new Color(0.66f, 0.44f, 0.22f, 1f);
                    case ResourceType.Building_WoodDrawer:     return new Color(0.66f, 0.44f, 0.22f, 1f);
                    case ResourceType.Building_FramedDrawer:   return new Color(0.76f, 0.78f, 0.84f, 1f);
                    case ResourceType.Building_Chest_Copper:   return new Color(0.92f, 0.52f, 0.22f, 1f);
                    case ResourceType.Building_Chest_Iron:     return new Color(0.75f, 0.84f, 0.92f, 1f);
                    case ResourceType.Building_Chest_Diamond:  return new Color(0.25f, 0.94f, 1.00f, 1f);
                    case ResourceType.Building_AEController:
                    case ResourceType.Building_AEDriveBay:
                    case ResourceType.Building_AETerminal:     return new Color(0.28f, 0.90f, 1.00f, 1f);
                    case ResourceType.Building_AEImportBus:    return new Color(1.00f, 0.56f, 0.16f, 1f);
                    case ResourceType.Building_AEExportBus:    return new Color(0.26f, 0.68f, 1.00f, 1f);
                    case ResourceType.Building_AEInterfaceCraft: return new Color(0.22f, 0.92f, 0.52f, 1f);
                    default:                                   return new Color(0.68f, 0.74f, 0.82f, 1f);
                }
            }
        }

        private void Update()
        {
            if (IsDismantled) return;

            // Zero-overhead early out when fully healed & idle
            if (_bounceTimer <= 0f && _flashTimer <= 0f && currentHealth >= maxHealth)
                return;

            // 1. Hit wobble + vertical squash/rebound
            if (_bounceTimer > 0f)
            {
                _bounceTimer -= Time.deltaTime;
                float u = 1f - Mathf.Clamp01(_bounceTimer / hitBounceDuration);
                float damp = 1f - u;
                float osc = Mathf.Sin(u * Mathf.PI * 2.5f) * damp;
                float punch = Mathf.Sin(u * Mathf.PI) * damp;

                float tiltAngle = 5.5f * osc;
                transform.localRotation = Quaternion.AngleAxis(tiltAngle, _wobbleAxis) * _baseRotation;

                float squashY = 1f - 0.12f * punch;
                float stretchXZ = 1f + 0.08f * punch;
                transform.localScale = new Vector3(_baseScale.x * stretchXZ, _baseScale.y * squashY, _baseScale.z * stretchXZ);

                if (_bounceTimer <= 0f)
                {
                    transform.localRotation = _baseRotation;
                    transform.localScale = _baseScale;
                }
            }

            // 2. Brief white emissive flash (0.08s)
            if (_flashTimer > 0f)
            {
                _flashTimer -= Time.deltaTime;
                if (_flashTimer <= 0f) ClearHitFlash();
            }

            // 3. Auto-regenerate to 3/3 HP after 3.0s without hits
            if (currentHealth < maxHealth && Time.time - _lastHitTime >= regenDelay)
            {
                currentHealth = maxHealth;
            }
        }

        /// <summary>
        /// Applies 1 pickaxe/tool dismantle hit. Returns true when building breaks at 0 HP.
        /// </summary>
        public bool TakeDismantleHit(Vector3 hitPoint, Vector3 hitNormal, Vector3 strikeDir, PlayerMining miner)
        {
            if (IsDismantled) return false;

            if (_bounceTimer <= 0f)
            {
                _baseScale = transform.localScale;
                _baseRotation = transform.localRotation;
            }

            currentHealth = Mathf.Max(0, currentHealth - 1);
            _lastHitTime = Time.time;

            Vector3 flatDir = new Vector3(strikeDir.x, 0f, strikeDir.z);
            _wobbleAxis = flatDir.sqrMagnitude > 0.001f
                ? Vector3.Cross(Vector3.up, flatDir.normalized)
                : Vector3.right;
            _bounceTimer = hitBounceDuration;
            TriggerHitFlash();

            bool broken = currentHealth <= 0;
            if (miner != null)
            {
                miner.TriggerMachineHitFX(hitPoint, hitNormal, HitParticleColor, IsWoodMaterial, broken);
            }

            if (broken)
            {
                CompleteDismantle(miner);
            }

            return broken;
        }

        private void CompleteDismantle(PlayerMining miner)
        {
            if (IsDismantled) return;
            IsDismantled = true;
            ClearHitFlash();

            Vector3 origin = transform.position + Vector3.up * 0.55f;
            ResourceType buildingItem = GetBuildingItemType();
            string buildingName = ResourceNode.GetMaterialDisplayName(buildingItem);

            // 1. Immediately disable colliders & close any modal UI to avoid stale references
            foreach (var col in GetComponentsInChildren<Collider>(true))
                if (col != null) col.enabled = false;
            SkillTreeManager.CloseAllMenusExcept(null);

            // 2. Immediately unregister from FactoryTickManager & AENetworkManager BEFORE destruction!
            foreach (var tickable in GetComponents<IFactoryTickable>())
                FactoryTickManager.Unregister(tickable);

            var aeBay = GetComponent<AEDriveBay>();
            var aeCtrl = GetComponent<AEController>();
            var roostSingle = GetComponent<RoostSingle>();
            if (roostSingle != null) RoostSingle.ActiveRoosts.Remove(roostSingle);

            // 3. Always resolve both PlayerMining & InventorySystem so nothing can ever vanish on full inventory!
            if (miner == null) miner = FindAnyObjectByType<PlayerMining>();
            InventorySystem inv = (miner != null && miner.inventory != null)
                ? miner.inventory
                : FindAnyObjectByType<InventorySystem>();

            var extractedStacks = new List<InventorySystem.ResourceStack>(16);
            var extractedCells = new List<StorageCellData>(8);
            var storageChest = GetComponent<StorageChest>();
            var sealedDrawer = GetComponent<StorageDrawer>();
            var modularPiece = GetComponent<ModularBuildingPiece>();
            ExtractAllStoredContents(extractedStacks, extractedCells, aeBay);

            if (aeBay != null && AENetworkManager.Instance != null)
                AENetworkManager.Instance.UnregisterDriveBay(aeBay);
            if (aeCtrl != null && AENetworkManager.Instance != null)
                AENetworkManager.Instance.UnregisterController(aeCtrl);

            // 4. Deliver the building itself FIRST for StorageChest & regular buildings so the Chest
            //    ALWAYS lands in inventory when at least 1 slot is free (or drops visibly right in front of the player if full).
            //    StorageDrawer keeps its strict sealed Option-1 recovery (zero ground item dumps!).
            bool buildingDroppedOnGround = false;
            if (modularPiece != null)
            {
                var refund = ModularBuildingPiece.GetPieceCosts(modularPiece.pieceKind);
                for (int r = 0; r < refund.Count; r++)
                {
                    int fit = inv != null ? inv.TryAddResourcePartial(refund[r].resourceType, refund[r].amount) : 0;
                    int rem = refund[r].amount - fit;
                    if (rem > 0) SpawnFallbackOrMinerDrop(miner, inv, origin, refund[r].resourceType, rem, null, inFrontOfPlayer: true);
                }
                if (miner != null)
                    miner.ShowExternalToast($"{ModularBuildingPiece.GetDisplayName(modularPiece.pieceKind)} démonté (matériaux récupérés)", new Color(0.95f, 0.82f, 0.28f));
            }
            else if (sealedDrawer != null)
            {
                string sealedUuid = SealedDrawerRegistry.RegisterFromDrawer(sealedDrawer);
                sealedDrawer.RestoreState(false, ResourceType.Wood, 0, false, ResourceType.DrawerCardCopper, false, ResourceType.Stone, false, ResourceType.Stone);

                bool drawerAdded = !string.IsNullOrEmpty(sealedUuid)
                    ? (inv != null && inv.TryAddSealedItem(buildingItem, sealedUuid))
                    : (inv != null && inv.TryAddResourcePartial(buildingItem, 1) == 1);

                if (!drawerAdded)
                {
                    buildingDroppedOnGround = true;
                    // Only 1 single sealed Drawer pickup if inventory is completely full (NEVER drops 80..100,000 items!)
                    SpawnFallbackOrMinerDrop(miner, inv, origin, buildingItem, 1, sealedUuid, inFrontOfPlayer: true);
                }

                if (miner != null)
                {
                    string sealedLabel = !string.IsNullOrEmpty(sealedUuid)
                        ? SealedDrawerRegistry.FormatInventoryLabel(sealedUuid, sealedDrawer.isFramed)
                        : buildingName;
                    string suffix = buildingDroppedOnGround ? " (au sol)" : "";
                    miner.ShowExternalToast($"+1 {sealedLabel}{suffix}", new Color(0.42f, 1.0f, 0.72f, 1f));
                }
            }
            else
            {
                bool buildingAdded = inv != null && inv.TryAddResourcePartial(buildingItem, 1) == 1;
                if (!buildingAdded)
                {
                    buildingDroppedOnGround = true;
                    SpawnFallbackOrMinerDrop(miner, inv, origin, buildingItem, 1, null, inFrontOfPlayer: true);
                }

                // 5. Deliver ALL recovered disks & stored stacks with ZERO loss (exact partial fill + ground pickups for overflow!)
                int totalRecoveredToBag = 0;
                int totalDroppedToGround = 0;

                for (int i = 0; i < extractedCells.Count; i++)
                {
                    StorageCellData cell = extractedCells[i];
                    if (cell == null) continue;
                    bool added = inv != null && inv.TryAddDiskWithCell(cell);
                    if (added) totalRecoveredToBag++;
                    else
                    {
                        totalDroppedToGround++;
                        SpawnFallbackOrMinerDrop(miner, inv, origin, cell.GetDiskResourceType(), 1, cell.uuid, inFrontOfPlayer: false);
                    }
                }

                for (int i = 0; i < extractedStacks.Count; i++)
                {
                    var st = extractedStacks[i];
                    if (!st.hasItem || st.count <= 0) continue;

                    if (!string.IsNullOrEmpty(st.cellUuid) &&
                        ResourceNode.IsAEDisk(st.resourceType, out AECellCategory cat, out AECellTier tier))
                    {
                        var cell = AENetworkManager.EnsureInstance().GetOrCreateCell(st.cellUuid, cat, tier);
                        bool addedDisk = inv != null && inv.TryAddDiskWithCell(cell);
                        if (addedDisk) totalRecoveredToBag++;
                        else
                        {
                            totalDroppedToGround++;
                            SpawnFallbackOrMinerDrop(miner, inv, origin, st.resourceType, 1, cell.uuid, inFrontOfPlayer: false);
                        }
                        continue;
                    }

                    // Preserve sealed Drawers recovered from inside a dismantled StorageChest!
                    if (SealedDrawerRegistry.IsSealedDrawerUuid(st.cellUuid))
                    {
                        bool addedSealed = inv != null && inv.TryAddSealedItem(st.resourceType, st.cellUuid);
                        if (addedSealed) totalRecoveredToBag++;
                        else
                        {
                            totalDroppedToGround++;
                            SpawnFallbackOrMinerDrop(miner, inv, origin, st.resourceType, 1, st.cellUuid, inFrontOfPlayer: false);
                        }
                        continue;
                    }

                    int addedCount = inv != null ? inv.TryAddResourcePartial(st.resourceType, st.count) : 0;
                    totalRecoveredToBag += addedCount;
                    int remaining = st.count - addedCount;
                    if (remaining > 0)
                    {
                        totalDroppedToGround += remaining;
                        SpawnFallbackOrMinerDrop(miner, inv, origin, st.resourceType, remaining, null, inFrontOfPlayer: false);
                    }
                }

                if (miner != null)
                {
                    string extra = "";
                    if (totalRecoveredToBag > 0 && totalDroppedToGround > 0)
                        extra = $" (+{totalRecoveredToBag} sac, +{totalDroppedToGround} au sol)";
                    else if (totalRecoveredToBag > 0)
                        extra = $" (+{totalRecoveredToBag} items récupérés)";
                    else if (totalDroppedToGround > 0)
                        extra = $" (+{totalDroppedToGround} items au sol)";
                    if (buildingDroppedOnGround)
                        extra = " (au sol)" + extra;
                    miner.ShowExternalToast($"+1 {buildingName}{extra}", new Color(0.42f, 1.0f, 0.72f, 1f));
                }
            }

            // 6. Destroy cleanly, refresh nearby LaserNode host bindings & physics + immediate auto-save
            gameObject.SetActive(false);
            Physics.SyncTransforms();

            if (LaserLogisticsManager.Instance != null)
            {
                var allLaserNodes = LaserLogisticsManager.Instance.AllNodes;
                for (int i = 0; i < allLaserNodes.Count; i++)
                {
                    if (allLaserNodes[i] != null && (allLaserNodes[i].transform.position - origin).sqrMagnitude < 4.5f)
                        allLaserNodes[i].ResolveHostContainer();
                }
            }

            Destroy(gameObject);
            SaveSystem.SaveGame();
        }

        private static void SpawnFallbackOrMinerDrop(
            PlayerMining miner, InventorySystem inv, Vector3 origin,
            ResourceType type, int amount, string cellUuid, bool inFrontOfPlayer)
        {
            if (amount <= 0) return;
            if (miner != null)
            {
                miner.SpawnStackDropAt(origin, type, amount, cellUuid, inFrontOfPlayer);
                return;
            }

            // Ultra-safe emergency fallback even if PlayerMining were missing in a test scene
            var dropGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            dropGo.name = $"Drop_{type}";
            dropGo.transform.position = origin;
            dropGo.transform.localScale = Vector3.one * 0.36f;
            var col = dropGo.GetComponent<Collider>();
            if (col != null) Destroy(col);
            var drop = dropGo.AddComponent<ResourceDrop>();
            drop.resourceType = type;
            drop.amount = Mathf.Max(1, amount);
            drop.cellUuid = cellUuid ?? "";
            drop.Launch(origin, origin + new Vector3(Random.Range(-0.8f, 0.8f), 0f, Random.Range(-0.8f, 0.8f)), Terrain.activeTerrain, null, inv);
        }

        private void ExtractAllStoredContents(
            List<InventorySystem.ResourceStack> stacksOut,
            List<StorageCellData> cellsOut,
            AEDriveBay aeBay)
        {
            // StorageChest (all slots 0..MAX_CHEST_SLOTS-1, including AE2 disks & sealed Drawers with UUIDs!)
            if (GetComponent<StorageChest>() is StorageChest chest)
            {
                chest.ExtractAllSlotsAndClear(stacksOut);
            }

            // NOTE: StorageDrawer contents are NEVER dumped on the ground or emptied into inventory —
            // they remain sealed inside the single returned Drawer block via SealedDrawerRegistry!

            // AEDriveBay (unplug all 8 physical disks cleanly with ZERO data loss!)
            if (aeBay != null)
            {
                for (int i = 0; i < AEDriveBay.SLOT_COUNT; i++)
                {
                    var cell = aeBay.RemoveCell(i);
                    if (cell != null) cellsOut.Add(cell);
                }
            }

            // CoalFurnace (fuel + input + output)
            if (GetComponent<CoalFurnace>() is CoalFurnace cf)
            {
                if (cf.FuelCount > 0) stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = cf.FuelType, count = cf.FuelCount });
                if (cf.InputCount > 0) stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = cf.InputType, count = cf.InputCount });
                if (cf.OutputCount > 0) stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = cf.OutputType, count = cf.OutputCount });
            }

            // WoodCutter (input wood + primary output + sawdust)
            if (GetComponent<WoodCutter>() is WoodCutter wc)
            {
                if (wc.InputWoodCount > 0) stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.Wood, count = wc.InputWoodCount });
                if (wc.PrimaryOutputCount > 0) stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = wc.StoredPrimaryType, count = wc.PrimaryOutputCount });
                if (wc.SawdustOutputCount > 0) stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.Sawdust, count = wc.SawdustOutputCount });
            }

            // StoneCutter (input + output)
            if (GetComponent<StoneCutter>() is StoneCutter sc)
            {
                if (sc.InputCount > 0) stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = sc.InputType, count = sc.InputCount });
                if (sc.OutputCount > 0) stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = sc.OutputType, count = sc.OutputCount });
            }

            // ElectricFurnace
            if (GetComponent<ElectricFurnace>() is ElectricFurnace fur)
            {
                if (fur.InputCount > 0)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = fur.InputType, count = fur.InputCount });
                if (fur.SecondaryCoalCount > 0)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.Coal, count = fur.SecondaryCoalCount });
                if (fur.OutputCount > 0)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = fur.OutputType, count = fur.OutputCount });
            }

            // OreCrusher
            if (GetComponent<OreCrusher>() is OreCrusher cr)
            {
                if (cr.InputCount > 0)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = cr.InputType, count = cr.InputCount });
                if (cr.OutputCount > 0)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = cr.OutputType, count = cr.OutputCount });
            }

            // PowerGenerator (Coal fuel buffer)
            if (GetComponent<PowerGenerator>() is PowerGenerator pg && pg.CoalStored > 0)
            {
                stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.Coal, count = pg.CoalStored });
            }

            // AutoSawmill
            if (GetComponent<AutoSawmill>() is AutoSawmill saw && saw.WoodStored > 0)
            {
                stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.Wood, count = saw.WoodStored });
            }

            // RoostSingle (chicken + laid output)
            if (GetComponent<RoostSingle>() is RoostSingle rs)
            {
                if (rs.HasChicken)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = rs.ChickenType, count = 1 });
                if (rs.OutputCount > 0)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = rs.OutputResourceType, count = rs.OutputCount });
            }

            // ChickenBreederBlock (both parents + bred offspring)
            if (GetComponent<ChickenBreederBlock>() is ChickenBreederBlock cb)
            {
                if (cb.HasParentA)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = cb.ParentA, count = 1 });
                if (cb.HasParentB)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = cb.ParentB, count = 1 });
                if (cb.OffspringCount > 0)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = cb.OffspringType, count = cb.OffspringCount });
            }

            // RoostBreeder (parents + offspring)
            if (GetComponent<RoostBreeder>() is RoostBreeder rb)
            {
                if (rb.HasParentA)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = rb.ParentA, count = 1 });
                if (rb.HasParentB)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = rb.ParentB, count = 1 });
                if (rb.OffspringCount > 0)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = rb.OffspringType, count = rb.OffspringCount });
            }

            // RoostCollector (6 buffer slots)
            if (GetComponent<RoostCollector>() is RoostCollector rc)
            {
                for (int i = 0; i < RoostCollector.SLOT_COUNT; i++)
                {
                    var sl = rc.GetSlot(i);
                    if (sl.hasItem && sl.count > 0)
                        stacksOut.Add(sl);
                }
            }

            // CardAssembler (all 4 ingredient buffers + crafted cards output)
            if (GetComponent<CardAssembler>() is CardAssembler ca)
            {
                if (ca.CopperBuffer > 0)   stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.CopperIngot, count = ca.CopperBuffer });
                if (ca.IronBuffer > 0)     stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.IronIngot, count = ca.IronBuffer });
                if (ca.GlassBuffer > 0)    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.Glass, count = ca.GlassBuffer });
                if (ca.TungstenBuffer > 0) stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.TungstenIngot, count = ca.TungstenBuffer });
                if (ca.OutputCount > 0)    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = ca.OutputType, count = ca.OutputCount });
            }

            // SmeltingFactory (all equipped Slot & Speed upgrade cards + all 5 columns input/output!)
            if (GetComponent<SmeltingFactory>() is SmeltingFactory sf)
            {
                if (sf.EquippedSlotCards > 0)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.SlotUpgradeCard, count = sf.EquippedSlotCards });
                if (sf.EquippedSpeedCards > 0)
                    stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.SpeedUpgradeCard, count = sf.EquippedSpeedCards });
                for (int i = 0; i < SmeltingFactory.MAX_COLUMNS; i++)
                {
                    var col = sf.GetColumn(i);
                    if (col.inputCount > 0)
                        stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = col.inputType, count = col.inputCount });
                    if (col.outputCount > 0)
                        stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = col.outputType, count = col.outputCount });
                }
            }

            // WaterPump (stored WaterCells)
            if (GetComponent<WaterPump>() is WaterPump wp && wp.WaterCellCount > 0)
                stacksOut.Add(new InventorySystem.ResourceStack { hasItem = true, resourceType = ResourceType.WaterCell, count = wp.WaterCellCount });
        }

        private void TriggerHitFlash()
        {
            _flashTimer = hitFlashDuration;
            _renderers = GetComponentsInChildren<Renderer>(true);
            if (_renderers == null) return;
            _flashMpb.SetColor(EmissionColorId, new Color(0.88f, 0.88f, 0.88f, 1f));
            for (int i = 0; i < _renderers.Length; i++)
                if (_renderers[i] != null) _renderers[i].SetPropertyBlock(_flashMpb);
        }

        private void ClearHitFlash()
        {
            if (_renderers == null) return;
            for (int i = 0; i < _renderers.Length; i++)
                if (_renderers[i] != null) _renderers[i].SetPropertyBlock(null);
        }
    }
}
