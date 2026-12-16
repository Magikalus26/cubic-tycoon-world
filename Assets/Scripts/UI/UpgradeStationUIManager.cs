using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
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
        public Image[] tabGlowBars;

        [Header("Custom Nano Banana 3 UI Theme Sprites (9-Slice)")]
        public Sprite tabNormalSprite;
        public Sprite tabSelectedSprite;
        public Sprite cardNormalSprite;
        public Sprite cardSelectedSprite;
        public Sprite btnActionNormalSprite;
        public Sprite btnActionPressedSprite;

        [Header("Tab 0 — Chest Upgrade Cards")]
        public Image cardCopperIcon;
        public Image cardIronIcon;
        public Image cardDiamondIcon;
        public Image eggWoodIcon;
        public Image eggStoneIcon;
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

        // Keyboard navigation (Up/Down tap & continuous smooth scroll, Left/Right tab switch, Return craft)
        private readonly List<RectTransform> _activeTabCards = new List<RectTransform>(16);
        private readonly List<Button> _activeTabCraftButtons = new List<Button>(16);
        private ScrollRect _activeTabScrollRect;
        private int _selectedCardIndex = -1;
        private RectTransform _highlightedCard;
        private float _holdTimer;
        private int _holdDir;
        private float _targetScrollNorm = 1f;
        private bool _isLerpScrolling;
        private const float HOLD_SCROLL_DELAY = 0.24f;
        private const float HOLD_SCROLL_SPEED_PX = 420f;

        public int SelectedCardIndex => _selectedCardIndex;
        public int ActiveCardCount => _activeTabCards.Count;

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
            UIScaleManager.OnUIScaleChanged += HandleUIScaleChanged;
        }

        private void HandleUIScaleChanged(UIScaleManager mgr)
        {
            ApplyScaleToCards(mgr);
            if (IsStationUIOpen)
            {
                RefreshUI();
                RebuildActiveTabCards();
            }
        }

        private void ApplyScaleToCards(UIScaleManager mgr)
        {
            if (mgr == null || stationPanelRoot == null) return;
            float cardH = mgr.CardMinHeight;
            int titleSize = mgr.CardTitleFontSize;
            int costSize = Mathf.Max(13, mgr.PillFontSize - 1);

            if (tabPages != null)
            {
                for (int p = 0; p < tabPages.Length; p++)
                {
                    var page = tabPages[p];
                    if (page == null) continue;
                    var sr = page.GetComponentInChildren<ScrollRect>(true);
                    Transform container = (sr != null && sr.content != null) ? sr.content : page.transform;
                    for (int i = 0; i < container.childCount; i++)
                    {
                        var card = container.GetChild(i);
                        if (card == null || card.name.StartsWith("DiskCat_")) continue;
                        var le = card.GetComponent<LayoutElement>();
                        if (le != null)
                        {
                            le.minHeight = cardH * 0.86f;
                            le.preferredHeight = cardH * 0.90f;
                        }
                        foreach (var txt in card.GetComponentsInChildren<Text>(true))
                        {
                            if (txt.GetComponentInParent<Button>() != null) continue;
                            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
                            txt.verticalOverflow = VerticalWrapMode.Overflow;
                            if (txt.name.IndexOf("Cost", System.StringComparison.OrdinalIgnoreCase) >= 0)
                                txt.fontSize = costSize;
                            else
                                txt.fontSize = titleSize;
                        }
                    }
                    if (container is RectTransform crt)
                        LayoutRebuilder.ForceRebuildLayoutImmediate(crt);
                }
            }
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

            // Chickens Overhaul: ALL chicken recipes removed from UpgradeStation (now exclusively in ChickenIncubator!)
            if (craftEggWoodButton != null) craftEggWoodButton.transform.parent.gameObject.SetActive(false);
            if (craftEggStoneButton != null) craftEggStoneButton.transform.parent.gameObject.SetActive(false);
            if (tabButtons != null && tabButtons.Length > 2 && tabButtons[2] != null) tabButtons[2].gameObject.SetActive(false);
            if (tabPages != null && tabPages.Length > 2 && tabPages[2] != null) tabPages[2].SetActive(false);

            if (inventory != null) inventory.OnInventoryChanged += RefreshUI;
            if (stationPanelRoot != null) stationPanelRoot.SetActive(false);
            SelectTab(0);
        }

        private void OnDestroy()
        {
            UIScaleManager.OnUIScaleChanged -= HandleUIScaleChanged;
            if (inventory != null) inventory.OnInventoryChanged -= RefreshUI;
        }

        private void Update()
        {
            if (!IsStationUIOpen) return;

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    CloseStation();
                    return;
                }
                HandleKeyboardNavigation(kb);
            }

            if (_isLerpScrolling && _activeTabScrollRect != null)
            {
                Mouse mouse = Mouse.current;
                if ((mouse != null && Mathf.Abs(mouse.scroll.ReadValue().y) > 0.01f) ||
                    (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed))
                {
                    _isLerpScrolling = false;
                }
                else
                {
                    float cur = _activeTabScrollRect.verticalNormalizedPosition;
                    float next = Mathf.MoveTowards(cur, _targetScrollNorm, Time.unscaledDeltaTime * 5.8f);
                    _activeTabScrollRect.verticalNormalizedPosition = next;
                    if (Mathf.Abs(next - _targetScrollNorm) < 0.002f)
                    {
                        _activeTabScrollRect.verticalNormalizedPosition = _targetScrollNorm;
                        _isLerpScrolling = false;
                    }
                }
            }
        }

        private void HandleKeyboardNavigation(Keyboard kb)
        {
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
                EventSystem.current.SetSelectedGameObject(null);

            // Left / Right Arrow switches tabs cleanly (Coffres | Disques AE | Machines & Outils)
            if (kb.leftArrowKey.wasPressedThisFrame && tabPages != null && tabPages.Length > 0)
            {
                int prev = (ActiveTabIndex - 1 + tabPages.Length) % tabPages.Length;
                SelectTab(prev);
                return;
            }
            if (kb.rightArrowKey.wasPressedThisFrame && tabPages != null && tabPages.Length > 0)
            {
                int next = (ActiveTabIndex + 1) % tabPages.Length;
                SelectTab(next);
                return;
            }

            // Up / Down Arrow: single tap steps card + auto-centers ScrollRect; hold scrolls smoothly!
            bool upPressed = kb.upArrowKey.wasPressedThisFrame;
            bool downPressed = kb.downArrowKey.wasPressedThisFrame;
            bool upHeld = kb.upArrowKey.isPressed;
            bool downHeld = kb.downArrowKey.isPressed;

            if (downPressed)
            {
                _holdDir = 1;
                _holdTimer = 0f;
                StepKeyboardSelection(+1);
            }
            else if (upPressed)
            {
                _holdDir = -1;
                _holdTimer = 0f;
                StepKeyboardSelection(-1);
            }
            else if ((downHeld && _holdDir == 1) || (upHeld && _holdDir == -1))
            {
                _holdTimer += Time.unscaledDeltaTime;
                if (_holdTimer >= HOLD_SCROLL_DELAY)
                {
                    if (CanActiveScrollScroll())
                    {
                        _isLerpScrolling = false;
                        ScrollActiveTabByPixels(_holdDir * HOLD_SCROLL_SPEED_PX * Time.unscaledDeltaTime);
                        SyncSelectionToScroll();
                    }
                    else if (_holdTimer >= HOLD_SCROLL_DELAY + 0.16f)
                    {
                        _holdTimer = HOLD_SCROLL_DELAY;
                        StepKeyboardSelection(_holdDir);
                    }
                }
            }
            else
            {
                _holdDir = 0;
                _holdTimer = 0f;
            }

            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
            {
                ConfirmSelectedCard();
            }
        }

        public void StepKeyboardSelection(int delta)
        {
            if (_activeTabCards.Count == 0) RebuildActiveTabCards();
            if (_activeTabCards.Count == 0) return;
            int next = _selectedCardIndex < 0 ? 0 : Mathf.Clamp(_selectedCardIndex + delta, 0, _activeTabCards.Count - 1);
            SetSelectedCardIndex(next, scrollIntoView: true);
        }

        public bool ConfirmSelectedCard()
        {
            if (_selectedCardIndex < 0 || _selectedCardIndex >= _activeTabCraftButtons.Count) return false;
            var btn = _activeTabCraftButtons[_selectedCardIndex];
            if (btn == null || !btn.interactable)
            {
                if (playerMining != null) playerMining.ShowExternalToast("Ressources insuffisantes !", new Color(1f, 0.35f, 0.28f));
                return false;
            }
            btn.onClick.Invoke();
            return true;
        }

        private bool CanActiveScrollScroll()
        {
            return _activeTabScrollRect != null && _activeTabScrollRect.content != null && _activeTabScrollRect.viewport != null &&
                   (_activeTabScrollRect.content.rect.height - _activeTabScrollRect.viewport.rect.height) > 4f;
        }

        public void ScrollActiveTabByPixels(float deltaDown)
        {
            if (!CanActiveScrollScroll()) return;
            float scrollable = _activeTabScrollRect.content.rect.height - _activeTabScrollRect.viewport.rect.height;
            float next = Mathf.Clamp01(_activeTabScrollRect.verticalNormalizedPosition - (deltaDown / scrollable));
            _activeTabScrollRect.verticalNormalizedPosition = next;
            _targetScrollNorm = next;
        }

        private void SyncSelectionToScroll()
        {
            if (_activeTabCards.Count == 0 || !CanActiveScrollScroll()) return;
            int idx = Mathf.Clamp(Mathf.RoundToInt((1f - _activeTabScrollRect.verticalNormalizedPosition) * (_activeTabCards.Count - 1)), 0, _activeTabCards.Count - 1);
            if (idx != _selectedCardIndex)
            {
                _selectedCardIndex = idx;
                ApplyCardHighlight(_activeTabCards[idx]);
            }
        }

        private void RebuildActiveTabCards()
        {
            ClearCardHighlight();
            _activeTabCards.Clear();
            _activeTabCraftButtons.Clear();
            _activeTabScrollRect = null;
            _selectedCardIndex = -1;
            _isLerpScrolling = false;

            if (tabPages == null || ActiveTabIndex < 0 || ActiveTabIndex >= tabPages.Length) return;
            var page = tabPages[ActiveTabIndex];
            if (page == null) return;

            _activeTabScrollRect = page.GetComponentInChildren<ScrollRect>(true);
            Transform container = (_activeTabScrollRect != null && _activeTabScrollRect.content != null)
                ? _activeTabScrollRect.content
                : page.transform;

            for (int i = 0; i < container.childCount; i++)
            {
                var ch = container.GetChild(i);
                if (ch == null || !ch.gameObject.activeSelf) continue;
                if (ch.name.StartsWith("DiskCat_")) continue;
                var rt = ch as RectTransform;
                var btn = ch.GetComponentInChildren<Button>(true);
                if (rt != null && btn != null)
                {
                    _activeTabCards.Add(rt);
                    _activeTabCraftButtons.Add(btn);
                }
            }

            if (_activeTabScrollRect != null)
            {
                Canvas.ForceUpdateCanvases();
                if (_activeTabScrollRect.content != null)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_activeTabScrollRect.content);
                _activeTabScrollRect.verticalNormalizedPosition = 1f;
                _targetScrollNorm = 1f;
            }

            if (_activeTabCards.Count > 0) SetSelectedCardIndex(0, scrollIntoView: false);
        }

        private void SetSelectedCardIndex(int index, bool scrollIntoView)
        {
            if (index < 0 || index >= _activeTabCards.Count) return;
            _selectedCardIndex = index;
            ApplyCardHighlight(_activeTabCards[index]);

            if (scrollIntoView && CanActiveScrollScroll())
            {
                float contentH = _activeTabScrollRect.content.rect.height;
                float viewportH = _activeTabScrollRect.viewport.rect.height;
                float scrollable = contentH - viewportH;
                RectTransform cardRt = _activeTabCards[index];
                float cardCenterFromTop = -cardRt.anchoredPosition.y + cardRt.rect.height * (cardRt.pivot.y - 0.5f);
                float desiredTop = Mathf.Clamp(cardCenterFromTop - viewportH * 0.5f, 0f, scrollable);
                _targetScrollNorm = 1f - (desiredTop / scrollable);
                _isLerpScrolling = true;
            }
        }

        private void ApplyCardHighlight(RectTransform cardRt)
        {
            ClearCardHighlight();
            if (cardRt == null) return;
            _highlightedCard = cardRt;
            if (cardSelectedSprite != null)
            {
                var img = cardRt.GetComponent<Image>();
                if (img != null)
                {
                    img.sprite = cardSelectedSprite;
                    img.type = Image.Type.Sliced;
                    img.pixelsPerUnitMultiplier = 2.0f;
                    img.color = Color.white;
                }
            }
        }

        private void ClearCardHighlight()
        {
            if (_highlightedCard != null && cardNormalSprite != null)
            {
                var img = _highlightedCard.GetComponent<Image>();
                if (img != null)
                {
                    img.sprite = cardNormalSprite;
                    img.type = Image.Type.Sliced;
                    img.pixelsPerUnitMultiplier = 2.0f;
                    img.color = Color.white;
                }
            }
            _highlightedCard = null;
        }

        public void OpenStation()
        {
            ResolveReferences();
            if (stationPanelRoot == null) return;
            SkillTreeManager.CloseAllMenusExcept(this);
            stationPanelRoot.SetActive(true);
            stationPanelRoot.transform.SetAsLastSibling();
            RefreshUI();
            RebuildActiveTabCards();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void CloseStation()
        {
            if (stationPanelRoot == null || !stationPanelRoot.activeSelf) return;
            ClearCardHighlight();
            _isLerpScrolling = false;
            stationPanelRoot.SetActive(false);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void SelectTab(int index)
        {
            if (tabPages == null || index < 0 || index >= tabPages.Length) return;
            ActiveTabIndex = index;
            for (int i = 0; i < tabPages.Length; i++)
            {
                bool active = (i == index);
                if (tabPages[i] != null) tabPages[i].SetActive(active);
                if (tabBackgrounds != null && i < tabBackgrounds.Length && tabBackgrounds[i] != null)
                {
                    if (tabSelectedSprite != null && tabNormalSprite != null)
                    {
                        tabBackgrounds[i].sprite = active ? tabSelectedSprite : tabNormalSprite;
                        tabBackgrounds[i].type = Image.Type.Sliced;
                        tabBackgrounds[i].pixelsPerUnitMultiplier = 3.0f;
                        tabBackgrounds[i].color = Color.white;
                    }
                    else
                    {
                        tabBackgrounds[i].color = active ? TabActiveCol : TabIdleCol;
                    }
                    tabBackgrounds[i].transform.localScale = active ? new Vector3(1.06f, 1.06f, 1f) : Vector3.one;
                }
                if (tabGlowBars != null && i < tabGlowBars.Length && tabGlowBars[i] != null)
                    tabGlowBars[i].gameObject.SetActive(active);
            }
            RefreshUI();
            if (IsStationUIOpen) RebuildActiveTabCards();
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
            // Chickens are NEVER craftable in UpgradeStation (starter chickens live exclusively in ChickenIncubator!)
            if (ResourceNode.IsChicken(itemType)) return false;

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

            // Update card & starter egg Nano Banana 3 icons live
            if (cardCopperIcon != null)  { cardCopperIcon.sprite  = inventory.GetIcon(ResourceType.CardCopper);  cardCopperIcon.color  = Color.white; cardCopperIcon.preserveAspect = true; }
            if (cardIronIcon != null)    { cardIronIcon.sprite    = inventory.GetIcon(ResourceType.CardIron);    cardIronIcon.color    = Color.white; cardIronIcon.preserveAspect = true; }
            if (cardDiamondIcon != null) { cardDiamondIcon.sprite = inventory.GetIcon(ResourceType.CardDiamond); cardDiamondIcon.color = Color.white; cardDiamondIcon.preserveAspect = true; }
            if (eggWoodIcon != null)     { eggWoodIcon.sprite     = inventory.GetIcon(ResourceType.ChickenWood); eggWoodIcon.color     = Color.white; eggWoodIcon.preserveAspect = true; }
            if (eggStoneIcon != null)    { eggStoneIcon.sprite    = inventory.GetIcon(ResourceType.ChickenStone); eggStoneIcon.color   = Color.white; eggStoneIcon.preserveAspect = true; }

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
                    {
                        diskTierIcons[t].sprite = inventory.GetIcon(diskType);
                        diskTierIcons[t].color = Color.white;
                        diskTierIcons[t].preserveAspect = true;
                    }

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

            // Tab 2 (Legacy Starter Eggs) permanently removed — starter chickens live in Couveuse à Poules!
            if (tabButtons != null && tabButtons.Length > 2 && tabButtons[2] != null) tabButtons[2].gameObject.SetActive(false);
            if (tabPages != null && tabPages.Length > 2 && tabPages[2] != null) tabPages[2].SetActive(false);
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
                if (img != null)
                {
                    if (btnActionNormalSprite != null)
                    {
                        img.sprite = btnActionNormalSprite;
                        img.type = Image.Type.Sliced;
                        img.pixelsPerUnitMultiplier = 2.2f;
                        img.color = canCraft ? Color.white : new Color(0.50f, 0.54f, 0.62f, 0.85f);
                        if (btnActionPressedSprite != null)
                        {
                            btn.transition = Selectable.Transition.SpriteSwap;
                            var ss = btn.spriteState;
                            ss.pressedSprite = btnActionPressedSprite;
                            btn.spriteState = ss;
                        }
                    }
                    else
                    {
                        img.color = canCraft ? BtnReadyColor : BtnLockedColor;
                    }
                }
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
