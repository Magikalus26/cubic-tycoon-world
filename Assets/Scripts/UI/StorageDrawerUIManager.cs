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

        private void EnsureBuiltUI()
        {
            if (_overlayRoot != null) return;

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

            var cardGo = new GameObject("DrawerCard", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            cardGo.transform.SetParent(_overlayRoot.transform, false);
            _cardRt = cardGo.GetComponent<RectTransform>();
            _cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            _cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            _cardRt.pivot = new Vector2(0.5f, 0.5f);
            _cardRt.sizeDelta = new Vector2(492f, 340f);

            _cardFrameImg = cardGo.GetComponent<Image>();
            _cardFrameImg.color = new Color(0.11f, 0.14f, 0.20f, 0.97f);
            var hud = MachineHUDController.FindOrGet();
            if (hud != null) hud.ApplyFrameToImage(_cardFrameImg, MachineHUDCategory.Mechanical);

            var cardVlg = cardGo.GetComponent<VerticalLayoutGroup>();
            cardVlg.padding = new RectOffset(10, 10, 8, 8);
            cardVlg.spacing = 6f;
            cardVlg.childAlignment = TextAnchor.UpperCenter;
            cardVlg.childControlWidth = true;
            cardVlg.childControlHeight = true;
            cardVlg.childForceExpandWidth = true;
            cardVlg.childForceExpandHeight = false;

            var cardCsf = cardGo.GetComponent<ContentSizeFitter>();
            cardCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            cardCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            PortraitWidthGuard.EnsureOn(cardGo, 492f);
            CompactWindowScaler.EnsureOn(cardGo, 492f);

            // 1. HEADER ROW (Icon + Title/Subtitle + 48x48 Red Close X)
            var header = MakeHBox(cardGo.transform, "HeaderRow", 8f, 50f);
            var icGo = new GameObject("DrawerIcon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            icGo.transform.SetParent(header.transform, false);
            _drawerIconImg = icGo.GetComponent<Image>();
            _drawerIconImg.preserveAspect = true;
            _drawerIconImg.raycastTarget = false;
            var icLe = icGo.GetComponent<LayoutElement>();
            icLe.minWidth = 44f; icLe.preferredWidth = 44f; icLe.minHeight = 44f; icLe.preferredHeight = 44f;

            var titleCol = MakeVBox(header.transform, "TitleCol", 2f);
            titleCol.GetComponent<LayoutElement>().flexibleWidth = 1f;
            _titleText = MakeText(titleCol.transform, "DRAWER EN BOIS", 20, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, 24f, bestFit: true);
            _subtitleText = MakeText(titleCol.transform, "Stockage massif 1 item • Glissez depuis l'inventaire", 13, FontStyle.Bold, new Color(0.76f, 0.85f, 0.96f), TextAnchor.MiddleLeft, 18f, bestFit: true);

            var closeBtn = MakeButton(header.transform, "X", new Color(0.86f, 0.20f, 0.22f), 48f, 48f, CloseDrawer);
            closeBtn.name = "CloseBtn";
            var closeLbl = closeBtn.GetComponentInChildren<Text>();
            if (closeLbl != null) closeLbl.fontSize = 22;

            // 2. MAIN STORAGE SECTION (Compact 64x64 Slot + Fill Gauge + Action Buttons)
            var storageRow = MakeHBox(cardGo.transform, "MainStorageRow", 8f, 84f);

            // Storage Slot (DraggableSlotUI.DrawerStorageSlot)
            var storeSlot = MakeSlotWidget(storageRow.transform, "DrawerStorageSlot", 64f, DragSlotKind.DrawerStorageSlot,
                out _storageSlotIcon, out _storageSlotCount, OnStorageSlotClicked);
            storeSlot.GetComponent<Image>().color = new Color(0.14f, 0.20f, 0.29f, 1f);

            // Right Info + Gauge + Buttons
            var infoCol = MakeVBox(storageRow.transform, "StorageInfoCol", 6f);
            infoCol.GetComponent<LayoutElement>().flexibleWidth = 1f;

            _storageItemName = MakeText(infoCol.transform, "Aucun item verrouillé", 15, FontStyle.Bold, new Color(1f, 0.92f, 0.62f), TextAnchor.MiddleLeft, 22f, bestFit: true);

            // Progress bar
            var barBg = new GameObject("FillBarBg", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            barBg.transform.SetParent(infoCol.transform, false);
            barBg.GetComponent<Image>().color = new Color(0.06f, 0.09f, 0.14f, 0.96f);
            var bLe = barBg.GetComponent<LayoutElement>();
            bLe.minHeight = 24f; bLe.preferredHeight = 24f;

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

            _fillBarText = MakeText(barBg.transform, "0 / 80", 13, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter, 24f, bestFit: true);
            var ftRt = _fillBarText.GetComponent<RectTransform>();
            ftRt.anchorMin = Vector2.zero; ftRt.anchorMax = Vector2.one;
            ftRt.offsetMin = Vector2.zero; ftRt.offsetMax = Vector2.zero;

            // Quick Actions Row (DÉPOSER TOUT | RETIRER | RÉINITIALISER LE FILTRE)
            var btnRow = MakeHBox(infoCol.transform, "QuickActionsRow", 6f, 36f);
            _depositAllBtn = MakeButton(btnRow.transform, "DÉPOSER TOUT", new Color(0.18f, 0.72f, 0.36f), 0f, 36f, OnDepositAllClicked, flexW: 1f);
            _withdrawStackBtn = MakeButton(btnRow.transform, "RETIRER x20", new Color(0.22f, 0.56f, 0.86f), 0f, 36f, OnWithdrawStackClicked, flexW: 1f);
            _resetFilterBtn = MakeButton(btnRow.transform, "RÉINIT. FILTRE", new Color(0.76f, 0.44f, 0.16f), 0f, 36f, OnResetFilterClicked, flexW: 1.05f);
            _resetFilterBtnImg = _resetFilterBtn.GetComponent<Image>();

            // 3. CAPACITY UPGRADE CARD SECTION (80 -> 1 000 -> 10 000 -> 100 000)
            var upgBox = MakeSectionBox(cardGo.transform, "UpgradeSection", new Color(0.08f, 0.12f, 0.19f, 0.92f));
            var upgRow = MakeHBox(upgBox.transform, "UpgradeRow", 10f, 58f);

            MakeSlotWidget(upgRow.transform, "DrawerUpgradeCardSlot", 56f, DragSlotKind.DrawerUpgradeCard,
                out _cardSlotIcon, out _cardSlotHint, OnUpgradeCardSlotClicked);

            var upgInfo = MakeVBox(upgRow.transform, "UpgradeInfo", 2f);
            upgInfo.GetComponent<LayoutElement>().flexibleWidth = 1f;
            MakeText(upgInfo.transform, "CARTE D'AMÉLIORATION CAPACITÉ", 13, FontStyle.Bold, new Color(0.42f, 0.90f, 1.00f), TextAnchor.MiddleLeft, 20f, bestFit: true);
            _tierStatusText = MakeText(upgInfo.transform, "Palier : Base (80) • Glissez une Carte Cuivre / Fer / Diamant", 12, FontStyle.Normal, new Color(0.84f, 0.90f, 0.96f), TextAnchor.MiddleLeft, 34f, bestFit: true);
            _tierStatusText.horizontalOverflow = HorizontalWrapMode.Wrap;

            // 4. APPEARANCE SECTION — FRAMED DRAWER ONLY (Front_Face & Side_Faces Direct Drag & Drop!)
            _appearanceSection = MakeSectionBox(cardGo.transform, "AppearanceSection", new Color(0.11f, 0.10f, 0.18f, 0.94f));
            MakeText(_appearanceSection.transform, "APPARENCE (AVANT / CÔTÉS) — Glissez un bloc (Verre, Pierre, Sable, Bois...)", 12, FontStyle.Bold, new Color(0.98f, 0.80f, 0.36f), TextAnchor.MiddleLeft, 20f, bestFit: true);

            var cosRow = MakeHBox(_appearanceSection.transform, "CosmeticSlotsRow", 12f, 58f);

            // Slot 1: Front_Face
            var frontWrap = MakeHBox(cosRow.transform, "FrontSlotWrap", 8f, 56f);
            frontWrap.GetComponent<LayoutElement>().flexibleWidth = 1f;
            MakeSlotWidget(frontWrap.transform, "SlotTextureFront", 54f, DragSlotKind.DrawerCosmeticFront,
                out _frontTexIcon, out _, OnFrontCosmeticClicked);
            var fCol = MakeVBox(frontWrap.transform, "FrontInfo", 2f);
            fCol.GetComponent<LayoutElement>().flexibleWidth = 1f;
            MakeText(fCol.transform, "FAÇADE AVANT", 12, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, 18f, bestFit: true);
            _frontTexLabel = MakeText(fCol.transform, "Défaut (Glissez bloc)", 11, FontStyle.Normal, new Color(0.76f, 0.84f, 0.94f), TextAnchor.MiddleLeft, 20f, bestFit: true);

            // Slot 2: Side_Faces
            var sideWrap = MakeHBox(cosRow.transform, "SideSlotWrap", 8f, 56f);
            sideWrap.GetComponent<LayoutElement>().flexibleWidth = 1f;
            MakeSlotWidget(sideWrap.transform, "SlotTextureSides", 54f, DragSlotKind.DrawerCosmeticSides,
                out _sideTexIcon, out _, OnSideCosmeticClicked);
            var sCol = MakeVBox(sideWrap.transform, "SideInfo", 2f);
            sCol.GetComponent<LayoutElement>().flexibleWidth = 1f;
            MakeText(sCol.transform, "CÔTÉS & DESSUS", 12, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft, 18f, bestFit: true);
            _sideTexLabel = MakeText(sCol.transform, "Défaut (Glissez bloc)", 11, FontStyle.Normal, new Color(0.76f, 0.84f, 0.94f), TextAnchor.MiddleLeft, 20f, bestFit: true);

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
                ? "Stockage massif 1 item • Personnalisable Avant / Côtés"
                : "Stockage massif 1 item • Compatible Laser_Node";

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
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bgCol;
            var o = go.AddComponent<Outline>();
            o.effectColor = new Color(0.32f, 0.48f, 0.68f, 0.45f);
            o.effectDistance = new Vector2(1.5f, -1.5f);
            var v = go.GetComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(10, 10, 8, 8);
            v.spacing = 6f;
            v.childControlWidth = true; v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            return go;
        }

        private GameObject MakeSlotWidget(Transform parent, string name, float size, DragSlotKind kind,
            out Image iconImg, out Text countTxt, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.16f, 0.22f, 0.32f, 0.98f);
            var invUI = InventoryUI.Instance;
            if (invUI != null && invUI.slotNormalSprite != null)
            {
                bg.sprite = invUI.slotNormalSprite;
                bg.type = Image.Type.Sliced;
                bg.color = Color.white;
            }
            var le = go.GetComponent<LayoutElement>();
            le.minWidth = size; le.preferredWidth = size;
            le.minHeight = size; le.preferredHeight = size;

            var icoGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            icoGo.transform.SetParent(go.transform, false);
            var irt = icoGo.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0.10f, 0.10f);
            irt.anchorMax = new Vector2(0.90f, 0.90f);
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
            countTxt.fontSize = 16;
            countTxt.fontStyle = FontStyle.Bold;
            countTxt.alignment = TextAnchor.LowerRight;
            countTxt.color = Color.white;
            countTxt.raycastTarget = false;
            var to = txtGo.AddComponent<Outline>();
            to.effectColor = Color.black;
            to.effectDistance = new Vector2(2.0f, -2.0f);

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
            if (bestFit)
            {
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = Mathf.Max(9, size - 6);
                t.resizeTextMaxSize = size;
            }
            var o = go.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.85f);
            o.effectDistance = new Vector2(1.2f, -1.2f);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = h; le.preferredHeight = h;
            return t;
        }

        private Button MakeButton(Transform parent, string label, Color bgCol, float width, float height, UnityEngine.Events.UnityAction onClick, float flexW = 0f)
        {
            var go = new GameObject($"Btn_{label}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bgCol;
            var le = go.GetComponent<LayoutElement>();
            if (width > 0f) { le.minWidth = width; le.preferredWidth = width; }
            if (flexW > 0f) { le.flexibleWidth = flexW; le.minWidth = 60f; }
            le.minHeight = height; le.preferredHeight = height;

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            var trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(4f, 2f); trt.offsetMax = new Vector2(-4f, -2f);
            var t = txtGo.GetComponent<Text>();
            t.font = _font;
            t.text = label;
            t.fontSize = 13;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 9;
            t.resizeTextMaxSize = 14;
            t.color = Color.white;
            t.raycastTarget = false;
            var o = txtGo.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.85f);
            o.effectDistance = new Vector2(1.2f, -1.2f);

            var btn = go.GetComponent<Button>();
            btn.onClick.AddListener(onClick);
            return btn;
        }
    }
}
