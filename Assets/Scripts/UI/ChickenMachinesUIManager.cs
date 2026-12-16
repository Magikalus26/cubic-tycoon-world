using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Dedicated Bio-themed mobile HUD (MachineHUDController) for the Chickens/Roost Overhaul:
    /// 1) Couveuse à Poules (ChickenIncubator) : Craft ONLY the 3 starter chickens (Wood, Stone, Gravel)
    /// 2) Nid de Reproduction (ChickenBreederBlock) : 2 Parent Slots + Heart Progress Gauge (10s) + Live Odds + Output Slot
    /// Fully compatible with iPhone 16e Portrait/Landscape & MobileScrollRectFixer!
    /// </summary>
    public class ChickenMachinesUIManager : MonoBehaviour
    {
        public static ChickenMachinesUIManager Instance { get; private set; }

        public InventorySystem inventory;
        public PlayerMining playerMining;

        public ChickenIncubator ActiveIncubator { get; private set; }
        public ChickenBreederBlock ActiveBreeder { get; private set; }

        public bool IsOpen => _overlayRoot != null && _overlayRoot.activeSelf;

        private static readonly ResourceType[] All7Chickens =
        {
            ResourceType.ChickenWood,
            ResourceType.ChickenStone,
            ResourceType.ChickenGravel,
            ResourceType.ChickenCoal,
            ResourceType.ChickenCopper,
            ResourceType.ChickenIron,
            ResourceType.ChickenDiamond
        };

        private GameObject _overlayRoot;
        private RectTransform _cardRt;
        private Image _cardFrameImg;
        private Image _machineIconImg;
        private Image _statusLedImg;
        private Text _statusText;
        private Text _titleText;
        private Text _subtitleText;
        private RectTransform _contentRoot;
        private ScrollRect _scrollRect;
        private Font _font;
        private float _refreshTimer;

        public static ChickenMachinesUIManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<ChickenMachinesUIManager>();
            if (Instance != null) return Instance;
            var go = new GameObject("ChickenMachinesUIManager");
            Instance = go.AddComponent<ChickenMachinesUIManager>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!IsOpen) return;
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) { CloseAll(); return; }

            _refreshTimer -= Time.deltaTime;
            if (_refreshTimer <= 0f)
            {
                _refreshTimer = 0.20f;
                RefreshPanel();
            }
        }

        public void OpenIncubator(ChickenIncubator inc)
        {
            if (inc == null) return;
            EnsureBuiltUI();
            SkillTreeManager.CloseAllMenusExcept(this);
            ClearActive();
            ActiveIncubator = inc;
            ActiveIncubator.OnIncubatorChanged += RefreshPanel;
            _overlayRoot.SetActive(true);
            _overlayRoot.transform.SetAsLastSibling();
            RefreshPanel();
            if (_scrollRect != null) _scrollRect.verticalNormalizedPosition = 1f;
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OpenBreeder(ChickenBreederBlock breeder)
        {
            if (breeder == null) return;
            EnsureBuiltUI();
            SkillTreeManager.CloseAllMenusExcept(this);
            ClearActive();
            ActiveBreeder = breeder;
            ActiveBreeder.OnBreederChanged += RefreshPanel;
            _overlayRoot.SetActive(true);
            _overlayRoot.transform.SetAsLastSibling();
            RefreshPanel();
            if (_scrollRect != null) _scrollRect.verticalNormalizedPosition = 1f;
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void CloseAll()
        {
            ClearActive();
            if (_overlayRoot != null) _overlayRoot.SetActive(false);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        private void ClearActive()
        {
            if (ActiveIncubator != null) ActiveIncubator.OnIncubatorChanged -= RefreshPanel;
            if (ActiveBreeder != null) ActiveBreeder.OnBreederChanged -= RefreshPanel;
            ActiveIncubator = null;
            ActiveBreeder = null;
        }

        private void EnsureBuiltUI()
        {
            if (_overlayRoot != null) return;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();

            Canvas canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null) return;
            Transform parent = canvas.transform.Find("SafeAreaRoot") ?? canvas.transform;

            _overlayRoot = new GameObject("ChickenMachinePanel_Overlay", typeof(RectTransform), typeof(Image));
            _overlayRoot.transform.SetParent(parent, false);
            var rootRt = _overlayRoot.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero; rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero; rootRt.offsetMax = Vector2.zero;
            _overlayRoot.GetComponent<Image>().color = new Color(0.04f, 0.07f, 0.11f, 0.72f);

            var card = new GameObject("Card", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            card.transform.SetParent(_overlayRoot.transform, false);
            _cardRt = card.GetComponent<RectTransform>();
            _cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            _cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            _cardRt.pivot = new Vector2(0.5f, 0.5f);
            _cardRt.sizeDelta = new Vector2(820f, 640f);
            _cardFrameImg = card.GetComponent<Image>();
            _cardFrameImg.color = new Color(0.14f, 0.19f, 0.14f, 0.98f);

            var vlg = card.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(24, 24, 20, 20);
            vlg.spacing = 10f;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

            // Header
            var header = CreateRow(card.transform, "Header", 60f, 10f);
            var icoBox = new GameObject("IconBadge", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            icoBox.transform.SetParent(header, false);
            icoBox.GetComponent<Image>().color = new Color(0.08f, 0.12f, 0.09f, 0.94f);
            var ibLe = icoBox.GetComponent<LayoutElement>();
            ibLe.minWidth = 56f; ibLe.preferredWidth = 56f; ibLe.minHeight = 56f; ibLe.preferredHeight = 56f;
            var icoGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            icoGo.transform.SetParent(icoBox.transform, false);
            var irt = icoGo.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0.06f, 0.06f); irt.anchorMax = new Vector2(0.94f, 0.94f);
            irt.offsetMin = Vector2.zero; irt.offsetMax = Vector2.zero;
            _machineIconImg = icoGo.GetComponent<Image>();
            _machineIconImg.preserveAspect = true;

            var titleBox = new GameObject("TitleBox", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            titleBox.transform.SetParent(header, false);
            titleBox.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var tvlg = titleBox.GetComponent<VerticalLayoutGroup>();
            tvlg.spacing = 4f; tvlg.childControlWidth = true; tvlg.childControlHeight = true;
            tvlg.childForceExpandWidth = true; tvlg.childForceExpandHeight = false;
            tvlg.childAlignment = TextAnchor.MiddleLeft;
            _titleText = CreateText(titleBox.transform, "POULES", 22, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, 28f);

            var statusRow = new GameObject("StatusRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            statusRow.transform.SetParent(titleBox.transform, false);
            var srLe = statusRow.GetComponent<LayoutElement>(); srLe.minHeight = 20f; srLe.preferredHeight = 20f;
            var shlg = statusRow.GetComponent<HorizontalLayoutGroup>();
            shlg.spacing = 6f; shlg.childAlignment = TextAnchor.MiddleLeft;
            shlg.childControlWidth = false; shlg.childControlHeight = false;
            shlg.childForceExpandWidth = false; shlg.childForceExpandHeight = false;
            var ledGo = new GameObject("LED", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            ledGo.transform.SetParent(statusRow.transform, false);
            ledGo.GetComponent<RectTransform>().sizeDelta = new Vector2(16f, 16f);
            var lLe = ledGo.GetComponent<LayoutElement>(); lLe.minWidth = 16f; lLe.preferredWidth = 16f;
            _statusLedImg = ledGo.GetComponent<Image>(); _statusLedImg.preserveAspect = true;
            var stGo = new GameObject("StatusTxt", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            stGo.transform.SetParent(statusRow.transform, false);
            stGo.GetComponent<RectTransform>().sizeDelta = new Vector2(280f, 20f);
            _statusText = stGo.GetComponent<Text>();
            _statusText.font = _font; _statusText.fontSize = 13; _statusText.fontStyle = FontStyle.Bold;

            CreateButton(header, "✕", new Color(0.84f, 0.22f, 0.22f), 56f, 56f, CloseAll);

            _subtitleText = CreateText(card.transform, "", 14, FontStyle.Normal, new Color(0.95f, 0.90f, 0.65f), TextAnchor.MiddleLeft, 24f);

            // Scrollable body (iPhone 16e touch-friendly with MobileScrollRectFixer!)
            var svGo = new GameObject("ScrollView", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect), typeof(LayoutElement));
            svGo.transform.SetParent(card.transform, false);
            svGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.14f);
            var svLe = svGo.GetComponent<LayoutElement>();
            svLe.flexibleHeight = 1f; svLe.minHeight = 280f;

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(svGo.transform, false);
            _contentRoot = contentGo.GetComponent<RectTransform>();
            _contentRoot.anchorMin = new Vector2(0f, 1f);
            _contentRoot.anchorMax = new Vector2(1f, 1f);
            _contentRoot.pivot = new Vector2(0.5f, 1f);
            _contentRoot.anchoredPosition = Vector2.zero;
            _contentRoot.sizeDelta = Vector2.zero;

            var cvlg = contentGo.GetComponent<VerticalLayoutGroup>();
            cvlg.spacing = 12f; cvlg.padding = new RectOffset(8, 8, 8, 16);
            cvlg.childControlWidth = true; cvlg.childControlHeight = true;
            cvlg.childForceExpandWidth = true; cvlg.childForceExpandHeight = false;
            var csf = contentGo.GetComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _scrollRect = svGo.GetComponent<ScrollRect>();
            _scrollRect.viewport = svGo.GetComponent<RectTransform>();
            _scrollRect.content = _contentRoot;
            MobileScrollRectFixer.EnsureOn(_scrollRect);

            _overlayRoot.SetActive(false);
        }

        private void RefreshPanel()
        {
            if (!IsOpen || _contentRoot == null) return;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();

            // Clamp card cleanly for Portrait vs Landscape
            if (_cardRt != null)
            {
                bool portrait = Screen.height > Screen.width;
                _cardRt.sizeDelta = portrait ? new Vector2(880f, 1180f) : new Vector2(860f, 640f);
            }

            ClearChildren(_contentRoot);
            var hud = MachineHUDController.FindOrGet();
            if (hud != null) hud.ApplyFrameToImage(_cardFrameImg, MachineHUDCategory.Bio);

            if (ActiveIncubator != null)
                BuildIncubatorContent(ActiveIncubator, hud);
            else if (ActiveBreeder != null)
                BuildBreederContent(ActiveBreeder, hud);

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_contentRoot);
            MobileScrollRectFixer.EnsureOn(_scrollRect);
        }

        private void BuildIncubatorContent(ChickenIncubator inc, MachineHUDController hud)
        {
            _titleText.text = "COUVEUSE À POULES";
            _subtitleText.text = "Faites éclore uniquement les 3 poules de départ (Bois, Pierre, Gravier) :";
            if (_machineIconImg != null && inventory != null)
                _machineIconImg.sprite = inventory.GetIcon(ResourceType.Building_ChickenIncubator);
            hud?.UpdateStatusBadge(_statusLedImg, _statusText, true, "Chaleur active • Prêt à éclore");

            foreach (ResourceType chicken in ChickenIncubator.StarterChickens)
            {
                List<ResourceCost> costs = ChickenIncubator.GetStarterChickenCosts(chicken);
                bool canAfford = inventory != null && inventory.HasResources(costs);

                var row = new GameObject($"Card_{chicken}", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                row.transform.SetParent(_contentRoot, false);
                row.GetComponent<Image>().color = new Color(0.11f, 0.16f, 0.13f, 0.94f);
                var rLe = row.GetComponent<LayoutElement>();
                rLe.minHeight = 96f; rLe.preferredHeight = 98f;
                var hlg = row.GetComponent<HorizontalLayoutGroup>();
                hlg.padding = new RectOffset(14, 14, 10, 10); hlg.spacing = 12f;
                hlg.childAlignment = TextAnchor.MiddleLeft;
                hlg.childControlWidth = true; hlg.childControlHeight = true;
                hlg.childForceExpandWidth = false; hlg.childForceExpandHeight = false;

                // Chicken 3D Icon
                var icGo = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                icGo.transform.SetParent(row.transform, false);
                var icImg = icGo.GetComponent<Image>();
                icImg.sprite = inventory != null ? inventory.GetIcon(chicken) : null;
                icImg.preserveAspect = true;
                var icLe = icGo.GetComponent<LayoutElement>();
                icLe.minWidth = 72f; icLe.preferredWidth = 72f; icLe.minHeight = 72f; icLe.preferredHeight = 72f;

                // Info column
                var info = new GameObject("Info", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
                info.transform.SetParent(row.transform, false);
                info.GetComponent<LayoutElement>().flexibleWidth = 1f;
                var ivlg = info.GetComponent<VerticalLayoutGroup>();
                ivlg.spacing = 4f; ivlg.childControlWidth = true; ivlg.childControlHeight = true;

                CreateText(info.transform, ResourceNode.GetMaterialDisplayName(chicken), 20, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, 28f);

                var parts = new string[costs.Count];
                for (int i = 0; i < costs.Count; i++)
                {
                    int owned = inventory != null ? inventory.GetResourceCount(costs[i].resourceType) : 0;
                    string hex = owned >= costs[i].amount ? "#6DFF7C" : "#FF6E64";
                    parts[i] = $"<color={hex}>{owned}/{costs[i].amount} {ResourceNode.GetMaterialDisplayName(costs[i].resourceType)}</color>";
                }
                var costTxt = CreateText(info.transform, string.Join("  +  ", parts), 15, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, 24f);
                costTxt.supportRichText = true;

                ResourceType captured = chicken;
                var btn = CreateButton(row.transform, canAfford ? "ÉCLORE" : "MANQUANT",
                    canAfford ? new Color(0.18f, 0.78f, 0.36f) : new Color(0.32f, 0.35f, 0.40f), 144f, 60f,
                    () =>
                    {
                        inc.TryCraftStarterChicken(captured, inventory, playerMining);
                        RefreshPanel();
                    });
                btn.interactable = canAfford;
            }
        }

        private void BuildBreederContent(ChickenBreederBlock br, MachineHUDController hud)
        {
            _titleText.text = "NID DE REPRODUCTION GÉNÉTIQUE";
            _subtitleText.text = ChickenBreederBlock.DescribeOdds(br.HasParentA, br.ParentA, br.HasParentB, br.ParentB);
            if (_machineIconImg != null && inventory != null)
                _machineIconImg.sprite = inventory.GetIcon(ResourceType.Building_ChickenBreeder);

            string st = br.CanBreedNow
                ? $"Reproduction ({Mathf.RoundToInt(br.BreedProgressNormalized * 100f)}% • {br.ActiveCycleDuration:F0}s)"
                : (!br.HasParentA || !br.HasParentB ? "Placez 2 Poules Parents" : "Sortie pleine");
            hud?.UpdateStatusBadge(_statusLedImg, _statusText, br.CanBreedNow, st);

            // Progress Bar
            var barBg = new GameObject("ProgressBarBg", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            barBg.transform.SetParent(_contentRoot, false);
            barBg.GetComponent<Image>().color = new Color(0.08f, 0.11f, 0.14f, 0.95f);
            barBg.GetComponent<LayoutElement>().minHeight = 32f;

            var barFillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            barFillGo.transform.SetParent(barBg.transform, false);
            var bfrt = barFillGo.GetComponent<RectTransform>();
            bfrt.anchorMin = Vector2.zero; bfrt.anchorMax = Vector2.one;
            bfrt.offsetMin = new Vector2(3f, 3f); bfrt.offsetMax = new Vector2(-3f, -3f);
            var barFill = barFillGo.GetComponent<Image>();
            barFill.color = new Color(0.95f, 0.28f, 0.44f);
            barFill.type = Image.Type.Filled;
            barFill.fillMethod = Image.FillMethod.Horizontal;
            barFill.fillAmount = br.BreedProgressNormalized;

            var barLbl = CreateText(barBg.transform,
                $"CYCLE : {Mathf.RoundToInt(br.BreedProgressNormalized * 100f)}%  •  Litière boost : {br.BeddingCount}/{ChickenBreederBlock.MAX_BEDDING_STACK}",
                14, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            var blRt = barLbl.GetComponent<RectTransform>();
            blRt.anchorMin = Vector2.zero; blRt.anchorMax = Vector2.one;
            blRt.offsetMin = Vector2.zero; blRt.offsetMax = Vector2.zero;

            // Main Slots Row: [Parent A] + [Heart Gauge] + [Parent B] -> [Output Offspring]
            var slotsRow = CreateRow(_contentRoot, "BreederSlots", 136f, 10f);

            CreateSlotBox(slotsRow, "PARENT A", br.HasParentA, br.ParentA, br.HasParentA ? 1 : 0, () =>
            {
                if (inventory != null && br.HasParentA && inventory.CanAddResource(br.ParentA))
                {
                    if (br.RemoveParentA(out ResourceType t)) inventory.TryAddResource(t, 1);
                    RefreshPanel();
                }
            });

            if (hud != null && hud.heartEmpty != null)
            {
                hud.CreateHeartGauge(slotsRow, new Vector2(68f, 68f), out Image heartFill);
                heartFill.fillAmount = br.BreedProgressNormalized;
            }

            CreateSlotBox(slotsRow, "PARENT B", br.HasParentB, br.ParentB, br.HasParentB ? 1 : 0, () =>
            {
                if (inventory != null && br.HasParentB && inventory.CanAddResource(br.ParentB))
                {
                    if (br.RemoveParentB(out ResourceType t)) inventory.TryAddResource(t, 1);
                    RefreshPanel();
                }
            });

            if (hud != null && hud.arrowEmpty != null)
            {
                hud.CreateArrowGauge(slotsRow, new Vector2(64f, 48f), out Image arrowFill);
                arrowFill.fillAmount = br.BreedProgressNormalized;
            }

            CreateSlotBox(slotsRow, "SORTIE", br.HasOutput, br.OffspringType, br.OffspringCount, () =>
            {
                if (inventory != null && br.HasOutput && inventory.CanAddResource(br.OffspringType))
                {
                    int taken = br.CollectOffspring(br.OffspringCount, out ResourceType t);
                    if (taken > 0) inventory.TryAddResource(t, taken);
                    RefreshPanel();
                }
            });

            // Quick Insert Parents Section
            CreateText(_contentRoot, "Insérer une poule de l'inventaire :", 15, FontStyle.Bold, new Color(0.84f, 0.96f, 0.86f), TextAnchor.MiddleLeft, 24f);

            var gridGo = new GameObject("ChickenButtonsGrid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            gridGo.transform.SetParent(_contentRoot, false);
            var glg = gridGo.GetComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(240f, 44f);
            glg.spacing = new Vector2(8f, 8f);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 3;
            glg.childAlignment = TextAnchor.UpperLeft;
            var gCsf = gridGo.GetComponent<ContentSizeFitter>();
            gCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            foreach (ResourceType ct in All7Chickens)
            {
                int owned = inventory != null ? inventory.GetResourceCount(ct) : 0;
                bool canInsert = owned > 0 && (!br.HasParentA || !br.HasParentB);
                ResourceType captured = ct;
                var btn = CreateButton(gridGo.transform, $"+{ResourceNode.GetMaterialDisplayName(ct)} ({owned})",
                    canInsert ? new Color(0.22f, 0.62f, 0.34f) : new Color(0.26f, 0.30f, 0.34f), 210f, 50f,
                    () =>
                    {
                        if (inventory == null || inventory.GetResourceCount(captured) <= 0) return;
                        if (br.InsertParent(captured)) inventory.ConsumeResource(captured, 1);
                        RefreshPanel();
                    });
                btn.interactable = canInsert;
            }

            // Optional Bedding Boost Row (+Wood / +Gravel)
            var bedRow = CreateRow(_contentRoot, "BeddingRow", 50f, 10f);
            int woodOwned = inventory != null ? inventory.GetResourceCount(ResourceType.Wood) : 0;
            int gravelOwned = inventory != null ? inventory.GetResourceCount(ResourceType.Gravel) : 0;
            var bWood = CreateButton(bedRow, $"+4 Bois Litière ({woodOwned})", new Color(0.56f, 0.38f, 0.18f), 220f, 48f, () =>
            {
                if (inventory == null) return;
                int move = Mathf.Min(4, inventory.GetResourceCount(ResourceType.Wood));
                int added = br.AddBedding(ResourceType.Wood, move);
                if (added > 0) inventory.ConsumeResource(ResourceType.Wood, added);
                RefreshPanel();
            });
            bWood.interactable = woodOwned > 0 && br.BeddingCount < ChickenBreederBlock.MAX_BEDDING_STACK;

            var bGravel = CreateButton(bedRow, $"+4 Gravier Litière ({gravelOwned})", new Color(0.50f, 0.46f, 0.40f), 235f, 48f, () =>
            {
                if (inventory == null) return;
                int move = Mathf.Min(4, inventory.GetResourceCount(ResourceType.Gravel));
                int added = br.AddBedding(ResourceType.Gravel, move);
                if (added > 0) inventory.ConsumeResource(ResourceType.Gravel, added);
                RefreshPanel();
            });
            bGravel.interactable = gravelOwned > 0 && br.BeddingCount < ChickenBreederBlock.MAX_BEDDING_STACK;
        }

        private void CreateSlotBox(Transform parent, string label, bool hasItem, ResourceType type, int count, UnityEngine.Events.UnityAction onClick)
        {
            var box = new GameObject($"Slot_{label}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            box.transform.SetParent(parent, false);
            box.GetComponent<Image>().color = hasItem ? new Color(0.18f, 0.28f, 0.20f, 0.96f) : new Color(0.10f, 0.13f, 0.16f, 0.92f);
            var le = box.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f; le.minHeight = 128f;
            var vlg = box.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(6, 6, 6, 6); vlg.spacing = 4f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

            CreateText(box.transform, label, 12, FontStyle.Bold, new Color(0.86f, 0.92f, 0.80f), TextAnchor.MiddleCenter, 18f);

            var icoGo = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            icoGo.transform.SetParent(box.transform, false);
            var img = icoGo.GetComponent<Image>();
            img.preserveAspect = true;
            img.sprite = (hasItem && inventory != null) ? inventory.GetIcon(type) : null;
            img.enabled = img.sprite != null;
            var ile = icoGo.GetComponent<LayoutElement>(); ile.minHeight = 62f; ile.preferredHeight = 62f;

            string sub = hasItem ? $"{ResourceNode.GetMaterialDisplayName(type)} x{count}" : "(Vide)";
            CreateText(box.transform, sub, 13, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter, 22f);

            box.GetComponent<Button>().onClick.AddListener(onClick);
        }

        private Transform CreateRow(Transform parent, string name, float height, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing; hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true; hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false; hlg.childForceExpandHeight = false;
            var le = go.GetComponent<LayoutElement>(); le.minHeight = height; le.preferredHeight = height;
            return go.transform;
        }

        private Text CreateText(Transform parent, string text, int size, FontStyle style, Color col, TextAnchor align, float height = 0f)
        {
            var go = new GameObject("Txt", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font; t.text = text; t.fontSize = size; t.fontStyle = style; t.color = col; t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            if (height > 0f)
            {
                var le = go.AddComponent<LayoutElement>();
                le.minHeight = height; le.preferredHeight = height;
            }
            return t;
        }

        private Button CreateButton(Transform parent, string label, Color bg, float width, float height, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject($"Btn_{label}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bg;
            var le = go.GetComponent<LayoutElement>();
            le.minWidth = width; le.preferredWidth = width; le.minHeight = height; le.preferredHeight = height;
            var btn = go.GetComponent<Button>();
            btn.onClick.AddListener(onClick);
            var txt = CreateText(go.transform, label, 15, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            var trt = txt.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(6f, 2f); trt.offsetMax = new Vector2(-6f, -2f);
            return btn;
        }

        private static void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
                Destroy(t.GetChild(i).gameObject);
        }
    }
}
