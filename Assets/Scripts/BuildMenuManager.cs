using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Top-right BUILD HUD button (B shortcut) and 5-category Build Menu:
    /// 0: Machine (Bientôt disponible — unified ResourceCost ready)
    /// 1: Automatisation (Bientôt disponible — unified ResourceCost ready)
    /// 2: Stockage -> Petit Coffre (6 slots, ResourceType.Wood x10) -> starts Ghost Placement mode
    /// 3: Énergie (Bientôt disponible — unified ResourceCost ready)
    /// 4: Amélioration -> 3 equipable Chest Upgrade Cards (Cuivre, Fer, Diamant) crafted into player inventory.
    /// All checks & deductions strictly use InventorySystem.GetResourceCount / HasResources / ConsumeResources.
    /// </summary>
    public class BuildMenuManager : MonoBehaviour
    {
        public static readonly List<ResourceCost> PetitCoffreCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 10)
        };

        public static readonly List<ResourceCost> CardCopperCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Copper, 10),
            new ResourceCost(ResourceType.Wood, 5)
        };

        public static readonly List<ResourceCost> CardIronCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Iron, 15),
            new ResourceCost(ResourceType.Copper, 5)
        };

        public static readonly List<ResourceCost> CardDiamondCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Diamond, 10),
            new ResourceCost(ResourceType.Iron, 10)
        };

        // Placeholder recipe lists for future tabs (all using the exact same unified ResourceCost structure)
        public static readonly List<ResourceCost> MachinePlaceholderCosts = new List<ResourceCost>();
        public static readonly List<ResourceCost> AutomationPlaceholderCosts = new List<ResourceCost>();
        public static readonly List<ResourceCost> EnergyPlaceholderCosts = new List<ResourceCost>();

        [Header("Core References")]
        public InventorySystem inventory;
        public BuildPlacementController placementController;
        public PlayerMining playerMining;

        [Header("Top-Right HUD Button")]
        public Button openBuildButton;

        [Header("Build Overlay Panel")]
        public GameObject buildMenuPanel;
        public Button closeBuildButton;

        [Header("5 Category Tabs (0:Machine, 1:Auto, 2:Stockage, 3:Énergie, 4:Amélioration)")]
        public Button[] tabButtons;
        public Image[] tabBackgrounds;
        public GameObject[] tabPages;

        [Header("Stockage Tab: Petit Coffre (10 Bois)")]
        public Text chestCostText;
        public Button placeChestButton;
        public Text placeChestButtonLabel;

        [Header("Amélioration Tab: 3 Upgrade Cards")]
        public Text cardCopperCostText;
        public Button craftCardCopperButton;
        public Text cardIronCostText;
        public Button craftCardIronButton;
        public Text cardDiamondCostText;
        public Button craftCardDiamondButton;

        public bool IsBuildMenuOpen => buildMenuPanel != null && buildMenuPanel.activeSelf;
        public int ActiveTabIndex { get; private set; } = 2; // Stockage by default

        private AudioSource _audioSource;
        private AudioClip _craftClip;

        private static readonly Color TabActiveColor = new Color(0.98f, 0.72f, 0.14f, 1.0f);
        private static readonly Color TabIdleColor   = new Color(0.16f, 0.24f, 0.38f, 0.94f);
        private static readonly Color BtnReadyColor  = new Color(0.18f, 0.76f, 0.34f, 1.0f);
        private static readonly Color BtnLockedColor = new Color(0.32f, 0.35f, 0.42f, 0.85f);

        private void Awake()
        {
            ResolveReferences();

            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.65f;
            _craftClip = CreateCraftChimeClip();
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

            if (placeChestButton != null) placeChestButton.onClick.AddListener(() => TryStartPlaceChest());
            if (craftCardCopperButton != null) craftCardCopperButton.onClick.AddListener(() => TryCraftCard(ResourceType.CardCopper));
            if (craftCardIronButton != null) craftCardIronButton.onClick.AddListener(() => TryCraftCard(ResourceType.CardIron));
            if (craftCardDiamondButton != null) craftCardDiamondButton.onClick.AddListener(() => TryCraftCard(ResourceType.CardDiamond));

            if (inventory != null) inventory.OnInventoryChanged += RefreshUI;
            if (buildMenuPanel != null) buildMenuPanel.SetActive(false);
            OnTabChanged(2); // Stockage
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

        public static List<ResourceCost> GetCardCosts(ResourceType cardType)
        {
            switch (cardType)
            {
                case ResourceType.CardCopper:  return CardCopperCosts;
                case ResourceType.CardIron:    return CardIronCosts;
                case ResourceType.CardDiamond: return CardDiamondCosts;
                default:                       return CardCopperCosts;
            }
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
            return placementController.BeginChestPlacement();
        }

        public bool TryCraftCard(ResourceType cardType)
        {
            ResolveReferences();
            if (inventory == null) return false;

            List<ResourceCost> costs = GetCardCosts(cardType);
            if (!inventory.HasResources(costs))
            {
                if (playerMining != null) playerMining.ShowExternalToast("Ressources insuffisantes !", new Color(1f, 0.35f, 0.28f));
                RefreshUI();
                return false;
            }

            if (!inventory.CanAddResource(cardType))
            {
                if (playerMining != null) playerMining.NotifyInventoryFull();
                return false;
            }

            if (!inventory.ConsumeResources(costs))
                return false;

            inventory.TryAddResource(cardType, 1);

            if (_audioSource != null && _craftClip != null)
                _audioSource.PlayOneShot(_craftClip, 0.8f);

            if (playerMining != null)
                playerMining.ShowExternalToast($"+1 {ResourceNode.GetMaterialDisplayName(cardType)} !", new Color(0.45f, 0.96f, 1.0f));

            RefreshUI();
            return true;
        }

        public void RefreshUI()
        {
            ResolveReferences();
            if (inventory == null) return;

            // 1. Tab Stockage: Petit Coffre (ResourceType.Wood = 10)
            int woodCount = inventory.GetResourceCount(ResourceType.Wood);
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

            // 2. Tab Amélioration: 3 Upgrade Cards (strictly using HasResources & GetResourceCount)
            UpdateCardButton(CardCopperCosts, cardCopperCostText, craftCardCopperButton);
            UpdateCardButton(CardIronCosts, cardIronCostText, craftCardIronButton);
            UpdateCardButton(CardDiamondCosts, cardDiamondCostText, craftCardDiamondButton);
        }

        private void UpdateCardButton(List<ResourceCost> costs, Text costLabel, Button btn)
        {
            bool canCraft = inventory.HasResources(costs);

            if (costLabel != null && costs != null && costs.Count >= 2)
            {
                var c1 = costs[0];
                var c2 = costs[1];
                int h1 = inventory.GetResourceCount(c1.resourceType);
                int h2 = inventory.GetResourceCount(c2.resourceType);
                string hex1 = h1 >= c1.amount ? "#6DFF7C" : "#FF6E64";
                string hex2 = h2 >= c2.amount ? "#6DFF7C" : "#FF6E64";
                costLabel.text = $"<color={hex1}>{h1}/{c1.amount} {ResourceNode.GetMaterialDisplayName(c1.resourceType)}</color>   +   <color={hex2}>{h2}/{c2.amount} {ResourceNode.GetMaterialDisplayName(c2.resourceType)}</color>";
            }

            if (btn != null)
            {
                btn.interactable = canCraft;
                var img = btn.GetComponent<Image>();
                if (img != null) img.color = canCraft ? BtnReadyColor : BtnLockedColor;
            }
        }

        private static AudioClip CreateCraftChimeClip()
        {
            const int sr = 22050;
            int len = Mathf.RoundToInt(sr * 0.28f);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float f = t < 0.11f ? 587.33f : 880f;
                float env = Mathf.Exp(-t * 10f);
                data[i] = Mathf.Sin(2f * Mathf.PI * f * t) * env * 0.45f;
            }
            var clip = AudioClip.Create("CraftChime", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
