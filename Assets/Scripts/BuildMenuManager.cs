using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Top-right BUILD HUD button (B shortcut) and clean 4-category Build Menu:
    /// 0: Machine -> Station d'Amélioration (15 Bois + 5 Pierre)
    /// 1: Automatisation -> Bientôt disponible
    /// 2: Stockage -> Petit Coffre (6 slots, 10 Bois)
    /// 3: Énergie -> Bientôt disponible
    /// (Chest Upgrade Cards are now crafted physically at a placed Upgrade_Station!)
    /// </summary>
    public class BuildMenuManager : MonoBehaviour
    {
        public static readonly List<ResourceCost> UpgradeStationCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 15),
            new ResourceCost(ResourceType.Stone, 5)
        };

        public static readonly List<ResourceCost> PetitCoffreCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 10)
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

        [Header("Machine Tab: Station d'Amélioration (15 Bois + 5 Pierre)")]
        public Text stationCostText;
        public Button placeStationButton;
        public Text placeStationButtonLabel;

        [Header("Stockage Tab: Petit Coffre (10 Bois)")]
        public Text chestCostText;
        public Button placeChestButton;
        public Text placeChestButtonLabel;

        public bool IsBuildMenuOpen => buildMenuPanel != null && buildMenuPanel.activeSelf;
        public int ActiveTabIndex { get; private set; } = 0; // Machine tab by default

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

            if (placeStationButton != null) placeStationButton.onClick.AddListener(() => TryStartPlaceUpgradeStation());
            if (placeChestButton != null) placeChestButton.onClick.AddListener(() => TryStartPlaceChest());

            if (inventory != null) inventory.OnInventoryChanged += RefreshUI;
            if (buildMenuPanel != null) buildMenuPanel.SetActive(false);
            OnTabChanged(0); // Machine tab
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

        public bool TryStartPlaceUpgradeStation()
        {
            ResolveReferences();
            if (inventory == null || placementController == null) return false;
            if (!inventory.HasResources(UpgradeStationCosts))
            {
                if (playerMining != null) playerMining.ShowExternalToast("Il faut 15 Bois + 5 Pierre !", new Color(1f, 0.35f, 0.28f));
                RefreshUI();
                return false;
            }
            CloseBuildMenu();
            return placementController.BeginPlacement(BuildableKind.UpgradeStation);
        }

        public bool TryStartPlaceChest()
        {
            ResolveReferences();
            if (inventory == null || placementController == null) return false;
            if (!inventory.HasResources(PetitCoffreCosts))
            {
                if (playerMining != null) playerMining.ShowExternalToast("Il faut 10 Bois !", new Color(1f, 0.35f, 0.28f));
                RefreshUI();
                return false;
            }
            CloseBuildMenu();
            return placementController.BeginPlacement(BuildableKind.SmallChest);
        }

        public void RefreshUI()
        {
            ResolveReferences();
            if (inventory == null) return;

            // 1. Machine Tab: Station d'Amélioration (15 Bois + 5 Pierre)
            int woodCount = inventory.GetResourceCount(ResourceType.Wood);
            int stoneCount = inventory.GetResourceCount(ResourceType.Stone);
            bool canBuildStation = inventory.HasResources(UpgradeStationCosts);
            if (stationCostText != null)
            {
                string wHex = woodCount >= 15 ? "#6DFF7C" : "#FF6E64";
                string sHex = stoneCount >= 5 ? "#6DFF7C" : "#FF6E64";
                stationCostText.text = $"Coût : <color={wHex}>{woodCount}/15 Bois</color>  +  <color={sHex}>{stoneCount}/5 Pierre</color>";
            }
            if (placeStationButton != null)
            {
                placeStationButton.interactable = canBuildStation;
                var img = placeStationButton.GetComponent<Image>();
                if (img != null) img.color = canBuildStation ? BtnReadyColor : BtnLockedColor;
            }
            if (placeStationButtonLabel != null)
                placeStationButtonLabel.text = canBuildStation ? "CONSTRUIRE" : "15 BOIS + 5 PIERRE";

            // 2. Stockage Tab: Petit Coffre (10 Bois)
            bool canBuildChest = inventory.HasResources(PetitCoffreCosts);
            if (chestCostText != null)
            {
                string cHex = canBuildChest ? "#6DFF7C" : "#FF6E64";
                chestCostText.text = $"Coût : <color={cHex}>{woodCount}/10 Bois</color>  •  Capacité : 6 cases";
            }
            if (placeChestButton != null)
            {
                placeChestButton.interactable = canBuildChest;
                var img = placeChestButton.GetComponent<Image>();
                if (img != null) img.color = canBuildChest ? BtnReadyColor : BtnLockedColor;
            }
            if (placeChestButtonLabel != null)
                placeChestButtonLabel.text = canBuildChest ? "CONSTRUIRE" : "10 BOIS REQUIS";
        }
    }
}
