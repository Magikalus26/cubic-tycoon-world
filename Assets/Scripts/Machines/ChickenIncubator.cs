using System;
using System.Collections.Generic;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Dedicated Starter Chicken Incubator (Couveuse à Poules — Tab Automatisation, 12 Wood + 8 Stone + 4 CopperIngot):
    /// The ONLY place to hatch the 4 starter chickens (Wood, Stone, Gravel, Sand):
    ///   - Poule Bois     : 16 Wood + 4 Gravel
    ///   - Poule Pierre   : 16 Stone + 4 Gravel
    ///   - Poule Gravier  : 16 Gravel + 4 Stone
    ///   - Poule de Sable : 16 Sand + 4 Gravel
    /// Higher-tier chickens (Coal, Copper, Iron, Diamond) can ONLY be obtained via genetic crossbreeding in ChickenBreederBlock!
    /// </summary>
    public class ChickenIncubator : NetworkMachineBase
    {
        public static readonly List<ResourceCost> ChickenWoodCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 16),
            new ResourceCost(ResourceType.Gravel, 4)
        };

        public static readonly List<ResourceCost> ChickenStoneCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Stone, 16),
            new ResourceCost(ResourceType.Gravel, 4)
        };

        public static readonly List<ResourceCost> ChickenGravelCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Gravel, 16),
            new ResourceCost(ResourceType.Stone, 4)
        };

        public static readonly List<ResourceCost> ChickenSandCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Sand, 16),
            new ResourceCost(ResourceType.Gravel, 4)
        };

        public static readonly ResourceType[] StarterChickens =
        {
            ResourceType.ChickenWood,
            ResourceType.ChickenStone,
            ResourceType.ChickenGravel,
            ResourceType.ChickenSand
        };

        public event Action OnIncubatorChanged;

        private float _hatchFlashTimer;
        public override bool IsWorking => _hatchFlashTimer > 0f;

        protected override void Awake()
        {
            base.Awake();
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.65f, 0f);
            col.size = new Vector3(1.32f, 1.32f, 1.32f);
            gameObject.layer = 0;
            DismantleableBuilding.EnsureOn(gameObject);
        }

        public override string GetMachineDisplayName() => "Couveuse à Poules";

        public string GetInteractionPrompt() => "Couveuse à Poules (Bois / Pierre / Gravier / Sable) [E / F]";

        public override void OnFactoryTick(float tickDelta)
        {
            if (_hatchFlashTimer > 0f)
                _hatchFlashTimer = Mathf.Max(0f, _hatchFlashTimer - tickDelta);
        }

        public static List<ResourceCost> GetStarterChickenCosts(ResourceType chickenType)
        {
            switch (chickenType)
            {
                case ResourceType.ChickenWood:   return ChickenWoodCosts;
                case ResourceType.ChickenStone:  return ChickenStoneCosts;
                case ResourceType.ChickenGravel: return ChickenGravelCosts;
                case ResourceType.ChickenSand:   return ChickenSandCosts;
                default:                         return null;
            }
        }

        public bool TryCraftStarterChicken(ResourceType chickenType, InventorySystem inv, PlayerMining feedback = null)
        {
            List<ResourceCost> costs = GetStarterChickenCosts(chickenType);
            if (costs == null || inv == null) return false;

            if (!inv.HasResources(costs))
            {
                feedback?.ShowExternalToast("Ressources insuffisantes !", new Color(1f, 0.38f, 0.30f));
                return false;
            }

            if (!inv.CanAddResource(chickenType))
            {
                feedback?.NotifyInventoryFull();
                return false;
            }

            if (!inv.ConsumeResources(costs)) return false;
            if (!inv.TryAddResource(chickenType, 1))
            {
                feedback?.NotifyInventoryFull();
                return false;
            }

            _hatchFlashTimer = 2.5f;
            OnIncubatorChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            feedback?.ShowExternalToast($"+1 {ResourceNode.GetMaterialDisplayName(chickenType)} éclose !", new Color(0.98f, 0.84f, 0.32f));
            return true;
        }
    }
}
