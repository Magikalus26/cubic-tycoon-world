using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CubicTycoon
{
    public enum ChestTier
    {
        Basic = 0,   // 6 slots
        Copper = 1,  // 9 slots
        Iron = 2,    // 12 slots
        Diamond = 3  // 15 slots
    }

    /// <summary>
    /// Placeable storage chest with 4 visual/capacity tiers (Basic 6 -> Copper 9 -> Iron 12 -> Diamond 15),
    /// articulated Lid opening animation (55 deg), item preservation across upgrades, and golden flash + particles + SFX.
    /// </summary>
    public class StorageChest : MonoBehaviour, IItemContainer
    {
        public const int MAX_CHEST_SLOTS = 15;

        [Header("Tier Visual Prefabs (Swapped in place on upgrade)")]
        public GameObject basicModelPrefab;
        public GameObject copperModelPrefab;
        public GameObject ironModelPrefab;
        public GameObject diamondModelPrefab;

        [Header("Lid & Upgrade Tuning")]
        [SerializeField] private float lidOpenAngle = 55f; // Opens upward & backward around rear hinge X axis (Y-up)
        [SerializeField] private float lidAnimSpeed = 8.5f;
        [SerializeField] private int maxStackPerSlot = 20;

        public ChestTier CurrentTier { get; private set; } = ChestTier.Basic;
        public int SlotCapacity => GetCapacityForTier(CurrentTier);
        public bool IsOpen { get; private set; }
        public Transform ActiveLid => _lidTransform;

        public event Action OnChestChanged;

        private readonly InventorySystem.ResourceStack[] _slots = new InventorySystem.ResourceStack[MAX_CHEST_SLOTS];
        private GameObject _activeVisual;
        private Transform _lidTransform;
        private Quaternion _lidClosedRot = Quaternion.identity;
        private float _currentLidAngle;

        private AudioSource _audioSource;
        private AudioClip _openClip;
        private AudioClip _upgradeClip;
        private MaterialPropertyBlock _flashMpb;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            _flashMpb = new MaterialPropertyBlock();

            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.65f;
            _openClip = CreateWoodCreakClip();
            _upgradeClip = CreateUpgradeChimeClip();

            EnsureBoxCollider();
            RebuildVisualForTier(CurrentTier);
        }

        private void Update()
        {
            if (_lidTransform == null) return;
            float targetAngle = IsOpen ? lidOpenAngle : 0f;
            if (Mathf.Abs(_currentLidAngle - targetAngle) > 0.05f)
            {
                _currentLidAngle = Mathf.Lerp(_currentLidAngle, targetAngle, Time.deltaTime * lidAnimSpeed);
                _lidTransform.localRotation = _lidClosedRot * Quaternion.Euler(_currentLidAngle, 0f, 0f);
            }
        }

        private void EnsureBoxCollider()
        {
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.44f, 0f);
            col.size = new Vector3(1.16f, 0.88f, 0.90f);
            gameObject.layer = 0; // Default
        }

        public static int GetCapacityForTier(ChestTier tier)
        {
            switch (tier)
            {
                case ChestTier.Basic:   return 6;
                case ChestTier.Copper:  return 9;
                case ChestTier.Iron:    return 12;
                case ChestTier.Diamond: return 15;
                default:                return 6;
            }
        }

        public static string GetTierDisplayName(ChestTier tier)
        {
            switch (tier)
            {
                case ChestTier.Basic:   return "Coffre Basique";
                case ChestTier.Copper:  return "Coffre Cuivre";
                case ChestTier.Iron:    return "Coffre Fer";
                case ChestTier.Diamond: return "Coffre Diamant";
                default:                return "Coffre";
            }
        }

        public void SetOpen(bool open)
        {
            if (IsOpen == open) return;
            IsOpen = open;
            if (open && _audioSource != null && _openClip != null)
            {
                _audioSource.pitch = UnityEngine.Random.Range(0.95f, 1.06f);
                _audioSource.PlayOneShot(_openClip, 0.7f);
            }
        }

        /// <summary>
        /// Returns the diegetic HUD prompt when aiming at this chest (depends on whether holding a card).
        /// </summary>
        public string GetInteractionPrompt(bool holdingCard, ResourceType heldCardType)
        {
            if (!holdingCard)
            {
                return $"Ouvrir {GetTierDisplayName(CurrentTier)} ({SlotCapacity} slots) [F / Clic]";
            }

            if (CanUpgradeWithCard(heldCardType, out ChestTier nextTier, out string reason))
            {
                return $"Améliorer en {GetTierDisplayName(nextTier)} (+3 slots) [F / Clic]";
            }
            return reason;
        }

        public bool CanUpgradeWithCard(ResourceType cardType, out ChestTier nextTier, out string errorMsg)
        {
            nextTier = CurrentTier;
            errorMsg = string.Empty;

            if (CurrentTier == ChestTier.Diamond)
            {
                errorMsg = "Coffre déjà au niveau maximum !";
                return false;
            }

            switch (cardType)
            {
                case ResourceType.CardCopper:
                    if (CurrentTier == ChestTier.Basic)
                    {
                        nextTier = ChestTier.Copper;
                        return true;
                    }
                    errorMsg = "Ce coffre est déjà amélioré !";
                    return false;

                case ResourceType.CardIron:
                    if (CurrentTier == ChestTier.Copper)
                    {
                        nextTier = ChestTier.Iron;
                        return true;
                    }
                    errorMsg = CurrentTier < ChestTier.Copper
                        ? "Nécessite un Coffre Cuivre !"
                        : "Ce coffre est déjà en Fer ou mieux !";
                    return false;

                case ResourceType.CardDiamond:
                    if (CurrentTier == ChestTier.Iron)
                    {
                        nextTier = ChestTier.Diamond;
                        return true;
                    }
                    errorMsg = "Nécessite un Coffre Fer !";
                    return false;

                default:
                    errorMsg = "Carte non reconnue !";
                    return false;
            }
        }

        /// <summary>
        /// Physically upgrades this chest to the next tier while preserving all stored items,
        /// swapping the 3D model, and triggering golden flash + cubic particles + chime.
        /// </summary>
        public bool TryUpgradeWithCard(ResourceType cardType, out string feedbackMessage)
        {
            if (!CanUpgradeWithCard(cardType, out ChestTier nextTier, out string reason))
            {
                feedbackMessage = reason;
                return false;
            }

            CurrentTier = nextTier;
            RebuildVisualForTier(CurrentTier);
            StartCoroutine(UpgradeJuiceRoutine());

            if (_audioSource != null && _upgradeClip != null)
            {
                _audioSource.pitch = 1.0f;
                _audioSource.PlayOneShot(_upgradeClip, 0.85f);
            }

            OnChestChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            feedbackMessage = $"{GetTierDisplayName(CurrentTier)} ! ({SlotCapacity} slots)";
            return true;
        }

        public void RestoreFromSave(ChestTier tier, List<SaveSystem.SavedSlotData> savedItems)
        {
            CurrentTier = tier;
            RebuildVisualForTier(CurrentTier);

            for (int i = 0; i < _slots.Length; i++)
            {
                _slots[i].hasItem = false;
                _slots[i].count = 0;
            }

            if (savedItems != null)
            {
                int cap = SlotCapacity;
                for (int i = 0; i < savedItems.Count; i++)
                {
                    var sl = savedItems[i];
                    if (sl.slotIndex >= 0 && sl.slotIndex < cap && sl.count > 0)
                    {
                        _slots[sl.slotIndex].hasItem = true;
                        _slots[sl.slotIndex].resourceType = (ResourceType)sl.resourceType;
                        _slots[sl.slotIndex].count = Mathf.Min(sl.count, maxStackPerSlot);
                        _slots[sl.slotIndex].cellUuid = sl.cellUuid;
                    }
                }
            }
            OnChestChanged?.Invoke();
        }

        private void RebuildVisualForTier(ChestTier tier)
        {
            if (_activeVisual != null)
            {
                Destroy(_activeVisual);
                _activeVisual = null;
                _lidTransform = null;
            }

            GameObject prefab = basicModelPrefab;
            switch (tier)
            {
                case ChestTier.Copper:  if (copperModelPrefab != null) prefab = copperModelPrefab; break;
                case ChestTier.Iron:    if (ironModelPrefab != null) prefab = ironModelPrefab; break;
                case ChestTier.Diamond: if (diamondModelPrefab != null) prefab = diamondModelPrefab; break;
            }

            if (prefab == null) return;

            _activeVisual = Instantiate(prefab, transform);
            _activeVisual.name = prefab.name + "_Visual";
            _activeVisual.transform.localPosition = Vector3.zero;
            _activeVisual.transform.localRotation = Quaternion.identity;
            _activeVisual.transform.localScale = Vector3.one;

            // Remove any inner colliders so only root BoxCollider handles interaction cleanly
            var innerCols = _activeVisual.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < innerCols.Length; i++) Destroy(innerCols[i]);

            // Locate articulated Lid child
            _lidTransform = FindChildRecursive(_activeVisual.transform, "Lid");
            if (_lidTransform != null)
            {
                _lidClosedRot = _lidTransform.localRotation;
                _lidTransform.localRotation = _lidClosedRot * Quaternion.Euler(_currentLidAngle, 0f, 0f);
            }
        }

        private static Transform FindChildRecursive(Transform root, string matchName)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (c.name.Equals(matchName, StringComparison.OrdinalIgnoreCase) || c.name.EndsWith("_Lid"))
                    return c;
                Transform found = FindChildRecursive(c, matchName);
                if (found != null) return found;
            }
            return null;
        }

        private IEnumerator UpgradeJuiceRoutine()
        {
            SpawnUpgradeParticles();

            // Golden emissive flash + punch scale
            Renderer[] rends = _activeVisual != null ? _activeVisual.GetComponentsInChildren<Renderer>(true) : Array.Empty<Renderer>();
            _flashMpb.SetColor(EmissionColorId, new Color(1.0f, 0.85f, 0.25f, 1f));
            for (int i = 0; i < rends.Length; i++)
                if (rends[i] != null) rends[i].SetPropertyBlock(_flashMpb);

            float dur = 0.34f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float bounce = 1f + Mathf.Sin(u * Mathf.PI) * 0.16f * (1f - u * 0.4f);
                if (_activeVisual != null) _activeVisual.transform.localScale = Vector3.one * bounce;
                if (u > 0.45f)
                {
                    for (int i = 0; i < rends.Length; i++)
                        if (rends[i] != null) rends[i].SetPropertyBlock(null);
                }
                yield return null;
            }

            if (_activeVisual != null) _activeVisual.transform.localScale = Vector3.one;
            for (int i = 0; i < rends.Length; i++)
                if (rends[i] != null) rends[i].SetPropertyBlock(null);
        }

        private void SpawnUpgradeParticles()
        {
            var go = new GameObject("ChestUpgradeBurst");
            go.transform.position = transform.position + Vector3.up * 0.65f;

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.5f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            main.gravityModifier = 0.8f;
            main.startColor = CurrentTier == ChestTier.Diamond
                ? new Color(0.22f, 0.94f, 1.0f, 1f)
                : new Color(1.0f, 0.84f, 0.22f, 1f);

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.45f;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            GameObject tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            psr.mesh = tempCube.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tempCube);
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;

            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (urpUnlit != null)
            {
                var mat = new Material(urpUnlit);
                mat.color = main.startColor.color;
                psr.sharedMaterial = mat;
            }

            ps.Emit(22);
            Destroy(go, 1.2f);
        }

        // ==========================================================
        // STORAGE OPERATIONS (6 -> 9 -> 12 -> 15 SLOTS)
        // ==========================================================
        public int MaxStackPerSlot => maxStackPerSlot;

        public InventorySystem.ResourceStack GetSlot(int index)
        {
            if (index < 0 || index >= SlotCapacity) return default;
            return _slots[index];
        }

        public void SetSlotRaw(int index, InventorySystem.ResourceStack stack)
        {
            if (index < 0 || index >= SlotCapacity) return;
            if (!stack.hasItem || stack.count <= 0)
            {
                _slots[index] = default;
            }
            else
            {
                stack.count = Mathf.Min(stack.count, maxStackPerSlot);
                _slots[index] = stack;
            }
            OnChestChanged?.Invoke();
        }

        public int GetUsedSlotCount()
        {
            int used = 0;
            int cap = SlotCapacity;
            for (int i = 0; i < cap; i++)
                if (_slots[i].hasItem && _slots[i].count > 0) used++;
            return used;
        }

        /// <summary>
        /// Safely snapshots EVERY non-empty slot across all chest slots (0..MAX_CHEST_SLOTS-1)
        /// and clears the chest's internal array without rebuilding 3D visuals (used on dismantle).
        /// </summary>
        public void ExtractAllSlotsAndClear(List<InventorySystem.ResourceStack> output)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].hasItem && _slots[i].count > 0)
                {
                    output?.Add(_slots[i]);
                }
                _slots[i] = default;
            }
            OnChestChanged?.Invoke();
        }

        public int TryAddItems(ResourceType type, int amount)
        {
            if (amount <= 0) return 0;
            int remaining = amount;
            int cap = SlotCapacity;
            bool changed = false;

            for (int i = 0; i < cap && remaining > 0; i++)
            {
                if (_slots[i].hasItem && _slots[i].resourceType == type && _slots[i].count < maxStackPerSlot)
                {
                    int add = Mathf.Min(maxStackPerSlot - _slots[i].count, remaining);
                    _slots[i].count += add;
                    remaining -= add;
                    changed = true;
                }
            }

            for (int i = 0; i < cap && remaining > 0; i++)
            {
                if (!_slots[i].hasItem)
                {
                    int add = Mathf.Min(maxStackPerSlot, remaining);
                    _slots[i].hasItem = true;
                    _slots[i].resourceType = type;
                    _slots[i].count = add;
                    remaining -= add;
                    changed = true;
                }
            }

            if (changed) OnChestChanged?.Invoke();
            return amount - remaining;
        }

        public bool TryAddDiskToChest(ResourceType diskType, string cellUuid)
        {
            int cap = SlotCapacity;
            for (int i = 0; i < cap; i++)
            {
                if (!_slots[i].hasItem)
                {
                    _slots[i].hasItem = true;
                    _slots[i].resourceType = diskType;
                    _slots[i].count = 1;
                    _slots[i].cellUuid = cellUuid;
                    OnChestChanged?.Invoke();
                    return true;
                }
            }
            return false;
        }

        public bool TryRemoveFromSlot(int index, int amount, out ResourceType type, out int removed)
        {
            type = ResourceType.Wood;
            removed = 0;
            if (amount <= 0 || index < 0 || index >= SlotCapacity) return false;
            if (!_slots[index].hasItem || _slots[index].count <= 0) return false;

            type = _slots[index].resourceType;
            removed = Mathf.Min(amount, _slots[index].count);
            _slots[index].count -= removed;
            if (_slots[index].count <= 0)
            {
                _slots[index].hasItem = false;
                _slots[index].count = 0;
            }
            OnChestChanged?.Invoke();
            return true;
        }

        // IItemContainer implementation for wireless Flux Networks automation
        public bool TryInsertItem(ResourceType type, int amount)
        {
            return TryAddItems(type, amount) > 0;
        }

        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            type = ResourceType.Wood;
            extracted = 0;
            int cap = SlotCapacity;
            for (int i = 0; i < cap; i++)
            {
                if (_slots[i].hasItem && _slots[i].count > 0)
                {
                    return TryRemoveFromSlot(i, maxAmount, out type, out extracted);
                }
            }
            return false;
        }

        public bool TryExtractSpecificItem(ResourceType filter, int maxAmount, out int extracted)
        {
            extracted = 0;
            int cap = SlotCapacity;
            for (int i = 0; i < cap; i++)
            {
                if (_slots[i].hasItem && _slots[i].count > 0 && _slots[i].resourceType == filter)
                {
                    return TryRemoveFromSlot(i, maxAmount, out _, out extracted);
                }
            }
            return false;
        }

        private static AudioClip CreateWoodCreakClip()
        {
            const int sr = 22050;
            int len = Mathf.RoundToInt(sr * 0.16f);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 18f);
                float freq = Mathf.Lerp(170f, 320f, t / 0.16f);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.45f;
            }
            var clip = AudioClip.Create("ChestOpen", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateUpgradeChimeClip()
        {
            const int sr = 22050;
            int len = Mathf.RoundToInt(sr * 0.42f);
            float[] data = new float[len];
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f };
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                int nIdx = Mathf.Min(notes.Length - 1, Mathf.FloorToInt(t / 0.085f));
                float nt = t - nIdx * 0.085f;
                float env = Mathf.Exp(-nt * 9.5f);
                float f = notes[nIdx];
                data[i] = (Mathf.Sin(2f * Mathf.PI * f * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * f * 2f * t) * 0.25f) * env * 0.42f;
            }
            var clip = AudioClip.Create("ChestUpgrade", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
