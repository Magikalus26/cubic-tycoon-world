using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Mobile-first & PC HUD for Wood_Drawer and Framed_Drawer:
    /// - Stacked cleanly inside InventoryUI's DualWindowContainer (12px/8px above Player Inventory)
    ///   with PortraitWidthGuard + 60x60 red X close button so nothing ever overflows iPhone 16e Safe Area!
    /// - Main Single-Item Storage Slot (Drag & Drop from/to inventory, quick Deposit All & Withdraw 1 Stack,
    ///   plus RÉINITIALISER LE FILTRE button active strictly when StoredCount == 0).
    /// - Capacity Upgrade Card Slot (80 -> 1 000 Copper -> 10 000 Iron -> 100 000 Diamond) with anti-loss guard.
    /// - Framed_Drawer exclusive section: APPARENCE (AVANT / CÔTÉS) with 2 direct Drag & Drop cosmetic slots
    ///   (Front_Face & Side_Faces) applying dynamic cel-shaded materials in real time without any workbench!
    /// </summary>
    public class StorageDrawerUIManager : MonoBehaviour
    {
        public static StorageDrawerUIManager Instance { get; private set; }

        public InventorySystem inventory;
        public PlayerMining playerMining;

        public StorageDrawer ActiveDrawer { get; private set; }
        public bool IsOpen => _overlayRoot != null && _overlayRoot.activeSelf;
        public RectTransform CardRect => _cardRt;
        public GameObject OverlayRoot => _overlayRoot;

        private GameObject _overlayRoot;
        private RectTransform _cardRt;
        private Image _cardFrameImg;
        private Image _drawerIconImg;
        private Text _titleText;
        private Text _subtitleText;

        // Main Storage widgets
        private Image _storageSlotIcon;
        private Text _storageSlotCount;
        private Text _storageItemName;
        private Image _fillBarImg;
        private Text _fillBarText;
        private Button _depositAllBtn;
        private Button _withdrawStackBtn;
        private Button _resetFilterBtn;
        private Image _resetFilterBtnImg;

        // Capacity Upgrade Card widgets
        private Image _cardSlotIcon;
        private Text _cardSlotHint;
        private Text _tierStatusText;

        // Framed Appearance section (shown ONLY for Framed_Drawer!)
        private GameObject _appearanceSection;
        private Image _frontTexIcon;
        private Text _frontTexLabel;
        private Image _sideTexIcon;
        private Text _sideTexLabel;

        private Font _font;

        public static StorageDrawerUIManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<StorageDrawerUIManager>(FindObjectsInactive.Include);
            if (Instance != null) return Instance;
            var go = new GameObject("StorageDrawerUIManager");
            Instance = go.AddComponent<StorageDrawerUIManager>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_font == null) _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        private void OnDestroy()
        {
            if (ActiveDrawer != null) ActiveDrawer.OnDrawerChanged -= RefreshUI;
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!IsOpen) return;
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
                CloseDrawer();
        }

        public void OpenDrawer(StorageDrawer drawer)
        {
            if (drawer == null) return;
            EnsureBuiltUI();
            SkillTreeManager.CloseAllMenusExcept(this);

            if (ActiveDrawer != null) ActiveDrawer.OnDrawerChanged -= RefreshUI;
            ActiveDrawer = drawer;
            ActiveDrawer.OnDrawerChanged += RefreshUI;

            _overlayRoot.SetActive(true);
            _overlayRoot.transform.SetAsLastSibling();

            InventoryUI.EnsureInstance();
            RefreshUI();
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void CloseDrawer()
        {
            if (ActiveDrawer != null)
            {
                ActiveDrawer.OnDrawerChanged -= RefreshUI;
                ActiveDrawer = null;
            }
            if (_overlayRoot != null)
                _overlayRoot.SetActive(false);

            SkillTreeManager.RefreshGlobalMenuState();
        }

        private bool _builtPortrait;

        private void EnsureBuiltUI()
        {
            bool curPortrait = Screen.height > Screen.width;
            if (_overlayRoot != null && _builtPortrait == curPortrait) return;
            if (_overlayRoot != null)
            {
                Destroy(_overlayRoot);
                _overlayRoot = null;
            }
            _builtPortrait = curPortrait;

            Canvas canvas = null;
            var inv = inventory != null ? inventory : FindAnyObjectByType<InventorySystem>();
            if (inv != null && inv.slotWidgets != null && inv.slotWidgets.Length > 0 && inv.slotWidgets[0] != null)
                canvas = inv.slotWidgets[0].GetComponentInParent<Canvas>();
            if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null) return;

            _overlayRoot = new GameObject("StorageDrawerOverlay", typeof(RectTransform), typeof(Image));
            _overlayRoot.transform.SetParent(canvas.transform, false);
            var ovRt = _overlayRoot.GetComponent<RectTransform>();
            ovRt.anchorMin = Vector2.zero; ovRt.anchorMax = Vector2.one;
            ovRt.offsetMin = Vector2.zero; ovRt.offsetMax = Vector2.zero;
            var ovImg = _overlayRoot.GetComponent<Image>();
            ovImg.color = new Color(0.02f, 0.04f, 0.07f, 0.56f);

            var rm = PortraitLayoutManager.GetMetrics();
            float u = rm.uiUnit;
            var cardGo = new GameObject("DrawerCard", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            cardGo.transform.SetParent(_overlayRoot.transform, false);
            _cardRt = cardGo.GetComponent<RectTransform>();
            _cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            _cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            _cardRt.pivot = new Vector2(0.5f, 0.5f);
            _cardRt.localScale = Vector3.one;
            _cardRt.sizeDelta = new Vector2(rm.windowWidth, Mathf.Round(300f * u));

            _cardFrameImg = cardGo.GetComponent<Image>();
            _cardFrameImg.color = new Color(0.11f, 0.14f, 0.20f, 0.97f);
            var hud = MachineHUDController.FindOrGet();
            if (hud != null) hud.ApplyFrameToImage(_cardFrameImg, MachineHUDCategory.Mechanical);

            var cardVlg = cardGo.GetComponent<VerticalLayoutGroup>();
            int padH = rm.padding + Mathf.RoundToInt(6f * u);
            int padV = rm.padding + Mathf.RoundToInt(4f * u);
            cardVlg.padding = new RectOffset(padH, padH, padV, padV);
            cardVlg.spacing = rm.spacing;
            cardVlg.childAlignment = TextAnchor.UpperCenter;
            cardVlg.childControlWidth = true;
            cardVlg.childControlHeight = true;
            cardVlg.childForceExpandWidth = true;
            cardVlg.childForceExpandHeight = false;

            var cardCsf = cardGo.GetComponent<ContentSizeFitter>();
            cardCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            cardCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            PortraitWidthGuard.EnsureOn(cardGo, PortraitLayoutManager.LANDSCAPE_WINDOW_PT);
            CompactWindowScaler.EnsureOn(cardGo, PortraitLayoutManager.LANDSCAPE_WINDOW_PT);

            // 1. HEADER ROW (Icon + Title/Subtitle + detached 44x44pt Red Close X)
            var header = MakeHBox(cardGo.transform, "HeaderRow", rm.spacing, rm.headerHeight);
            var icGo = new GameObject("DrawerIcon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            icGo.transform.SetParent(header.transform, false);
            _drawerIconImg = icGo.GetComponent<Image>();
            _drawerIconImg.preserveAspect = true;
            _drawerIconImg.raycastTarget = false;
            var icLe = icGo.GetComponent<LayoutElement>();
            icLe.minWidth = rm.iconBadgeSize; icLe.preferredWidth = rm.iconBadgeSize;
            icLe.minHeight = rm.iconBadgeSize; icLe.preferredHeight = rm.iconBadgeSize;

            var titleCol = MakeVBox(header.transform, "TitleCol", Mathf.Round(2f * u));
            titleCol.GetComponent<LayoutElement>().flexibleWidth = 1f;
            _titleText = MakeText(titleCol.transform, "DRAWER EN BOIS", rm.titleFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, Mathf.Round(24f * u));
            _subtitleText = MakeText(titleCol.transform, "Stockage massif 1 item", rm.statusFontPx, FontStyle.Bold, new Color(0.76f, 0.88f, 0.98f), TextAnchor.MiddleLeft, Mathf.Round(18f * u));

            var closeBtn = MakeButton(header.transform, "X", new Color(0.86f, 0.20f, 0.22f), rm.closeBtnSize, rm.closeBtnSize, CloseDrawer);
            closeBtn.name = "CloseBtn";
            var closeLbl = closeBtn.GetComponentInChildren<Text>();
            if (closeLbl != null) closeLbl.fontSize = Mathf.RoundToInt(20f * u);

            // 2. MAIN STORAGE SECTION (Exact 1:1 56x56pt Square Slot + Fill Gauge + Action Buttons)
            var storageRow = MakeHBox(cardGo.transform, "MainStorageRow", rm.spacing, Mathf.Round(76f * u));

            var storeSlot = MakeSlotWidget(storageRow.transform, "DrawerStorageSlot", rm.slotSize, DragSlotKind.DrawerStorageSlot,
                out _storageSlotIcon, out _storageSlotCount, OnStorageSlotClicked);
            storeSlot.GetComponent<Image>().color = new Color(0.14f, 0.20f, 0.29f, 1f);

            var infoCol = MakeVBox(storageRow.transform, "StorageInfoCol", Mathf.Round(5f * u));
            infoCol.GetComponent<LayoutElement>().flexibleWidth = 1f;

            _storageItemName = MakeText(infoCol.transform, "Aucun item verrouillé", rm.statusFontPx, FontStyle.Bold, new Color(1f, 0.92f, 0.62f), TextAnchor.MiddleLeft, Mathf.Round(20f * u));

            var barBg = new GameObject("FillBarBg", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            barBg.transform.SetParent(infoCol.transform, false);
            barBg.GetComponent<Image>().color = new Color(0.06f, 0.09f, 0.14f, 0.96f);
            var bLe = barBg.GetComponent<LayoutElement>();
            bLe.minHeight = rm.barHeight; bLe.preferredHeight = rm.barHeight;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(barBg.transform, false);
            var fRt = fillGo.GetComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero; fRt.anchorMax = Vector2.one;
            fRt.offsetMin = new Vector2(2f, 2f); fRt.offsetMax = new Vector2(-2f, -2f);
            _fillBarImg = fillGo.GetComponent<Image>();
            _fillBarImg.color = new Color(0.22f, 0.78f, 0.98f, 1f);
            _fillBarImg.type = Image.Type.Filled;
            _fillBarImg.fillMethod = Image.FillMethod.Horizontal;
            _fillBarImg.fillAmount = 0f;

            _fillBarText = MakeText(barBg.transform, "0 / 80", rm.labelFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter, rm.barHeight);
            var ftRt = _fillBarText.GetComponent<RectTransform>();
            ftRt.anchorMin = Vector2.zero; ftRt.anchorMax = Vector2.one;
            ftRt.offsetMin = Vector2.zero; ftRt.offsetMax = Vector2.zero;

            var btnRow = MakeHBox(infoCol.transform, "QuickActionsRow", Mathf.Round(5f * u), Mathf.Round(30f * u));
            _depositAllBtn = MakeButton(btnRow.transform, "DÉPOSER", new Color(0.18f, 0.72f, 0.36f), 0f, Mathf.Round(30f * u), OnDepositAllClicked, flexW: 1f);
            _withdrawStackBtn = MakeButton(btnRow.transform, "RETIRER", new Color(0.22f, 0.56f, 0.86f), 0f, Mathf.Round(30f * u), OnWithdrawStackClicked, flexW: 1f);
            _resetFilterBtn = MakeButton(btnRow.transform, "RÉINIT.", new Color(0.76f, 0.44f, 0.16f), 0f, Mathf.Round(30f * u), OnResetFilterClicked, flexW: 1f);
            _resetFilterBtnImg = _resetFilterBtn.GetComponent<Image>();

            // 3. CAPACITY UPGRADE CARD SECTION (80 -> 1 000 -> 10 000 -> 100 000)
            var upgBox = MakeSectionBox(cardGo.transform, "UpgradeSection", new Color(0.08f, 0.12f, 0.19f, 0.92f));
            var upgRow = MakeHBox(upgBox.transform, "UpgradeRow", rm.spacing, rm.slotSize);

            MakeSlotWidget(upgRow.transform, "DrawerUpgradeCardSlot", rm.slotSize, DragSlotKind.DrawerUpgradeCard,
                out _cardSlotIcon, out _cardSlotHint, OnUpgradeCardSlotClicked);

            var upgInfo = MakeVBox(upgRow.transform, "UpgradeInfo", Mathf.Round(3f * u));
            upgInfo.GetComponent<LayoutElement>().flexibleWidth = 1f;
            MakeText(upgInfo.transform, "CARTE CAPACITÉ", rm.labelFontPx, FontStyle.Bold, new Color(0.42f, 0.90f, 1.00f), TextAnchor.MiddleLeft, Mathf.Round(18f * u));
            _tierStatusText = MakeText(upgInfo.transform, "Palier : Base (80)", rm.subtitleFontPx, FontStyle.Normal, new Color(0.86f, 0.92f, 0.98f), TextAnchor.MiddleLeft, Mathf.Round(30f * u));
            _tierStatusText.horizontalOverflow = HorizontalWrapMode.Wrap;

            // 4. APPEARANCE SECTION — FRAMED DRAWER ONLY (Front_Face & Side_Faces Direct Drag & Drop!)
            _appearanceSection = MakeSectionBox(cardGo.transform, "AppearanceSection", new Color(0.11f, 0.10f, 0.18f, 0.94f));
            MakeText(_appearanceSection.transform, "APPARENCE (AVANT / CÔTÉS)", rm.labelFontPx, FontStyle.Bold, new Color(0.98f, 0.80f, 0.36f), TextAnchor.MiddleLeft, Mathf.Round(18f * u));

            var cosRow = MakeHBox(_appearanceSection.transform, "CosmeticSlotsRow", rm.spacing, rm.slotSize);

            var frontWrap = MakeHBox(cosRow.transform, "FrontSlotWrap", Mathf.Round(6f * u), rm.slotSize);
            frontWrap.GetComponent<LayoutElement>().flexibleWidth = 1f;
            MakeSlotWidget(frontWrap.transform, "SlotTextureFront", rm.slotSize, DragSlotKind.DrawerCosmeticFront,
                out _frontTexIcon, out _, OnFrontCosmeticClicked);
            var fCol = MakeVBox(frontWrap.transform, "FrontInfo", Mathf.Round(2f * u));
            fCol.GetComponent<LayoutElement>().flexibleWidth = 1f;
            MakeText(fCol.transform, "AVANT", rm.labelFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, Mathf.Round(18f * u));
            _frontTexLabel = MakeText(fCol.transform, "Défaut", rm.subtitleFontPx, FontStyle.Normal, new Color(0.76f, 0.84f, 0.94f), TextAnchor.MiddleLeft, Mathf.Round(18f * u));

            var sideWrap = MakeHBox(cosRow.transform, "SideSlotWrap", Mathf.Round(6f * u), rm.slotSize);
            sideWrap.GetComponent<LayoutElement>().flexibleWidth = 1f;
            MakeSlotWidget(sideWrap.transform, "SlotTextureSides", rm.slotSize, DragSlotKind.DrawerCosmeticSides,
                out _sideTexIcon, out _, OnSideCosmeticClicked);
            var sCol = MakeVBox(sideWrap.transform, "SideInfo", Mathf.Round(2f * u));
            sCol.GetComponent<LayoutElement>().flexibleWidth = 1f;
            MakeText(sCol.transform, "CÔTÉS", rm.labelFontPx, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, Mathf.Round(18f * u));
            _sideTexLabel = MakeText(sCol.transform, "Défaut", rm.subtitleFontPx, FontStyle.Normal, new Color(0.76f, 0.84f, 0.94f), TextAnchor.MiddleLeft, Mathf.Round(18f * u));

            PortraitLayoutManager.PolishWindowRetina(_cardRt, rm);
            _overlayRoot.SetActive(false);
        }

        public void RefreshUI()
        {
            if (ActiveDrawer == null || _overlayRoot == null) return;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();

            var d = ActiveDrawer;

            _titleText.text = d.isFramed ? "DRAWER ENCADRÉ" : "DRAWER EN BOIS";
            _subtitleText.text = d.isFramed
                ? "Stockage 1 item • Personnalisable"
                : "Stockage 1 item • LaserIO";

            if (_drawerIconImg != null && inventory != null)
            {
                _drawerIconImg.sprite = inventory.GetIcon(d.isFramed
                    ? ResourceType.Building_FramedDrawer
                    : ResourceType.Building_WoodDrawer);
            }

            // Storage Slot & Gauge
            if (d.HasLockedItem)
            {
                Sprite sp = inventory != null ? inventory.GetIcon(d.LockedItemType) : null;
                _storageSlotIcon.sprite = sp;
                _storageSlotIcon.enabled = sp != null;
                _storageSlotIcon.color = d.StoredCount > 0 ? Color.white : new Color(1f, 1f, 1f, 0.45f);
                _storageSlotCount.text = StorageDrawer.FormatCount(d.StoredCount);
                _storageItemName.text = $"Verrouillé : {ResourceNode.GetMaterialDisplayName(d.LockedItemType)}";
            }
            else
            {
                _storageSlotIcon.sprite = null;
                _storageSlotIcon.enabled = false;
                _storageSlotCount.text = "";
                _storageItemName.text = "Vide — Glissez un item pour verrouiller";
            }

            _fillBarImg.fillAmount = d.FillNormalized;
            _fillBarText.text = $"{StorageDrawer.FormatCount(d.StoredCount)} / {StorageDrawer.FormatCount(d.MaxCapacity)}";

            bool canReset = d.CanResetFilter;
            _resetFilterBtn.interactable = canReset;
            if (_resetFilterBtnImg != null)
                _resetFilterBtnImg.color = canReset ? new Color(0.86f, 0.48f, 0.14f) : new Color(0.28f, 0.30f, 0.36f, 0.72f);

            _withdrawStackBtn.interactable = d.StoredCount > 0;
            bool canDepositAny = inventory != null && d.HasLockedItem && d.StoredCount < d.MaxCapacity && inventory.GetResourceCount(d.LockedItemType) > 0;
            _depositAllBtn.interactable = canDepositAny;

            // Upgrade Card Slot
            if (d.HasUpgradeCard)
            {
                Sprite csp = inventory != null ? inventory.GetIcon(d.EquippedCardType) : null;
                _cardSlotIcon.sprite = csp;
                _cardSlotIcon.enabled = csp != null;
                _cardSlotHint.text = "";
                _tierStatusText.text = $"Équipée : {ResourceNode.GetMaterialDisplayName(d.EquippedCardType)} ({StorageDrawer.FormatCount(d.MaxCapacity)} max) — Clic pour retirer";
            }
            else
            {
                _cardSlotIcon.sprite = null;
                _cardSlotIcon.enabled = false;
                _cardSlotHint.text = "CARTE";
                _tierStatusText.text = "Capacité de base : 80 • Glissez Carte Cuivre (1k), Fer (10k) ou Diamant (100k)";
            }

            // Framed Appearance Section
            if (_appearanceSection != null)
            {
                _appearanceSection.SetActive(d.isFramed);
                if (d.isFramed)
                {
                    if (d.HasFrontTexture)
                    {
                        Sprite fsp = inventory != null ? inventory.GetIcon(d.FrontTextureResource) : null;
                        _frontTexIcon.sprite = fsp;
                        _frontTexIcon.enabled = fsp != null;
                        _frontTexLabel.text = $"{ResourceNode.GetMaterialDisplayName(d.FrontTextureResource)} (Clic : retirer)";
                    }
                    else
                    {
                        _frontTexIcon.sprite = null;
                        _frontTexIcon.enabled = false;
                        _frontTexLabel.text = "Défaut (Glissez bloc)";
                    }

                    if (d.HasSideTexture)
                    {
                        Sprite ssp = inventory != null ? inventory.GetIcon(d.SideTextureResource) : null;
                        _sideTexIcon.sprite = ssp;
                        _sideTexIcon.enabled = ssp != null;
                        _sideTexLabel.text = $"{ResourceNode.GetMaterialDisplayName(d.SideTextureResource)} (Clic : retirer)";
                    }
                    else
                    {
                        _sideTexIcon.sprite = null;
                        _sideTexIcon.enabled = false;
                        _sideTexLabel.text = "Défaut (Glissez bloc)";
                    }
                }
            }

            if (_cardRt != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(_cardRt);
        }

        // =========================================================================
        // BUTTON & CLICK HANDLERS
        // =========================================================================
        private void OnStorageSlotClicked()
        {
            if (ActiveDrawer == null || inventory == null) return;
            OnWithdrawStackClicked();
        }

        private void OnDepositAllClicked()
        {
            if (ActiveDrawer == null || inventory == null || !ActiveDrawer.HasLockedItem) return;
            ResourceType target = ActiveDrawer.LockedItemType;
            int totalDeposited = 0;

            for (int i = 0; i < inventory.ResourceSlotCapacity; i++)
            {
                var st = inventory.GetResourceSlot(i);
                if (!st.hasItem || st.count <= 0 || st.resourceType != target) continue;
                if (ActiveDrawer.TryDeposit(target, st.count, out int acc) && acc > 0)
                {
                    st.count -= acc;
                    if (st.count <= 0) st = default;
                    inventory.SetResourceSlotAndRefresh(i, st);
                    totalDeposited += acc;
                }
            }

            if (totalDeposited > 0)
                playerMining?.ShowExternalToast($"+{totalDeposited} {ResourceNode.GetMaterialDisplayName(target)} déposés", new Color(0.45f, 0.96f, 0.62f));
            RefreshUI();
        }

        private void OnWithdrawStackClicked()
        {
            if (ActiveDrawer == null || inventory == null || ActiveDrawer.StoredCount <= 0) return;
            int want = Mathf.Min(inventory.MaxStackPerSlot, ActiveDrawer.StoredCount);
            if (!inventory.CanAddResource(ActiveDrawer.LockedItemType))
            {
                playerMining?.NotifyInventoryFull();
                return;
            }
            if (ActiveDrawer.TryWithdraw(want, out ResourceType t, out int taken) && taken > 0)
            {
                int added = 0;
                for (int i = 0; i < taken; i++)
                {
                    if (inventory.TryAddResource(t, 1)) added++;
                    else break;
                }
                int leftover = taken - added;
                if (leftover > 0)
                    ActiveDrawer.TryDeposit(t, leftover, out _);
            }
            RefreshUI();
        }

        private void OnResetFilterClicked()
        {
            if (ActiveDrawer == null) return;
            if (ActiveDrawer.TryResetFilter())
                playerMining?.ShowExternalToast("Filtre du Drawer réinitialisé !", new Color(0.98f, 0.82f, 0.34f));
            RefreshUI();
        }

        private void OnUpgradeCardSlotClicked()
        {
            if (ActiveDrawer == null || inventory == null || !ActiveDrawer.HasUpgradeCard) return;
            if (!inventory.CanAddResource(ActiveDrawer.EquippedCardType))
            {
                playerMining?.NotifyInventoryFull();
                return;
            }
            if (!ActiveDrawer.TryRemoveUpgradeCard(out ResourceType removed, out string err))
            {
                if (!string.IsNullOrEmpty(err))
                    playerMining?.ShowExternalToast(err, new Color(1.0f, 0.36f, 0.28f));
                return;
            }
            inventory.TryAddResource(removed, 1);
            playerMining?.ShowExternalToast($"{ResourceNode.GetMaterialDisplayName(removed)} retirée", new Color(0.55f, 0.90f, 1.0f));
            RefreshUI();
        }

        private void OnFrontCosmeticClicked()
        {
            if (ActiveDrawer == null || inventory == null || !ActiveDrawer.HasFrontTexture) return;
            if (!inventory.CanAddResource(ActiveDrawer.FrontTextureResource))
            {
                playerMining?.NotifyInventoryFull();
                return;
            }
            if (ActiveDrawer.TryClearFrontTexture(out ResourceType removed))
            {
                inventory.TryAddResource(removed, 1);
                playerMining?.ShowExternalToast("Texture Avant réinitialisée", new Color(0.95f, 0.84f, 0.42f));
            }
            RefreshUI();
        }

        private void OnSideCosmeticClicked()
        {
            if (ActiveDrawer == null || inventory == null || !ActiveDrawer.HasSideTexture) return;
            if (!inventory.CanAddResource(ActiveDrawer.SideTextureResource))
            {
                playerMining?.NotifyInventoryFull();
                return;
            }
            if (ActiveDrawer.TryClearSideTexture(out ResourceType removed))
            {
                inventory.TryAddResource(removed, 1);
                playerMining?.ShowExternalToast("Texture Côtés réinitialisée", new Color(0.95f, 0.84f, 0.42f));
            }
            RefreshUI();
        }

        // =========================================================================
        // UI BUILDER HELPERS
        // =========================================================================
        private GameObject MakeHBox(Transform parent, string name, float spacing, float minH)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var h = go.GetComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true; h.childControlHeight = true;
            h.childForceExpandWidth = false; h.childForceExpandHeight = false;
            var le = go.GetComponent<LayoutElement>();
            if (minH > 0f) { le.minHeight = minH; le.preferredHeight = minH; }
            return go;
        }

        private GameObject MakeVBox(Transform parent, string name, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var v = go.GetComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.childAlignment = TextAnchor.UpperLeft;
            v.childControlWidth = true; v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            return go;
        }

        private GameObject MakeSectionBox(Transform parent, string name, Color bgCol)
        {
            var rm = PortraitLayoutManager.GetMetrics();
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bgCol;
            var v = go.GetComponent<VerticalLayoutGroup>();
            int sp = Mathf.RoundToInt(8f * rm.uiUnit);
            v.padding = new RectOffset(sp, sp, sp, sp);
            v.spacing = Mathf.Round(5f * rm.uiUnit);
            v.childControlWidth = true; v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            return go;
        }

        private GameObject MakeSlotWidget(Transform parent, string name, float size, DragSlotKind kind,
            out Image iconImg, out Text countTxt, UnityEngine.Events.UnityAction onClick)
        {
            var rm = PortraitLayoutManager.GetMetrics();
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.16f, 0.22f, 0.32f, 0.98f);
            var invUI = InventoryUI.Instance;
            if (invUI != null && invUI.slotNormalSprite != null)
            {
                bg.sprite = invUI.slotNormalSprite;
                bg.type = Image.Type.Simple;
                bg.color = Color.white;
            }
            var le = go.GetComponent<LayoutElement>();
            le.minWidth = size; le.preferredWidth = size;
            le.minHeight = size; le.preferredHeight = size;

            var icoGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            icoGo.transform.SetParent(go.transform, false);
            var irt = icoGo.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0.12f, 0.12f);
            irt.anchorMax = new Vector2(0.88f, 0.88f);
            irt.offsetMin = Vector2.zero; irt.offsetMax = Vector2.zero;
            iconImg = icoGo.GetComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            iconImg.enabled = false;

            var txtGo = new GameObject("Count", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            var trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0.05f, 0.04f);
            trt.anchorMax = new Vector2(0.95f, 0.48f);
            trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
            countTxt = txtGo.GetComponent<Text>();
            countTxt.font = _font;
            countTxt.fontSize = rm.counterFontPx;
            countTxt.fontStyle = FontStyle.Bold;
            countTxt.alignment = TextAnchor.LowerRight;
            countTxt.color = Color.white;
            countTxt.raycastTarget = false;

            var drag = DraggableSlotUI.Bind(go, kind, 0);
            go.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (drag != null && drag.ShouldSuppressClick) return;
                onClick?.Invoke();
            });
            return go;
        }

        private Text MakeText(Transform parent, string content, int size, FontStyle style, Color col, TextAnchor align, float h, bool bestFit = false)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font;
            t.text = content;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = col;
            t.alignment = align;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            if (bestFit)
            {
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = Mathf.Max(10, Mathf.RoundToInt(size * 0.72f));
                t.resizeTextMaxSize = size;
            }
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = h; le.preferredHeight = h;
            return t;
        }

        private Button MakeButton(Transform parent, string label, Color bgCol, float width, float height, UnityEngine.Events.UnityAction onClick, float flexW = 0f)
        {
            var rm = PortraitLayoutManager.GetMetrics();
            var go = new GameObject($"Btn_{label}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bgCol;
            var le = go.GetComponent<LayoutElement>();
            if (width > 0f) { le.minWidth = width; le.preferredWidth = width; }
            if (flexW > 0f) { le.flexibleWidth = flexW; le.minWidth = Mathf.Round(52f * rm.uiUnit); }
            le.minHeight = height; le.preferredHeight = height;

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            var trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(4f, 2f); trt.offsetMax = new Vector2(-4f, -2f);
            var t = txtGo.GetComponent<Text>();
            t.font = _font;
            t.text = label;
            t.fontSize = Mathf.RoundToInt(11.5f * rm.uiUnit);
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = Mathf.RoundToInt(9.5f * rm.uiUnit);
            t.resizeTextMaxSize = Mathf.RoundToInt(12.5f * rm.uiUnit);
            t.color = Color.white;
            t.raycastTarget = false;

            var btn = go.GetComponent<Button>();
            btn.onClick.AddListener(onClick);
            return btn;
        }
    }
}
