using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Top-right BUILD HUD button (B shortcut) and 5-category Build Menu:
    /// 0: Machine (Bientôt disponible)
    /// 1: Automatisation (Bientôt disponible)
    /// 2: Stockage -> Petit Coffre (6 slots, 10 Fer) -> starts Ghost Placement mode
    /// 3: Énergie (Bientôt disponible)
    /// 4: Amélioration -> 3 equipable Chest Upgrade Cards (Cuivre, Fer, Diamant) crafted into player inventory.
    /// </summary>
    public class BuildMenuManager : MonoBehaviour
    {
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
        public int ActiveTabIndex { get; private set; } = 2; // Default to Stockage so player sees Chest right away!

        private AudioSource _audioSource;
        private AudioClip _craftClip;

        private static readonly Color TabActiveColor = new Color(0.98f, 0.72f, 0.14f, 1.0f);
        private static readonly Color TabIdleColor   = new Color(0.16f, 0.24f, 0.38f, 0.94f);
        private static readonly Color BtnReadyColor  = new Color(0.18f, 0.76f, 0.34f, 1.0f);
        private static readonly Color BtnLockedColor = new Color(0.32f, 0.35f, 0.42f, 0.85f);

        private void Awake()
        {
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.65f;
            _craftClip = CreateCraftChimeClip();
        }

        private void Start()
        {
            if (openBuildButton != null) openBuildButton.onClick.AddListener(ToggleBuildMenu);
            if (closeBuildButton != null) closeBuildButton.onClick.AddListener(CloseBuildMenu);

            if (tabButtons != null)
            {
                for (int i = 0; i < tabButtons.Length; i++)
                {
                    int captured = i;
                    if (tabButtons[i] != null)
                        tabButtons[i].onClick.AddListener(() => SelectTab(captured));
                }
            }

            if (placeChestButton != null) placeChestButton.onClick.AddListener(() => TryStartPlaceChest());
            if (craftCardCopperButton != null) craftCardCopperButton.onClick.AddListener(() => TryCraftCard(ResourceType.CardCopper));
            if (craftCardIronButton != null) craftCardIronButton.onClick.AddListener(() => TryCraftCard(ResourceType.CardIron));
            if (craftCardDiamondButton != null) craftCardDiamondButton.onClick.AddListener(() => TryCraftCard(ResourceType.CardDiamond));

            if (inventory != null) inventory.OnInventoryChanged += RefreshUI;
            if (buildMenuPanel != null) buildMenuPanel.SetActive(false);
            SelectTab(2); // Stockage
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

        public void SelectTab(int index)
        {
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

        public bool TryStartPlaceChest()
        {
            if (inventory == null || placementController == null) return false;
            if (!inventory.HasEnough(ResourceType.Wood, 10))
            {
                if (playerMining != null) playerMining.ShowExternalToast("Il faut 10 Bois !", new Color(1f, 0.35f, 0.28f));
                return false;
            }
            CloseBuildMenu();
            return placementController.BeginChestPlacement();
        }

        public bool TryCraftCard(ResourceType cardType)
        {
            if (inventory == null) return false;

            ResourceType c1Type; int c1Amt;
            ResourceType c2Type; int c2Amt;
            GetCardRecipe(cardType, out c1Type, out c1Amt, out c2Type, out c2Amt);

            if (!inventory.HasEnough(c1Type, c1Amt) || !inventory.HasEnough(c2Type, c2Amt))
            {
                if (playerMining != null) playerMining.ShowExternalToast("Ressources insuffisantes !", new Color(1f, 0.35f, 0.28f));
                return false;
            }

            if (!inventory.CanAddResource(cardType))
            {
                if (playerMining != null) playerMining.NotifyInventoryFull();
                return false;
            }

            inventory.ConsumeResource(c1Type, c1Amt);
            inventory.ConsumeResource(c2Type, c2Amt);
            inventory.TryAddResource(cardType, 1);

            if (_audioSource != null && _craftClip != null)
                _audioSource.PlayOneShot(_craftClip, 0.8f);

            if (playerMining != null)
                playerMining.ShowExternalToast($"+1 {ResourceNode.GetMaterialDisplayName(cardType)} !", new Color(0.45f, 0.96f, 1.0f));

            RefreshUI();
            return true;
        }

        public static void GetCardRecipe(ResourceType cardType, out ResourceType r1, out int a1, out ResourceType r2, out int a2)
        {
            switch (cardType)
            {
                case ResourceType.CardCopper:
                    r1 = ResourceType.Copper; a1 = 10; r2 = ResourceType.Wood; a2 = 5; return;
                case ResourceType.CardIron:
                    r1 = ResourceType.Iron; a1 = 15; r2 = ResourceType.Copper; a2 = 5; return;
                case ResourceType.CardDiamond:
                default:
                    r1 = ResourceType.Diamond; a1 = 10; r2 = ResourceType.Iron; a2 = 10; return;
            }
        }

        public void RefreshUI()
        {
            if (inventory == null) return;

            // 1. Petit Coffre (10 Bois)
            int woodCount = inventory.GetCount(ResourceType.Wood);
            bool canBuildChest = woodCount >= 10;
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
                placeChestButtonLabel.text = canBuildChest ? "PLACER COFFRE" : "10 BOIS REQUIS";

            // 2. 3 Upgrade Cards
            UpdateCardButton(ResourceType.CardCopper, cardCopperCostText, craftCardCopperButton);
            UpdateCardButton(ResourceType.CardIron, cardIronCostText, craftCardIronButton);
            UpdateCardButton(ResourceType.CardDiamond, cardDiamondCostText, craftCardDiamondButton);
        }

        private void UpdateCardButton(ResourceType cardType, Text costLabel, Button btn)
        {
            GetCardRecipe(cardType, out ResourceType r1, out int a1, out ResourceType r2, out int a2);
            int h1 = inventory.GetCount(r1);
            int h2 = inventory.GetCount(r2);
            bool ok1 = h1 >= a1;
            bool ok2 = h2 >= a2;
            bool canCraft = ok1 && ok2;

            if (costLabel != null)
            {
                string hex1 = ok1 ? "#6DFF7C" : "#FF6E64";
                string hex2 = ok2 ? "#6DFF7C" : "#FF6E64";
                costLabel.text = $"<color={hex1}>{h1}/{a1} {ResourceNode.GetMaterialDisplayName(r1)}</color>   +   <color={hex2}>{h2}/{a2} {ResourceNode.GetMaterialDisplayName(r2)}</color>";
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
