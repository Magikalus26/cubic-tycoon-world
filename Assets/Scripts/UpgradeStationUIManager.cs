using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Dedicated UI opened when interacting with a placed Upgrade_Station.
    /// Allows crafting the 3 equipable Chest Upgrade Cards directly into the player's inventory
    /// using unified InventorySystem.HasResources / ConsumeResources.
    /// </summary>
    public class UpgradeStationUIManager : MonoBehaviour
    {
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

        public static readonly List<ResourceCost> WrenchCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Iron, 5),
            new ResourceCost(ResourceType.Copper, 3)
        };

        public static readonly List<ResourceCost> ChickenWoodEggCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Wood, 10)
        };

        public static readonly List<ResourceCost> ChickenStoneEggCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Stone, 15)
        };

        [Header("Core References")]
        public InventorySystem inventory;
        public PlayerMining playerMining;

        [Header("Station Overlay Panel")]
        public GameObject stationPanelRoot;
        public Button closeButton;

        [Header("3 Upgrade Card Tiles + Wrench Tile")]
        public Text cardCopperCostText;
        public Button craftCardCopperButton;
        public Text cardIronCostText;
        public Button craftCardIronButton;
        public Text cardDiamondCostText;
        public Button craftCardDiamondButton;
        public Text wrenchCostText;
        public Button craftWrenchButton;
        public Text eggWoodCostText;
        public Button craftEggWoodButton;
        public Text eggStoneCostText;
        public Button craftEggStoneButton;

        public bool IsStationUIOpen => stationPanelRoot != null && stationPanelRoot.activeSelf;

        private AudioSource _audioSource;
        private AudioClip _craftClip;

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
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();
        }

        private void Start()
        {
            ResolveReferences();
            if (closeButton != null) closeButton.onClick.AddListener(CloseStation);
            if (craftCardCopperButton != null) craftCardCopperButton.onClick.AddListener(() => TryCraftCard(ResourceType.CardCopper));
            if (craftCardIronButton != null) craftCardIronButton.onClick.AddListener(() => TryCraftCard(ResourceType.CardIron));
            if (craftCardDiamondButton != null) craftCardDiamondButton.onClick.AddListener(() => TryCraftCard(ResourceType.CardDiamond));
            if (craftWrenchButton != null) craftWrenchButton.onClick.AddListener(() => TryCraftCard(ResourceType.Wrench));
            if (craftEggWoodButton != null) craftEggWoodButton.onClick.AddListener(() => TryCraftCard(ResourceType.ChickenWood));
            if (craftEggStoneButton != null) craftEggStoneButton.onClick.AddListener(() => TryCraftCard(ResourceType.ChickenStone));

            if (inventory != null) inventory.OnInventoryChanged += RefreshUI;
            if (stationPanelRoot != null) stationPanelRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            if (inventory != null) inventory.OnInventoryChanged -= RefreshUI;
        }

        private void Update()
        {
            if (!IsStationUIOpen) return;
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
                CloseStation();
        }

        public void OpenStation()
        {
            ResolveReferences();
            if (stationPanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            stationPanelRoot.SetActive(true);
            RefreshUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void CloseStation()
        {
            if (stationPanelRoot == null || !stationPanelRoot.activeSelf) return;
            stationPanelRoot.SetActive(false);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public static List<ResourceCost> GetCardCosts(ResourceType cardType)
        {
            switch (cardType)
            {
                case ResourceType.CardCopper:  return CardCopperCosts;
                case ResourceType.CardIron:    return CardIronCosts;
                case ResourceType.CardDiamond:  return CardDiamondCosts;
                case ResourceType.Wrench:       return WrenchCosts;
                case ResourceType.ChickenWood:  return ChickenWoodEggCosts;
                case ResourceType.ChickenStone: return ChickenStoneEggCosts;
                default:                        return CardCopperCosts;
            }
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

            SaveSystem.RequestImmediateSave();
            RefreshUI();
            return true;
        }

        public void RefreshUI()
        {
            ResolveReferences();
            if (inventory == null) return;

            UpdateCardTile(CardCopperCosts, cardCopperCostText, craftCardCopperButton);
            UpdateCardTile(CardIronCosts, cardIronCostText, craftCardIronButton);
            UpdateCardTile(CardDiamondCosts, cardDiamondCostText, craftCardDiamondButton);
            UpdateCardTile(WrenchCosts, wrenchCostText, craftWrenchButton);
            UpdateCardTile(ChickenWoodEggCosts, eggWoodCostText, craftEggWoodButton);
            UpdateCardTile(ChickenStoneEggCosts, eggStoneCostText, craftEggStoneButton);
        }

        private void UpdateCardTile(List<ResourceCost> costs, Text costLabel, Button btn)
        {
            bool canCraft = inventory.HasResources(costs);

            if (costLabel != null && costs != null && costs.Count > 0)
            {
                var parts = new string[costs.Count];
                for (int i = 0; i < costs.Count; i++)
                {
                    var c = costs[i];
                    int h = inventory.GetResourceCount(c.resourceType);
                    string hex = h >= c.amount ? "#6DFF7C" : "#FF6E64";
                    parts[i] = $"<color={hex}>{h}/{c.amount} {ResourceNode.GetMaterialDisplayName(c.resourceType)}</color>";
                }
                costLabel.text = string.Join("  +  ", parts);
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
            var clip = AudioClip.Create("StationCraftChime", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
