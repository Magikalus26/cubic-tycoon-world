using System.Collections.Generic;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Centralized single-source-of-truth Sprite database mapping EVERY ResourceType in Cubic Tycoon World
    /// (Raw/Processed Materials, Cubic Chickens, Upgrade Cards, 21 AE2 Disks 1K->64K, Pickaxe & Buildings)
    /// to its crisp Nano Banana 3 Sprite so zero slots or recipes ever display a blank icon.
    /// </summary>
    public class ResourceIconDatabase : MonoBehaviour
    {
        public static ResourceIconDatabase Instance { get; private set; }

        [Header("Tool")]
        public Sprite pickaxeIcon;

        [Header("Raw & Basic Resources")]
        public Sprite woodIcon;
        public Sprite stoneIcon;
        public Sprite coalIcon;
        public Sprite charcoalIcon;
        public Sprite rawCopperIcon;
        public Sprite rawIronIcon;

        [Header("Powders, Ingots & Gems")]
        public Sprite copperPowderIcon;
        public Sprite ironPowderIcon;
        public Sprite copperIngotIcon;
        public Sprite ironIngotIcon;
        public Sprite steelIngotIcon;
        public Sprite diamondIcon;

        [Header("Processed Wood & Stone Materials")]
        public Sprite sandIcon;
        public Sprite gravelIcon;
        public Sprite glassIcon;
        public Sprite woodPlankIcon;
        public Sprite sawdustIcon;
        public Sprite reinforcedBeamIcon;
        public Sprite stoneBrickIcon;
        public Sprite steelPlateIcon;

        [Header("8 Cubic Resource Chickens")]
        public Sprite chickenWoodIcon;
        public Sprite chickenStoneIcon;
        public Sprite chickenGravelIcon;
        public Sprite chickenSandIcon;
        public Sprite chickenCoalIcon;
        public Sprite chickenCopperIcon;
        public Sprite chickenIronIcon;
        public Sprite chickenDiamondIcon;

        [Header("Chest Upgrade Cards")]
        public Sprite upgradeCardCopperIcon;
        public Sprite upgradeCardIronIcon;
        public Sprite upgradeCardDiamondIcon;

        [Header("21 AE2 Storage Disks (7 Tiers 1K..64K per Category)")]
        public Sprite[] diskItemIcons = new Sprite[7];
        public Sprite[] diskFluidIcons = new Sprite[7];
        public Sprite[] diskEnergyIcons = new Sprite[7];

        private Dictionary<ResourceType, Sprite> _lookup;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            RebuildLookup();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        [Header("Physical LaserIO Nodes & Wrench & Chickens Overhaul")]
        public Sprite laserNodeIcon;
        public Sprite laserAdvancedNodeIcon;
        public Sprite laserWrenchIcon;
        public Sprite chickenIncubatorIcon;
        public Sprite chickenBreederIcon;
        [Header("Storage Drawers & Capacity Cards")]
        public Sprite drawerWoodIcon;
        public Sprite drawerFramedIcon;
        public Sprite drawerCardCopperIcon;
        public Sprite drawerCardIronIcon;
        public Sprite drawerCardDiamondIcon;
        [Header("Tungsten Ore & Ingot (Nano Banana 3)")]
        public Sprite rawTungstenIcon;
        public Sprite tungstenIngotIcon;
        [Header("CardAssembler & SmeltingFactory (Nano Banana 3)")]
        public Sprite cardAssemblerIcon;
        public Sprite smeltingFactoryIcon;
        public Sprite slotUpgradeCardIcon;
        public Sprite speedUpgradeCardIcon;
        [Header("Hydraulic System (Nano Banana 3)")]
        public Sprite waterPumpIcon;
        public Sprite waterChickenIcon;
        public Sprite waterCellIcon;
        [Header("Modular Construction BuildWrench (Nano Banana 3)")]
        public Sprite buildWrenchIcon;
        public Sprite floorWoodIcon;
        public Sprite floorStoneIcon;
        public Sprite wallWoodIcon;
        public Sprite wallStoneIcon;
        public Sprite doorFrameIcon;
        public Sprite doorIcon;
        public Sprite windowFrameIcon;

        public static ResourceIconDatabase FindOrGet()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<ResourceIconDatabase>(FindObjectsInactive.Include);
            if (Instance != null) Instance.RebuildLookup();
            return Instance;
        }

        public void RebuildLookup()
        {
            if (_lookup == null) _lookup = new Dictionary<ResourceType, Sprite>(64);
            _lookup.Clear();

            void Map(ResourceType rt, Sprite sp) { if (sp != null) _lookup[rt] = sp; }

            Map(ResourceType.Wood,           woodIcon);
            Map(ResourceType.Stone,          stoneIcon);
            Map(ResourceType.Coal,           coalIcon);
            Map(ResourceType.Charcoal,       charcoalIcon);
            Map(ResourceType.RawCopper,      rawCopperIcon);
            Map(ResourceType.Copper,         rawCopperIcon);
            Map(ResourceType.RawIron,        rawIronIcon);
            Map(ResourceType.Iron,           rawIronIcon);
            Map(ResourceType.CopperDust,     copperPowderIcon);
            Map(ResourceType.IronDust,       ironPowderIcon);
            Map(ResourceType.CopperIngot,    copperIngotIcon);
            Map(ResourceType.IronIngot,      ironIngotIcon);
            Map(ResourceType.SteelIngot,     steelIngotIcon);
            Map(ResourceType.Diamond,        diamondIcon);
            Map(ResourceType.Sand,           sandIcon);
            Map(ResourceType.Gravel,         gravelIcon);
            Map(ResourceType.Glass,          glassIcon);
            Map(ResourceType.WoodPlank,      woodPlankIcon);
            Map(ResourceType.Sawdust,        sawdustIcon);
            Map(ResourceType.ReinforcedBeam, reinforcedBeamIcon);
            Map(ResourceType.StoneBrick,     stoneBrickIcon);
            Map(ResourceType.SteelPlate,     steelPlateIcon);
            Map(ResourceType.ChickenWood,    chickenWoodIcon);
            Map(ResourceType.ChickenStone,   chickenStoneIcon);
            Map(ResourceType.ChickenGravel,  chickenGravelIcon);
            Map(ResourceType.ChickenSand,    chickenSandIcon);
            Map(ResourceType.ChickenCoal,    chickenCoalIcon);
            Map(ResourceType.ChickenCopper,  chickenCopperIcon);
            Map(ResourceType.ChickenIron,    chickenIronIcon);
            Map(ResourceType.ChickenDiamond, chickenDiamondIcon);
            Map(ResourceType.CardCopper,     upgradeCardCopperIcon);
            Map(ResourceType.CardIron,       upgradeCardIronIcon);
            Map(ResourceType.CardDiamond,    upgradeCardDiamondIcon);
            Map(ResourceType.Building_LaserNode,         laserNodeIcon);
            Map(ResourceType.Building_LaserAdvancedNode, laserAdvancedNodeIcon);
            Map(ResourceType.LaserWrench,                laserWrenchIcon);
            Map(ResourceType.Building_ChickenIncubator,  chickenIncubatorIcon);
            Map(ResourceType.Building_ChickenBreeder,    chickenBreederIcon);
            Map(ResourceType.Building_WoodDrawer,        drawerWoodIcon);
            Map(ResourceType.Building_FramedDrawer,      drawerFramedIcon);
            Map(ResourceType.DrawerCardCopper,           drawerCardCopperIcon);
            Map(ResourceType.DrawerCardIron,             drawerCardIronIcon);
            Map(ResourceType.DrawerCardDiamond,          drawerCardDiamondIcon);
            Map(ResourceType.RawTungsten,                rawTungstenIcon);
            Map(ResourceType.TungstenIngot,              tungstenIngotIcon);
            Map(ResourceType.SlotUpgradeCard,            slotUpgradeCardIcon);
            Map(ResourceType.SpeedUpgradeCard,           speedUpgradeCardIcon);
            Map(ResourceType.Building_CardAssembler,     cardAssemblerIcon);
            Map(ResourceType.Building_SmeltingFactory,   smeltingFactoryIcon);
            Map(ResourceType.WaterCell,                  waterCellIcon);
            Map(ResourceType.ChickenWater,               waterChickenIcon);
            Map(ResourceType.Building_WaterPump,         waterPumpIcon);
            Map(ResourceType.BuildWrench,                buildWrenchIcon);
        }

        public Sprite GetModularPieceIcon(ModularPieceKind kind)
        {
            switch (kind)
            {
                case ModularPieceKind.FloorWood:   return floorWoodIcon;
                case ModularPieceKind.FloorStone:  return floorStoneIcon;
                case ModularPieceKind.WallWood:    return wallWoodIcon;
                case ModularPieceKind.WallStone:   return wallStoneIcon;
                case ModularPieceKind.DoorFrame:   return doorFrameIcon;
                case ModularPieceKind.Door:        return doorIcon;
                case ModularPieceKind.WindowFrame: return windowFrameIcon;
                default:                           return buildWrenchIcon;
            }
        }

        public Sprite GetSprite(ResourceType type)
        {
            if (ResourceNode.IsAEDisk(type, out AECellCategory cat, out AECellTier tier))
            {
                int idx = Mathf.Clamp((int)tier, 0, 6);
                if (cat == AECellCategory.Items  && diskItemIcons  != null && idx < diskItemIcons.Length  && diskItemIcons[idx]  != null) return diskItemIcons[idx];
                if (cat == AECellCategory.Fluids && diskFluidIcons != null && idx < diskFluidIcons.Length && diskFluidIcons[idx] != null) return diskFluidIcons[idx];
                if (cat == AECellCategory.Energy && diskEnergyIcons != null && idx < diskEnergyIcons.Length && diskEnergyIcons[idx] != null) return diskEnergyIcons[idx];
            }

            if (_lookup == null || _lookup.Count == 0) RebuildLookup();
            if (_lookup != null && _lookup.TryGetValue(type, out Sprite sp) && sp != null)
                return sp;

            return null;
        }
    }
}
