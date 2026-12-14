using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    public enum SkillCardState
    {
        Unlocked,
        AvailableAffordable,
        AvailableMissingMats,
        Locked
    }

    /// <summary>
    /// Visual card controller for one of the 6 Inventory Expansion tiers in the Skill Tree UI.
    /// Displays live color-coded resource counters (green if enough, red if missing) and state styling.
    /// </summary>
    public class SkillCardUI : MonoBehaviour
    {
        public int tierIndex;
        public Image cardBackground;
        public Text tierLabelText;
        public Text titleText;
        public Text bonusText;

        [Header("Cost Rows (Up to 2 Resource Types)")]
        public GameObject costRow1;
        public Image costIcon1;
        public Text costText1;

        public GameObject costRow2;
        public Image costIcon2;
        public Text costText2;

        [Header("Action Button / State")]
        public Button actionButton;
        public Image actionButtonImage;
        public Text actionButtonText;

        private SkillTreeManager _manager;

        private static readonly Color BgUnlocked  = new Color(0.14f, 0.34f, 0.22f, 0.96f);
        private static readonly Color BgAvailable = new Color(0.12f, 0.22f, 0.38f, 0.96f);
        private static readonly Color BgLocked    = new Color(0.14f, 0.16f, 0.20f, 0.84f);

        private static readonly Color BtnUnlocked  = new Color(0.95f, 0.78f, 0.20f, 0.95f);
        private static readonly Color BtnBuyReady  = new Color(0.18f, 0.84f, 0.36f, 1.00f);
        private static readonly Color BtnNoMats    = new Color(0.58f, 0.34f, 0.16f, 0.85f);
        private static readonly Color BtnLocked    = new Color(0.28f, 0.30f, 0.36f, 0.85f);

        private static readonly Color CostOkColor      = new Color(0.42f, 1.00f, 0.50f, 1f);
        private static readonly Color CostMissingColor = new Color(1.00f, 0.42f, 0.38f, 1f);
        private static readonly Color CostMutedColor   = new Color(0.70f, 0.74f, 0.80f, 0.85f);

        public void Bind(SkillTreeManager manager, int index)
        {
            _manager = manager;
            tierIndex = index;
            if (actionButton != null)
            {
                actionButton.onClick.RemoveAllListeners();
                actionButton.onClick.AddListener(OnActionClicked);
            }
        }

        private void OnActionClicked()
        {
            if (_manager != null) _manager.TryUnlockTier(tierIndex);
        }

        public void Refresh(
            string tierName,
            int bonusSlots,
            int resultingTotalSlots,
            SkillTreeManager.ResourceCost[] costs,
            InventorySystem inv,
            SkillCardState state)
        {
            if (tierLabelText != null) tierLabelText.text = $"PALIER {tierIndex + 1}";
            if (titleText != null) titleText.text = tierName;
            if (bonusText != null) bonusText.text = $"+{bonusSlots} Cases  →  {resultingTotalSlots} Slots";

            // Render cost rows with icons & live color-coded counters
            SetCostRow(costRow1, costIcon1, costText1, costs != null && costs.Length > 0 ? costs[0] : (SkillTreeManager.ResourceCost?)null, inv, state);
            SetCostRow(costRow2, costIcon2, costText2, costs != null && costs.Length > 1 ? costs[1] : (SkillTreeManager.ResourceCost?)null, inv, state);

            // Visual card & button state
            switch (state)
            {
                case SkillCardState.Unlocked:
                    if (cardBackground != null) cardBackground.color = BgUnlocked;
                    if (actionButton != null) actionButton.interactable = false;
                    if (actionButtonImage != null) actionButtonImage.color = BtnUnlocked;
                    if (actionButtonText != null) actionButtonText.text = "DÉBLOQUÉ";
                    break;

                case SkillCardState.AvailableAffordable:
                    if (cardBackground != null) cardBackground.color = BgAvailable;
                    if (actionButton != null) actionButton.interactable = true;
                    if (actionButtonImage != null) actionButtonImage.color = BtnBuyReady;
                    if (actionButtonText != null) actionButtonText.text = "DÉBLOQUER";
                    break;

                case SkillCardState.AvailableMissingMats:
                    if (cardBackground != null) cardBackground.color = BgAvailable;
                    if (actionButton != null) actionButton.interactable = false;
                    if (actionButtonImage != null) actionButtonImage.color = BtnNoMats;
                    if (actionButtonText != null) actionButtonText.text = "AMÉLIORER";
                    break;

                case SkillCardState.Locked:
                    if (cardBackground != null) cardBackground.color = BgLocked;
                    if (actionButton != null) actionButton.interactable = false;
                    if (actionButtonImage != null) actionButtonImage.color = BtnLocked;
                    if (actionButtonText != null) actionButtonText.text = "VERROUILLÉ";
                    break;
            }
        }

        private static void SetCostRow(
            GameObject row, Image icon, Text label,
            SkillTreeManager.ResourceCost? cost, InventorySystem inv, SkillCardState state)
        {
            if (row == null) return;
            if (!cost.HasValue)
            {
                row.SetActive(false);
                return;
            }

            row.SetActive(true);
            var c = cost.Value;
            if (icon != null && inv != null)
            {
                icon.sprite = inv.GetIcon(c.resourceType);
                icon.enabled = icon.sprite != null;
            }

            int owned = inv != null ? inv.GetCount(c.resourceType) : 0;
            string matName = ResourceNode.GetMaterialDisplayName(c.resourceType);

            if (label != null)
            {
                if (state == SkillCardState.Unlocked)
                {
                    label.text = $"{c.amount}/{c.amount} {matName}";
                    label.color = CostOkColor;
                }
                else
                {
                    int displayOwned = Mathf.Min(owned, 999);
                    label.text = $"{displayOwned}/{c.amount} {matName}";
                    if (state == SkillCardState.Locked)
                        label.color = CostMutedColor;
                    else
                        label.color = owned >= c.amount ? CostOkColor : CostMissingColor;
                }
            }
        }
    }
}
