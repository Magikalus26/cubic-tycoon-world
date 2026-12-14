using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Interactive mobile-friendly UI for:
    /// 1) Electric Furnace (Primary Ore/Ingot input, Secondary Coal slot for Steel, Progress bar, FE bar, Output Ingot slot)
    /// 2) Coal Generator (Coal fuel slot, Burn bar, FE bar + quick-deposit button)
    /// </summary>
    public class MachineUIManager : MonoBehaviour
    {
        [Header("Core References")]
        public InventorySystem inventory;
        public PlayerMining playerMining;

        [Header("Electric Furnace Panel")]
        public GameObject furnacePanelRoot;
        public Button furnaceCloseButton;
        public Image furnaceEnergyFill;
        public Text furnaceEnergyText;
        public Image furnaceProgressFill;
        public Text furnaceProgressText;
        public Button furnaceInputSlotBtn;
        public Image furnaceInputIcon;
        public Text furnaceInputCount;
        public Button furnaceCoalSlotBtn;
        public Image furnaceCoalIcon;
        public Text furnaceCoalCount;
        public Button furnaceOutputSlotBtn;
        public Image furnaceOutputIcon;
        public Text furnaceOutputCount;
        public Button furnaceDepositCopperBtn;
        public Button furnaceDepositIronBtn;
        public Button furnaceDepositIronIngotBtn;
        public Button furnaceDepositCoalBtn;

        [Header("Coal Generator Panel")]
        public GameObject coalGenPanelRoot;
        public Button coalGenCloseButton;
        public Image coalGenEnergyFill;
        public Text coalGenEnergyText;
        public Image coalGenBurnFill;
        public Text coalGenBurnText;
        public Text coalGenStockText;
        public Button coalGenDepositBtn;
        public Button coalGenWithdrawBtn;

        public bool IsMachineUIOpen =>
            (furnacePanelRoot != null && furnacePanelRoot.activeSelf) ||
            (coalGenPanelRoot != null && coalGenPanelRoot.activeSelf);

        public ElectricFurnace ActiveFurnace { get; private set; }
        public PowerGenerator ActiveCoalGen { get; private set; }

        private void Awake()
        {
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();
        }

        private void Start()
        {
            if (furnaceCloseButton != null) furnaceCloseButton.onClick.AddListener(CloseAll);
            if (coalGenCloseButton != null) coalGenCloseButton.onClick.AddListener(CloseAll);

            if (furnaceInputSlotBtn != null) furnaceInputSlotBtn.onClick.AddListener(WithdrawFurnaceInput);
            if (furnaceCoalSlotBtn != null) furnaceCoalSlotBtn.onClick.AddListener(WithdrawFurnaceCoal);
            if (furnaceOutputSlotBtn != null) furnaceOutputSlotBtn.onClick.AddListener(CollectFurnaceOutput);

            if (furnaceDepositCopperBtn != null) furnaceDepositCopperBtn.onClick.AddListener(() => DepositToFurnace(ResourceType.Copper));
            if (furnaceDepositIronBtn != null) furnaceDepositIronBtn.onClick.AddListener(() => DepositToFurnace(ResourceType.Iron));
            if (furnaceDepositIronIngotBtn != null) furnaceDepositIronIngotBtn.onClick.AddListener(() => DepositToFurnace(ResourceType.IronIngot));
            if (furnaceDepositCoalBtn != null) furnaceDepositCoalBtn.onClick.AddListener(() => DepositToFurnace(ResourceType.Coal));

            if (coalGenDepositBtn != null) coalGenDepositBtn.onClick.AddListener(DepositCoalToGenerator);
            if (coalGenWithdrawBtn != null) coalGenWithdrawBtn.onClick.AddListener(WithdrawCoalFromGenerator);

            if (furnacePanelRoot != null) furnacePanelRoot.SetActive(false);
            if (coalGenPanelRoot != null) coalGenPanelRoot.SetActive(false);
        }

        private void Update()
        {
            if (!IsMachineUIOpen) return;

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                CloseAll();
                return;
            }

            if (ActiveFurnace != null && furnacePanelRoot != null && furnacePanelRoot.activeSelf)
                RefreshFurnaceUI();
            if (ActiveCoalGen != null && coalGenPanelRoot != null && coalGenPanelRoot.activeSelf)
                RefreshCoalGenUI();
        }

        public void OpenFurnace(ElectricFurnace furnace)
        {
            if (furnace == null || furnacePanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            CloseAll();

            ActiveFurnace = furnace;
            furnacePanelRoot.SetActive(true);
            RefreshFurnaceUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenCoalGenerator(PowerGenerator gen)
        {
            if (gen == null || coalGenPanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            CloseAll();

            ActiveCoalGen = gen;
            coalGenPanelRoot.SetActive(true);
            RefreshCoalGenUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void CloseAll()
        {
            ActiveFurnace = null;
            ActiveCoalGen = null;
            if (furnacePanelRoot != null) furnacePanelRoot.SetActive(false);
            if (coalGenPanelRoot != null) coalGenPanelRoot.SetActive(false);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void DepositToFurnace(ResourceType type)
        {
            if (ActiveFurnace == null || inventory == null) return;
            int owned = inventory.GetResourceCount(type);
            if (owned <= 0) return;

            int toMove = Mathf.Min(owned, 5);
            int added = type == ResourceType.Coal
                ? ActiveFurnace.AddSecondaryCoal(toMove)
                : ActiveFurnace.AddPrimaryInput(type, toMove);

            if (added > 0) inventory.ConsumeResource(type, added);
            RefreshFurnaceUI();
        }

        public void WithdrawFurnaceInput()
        {
            if (ActiveFurnace == null || inventory == null || !ActiveFurnace.HasInput) return;
            if (!inventory.CanAddResource(ActiveFurnace.InputType)) return;
            int taken = ActiveFurnace.RemovePrimaryInput(ActiveFurnace.InputCount, out ResourceType t);
            if (taken > 0) inventory.TryAddResource(t, taken);
            RefreshFurnaceUI();
        }

        public void WithdrawFurnaceCoal()
        {
            if (ActiveFurnace == null || inventory == null || ActiveFurnace.SecondaryCoalCount <= 0) return;
            if (!inventory.CanAddResource(ResourceType.Coal)) return;
            int taken = ActiveFurnace.RemoveSecondaryCoal(ActiveFurnace.SecondaryCoalCount);
            if (taken > 0) inventory.TryAddResource(ResourceType.Coal, taken);
            RefreshFurnaceUI();
        }

        public void CollectFurnaceOutput()
        {
            if (ActiveFurnace == null || inventory == null || !ActiveFurnace.HasOutput) return;
            if (!inventory.CanAddResource(ActiveFurnace.OutputType)) return;
            int taken = ActiveFurnace.RemoveOutput(ActiveFurnace.OutputCount, out ResourceType t);
            if (taken > 0) inventory.TryAddResource(t, taken);
            RefreshFurnaceUI();
        }

        public void DepositCoalToGenerator()
        {
            if (ActiveCoalGen == null || inventory == null) return;
            int owned = inventory.GetResourceCount(ResourceType.Coal);
            if (owned <= 0) return;
            int added = ActiveCoalGen.AddCoal(Mathf.Min(owned, 5));
            if (added > 0) inventory.ConsumeResource(ResourceType.Coal, added);
            RefreshCoalGenUI();
        }

        public void WithdrawCoalFromGenerator()
        {
            if (ActiveCoalGen == null || inventory == null || ActiveCoalGen.CoalStored <= 0) return;
            if (!inventory.CanAddResource(ResourceType.Coal)) return;
            int taken = ActiveCoalGen.RemoveCoal(ActiveCoalGen.CoalStored);
            if (taken > 0) inventory.TryAddResource(ResourceType.Coal, taken);
            RefreshCoalGenUI();
        }

        private void RefreshFurnaceUI()
        {
            if (ActiveFurnace == null || inventory == null) return;

            if (furnaceEnergyFill != null)
                furnaceEnergyFill.fillAmount = ActiveFurnace.EnergyStored / Mathf.Max(1f, ActiveFurnace.EnergyCapacity);
            if (furnaceEnergyText != null)
                furnaceEnergyText.text = $"ÉNERGIE : {Mathf.RoundToInt(ActiveFurnace.EnergyStored)} / {Mathf.RoundToInt(ActiveFurnace.EnergyCapacity)} FE (20 FE/t)";

            if (furnaceProgressFill != null)
                furnaceProgressFill.fillAmount = ActiveFurnace.SmeltProgressNormalized;
            if (furnaceProgressText != null)
                furnaceProgressText.text = $"FONTE : {Mathf.RoundToInt(ActiveFurnace.SmeltProgressNormalized * 100f)}%";

            SetSlot(furnaceInputIcon, furnaceInputCount, ActiveFurnace.HasInput, ActiveFurnace.InputType, ActiveFurnace.InputCount);
            SetSlot(furnaceCoalIcon, furnaceCoalCount, ActiveFurnace.SecondaryCoalCount > 0, ResourceType.Coal, ActiveFurnace.SecondaryCoalCount);
            SetSlot(furnaceOutputIcon, furnaceOutputCount, ActiveFurnace.HasOutput, ActiveFurnace.OutputType, ActiveFurnace.OutputCount);

            if (furnaceDepositCopperBtn != null) furnaceDepositCopperBtn.interactable = inventory.GetResourceCount(ResourceType.Copper) > 0;
            if (furnaceDepositIronBtn != null) furnaceDepositIronBtn.interactable = inventory.GetResourceCount(ResourceType.Iron) > 0;
            if (furnaceDepositIronIngotBtn != null) furnaceDepositIronIngotBtn.interactable = inventory.GetResourceCount(ResourceType.IronIngot) > 0;
            if (furnaceDepositCoalBtn != null) furnaceDepositCoalBtn.interactable = inventory.GetResourceCount(ResourceType.Coal) > 0;
        }

        private void RefreshCoalGenUI()
        {
            if (ActiveCoalGen == null || inventory == null) return;

            if (coalGenEnergyFill != null)
                coalGenEnergyFill.fillAmount = ActiveCoalGen.EnergyStored / Mathf.Max(1f, ActiveCoalGen.EnergyCapacity);
            if (coalGenEnergyText != null)
                coalGenEnergyText.text = $"ÉNERGIE : {Mathf.RoundToInt(ActiveCoalGen.EnergyStored)} / {Mathf.RoundToInt(ActiveCoalGen.EnergyCapacity)} FE (+40 FE/t)";

            float burnPct = ActiveCoalGen.BurnTimeRemaining / Mathf.Max(0.1f, ActiveCoalGen.coalBurnDurationSeconds);
            if (coalGenBurnFill != null) coalGenBurnFill.fillAmount = Mathf.Clamp01(burnPct);
            if (coalGenBurnText != null)
                coalGenBurnText.text = ActiveCoalGen.BurnTimeRemaining > 0.1f
                    ? $"COMBUSTION : {ActiveCoalGen.BurnTimeRemaining:F1}s restantes"
                    : "EN ATTENTE DE CHARBON";

            if (coalGenStockText != null)
                coalGenStockText.text = $"CHARBON EN RÉSERVE : {ActiveCoalGen.CoalStored} / {ActiveCoalGen.maxCoalBuffer}";

            if (coalGenDepositBtn != null) coalGenDepositBtn.interactable = inventory.GetResourceCount(ResourceType.Coal) > 0;
            if (coalGenWithdrawBtn != null) coalGenWithdrawBtn.interactable = ActiveCoalGen.CoalStored > 0;
        }

        private void SetSlot(Image img, Text cnt, bool active, ResourceType type, int count)
        {
            if (img != null)
            {
                img.sprite = active ? inventory.GetIcon(type) : null;
                img.enabled = active && img.sprite != null;
            }
            if (cnt != null)
                cnt.text = active ? $"x{count}" : string.Empty;
        }
    }
}
