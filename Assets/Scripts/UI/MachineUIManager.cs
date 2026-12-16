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
            ResourceType.ChickenGravel,
            ResourceType.ChickenSand,
            ResourceType.ChickenCoal,
            ResourceType.ChickenCopper,
            ResourceType.ChickenIron,
            ResourceType.ChickenDiamond
        };

        public static readonly ResourceType[] AllFilterableResources =
        {
            ResourceType.Wood, ResourceType.Stone, ResourceType.Coal,
            ResourceType.RawCopper, ResourceType.RawIron, ResourceType.Diamond,
            ResourceType.CopperDust, ResourceType.IronDust,
            ResourceType.CopperIngot, ResourceType.IronIngot, ResourceType.SteelIngot,
            ResourceType.Glass, ResourceType.Charcoal, ResourceType.WoodPlank,
            ResourceType.Sawdust, ResourceType.ReinforcedBeam, ResourceType.StoneBrick,
            ResourceType.Gravel, ResourceType.Sand, ResourceType.SteelPlate,
            ResourceType.ChickenWood, ResourceType.ChickenStone, ResourceType.ChickenGravel, ResourceType.ChickenSand,
            ResourceType.ChickenCoal, ResourceType.ChickenCopper, ResourceType.ChickenIron, ResourceType.ChickenDiamond
        };

        [Header("Core References")]
        public InventorySystem inventory;
        public PlayerMining playerMining;

        [Header("Electric Furnace Panel")]
        public GameObject furnacePanelRoot;
        public Button furnaceCloseButton;
        public Button furnaceNetworkButton;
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
        public Button furnaceDepositSandBtn;

        [Header("Coal Generator Panel")]
        public GameObject coalGenPanelRoot;
        public Button coalGenCloseButton;
        public Button coalGenNetworkButton;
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
        public Button crusherNetworkButton;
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
        public Button sawmillNetworkButton;
        public Image sawmillEnergyFill;
        public Text sawmillEnergyText;
        public Image sawmillProgressFill;
        public Text sawmillProgressText;
        public Text sawmillStockText;
        public Button sawmillCollectBtn;

        [Header("Roost Single Panel (Chickens)")]
        public GameObject roostSinglePanelRoot;
        public Button roostSingleCloseButton;
        public Button roostSingleNetworkButton;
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
        public Button roostBreederNetworkButton;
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
        public Button roostCollectorNetworkButton;
        public Image roostCollectorEnergyFill;
        public Text roostCollectorEnergyText;
        public Image[] roostCollectorSlotIcons;
        public Text[] roostCollectorSlotCounts;
        public Button roostCollectorCollectAllBtn;

        [Header("Unified Thematic HUD Status LEDs & Nano Banana 3 Gauges")]
        public Image furnaceStatusLed;
        public Text furnaceStatusText;
        public Image furnaceArrowGaugeFill;
        public Image furnaceEnergyGaugeFill;

        public Image coalGenStatusLed;
        public Text coalGenStatusText;
        public Image coalGenFlameGaugeFill;
        public Image coalGenEnergyGaugeFill;

        public Image crusherStatusLed;
        public Text crusherStatusText;
        public Image crusherArrowGaugeFill;
        public Image crusherEnergyGaugeFill;

        public Image sawmillStatusLed;
        public Text sawmillStatusText;
        public Image sawmillArrowGaugeFill;
        public Image sawmillEnergyGaugeFill;

        public Image roostSingleStatusLed;
        public Text roostSingleStatusText;
        public Image roostSingleArrowGaugeFill;

        public Image roostBreederStatusLed;
        public Text roostBreederStatusText;
        public Image roostBreederHeartGaugeFill;
        public Image roostBreederEnergyGaugeFill;

        public Image roostCollectorStatusLed;
        public Text roostCollectorStatusText;
        public Image roostCollectorEnergyGaugeFill;

        public bool IsMachineUIOpen =>
            (furnacePanelRoot != null && furnacePanelRoot.activeSelf) ||
            (coalGenPanelRoot != null && coalGenPanelRoot.activeSelf) ||
            (crusherPanelRoot != null && crusherPanelRoot.activeSelf) ||
            (sawmillPanelRoot != null && sawmillPanelRoot.activeSelf) ||
            (roostSinglePanelRoot != null && roostSinglePanelRoot.activeSelf) ||
            (roostBreederPanelRoot != null && roostBreederPanelRoot.activeSelf) ||
            (roostCollectorPanelRoot != null && roostCollectorPanelRoot.activeSelf);

        public ElectricFurnace ActiveFurnace { get; private set; }
        public PowerGenerator ActiveCoalGen { get; private set; }
        public OreCrusher ActiveCrusher { get; private set; }
        public AutoSawmill ActiveSawmill { get; private set; }
        public RoostSingle ActiveRoostSingle { get; private set; }
        public RoostBreeder ActiveRoostBreeder { get; private set; }
        public RoostCollector ActiveRoostCollector { get; private set; }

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

            // Direct Wi-Fi item transfer removed from machines — physical LaserIO LaserNodes handle item transfer!
            if (furnaceNetworkButton != null) furnaceNetworkButton.gameObject.SetActive(false);
            if (coalGenNetworkButton != null) coalGenNetworkButton.gameObject.SetActive(false);
            if (crusherNetworkButton != null) crusherNetworkButton.gameObject.SetActive(false);
            if (sawmillNetworkButton != null) sawmillNetworkButton.gameObject.SetActive(false);
            if (roostSingleNetworkButton != null) roostSingleNetworkButton.gameObject.SetActive(false);
            if (roostBreederNetworkButton != null) roostBreederNetworkButton.gameObject.SetActive(false);
            if (roostCollectorNetworkButton != null) roostCollectorNetworkButton.gameObject.SetActive(false);

            // Electric Furnace — PURE Drag & Drop (ZERO resource-deposit buttons!)
            if (furnaceInputSlotBtn != null) furnaceInputSlotBtn.onClick.AddListener(WithdrawFurnaceInput);
            if (furnaceCoalSlotBtn != null) furnaceCoalSlotBtn.onClick.AddListener(WithdrawFurnaceCoal);
            if (furnaceOutputSlotBtn != null) furnaceOutputSlotBtn.onClick.AddListener(CollectFurnaceOutput);
            HideLegacyDepositButton(furnaceDepositCopperBtn);
            HideLegacyDepositButton(furnaceDepositIronBtn);
            HideLegacyDepositButton(furnaceDepositCopperDustBtn);
            HideLegacyDepositButton(furnaceDepositIronDustBtn);
            HideLegacyDepositButton(furnaceDepositIronIngotBtn);
            HideLegacyDepositButton(furnaceDepositCoalBtn);
            HideLegacyDepositButton(furnaceDepositSandBtn);

            // Coal Generator — PURE Drag & Drop Fuel Slot (ZERO deposit/withdraw buttons!)
            HideLegacyDepositButton(coalGenDepositBtn);
            HideLegacyDepositButton(coalGenWithdrawBtn);
            EnsureCoalGenDragSlot();

            // Ore Crusher — PURE Drag & Drop (ZERO resource-deposit buttons!)
            if (crusherInputSlotBtn != null) crusherInputSlotBtn.onClick.AddListener(WithdrawCrusherInput);
            if (crusherOutputSlotBtn != null) crusherOutputSlotBtn.onClick.AddListener(CollectCrusherOutput);
            HideLegacyDepositButton(crusherDepositCopperBtn);
            HideLegacyDepositButton(crusherDepositIronBtn);

            // Auto Sawmill
            if (sawmillCollectBtn != null) sawmillCollectBtn.onClick.AddListener(CollectSawmillWood);

            // Roost Single
            if (roostSingleChickenSlotBtn != null) roostSingleChickenSlotBtn.onClick.AddListener(WithdrawRoostChicken);
            if (roostSingleOutputSlotBtn != null) roostSingleOutputSlotBtn.onClick.AddListener(CollectRoostOutput);
            if (roostSingleInsertChickenBtns != null)
            {
                for (int i = 0; i < roostSingleInsertChickenBtns.Length; i++)
                    HideLegacyDepositButton(roostSingleInsertChickenBtns[i]);
            }

            // Roost Breeder — PURE Drag & Drop (ZERO chicken insert buttons!)
            if (roostBreederParentABtn != null) roostBreederParentABtn.onClick.AddListener(() => WithdrawBreederParent(true));
            if (roostBreederParentBBtn != null) roostBreederParentBBtn.onClick.AddListener(() => WithdrawBreederParent(false));
            if (roostBreederOffspringBtn != null) roostBreederOffspringBtn.onClick.AddListener(CollectBreederOffspring);
            if (roostBreederInsertChickenBtns != null)
            {
                for (int i = 0; i < roostBreederInsertChickenBtns.Length; i++)
                    HideLegacyDepositButton(roostBreederInsertChickenBtns[i]);
            }

            // Roost Collector
            if (roostCollectorCollectAllBtn != null) roostCollectorCollectAllBtn.onClick.AddListener(CollectAllFromRoostCollector);

            // Hide stray legacy floating side-gauge strips & attach CompactWindowScaler on all 7 machine windows!
            GameObject[] allRoots = { furnacePanelRoot, coalGenPanelRoot, crusherPanelRoot, sawmillPanelRoot, roostSinglePanelRoot, roostBreederPanelRoot, roostCollectorPanelRoot };
            for (int i = 0; i < allRoots.Length; i++)
            {
                if (allRoots[i] == null) continue;
                HideStrayGaugeStrips(allRoots[i]);
                Transform card = allRoots[i].transform.childCount > 0 ? allRoots[i].transform.GetChild(0) : allRoots[i].transform;
                if (card != null) CompactWindowScaler.EnsureOn(card.gameObject, 492f, respectTopHud: true);
            }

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
        }

        private void NormalizeLegacyMachinePanelRetina(GameObject panelRoot)
        {
            if (panelRoot == null) return;
            var rm = PortraitLayoutManager.GetMetrics();
            Transform card = panelRoot.transform.childCount > 0 ? panelRoot.transform.GetChild(0) : panelRoot.transform;
            if (card == null) return;

            // Enforce exact 1:1 square (56x56 pt) on EVERY interactive slot inside this legacy machine panel!
            var allDrags = card.GetComponentsInChildren<DraggableSlotUI>(true);
            for (int i = 0; i < allDrags.Length; i++)
            {
                var rt = allDrags[i].GetComponent<RectTransform>();
                if (rt == null) continue;
                rt.localScale = Vector3.one;

                // Convert any stretch-anchored legacy slot into a centered exact 1:1 square so it NEVER distorts!
                if (!Mathf.Approximately(rt.anchorMin.x, rt.anchorMax.x) || !Mathf.Approximately(rt.anchorMin.y, rt.anchorMax.y))
                {
                    Vector2 center = (rt.anchorMin + rt.anchorMax) * 0.5f;
                    rt.anchorMin = center;
                    rt.anchorMax = center;
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.anchoredPosition = Vector2.zero;
                }
                rt.sizeDelta = new Vector2(rm.slotSize, rm.slotSize);

                var le = rt.GetComponent<LayoutElement>();
                if (le != null)
                {
                    le.minWidth = rm.slotSize; le.preferredWidth = rm.slotSize;
                    le.minHeight = rm.slotSize; le.preferredHeight = rm.slotSize;
                }
                var ic = rt.Find("Icon")?.GetComponent<Image>();
                if (ic != null) ic.preserveAspect = true;
            }

            // Ensure legacy machine header title stays cleanly inset inside the ornate frame border
            var hdrTr = card.Find("Title") as RectTransform ?? card.Find("Header") as RectTransform;
            if (hdrTr != null && hdrTr.anchorMin.x < 0.05f)
            {
                hdrTr.anchorMin = new Vector2(0.055f, hdrTr.anchorMin.y);
                hdrTr.anchorMax = new Vector2(Mathf.Min(hdrTr.anchorMax.x, 0.80f), hdrTr.anchorMax.y);
                hdrTr.offsetMin = Vector2.zero;
                hdrTr.offsetMax = Vector2.zero;
            }

            // Upgrade all legacy text font sizes cleanly to Retina scale & convert to SDF TextMeshProUGUI
            var txts = card.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < txts.Length; i++)
            {
                var t = txts[i];
                if (t == null) continue;
                string n = t.gameObject.name;
                if (n == "Title" || n == "Header" || n == "TitleText")
                {
                    t.fontSize = rm.titleFontPx;
                    t.fontStyle = FontStyle.Bold;
                }
                else if (n == "Count" || n.EndsWith("Count"))
                {
                    t.fontSize = rm.counterFontPx;
                    t.fontStyle = FontStyle.Bold;
                }
                else if (n.Contains("Status"))
                {
                    t.fontSize = rm.statusFontPx;
                    t.fontStyle = FontStyle.Bold;
                }
                else if (t.fontSize < rm.labelFontPx)
                {
                    t.fontSize = rm.labelFontPx;
                }
            }

            PortraitLayoutManager.PolishWindowRetina(card, rm);
        }

        public void OpenFurnace(ElectricFurnace furnace)
        {
            if (furnace == null || furnacePanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            CloseAll();
            ActiveFurnace = furnace;
            furnacePanelRoot.SetActive(true);
            NormalizeLegacyMachinePanelRetina(furnacePanelRoot);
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
            NormalizeLegacyMachinePanelRetina(coalGenPanelRoot);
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
            NormalizeLegacyMachinePanelRetina(crusherPanelRoot);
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
            NormalizeLegacyMachinePanelRetina(sawmillPanelRoot);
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
            NormalizeLegacyMachinePanelRetina(roostSinglePanelRoot);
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
            NormalizeLegacyMachinePanelRetina(roostBreederPanelRoot);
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
            NormalizeLegacyMachinePanelRetina(roostCollectorPanelRoot);
            RefreshRoostCollectorUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenFluxNode(FluxNode flux)
        {
            if (flux == null) return;
            OpenMachineNetwork(flux);
        }

        public void OpenMachineNetwork(Component machineComp)
        {
            if (machineComp == null) return;
            var node = NetworkNodeComponent.EnsureOn(machineComp.gameObject);
            var netUI = FindAnyObjectByType<LogisticsNetworkUIManager>();
            if (netUI != null) netUI.OpenForMachine(node);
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
            // Hide stray legacy floating side-gauge strips & attach CompactWindowScaler on all 7 machine windows!
            GameObject[] allRoots = { furnacePanelRoot, coalGenPanelRoot, crusherPanelRoot, sawmillPanelRoot, roostSinglePanelRoot, roostBreederPanelRoot, roostCollectorPanelRoot };
            for (int i = 0; i < allRoots.Length; i++)
            {
                if (allRoots[i] == null) continue;
                HideStrayGaugeStrips(allRoots[i]);
                Transform card = allRoots[i].transform.childCount > 0 ? allRoots[i].transform.GetChild(0) : allRoots[i].transform;
                if (card != null) CompactWindowScaler.EnsureOn(card.gameObject, 492f, respectTopHud: true);
            }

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

        private static bool IsClickSuppressed(Button btn)
        {
            if (btn == null) return false;
            var d = btn.GetComponent<DraggableSlotUI>();
            return d != null && d.ShouldSuppressClick;
        }

        public void WithdrawFurnaceInput()
        {
            if (IsClickSuppressed(furnaceInputSlotBtn)) return;
            if (ActiveFurnace == null || inventory == null || !ActiveFurnace.HasInput) return;
            if (!inventory.CanAddResource(ActiveFurnace.InputType)) return;
            int taken = ActiveFurnace.RemovePrimaryInput(ActiveFurnace.InputCount, out ResourceType t);
            if (taken > 0) inventory.TryAddResource(t, taken);
            RefreshFurnaceUI();
        }

        public void WithdrawFurnaceCoal()
        {
            if (IsClickSuppressed(furnaceCoalSlotBtn)) return;
            if (ActiveFurnace == null || inventory == null || ActiveFurnace.SecondaryCoalCount <= 0) return;
            if (!inventory.CanAddResource(ResourceType.Coal)) return;
            int taken = ActiveFurnace.RemoveSecondaryCoal(ActiveFurnace.SecondaryCoalCount);
            if (taken > 0) inventory.TryAddResource(ResourceType.Coal, taken);
            RefreshFurnaceUI();
        }

        public void CollectFurnaceOutput()
        {
            if (IsClickSuppressed(furnaceOutputSlotBtn)) return;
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
            if (IsClickSuppressed(coalGenWithdrawBtn)) return;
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
            if (IsClickSuppressed(crusherInputSlotBtn)) return;
            if (ActiveCrusher == null || inventory == null || !ActiveCrusher.HasInput) return;
            if (!inventory.CanAddResource(ActiveCrusher.InputType)) return;
            int taken = ActiveCrusher.RemoveInput(ActiveCrusher.InputCount, out ResourceType t);
            if (taken > 0) inventory.TryAddResource(t, taken);
            RefreshCrusherUI();
        }

        public void CollectCrusherOutput()
        {
            if (IsClickSuppressed(crusherOutputSlotBtn)) return;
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
            if (IsClickSuppressed(roostSingleChickenSlotBtn)) return;
            if (ActiveRoostSingle == null || inventory == null || !ActiveRoostSingle.HasChicken) return;
            if (!inventory.CanAddResource(ActiveRoostSingle.ChickenType)) return;
            if (ActiveRoostSingle.RemoveChicken(out ResourceType removed))
                inventory.TryAddResource(removed, 1);
            RefreshRoostSingleUI();
        }

        public void CollectRoostOutput()
        {
            if (IsClickSuppressed(roostSingleOutputSlotBtn)) return;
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
            if (IsClickSuppressed(isParentA ? roostBreederParentABtn : roostBreederParentBBtn)) return;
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
            if (IsClickSuppressed(roostBreederOffspringBtn)) return;
            if (ActiveRoostBreeder == null || inventory == null || !ActiveRoostBreeder.HasOffspring) return;
            if (!inventory.CanAddResource(ActiveRoostBreeder.OffspringType)) return;
            int taken = ActiveRoostBreeder.CollectOffspring(ActiveRoostBreeder.OffspringCount, out ResourceType t);
            if (taken > 0) inventory.TryAddResource(t, taken);
            RefreshRoostBreederUI();
        }

        public void RefreshActiveUI()
        {
            if (ActiveFurnace != null) RefreshFurnaceUI();
            if (ActiveCoalGen != null) RefreshCoalGenUI();
            if (ActiveCrusher != null) RefreshCrusherUI();
            if (ActiveSawmill != null) RefreshSawmillUI();
            if (ActiveRoostSingle != null) RefreshRoostSingleUI();
            if (ActiveRoostBreeder != null) RefreshRoostBreederUI();
            if (ActiveRoostCollector != null) RefreshRoostCollectorUI();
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

        // --- Refresh Methods ---
        private void RefreshFurnaceUI()
        {
            if (ActiveFurnace == null || inventory == null) return;
            float feNorm = ActiveFurnace.EnergyStored / Mathf.Max(1f, ActiveFurnace.EnergyCapacity);
            if (furnaceEnergyFill != null) furnaceEnergyFill.fillAmount = feNorm;
            if (furnaceEnergyGaugeFill != null) furnaceEnergyGaugeFill.fillAmount = feNorm;
            if (furnaceEnergyText != null) furnaceEnergyText.text = $"ÉNERGIE : {Mathf.RoundToInt(ActiveFurnace.EnergyStored)} / {Mathf.RoundToInt(ActiveFurnace.EnergyCapacity)} FE (20 FE/t)";
            if (furnaceProgressFill != null) furnaceProgressFill.fillAmount = ActiveFurnace.SmeltProgressNormalized;
            if (furnaceArrowGaugeFill != null) furnaceArrowGaugeFill.fillAmount = ActiveFurnace.SmeltProgressNormalized;
            if (furnaceProgressText != null) furnaceProgressText.text = $"FONTE : {Mathf.RoundToInt(ActiveFurnace.SmeltProgressNormalized * 100f)}%";

            bool working = ActiveFurnace.SmeltProgress > 0.001f || (ActiveFurnace.HasInput && ActiveFurnace.EnergyStored >= ElectricFurnace.FE_PER_TICK);
            string st = working ? "En cours (Fonte)" : (ActiveFurnace.EnergyStored < ElectricFurnace.FE_PER_TICK ? "Manque d'énergie" : (!ActiveFurnace.HasInput ? "Entrée vide" : "Sortie pleine"));
            MachineHUDController.FindOrGet()?.UpdateStatusBadge(furnaceStatusLed, furnaceStatusText, working, st);

            SetSlot(furnaceInputIcon, furnaceInputCount, ActiveFurnace.HasInput, ActiveFurnace.InputType, ActiveFurnace.InputCount);
            SetSlot(furnaceCoalIcon, furnaceCoalCount, ActiveFurnace.SecondaryCoalCount > 0, ResourceType.Coal, ActiveFurnace.SecondaryCoalCount);
            SetSlot(furnaceOutputIcon, furnaceOutputCount, ActiveFurnace.HasOutput, ActiveFurnace.OutputType, ActiveFurnace.OutputCount);

            if (furnaceDepositCopperBtn != null) furnaceDepositCopperBtn.interactable = inventory.GetResourceCount(ResourceType.RawCopper) > 0;
            if (furnaceDepositIronBtn != null) furnaceDepositIronBtn.interactable = inventory.GetResourceCount(ResourceType.RawIron) > 0;
            if (furnaceDepositCopperDustBtn != null) furnaceDepositCopperDustBtn.interactable = inventory.GetResourceCount(ResourceType.CopperDust) > 0;
            if (furnaceDepositIronDustBtn != null) furnaceDepositIronDustBtn.interactable = inventory.GetResourceCount(ResourceType.IronDust) > 0;
            if (furnaceDepositIronIngotBtn != null) furnaceDepositIronIngotBtn.interactable = inventory.GetResourceCount(ResourceType.IronIngot) > 0;
            if (furnaceDepositCoalBtn != null) furnaceDepositCoalBtn.interactable = inventory.GetResourceCount(ResourceType.Coal) > 0;
            if (furnaceDepositSandBtn != null) furnaceDepositSandBtn.interactable = inventory.GetResourceCount(ResourceType.Sand) > 0;
        }

        private void RefreshCoalGenUI()
        {
            if (ActiveCoalGen == null || inventory == null) return;
            float feNorm = ActiveCoalGen.EnergyStored / Mathf.Max(1f, ActiveCoalGen.EnergyCapacity);
            if (coalGenEnergyFill != null) coalGenEnergyFill.fillAmount = feNorm;
            if (coalGenEnergyGaugeFill != null) coalGenEnergyGaugeFill.fillAmount = feNorm;
            if (coalGenEnergyText != null) coalGenEnergyText.text = $"ÉNERGIE : {Mathf.RoundToInt(ActiveCoalGen.EnergyStored)} / {Mathf.RoundToInt(ActiveCoalGen.EnergyCapacity)} FE (+40 FE/t)";

            bool burning = ActiveCoalGen.BurnTimeRemaining > 0.05f;
            bool batteryFull = ActiveCoalGen.EnergyStored >= ActiveCoalGen.EnergyCapacity - 0.5f;
            bool hasFuel = ActiveCoalGen.CoalStored > 0;

            float burnPct = burning
                ? Mathf.Clamp01(ActiveCoalGen.BurnTimeRemaining / Mathf.Max(0.1f, ActiveCoalGen.coalBurnDurationSeconds))
                : (batteryFull ? 1f : 0f);
            if (coalGenBurnFill != null)
            {
                coalGenBurnFill.fillAmount = burnPct;
                coalGenBurnFill.color = burning
                    ? new Color(0.20f, 0.84f, 0.42f, 1f)
                    : (batteryFull ? new Color(0.18f, 0.78f, 0.96f, 1f) : new Color(0.75f, 0.34f, 0.16f, 1f));
            }
            if (coalGenFlameGaugeFill != null) coalGenFlameGaugeFill.fillAmount = burnPct;

            string statusBanner;
            string badgeText;
            bool badgeActive;
            if (burning)
            {
                statusBanner = $"EN PRODUCTION  •  {ActiveCoalGen.BurnTimeRemaining:F1}s restantes";
                badgeText = "EN PRODUCTION";
                badgeActive = true;
            }
            else if (batteryFull)
            {
                statusBanner = "BATTERIE PLEINE  (2000 / 2000 FE)";
                badgeText = "BATTERIE PLEINE";
                badgeActive = true;
            }
            else if (!hasFuel)
            {
                statusBanner = "SANS CARBURANT  —  Glissez du Charbon ci-dessous";
                badgeText = "SANS CARBURANT";
                badgeActive = false;
            }
            else
            {
                statusBanner = "EN PRODUCTION (+40 FE/t)";
                badgeText = "EN PRODUCTION";
                badgeActive = true;
            }

            if (coalGenBurnText != null) coalGenBurnText.text = statusBanner;
            if (coalGenStockText != null) coalGenStockText.text = $"CHARBON EN RÉSERVE : {ActiveCoalGen.CoalStored} / {ActiveCoalGen.maxCoalBuffer} (Glissez du Charbon ici)";
            if (_coalGenFuelIcon != null && _coalGenFuelCount != null)
                SetSlot(_coalGenFuelIcon, _coalGenFuelCount, hasFuel, ResourceType.Coal, ActiveCoalGen.CoalStored);

            MachineHUDController.FindOrGet()?.UpdateStatusBadge(coalGenStatusLed, coalGenStatusText, badgeActive, badgeText);
        }

        private static void HideStrayGaugeStrips(GameObject panelRoot)
        {
            if (panelRoot == null) return;
            foreach (var t in panelRoot.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.name.Contains("GaugesStrip"))
                    t.gameObject.SetActive(false);
            }
        }

        private Image _coalGenFuelIcon;
        private Text _coalGenFuelCount;

        private void HideLegacyDepositButton(Button btn)
        {
            if (btn == null) return;
            btn.onClick.RemoveAllListeners();
            btn.gameObject.SetActive(false);
            // Also collapse parent row container if ALL sibling buttons in it are now inactive
            Transform parent = btn.transform.parent;
            if (parent != null && parent.name.IndexOf("Deposit", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                (parent != null && parent.name.IndexOf("Insert", System.StringComparison.OrdinalIgnoreCase) >= 0) ||
                (parent != null && parent.name.IndexOf("Quick", System.StringComparison.OrdinalIgnoreCase) >= 0))
            {
                bool anyActive = false;
                for (int i = 0; i < parent.childCount; i++)
                    if (parent.GetChild(i).gameObject.activeSelf) { anyActive = true; break; }
                if (!anyActive) parent.gameObject.SetActive(false);
            }
        }

        private void EnsureCoalGenDragSlot()
        {
            if (coalGenPanelRoot == null || _coalGenFuelIcon != null) return;
            Transform host = coalGenPanelRoot.transform.Find("Window/BodyStack/FuelSlotHost")
                             ?? (coalGenDepositBtn != null ? coalGenDepositBtn.transform.parent : coalGenPanelRoot.transform);
            if (host == null) return;
            host.gameObject.SetActive(true);

            var slotGo = new GameObject("Slot_CoalGenFuel", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            slotGo.transform.SetParent(host, false);
            var rt = slotGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(110f, 102f);
            var le = slotGo.GetComponent<LayoutElement>();
            le.minWidth = 110f; le.preferredWidth = 110f; le.minHeight = 102f; le.preferredHeight = 102f;
            slotGo.GetComponent<Image>().color = new Color(0.14f, 0.20f, 0.28f, 0.96f);

            var drag = DraggableSlotUI.Bind(slotGo, DragSlotKind.CoalGenFuel, 0);
            slotGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (drag != null && drag.ShouldSuppressClick) return;
                WithdrawCoalFromGenerator();
            });

            Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var icGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            icGo.transform.SetParent(slotGo.transform, false);
            var icRt = icGo.GetComponent<RectTransform>();
            icRt.anchorMin = new Vector2(0.18f, 0.26f); icRt.anchorMax = new Vector2(0.82f, 0.88f);
            icRt.offsetMin = Vector2.zero; icRt.offsetMax = Vector2.zero;
            _coalGenFuelIcon = icGo.GetComponent<Image>();
            _coalGenFuelIcon.preserveAspect = true;
            _coalGenFuelIcon.raycastTarget = false;

            var cntGo = new GameObject("Count", typeof(RectTransform), typeof(Text));
            cntGo.transform.SetParent(slotGo.transform, false);
            var cntRt = cntGo.GetComponent<RectTransform>();
            cntRt.anchorMin = new Vector2(0f, 0.02f); cntRt.anchorMax = new Vector2(1f, 0.28f);
            cntRt.offsetMin = Vector2.zero; cntRt.offsetMax = Vector2.zero;
            _coalGenFuelCount = cntGo.GetComponent<Text>();
            _coalGenFuelCount.font = f; _coalGenFuelCount.fontSize = 14; _coalGenFuelCount.fontStyle = FontStyle.Bold;
            _coalGenFuelCount.alignment = TextAnchor.MiddleCenter; _coalGenFuelCount.color = Color.white;
            _coalGenFuelCount.raycastTarget = false;
        }

        private void RefreshCrusherUI()
        {
            if (ActiveCrusher == null || inventory == null) return;
            float feNorm = ActiveCrusher.EnergyStored / Mathf.Max(1f, ActiveCrusher.EnergyCapacity);
            if (crusherEnergyFill != null) crusherEnergyFill.fillAmount = feNorm;
            if (crusherEnergyGaugeFill != null) crusherEnergyGaugeFill.fillAmount = feNorm;
            if (crusherEnergyText != null) crusherEnergyText.text = $"ÉNERGIE : {Mathf.RoundToInt(ActiveCrusher.EnergyStored)} / {Mathf.RoundToInt(ActiveCrusher.EnergyCapacity)} FE (25 FE/t)";
            if (crusherProgressFill != null) crusherProgressFill.fillAmount = ActiveCrusher.CrushProgressNormalized;
            if (crusherArrowGaugeFill != null) crusherArrowGaugeFill.fillAmount = ActiveCrusher.CrushProgressNormalized;
            if (crusherProgressText != null) crusherProgressText.text = $"BROYAGE x2 : {Mathf.RoundToInt(ActiveCrusher.CrushProgressNormalized * 100f)}%";

            string st = ActiveCrusher.IsCrushing ? "En cours (Broyage x2)" : (ActiveCrusher.EnergyStored < OreCrusher.FE_PER_TICK ? "Manque d'énergie" : (!ActiveCrusher.HasInput ? "Entrée vide" : "Sortie pleine"));
            MachineHUDController.FindOrGet()?.UpdateStatusBadge(crusherStatusLed, crusherStatusText, ActiveCrusher.IsCrushing, st);

            SetSlot(crusherInputIcon, crusherInputCount, ActiveCrusher.HasInput, ActiveCrusher.InputType, ActiveCrusher.InputCount);
            SetSlot(crusherOutputIcon, crusherOutputCount, ActiveCrusher.HasOutput, ActiveCrusher.OutputType, ActiveCrusher.OutputCount);

            if (crusherDepositCopperBtn != null) crusherDepositCopperBtn.interactable = inventory.GetResourceCount(ResourceType.RawCopper) > 0;
            if (crusherDepositIronBtn != null) crusherDepositIronBtn.interactable = inventory.GetResourceCount(ResourceType.RawIron) > 0;
        }

        private void RefreshSawmillUI()
        {
            if (ActiveSawmill == null || inventory == null) return;
            float feNorm = ActiveSawmill.EnergyStored / Mathf.Max(1f, ActiveSawmill.EnergyCapacity);
            if (sawmillEnergyFill != null) sawmillEnergyFill.fillAmount = feNorm;
            if (sawmillEnergyGaugeFill != null) sawmillEnergyGaugeFill.fillAmount = feNorm;
            if (sawmillEnergyText != null) sawmillEnergyText.text = $"ÉNERGIE : {Mathf.RoundToInt(ActiveSawmill.EnergyStored)} / {Mathf.RoundToInt(ActiveSawmill.EnergyCapacity)} FE (15 FE/t)";
            if (sawmillProgressFill != null) sawmillProgressFill.fillAmount = ActiveSawmill.ProgressNormalized;
            if (sawmillArrowGaugeFill != null) sawmillArrowGaugeFill.fillAmount = ActiveSawmill.ProgressNormalized;
            if (sawmillProgressText != null) sawmillProgressText.text = $"SCIAGE (+2 Bois / 3s) : {Mathf.RoundToInt(ActiveSawmill.ProgressNormalized * 100f)}%";
            if (sawmillStockText != null) sawmillStockText.text = $"BOIS EN RÉSERVE : {ActiveSawmill.WoodStored} / {AutoSawmill.MAX_WOOD_BUFFER}";
            if (sawmillCollectBtn != null) sawmillCollectBtn.interactable = ActiveSawmill.WoodStored > 0;

            string st = ActiveSawmill.IsRunning ? "En cours (+2 Bois)" : (ActiveSawmill.EnergyStored < AutoSawmill.FE_PER_TICK ? "Manque d'énergie" : "Sortie pleine");
            MachineHUDController.FindOrGet()?.UpdateStatusBadge(sawmillStatusLed, sawmillStatusText, ActiveSawmill.IsRunning, st);
        }

        private void RefreshRoostSingleUI()
        {
            if (ActiveRoostSingle == null || inventory == null) return;
            if (roostSingleProgressFill != null) roostSingleProgressFill.fillAmount = ActiveRoostSingle.LayProgressNormalized;
            if (roostSingleArrowGaugeFill != null) roostSingleArrowGaugeFill.fillAmount = ActiveRoostSingle.LayProgressNormalized;
            if (roostSingleProgressText != null) roostSingleProgressText.text = ActiveRoostSingle.HasChicken
                ? $"PONTE ({ResourceNode.GetMaterialDisplayName(ActiveRoostSingle.OutputResourceType)} / 4s) : {Mathf.RoundToInt(ActiveRoostSingle.LayProgressNormalized * 100f)}%"
                : "GLISSEZ UNE POULE DEPUIS L'INVENTAIRE (0 FE)";

            bool working = ActiveRoostSingle.HasChicken && ActiveRoostSingle.OutputCount < RoostSingle.MAX_OUTPUT_BUFFER;
            string st = working ? "En cours (Ponte)" : (!ActiveRoostSingle.HasChicken ? "Entrée vide (Poule)" : "Sortie pleine");
            MachineHUDController.FindOrGet()?.UpdateStatusBadge(roostSingleStatusLed, roostSingleStatusText, working, st);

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
            float feNorm = ActiveRoostBreeder.EnergyStored / Mathf.Max(1f, ActiveRoostBreeder.EnergyCapacity);
            if (roostBreederEnergyFill != null) roostBreederEnergyFill.fillAmount = feNorm;
            if (roostBreederEnergyGaugeFill != null) roostBreederEnergyGaugeFill.fillAmount = feNorm;
            if (roostBreederEnergyText != null) roostBreederEnergyText.text = $"ÉNERGIE : {Mathf.RoundToInt(ActiveRoostBreeder.EnergyStored)} / {Mathf.RoundToInt(ActiveRoostBreeder.EnergyCapacity)} FE (10 FE/t)";
            if (roostBreederProgressFill != null) roostBreederProgressFill.fillAmount = ActiveRoostBreeder.BreedProgressNormalized;
            if (roostBreederHeartGaugeFill != null) roostBreederHeartGaugeFill.fillAmount = ActiveRoostBreeder.BreedProgressNormalized;
            if (roostBreederProgressText != null) roostBreederProgressText.text = $"ÉCLOSION (8s) : {Mathf.RoundToInt(ActiveRoostBreeder.BreedProgressNormalized * 100f)}%";

            bool working = ActiveRoostBreeder.HasParentA && ActiveRoostBreeder.HasParentB && ActiveRoostBreeder.EnergyStored >= RoostBreeder.FE_PER_TICK;
            string st = working ? "En cours (Reproduction)" : (ActiveRoostBreeder.EnergyStored < RoostBreeder.FE_PER_TICK ? "Manque d'énergie" : "Parents manquants");
            MachineHUDController.FindOrGet()?.UpdateStatusBadge(roostBreederStatusLed, roostBreederStatusText, working, st);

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
            float feNorm = ActiveRoostCollector.EnergyStored / Mathf.Max(1f, ActiveRoostCollector.EnergyCapacity);
            if (roostCollectorEnergyFill != null) roostCollectorEnergyFill.fillAmount = feNorm;
            if (roostCollectorEnergyGaugeFill != null) roostCollectorEnergyGaugeFill.fillAmount = feNorm;
            if (roostCollectorEnergyText != null) roostCollectorEnergyText.text = $"ÉNERGIE : {Mathf.RoundToInt(ActiveRoostCollector.EnergyStored)} / {Mathf.RoundToInt(ActiveRoostCollector.EnergyCapacity)} FE (15 FE/t • Rayon 12m)";

            bool working = ActiveRoostCollector.EnergyStored >= RoostCollector.FE_PER_COLLECT_TICK;
            MachineHUDController.FindOrGet()?.UpdateStatusBadge(roostCollectorStatusLed, roostCollectorStatusText, working, working ? "En cours (Aspiration 12m)" : "Manque d'énergie");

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
