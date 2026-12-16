using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Persistent snapshot of a dismantled ("sealed") Storage Drawer carried in Player Inventory or Chests
    /// via ResourceStack.cellUuid ("DRW_<guid>"). Preserves exact locked item, count up to 100 000,
    /// capacity upgrade card, and Framed_Drawer Front/Side cosmetic textures with ZERO ground item drops!
    /// </summary>
    [Serializable]
    public class SealedDrawerData
    {
        public string uuid;
        public bool isFramed;
        public bool hasLockedItem;
        public int lockedItemType;
        public int storedCount;
        public bool hasUpgradeCard;
        public int equippedCardType;
        public bool hasFrontTex;
        public int frontTexType;
        public bool hasSideTex;
        public int sideTexType;
    }

    public static class SealedDrawerRegistry
    {
        public const string UUID_PREFIX = "DRW_";
        private static readonly Dictionary<string, SealedDrawerData> _entries = new Dictionary<string, SealedDrawerData>();

        public static bool IsSealedDrawerUuid(string uuid)
        {
            return !string.IsNullOrEmpty(uuid) && uuid.StartsWith(UUID_PREFIX, StringComparison.Ordinal);
        }

        public static bool HasAnyStoredState(StorageDrawer d)
        {
            if (d == null) return false;
            return d.HasLockedItem || d.StoredCount > 0 || d.HasUpgradeCard ||
                   (d.isFramed && (d.HasFrontTexture || d.HasSideTexture));
        }

        public static string RegisterFromDrawer(StorageDrawer d)
        {
            if (!HasAnyStoredState(d)) return null;

            string uuid = UUID_PREFIX + Guid.NewGuid().ToString("N").Substring(0, 12);
            _entries[uuid] = new SealedDrawerData
            {
                uuid = uuid,
                isFramed = d.isFramed,
                hasLockedItem = d.HasLockedItem,
                lockedItemType = (int)d.LockedItemType,
                storedCount = d.StoredCount,
                hasUpgradeCard = d.HasUpgradeCard,
                equippedCardType = (int)d.EquippedCardType,
                hasFrontTex = d.isFramed && d.HasFrontTexture,
                frontTexType = (int)d.FrontTextureResource,
                hasSideTex = d.isFramed && d.HasSideTexture,
                sideTexType = (int)d.SideTextureResource
            };
            return uuid;
        }

        public static bool TryGet(string uuid, out SealedDrawerData data)
        {
            data = null;
            if (!IsSealedDrawerUuid(uuid)) return false;
            return _entries.TryGetValue(uuid, out data) && data != null;
        }

        public static bool Consume(string uuid, out SealedDrawerData data)
        {
            if (TryGet(uuid, out data))
            {
                _entries.Remove(uuid);
                return true;
            }
            return false;
        }

        public static List<SealedDrawerData> ExportAll()
        {
            var list = new List<SealedDrawerData>(_entries.Count);
            foreach (var kv in _entries)
                if (kv.Value != null) list.Add(kv.Value);
            return list;
        }

        public static void ImportAll(List<SealedDrawerData> list)
        {
            _entries.Clear();
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                var d = list[i];
                if (d != null && IsSealedDrawerUuid(d.uuid))
                    _entries[d.uuid] = d;
            }
        }

        public static void Clear() => _entries.Clear();

        /// <summary>
        /// Full human-readable inventory label, e.g. "Drawer [Lingot de Fer : 12 450]".
        /// </summary>
        public static string FormatInventoryLabel(string uuid, bool isFramedFallback = false)
        {
            if (!TryGet(uuid, out var d))
                return isFramedFallback ? "Drawer Encadré" : "Drawer en Bois";

            string baseName = d.isFramed ? "Drawer Encadré" : "Drawer";
            if (d.hasLockedItem)
            {
                string itemName = ResourceNode.GetMaterialDisplayName((ResourceType)d.lockedItemType);
                string countFormatted = d.storedCount >= 1000
                    ? d.storedCount.ToString("N0").Replace(",", " ").Replace("\u00A0", " ")
                    : d.storedCount.ToString();
                return $"{baseName} [{itemName} : {countFormatted}]";
            }
            if (d.hasUpgradeCard)
                return $"{baseName} [{ResourceNode.GetMaterialDisplayName((ResourceType)d.equippedCardType)}]";
            if (d.hasFrontTex || d.hasSideTex)
                return $"{baseName} [Personnalisé]";
            return baseName;
        }

        /// <summary>
        /// Compact count/status badge shown directly on the inventory slot widget (e.g. "12.5k" or "80").
        /// </summary>
        public static string FormatSlotBadge(string uuid)
        {
            if (!TryGet(uuid, out var d)) return null;
            if (d.hasLockedItem)
                return StorageDrawer.FormatCount(d.storedCount);
            if (d.hasUpgradeCard)
                return StorageDrawer.FormatCount(StorageDrawer.GetCapacityForCard(true, (ResourceType)d.equippedCardType));
            return "SCELLÉ";
        }
    }

    /// <summary>
    /// High-Capacity Single-Item Storage Drawer (Wood_Drawer & Framed_Drawer):
    /// - Holds 1 locked ResourceType with capacity 80 -> 1 000 (Copper) -> 10 000 (Iron) -> 100 000 (Diamond).
    /// - Full IItemContainer support for physical Laser_Node (INPUT fills up to MaxCapacity, OUTPUT extracts).
    /// - Lightweight WorldSpace 3D Front Display (item icon + formatted count, updated ONLY on change -> 0 per-frame GC).
    /// - Framed_Drawer supports independent dynamic cel-shaded 3D materials on Front_Face & Side_Faces
    ///   (including translucent reflective Glass, Stone, Sand, Gravel, Wood, Coal, Copper, Iron, Steel, Diamond)
    ///   directly from its HUD without any extra workbench!
    /// </summary>
    public class StorageDrawer : FactoryMachineBase, IItemContainer
    {
        public const int BASE_CAPACITY    = 80;
        public const int COPPER_CAPACITY  = 1000;
        public const int IRON_CAPACITY    = 10000;
        public const int DIAMOND_CAPACITY = 100000;

        [Header("Drawer Variant & Mesh Parts")]
        public bool isFramed = false;
        public MeshRenderer frontFaceRenderer;
        public MeshRenderer sideFacesRenderer;
        public Material defaultFrontMaterial;
        public Material defaultSideMaterial;

        public bool HasLockedItem { get; private set; }
        public ResourceType LockedItemType { get; private set; } = ResourceType.Wood;
        public int StoredCount { get; private set; }

        public bool HasUpgradeCard { get; private set; }
        public ResourceType EquippedCardType { get; private set; } = ResourceType.DrawerCardCopper;

        public bool HasFrontTexture { get; private set; }
        public ResourceType FrontTextureResource { get; private set; } = ResourceType.Stone;
        public bool HasSideTexture { get; private set; }
        public ResourceType SideTextureResource { get; private set; } = ResourceType.Stone;

        public int MaxCapacity => GetCapacityForCard(HasUpgradeCard, EquippedCardType);
        public float FillNormalized => MaxCapacity > 0 ? Mathf.Clamp01((float)StoredCount / MaxCapacity) : 0f;

        public event Action OnDrawerChanged;

        // Lightweight WorldSpace 3D Front Display widgets (updated strictly on state changes!)
        private Canvas _frontCanvas;
        private Image _frontIconImg;
        private Text _frontCountText;
        private Image _frontTierBar;
        private Text _frontEmptyHint;

        // Shared static cel-shaded cosmetic material cache (ZERO per-drawer material leak!)
        private static readonly Dictionary<ResourceType, Material> _cosmeticMatCache = new Dictionary<ResourceType, Material>();

        protected override void Awake()
        {
            base.Awake();
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.50f, 0f);
            col.size = new Vector3(1.02f, 1.02f, 1.02f);
            gameObject.layer = 0;

            DismantleableBuilding.EnsureOn(gameObject);
            ResolveMeshRenderers();
            EnsureFrontDisplay();
            ApplyCosmeticMaterials();
            RefreshFrontDisplay();
        }

        private void ResolveMeshRenderers()
        {
            if (frontFaceRenderer == null || sideFacesRenderer == null)
            {
                foreach (var mr in GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr == null) continue;
                    string n = mr.gameObject.name;
                    if (frontFaceRenderer == null && (n.Contains("Front_Face") || n.Contains("FrontPanel")))
                        frontFaceRenderer = mr;
                    else if (sideFacesRenderer == null && n.Contains("Side_Faces"))
                        sideFacesRenderer = mr;
                }
            }

            if (frontFaceRenderer != null && defaultFrontMaterial == null)
                defaultFrontMaterial = frontFaceRenderer.sharedMaterial;
            if (sideFacesRenderer != null && defaultSideMaterial == null)
                defaultSideMaterial = sideFacesRenderer.sharedMaterial;
        }

        public override string GetMachineDisplayName() => isFramed ? "Drawer Encadré" : "Drawer en Bois";

        public override void OnFactoryTick(float tickDelta) { }

        public string GetInteractionPrompt()
        {
            string title = GetMachineDisplayName();
            if (!HasLockedItem)
                return $"{title} (Vide • 0 / {FormatCount(MaxCapacity)}) [E / F]";
            return $"{title} ({ResourceNode.GetMaterialDisplayName(LockedItemType)} : {FormatCount(StoredCount)} / {FormatCount(MaxCapacity)}) [E / F]";
        }

        public static bool IsDrawerUpgradeCard(ResourceType type)
        {
            return type == ResourceType.DrawerCardCopper ||
                   type == ResourceType.DrawerCardIron ||
                   type == ResourceType.DrawerCardDiamond;
        }

        public static int GetCapacityForCard(bool hasCard, ResourceType cardType)
        {
            if (!hasCard) return BASE_CAPACITY;
            switch (cardType)
            {
                case ResourceType.DrawerCardCopper:  return COPPER_CAPACITY;
                case ResourceType.DrawerCardIron:    return IRON_CAPACITY;
                case ResourceType.DrawerCardDiamond: return DIAMOND_CAPACITY;
                default:                             return BASE_CAPACITY;
            }
        }

        public static string GetTierDisplayLabel(bool hasCard, ResourceType cardType)
        {
            if (!hasCard) return $"Base ({FormatCount(BASE_CAPACITY)})";
            switch (cardType)
            {
                case ResourceType.DrawerCardCopper:  return $"Cuivre ({FormatCount(COPPER_CAPACITY)})";
                case ResourceType.DrawerCardIron:    return $"Fer ({FormatCount(IRON_CAPACITY)})";
                case ResourceType.DrawerCardDiamond: return $"Diamant ({FormatCount(DIAMOND_CAPACITY)})";
                default:                             return $"Base ({FormatCount(BASE_CAPACITY)})";
            }
        }

        public static bool CanStoreResource(ResourceType type)
        {
            // Prevent storing AE2 UUID disks (which carry per-disk metadata) or Drawer capacity cards so zero data is ever lost
            if (ResourceNode.IsAEDisk(type, out _, out _)) return false;
            if (type == ResourceType.LaserWrench) return false;
            return true;
        }

        public static bool IsValidCosmeticMaterial(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Wood:
                case ResourceType.WoodPlank:
                case ResourceType.ReinforcedBeam:
                case ResourceType.Stone:
                case ResourceType.StoneBrick:
                case ResourceType.Gravel:
                case ResourceType.Sand:
                case ResourceType.Glass:
                case ResourceType.Coal:
                case ResourceType.Charcoal:
                case ResourceType.RawCopper:
                case ResourceType.Copper:
                case ResourceType.CopperIngot:
                case ResourceType.RawIron:
                case ResourceType.Iron:
                case ResourceType.IronIngot:
                case ResourceType.SteelIngot:
                case ResourceType.SteelPlate:
                case ResourceType.Diamond:
                case ResourceType.RawTungsten:
                case ResourceType.TungstenIngot:
                    return true;
                default:
                    return false;
            }
        }

        public static string FormatCount(int value)
        {
            if (value >= 100000) return $"{value / 1000}k";
            if (value >= 10000)  return $"{value / 1000f:0.#}k";
            if (value >= 1000)   return value.ToString("N0").Replace(",", " ").Replace("\u00A0", " ");
            return value.ToString();
        }

        // =========================================================================
        // SINGLE-ITEM MASSIVE STORAGE OPERATIONS
        // =========================================================================
        public bool TryDeposit(ResourceType type, int amount, out int accepted)
        {
            accepted = 0;
            if (amount <= 0 || !CanStoreResource(type)) return false;

            if (!HasLockedItem)
            {
                HasLockedItem = true;
                LockedItemType = type;
            }
            else if (LockedItemType != type)
            {
                return false;
            }

            int room = Mathf.Max(0, MaxCapacity - StoredCount);
            if (room <= 0) return false;

            accepted = Mathf.Min(amount, room);
            StoredCount += accepted;
            RefreshFrontDisplay();
            OnDrawerChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return accepted > 0;
        }

        public bool TryWithdraw(int maxAmount, out ResourceType type, out int withdrawn)
        {
            type = LockedItemType;
            withdrawn = 0;
            if (!HasLockedItem || StoredCount <= 0 || maxAmount <= 0) return false;

            withdrawn = Mathf.Min(maxAmount, StoredCount);
            StoredCount -= withdrawn;
            RefreshFrontDisplay();
            OnDrawerChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return withdrawn > 0;
        }

        /// <summary>
        /// Direct short-tap deposit: locks Drawer onto held item if empty, and deposits exactly 1 item from the player's held Hotbar slot.
        /// </summary>
        public bool DepositOneFromSelectedSlot(InventorySystem inv, out ResourceType depositedType, out string feedbackMsg, out bool isError)
        {
            depositedType = ResourceType.Wood;
            feedbackMsg = null;
            isError = false;

            if (inv == null || inv.IsPickaxeEquipped || !inv.TryGetHeldItem(out ResourceType heldType))
                return false;

            string heldUuid = inv.GetSelectedSlotCellUuid();
            if (!string.IsNullOrEmpty(heldUuid) || !CanStoreResource(heldType))
            {
                isError = true;
                feedbackMsg = "Cet objet ne peut pas être stocké dans un Drawer !";
                return false;
            }

            if (HasLockedItem && LockedItemType != heldType)
            {
                isError = true;
                feedbackMsg = $"Verrouillé sur : {ResourceNode.GetMaterialDisplayName(LockedItemType)}";
                return false;
            }

            int remainingSpace = Mathf.Max(0, MaxCapacity - StoredCount);
            if (remainingSpace <= 0)
            {
                isError = true;
                feedbackMsg = "Drawer plein !";
                return false;
            }

            if (!inv.ConsumeOneFromSelectedSlot(out _))
                return false;

            if (!HasLockedItem)
            {
                HasLockedItem = true;
                LockedItemType = heldType;
            }
            StoredCount += 1;
            depositedType = heldType;

            RefreshFrontDisplay();
            OnDrawerChanged?.Invoke();
            SaveSystem.RequestImmediateSave();

            feedbackMsg = $"+1 {ResourceNode.GetMaterialDisplayName(heldType)} déposé ({FormatCount(StoredCount)}/{FormatCount(MaxCapacity)})";
            return true;
        }

        /// <summary>
        /// Direct long-press (> 0.35s) GLOBAL INVENTORY VACUUM:
        /// Scans 100% of ALL unlocked slots across the entire player inventory (Hotbar + full Backpack)
        /// and transfers EVERY matching stack of targetItemType directly into this Drawer until either
        /// every matching slot is emptied OR MaxCapacity (80 / 1k / 10k / 100k) is reached.
        /// </summary>
        public int DepositAllFromEntireInventory(InventorySystem inv, ResourceType targetItemType, out string feedbackMsg, out bool isError)
        {
            feedbackMsg = null;
            isError = false;

            if (inv == null || !CanStoreResource(targetItemType))
            {
                isError = true;
                feedbackMsg = "Cet objet ne peut pas être stocké dans un Drawer !";
                return 0;
            }

            if (HasLockedItem && LockedItemType != targetItemType)
            {
                isError = true;
                feedbackMsg = $"Verrouillé sur : {ResourceNode.GetMaterialDisplayName(LockedItemType)}";
                return 0;
            }

            int espaceRestant = Mathf.Max(0, MaxCapacity - StoredCount);
            if (espaceRestant <= 0)
            {
                isError = true;
                feedbackMsg = "Drawer plein !";
                return 0;
            }

            int totalTransferred = 0;
            int totalSlots = inv.ResourceSlotCapacity;

            for (int i = 0; i < totalSlots && espaceRestant > 0; i++)
            {
                var st = inv.GetResourceSlot(i);
                if (!st.hasItem || st.count <= 0) continue;
                if (st.resourceType != targetItemType) continue;
                if (!string.IsNullOrEmpty(st.cellUuid)) continue; // Never vacuum unique UUID disks/sealed drawers

                int aTransferer = Mathf.Min(st.count, espaceRestant);
                if (aTransferer <= 0) continue;

                if (!HasLockedItem)
                {
                    HasLockedItem = true;
                    LockedItemType = targetItemType;
                }

                StoredCount += aTransferer;
                espaceRestant -= aTransferer;
                totalTransferred += aTransferer;

                int leftInSlot = st.count - aTransferer;
                inv.SetResourceSlotRaw(i, leftInSlot > 0 ? st.resourceType : ResourceType.Wood, leftInSlot, null);
            }

            if (totalTransferred > 0)
            {
                inv.RefreshAllUI();
                RefreshFrontDisplay();
                OnDrawerChanged?.Invoke();
                SaveSystem.RequestImmediateSave();

                string itemLabel = ResourceNode.GetMaterialDisplayName(targetItemType);
                string fullSuffix = espaceRestant <= 0 ? " (Drawer plein)" : "";
                feedbackMsg = $"+{totalTransferred} {itemLabel} déposé{fullSuffix}";
            }
            else
            {
                isError = true;
                feedbackMsg = $"Aucun {ResourceNode.GetMaterialDisplayName(targetItemType)} à déposer";
            }

            return totalTransferred;
        }

        /// <summary>
        /// Direct quick withdrawal without opening any menu (1 item on short tap, 1 full stack on hold).
        /// Atomic zero-loss: only removes from Drawer the exact count that fits into Player Inventory.
        /// </summary>
        public int WithdrawDirectToInventory(InventorySystem inv, int requestedAmount, out ResourceType withdrawnType, out string feedbackMsg, out bool isError)
        {
            withdrawnType = LockedItemType;
            feedbackMsg = null;
            isError = false;

            if (inv == null || !HasLockedItem || StoredCount <= 0 || requestedAmount <= 0)
            {
                isError = true;
                feedbackMsg = "Drawer vide !";
                return 0;
            }

            int want = Mathf.Min(requestedAmount, StoredCount);
            int added = inv.TryAddResourcePartial(LockedItemType, want);
            if (added <= 0)
            {
                isError = true;
                feedbackMsg = "Inventaire plein !";
                return 0;
            }

            StoredCount -= added;
            withdrawnType = LockedItemType;

            RefreshFrontDisplay();
            OnDrawerChanged?.Invoke();
            SaveSystem.RequestImmediateSave();

            feedbackMsg = $"-{added} {ResourceNode.GetMaterialDisplayName(withdrawnType)} retiré ({FormatCount(StoredCount)}/{FormatCount(MaxCapacity)})";
            return added;
        }

        public bool CanResetFilter => HasLockedItem && StoredCount <= 0;

        public bool TryResetFilter()
        {
            if (!CanResetFilter) return false;
            HasLockedItem = false;
            StoredCount = 0;
            RefreshFrontDisplay();
            OnDrawerChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        // IItemContainer — 100% compatible with physical Laser_Node (INPUT / OUTPUT, atomic zero-loss up to MaxCapacity)
        public bool TryInsertItem(ResourceType type, int amount)
        {
            if (amount <= 0) return false;
            if (HasLockedItem && LockedItemType != type) return false;
            if (StoredCount + amount > MaxCapacity) return false;
            return TryDeposit(type, amount, out int accepted) && accepted == amount;
        }

        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            return TryWithdraw(maxAmount, out type, out extracted);
        }

        // =========================================================================
        // CAPACITY UPGRADE CARD (80 -> 1 000 -> 10 000 -> 100 000) + ANTI-LOSS GUARD
        // =========================================================================
        public bool TryEquipUpgradeCard(ResourceType newCard, out bool hadPrevious, out ResourceType previousCard, out string errorMsg)
        {
            hadPrevious = HasUpgradeCard;
            previousCard = EquippedCardType;
            errorMsg = null;

            if (!IsDrawerUpgradeCard(newCard))
            {
                errorMsg = "Insérez une Carte Stockage (Cuivre, Fer ou Diamant).";
                return false;
            }

            if (HasUpgradeCard && EquippedCardType == newCard)
            {
                errorMsg = "Cette carte est déjà équipée !";
                return false;
            }

            int newCap = GetCapacityForCard(true, newCard);
            if (StoredCount > newCap)
            {
                errorMsg = "Videz d'abord le surplus avant de retirer cette carte";
                return false;
            }

            HasUpgradeCard = true;
            EquippedCardType = newCard;
            RefreshFrontDisplay();
            OnDrawerChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public bool TryRemoveUpgradeCard(out ResourceType removedCard, out string errorMsg)
        {
            removedCard = EquippedCardType;
            errorMsg = null;
            if (!HasUpgradeCard) return false;

            if (StoredCount > BASE_CAPACITY)
            {
                errorMsg = "Videz d'abord le surplus avant de retirer cette carte";
                return false;
            }

            HasUpgradeCard = false;
            RefreshFrontDisplay();
            OnDrawerChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        // =========================================================================
        // FRAMED DRAWER COSMETIC APPEARANCE (FRONT_FACE & SIDE_FACES)
        // =========================================================================
        public bool TrySetFrontTexture(ResourceType matType, out bool hadPrev, out ResourceType prevType)
        {
            hadPrev = HasFrontTexture;
            prevType = FrontTextureResource;
            if (!isFramed || !IsValidCosmeticMaterial(matType)) return false;

            HasFrontTexture = true;
            FrontTextureResource = matType;
            ApplyCosmeticMaterials();
            OnDrawerChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public bool TryClearFrontTexture(out ResourceType removedType)
        {
            removedType = FrontTextureResource;
            if (!isFramed || !HasFrontTexture) return false;

            HasFrontTexture = false;
            ApplyCosmeticMaterials();
            OnDrawerChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public bool TrySetSideTexture(ResourceType matType, out bool hadPrev, out ResourceType prevType)
        {
            hadPrev = HasSideTexture;
            prevType = SideTextureResource;
            if (!isFramed || !IsValidCosmeticMaterial(matType)) return false;

            HasSideTexture = true;
            SideTextureResource = matType;
            ApplyCosmeticMaterials();
            OnDrawerChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public bool TryClearSideTexture(out ResourceType removedType)
        {
            removedType = SideTextureResource;
            if (!isFramed || !HasSideTexture) return false;

            HasSideTexture = false;
            ApplyCosmeticMaterials();
            OnDrawerChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public void ApplyCosmeticMaterials()
        {
            if (!isFramed) return;
            ResolveMeshRenderers();

            Shader refShader = defaultFrontMaterial != null ? defaultFrontMaterial.shader : null;
            if (frontFaceRenderer != null)
            {
                frontFaceRenderer.sharedMaterial = HasFrontTexture
                    ? GetOrCreateCosmeticMaterial(FrontTextureResource, refShader)
                    : defaultFrontMaterial;
            }

            if (sideFacesRenderer != null)
            {
                sideFacesRenderer.sharedMaterial = HasSideTexture
                    ? GetOrCreateCosmeticMaterial(SideTextureResource, refShader)
                    : defaultSideMaterial;
            }
        }

        // =========================================================================
        // SAVE / RESTORE STATE
        // =========================================================================
        public void RestoreState(
            bool hasLocked, ResourceType lockedType, int storedCount,
            bool hasCard, ResourceType cardType,
            bool hasFrontTex, ResourceType frontTexType,
            bool hasSideTex, ResourceType sideTexType)
        {
            HasUpgradeCard = hasCard && IsDrawerUpgradeCard(cardType);
            EquippedCardType = HasUpgradeCard ? cardType : ResourceType.DrawerCardCopper;

            HasLockedItem = hasLocked && CanStoreResource(lockedType);
            LockedItemType = HasLockedItem ? lockedType : ResourceType.Wood;
            StoredCount = HasLockedItem ? Mathf.Clamp(storedCount, 0, MaxCapacity) : 0;

            HasFrontTexture = isFramed && hasFrontTex && IsValidCosmeticMaterial(frontTexType);
            FrontTextureResource = HasFrontTexture ? frontTexType : ResourceType.Stone;

            HasSideTexture = isFramed && hasSideTex && IsValidCosmeticMaterial(sideTexType);
            SideTextureResource = HasSideTexture ? sideTexType : ResourceType.Stone;

            ApplyCosmeticMaterials();
            RefreshFrontDisplay();
            OnDrawerChanged?.Invoke();
        }

        public void RestoreFromSealedData(SealedDrawerData sd)
        {
            if (sd == null) return;
            RestoreState(
                sd.hasLockedItem, (ResourceType)sd.lockedItemType, sd.storedCount,
                sd.hasUpgradeCard, (ResourceType)sd.equippedCardType,
                sd.hasFrontTex, (ResourceType)sd.frontTexType,
                sd.hasSideTex, (ResourceType)sd.sideTexType);
        }

        // =========================================================================
        // LIGHTWEIGHT 3D FRONT DISPLAY (WORLD-SPACE CANVAS, ZERO PER-FRAME COST)
        // =========================================================================
        private void EnsureFrontDisplay()
        {
            if (_frontCanvas != null) return;

            Transform existing = transform.Find("DrawerFrontDisplay");
            if (existing != null) Destroy(existing.gameObject);

            // Front face in Unity after Blender -Y -> Unity +Z export sits around Z = +0.455..+0.465.
            // Place display flush at Z = +0.470 facing +Z (rotation Y = 180 so UI faces outward along +Z).
            float frontZ = 0.472f;
            if (frontFaceRenderer != null)
            {
                var mf = frontFaceRenderer.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    Bounds b = mf.sharedMesh.bounds;
                    Vector3 localMax = frontFaceRenderer.transform.localPosition + b.max;
                    if (localMax.z > 0.25f) frontZ = localMax.z + 0.014f;
                }
            }

            var canvasGo = new GameObject("DrawerFrontDisplay", typeof(RectTransform), typeof(Canvas));
            canvasGo.transform.SetParent(transform, false);
            canvasGo.transform.localPosition = new Vector3(0f, 0.56f, frontZ);
            canvasGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            canvasGo.transform.localScale = Vector3.one * 0.0036f;

            _frontCanvas = canvasGo.GetComponent<Canvas>();
            _frontCanvas.renderMode = RenderMode.WorldSpace;

            var cRt = canvasGo.GetComponent<RectTransform>();
            cRt.sizeDelta = new Vector2(200f, 180f);

            // Subtle dark translucent badge behind icon & count so text is crisp even on bright Glass/Sand!
            var bgGo = new GameObject("BadgeBg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(canvasGo.transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = new Vector2(10f, 10f);
            bgRt.offsetMax = new Vector2(-10f, -10f);
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.color = new Color(0.06f, 0.09f, 0.14f, 0.46f);
            bgImg.raycastTarget = false;

            // Item Sprite Icon
            var icoGo = new GameObject("ItemIcon", typeof(RectTransform), typeof(Image));
            icoGo.transform.SetParent(canvasGo.transform, false);
            var icoRt = icoGo.GetComponent<RectTransform>();
            icoRt.anchorMin = new Vector2(0.5f, 0.58f);
            icoRt.anchorMax = new Vector2(0.5f, 0.58f);
            icoRt.sizeDelta = new Vector2(96f, 96f);
            _frontIconImg = icoGo.GetComponent<Image>();
            _frontIconImg.preserveAspect = true;
            _frontIconImg.raycastTarget = false;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            // Empty placeholder text
            var emptyGo = new GameObject("EmptyHint", typeof(RectTransform), typeof(Text));
            emptyGo.transform.SetParent(canvasGo.transform, false);
            var eRt = emptyGo.GetComponent<RectTransform>();
            eRt.anchorMin = new Vector2(0.08f, 0.40f);
            eRt.anchorMax = new Vector2(0.92f, 0.78f);
            eRt.offsetMin = Vector2.zero;
            eRt.offsetMax = Vector2.zero;
            _frontEmptyHint = emptyGo.GetComponent<Text>();
            _frontEmptyHint.font = font;
            _frontEmptyHint.text = "VIDE";
            _frontEmptyHint.fontSize = 30;
            _frontEmptyHint.fontStyle = FontStyle.Bold;
            _frontEmptyHint.alignment = TextAnchor.MiddleCenter;
            _frontEmptyHint.color = new Color(0.88f, 0.92f, 0.96f, 0.78f);
            _frontEmptyHint.raycastTarget = false;
            var eOut = emptyGo.AddComponent<Outline>();
            eOut.effectColor = new Color(0f, 0f, 0f, 0.85f);
            eOut.effectDistance = new Vector2(2f, -2f);

            // Count label (e.g. "420 / 1 000" or "12.5k / 100k")
            var cntGo = new GameObject("CountLabel", typeof(RectTransform), typeof(Text));
            cntGo.transform.SetParent(canvasGo.transform, false);
            var cntRt = cntGo.GetComponent<RectTransform>();
            cntRt.anchorMin = new Vector2(0.04f, 0.08f);
            cntRt.anchorMax = new Vector2(0.96f, 0.34f);
            cntRt.offsetMin = Vector2.zero;
            cntRt.offsetMax = Vector2.zero;
            _frontCountText = cntGo.GetComponent<Text>();
            _frontCountText.font = font;
            _frontCountText.fontSize = 26;
            _frontCountText.fontStyle = FontStyle.Bold;
            _frontCountText.alignment = TextAnchor.MiddleCenter;
            _frontCountText.resizeTextForBestFit = true;
            _frontCountText.resizeTextMinSize = 16;
            _frontCountText.resizeTextMaxSize = 28;
            _frontCountText.color = Color.white;
            _frontCountText.raycastTarget = false;
            var cntOut = cntGo.AddComponent<Outline>();
            cntOut.effectColor = new Color(0f, 0f, 0f, 0.95f);
            cntOut.effectDistance = new Vector2(2f, -2f);

            // Tier indicator bar along bottom edge
            var tierGo = new GameObject("TierBar", typeof(RectTransform), typeof(Image));
            tierGo.transform.SetParent(canvasGo.transform, false);
            var tRt = tierGo.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0.14f, 0.02f);
            tRt.anchorMax = new Vector2(0.86f, 0.07f);
            tRt.offsetMin = Vector2.zero;
            tRt.offsetMax = Vector2.zero;
            _frontTierBar = tierGo.GetComponent<Image>();
            _frontTierBar.raycastTarget = false;
        }

        public void RefreshFrontDisplay()
        {
            if (_frontCanvas == null) EnsureFrontDisplay();
            if (_frontCountText == null) return;

            if (HasLockedItem)
            {
                Sprite sp = null;
                var inv = FindAnyObjectByType<InventorySystem>();
                if (inv != null) sp = inv.GetIcon(LockedItemType);
                else
                {
                    var db = ResourceIconDatabase.FindOrGet();
                    if (db != null) sp = db.GetSprite(LockedItemType);
                }

                if (_frontIconImg != null)
                {
                    _frontIconImg.sprite = sp;
                    _frontIconImg.enabled = sp != null;
                    _frontIconImg.color = StoredCount > 0 ? Color.white : new Color(1f, 1f, 1f, 0.45f);
                }
                if (_frontEmptyHint != null)
                    _frontEmptyHint.enabled = sp == null;

                _frontCountText.text = $"{FormatCount(StoredCount)} / {FormatCount(MaxCapacity)}";
                _frontCountText.color = StoredCount >= MaxCapacity
                    ? new Color(1.0f, 0.84f, 0.28f)
                    : Color.white;
            }
            else
            {
                if (_frontIconImg != null) _frontIconImg.enabled = false;
                if (_frontEmptyHint != null)
                {
                    _frontEmptyHint.enabled = true;
                    _frontEmptyHint.text = "VIDE";
                }
                _frontCountText.text = $"0 / {FormatCount(MaxCapacity)}";
                _frontCountText.color = new Color(0.82f, 0.88f, 0.94f);
            }

            if (_frontTierBar != null)
            {
                if (!HasUpgradeCard)
                    _frontTierBar.color = new Color(0.55f, 0.44f, 0.30f, 0.70f);
                else if (EquippedCardType == ResourceType.DrawerCardCopper)
                    _frontTierBar.color = new Color(0.96f, 0.54f, 0.20f, 0.96f);
                else if (EquippedCardType == ResourceType.DrawerCardIron)
                    _frontTierBar.color = new Color(0.84f, 0.90f, 0.98f, 0.96f);
                else
                    _frontTierBar.color = new Color(0.18f, 0.94f, 1.00f, 0.98f);
            }
        }

        // =========================================================================
        // DYNAMIC CEL-SHADED COSMETIC MATERIAL GENERATOR (60 FPS CACHED!)
        // =========================================================================
        public static Material GetOrCreateCosmeticMaterial(ResourceType type, Shader celShader)
        {
            if (_cosmeticMatCache.TryGetValue(type, out Material cached) && cached != null)
                return cached;

            Material mat;

            // Special Translucent Reflective Glass material for Verre!
            if (type == ResourceType.Glass)
            {
                Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit") ?? Shader.Find("Sprites/Default");
                mat = new Material(litShader) { name = "M_DrawerCosmetic_Glass" };
                // Configure URP Transparent surface cleanly
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
                mat.SetColor("_BaseColor", new Color(0.72f, 0.95f, 1.00f, 0.48f));
                mat.SetFloat("_Smoothness", 0.92f);
                mat.SetFloat("_Metallic", 0.08f);
                mat.SetTexture("_BaseMap", BuildProceduralMaterialTexture(type));
                _cosmeticMatCache[type] = mat;
                return mat;
            }

            if (celShader == null)
                celShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default");

            mat = new Material(celShader) { name = $"M_DrawerCosmetic_{type}" };

            Color baseCol, shadowCol;
            float spec = 0.22f, detail = 0.12f;
            GetMaterialPalette(type, out baseCol, out shadowCol, out spec, out detail);

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseCol);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseCol);
            if (mat.HasProperty("_ShadowColor")) mat.SetColor("_ShadowColor", shadowCol);
            if (mat.HasProperty("_HighlightColor")) mat.SetColor("_HighlightColor", new Color(1.14f, 1.12f, 1.05f, 1f));
            if (mat.HasProperty("_MidtoneColor")) mat.SetColor("_MidtoneColor", new Color(0.95f, 0.95f, 0.95f, 1f));
            if (mat.HasProperty("_OutlineColor")) mat.SetColor("_OutlineColor", new Color(0.10f, 0.10f, 0.12f, 1f));
            if (mat.HasProperty("_OutlineWidth")) mat.SetFloat("_OutlineWidth", 0.006f);
            if (mat.HasProperty("_BandHigh")) mat.SetFloat("_BandHigh", 0.36f);
            if (mat.HasProperty("_BandLow")) mat.SetFloat("_BandLow", 0.04f);
            if (mat.HasProperty("_BandSmooth")) mat.SetFloat("_BandSmooth", 0.02f);
            if (mat.HasProperty("_SpecularStrength")) mat.SetFloat("_SpecularStrength", spec);
            if (mat.HasProperty("_SpecularThreshold")) mat.SetFloat("_SpecularThreshold", 0.84f);
            if (mat.HasProperty("_DetailScale")) mat.SetFloat("_DetailScale", 6.0f);
            if (mat.HasProperty("_DetailStrength")) mat.SetFloat("_DetailStrength", detail);
            if (mat.HasProperty("_RimColor")) mat.SetColor("_RimColor", new Color(1f, 0.98f, 0.90f, 0.42f));
            if (mat.HasProperty("_EmissionColor") && type == ResourceType.Diamond)
                mat.SetColor("_EmissionColor", new Color(0.08f, 0.42f, 0.52f, 1f));

            Texture2D tex = BuildProceduralMaterialTexture(type);
            if (tex != null && mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", tex);

            _cosmeticMatCache[type] = mat;
            return mat;
        }

        private static void GetMaterialPalette(ResourceType type, out Color baseCol, out Color shadowCol, out float spec, out float detail)
        {
            spec = 0.22f; detail = 0.12f;
            switch (type)
            {
                case ResourceType.Wood:
                case ResourceType.WoodPlank:
                case ResourceType.ReinforcedBeam:
                    baseCol = new Color(0.70f, 0.47f, 0.24f); shadowCol = new Color(0.42f, 0.26f, 0.12f); spec = 0.12f; detail = 0.10f; break;
                case ResourceType.Stone:
                case ResourceType.StoneBrick:
                    baseCol = new Color(0.62f, 0.65f, 0.70f); shadowCol = new Color(0.38f, 0.40f, 0.46f); spec = 0.18f; detail = 0.14f; break;
                case ResourceType.Gravel:
                    baseCol = new Color(0.56f, 0.53f, 0.49f); shadowCol = new Color(0.35f, 0.33f, 0.31f); spec = 0.14f; detail = 0.18f; break;
                case ResourceType.Sand:
                    baseCol = new Color(0.95f, 0.80f, 0.44f); shadowCol = new Color(0.68f, 0.52f, 0.24f); spec = 0.26f; detail = 0.15f; break;
                case ResourceType.Coal:
                case ResourceType.Charcoal:
                    baseCol = new Color(0.24f, 0.25f, 0.28f); shadowCol = new Color(0.12f, 0.12f, 0.15f); spec = 0.34f; detail = 0.14f; break;
                case ResourceType.RawCopper:
                case ResourceType.Copper:
                case ResourceType.CopperIngot:
                    baseCol = new Color(0.92f, 0.48f, 0.20f); shadowCol = new Color(0.58f, 0.26f, 0.10f); spec = 0.58f; detail = 0.10f; break;
                case ResourceType.RawIron:
                case ResourceType.Iron:
                case ResourceType.IronIngot:
                    baseCol = new Color(0.80f, 0.84f, 0.90f); shadowCol = new Color(0.48f, 0.53f, 0.60f); spec = 0.62f; detail = 0.08f; break;
                case ResourceType.SteelIngot:
                case ResourceType.SteelPlate:
                    baseCol = new Color(0.56f, 0.64f, 0.74f); shadowCol = new Color(0.30f, 0.36f, 0.44f); spec = 0.68f; detail = 0.09f; break;
                case ResourceType.Diamond:
                    baseCol = new Color(0.26f, 0.92f, 1.00f); shadowCol = new Color(0.10f, 0.54f, 0.72f); spec = 0.85f; detail = 0.12f; break;
                default:
                    baseCol = new Color(0.75f, 0.75f, 0.75f); shadowCol = new Color(0.45f, 0.45f, 0.45f); break;
            }
        }

        private static Texture2D BuildProceduralMaterialTexture(ResourceType type)
        {
            const int sz = 64;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };

            Color[] px = new Color[sz * sz];
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    int h = ((x * 73856093) ^ (y * 19349663) ^ ((int)type * 83492791)) & 0xFF;
                    float n = (h / 255f) - 0.5f;
                    Color c = Color.white;

                    if (type == ResourceType.Glass)
                    {
                        bool border = x < 4 || x >= sz - 4 || y < 4 || y >= sz - 4;
                        bool streak1 = Mathf.Abs((x + y) - 42) <= 2;
                        bool streak2 = Mathf.Abs((x + y) - 54) <= 1;
                        if (border) c = new Color(0.86f, 0.98f, 1.00f, 0.88f);
                        else if (streak1 || streak2) c = new Color(1.00f, 1.00f, 1.00f, 0.82f);
                        else c = new Color(0.66f, 0.93f, 1.00f, 0.42f);
                    }
                    else if (type == ResourceType.Wood || type == ResourceType.WoodPlank || type == ResourceType.ReinforcedBeam)
                    {
                        bool seam = (y % 16 == 0) || ((x + (y / 16) * 24) % 32 == 0);
                        float grain = Mathf.Sin(x * 0.45f + y * 0.12f) * 0.06f + n * 0.08f;
                        float v = seam ? 0.72f : (0.98f + grain);
                        c = new Color(v, v * 0.97f, v * 0.94f, 1f);
                    }
                    else if (type == ResourceType.Stone || type == ResourceType.StoneBrick)
                    {
                        bool mortar = type == ResourceType.StoneBrick && ((y % 16 == 0) || ((x + (y / 16) * 16) % 32 == 0));
                        int blockHash = (((x / 4) * 31) ^ ((y / 4) * 57)) & 0x1F;
                        float v = mortar ? 0.68f : (0.88f + (blockHash / 31f) * 0.22f);
                        c = new Color(v, v, v, 1f);
                    }
                    else if (type == ResourceType.Gravel)
                    {
                        int cell = (((x / 5) * 47) ^ ((y / 5) * 89)) & 0xFF;
                        float v = 0.72f + (cell / 255f) * 0.42f;
                        c = new Color(v, v * 0.98f, v * 0.95f, 1f);
                    }
                    else if (type == ResourceType.Sand)
                    {
                        float dune = Mathf.Sin((x * 0.22f) + Mathf.Sin(y * 0.18f) * 2.0f) * 0.07f;
                        float sparkle = (h > 240) ? 0.16f : (n * 0.10f);
                        float v = Mathf.Clamp(0.95f + dune + sparkle, 0.78f, 1.15f);
                        c = new Color(v, v * 0.99f, v * 0.93f, 1f);
                    }
                    else if (type == ResourceType.Diamond)
                    {
                        bool facet = ((x + y) % 16 < 2) || ((x - y + 64) % 24 == 0);
                        float v = facet ? 1.18f : (0.88f + n * 0.16f);
                        c = new Color(Mathf.Min(1f, v), Mathf.Min(1f, v), Mathf.Min(1f, v), 1f);
                    }
                    else
                    {
                        // Metallic brushed / raw ore grain (Copper, Iron, Steel, Coal)
                        float brush = Mathf.Sin(x * 0.35f) * 0.05f + n * 0.14f;
                        bool edge = x < 3 || x >= sz - 3 || y < 3 || y >= sz - 3;
                        float v = edge ? 0.80f : Mathf.Clamp(0.96f + brush, 0.75f, 1.12f);
                        c = new Color(v, v, v, 1f);
                    }

                    px[y * sz + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
