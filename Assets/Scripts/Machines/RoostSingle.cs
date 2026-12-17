using System;
using System.Collections.Generic;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Chickens/Roost single cage (cost: 15 Wood + 5 IronIngot, ZERO FE required!):
    /// Holds 1 Resource Chicken item (no heavy walking NPC) and automatically lays +1 of its matching
    /// resource every 4.0 seconds (20 ticks on FactoryTickManager).
    /// Harvestable by RoostCollector (12m radius), Pipe_Item (Orange), or direct player interaction.
    /// </summary>
    public class RoostSingle : MonoBehaviour, IFactoryTickable, IItemContainer
    {
        public const float LAY_DURATION = 4.0f;
        public const int MAX_OUTPUT_BUFFER = 40;

        public static readonly List<RoostSingle> ActiveRoosts = new List<RoostSingle>(64);

        public bool HasChicken { get; private set; }
        public ResourceType ChickenType { get; private set; } = ResourceType.ChickenWood;

        [Header("9 Cel-Shaded 3D Chicken Models (0:Wood, 1:Stone, 2:Coal, 3:Copper, 4:Iron, 5:Diamond, 6:Gravel, 7:Sand, 8:Water)")]
        public GameObject[] chickenModelPrefabs;
        public Transform chickenAnchor1;
        public Vector3 chickenLocalOffset = new Vector3(0f, 0.15f, 0f);
        public float chickenVisualScale = 0.82f;
        private GameObject _activeChickenVisual;

        public Transform ActiveChickenVisual => _activeChickenVisual != null ? _activeChickenVisual.transform : null;

        public ResourceType OutputResourceType => ResourceNode.GetChickenDropResource(ChickenType);
        public int OutputCount { get; private set; }
        public float LayProgress { get; private set; }
        public float LayProgressNormalized => Mathf.Clamp01(LayProgress / LAY_DURATION);

        public event Action OnRoostChanged;

        private void Awake()
        {
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.60f, 0f);
            col.size = new Vector3(1.24f, 1.22f, 1.24f);
            gameObject.layer = 0;
            EnsureAnchor();
            RefreshChickenVisual();
        }

        private Transform EnsureAnchor()
        {
            if (chickenAnchor1 == null)
            {
                Transform existing = transform.Find("ChickenAnchor_1");
                if (existing != null)
                {
                    chickenAnchor1 = existing;
                }
                else
                {
                    var anchorGo = new GameObject("ChickenAnchor_1");
                    anchorGo.transform.SetParent(transform, false);
                    chickenAnchor1 = anchorGo.transform;
                }
            }
            chickenAnchor1.localPosition = chickenLocalOffset;
            chickenAnchor1.localRotation = Quaternion.identity;
            chickenAnchor1.localScale = Vector3.one;
            return chickenAnchor1;
        }

        private void OnEnable()
        {
            if (!ActiveRoosts.Contains(this)) ActiveRoosts.Add(this);
            FactoryTickManager.Register(this);
        }

        private void OnDisable()
        {
            ActiveRoosts.Remove(this);
            FactoryTickManager.Unregister(this);
        }

        public string GetInteractionPrompt()
        {
            if (!HasChicken) return "Poulailler (Vide — Insérez une Poule) [F / Clic]";
            return $"Poulailler ({ResourceNode.GetMaterialDisplayName(ChickenType)} • {ResourceNode.GetMaterialDisplayName(OutputResourceType)}: {OutputCount}) [F / Clic]";
        }

        public void OnFactoryTick(float tickDelta)
        {
            if (!HasChicken || OutputCount >= MAX_OUTPUT_BUFFER)
                return;

            LayProgress += tickDelta;
            if (LayProgress >= LAY_DURATION - 0.001f)
            {
                LayProgress = 0f;
                OutputCount = Mathf.Min(MAX_OUTPUT_BUFFER, OutputCount + 1);
                OnRoostChanged?.Invoke();
            }
        }

        public bool SetChicken(ResourceType chickenType)
        {
            if (HasChicken || !ResourceNode.IsChicken(chickenType)) return false;
            HasChicken = true;
            ChickenType = chickenType;
            LayProgress = 0f;
            RefreshChickenVisual();
            OnRoostChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public bool RemoveChicken(out ResourceType removedType)
        {
            removedType = ChickenType;
            if (!HasChicken) return false;
            HasChicken = false;
            LayProgress = 0f;
            RefreshChickenVisual();
            OnRoostChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public int CollectOutput(int maxAmount, out ResourceType type)
        {
            type = OutputResourceType;
            if (maxAmount <= 0 || OutputCount <= 0) return 0;
            int taken = Mathf.Min(OutputCount, maxAmount);
            OutputCount -= taken;
            OnRoostChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public bool TryInsertItem(ResourceType type, int amount)
        {
            if (amount <= 0) return false;
            return SetChicken(type);
        }

        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            extracted = CollectOutput(maxAmount, out type);
            return extracted > 0;
        }

        public void RestoreState(bool hasChicken, ResourceType chickenType, int outCount, float progress)
        {
            HasChicken = hasChicken && ResourceNode.IsChicken(chickenType);
            ChickenType = HasChicken ? chickenType : ResourceType.ChickenWood;
            OutputCount = Mathf.Clamp(outCount, 0, MAX_OUTPUT_BUFFER);
            LayProgress = Mathf.Clamp(progress, 0f, LAY_DURATION);
            RefreshChickenVisual();
            OnRoostChanged?.Invoke();
        }

        public void RefreshChickenVisual()
        {
            Transform anchor = EnsureAnchor();

            if (_activeChickenVisual != null)
            {
                _activeChickenVisual.SetActive(false);
                _activeChickenVisual.transform.SetParent(null, false);
                Destroy(_activeChickenVisual);
                _activeChickenVisual = null;
            }
            // Purge any leftover visual inside ChickenAnchor_1 or legacy root visual immediately (zero same-frame overlap!)
            for (int i = anchor.childCount - 1; i >= 0; i--)
            {
                var child = anchor.GetChild(i).gameObject;
                child.SetActive(false);
                child.transform.SetParent(null, false);
                Destroy(child);
            }
            Transform legacy = transform.Find("ActiveChicken_3D");
            if (legacy != null)
            {
                legacy.gameObject.SetActive(false);
                legacy.SetParent(null, false);
                Destroy(legacy.gameObject);
            }

            if (!HasChicken || chickenModelPrefabs == null || chickenModelPrefabs.Length < 6) return;

            int idx = GetChickenModelIndex(ChickenType);
            if (idx < 0 || idx >= chickenModelPrefabs.Length) idx = 0;
            GameObject prefab = chickenModelPrefabs[idx];
            if (prefab == null) return;

            _activeChickenVisual = Instantiate(prefab, anchor);
            _activeChickenVisual.name = "ActiveChicken_3D";
            _activeChickenVisual.transform.localPosition = Vector3.zero;
            _activeChickenVisual.transform.localRotation = Quaternion.identity;
            _activeChickenVisual.transform.localScale = Vector3.one * chickenVisualScale;
            foreach (var col in _activeChickenVisual.GetComponentsInChildren<Collider>(true))
                Destroy(col);
        }

        public static int GetChickenModelIndex(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.ChickenStone:   return 1;
                case ResourceType.ChickenCoal:    return 2;
                case ResourceType.ChickenCopper:  return 3;
                case ResourceType.ChickenIron:    return 4;
                case ResourceType.ChickenDiamond: return 5;
                case ResourceType.ChickenGravel:  return 6;
                case ResourceType.ChickenSand:    return 7;
                case ResourceType.ChickenWater:   return 8;
                default:                          return 0;
            }
        }
    }
}
