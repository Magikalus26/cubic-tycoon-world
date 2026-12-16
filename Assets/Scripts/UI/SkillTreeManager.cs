using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Manages the 6-tier Inventory Expansion Skill Tree (4 -> 6 -> 10 -> 14 -> 18 -> 22 -> 28 slots),
    /// top-left HUD button with live green affordable badge, Fortnite/Forager overlay window,
    /// PlayerPrefs persistence, synthesized Web Audio unlock fanfare, and FPS camera/cursor pause.
    /// </summary>
    public class SkillTreeManager : MonoBehaviour
    {
        [Serializable]
        public class SkillTierDef
        {
            public string title;
            public int bonusSlots;
            public int totalSlotsAfter;
            public ResourceCost[] costs;
        }

        private const string SAVE_KEY = "CubicTycoon_UnlockedSkillTierCount";

        [Header("Core References")]
        public InventorySystem inventory;

        [Header("HUD Button (Top-Left Safe Area)")]
        public Button openSkillsButton;
        public GameObject affordableBadge;

        [Header("Skill Tree Overlay Panel")]
        public GameObject skillTreePanel;
        public ScrollRect skillScrollRect;
        public Button closeSkillsButton;
        public Text capacitySummaryText;
        public SkillCardUI[] skillCards; // Length = 6

        [Header("Camera Sensitivity Setting (0.05..0.50, PlayerPrefs)")]
        public Slider cameraSensitivitySlider;
        public Text cameraSensitivityValueText;
        public TouchLookArea touchLookArea;

        public static bool IsAnyMenuOpen { get; private set; }
        public static int LastMenuCloseFrame { get; private set; } = -1;
        public bool IsSkillTreeOpen => skillTreePanel != null && skillTreePanel.activeSelf;
        public int UnlockedTierCount { get; private set; } = 0;

        private SkillTierDef[] _tiers;
        private AudioSource _audioSource;
        private AudioClip _unlockFanfareClip;
        private float _badgePulsePhase;
        private float _lastToggleUnscaledTime = -10f;

        private void Awake()
        {
            BuildTierDefinitions();

            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.65f;
            _unlockFanfareClip = GenerateUnlockFanfare();
        }

        private void OnCameraSensitivityChanged(float value)
        {
            float clamped = Mathf.Clamp(value, TouchLookArea.MIN_SENSITIVITY, TouchLookArea.MAX_SENSITIVITY);
            if (touchLookArea == null) touchLookArea = FindAnyObjectByType<TouchLookArea>(FindObjectsInactive.Include);
            if (touchLookArea != null)
            {
                touchLookArea.SetSensitivity(clamped, savePref: true);
            }
            else
            {
                PlayerPrefs.SetFloat(TouchLookArea.PREF_TOUCH_SENSITIVITY, clamped);
                PlayerPrefs.Save();
            }
            UpdateSensitivityLabel(clamped);
        }

        private void UpdateSensitivityLabel(float value)
        {
            if (cameraSensitivityValueText != null)
                cameraSensitivityValueText.text = $"{value:0.00}";
        }

        private void BuildTierDefinitions()
        {
            _tiers = new[]
            {
                new SkillTierDef
                {
                    title = "Sac d'Apprenti",
                    bonusSlots = 2,
                    totalSlotsAfter = 6,
                    costs = new[] { new ResourceCost(ResourceType.Wood, 15) }
                },
                new SkillTierDef
                {
                    title = "Sac de Mineur",
                    bonusSlots = 4,
                    totalSlotsAfter = 10,
                    costs = new[] { new ResourceCost(ResourceType.Wood, 15), new ResourceCost(ResourceType.Stone, 10) }
                },
                new SkillTierDef
                {
                    title = "Sac Renforcé",
                    bonusSlots = 4,
                    totalSlotsAfter = 14,
                    costs = new[] { new ResourceCost(ResourceType.Stone, 15), new ResourceCost(ResourceType.CopperIngot, 5) }
                },
                new SkillTierDef
                {
                    title = "Sac d'Artisan",
                    bonusSlots = 4,
                    totalSlotsAfter = 18,
                    costs = new[] { new ResourceCost(ResourceType.CopperIngot, 5), new ResourceCost(ResourceType.IronIngot, 10) }
                },
                new SkillTierDef
                {
                    title = "Sac d'Explorateur",
                    bonusSlots = 4,
                    totalSlotsAfter = 22,
                    costs = new[] { new ResourceCost(ResourceType.IronIngot, 20), new ResourceCost(ResourceType.Diamond, 5) }
                },
                new SkillTierDef
                {
                    title = "Coffre Dimensionnel",
                    bonusSlots = 6,
                    totalSlotsAfter = 28,
                    costs = new[] { new ResourceCost(ResourceType.Diamond, 40) }
                },
            };
        }

        private void Start()
        {
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (touchLookArea == null) touchLookArea = FindAnyObjectByType<TouchLookArea>(FindObjectsInactive.Include);

            if (openSkillsButton != null)
            {
                openSkillsButton.onClick.RemoveAllListeners();
                openSkillsButton.onClick.AddListener(OnOpenSkillsButtonClicked);
                openSkillsButton.gameObject.SetActive(true);
            }
            if (closeSkillsButton != null)
            {
                closeSkillsButton.onClick.RemoveAllListeners();
                closeSkillsButton.onClick.AddListener(CloseSkillTree);
            }

            if (cameraSensitivitySlider != null)
            {
                cameraSensitivitySlider.minValue = TouchLookArea.MIN_SENSITIVITY;
                cameraSensitivitySlider.maxValue = TouchLookArea.MAX_SENSITIVITY;
                float savedSens = touchLookArea != null
                    ? touchLookArea.TouchSensitivity
                    : Mathf.Clamp(PlayerPrefs.GetFloat(TouchLookArea.PREF_TOUCH_SENSITIVITY, TouchLookArea.DEFAULT_SENSITIVITY), TouchLookArea.MIN_SENSITIVITY, TouchLookArea.MAX_SENSITIVITY);
                cameraSensitivitySlider.SetValueWithoutNotify(savedSens);
                UpdateSensitivityLabel(savedSens);
                cameraSensitivitySlider.onValueChanged.AddListener(OnCameraSensitivityChanged);
            }

            if (skillCards != null)
            {
                for (int i = 0; i < skillCards.Length; i++)
                {
                    if (skillCards[i] != null) skillCards[i].Bind(this, i);
                }
            }

            if (inventory != null)
            {
                inventory.OnInventoryChanged += RefreshUI;
            }

            // Restore saved progression cleanly
            LoadProgress();

            if (skillTreePanel != null)
            {
                if (skillScrollRect == null) skillScrollRect = skillTreePanel.GetComponentInChildren<ScrollRect>(true);
                if (skillScrollRect != null) MobileScrollRectFixer.EnsureOn(skillScrollRect);
                skillTreePanel.SetActive(false);
            }
            RefreshGlobalMenuState();
            RefreshUI();
        }

        private void OnDestroy()
        {
            if (inventory != null) inventory.OnInventoryChanged -= RefreshUI;
            IsAnyMenuOpen = false;
        }

        private void Update()
        {
            // Gentle pulsing glow on the green affordable badge!
            if (affordableBadge != null && affordableBadge.activeSelf)
            {
                _badgePulsePhase += Time.deltaTime * 5f;
                float s = 1f + Mathf.Sin(_badgePulsePhase) * 0.14f;
                affordableBadge.transform.localScale = new Vector3(s, s, 1f);
            }

            if (MainMenuController.IsBlockingGameplay) return;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.kKey.wasPressedThisFrame || kb.cKey.wasPressedThisFrame)
            {
                ToggleSkillTree();
            }
            else if (IsSkillTreeOpen && kb.escapeKey.wasPressedThisFrame)
            {
                CloseSkillTree();
            }
        }

        public void OnOpenSkillsButtonClicked()
        {
            // Anti-double-fire guard (prevents WebGL touch+mouse or double-listener instant close!)
            if (Time.unscaledTime - _lastToggleUnscaledTime < 0.18f) return;
            if (IsSkillTreeOpen) CloseSkillTree();
            else OpenSkillTree();
        }

        public void ToggleSkillTree()
        {
            if (Time.unscaledTime - _lastToggleUnscaledTime < 0.12f) return;
            if (IsSkillTreeOpen) CloseSkillTree();
            else OpenSkillTree();
        }

        public void OpenSkillTree()
        {
            if (skillTreePanel == null) return;
            _lastToggleUnscaledTime = Time.unscaledTime;

            // Cancel any active placement first so it cannot swallow input or close menus
            var placement = FindAnyObjectByType<BuildPlacementController>();
            if (placement != null && placement.IsPlacing) placement.CancelPlacement();

            // Close all OTHER menus BEFORE activating SkillTreePanel (never closes SkillTreePanel itself!)
            CloseAllMenusExcept(this);

            // Keep top-left HUD button always active and visible
            if (openSkillsButton != null && !openSkillsButton.gameObject.activeSelf)
                openSkillsButton.gameObject.SetActive(true);

            // Bring SkillTreePanel to the very front above all HUD & window frames with guaranteed full visibility
            skillTreePanel.SetActive(true);
            skillTreePanel.transform.SetAsLastSibling();
            skillTreePanel.transform.localScale = Vector3.one;

            var cg = skillTreePanel.GetComponent<CanvasGroup>();
            if (cg == null) cg = skillTreePanel.AddComponent<CanvasGroup>();
            cg.alpha = 1f;
            cg.interactable = true;
            cg.blocksRaycasts = true;

            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);

            RefreshUI();
            SnapSkillsScrollToTop();
            StartCoroutine(ResetSkillsScrollTopNextFrame());
            RefreshGlobalMenuState();
        }

        public void SnapSkillsScrollToTop()
        {
            if (skillTreePanel == null) return;
            if (skillScrollRect == null) skillScrollRect = skillTreePanel.GetComponentInChildren<ScrollRect>(true);
            if (skillScrollRect == null) return;

            MobileScrollRectFixer.EnsureOn(skillScrollRect);

            // Enforce strict top-anchored Content pivot=(0.5, 1) so Palier 1 is ALWAYS at the very top!
            RectTransform content = skillScrollRect.content;
            if (content != null)
            {
                content.anchorMin = new Vector2(0f, 1f);
                content.anchorMax = new Vector2(1f, 1f);
                content.pivot = new Vector2(0.5f, 1f);
                content.anchoredPosition = Vector2.zero;
            }

            UIScaleManager.Instance?.ApplyScaleNow(force: true);
            Canvas.ForceUpdateCanvases();
            if (content != null) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            skillScrollRect.velocity = Vector2.zero;
            skillScrollRect.verticalNormalizedPosition = 1f;
            if (content != null) content.anchoredPosition = Vector2.zero;
        }

        private System.Collections.IEnumerator ResetSkillsScrollTopNextFrame()
        {
            yield return null;
            if (IsSkillTreeOpen && skillScrollRect != null)
            {
                Canvas.ForceUpdateCanvases();
                if (skillScrollRect.content != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(skillScrollRect.content);
                    skillScrollRect.content.anchoredPosition = Vector2.zero;
                }
                skillScrollRect.velocity = Vector2.zero;
                skillScrollRect.verticalNormalizedPosition = 1f;
            }
        }

        public void CloseSkillTree()
        {
            if (skillTreePanel == null || !skillTreePanel.activeSelf) return;
            _lastToggleUnscaledTime = Time.unscaledTime;
            skillTreePanel.SetActive(false);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            RefreshGlobalMenuState();
        }

        public static void CloseAllMenusExcept(MonoBehaviour keepOpen)
        {
            var st = FindAnyObjectByType<SkillTreeManager>();
            if (st != null && st != keepOpen && st.IsSkillTreeOpen) st.CloseSkillTree();

            var inv = FindAnyObjectByType<InventorySystem>();
            if (inv != null && inv != keepOpen && inv.IsBackpackOpen) inv.CloseBackpack();

            var bm = FindAnyObjectByType<BuildMenuManager>();
            if (bm != null && bm != keepOpen && bm.IsBuildMenuOpen) bm.CloseBuildMenu();

            var cu = FindAnyObjectByType<ChestUIManager>();
            if (cu != null && cu != keepOpen && cu.IsChestUIOpen) cu.CloseChest();

            var us = FindAnyObjectByType<UpgradeStationUIManager>();
            if (us != null && us != keepOpen && us.IsStationUIOpen) us.CloseStation();

            var mu = FindAnyObjectByType<MachineUIManager>();
            if (mu != null && mu != keepOpen && mu.IsMachineUIOpen) mu.CloseAll();

            var nu = FindAnyObjectByType<LogisticsNetworkUIManager>();
            if (nu != null && nu != keepOpen && nu.IsNetworkUIOpen) nu.ClosePanel();

            var aeu = FindAnyObjectByType<AEUIManager>();
            if (aeu != null && aeu != keepOpen && aeu.IsAEUIOpen) aeu.CloseAll();

            var bmu = BasicMachinesUIManager.Instance;
            if (bmu != null && bmu != keepOpen && bmu.IsOpen) bmu.CloseAll();

            var cmu = ChickenMachinesUIManager.Instance;
            if (cmu != null && cmu != keepOpen && cmu.IsOpen) cmu.CloseAll();

            var sdu = StorageDrawerUIManager.Instance;
            if (sdu != null && sdu != keepOpen && sdu.IsOpen) sdu.CloseDrawer();
        }

        public static void RefreshGlobalMenuState()
        {
            var st = FindAnyObjectByType<SkillTreeManager>();
            var inv = FindAnyObjectByType<InventorySystem>();
            var bm = FindAnyObjectByType<BuildMenuManager>();
            var cu = FindAnyObjectByType<ChestUIManager>();
            var us = FindAnyObjectByType<UpgradeStationUIManager>();
            var mu = FindAnyObjectByType<MachineUIManager>();
            var nu = FindAnyObjectByType<LogisticsNetworkUIManager>();
            var aeu = FindAnyObjectByType<AEUIManager>();
            var bmu = BasicMachinesUIManager.Instance;
            var cmu = ChickenMachinesUIManager.Instance;
            var sdu = StorageDrawerUIManager.Instance;
            bool open = MainMenuController.IsBlockingGameplay ||
                        (st != null && st.IsSkillTreeOpen) ||
                        (inv != null && inv.IsBackpackOpen) ||
                        (bm != null && bm.IsBuildMenuOpen) ||
                        (cu != null && cu.IsChestUIOpen) ||
                        (us != null && us.IsStationUIOpen) ||
                        (mu != null && mu.IsMachineUIOpen) ||
                        (nu != null && nu.IsNetworkUIOpen) ||
                        (aeu != null && aeu.IsAEUIOpen) ||
                        (bmu != null && bmu.IsOpen) ||
                        (cmu != null && cmu.IsOpen) ||
                        (sdu != null && sdu.IsOpen);
            bool wasOpen = IsAnyMenuOpen;
            IsAnyMenuOpen = open;
            if (wasOpen && !open)
            {
                LastMenuCloseFrame = Time.frameCount;
            }

            if (open)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        public bool CanAffordTier(int tierIdx)
        {
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (inventory == null || _tiers == null || tierIdx < 0 || tierIdx >= _tiers.Length) return false;
            if (tierIdx != UnlockedTierCount) return false; // Must unlock sequentially!

            return inventory.HasResources(_tiers[tierIdx].costs);
        }

        public bool TryUnlockTier(int tierIdx)
        {
            if (!CanAffordTier(tierIdx)) return false;

            SkillTierDef tier = _tiers[tierIdx];

            // Atomically deduct exact resources via unified InventorySystem.ConsumeResources
            if (!inventory.ConsumeResources(tier.costs))
                return false;

            UnlockedTierCount = tierIdx + 1;
            inventory.ExpandCapacity(tier.bonusSlots);
            SaveProgress();
            SaveSystem.RequestImmediateSave();

            if (_audioSource != null && _unlockFanfareClip != null)
            {
                _audioSource.PlayOneShot(_unlockFanfareClip, 0.85f);
            }

            RefreshUI();
            return true;
        }

        public void SetUnlockedTierCountFromSave(int count)
        {
            UnlockedTierCount = Mathf.Clamp(count, 0, _tiers != null ? _tiers.Length : 6);
            PlayerPrefs.SetInt(SAVE_KEY, UnlockedTierCount);
            RefreshUI();
        }

        public void ResetProgressForTest()
        {
            UnlockedTierCount = 0;
            PlayerPrefs.DeleteKey(SAVE_KEY);
            if (inventory != null) inventory.SetCapacity(InventorySystem.BASE_SLOTS);
            RefreshUI();
        }

        public void RefreshUI()
        {
            if (_tiers == null) return;

            bool anyAffordable = UnlockedTierCount < _tiers.Length && CanAffordTier(UnlockedTierCount);
            if (affordableBadge != null)
            {
                affordableBadge.SetActive(anyAffordable);
            }

            if (capacitySummaryText != null && inventory != null)
            {
                capacitySummaryText.text = $"Capacité actuelle : {inventory.MaxSlots} / {InventorySystem.MAX_POSSIBLE_SLOTS} slots  (Palier {UnlockedTierCount}/6)";
            }

            if (skillCards == null) return;
            for (int i = 0; i < skillCards.Length && i < _tiers.Length; i++)
            {
                if (skillCards[i] == null) continue;
                SkillCardState state;
                if (i < UnlockedTierCount) state = SkillCardState.Unlocked;
                else if (i == UnlockedTierCount) state = CanAffordTier(i) ? SkillCardState.AvailableAffordable : SkillCardState.AvailableMissingMats;
                else state = SkillCardState.Locked;

                SkillTierDef def = _tiers[i];
                skillCards[i].Refresh(def.title, def.bonusSlots, def.totalSlotsAfter, def.costs, inventory, state);
            }
        }

        private void SaveProgress()
        {
            PlayerPrefs.SetInt(SAVE_KEY, UnlockedTierCount);
            PlayerPrefs.Save();
        }

        private void LoadProgress()
        {
            UnlockedTierCount = Mathf.Clamp(PlayerPrefs.GetInt(SAVE_KEY, 0), 0, _tiers.Length);
            int totalSlots = InventorySystem.BASE_SLOTS;
            for (int i = 0; i < UnlockedTierCount; i++)
            {
                totalSlots += _tiers[i].bonusSlots;
            }
            if (inventory != null)
            {
                inventory.SetCapacity(totalSlots);
            }
        }

        private static AudioClip GenerateUnlockFanfare()
        {
            const int sr = 22050;
            const float dur = 0.42f;
            int len = Mathf.RoundToInt(sr * dur);
            float[] data = new float[len];
            // Bright Fortnite/Forager ascending major chord arpeggio (C5 -> E5 -> G5 -> C6)
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f };
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sr;
                float sample = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    float nt = t - n * 0.065f;
                    if (nt < 0f) continue;
                    float env = Mathf.Exp(-nt * 11f) * Mathf.Clamp01(nt / 0.008f);
                    sample += (Mathf.Sin(2f * Mathf.PI * notes[n] * nt) * 0.55f
                             + Mathf.Sin(2f * Mathf.PI * notes[n] * 2f * nt) * 0.20f) * env;
                }
                data[i] = Mathf.Clamp(sample * 0.45f, -0.95f, 0.95f);
            }
            var clip = AudioClip.Create("SkillUnlockFanfare", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
