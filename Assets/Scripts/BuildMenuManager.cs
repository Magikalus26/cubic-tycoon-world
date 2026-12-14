using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Top-right BUILD HUD button (B shortcut) and full 4-category Industrial Build Menu:
    /// 0: Machine        -> Station d'Amélioration (15 Bois + 5 Pierre) | Four à Énergie (20 Pierre + 15 Cuivre + 10 Fer)
    /// 1: Automatisation -> Pipe_Item x4 (4 Cuivre + 4 Fer) | Pipe_Energy x4 (4 Cuivre + 2 Charbon) | Pipe_Fluid x4 (4 Fer + 4 Pierre)
    /// 2: Stockage       -> Petit Coffre (10 Bois, 6 slots)
    /// 3: Énergie        -> Générateur Charbon (15 Pierre + 10 Fer) | Panneau Solaire (10 Cuivre + 10 Fer + 5 Diamant) | Éolienne (20 Fer + 15 Bois + 5 Cuivre)
    /// </summary>
    public class BuildMenuManager : MonoBehaviour
    {
        // --- Machine Tab ---
        public static readonly List<ResourceCost> UpgradeStationCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 15),
            new ResourceCost(ResourceType.Stone, 5)
        };

        public static readonly List<ResourceCost> ElectricFurnaceCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Stone, 20),
            new ResourceCost(ResourceType.Copper, 15),
            new ResourceCost(ResourceType.Iron, 10)
        };

        public static readonly List<ResourceCost> OreCrusherCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 20),
            new ResourceCost(ResourceType.CopperIngot, 10),
            new ResourceCost(ResourceType.SteelIngot, 5)
        };

        // --- Automatisation Tab (Wireless Flux Networks + Create Sawmill + Chickens/Roost) ---
        public static readonly List<ResourceCost> FluxPlugCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.CopperIngot, 6),
            new ResourceCost(ResourceType.IronIngot, 4)
        };

        public static readonly List<ResourceCost> FluxPointCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 6),
            new ResourceCost(ResourceType.CopperIngot, 4)
        };

        public static readonly List<ResourceCost> FluxControllerCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.SteelIngot, 15),
            new ResourceCost(ResourceType.Diamond, 5)
        };

        public static readonly List<ResourceCost> AutoSawmillCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 25),
            new ResourceCost(ResourceType.IronIngot, 15),
            new ResourceCost(ResourceType.SteelIngot, 5)
        };

        public static readonly List<ResourceCost> RoostSingleCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 15),
            new ResourceCost(ResourceType.IronIngot, 5)
        };

        public static readonly List<ResourceCost> RoostBreederCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 20),
            new ResourceCost(ResourceType.IronIngot, 10)
        };

        public static readonly List<ResourceCost> RoostCollectorCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.SteelIngot, 15),
            new ResourceCost(ResourceType.Diamond, 5)
        };

        // --- AE2 Digital Storage & Passive Automation Recipes ---
        public static readonly List<ResourceCost> AEControllerCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.SteelIngot, 20),
            new ResourceCost(ResourceType.Diamond, 10),
            new ResourceCost(ResourceType.CopperIngot, 10)
        };

        public static readonly List<ResourceCost> AEDriveBayCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 15),
            new ResourceCost(ResourceType.SteelIngot, 10),
            new ResourceCost(ResourceType.Diamond, 5)
        };

        public static readonly List<ResourceCost> AETerminalCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 10),
            new ResourceCost(ResourceType.CopperIngot, 10),
            new ResourceCost(ResourceType.Diamond, 5)
        };

        public static readonly List<ResourceCost> AEImportBusCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 6),
            new ResourceCost(ResourceType.CopperIngot, 4)
        };

        public static readonly List<ResourceCost> AEExportBusCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.CopperIngot, 6),
            new ResourceCost(ResourceType.IronIngot, 4)
        };

        public static readonly List<ResourceCost> AEInterfaceCraftCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.SteelIngot, 8),
            new ResourceCost(ResourceType.Diamond, 4)
        };

        // --- Stockage Tab ---
        public static readonly List<ResourceCost> PetitCoffreCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 10)
        };

        // --- Énergie Tab ---
        public static readonly List<ResourceCost> CoalGenCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Stone, 15),
            new ResourceCost(ResourceType.Iron, 10)
        };

        public static readonly List<ResourceCost> SolarGenCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Copper, 10),
            new ResourceCost(ResourceType.Iron, 10),
            new ResourceCost(ResourceType.Diamond, 5)
        };

        public static readonly List<ResourceCost> WindGenCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Iron, 20),
            new ResourceCost(ResourceType.Wood, 15),
            new ResourceCost(ResourceType.Copper, 5)
        };

        public static readonly List<ResourceCost> WaterWheelCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 20),
            new ResourceCost(ResourceType.Stone, 10),
            new ResourceCost(ResourceType.Iron, 5)
        };

        [Header("Core References")]
        public InventorySystem inventory;
        public BuildPlacementController placementController;
        public PlayerMining playerMining;

        [Header("Top-Right HUD Button")]
        public Button openBuildButton;

        [Header("Build Overlay Panel")]
        public GameObject buildMenuPanel;
        public Button closeBuildButton;

        [Header("4 Category Tabs (0:Machine, 1:Automatisation, 2:Stockage, 3:Énergie)")]
        public Button[] tabButtons;
        public Image[] tabBackgrounds;
        public GameObject[] tabPages;

        [Header("Tab 0 — Machine")]
        public Text stationCostText;
        public Button placeStationButton;
        public Text placeStationButtonLabel;
        public Text furnaceCostText;
        public Button placeFurnaceButton;
        public Text placeFurnaceButtonLabel;
        public Text crusherCostText;
        public Button placeCrusherButton;
        public Text placeCrusherButtonLabel;

        [Header("Tab 1 — Automatisation (Flux Wireless + Create + Roost)")]
        public Text fluxPlugCostText;
        public Button placeFluxPlugButton;
        public Text placeFluxPlugButtonLabel;
        public Text fluxPointCostText;
        public Button placeFluxPointButton;
        public Text placeFluxPointButtonLabel;
        public Text fluxControllerCostText;
        public Button placeFluxControllerButton;
        public Text placeFluxControllerButtonLabel;
        public Text sawmillCostText;
        public Button placeSawmillButton;
        public Text placeSawmillButtonLabel;
        public Text roostSingleCostText;
        public Button placeRoostSingleButton;
        public Text placeRoostSingleButtonLabel;
        public Text roostBreederCostText;
        public Button placeRoostBreederButton;
        public Text placeRoostBreederButtonLabel;
        public Text roostCollectorCostText;
        public Button placeRoostCollectorButton;
        public Text placeRoostCollectorButtonLabel;
        public Text aeControllerCostText;
        public Button placeAEControllerButton;
        public Text placeAEControllerButtonLabel;
        public Text aeDriveBayCostText;
        public Button placeAEDriveBayButton;
        public Text placeAEDriveBayButtonLabel;
        public Text aeTerminalCostText;
        public Button placeAETerminalButton;
        public Text placeAETerminalButtonLabel;
        public Text aeImportBusCostText;
        public Button placeAEImportBusButton;
        public Text placeAEImportBusButtonLabel;
        public Text aeExportBusCostText;
        public Button placeAEExportBusButton;
        public Text placeAEExportBusButtonLabel;
        public Text aeInterfaceCostText;
        public Button placeAEInterfaceButton;
        public Text placeAEInterfaceButtonLabel;

        [Header("Tab 2 — Stockage")]
        public Text chestCostText;
        public Button placeChestButton;
        public Text placeChestButtonLabel;

        [Header("Tab 3 — Énergie")]
        public Text coalGenCostText;
        public Button placeCoalGenButton;
        public Text placeCoalGenButtonLabel;
        public Text solarGenCostText;
        public Button placeSolarGenButton;
        public Text placeSolarGenButtonLabel;
        public Text windGenCostText;
        public Button placeWindGenButton;
        public Text placeWindGenButtonLabel;
        public Text waterWheelCostText;
        public Button placeWaterWheelButton;
        public Text placeWaterWheelButtonLabel;

        public bool IsBuildMenuOpen => buildMenuPanel != null && buildMenuPanel.activeSelf;
        public int ActiveTabIndex { get; private set; } = 0;

        private static readonly Color TabActiveColor = new Color(0.98f, 0.72f, 0.14f, 1.0f);
        private static readonly Color TabIdleColor   = new Color(0.16f, 0.24f, 0.38f, 0.94f);
        private static readonly Color BtnReadyColor  = new Color(0.18f, 0.76f, 0.34f, 1.0f);
        private static readonly Color BtnLockedColor = new Color(0.32f, 0.35f, 0.42f, 0.85f);

        private void Awake()
        {
            ResolveReferences();
        }

        private void ResolveReferences()
        {
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (placementController == null) placementController = FindAnyObjectByType<BuildPlacementController>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();
        }

        private void Start()
        {
            ResolveReferences();

            if (openBuildButton != null) openBuildButton.onClick.AddListener(ToggleBuildMenu);
            if (closeBuildButton != null) closeBuildButton.onClick.AddListener(CloseBuildMenu);

            if (tabButtons != null)
            {
                for (int i = 0; i < tabButtons.Length; i++)
                {
                    int captured = i;
                    if (tabButtons[i] != null)
                        tabButtons[i].onClick.AddListener(() => OnTabChanged(captured));
                }
            }

            // Tab 0 — Machine
            if (placeStationButton != null) placeStationButton.onClick.AddListener(() => TryStartPlace(BuildableKind.UpgradeStation));
            if (placeFurnaceButton != null) placeFurnaceButton.onClick.AddListener(() => TryStartPlace(BuildableKind.ElectricFurnace));
            if (placeCrusherButton != null) placeCrusherButton.onClick.AddListener(() => TryStartPlace(BuildableKind.OreCrusher));

            // Tab 1 — Automatisation (Flux Wireless + Create + Roost)
            if (placeFluxPlugButton != null) placeFluxPlugButton.onClick.AddListener(() => TryStartPlace(BuildableKind.FluxPlug));
            if (placeFluxPointButton != null) placeFluxPointButton.onClick.AddListener(() => TryStartPlace(BuildableKind.FluxPoint));
            if (placeFluxControllerButton != null) placeFluxControllerButton.onClick.AddListener(() => TryStartPlace(BuildableKind.FluxController));
            if (placeSawmillButton != null) placeSawmillButton.onClick.AddListener(() => TryStartPlace(BuildableKind.AutoSawmill));
            if (placeRoostSingleButton != null) placeRoostSingleButton.onClick.AddListener(() => TryStartPlace(BuildableKind.RoostSingle));
            if (placeRoostBreederButton != null) placeRoostBreederButton.onClick.AddListener(() => TryStartPlace(BuildableKind.RoostBreeder));
            if (placeRoostCollectorButton != null) placeRoostCollectorButton.onClick.AddListener(() => TryStartPlace(BuildableKind.RoostCollector));
            if (placeAEControllerButton != null) placeAEControllerButton.onClick.AddListener(() => TryStartPlace(BuildableKind.AEController));
            if (placeAEDriveBayButton != null) placeAEDriveBayButton.onClick.AddListener(() => TryStartPlace(BuildableKind.AEDriveBay));
            if (placeAETerminalButton != null) placeAETerminalButton.onClick.AddListener(() => TryStartPlace(BuildableKind.AETerminal));
            if (placeAEImportBusButton != null) placeAEImportBusButton.onClick.AddListener(() => TryStartPlace(BuildableKind.AEImportBus));
            if (placeAEExportBusButton != null) placeAEExportBusButton.onClick.AddListener(() => TryStartPlace(BuildableKind.AEExportBus));
            if (placeAEInterfaceButton != null) placeAEInterfaceButton.onClick.AddListener(() => TryStartPlace(BuildableKind.AEInterfaceCraft));

            // Tab 2 — Stockage
            if (placeChestButton != null) placeChestButton.onClick.AddListener(() => TryStartPlace(BuildableKind.SmallChest));

            // Tab 3 — Énergie
            if (placeCoalGenButton != null) placeCoalGenButton.onClick.AddListener(() => TryStartPlace(BuildableKind.CoalGenerator));
            if (placeSolarGenButton != null) placeSolarGenButton.onClick.AddListener(() => TryStartPlace(BuildableKind.SolarGenerator));
            if (placeWindGenButton != null) placeWindGenButton.onClick.AddListener(() => TryStartPlace(BuildableKind.WindGenerator));
            if (placeWaterWheelButton != null) placeWaterWheelButton.onClick.AddListener(() => TryStartPlace(BuildableKind.WaterWheel));

            if (inventory != null) inventory.OnInventoryChanged += RefreshUI;
            if (buildMenuPanel != null) buildMenuPanel.SetActive(false);
            OnTabChanged(0);
        }

        private void OnDestroy()
        {
            if (inventory != null) inventory.OnInventoryChanged -= RefreshUI;
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.bKey.wasPressedThisFrame)
            {
                if (placementController != null && placementController.IsPlacing)
                    placementController.CancelPlacement();
                ToggleBuildMenu();
            }
            else if (IsBuildMenuOpen && kb.escapeKey.wasPressedThisFrame)
            {
                CloseBuildMenu();
            }
        }

        public void ToggleBuildMenu()
        {
            if (IsBuildMenuOpen) CloseBuildMenu();
            else OpenBuildMenu();
        }

        public void OpenBuildMenu()
        {
            ResolveReferences();
            if (buildMenuPanel == null) return;
            if (placementController != null && placementController.IsPlacing)
                placementController.CancelPlacement();

            SkillTreeManager.CloseAllMenusExcept(this);
            buildMenuPanel.SetActive(true);
            RefreshUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void CloseBuildMenu()
        {
            if (buildMenuPanel == null || !buildMenuPanel.activeSelf) return;
            buildMenuPanel.SetActive(false);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void SelectTab(int index) => OnTabChanged(index);

        public void OnTabChanged(int index)
        {
            ResolveReferences();
            if (tabPages == null || index < 0 || index >= tabPages.Length) return;
            ActiveTabIndex = index;

            for (int i = 0; i < tabPages.Length; i++)
            {
                if (tabPages[i] != null) tabPages[i].SetActive(i == index);
                if (tabBackgrounds != null && i < tabBackgrounds.Length && tabBackgrounds[i] != null)
                    tabBackgrounds[i].color = i == index ? TabActiveColor : TabIdleColor;
            }
            RefreshUI();
        }

        public static List<ResourceCost> GetCostsForBuildable(BuildableKind kind)
        {
            switch (kind)
            {
                case BuildableKind.UpgradeStation:  return UpgradeStationCosts;
                case BuildableKind.ElectricFurnace: return ElectricFurnaceCosts;
                case BuildableKind.OreCrusher:      return OreCrusherCosts;
                case BuildableKind.SmallChest:      return PetitCoffreCosts;
                case BuildableKind.CoalGenerator:   return CoalGenCosts;
                case BuildableKind.SolarGenerator:  return SolarGenCosts;
                case BuildableKind.WindGenerator:   return WindGenCosts;
                case BuildableKind.WaterWheel:      return WaterWheelCosts;
                case BuildableKind.AutoSawmill:     return AutoSawmillCosts;
                case BuildableKind.RoostSingle:     return RoostSingleCosts;
                case BuildableKind.RoostBreeder:    return RoostBreederCosts;
                case BuildableKind.RoostCollector:  return RoostCollectorCosts;
                case BuildableKind.FluxPlug:        return FluxPlugCosts;
                case BuildableKind.FluxPoint:       return FluxPointCosts;
                case BuildableKind.FluxController:   return FluxControllerCosts;
                case BuildableKind.AEController:     return AEControllerCosts;
                case BuildableKind.AEDriveBay:       return AEDriveBayCosts;
                case BuildableKind.AETerminal:       return AETerminalCosts;
                case BuildableKind.AEImportBus:      return AEImportBusCosts;
                case BuildableKind.AEExportBus:      return AEExportBusCosts;
                case BuildableKind.AEInterfaceCraft: return AEInterfaceCraftCosts;
                default:                             return PetitCoffreCosts;
            }
        }

        public bool TryStartPlaceUpgradeStation() => TryStartPlace(BuildableKind.UpgradeStation);
        public bool TryStartPlaceChest()          => TryStartPlace(BuildableKind.SmallChest);

        public bool TryStartPlace(BuildableKind kind)
        {
            ResolveReferences();
            if (inventory == null || placementController == null) return false;
            var costs = GetCostsForBuildable(kind);
            if (!inventory.HasResources(costs))
            {
                if (playerMining != null) playerMining.ShowExternalToast("Ressources insuffisantes !", new Color(1f, 0.35f, 0.28f));
                RefreshUI();
                return false;
            }
            CloseBuildMenu();
            return placementController.BeginPlacement(kind);
        }

        public void RefreshUI()
        {
            ResolveReferences();
            if (inventory == null) return;

            // Tab 0 — Machine
            UpdateBuildableTile(UpgradeStationCosts, stationCostText, placeStationButton, placeStationButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(ElectricFurnaceCosts, furnaceCostText, placeFurnaceButton, placeFurnaceButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(OreCrusherCosts, crusherCostText, placeCrusherButton, placeCrusherButtonLabel, "CONSTRUIRE");

            // Tab 1 — Automatisation (Flux Wireless + Create Sawmill + Chickens/Roost)
            UpdateBuildableTile(FluxPlugCosts, fluxPlugCostText, placeFluxPlugButton, placeFluxPlugButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(FluxPointCosts, fluxPointCostText, placeFluxPointButton, placeFluxPointButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(FluxControllerCosts, fluxControllerCostText, placeFluxControllerButton, placeFluxControllerButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(AutoSawmillCosts, sawmillCostText, placeSawmillButton, placeSawmillButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(RoostSingleCosts, roostSingleCostText, placeRoostSingleButton, placeRoostSingleButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(RoostBreederCosts, roostBreederCostText, placeRoostBreederButton, placeRoostBreederButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(RoostCollectorCosts, roostCollectorCostText, placeRoostCollectorButton, placeRoostCollectorButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(AEControllerCosts, aeControllerCostText, placeAEControllerButton, placeAEControllerButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(AEDriveBayCosts, aeDriveBayCostText, placeAEDriveBayButton, placeAEDriveBayButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(AETerminalCosts, aeTerminalCostText, placeAETerminalButton, placeAETerminalButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(AEImportBusCosts, aeImportBusCostText, placeAEImportBusButton, placeAEImportBusButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(AEExportBusCosts, aeExportBusCostText, placeAEExportBusButton, placeAEExportBusButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(AEInterfaceCraftCosts, aeInterfaceCostText, placeAEInterfaceButton, placeAEInterfaceButtonLabel, "CONSTRUIRE");

            // Tab 2 — Stockage
            UpdateBuildableTile(PetitCoffreCosts, chestCostText, placeChestButton, placeChestButtonLabel, "CONSTRUIRE", "  •  6 cases");

            // Tab 3 — Énergie
            UpdateBuildableTile(CoalGenCosts, coalGenCostText, placeCoalGenButton, placeCoalGenButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(SolarGenCosts, solarGenCostText, placeSolarGenButton, placeSolarGenButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(WindGenCosts, windGenCostText, placeWindGenButton, placeWindGenButtonLabel, "CONSTRUIRE");
            UpdateBuildableTile(WaterWheelCosts, waterWheelCostText, placeWaterWheelButton, placeWaterWheelButtonLabel, "CONSTRUIRE");
        }

        private void UpdateBuildableTile(List<ResourceCost> costs, Text costText, Button btn, Text btnLabel, string readyText, string suffix = "")
        {
            bool canAfford = inventory.HasResources(costs);
            if (costText != null) costText.text = FormatCostLine(costs) + suffix;
            if (btn != null)
            {
                btn.interactable = canAfford;
                var img = btn.GetComponent<Image>();
                if (img != null) img.color = canAfford ? BtnReadyColor : BtnLockedColor;
            }
            if (btnLabel != null)
                btnLabel.text = canAfford ? readyText : "RESSOURCES MANQUANTES";
        }

        private string FormatCostLine(List<ResourceCost> costs)
        {
            if (costs == null || costs.Count == 0) return "";
            var parts = new string[costs.Count];
            for (int i = 0; i < costs.Count; i++)
            {
                var c = costs[i];
                int owned = inventory.GetResourceCount(c.resourceType);
                string hex = owned >= c.amount ? "#6DFF7C" : "#FF6E64";
                parts[i] = $"<color={hex}>{owned}/{c.amount} {ResourceNode.GetMaterialDisplayName(c.resourceType)}</color>";
            }
            return string.Join("  +  ", parts);
        }
    }
}
