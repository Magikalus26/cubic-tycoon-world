using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Dedicated 3-Tab Upgrade Station UI:
    /// - Tab 0 (Coffres)    : 3 Chest Upgrade Cards (Copper, Iron, Diamond)
    /// - Tab 1 (Disques AE) : 21 3D Storage Disks (7 tiers 1K->64K x 3 categories Items/Fluides/Énergie,
    ///                        each tier upgrading 2x previous disk + Steel/Copper/Diamond ingots!)
    /// - Tab 2 (Machines)   : Starter Chicken Eggs (Wood, Stone) & future machine upgrades
    /// </summary>
    public class UpgradeStationUIManager : MonoBehaviour
    {
        public static readonly List<ResourceCost> CardCopperCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.CopperIngot, 10),
            new ResourceCost(ResourceType.Wood, 5)
        };

        public static readonly List<ResourceCost> CardIronCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.IronIngot, 15),
            new ResourceCost(ResourceType.CopperIngot, 5)
        };

        public static readonly List<ResourceCost> CardDiamondCosts = new List<ResourceCost>
        {
            new ResourceCost(ResourceType.Diamond, 10),
            new ResourceCost(ResourceType.IronIngot, 10)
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

        [Header("3 Category Tabs (0:Coffres, 1:Disques AE, 2:Machines)")]
        public Button[] tabButtons;
        public Image[] tabBackgrounds;
        public GameObject[] tabPages;

        [Header("Tab 0 — Chest Upgrade Cards")]
        public Text cardCopperCostText;
        public Button craftCardCopperButton;
        public Text cardIronCostText;
        public Button craftCardIronButton;
        public Text cardDiamondCostText;
        public Button craftCardDiamondButton;

        [Header("Tab 1 — Disques AE (3 Categories x 7 Tiers 1K..64K)")]
        public Button[] diskCategoryButtons;     // 0:Items, 1:Fluides, 2:Énergie
        public Image[] diskCategoryBackgrounds;
        public Image[] diskTierIcons;            // 7
        public Text[] diskTierTitles;            // 7
        public Text[] diskTierCostTexts;         // 7
        public Button[] diskTierCraftButtons;    // 7

        [Header("Tab 2 — Machines & Starter Eggs")]
        public Text eggWoodCostText;
        public Button craftEggWoodButton;
        public Text eggStoneCostText;
        public Button craftEggStoneButton;

        public bool IsStationUIOpen => stationPanelRoot != null && stationPanelRoot.activeSelf;
        public int ActiveTabIndex { get; private set; } = 0;
        public AECellCategory ActiveDiskCategory { get; private set; } = AECellCategory.Items;

        private AudioSource _audioSource;
        private AudioClip _craftClip;

        private static readonly Color TabActiveCol   = new Color(0.16f, 0.78f, 0.96f, 1.0f);
        private static readonly Color TabIdleCol     = new Color(0.14f, 0.20f, 0.32f, 0.95f);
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

            if (tabButtons != null)
            {
                for (int i = 0; i < tabButtons.Length; i++)
                {
                    int idx = i;
                    if (tabButtons[i] != null) tabButtons[i].onClick.AddListener(() => SelectTab(idx));
                }
            }

            if (diskCategoryButtons != null)
            {
                for (int i = 0; i < diskCategoryButtons.Length; i++)
                {
                    int c = i;
                    if (diskCategoryButtons[i] != null)
                        diskCategoryButtons[i].onClick.AddListener(() => SelectDiskCategory((AECellCategory)c));
                }
            }

            if (diskTierCraftButtons != null)
            {
                for (int i = 0; i < diskTierCraftButtons.Length; i++)
                {
                    int tierIdx = i;
                    if (diskTierCraftButtons[i] != null)
                        diskTierCraftButtons[i].onClick.AddListener(() => TryCraftDisk(ActiveDiskCategory, (AECellTier)tierIdx));
                }
            }

            if (craftCardCopperButton != null) craftCardCopperButton.onClick.AddListener(() => TryCraftCard(ResourceType.CardCopper));
            if (craftCardIronButton != null) craftCardIronButton.onClick.AddListener(() => TryCraftCard(ResourceType.CardIron));
            if (craftCardDiamondButton != null) craftCardDiamondButton.onClick.AddListener(() => TryCraftCard(ResourceType.CardDiamond));
            if (craftEggWoodButton != null) craftEggWoodButton.onClick.AddListener(() => TryCraftCard(ResourceType.ChickenWood));
            if (craftEggStoneButton != null) craftEggStoneButton.onClick.AddListener(() => TryCraftCard(ResourceType.ChickenStone));

            if (inventory != null) inventory.OnInventoryChanged += RefreshUI;
            if (stationPanelRoot != null) stationPanelRoot.SetActive(false);
            SelectTab(0);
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

        public void SelectTab(int index)
        {
            if (tabPages == null || index < 0 || index >= tabPages.Length) return;
            ActiveTabIndex = index;
            for (int i = 0; i < tabPages.Length; i++)
            {
                if (tabPages[i] != null) tabPages[i].SetActive(i == index);
                if (tabBackgrounds != null && i < tabBackgrounds.Length && tabBackgrounds[i] != null)
                    tabBackgrounds[i].color = i == index ? TabActiveCol : TabIdleCol;
            }
            RefreshUI();
        }

        public void SelectDiskCategory(AECellCategory cat)
        {
            ActiveDiskCategory = cat;
            RefreshUI();
        }

        public static List<ResourceCost> GetCardCosts(ResourceType cardType)
        {
            if (ResourceNode.IsAEDisk(cardType, out AECellCategory cat, out AECellTier tier))
                return GetDiskCosts(cat, tier);

            switch (cardType)
            {
                case ResourceType.CardCopper:   return CardCopperCosts;
                case ResourceType.CardIron:     return CardIronCosts;
                case ResourceType.CardDiamond:  return CardDiamondCosts;
                case ResourceType.ChickenWood:  return ChickenWoodEggCosts;
                case ResourceType.ChickenStone: return ChickenStoneEggCosts;
                default:                        return CardCopperCosts;
            }
        }

        /// <summary>
        /// Progressive 7-tier Disk Crafting Recipes (1K -> 4K -> 8K -> 12K -> 16K -> 32K -> 64K):
        /// Every tier above 1K consumes 2x previous-tier disks + Steel/Copper/Diamond ingots!
        /// </summary>
        public static List<ResourceCost> GetDiskCosts(AECellCategory cat, AECellTier tier)
        {
            var list = new List<ResourceCost>(3);
            if (tier == AECellTier.T1K)
            {
                list.Add(new ResourceCost(ResourceType.IronIngot, 4));
                if (cat == AECellCategory.Items)       list.Add(new ResourceCost(ResourceType.CopperIngot, 4));
                else if (cat == AECellCategory.Fluids) list.Add(new ResourceCost(ResourceType.SteelIngot, 2));
                else                                   list.Add(new ResourceCost(ResourceType.Diamond, 2));
                return list;
            }

            ResourceType prevDisk = StorageCellData.GetDiskResourceType(cat, (AECellTier)((int)tier - 1));
            list.Add(new ResourceCost(prevDisk, 2));

            switch (tier)
            {
                case AECellTier.T4K:
                    list.Add(new ResourceCost(ResourceType.SteelIngot, 4));
                    break;
                case AECellTier.T8K:
                    list.Add(new ResourceCost(ResourceType.SteelIngot, 6));
                    list.Add(new ResourceCost(ResourceType.CopperIngot, 4));
                    break;
                case AECellTier.T12K:
                    list.Add(new ResourceCost(ResourceType.SteelIngot, 8));
                    list.Add(new ResourceCost(ResourceType.Diamond, 2));
                    break;
                case AECellTier.T16K:
                    list.Add(new ResourceCost(ResourceType.SteelIngot, 10));
                    list.Add(new ResourceCost(ResourceType.Diamond, 4));
                    break;
                case AECellTier.T32K:
                    list.Add(new ResourceCost(ResourceType.SteelIngot, 14));
                    list.Add(new ResourceCost(ResourceType.Diamond, 6));
                    break;
                case AECellTier.T64K:
                    list.Add(new ResourceCost(ResourceType.SteelIngot, 20));
                    list.Add(new ResourceCost(ResourceType.Diamond, 10));
                    break;
            }
            return list;
        }

        public bool TryCraftDisk(AECellCategory cat, AECellTier tier)
        {
            return TryCraftCard(StorageCellData.GetDiskResourceType(cat, tier));
        }

        public bool TryCraftCard(ResourceType itemType)
        {
            ResolveReferences();
            if (inventory == null) return false;

            List<ResourceCost> costs = GetCardCosts(itemType);
            if (!inventory.HasResources(costs))
            {
                if (playerMining != null) playerMining.ShowExternalToast("Ressources insuffisantes !", new Color(1f, 0.35f, 0.28f));
                RefreshUI();
                return false;
            }

            // Note: upgrading 2 disks -> 1 disk frees slots when consumed, so consume first if upgrading a disk!
            bool isDisk = ResourceNode.IsAEDisk(itemType, out _, out _);
            if (!isDisk && !inventory.CanAddResource(itemType))
            {
                if (playerMining != null) playerMining.NotifyInventoryFull();
                return false;
            }

            if (!inventory.ConsumeResources(costs))
                return false;

            if (!inventory.TryAddResource(itemType, 1))
            {
                if (playerMining != null) playerMining.NotifyInventoryFull();
                return false;
            }

            if (_audioSource != null && _craftClip != null)
                _audioSource.PlayOneShot(_craftClip, 0.8f);

            if (playerMining != null)
                playerMining.ShowExternalToast($"+1 {ResourceNode.GetMaterialDisplayName(itemType)} !", new Color(0.45f, 0.96f, 1.0f));

            SaveSystem.RequestImmediateSave();
            RefreshUI();
            return true;
        }

        public void RefreshUI()
        {
            ResolveReferences();
            if (inventory == null) return;

            // Tab 0 — Chests
            UpdateCardTile(CardCopperCosts, cardCopperCostText, craftCardCopperButton);
            UpdateCardTile(CardIronCosts, cardIronCostText, craftCardIronButton);
            UpdateCardTile(CardDiamondCosts, cardDiamondCostText, craftCardDiamondButton);

            // Tab 1 — AE Disks (7 tiers for selected category)
            if (diskCategoryBackgrounds != null)
            {
                for (int c = 0; c < diskCategoryBackgrounds.Length; c++)
                    if (diskCategoryBackgrounds[c] != null)
                        diskCategoryBackgrounds[c].color = c == (int)ActiveDiskCategory ? TabActiveCol : TabIdleCol;
            }

            if (diskTierCraftButtons != null)
            {
                for (int t = 0; t < 7 && t < diskTierCraftButtons.Length; t++)
                {
                    AECellTier tier = (AECellTier)t;
                    ResourceType diskType = StorageCellData.GetDiskResourceType(ActiveDiskCategory, tier);
                    var costs = GetDiskCosts(ActiveDiskCategory, tier);

                    if (diskTierIcons != null && t < diskTierIcons.Length && diskTierIcons[t] != null)
                        diskTierIcons[t].sprite = inventory.GetIcon(diskType);

                    if (diskTierTitles != null && t < diskTierTitles.Length && diskTierTitles[t] != null)
                    {
                        string capStr = ActiveDiskCategory == AECellCategory.Items
                            ? $"{StorageCellData.ItemCapacities[t]:N0} items"
                            : (ActiveDiskCategory == AECellCategory.Fluids
                                ? $"{StorageCellData.FluidCapacities[t]:N0} mB"
                                : $"{StorageCellData.EnergyCapacities[t]:N0} FE");
                        diskTierTitles[t].text = $"{ResourceNode.GetMaterialDisplayName(diskType)}  ({capStr})";
                    }

                    UpdateCardTile(costs, diskTierCostTexts != null && t < diskTierCostTexts.Length ? diskTierCostTexts[t] : null, diskTierCraftButtons[t]);
                }
            }

            // Tab 2 — Machines & Starter Eggs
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
