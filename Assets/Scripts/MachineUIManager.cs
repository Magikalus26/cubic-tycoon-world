using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Interactive mobile-friendly UI for all Stage 2 & Stage 3 Industrial Machines:
    /// 1) Electric Furnace (+ CopperDust / IronDust quick deposit for 2x Ore Doubling!)
    /// 2) Coal Generator
    /// 3) Ore Crusher (25 FE/t, 1 Copper/Iron -> 2 Dusts)
    /// 4) Auto Sawmill (15 FE/t, 2 Wood / 3s)
    /// 5) Roost Single (0 FE, 1 chicken -> lays matching resource / 4s)
    /// 6) Roost Breeder (10 FE/t, 2 parent chickens -> crossbreeds higher tier / 8s)
    /// 7) Roost Collector (15 FE/t, 12m radius vacuum -> 6 slots)
    /// </summary>
    public class MachineUIManager : MonoBehaviour
    {
        public static readonly ResourceType[] AllChickenTypes =
        {
            ResourceType.ChickenWood,
            ResourceType.ChickenStone,
            ResourceType.ChickenCoal,
            ResourceType.ChickenCopper,
            ResourceType.ChickenIron,
            ResourceType.ChickenDiamond
        };

        public static readonly ResourceType[] AllFilterableResources =
        {
            ResourceType.Wood, ResourceType.Stone, ResourceType.Coal,
            ResourceType.Copper, ResourceType.Iron, ResourceType.Diamond,
            ResourceType.CopperDust, ResourceType.IronDust,
            ResourceType.CopperIngot, ResourceType.IronIngot, ResourceType.SteelIngot,
            ResourceType.ChickenWood, ResourceType.ChickenStone, ResourceType.ChickenCoal,
            ResourceType.ChickenCopper, ResourceType.ChickenIron, ResourceType.ChickenDiamond
        };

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
        public Button furnaceDepositCopperDustBtn;
        public Button furnaceDepositIronDustBtn;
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

        [Header("Ore Crusher Panel (Mekanism 2x)")]
        public GameObject crusherPanelRoot;
        public Button crusherCloseButton;
        public Image crusherEnergyFill;
        public Text crusherEnergyText;
        public Image crusherProgressFill;
        public Text crusherProgressText;
        public Button crusherInputSlotBtn;
        public Image crusherInputIcon;
        public Text crusherInputCount;
        public Button crusherOutputSlotBtn;
        public Image crusherOutputIcon;
        public Text crusherOutputCount;
        public Button crusherDepositCopperBtn;
        public Button crusherDepositIronBtn;

        [Header("Auto Sawmill Panel (Create)")]
        public GameObject sawmillPanelRoot;
        public Button sawmillCloseButton;
        public Image sawmillEnergyFill;
        public Text sawmillEnergyText;
        public Image sawmillProgressFill;
        public Text sawmillProgressText;
        public Text sawmillStockText;
        public Button sawmillCollectBtn;

        [Header("Roost Single Panel (Chickens)")]
        public GameObject roostSinglePanelRoot;
        public Button roostSingleCloseButton;
        public Image roostSingleProgressFill;
        public Text roostSingleProgressText;
        public Button roostSingleChickenSlotBtn;
        public Image roostSingleChickenIcon;
        public Text roostSingleChickenLabel;
        public Button roostSingleOutputSlotBtn;
        public Image roostSingleOutputIcon;
        public Text roostSingleOutputCount;
        public Button[] roostSingleInsertChickenBtns;

        [Header("Roost Breeder Panel (Chickens Crossbreed)")]
        public GameObject roostBreederPanelRoot;
        public Button roostBreederCloseButton;
        public Image roostBreederEnergyFill;
        public Text roostBreederEnergyText;
        public Image roostBreederProgressFill;
        public Text roostBreederProgressText;
        public Button roostBreederParentABtn;
        public Image roostBreederParentAIcon;
        public Text roostBreederParentALabel;
        public Button roostBreederParentBBtn;
        public Image roostBreederParentBIcon;
        public Text roostBreederParentBLabel;
        public Button roostBreederOffspringBtn;
        public Image roostBreederOffspringIcon;
        public Text roostBreederOffspringCount;
        public Button[] roostBreederInsertChickenBtns;

        [Header("Roost Collector Panel (12m Vacuum)")]
        public GameObject roostCollectorPanelRoot;
        public Button roostCollectorCloseButton;
        public Image roostCollectorEnergyFill;
        public Text roostCollectorEnergyText;
        public Image[] roostCollectorSlotIcons;
        public Text[] roostCollectorSlotCounts;
        public Button roostCollectorCollectAllBtn;

        [Header("Wireless Flux Channel & Filter Panel (8 Channels)")]
        public GameObject fluxPanelRoot;
        public Button fluxCloseButton;
        public Text fluxTitleText;
        public Text fluxLinkedBlockText;
        public Image fluxGlobalEnergyFill;
        public Text fluxGlobalEnergyText;
        public Button[] fluxChannelButtons;
        public Outline[] fluxChannelOutlines;
        public GameObject fluxFilterRowRoot;
        public Button fluxFilterToggleBtn;
        public Text fluxFilterStatusText;
        public Button fluxFilterPrevBtn;
        public Button fluxFilterNextBtn;

        public bool IsMachineUIOpen =>
            (furnacePanelRoot != null && furnacePanelRoot.activeSelf) ||
            (coalGenPanelRoot != null && coalGenPanelRoot.activeSelf) ||
            (crusherPanelRoot != null && crusherPanelRoot.activeSelf) ||
            (sawmillPanelRoot != null && sawmillPanelRoot.activeSelf) ||
            (roostSinglePanelRoot != null && roostSinglePanelRoot.activeSelf) ||
            (roostBreederPanelRoot != null && roostBreederPanelRoot.activeSelf) ||
            (roostCollectorPanelRoot != null && roostCollectorPanelRoot.activeSelf) ||
            (fluxPanelRoot != null && fluxPanelRoot.activeSelf);

        public ElectricFurnace ActiveFurnace { get; private set; }
        public PowerGenerator ActiveCoalGen { get; private set; }
        public OreCrusher ActiveCrusher { get; private set; }
        public AutoSawmill ActiveSawmill { get; private set; }
        public RoostSingle ActiveRoostSingle { get; private set; }
        public RoostBreeder ActiveRoostBreeder { get; private set; }
        public RoostCollector ActiveRoostCollector { get; private set; }
        public FluxNode ActiveFluxNode { get; private set; }

        private void Awake()
        {
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();
        }

        private void Start()
        {
            if (furnaceCloseButton != null) furnaceCloseButton.onClick.AddListener(CloseAll);
            if (coalGenCloseButton != null) coalGenCloseButton.onClick.AddListener(CloseAll);
            if (crusherCloseButton != null) crusherCloseButton.onClick.AddListener(CloseAll);
            if (sawmillCloseButton != null) sawmillCloseButton.onClick.AddListener(CloseAll);
            if (roostSingleCloseButton != null) roostSingleCloseButton.onClick.AddListener(CloseAll);
            if (roostBreederCloseButton != null) roostBreederCloseButton.onClick.AddListener(CloseAll);
            if (roostCollectorCloseButton != null) roostCollectorCloseButton.onClick.AddListener(CloseAll);
            if (fluxCloseButton != null) fluxCloseButton.onClick.AddListener(CloseAll);

            // Electric Furnace
            if (furnaceInputSlotBtn != null) furnaceInputSlotBtn.onClick.AddListener(WithdrawFurnaceInput);
            if (furnaceCoalSlotBtn != null) furnaceCoalSlotBtn.onClick.AddListener(WithdrawFurnaceCoal);
            if (furnaceOutputSlotBtn != null) furnaceOutputSlotBtn.onClick.AddListener(CollectFurnaceOutput);
            if (furnaceDepositCopperBtn != null) furnaceDepositCopperBtn.onClick.AddListener(() => DepositToFurnace(ResourceType.Copper));
            if (furnaceDepositIronBtn != null) furnaceDepositIronBtn.onClick.AddListener(() => DepositToFurnace(ResourceType.Iron));
            if (furnaceDepositCopperDustBtn != null) furnaceDepositCopperDustBtn.onClick.AddListener(() => DepositToFurnace(ResourceType.CopperDust));
            if (furnaceDepositIronDustBtn != null) furnaceDepositIronDustBtn.onClick.AddListener(() => DepositToFurnace(ResourceType.IronDust));
            if (furnaceDepositIronIngotBtn != null) furnaceDepositIronIngotBtn.onClick.AddListener(() => DepositToFurnace(ResourceType.IronIngot));
            if (furnaceDepositCoalBtn != null) furnaceDepositCoalBtn.onClick.AddListener(() => DepositToFurnace(ResourceType.Coal));

            // Coal Generator
            if (coalGenDepositBtn != null) coalGenDepositBtn.onClick.AddListener(DepositCoalToGenerator);
            if (coalGenWithdrawBtn != null) coalGenWithdrawBtn.onClick.AddListener(WithdrawCoalFromGenerator);

            // Ore Crusher
            if (crusherInputSlotBtn != null) crusherInputSlotBtn.onClick.AddListener(WithdrawCrusherInput);
            if (crusherOutputSlotBtn != null) crusherOutputSlotBtn.onClick.AddListener(CollectCrusherOutput);
            if (crusherDepositCopperBtn != null) crusherDepositCopperBtn.onClick.AddListener(() => DepositToCrusher(ResourceType.Copper));
            if (crusherDepositIronBtn != null) crusherDepositIronBtn.onClick.AddListener(() => DepositToCrusher(ResourceType.Iron));

            // Auto Sawmill
            if (sawmillCollectBtn != null) sawmillCollectBtn.onClick.AddListener(CollectSawmillWood);

            // Roost Single
            if (roostSingleChickenSlotBtn != null) roostSingleChickenSlotBtn.onClick.AddListener(WithdrawRoostChicken);
            if (roostSingleOutputSlotBtn != null) roostSingleOutputSlotBtn.onClick.AddListener(CollectRoostOutput);
            if (roostSingleInsertChickenBtns != null)
            {
                for (int i = 0; i < roostSingleInsertChickenBtns.Length && i < AllChickenTypes.Length; i++)
                {
                    ResourceType ct = AllChickenTypes[i];
                    if (roostSingleInsertChickenBtns[i] != null)
                        roostSingleInsertChickenBtns[i].onClick.AddListener(() => InsertChickenToRoost(ct));
                }
            }

            // Roost Breeder
            if (roostBreederParentABtn != null) roostBreederParentABtn.onClick.AddListener(() => WithdrawBreederParent(true));
            if (roostBreederParentBBtn != null) roostBreederParentBBtn.onClick.AddListener(() => WithdrawBreederParent(false));
            if (roostBreederOffspringBtn != null) roostBreederOffspringBtn.onClick.AddListener(CollectBreederOffspring);
            if (roostBreederInsertChickenBtns != null)
            {
                for (int i = 0; i < roostBreederInsertChickenBtns.Length && i < AllChickenTypes.Length; i++)
                {
                    ResourceType ct = AllChickenTypes[i];
                    if (roostBreederInsertChickenBtns[i] != null)
                        roostBreederInsertChickenBtns[i].onClick.AddListener(() => InsertChickenToBreeder(ct));
                }
            }

            // Roost Collector
            if (roostCollectorCollectAllBtn != null) roostCollectorCollectAllBtn.onClick.AddListener(CollectAllFromRoostCollector);

            // Wireless Flux Channels & Resource Filter
            if (fluxChannelButtons != null)
            {
                for (int i = 0; i < fluxChannelButtons.Length; i++)
                {
                    int ch = i;
                    if (fluxChannelButtons[i] != null)
                        fluxChannelButtons[i].onClick.AddListener(() => SelectFluxChannel(ch));
                }
            }
            if (fluxFilterToggleBtn != null) fluxFilterToggleBtn.onClick.AddListener(ToggleFluxFilter);
            if (fluxFilterPrevBtn != null) fluxFilterPrevBtn.onClick.AddListener(() => CycleFluxFilterResource(-1));
            if (fluxFilterNextBtn != null) fluxFilterNextBtn.onClick.AddListener(() => CycleFluxFilterResource(1));

            HideAllPanels();
        }

        private void HideAllPanels()
        {
            if (furnacePanelRoot != null) furnacePanelRoot.SetActive(false);
            if (coalGenPanelRoot != null) coalGenPanelRoot.SetActive(false);
            if (crusherPanelRoot != null) crusherPanelRoot.SetActive(false);
            if (sawmillPanelRoot != null) sawmillPanelRoot.SetActive(false);
            if (roostSinglePanelRoot != null) roostSinglePanelRoot.SetActive(false);
            if (roostBreederPanelRoot != null) roostBreederPanelRoot.SetActive(false);
            if (roostCollectorPanelRoot != null) roostCollectorPanelRoot.SetActive(false);
            if (fluxPanelRoot != null) fluxPanelRoot.SetActive(false);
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

            if (ActiveFurnace != null && furnacePanelRoot != null && furnacePanelRoot.activeSelf) RefreshFurnaceUI();
            if (ActiveCoalGen != null && coalGenPanelRoot != null && coalGenPanelRoot.activeSelf) RefreshCoalGenUI();
            if (ActiveCrusher != null && crusherPanelRoot != null && crusherPanelRoot.activeSelf) RefreshCrusherUI();
            if (ActiveSawmill != null && sawmillPanelRoot != null && sawmillPanelRoot.activeSelf) RefreshSawmillUI();
            if (ActiveRoostSingle != null && roostSinglePanelRoot != null && roostSinglePanelRoot.activeSelf) RefreshRoostSingleUI();
            if (ActiveRoostBreeder != null && roostBreederPanelRoot != null && roostBreederPanelRoot.activeSelf) RefreshRoostBreederUI();
            if (ActiveRoostCollector != null && roostCollectorPanelRoot != null && roostCollectorPanelRoot.activeSelf) RefreshRoostCollectorUI();
            if (ActiveFluxNode != null && fluxPanelRoot != null && fluxPanelRoot.activeSelf) RefreshFluxUI();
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

        public void OpenCrusher(OreCrusher crusher)
        {
            if (crusher == null || crusherPanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            CloseAll();
            ActiveCrusher = crusher;
            crusherPanelRoot.SetActive(true);
            RefreshCrusherUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenSawmill(AutoSawmill sawmill)
        {
            if (sawmill == null || sawmillPanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            CloseAll();
            ActiveSawmill = sawmill;
            sawmillPanelRoot.SetActive(true);
            RefreshSawmillUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenRoostSingle(RoostSingle roost)
        {
            if (roost == null || roostSinglePanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            CloseAll();
            ActiveRoostSingle = roost;
            roostSinglePanelRoot.SetActive(true);
            RefreshRoostSingleUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenRoostBreeder(RoostBreeder breeder)
        {
            if (breeder == null || roostBreederPanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            CloseAll();
            ActiveRoostBreeder = breeder;
            roostBreederPanelRoot.SetActive(true);
            RefreshRoostBreederUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenRoostCollector(RoostCollector collector)
        {
            if (collector == null || roostCollectorPanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            CloseAll();
            ActiveRoostCollector = collector;
            roostCollectorPanelRoot.SetActive(true);
            RefreshRoostCollectorUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenFluxNode(FluxNode flux)
        {
            if (flux == null || fluxPanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            CloseAll();
            ActiveFluxNode = flux;
            flux.ScanAdjacentBlock();
            fluxPanelRoot.SetActive(true);
            RefreshFluxUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void CloseAll()
        {
            ActiveFurnace = null;
            ActiveCoalGen = null;
            ActiveCrusher = null;
            ActiveSawmill = null;
            ActiveRoostSingle = null;
            ActiveRoostBreeder = null;
            ActiveRoostCollector = null;
            ActiveFluxNode = null;
            HideAllPanels();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        // --- Electric Furnace Actions ---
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

        // --- Coal Generator Actions ---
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

        // --- Ore Crusher Actions ---
        public void DepositToCrusher(ResourceType oreType)
        {
            if (ActiveCrusher == null || inventory == null) return;
            int owned = inventory.GetResourceCount(oreType);
            if (owned <= 0) return;
            int added = ActiveCrusher.AddInput(oreType, Mathf.Min(owned, 5));
            if (added > 0) inventory.ConsumeResource(oreType, added);
            RefreshCrusherUI();
        }

        public void WithdrawCrusherInput()
        {
            if (ActiveCrusher == null || inventory == null || !ActiveCrusher.HasInput) return;
            if (!inventory.CanAddResource(ActiveCrusher.InputType)) return;
            int taken = ActiveCrusher.RemoveInput(ActiveCrusher.InputCount, out ResourceType t);
            if (taken > 0) inventory.TryAddResource(t, taken);
            RefreshCrusherUI();
        }

        public void CollectCrusherOutput()
        {
            if (ActiveCrusher == null || inventory == null || !ActiveCrusher.HasOutput) return;
            if (!inventory.CanAddResource(ActiveCrusher.OutputType)) return;
            int taken = ActiveCrusher.RemoveOutput(ActiveCrusher.OutputCount, out ResourceType t);
            if (taken > 0) inventory.TryAddResource(t, taken);
            RefreshCrusherUI();
        }

        // --- Auto Sawmill Actions ---
        public void CollectSawmillWood()
        {
            if (ActiveSawmill == null || inventory == null || ActiveSawmill.WoodStored <= 0) return;
            if (!inventory.CanAddResource(ResourceType.Wood)) return;
            int taken = ActiveSawmill.CollectWood(ActiveSawmill.WoodStored);
            if (taken > 0) inventory.TryAddResource(ResourceType.Wood, taken);
            RefreshSawmillUI();
        }

        // --- Roost Single Actions ---
        public void InsertChickenToRoost(ResourceType chickenType)
        {
            if (ActiveRoostSingle == null || inventory == null || ActiveRoostSingle.HasChicken) return;
            if (inventory.GetResourceCount(chickenType) <= 0) return;
            if (ActiveRoostSingle.SetChicken(chickenType))
                inventory.ConsumeResource(chickenType, 1);
            RefreshRoostSingleUI();
        }

        public void WithdrawRoostChicken()
        {
            if (ActiveRoostSingle == null || inventory == null || !ActiveRoostSingle.HasChicken) return;
            if (!inventory.CanAddResource(ActiveRoostSingle.ChickenType)) return;
            if (ActiveRoostSingle.RemoveChicken(out ResourceType removed))
                inventory.TryAddResource(removed, 1);
            RefreshRoostSingleUI();
        }

        public void CollectRoostOutput()
        {
            if (ActiveRoostSingle == null || inventory == null || ActiveRoostSingle.OutputCount <= 0) return;
            if (!inventory.CanAddResource(ActiveRoostSingle.OutputResourceType)) return;
            int taken = ActiveRoostSingle.CollectOutput(ActiveRoostSingle.OutputCount, out ResourceType t);
            if (taken > 0) inventory.TryAddResource(t, taken);
            RefreshRoostSingleUI();
        }

        // --- Roost Breeder Actions ---
        public void InsertChickenToBreeder(ResourceType chickenType)
        {
            if (ActiveRoostBreeder == null || inventory == null) return;
            if (inventory.GetResourceCount(chickenType) <= 0) return;
            if (ActiveRoostBreeder.InsertParent(chickenType))
                inventory.ConsumeResource(chickenType, 1);
            RefreshRoostBreederUI();
        }

        public void WithdrawBreederParent(bool isParentA)
        {
            if (ActiveRoostBreeder == null || inventory == null) return;
            if (isParentA)
            {
                if (!ActiveRoostBreeder.HasParentA || !inventory.CanAddResource(ActiveRoostBreeder.ParentA)) return;
                if (ActiveRoostBreeder.RemoveParentA(out ResourceType t)) inventory.TryAddResource(t, 1);
            }
            else
            {
                if (!ActiveRoostBreeder.HasParentB || !inventory.CanAddResource(ActiveRoostBreeder.ParentB)) return;
                if (ActiveRoostBreeder.RemoveParentB(out ResourceType t)) inventory.TryAddResource(t, 1);
            }
            RefreshRoostBreederUI();
        }

        public void CollectBreederOffspring()
        {
            if (ActiveRoostBreeder == null || inventory == null || !ActiveRoostBreeder.HasOffspring) return;
            if (!inventory.CanAddResource(ActiveRoostBreeder.OffspringType)) return;
            int taken = ActiveRoostBreeder.CollectOffspring(ActiveRoostBreeder.OffspringCount, out ResourceType t);
            if (taken > 0) inventory.TryAddResource(t, taken);
            RefreshRoostBreederUI();
        }

        // --- Roost Collector Actions ---
        public void CollectAllFromRoostCollector()
        {
            if (ActiveRoostCollector == null || inventory == null) return;
            for (int guard = 0; guard < 12; guard++)
            {
                if (!ActiveRoostCollector.TryExtractItem(out ResourceType t, 40, out int qty) || qty <= 0) break;
                if (!inventory.TryAddResource(t, qty)) break;
            }
            RefreshRoostCollectorUI();
        }

        // --- Wireless Flux Channel & Filter Actions ---
        public void SelectFluxChannel(int channelIdx)
        {
            if (ActiveFluxNode == null) return;
            ActiveFluxNode.SetChannel(channelIdx);
            RefreshFluxUI();
        }

        public void ToggleFluxFilter()
        {
            if (ActiveFluxNode == null) return;
            ActiveFluxNode.SetFilter(!ActiveFluxNode.filterEnabled, ActiveFluxNode.filterResource);
            RefreshFluxUI();
        }

        public void CycleFluxFilterResource(int delta)
        {
            if (ActiveFluxNode == null) return;
            int idx = System.Array.IndexOf(AllFilterableResources, ActiveFluxNode.filterResource);
            if (idx < 0) idx = 0;
            idx = (idx + delta + AllFilterableResources.Length) % AllFilterableResources.Length;
            ActiveFluxNode.SetFilter(true, AllFilterableResources[idx]);
            RefreshFluxUI();
        }

        // --- Refresh Methods ---
        private void RefreshFurnaceUI()
        {
            if (ActiveFurnace == null || inventory == null) return;
            if (furnaceEnergyFill != null) furnaceEnergyFill.fillAmount = ActiveFurnace.EnergyStored / Mathf.Max(1f, ActiveFurnace.EnergyCapacity);
            if (furnaceEnergyText != null) furnaceEnergyText.text = $"ÉNERGIE : {Mathf.RoundToInt(ActiveFurnace.EnergyStored)} / {Mathf.RoundToInt(ActiveFurnace.EnergyCapacity)} FE (20 FE/t)";
            if (furnaceProgressFill != null) furnaceProgressFill.fillAmount = ActiveFurnace.SmeltProgressNormalized;
            if (furnaceProgressText != null) furnaceProgressText.text = $"FONTE : {Mathf.RoundToInt(ActiveFurnace.SmeltProgressNormalized * 100f)}%";

            SetSlot(furnaceInputIcon, furnaceInputCount, ActiveFurnace.HasInput, ActiveFurnace.InputType, ActiveFurnace.InputCount);
            SetSlot(furnaceCoalIcon, furnaceCoalCount, ActiveFurnace.SecondaryCoalCount > 0, ResourceType.Coal, ActiveFurnace.SecondaryCoalCount);
            SetSlot(furnaceOutputIcon, furnaceOutputCount, ActiveFurnace.HasOutput, ActiveFurnace.OutputType, ActiveFurnace.OutputCount);

            if (furnaceDepositCopperBtn != null) furnaceDepositCopperBtn.interactable = inventory.GetResourceCount(ResourceType.Copper) > 0;
            if (furnaceDepositIronBtn != null) furnaceDepositIronBtn.interactable = inventory.GetResourceCount(ResourceType.Iron) > 0;
            if (furnaceDepositCopperDustBtn != null) furnaceDepositCopperDustBtn.interactable = inventory.GetResourceCount(ResourceType.CopperDust) > 0;
            if (furnaceDepositIronDustBtn != null) furnaceDepositIronDustBtn.interactable = inventory.GetResourceCount(ResourceType.IronDust) > 0;
            if (furnaceDepositIronIngotBtn != null) furnaceDepositIronIngotBtn.interactable = inventory.GetResourceCount(ResourceType.IronIngot) > 0;
            if (furnaceDepositCoalBtn != null) furnaceDepositCoalBtn.interactable = inventory.GetResourceCount(ResourceType.Coal) > 0;
        }

        private void RefreshCoalGenUI()
        {
            if (ActiveCoalGen == null || inventory == null) return;
            if (coalGenEnergyFill != null) coalGenEnergyFill.fillAmount = ActiveCoalGen.EnergyStored / Mathf.Max(1f, ActiveCoalGen.EnergyCapacity);
            if (coalGenEnergyText != null) coalGenEnergyText.text = $"ÉNERGIE : {Mathf.RoundToInt(ActiveCoalGen.EnergyStored)} / {Mathf.RoundToInt(ActiveCoalGen.EnergyCapacity)} FE (+40 FE/t)";
            float burnPct = ActiveCoalGen.BurnTimeRemaining / Mathf.Max(0.1f, ActiveCoalGen.coalBurnDurationSeconds);
            if (coalGenBurnFill != null) coalGenBurnFill.fillAmount = Mathf.Clamp01(burnPct);
            if (coalGenBurnText != null) coalGenBurnText.text = ActiveCoalGen.BurnTimeRemaining > 0.1f ? $"COMBUSTION : {ActiveCoalGen.BurnTimeRemaining:F1}s restantes" : "EN ATTENTE DE CHARBON";
            if (coalGenStockText != null) coalGenStockText.text = $"CHARBON EN RÉSERVE : {ActiveCoalGen.CoalStored} / {ActiveCoalGen.maxCoalBuffer}";
            if (coalGenDepositBtn != null) coalGenDepositBtn.interactable = inventory.GetResourceCount(ResourceType.Coal) > 0;
            if (coalGenWithdrawBtn != null) coalGenWithdrawBtn.interactable = ActiveCoalGen.CoalStored > 0;
        }

        private void RefreshCrusherUI()
        {
            if (ActiveCrusher == null || inventory == null) return;
            if (crusherEnergyFill != null) crusherEnergyFill.fillAmount = ActiveCrusher.EnergyStored / Mathf.Max(1f, ActiveCrusher.EnergyCapacity);
            if (crusherEnergyText != null) crusherEnergyText.text = $"ÉNERGIE : {Mathf.RoundToInt(ActiveCrusher.EnergyStored)} / {Mathf.RoundToInt(ActiveCrusher.EnergyCapacity)} FE (25 FE/t)";
            if (crusherProgressFill != null) crusherProgressFill.fillAmount = ActiveCrusher.CrushProgressNormalized;
            if (crusherProgressText != null) crusherProgressText.text = $"BROYAGE x2 : {Mathf.RoundToInt(ActiveCrusher.CrushProgressNormalized * 100f)}%";

            SetSlot(crusherInputIcon, crusherInputCount, ActiveCrusher.HasInput, ActiveCrusher.InputType, ActiveCrusher.InputCount);
            SetSlot(crusherOutputIcon, crusherOutputCount, ActiveCrusher.HasOutput, ActiveCrusher.OutputType, ActiveCrusher.OutputCount);

            if (crusherDepositCopperBtn != null) crusherDepositCopperBtn.interactable = inventory.GetResourceCount(ResourceType.Copper) > 0;
            if (crusherDepositIronBtn != null) crusherDepositIronBtn.interactable = inventory.GetResourceCount(ResourceType.Iron) > 0;
        }

        private void RefreshSawmillUI()
        {
            if (ActiveSawmill == null || inventory == null) return;
            if (sawmillEnergyFill != null) sawmillEnergyFill.fillAmount = ActiveSawmill.EnergyStored / Mathf.Max(1f, ActiveSawmill.EnergyCapacity);
            if (sawmillEnergyText != null) sawmillEnergyText.text = $"ÉNERGIE : {Mathf.RoundToInt(ActiveSawmill.EnergyStored)} / {Mathf.RoundToInt(ActiveSawmill.EnergyCapacity)} FE (15 FE/t)";
            if (sawmillProgressFill != null) sawmillProgressFill.fillAmount = ActiveSawmill.ProgressNormalized;
            if (sawmillProgressText != null) sawmillProgressText.text = $"SCIAGE (+2 Bois / 3s) : {Mathf.RoundToInt(ActiveSawmill.ProgressNormalized * 100f)}%";
            if (sawmillStockText != null) sawmillStockText.text = $"BOIS EN RÉSERVE : {ActiveSawmill.WoodStored} / {AutoSawmill.MAX_WOOD_BUFFER}";
            if (sawmillCollectBtn != null) sawmillCollectBtn.interactable = ActiveSawmill.WoodStored > 0;
        }

        private void RefreshRoostSingleUI()
        {
            if (ActiveRoostSingle == null || inventory == null) return;
            if (roostSingleProgressFill != null) roostSingleProgressFill.fillAmount = ActiveRoostSingle.LayProgressNormalized;
            if (roostSingleProgressText != null) roostSingleProgressText.text = ActiveRoostSingle.HasChicken
                ? $"PONTE ({ResourceNode.GetMaterialDisplayName(ActiveRoostSingle.OutputResourceType)} / 4s) : {Mathf.RoundToInt(ActiveRoostSingle.LayProgressNormalized * 100f)}%"
                : "INSÉREZ UNE POULE CI-DESSOUS (0 FE)";

            SetSlot(roostSingleChickenIcon, roostSingleChickenLabel, ActiveRoostSingle.HasChicken, ActiveRoostSingle.ChickenType, 1);
            SetSlot(roostSingleOutputIcon, roostSingleOutputCount, ActiveRoostSingle.OutputCount > 0, ActiveRoostSingle.OutputResourceType, ActiveRoostSingle.OutputCount);

            if (roostSingleInsertChickenBtns != null)
            {
                for (int i = 0; i < roostSingleInsertChickenBtns.Length && i < AllChickenTypes.Length; i++)
                {
                    if (roostSingleInsertChickenBtns[i] != null)
                        roostSingleInsertChickenBtns[i].interactable = !ActiveRoostSingle.HasChicken && inventory.GetResourceCount(AllChickenTypes[i]) > 0;
                }
            }
        }

        private void RefreshRoostBreederUI()
        {
            if (ActiveRoostBreeder == null || inventory == null) return;
            if (roostBreederEnergyFill != null) roostBreederEnergyFill.fillAmount = ActiveRoostBreeder.EnergyStored / Mathf.Max(1f, ActiveRoostBreeder.EnergyCapacity);
            if (roostBreederEnergyText != null) roostBreederEnergyText.text = $"ÉNERGIE : {Mathf.RoundToInt(ActiveRoostBreeder.EnergyStored)} / {Mathf.RoundToInt(ActiveRoostBreeder.EnergyCapacity)} FE (10 FE/t)";
            if (roostBreederProgressFill != null) roostBreederProgressFill.fillAmount = ActiveRoostBreeder.BreedProgressNormalized;
            if (roostBreederProgressText != null) roostBreederProgressText.text = $"ÉCLOSION (8s) : {Mathf.RoundToInt(ActiveRoostBreeder.BreedProgressNormalized * 100f)}%";

            SetSlot(roostBreederParentAIcon, roostBreederParentALabel, ActiveRoostBreeder.HasParentA, ActiveRoostBreeder.ParentA, 1);
            SetSlot(roostBreederParentBIcon, roostBreederParentBLabel, ActiveRoostBreeder.HasParentB, ActiveRoostBreeder.ParentB, 1);
            SetSlot(roostBreederOffspringIcon, roostBreederOffspringCount, ActiveRoostBreeder.HasOffspring, ActiveRoostBreeder.OffspringType, ActiveRoostBreeder.OffspringCount);

            bool hasParentSpace = !ActiveRoostBreeder.HasParentA || !ActiveRoostBreeder.HasParentB;
            if (roostBreederInsertChickenBtns != null)
            {
                for (int i = 0; i < roostBreederInsertChickenBtns.Length && i < AllChickenTypes.Length; i++)
                {
                    if (roostBreederInsertChickenBtns[i] != null)
                        roostBreederInsertChickenBtns[i].interactable = hasParentSpace && inventory.GetResourceCount(AllChickenTypes[i]) > 0;
                }
            }
        }

        private void RefreshRoostCollectorUI()
        {
            if (ActiveRoostCollector == null || inventory == null) return;
            if (roostCollectorEnergyFill != null) roostCollectorEnergyFill.fillAmount = ActiveRoostCollector.EnergyStored / Mathf.Max(1f, ActiveRoostCollector.EnergyCapacity);
            if (roostCollectorEnergyText != null) roostCollectorEnergyText.text = $"ÉNERGIE : {Mathf.RoundToInt(ActiveRoostCollector.EnergyStored)} / {Mathf.RoundToInt(ActiveRoostCollector.EnergyCapacity)} FE (15 FE/t • Rayon 12m)";

            if (roostCollectorSlotIcons != null && roostCollectorSlotCounts != null)
            {
                for (int i = 0; i < RoostCollector.SLOT_COUNT && i < roostCollectorSlotIcons.Length; i++)
                {
                    var st = ActiveRoostCollector.GetSlot(i);
                    SetSlot(roostCollectorSlotIcons[i], roostCollectorSlotCounts[i], st.hasItem && st.count > 0, st.resourceType, st.count);
                }
            }
            if (roostCollectorCollectAllBtn != null)
                roostCollectorCollectAllBtn.interactable = ActiveRoostCollector.GetTotalStoredCount() > 0;
        }

        private void RefreshFluxUI()
        {
            if (ActiveFluxNode == null) return;
            var mgr = FluxNetworkManager.Instance;
            float fe = mgr != null ? mgr.GlobalEnergyStored : 0f;
            float cap = mgr != null ? mgr.GlobalEnergyCapacity : 0f;

            if (fluxTitleText != null)
                fluxTitleText.text = FluxNode.GetKindDisplayName(ActiveFluxNode.nodeKind).ToUpper();

            if (fluxLinkedBlockText != null)
            {
                string link = ActiveFluxNode.nodeKind == FluxNodeKind.Controller
                    ? $"Réseau Sans Fil : {mgr?.PlugCount ?? 0} Plugs • {mgr?.PointCount ?? 0} Points • {mgr?.ControllerCount ?? 0} Controller(s)"
                    : $"Bloc connecté : {ActiveFluxNode.LinkedBlockLabel}   •   Actif : {FluxNetworkManager.GetChannelName(ActiveFluxNode.channelIndex)}";
                fluxLinkedBlockText.text = link;
            }

            if (fluxGlobalEnergyFill != null)
                fluxGlobalEnergyFill.fillAmount = cap > 0f ? Mathf.Clamp01(fe / cap) : 0f;

            if (fluxGlobalEnergyText != null)
                fluxGlobalEnergyText.text = cap > 0f
                    ? $"BATTERIE GLOBALE FLUX : {Mathf.RoundToInt(fe):N0} / {Mathf.RoundToInt(cap):N0} FE"
                    : "BATTERIE GLOBALE : 0 FE (Posez un Flux Controller pour +100 000 FE)";

            if (fluxChannelOutlines != null)
            {
                for (int i = 0; i < fluxChannelOutlines.Length; i++)
                {
                    if (fluxChannelOutlines[i] == null) continue;
                    bool sel = i == ActiveFluxNode.channelIndex;
                    fluxChannelOutlines[i].effectColor = sel ? Color.white : new Color(0f, 0f, 0f, 0.45f);
                    fluxChannelOutlines[i].effectDistance = sel ? new Vector2(4f, -4f) : new Vector2(1.5f, -1.5f);
                }
            }

            bool showFilter = ActiveFluxNode.nodeKind != FluxNodeKind.Controller;
            if (fluxFilterRowRoot != null) fluxFilterRowRoot.SetActive(showFilter);
            if (showFilter && fluxFilterStatusText != null)
            {
                fluxFilterStatusText.text = ActiveFluxNode.filterEnabled
                    ? $"FILTRE ACTIF : {ResourceNode.GetMaterialDisplayName(ActiveFluxNode.filterResource).ToUpper()}"
                    : "FILTRE : TOUT TRANSFÉRER";
            }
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
