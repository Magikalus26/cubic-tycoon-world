using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Full Main Menu, In-Game Pause Menu, and Settings Panel controller for Cubic Tycoon World:
    /// - Launches cleanly into Main Menu with slow scenic 3D island orbit camera + cel-shaded panorama
    /// - CONTINUER (auto-shown if save exists, with live machine & resource summary)
    /// - NOUVELLE PARTIE (with confirmation modal if a save already exists)
    /// - PARAMETRES (Audio Volume, iPhone 16e Touch Camera Sensitivity, Show/Hide Touch Controls on PC)
    /// - In-game top-left MENU / PAUSE button & Escape shortcut (Resume, Save, Settings, Return to Main Menu)
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        public const string PREF_AUDIO_VOLUME = "CubicTycoon_AudioVolume";
        public const string PREF_SHOW_TOUCH = "CubicTycoon_ShowTouchControls";

        public static MainMenuController Instance { get; private set; }
        public static bool IsMainMenuActive => Instance != null && Instance._inMainMenu;
        public static bool IsPauseMenuOpen => Instance != null && Instance._inPauseMenu;
        public static bool IsBlockingGameplay => IsMainMenuActive || IsPauseMenuOpen;

        [Header("Core References")]
        public PlayerFPSController playerController;
        public SaveSystem saveSystem;
        public TouchLookArea touchLookArea;
        public MobileTouchHUD mobileTouchHud;
        public GameObject gameplayHudRoot;

        [Header("Main Menu UI")]
        public GameObject mainMenuRoot;
        public RectTransform backgroundArtRect;
        public RectTransform logoRect;
        public Button continueButton;
        public Text continueSummaryText;
        public Button newGameButton;
        public Button mainSettingsButton;

        [Header("New Game Confirm Modal")]
        public GameObject confirmNewGamePanel;
        public Button confirmNewGameYesButton;
        public Button confirmNewGameNoButton;

        [Header("Pause Menu UI (In-Game)")]
        public Button hudPauseButton;
        public GameObject pauseMenuRoot;
        public Button pauseResumeButton;
        public Button pauseSaveButton;
        public Text pauseSaveFeedbackText;
        public Button pauseSettingsButton;
        public Button pauseMainMenuButton;

        [Header("Shared Settings Modal")]
        public GameObject settingsPanelRoot;
        public Button settingsCloseButton;
        public Slider volumeSlider;
        public Text volumeValueText;
        public Slider sensitivitySlider;
        public Text sensitivityValueText;
        public Button touchToggleButton;
        public Text touchToggleLabel;

        [Header("Scenic Island Orbit Camera")]
        [SerializeField] private Vector3 orbitCenter = new Vector3(236f, 16f, 248f);
        [SerializeField] private float orbitRadius = 46f;
        [SerializeField] private float orbitHeight = 30f;
        [SerializeField] private float orbitSpeedDeg = 5.5f;

        private bool _inMainMenu = true;
        private bool _inPauseMenu = false;
        private bool _showTouchControls = true;
        private float _orbitAngle = 25f;
        private float _menuAnimTime = 0f;

        private Camera _mainCam;
        private Transform _savedCamParent;
        private Vector3 _savedCamLocalPos;
        private Quaternion _savedCamLocalRot;
        private bool _camDetachedForOrbit;
        private bool _skipEscapeThisFrame;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            float vol = Mathf.Clamp01(PlayerPrefs.GetFloat(PREF_AUDIO_VOLUME, 0.85f));
            AudioListener.volume = vol;
            _showTouchControls = PlayerPrefs.GetInt(PREF_SHOW_TOUCH, 1) != 0;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void ResolveReferences()
        {
            if (playerController == null) playerController = FindAnyObjectByType<PlayerFPSController>();
            if (saveSystem == null) saveSystem = FindAnyObjectByType<SaveSystem>();
            if (touchLookArea == null) touchLookArea = FindAnyObjectByType<TouchLookArea>(FindObjectsInactive.Include);
            if (mobileTouchHud == null) mobileTouchHud = FindAnyObjectByType<MobileTouchHUD>(FindObjectsInactive.Include);
            if (_mainCam == null)
            {
                if (playerController != null && playerController.cameraPivot != null)
                    _mainCam = playerController.cameraPivot.GetComponentInChildren<Camera>(true);
                if (_mainCam == null) _mainCam = Camera.main;
            }
        }

        private void Start()
        {
            ResolveReferences();

            if (continueButton != null) continueButton.onClick.AddListener(OnContinueClicked);
            if (newGameButton != null) newGameButton.onClick.AddListener(OnNewGameClicked);
            if (mainSettingsButton != null) mainSettingsButton.onClick.AddListener(OpenSettings);

            if (confirmNewGameYesButton != null) confirmNewGameYesButton.onClick.AddListener(ConfirmStartNewGame);
            if (confirmNewGameNoButton != null) confirmNewGameNoButton.onClick.AddListener(CloseConfirmNewGame);

            if (hudPauseButton != null) hudPauseButton.onClick.AddListener(TogglePauseMenu);
            if (pauseResumeButton != null) pauseResumeButton.onClick.AddListener(ClosePauseMenu);
            if (pauseSaveButton != null) pauseSaveButton.onClick.AddListener(OnPauseSaveClicked);
            if (pauseSettingsButton != null) pauseSettingsButton.onClick.AddListener(OpenSettings);
            if (pauseMainMenuButton != null) pauseMainMenuButton.onClick.AddListener(ReturnToMainMenu);

            if (settingsCloseButton != null) settingsCloseButton.onClick.AddListener(CloseSettings);
            if (touchToggleButton != null) touchToggleButton.onClick.AddListener(OnToggleTouchControlsClicked);

            InitSettingsControls();
            ApplyTouchControlsVisibility();

            // Initialize persistent UIScaleManager & responsive MainMenuUI + embed Display Options inside Settings modal!
            UIScaleManager.EnsureInstance().ApplyScaleNow(force: true);
            if (mainMenuRoot != null) MainMenuUI.EnsureOn(mainMenuRoot);
            DisplayOptionsPanel.EnsureInSettings(settingsPanelRoot);

            // Launch cleanly into Main Menu with scenic island orbit
            EnterMainMenu();
        }

        private void InitSettingsControls()
        {
            float vol = Mathf.Clamp01(PlayerPrefs.GetFloat(PREF_AUDIO_VOLUME, 0.85f));
            AudioListener.volume = vol;
            if (volumeSlider != null)
            {
                volumeSlider.minValue = 0f;
                volumeSlider.maxValue = 1f;
                volumeSlider.SetValueWithoutNotify(vol);
                volumeSlider.onValueChanged.AddListener(OnVolumeChanged);
            }
            UpdateVolumeLabel(vol);

            float sens = touchLookArea != null
                ? touchLookArea.TouchSensitivity
                : Mathf.Clamp(PlayerPrefs.GetFloat(TouchLookArea.PREF_TOUCH_SENSITIVITY, TouchLookArea.DEFAULT_SENSITIVITY),
                    TouchLookArea.MIN_SENSITIVITY, TouchLookArea.MAX_SENSITIVITY);
            if (sensitivitySlider != null)
            {
                sensitivitySlider.minValue = TouchLookArea.MIN_SENSITIVITY;
                sensitivitySlider.maxValue = TouchLookArea.MAX_SENSITIVITY;
                sensitivitySlider.SetValueWithoutNotify(sens);
                sensitivitySlider.onValueChanged.AddListener(OnSensitivityChanged);
            }
            UpdateSensitivityLabel(sens);
            UpdateTouchToggleVisual();
        }

        public void EnterMainMenu()
        {
            ResolveReferences();
            SkillTreeManager.CloseAllMenusExcept(null);

            _inMainMenu = true;
            _inPauseMenu = false;

            if (mainMenuRoot != null) mainMenuRoot.SetActive(true);
            if (pauseMenuRoot != null) pauseMenuRoot.SetActive(false);
            if (settingsPanelRoot != null) settingsPanelRoot.SetActive(false);
            if (confirmNewGamePanel != null) confirmNewGamePanel.SetActive(false);
            if (gameplayHudRoot != null) gameplayHudRoot.SetActive(false);

            RefreshContinueButton();
            BeginOrbitCamera();

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void RefreshContinueButton()
        {
            bool hasSave = SaveSystem.HasSaveData();
            if (continueButton != null)
            {
                continueButton.gameObject.SetActive(hasSave);
            }
            if (continueSummaryText != null)
            {
                continueSummaryText.gameObject.SetActive(hasSave);
                if (hasSave)
                {
                    continueSummaryText.text = SaveSystem.GetSaveSummary(out _, out _, out _);
                }
            }
            if (mainMenuRoot != null)
            {
                MainMenuUI.EnsureOn(mainMenuRoot)?.OnSaveStateRefreshed(hasSave);
            }
        }

        public void OnContinueClicked()
        {
            EnterGameplay();
        }

        public void OnNewGameClicked()
        {
            if (SaveSystem.HasSaveData() && confirmNewGamePanel != null)
            {
                confirmNewGamePanel.SetActive(true);
                return;
            }
            ConfirmStartNewGame();
        }

        public void CloseConfirmNewGame()
        {
            if (confirmNewGamePanel != null) confirmNewGamePanel.SetActive(false);
        }

        public void ConfirmStartNewGame()
        {
            ResolveReferences();
            if (confirmNewGamePanel != null) confirmNewGamePanel.SetActive(false);
            if (saveSystem != null)
            {
                saveSystem.ResetSaveAndWorld();
            }
            EnterGameplay();
        }

        private void EnterGameplay()
        {
            ResolveReferences();
            _inMainMenu = false;
            _inPauseMenu = false;

            EndOrbitCamera();

            if (mainMenuRoot != null) mainMenuRoot.SetActive(false);
            if (pauseMenuRoot != null) pauseMenuRoot.SetActive(false);
            if (settingsPanelRoot != null) settingsPanelRoot.SetActive(false);
            if (confirmNewGamePanel != null) confirmNewGamePanel.SetActive(false);
            if (gameplayHudRoot != null) gameplayHudRoot.SetActive(true);

            ApplyTouchControlsVisibility();

            if (playerController != null)
            {
                playerController.TeleportSafely(playerController.transform.position);
            }

            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void TogglePauseMenu()
        {
            if (_inMainMenu) return;
            if (_inPauseMenu) ClosePauseMenu();
            else OpenPauseMenu();
        }

        public void OpenPauseMenu()
        {
            if (_inMainMenu) return;
            SkillTreeManager.CloseAllMenusExcept(null);
            _inPauseMenu = true;
            if (pauseMenuRoot != null) pauseMenuRoot.SetActive(true);
            if (settingsPanelRoot != null) settingsPanelRoot.SetActive(false);
            if (pauseSaveFeedbackText != null) pauseSaveFeedbackText.text = "";
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void ClosePauseMenu()
        {
            _inPauseMenu = false;
            if (pauseMenuRoot != null) pauseMenuRoot.SetActive(false);
            if (settingsPanelRoot != null) settingsPanelRoot.SetActive(false);
            SkillTreeManager.RefreshGlobalMenuState();
        }

        public void OnPauseSaveClicked()
        {
            ResolveReferences();
            if (saveSystem != null)
            {
                saveSystem.SaveNow(showToast: true);
                if (pauseSaveFeedbackText != null)
                    pauseSaveFeedbackText.text = "Partie sauvegardée !";
            }
        }

        public void ReturnToMainMenu()
        {
            ResolveReferences();
            if (saveSystem != null)
                saveSystem.SaveNow(showToast: false);
            EnterMainMenu();
        }

        public void OpenSettings()
        {
            if (settingsPanelRoot == null) return;
            // Refresh live values before showing
            if (touchLookArea == null) touchLookArea = FindAnyObjectByType<TouchLookArea>(FindObjectsInactive.Include);
            if (sensitivitySlider != null && touchLookArea != null)
            {
                sensitivitySlider.SetValueWithoutNotify(touchLookArea.TouchSensitivity);
                UpdateSensitivityLabel(touchLookArea.TouchSensitivity);
            }
            UpdateTouchToggleVisual();
            DisplayOptionsPanel.EnsureInSettings(settingsPanelRoot)?.RefreshVisuals();
            settingsPanelRoot.SetActive(true);
            settingsPanelRoot.transform.SetAsLastSibling();
            var setCard = settingsPanelRoot.transform.Find("SettingsCard");
            if (setCard != null) setCard.GetComponent<CompactWindowScaler>()?.ApplyCompactNow();
        }

        public void CloseSettings()
        {
            if (settingsPanelRoot != null) settingsPanelRoot.SetActive(false);
        }

        private void OnVolumeChanged(float v)
        {
            float clamped = Mathf.Clamp01(v);
            AudioListener.volume = clamped;
            PlayerPrefs.SetFloat(PREF_AUDIO_VOLUME, clamped);
            PlayerPrefs.Save();
            UpdateVolumeLabel(clamped);
        }

        private void UpdateVolumeLabel(float v)
        {
            if (volumeValueText != null)
                volumeValueText.text = $"{Mathf.RoundToInt(v * 100f)}%";
        }

        private void OnSensitivityChanged(float v)
        {
            float clamped = Mathf.Clamp(v, TouchLookArea.MIN_SENSITIVITY, TouchLookArea.MAX_SENSITIVITY);
            if (touchLookArea == null) touchLookArea = FindAnyObjectByType<TouchLookArea>(FindObjectsInactive.Include);
            if (touchLookArea != null)
                touchLookArea.SetSensitivity(clamped, savePref: true);
            else
            {
                PlayerPrefs.SetFloat(TouchLookArea.PREF_TOUCH_SENSITIVITY, clamped);
                PlayerPrefs.Save();
            }

            // Keep SkillTree sensitivity slider synchronized too
            var st = FindAnyObjectByType<SkillTreeManager>();
            if (st != null && st.cameraSensitivitySlider != null)
            {
                st.cameraSensitivitySlider.SetValueWithoutNotify(clamped);
                if (st.cameraSensitivityValueText != null)
                    st.cameraSensitivityValueText.text = $"{clamped:0.00}";
            }
            UpdateSensitivityLabel(clamped);
        }

        private void UpdateSensitivityLabel(float v)
        {
            if (sensitivityValueText != null)
                sensitivityValueText.text = $"{v:0.00}";
        }

        private void OnToggleTouchControlsClicked()
        {
            _showTouchControls = !_showTouchControls;
            PlayerPrefs.SetInt(PREF_SHOW_TOUCH, _showTouchControls ? 1 : 0);
            PlayerPrefs.Save();
            ApplyTouchControlsVisibility();
            UpdateTouchToggleVisual();
        }

        private void ApplyTouchControlsVisibility()
        {
            if (mobileTouchHud == null) mobileTouchHud = FindAnyObjectByType<MobileTouchHUD>(FindObjectsInactive.Include);
            if (mobileTouchHud != null)
            {
                mobileTouchHud.SetTouchControlsVisible(_showTouchControls);
            }
        }

        private void UpdateTouchToggleVisual()
        {
            if (touchToggleLabel != null)
                touchToggleLabel.text = _showTouchControls ? "TACTILE : ACTIVÉ" : "TACTILE : MASQUÉ";
            if (touchToggleButton != null)
            {
                var img = touchToggleButton.GetComponent<Image>();
                if (img != null)
                    img.color = _showTouchControls ? Color.white : new Color(0.65f, 0.70f, 0.78f, 1f);
            }
        }

        private void BeginOrbitCamera()
        {
            if (_mainCam == null || _camDetachedForOrbit) return;
            _savedCamParent = _mainCam.transform.parent;
            _savedCamLocalPos = _mainCam.transform.localPosition;
            _savedCamLocalRot = _mainCam.transform.localRotation;
            _mainCam.transform.SetParent(null, true);
            _camDetachedForOrbit = true;
            UpdateOrbitCameraTransform();
        }

        private void EndOrbitCamera()
        {
            if (_mainCam == null || !_camDetachedForOrbit) return;
            _mainCam.transform.SetParent(_savedCamParent, false);
            _mainCam.transform.localPosition = _savedCamLocalPos;
            _mainCam.transform.localRotation = _savedCamLocalRot;
            _camDetachedForOrbit = false;
        }

        private void UpdateOrbitCameraTransform()
        {
            if (_mainCam == null || !_camDetachedForOrbit) return;
            float rad = _orbitAngle * Mathf.Deg2Rad;
            Vector3 pos = new Vector3(
                orbitCenter.x + Mathf.Cos(rad) * orbitRadius,
                orbitCenter.y + orbitHeight,
                orbitCenter.z + Mathf.Sin(rad) * orbitRadius);
            _mainCam.transform.position = pos;
            _mainCam.transform.LookAt(orbitCenter + Vector3.up * 2f);
        }

        private void Update()
        {
            if (_inMainMenu)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                _orbitAngle = (_orbitAngle + orbitSpeedDeg * dt) % 360f;
                _menuAnimTime += dt;
                UpdateOrbitCameraTransform();

                // Subtle gentle breathing motion on the logo crest & scenic backdrop
                if (logoRect != null)
                {
                    float s = 1f + Mathf.Sin(_menuAnimTime * 2.2f) * 0.025f;
                    logoRect.localScale = new Vector3(s, s, 1f);
                }
                if (backgroundArtRect != null)
                {
                    float pan = Mathf.Sin(_menuAnimTime * 0.25f) * 18f;
                    backgroundArtRect.anchoredPosition = new Vector2(pan, 0f);
                }

                Keyboard kbMenu = Keyboard.current;
                if (kbMenu != null && kbMenu.escapeKey.wasPressedThisFrame)
                {
                    if (settingsPanelRoot != null && settingsPanelRoot.activeSelf) CloseSettings();
                    else if (confirmNewGamePanel != null && confirmNewGamePanel.activeSelf) CloseConfirmNewGame();
                }
                return;
            }

            if (_skipEscapeThisFrame)
            {
                _skipEscapeThisFrame = false;
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (settingsPanelRoot != null && settingsPanelRoot.activeSelf)
                {
                    CloseSettings();
                }
                else if (_inPauseMenu)
                {
                    ClosePauseMenu();
                }
                else if (!SkillTreeManager.IsAnyMenuOpen && Time.frameCount != SkillTreeManager.LastMenuCloseFrame)
                {
                    var placement = FindAnyObjectByType<BuildPlacementController>();
                    if (placement == null || !placement.IsPlacing)
                    {
                        OpenPauseMenu();
                    }
                }
            }
        }
    }
}
