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
            NormalizeCompactStationLayout();
            if (IsStationUIOpen)
            {
                RefreshUI();
                RebuildActiveTabCards();
            }
        }

        private void ApplyScaleToCards(UIScaleManager mgr)
        {
            if (mgr == null || stationPanelRoot == null) return;
            float cardH = Mathf.Clamp(mgr.CardMinHeight, 74f, 92f);

            if (tabPages != null && tabPages.Length > 1 && tabPages[1] != null)
            {
                var page = tabPages[1];
                var sr = page.GetComponentInChildren<ScrollRect>(true);
                Transform container = (sr != null && sr.content != null) ? sr.content : page.transform;
                for (int i = 0; i < container.childCount; i++)
                {
                    var card = container.GetChild(i);
                    if (card == null || card.name.StartsWith("DiskCat_")) continue;
                    var le = card.GetComponent<LayoutElement>();
                    if (le != null)
                    {
                        le.minHeight = cardH;
                        le.preferredHeight = cardH;
                    }
                    foreach (var txt in card.GetComponentsInChildren<Text>(true))
                    {
                        if (txt.GetComponentInParent<Button>() != null) continue;
                        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
                        txt.verticalOverflow = VerticalWrapMode.Truncate;
                        txt.resizeTextForBestFit = true;
                        txt.resizeTextMinSize = 12;
                        if (txt.name.IndexOf("Cost", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            txt.fontSize = 13;
                            txt.resizeTextMaxSize = 14;
                        }
                        else
                        {
                            txt.fontSize = 15;
                            txt.resizeTextMaxSize = 16;
                        }
                    }
                }
                if (container is RectTransform crt)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(crt);
            }
        }

        /// <summary>
        /// Keeps UpgradeStation ultra-clean, centered and 100% overlap-free inside the compact
        /// 376px (Portrait) / 512px (Landscape) window frame enforced by CompactWindowScaler.
        /// </summary>
        public void NormalizeCompactStationLayout()
        {
            if (stationPanelRoot == null || stationPanelRoot.transform.childCount == 0) return;
            RectTransform win = stationPanelRoot.transform.GetChild(0) as RectTransform;
            if (win == null) return;

            var rm = PortraitLayoutManager.GetMetrics();
            float u = rm.uiUnit;
            bool isPortrait = rm.isPortrait;

            // Ensure UpgradeStation uses CompactWindowScaler with native Retina sizeDelta (localScale = 1,1,1!)
            var cws = CompactWindowScaler.EnsureOn(win.gameObject, PortraitLayoutManager.LANDSCAPE_WINDOW_PT, true);
            win.localScale = Vector3.one;

            float winH = Mathf.Min(rm.usableHeight * 0.90f, Mathf.Round((isPortrait ? 520f : 330f) * u));
            win.sizeDelta = new Vector2(rm.windowWidth, winH);

            // 1. Header Title (17pt Bold) & 44x44pt red Close (X) button
            var titleTr = win.Find("Title") as RectTransform;
            if (titleTr != null)
            {
                titleTr.anchorMin = new Vector2(0.04f, 0.885f);
                titleTr.anchorMax = new Vector2(0.84f, 0.985f);
                titleTr.offsetMin = Vector2.zero;
                titleTr.offsetMax = Vector2.zero;
                var tt = titleTr.GetComponent<Text>();
                if (tt != null)
                {
                    tt.text = "STATION D'AMÉLIORATION";
                    tt.fontStyle = FontStyle.Bold;
                    tt.fontSize = rm.titleFontPx;
                    tt.resizeTextForBestFit = true;
                    tt.resizeTextMinSize = Mathf.RoundToInt(13f * u);
                    tt.resizeTextMaxSize = rm.titleFontPx;
                    tt.alignment = TextAnchor.MiddleLeft;
                    tt.horizontalOverflow = HorizontalWrapMode.Wrap;
                    tt.verticalOverflow = VerticalWrapMode.Truncate;
                }
            }

            if (closeButton != null)
            {
                var crt = closeButton.GetComponent<RectTransform>();
                if (crt != null)
                {
                    crt.anchorMin = new Vector2(1f, 1f);
                    crt.anchorMax = new Vector2(1f, 1f);
                    crt.pivot = new Vector2(1f, 1f);
                    crt.sizeDelta = new Vector2(rm.closeBtnSize, rm.closeBtnSize);
                    crt.anchoredPosition = new Vector2(-Mathf.Round(10f * u), -Mathf.Round(8f * u));
                }
            }

            // 2. Two active tabs ("COFFRES" | "DISQUES AE") cleanly spanning the header row
            if (tabButtons != null && tabButtons.Length >= 2)
            {
                ConfigureStationTab(tabButtons[0], "COFFRES",    0.04f, 0.49f, rm);
                ConfigureStationTab(tabButtons[1], "DISQUES AE", 0.51f, 0.96f, rm);
            }

            // 3. Page bounds cleanly below tabs
            if (tabPages != null)
            {
                for (int i = 0; i < tabPages.Length; i++)
                {
                    if (tabPages[i] == null) continue;
                    var prt = tabPages[i].GetComponent<RectTransform>();
                    if (prt != null)
                    {
                        prt.anchorMin = new Vector2(0.035f, 0.035f);
                        prt.anchorMax = new Vector2(0.965f, 0.745f);
                        prt.offsetMin = Vector2.zero;
                        prt.offsetMax = Vector2.zero;
                    }
                }
            }

            // 4. Tab 0 (3 Chest Upgrade Cards): vertical compact rows in Portrait, 3 crisp columns in Landscape
            if (tabPages != null && tabPages.Length > 0 && tabPages[0] != null)
            {
                Transform p0 = tabPages[0].transform;
                string[] shortDescs = { "Basique → Cuivre\n(+3 slots)", "Cuivre → Fer\n(+3 slots)", "Fer → Diamant\n(+3 slots)" };
                int cardIdx = 0;
                for (int i = 0; i < p0.childCount; i++)
                {
                    var card = p0.GetChild(i) as RectTransform;
                    if (card == null || !card.name.StartsWith("Card_")) continue;

                    if (isPortrait)
                    {
                        float yMax = 0.985f - cardIdx * 0.33f;
                        float yMin = yMax - 0.31f;
                        card.anchorMin = new Vector2(0.01f, Mathf.Max(0.01f, yMin));
                        card.anchorMax = new Vector2(0.99f, yMax);
                        card.offsetMin = Vector2.zero;
                        card.offsetMax = Vector2.zero;

                        SetAnchorRect(card.Find("Icon"),  0.03f, 0.14f, 0.22f, 0.86f);
                        SetAnchorRect(card.Find("Title"), 0.24f, 0.66f, 0.70f, 0.94f);
                        SetAnchorRect(card.Find("Desc"),  0.24f, 0.36f, 0.70f, 0.66f);
                        SetAnchorRect(card.Find("Cost"),  0.24f, 0.06f, 0.70f, 0.36f);
                        SetAnchorRect(card.Find("Craft"), 0.72f, 0.22f, 0.96f, 0.78f);
                    }
                    else
                    {
                        float xMin = 0.01f + cardIdx * 0.332f;
                        float xMax = xMin + 0.316f;
                        card.anchorMin = new Vector2(xMin, 0.02f);
                        card.anchorMax = new Vector2(Mathf.Min(0.99f, xMax), 0.98f);
                        card.offsetMin = Vector2.zero;
                        card.offsetMax = Vector2.zero;

                        SetAnchorRect(card.Find("Icon"),  0.22f, 0.66f, 0.78f, 0.95f);
                        SetAnchorRect(card.Find("Title"), 0.05f, 0.52f, 0.95f, 0.65f);
                        SetAnchorRect(card.Find("Desc"),  0.05f, 0.36f, 0.95f, 0.52f);
                        SetAnchorRect(card.Find("Cost"),  0.05f, 0.20f, 0.95f, 0.36f);
                        SetAnchorRect(card.Find("Craft"), 0.08f, 0.04f, 0.92f, 0.18f);
                    }

                    var icoImg = card.Find("Icon")?.GetComponent<Image>();
                    if (icoImg != null) icoImg.preserveAspect = true;

                    FormatCardText(card.Find("Title"), Mathf.RoundToInt(13.5f * u), Mathf.RoundToInt(11f * u), Mathf.RoundToInt(14.5f * u), FontStyle.Bold, isPortrait ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
                    var descTxt = FormatCardText(card.Find("Desc"), Mathf.RoundToInt(11.5f * u), Mathf.RoundToInt(10f * u), Mathf.RoundToInt(12.5f * u), FontStyle.Bold, isPortrait ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
                    if (descTxt != null && cardIdx < shortDescs.Length) descTxt.text = shortDescs[cardIdx];
                    FormatCardText(card.Find("Cost"), Mathf.RoundToInt(11.5f * u), Mathf.RoundToInt(10f * u), Mathf.RoundToInt(12.5f * u), FontStyle.Bold, isPortrait ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);

                    var craftTr = card.Find("Craft");
                    if (craftTr != null)
                    {
                        var bt = craftTr.GetComponentInChildren<Text>(true);
                        if (bt != null)
                        {
                            bt.text = "CRÉER";
                            bt.fontStyle = FontStyle.Bold;
                            bt.fontSize = rm.buttonFontPx;
                            bt.resizeTextForBestFit = true;
                            bt.resizeTextMinSize = Mathf.RoundToInt(11f * u);
                            bt.resizeTextMaxSize = rm.buttonFontPx;
                            bt.horizontalOverflow = HorizontalWrapMode.Wrap;
                            bt.verticalOverflow = VerticalWrapMode.Truncate;
                        }
                    }

                    cardIdx++;
                }
            }

            // 5. Tab 1 (AE Disks): crisp concise category pills ("ITEMS" | "FLUIDES" | "ÉNERGIE")
            if (diskCategoryButtons != null && diskCategoryButtons.Length >= 3)
            {
                string[] catNames = { "ITEMS", "FLUIDES", "ÉNERGIE" };
                for (int i = 0; i < 3; i++)
                {
                    if (diskCategoryButtons[i] == null) continue;
                    var rt = diskCategoryButtons[i].GetComponent<RectTransform>();
                    if (rt != null)
                    {
                        float xMin = 0.01f + i * 0.332f;
                        rt.anchorMin = new Vector2(xMin, 0.85f);
                        rt.anchorMax = new Vector2(Mathf.Min(0.99f, xMin + 0.316f), 0.99f);
                        rt.offsetMin = Vector2.zero;
                        rt.offsetMax = Vector2.zero;
                    }
                    var t = diskCategoryButtons[i].GetComponentInChildren<Text>(true);
                    if (t != null)
                    {
                        t.text = catNames[i];
                        t.fontStyle = FontStyle.Bold;
                        t.fontSize = rm.buttonFontPx;
                        t.resizeTextForBestFit = true;
                        t.resizeTextMinSize = Mathf.RoundToInt(11f * u);
                        t.resizeTextMaxSize = rm.buttonFontPx;
                        t.verticalOverflow = VerticalWrapMode.Truncate;
                    }
                }
            }

            cws.ApplyCompactNow();
        }

        private static void ConfigureStationTab(Button btn, string label, float xMin, float xMax, RetinaLayoutMetrics rm)
        {
            if (btn == null) return;
            var rt = btn.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = new Vector2(xMin, 0.765f);
                rt.anchorMax = new Vector2(xMax, 0.865f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
            var t = btn.GetComponentInChildren<Text>(true);
            if (t != null)
            {
                t.text = label;
                t.fontStyle = FontStyle.Bold;
                t.fontSize = rm.buttonFontPx;
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = Mathf.RoundToInt(11f * rm.uiUnit);
                t.resizeTextMaxSize = rm.buttonFontPx;
                t.verticalOverflow = VerticalWrapMode.Truncate;
            }
        }

        private static void SetAnchorRect(Transform tr, float xMin, float yMin, float xMax, float yMax)
        {
            var rt = tr as RectTransform;
            if (rt == null) return;
            rt.anchorMin = new Vector2(xMin, yMin);
            rt.anchorMax = new Vector2(xMax, yMax);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static Text FormatCardText(Transform tr, int size, int minSize, int maxSize, FontStyle style, TextAnchor align)
        {
            if (tr == null) return null;
            var t = tr.GetComponent<Text>();
            if (t == null) return null;
            t.fontStyle = style;
            t.fontSize = size;
            t.alignment = align;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = minSize;
            t.resizeTextMaxSize = maxSize;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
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
            NormalizeCompactStationLayout();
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
