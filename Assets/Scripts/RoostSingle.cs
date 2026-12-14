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
            col.size = new Vector3(1.22f, 1.20f, 1.22f);
            gameObject.layer = 0;
            NetworkNodeComponent.EnsureOn(gameObject);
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
            OnRoostChanged?.Invoke();
        }
    }
}
