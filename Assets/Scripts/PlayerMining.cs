using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// First-person pickaxe controller with:
    /// - Hybrid mining triggers: F key (hold = auto-swing every 0.45s), Left Mouse Click/Hold, and Mobile MINE button
    /// - Dynamic 3-phase FPS pickaxe wind-up / strike / return animation + walk bobbing
    /// - 4.5m resource raycast, diegetic target HP HUD, cubic hit particles & procedural Web Audio
    /// - Spawns 2-3 parabolic floating ResourceDrops on node destruction + crystalline pickup chime & floating toast.
    /// </summary>
    public class PlayerMining : MonoBehaviour
    {
        [Header("Core References")]
        public Camera playerCamera;
        public CharacterController characterController;
        public InventorySystem inventory;
        public Transform pickaxeRoot;
        public TouchButtonHold mineButton;
        public BuildPlacementController placementController;
        public ChestUIManager chestUIManager;
        public UpgradeStationUIManager upgradeStationUIManager;
        public MachineUIManager machineUIManager;

        [Header("FPS Held Upgrade Card & Wrench Viewmodels")]
        public Transform heldCardPivot;
        public GameObject cardCopperVisual;
        public GameObject cardIronVisual;
        public GameObject cardDiamondVisual;
        public Transform heldWrenchPivot;
        [SerializeField] private Vector3 cardRestLocalPos = new Vector3(0.36f, -0.30f, 0.52f);
        [SerializeField] private Vector3 cardRestLocalEuler = new Vector3(8f, -20f, 5f);
        [SerializeField] private Vector3 wrenchRestLocalPos = new Vector3(0.42f, -0.40f, 0.56f);
        [SerializeField] private Vector3 wrenchRestLocalEuler = new Vector3(14f, -24f, 8f);

        [Header("3D Drop Prefabs (Spawned on Destruction)")]
        public GameObject dropWoodPrefab;
        public GameObject dropStonePrefab;
        public GameObject dropCoalPrefab;
        public GameObject dropCopperPrefab;
        public GameObject dropIronPrefab;
        public GameObject dropDiamondPrefab;

        [Header("Diegetic Target HUD")]
        public GameObject targetHudRoot;
        public Text targetNameText;
        public Image targetHealthFill;
        public Image crosshairImage;

        [Header("Floating Notification")]
        public Text floatingToastText;
        public RectTransform floatingToastRect;

        [Header("Tuning")]
        [SerializeField] private float mineRange = 5.5f;
        [SerializeField] private float sphereCastRadius = 0.35f;
        [SerializeField] private float coneFallbackRange = 4.5f;
        [SerializeField] private float coneFallbackHalfAngle = 25f;
        [SerializeField] private LayerMask mineableLayers = ~0;
        [SerializeField] private float swingDuration = 0.44f;   // 0.10s windup + 0.14s strike + 0.20s return
        [SerializeField] private float swingCooldown = 0.45f;   // Auto-chain interval when holding F or MINE
        [SerializeField] private Vector3 restLocalPos = new Vector3(0.44f, -0.46f, 0.56f);
        [SerializeField] private Vector3 restLocalEuler = new Vector3(18f, -28f, 8f);

        private readonly RaycastHit[] _sphereHits = new RaycastHit[24];
        private readonly Collider[] _overlapCols = new Collider[32];
        private readonly List<RaycastResult> _uiRaycastResults = new List<RaycastResult>(12);
        private Vector3 _resolvedHitPoint;
        private Vector3 _resolvedHitNormal;

        private AudioSource _audioSource;
        private AudioClip _woodHitClip;
        private AudioClip _stoneHitClip;
        private AudioClip _oreHitClip;
        private AudioClip _breakClip;
        private AudioClip _pickupChimeClip;

        private ParticleSystem _hitParticles;
        private ParticleSystemRenderer _hitParticleRenderer;
        private Material _particleMat;

        public ResourceNode CurrentTarget => _currentTarget;
        public StorageChest CurrentChest => _currentChest;
        public UpgradeStation CurrentStation => _currentStation;
        public ElectricFurnace CurrentFurnace => _currentFurnace;
        public PowerGenerator CurrentGenerator => _currentGenerator;
        public PipeNode CurrentPipe => _currentPipe;
        public OreCrusher CurrentCrusher => _currentCrusher;
        public AutoSawmill CurrentSawmill => _currentSawmill;
        public RoostSingle CurrentRoostSingle => _currentRoostSingle;
        public RoostBreeder CurrentRoostBreeder => _currentRoostBreeder;
        public RoostCollector CurrentRoostCollector => _currentRoostCollector;

        private ResourceNode _currentTarget;
        private StorageChest _currentChest;
        private UpgradeStation _currentStation;
        private ElectricFurnace _currentFurnace;
        private PowerGenerator _currentGenerator;
        private PipeNode _currentPipe;
        private OreCrusher _currentCrusher;
        private AutoSawmill _currentSawmill;
        private RoostSingle _currentRoostSingle;
        private RoostBreeder _currentRoostBreeder;
        private RoostCollector _currentRoostCollector;
        private RaycastHit _currentHit;
        private bool _hasValidHit;

        private float _swingTimer;
        private float _cooldownTimer;
        private float _bobPhase;
        private float _toastTimer;
        private float _fullNotifyCooldown;
        private Vector2 _toastBasePos;

        private void Awake()
        {
            if (characterController == null) characterController = GetComponent<CharacterController>();
            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();

            // Keep PlayerFPS on Ignore Raycast layer (2) so CharacterController never intercepts mining casts
            if (gameObject.layer == 0) gameObject.layer = 2;

            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.55f;

            GenerateProceduralAudioClips();
            CreatePooledCubicParticles();

            if (floatingToastRect != null) _toastBasePos = floatingToastRect.anchoredPosition;
            if (floatingToastText != null) floatingToastText.gameObject.SetActive(false);
            if (targetHudRoot != null) targetHudRoot.SetActive(false);
        }

        private void Start()
        {
            if (inventory != null)
            {
                inventory.OnSelectedSlotChanged += HandleSlotChanged;
                inventory.OnInventoryChanged += RefreshHeldItemVisual;
                HandleSlotChanged(inventory.SelectedSlotIndex);
            }

            if (pickaxeRoot != null)
            {
                pickaxeRoot.localPosition = restLocalPos;
                pickaxeRoot.localRotation = Quaternion.Euler(restLocalEuler);
            }
            if (heldCardPivot != null)
            {
                heldCardPivot.localPosition = cardRestLocalPos;
                heldCardPivot.localRotation = Quaternion.Euler(cardRestLocalEuler);
            }
            if (heldWrenchPivot != null)
            {
                heldWrenchPivot.localPosition = wrenchRestLocalPos;
                heldWrenchPivot.localRotation = Quaternion.Euler(wrenchRestLocalEuler);
            }
        }

        private void OnDestroy()
        {
            if (inventory != null)
            {
                inventory.OnSelectedSlotChanged -= HandleSlotChanged;
                inventory.OnInventoryChanged -= RefreshHeldItemVisual;
            }
        }

        private void HandleSlotChanged(int slotIdx)
        {
            RefreshHeldItemVisual();
        }

        public void RefreshHeldItemVisual()
        {
            ResourceType cardType = ResourceType.Wood;
            bool holdingCard = inventory != null && inventory.IsHoldingUpgradeCard(out cardType);
            bool holdingWrench = !holdingCard && inventory != null && inventory.IsHoldingWrench();
            bool showPickaxe = !holdingCard && !holdingWrench && (inventory == null || inventory.IsPickaxeEquipped);

            if (pickaxeRoot != null)
                pickaxeRoot.gameObject.SetActive(showPickaxe);

            if (heldCardPivot != null)
                heldCardPivot.gameObject.SetActive(holdingCard);

            if (heldWrenchPivot != null)
                heldWrenchPivot.gameObject.SetActive(holdingWrench);

            if (cardCopperVisual != null)
                cardCopperVisual.SetActive(holdingCard && cardType == ResourceType.CardCopper);
            if (cardIronVisual != null)
                cardIronVisual.SetActive(holdingCard && cardType == ResourceType.CardIron);
            if (cardDiamondVisual != null)
                cardDiamondVisual.SetActive(holdingCard && cardType == ResourceType.CardDiamond);
        }

        private void Update()
        {
            if (_cooldownTimer > 0f) _cooldownTimer -= Time.deltaTime;
            if (_fullNotifyCooldown > 0f) _fullNotifyCooldown -= Time.deltaTime;

            bool placing = placementController != null && placementController.IsPlacing;
            if (SkillTreeManager.IsAnyMenuOpen || placing)
            {
                if (targetHudRoot != null && targetHudRoot.activeSelf) targetHudRoot.SetActive(false);
                UpdateToastAnimation();
                return;
            }

            UpdateTargetDetection();
            HandleMineInput();
            UpdatePickaxeMotion();
            UpdateToastAnimation();
        }

        public void UpdateTargetDetection()
        {
            _currentTarget = null;
            ClearInteractiveTargets();
            _hasValidHit = false;

            if (playerCamera != null)
            {
                Vector3 camPos = playerCamera.transform.position;
                Vector3 camFwd = playerCamera.transform.forward;
                Ray ray = new Ray(camPos, camFwd);

                // 0. Check for interactive buildings & pipes within 4.5m first
                int interactHits = Physics.SphereCastNonAlloc(
                    ray, sphereCastRadius, _sphereHits, 4.5f, mineableLayers, QueryTriggerInteraction.Collide);
                float bestInteractDist = float.MaxValue;
                for (int i = 0; i < interactHits; i++)
                {
                    Collider col = _sphereHits[i].collider;
                    if (col == null || col.transform.IsChildOf(transform)) continue;
                    float d = _sphereHits[i].distance;
                    if (d >= bestInteractDist) continue;

                    PipeNode pipe = col.GetComponentInParent<PipeNode>() ?? col.GetComponentInChildren<PipeNode>();
                    if (pipe != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentPipe = pipe;
                        continue;
                    }
                    StorageChest chest = col.GetComponentInParent<StorageChest>() ?? col.GetComponentInChildren<StorageChest>();
                    if (chest != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentChest = chest;
                        continue;
                    }
                    UpgradeStation station = col.GetComponentInParent<UpgradeStation>() ?? col.GetComponentInChildren<UpgradeStation>();
                    if (station != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentStation = station;
                        continue;
                    }
                    ElectricFurnace furnace = col.GetComponentInParent<ElectricFurnace>() ?? col.GetComponentInChildren<ElectricFurnace>();
                    if (furnace != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentFurnace = furnace;
                        continue;
                    }
                    PowerGenerator gen = col.GetComponentInParent<PowerGenerator>() ?? col.GetComponentInChildren<PowerGenerator>();
                    if (gen != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentGenerator = gen;
                        continue;
                    }
                    OreCrusher crusher = col.GetComponentInParent<OreCrusher>() ?? col.GetComponentInChildren<OreCrusher>();
                    if (crusher != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentCrusher = crusher;
                        continue;
                    }
                    AutoSawmill sawmill = col.GetComponentInParent<AutoSawmill>() ?? col.GetComponentInChildren<AutoSawmill>();
                    if (sawmill != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentSawmill = sawmill;
                        continue;
                    }
                    RoostSingle roost = col.GetComponentInParent<RoostSingle>() ?? col.GetComponentInChildren<RoostSingle>();
                    if (roost != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentRoostSingle = roost;
                        continue;
                    }
                    RoostBreeder breeder = col.GetComponentInParent<RoostBreeder>() ?? col.GetComponentInChildren<RoostBreeder>();
                    if (breeder != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentRoostBreeder = breeder;
                        continue;
                    }
                    RoostCollector collector = col.GetComponentInParent<RoostCollector>() ?? col.GetComponentInChildren<RoostCollector>();
                    if (collector != null)
                    {
                        bestInteractDist = d;
                        ClearInteractiveTargets();
                        _currentRoostCollector = collector;
                    }
                }

                // 1. Primary generous SphereCast (radius 0.35m, range 5.5m, QueryTriggerInteraction.Collide)
                if (!HasAnyInteractiveTarget)
                {
                    int hitCount = Physics.SphereCastNonAlloc(
                        ray, sphereCastRadius, _sphereHits, mineRange, mineableLayers, QueryTriggerInteraction.Collide);

                    float bestDist = float.MaxValue;
                    for (int i = 0; i < hitCount; i++)
                    {
                        Collider col = _sphereHits[i].collider;
                        if (col == null || col.transform.IsChildOf(transform)) continue;

                        ResourceNode node = col.GetComponentInParent<ResourceNode>() ?? col.GetComponentInChildren<ResourceNode>();
                        if (node == null || node.IsDepleted) continue;

                        float d = _sphereHits[i].distance;
                        if (d < bestDist)
                        {
                            bestDist = d;
                            _currentTarget = node;
                            _currentHit = _sphereHits[i];
                            _resolvedHitPoint = d > 0.001f ? _sphereHits[i].point : col.ClosestPoint(camPos);
                            _resolvedHitNormal = d > 0.001f ? _sphereHits[i].normal : -camFwd;
                            _hasValidHit = true;
                        }
                    }

                    // 2. Precision center Raycast fallback
                    if (!_hasValidHit)
                    {
                        int rayCount = Physics.RaycastNonAlloc(ray, _sphereHits, mineRange, mineableLayers, QueryTriggerInteraction.Collide);
                        bestDist = float.MaxValue;
                        for (int i = 0; i < rayCount; i++)
                        {
                            Collider col = _sphereHits[i].collider;
                            if (col == null || col.transform.IsChildOf(transform)) continue;

                            ResourceNode node = col.GetComponentInParent<ResourceNode>() ?? col.GetComponentInChildren<ResourceNode>();
                            if (node == null || node.IsDepleted) continue;

                            if (_sphereHits[i].distance < bestDist)
                            {
                                bestDist = _sphereHits[i].distance;
                                _currentTarget = node;
                                _currentHit = _sphereHits[i];
                                _resolvedHitPoint = _sphereHits[i].point;
                                _resolvedHitNormal = _sphereHits[i].normal;
                                _hasValidHit = true;
                            }
                        }
                    }

                    // 3. Automatic Cone Fallback (OverlapSphere within 4.5m surface distance + 25 deg cone)
                    if (!_hasValidHit)
                    {
                        float cosMaxAngle = Mathf.Cos(coneFallbackHalfAngle * Mathf.Deg2Rad);
                        int ovCount = Physics.OverlapSphereNonAlloc(
                            camPos, coneFallbackRange + 2.0f, _overlapCols, mineableLayers, QueryTriggerInteraction.Collide);

                        float bestScore = float.MaxValue;
                        for (int i = 0; i < ovCount; i++)
                        {
                            Collider col = _overlapCols[i];
                            if (col == null || col.transform.IsChildOf(transform)) continue;

                            ResourceNode node = col.GetComponentInParent<ResourceNode>() ?? col.GetComponentInChildren<ResourceNode>();
                            if (node == null || node.IsDepleted) continue;

                            Vector3 closest = col.ClosestPoint(camPos);
                            Vector3 toSurface = closest - camPos;
                            float surfDist = toSurface.magnitude;
                            if (surfDist > coneFallbackRange) continue;

                            Vector3 dirToSurface = surfDist > 0.001f ? (toSurface / surfDist) : camFwd;
                            Vector3 eyeCenter = new Vector3(col.bounds.center.x, Mathf.Clamp(camPos.y, col.bounds.min.y, col.bounds.max.y), col.bounds.center.z);
                            Vector3 toCenter = (eyeCenter - camPos).normalized;

                            float bestDot = Mathf.Max(Vector3.Dot(camFwd, dirToSurface), Vector3.Dot(camFwd, toCenter));
                            if (bestDot >= cosMaxAngle && surfDist < bestScore)
                            {
                                bestScore = surfDist;
                                _currentTarget = node;
                                _resolvedHitPoint = closest;
                                _resolvedHitNormal = -dirToSurface;
                                _hasValidHit = true;
                            }
                        }
                    }
                }
            }

            if (targetHudRoot != null)
            {
                bool show = HasAnyInteractiveTarget || _currentTarget != null;
                if (targetHudRoot.activeSelf != show) targetHudRoot.SetActive(show);
                if (show)
                {
                    if (_currentPipe != null)
                    {
                        bool holdWrench = inventory != null && inventory.IsHoldingWrench();
                        if (targetNameText != null) targetNameText.text = _currentPipe.GetInteractionPrompt(holdWrench);
                        if (targetHealthFill != null) targetHealthFill.fillAmount = 1.0f;
                    }
                    else if (_currentFurnace != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentFurnace.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentFurnace.EnergyStored / Mathf.Max(1f, _currentFurnace.EnergyCapacity);
                    }
                    else if (_currentGenerator != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentGenerator.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentGenerator.EnergyStored / Mathf.Max(1f, _currentGenerator.EnergyCapacity);
                    }
                    else if (_currentCrusher != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentCrusher.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentCrusher.EnergyStored / Mathf.Max(1f, _currentCrusher.EnergyCapacity);
                    }
                    else if (_currentSawmill != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentSawmill.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentSawmill.EnergyStored / Mathf.Max(1f, _currentSawmill.EnergyCapacity);
                    }
                    else if (_currentRoostSingle != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentRoostSingle.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentRoostSingle.HasChicken ? _currentRoostSingle.LayProgressNormalized : 0f;
                    }
                    else if (_currentRoostBreeder != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentRoostBreeder.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentRoostBreeder.EnergyStored / Mathf.Max(1f, _currentRoostBreeder.EnergyCapacity);
                    }
                    else if (_currentRoostCollector != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentRoostCollector.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = _currentRoostCollector.EnergyStored / Mathf.Max(1f, _currentRoostCollector.EnergyCapacity);
                    }
                    else if (_currentStation != null)
                    {
                        if (targetNameText != null) targetNameText.text = _currentStation.GetInteractionPrompt();
                        if (targetHealthFill != null) targetHealthFill.fillAmount = 1.0f;
                    }
                    else if (_currentChest != null)
                    {
                        ResourceType cardType = ResourceType.Wood;
                        bool holdingCard = inventory != null && inventory.IsHoldingUpgradeCard(out cardType);
                        if (targetNameText != null) targetNameText.text = _currentChest.GetInteractionPrompt(holdingCard, cardType);
                        if (targetHealthFill != null) targetHealthFill.fillAmount = 1.0f;
                    }
                    else if (_currentTarget != null)
                    {
                        if (targetNameText != null)
                            targetNameText.text = $"{_currentTarget.displayName}  {_currentTarget.currentHealth}/{_currentTarget.maxHealth}";
                        if (targetHealthFill != null)
                            targetHealthFill.fillAmount = (float)_currentTarget.currentHealth / Mathf.Max(1, _currentTarget.maxHealth);
                    }
                }
            }

            if (crosshairImage != null)
            {
                crosshairImage.color = HasAnyInteractiveTarget
                    ? new Color(0.28f, 0.94f, 1.00f, 1.0f)
                    : (_currentTarget != null
                        ? new Color(1.00f, 0.88f, 0.25f, 1.0f)
                        : new Color(1.00f, 1.00f, 1.00f, 0.85f));
            }
        }

        private bool HasAnyInteractiveTarget =>
            _currentPipe != null || _currentChest != null || _currentStation != null || _currentFurnace != null ||
            _currentGenerator != null || _currentCrusher != null || _currentSawmill != null ||
            _currentRoostSingle != null || _currentRoostBreeder != null || _currentRoostCollector != null;

        private void ClearInteractiveTargets()
        {
            _currentPipe = null;
            _currentChest = null;
            _currentStation = null;
            _currentFurnace = null;
            _currentGenerator = null;
            _currentCrusher = null;
            _currentSawmill = null;
            _currentRoostSingle = null;
            _currentRoostBreeder = null;
            _currentRoostCollector = null;
        }

        private bool IsPointerOverInteractiveUI(Vector2 screenPos)
        {
            if (EventSystem.current == null) return false;

            var ped = new PointerEventData(EventSystem.current) { position = screenPos };
            _uiRaycastResults.Clear();
            EventSystem.current.RaycastAll(ped, _uiRaycastResults);

            for (int i = 0; i < _uiRaycastResults.Count; i++)
            {
                GameObject hitGo = _uiRaycastResults[i].gameObject;
                if (hitGo == null) continue;
                // Ignore transparent TouchLookArea so left-clicking anywhere on the viewport mines!
                if (hitGo.GetComponent<TouchLookArea>() != null) continue;
                // Block left-click mining only over real buttons / joystick / slots
                if (hitGo.GetComponentInParent<Selectable>() != null ||
                    hitGo.GetComponentInParent<TouchButtonHold>() != null ||
                    hitGo.GetComponentInParent<VirtualJoystick>() != null ||
                    hitGo.GetComponentInParent<InventorySlotUI>() != null)
                {
                    return true;
                }
            }
            return false;
        }

        private void HandleMineInput()
        {
            bool wantMine = false;

            // 1. Mobile MINE button (tap or hold -> auto-chains every 0.45s)
            if (mineButton != null && (mineButton.ConsumePressed() || mineButton.IsHeld))
            {
                wantMine = true;
            }

            // 2. Keyboard F key (tap or hold -> auto-chains every 0.45s)
            Keyboard kb = Keyboard.current;
            if (kb != null && (kb.fKey.wasPressedThisFrame || kb.fKey.isPressed))
            {
                wantMine = true;
            }

            // 3. Desktop Left Mouse Click/Hold (allows clicking anywhere on viewport, even over transparent TouchLookArea!)
            Mouse mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.leftButton.isPressed))
            {
                Vector2 mousePos = mouse.position.ReadValue();
                if (!IsPointerOverInteractiveUI(mousePos))
                {
                    wantMine = true;
                }
            }

            if (wantMine && _cooldownTimer <= 0f)
            {
                // Pipe / Machine / Station / Chest interactions take priority over mining!
                if (_currentPipe != null)
                {
                    _cooldownTimer = 0.35f;
                    InteractWithCurrentPipe();
                    return;
                }
                if (_currentFurnace != null)
                {
                    _cooldownTimer = 0.35f;
                    InteractWithCurrentFurnace();
                    return;
                }
                if (_currentGenerator != null)
                {
                    _cooldownTimer = 0.35f;
                    InteractWithCurrentGenerator();
                    return;
                }
                if (_currentCrusher != null)
                {
                    _cooldownTimer = 0.35f;
                    if (machineUIManager == null) machineUIManager = FindAnyObjectByType<MachineUIManager>();
                    if (machineUIManager != null) machineUIManager.OpenCrusher(_currentCrusher);
                    return;
                }
                if (_currentSawmill != null)
                {
                    _cooldownTimer = 0.35f;
                    if (machineUIManager == null) machineUIManager = FindAnyObjectByType<MachineUIManager>();
                    if (machineUIManager != null) machineUIManager.OpenSawmill(_currentSawmill);
                    return;
                }
                if (_currentRoostSingle != null)
                {
                    _cooldownTimer = 0.35f;
                    if (machineUIManager == null) machineUIManager = FindAnyObjectByType<MachineUIManager>();
                    if (machineUIManager != null) machineUIManager.OpenRoostSingle(_currentRoostSingle);
                    return;
                }
                if (_currentRoostBreeder != null)
                {
                    _cooldownTimer = 0.35f;
                    if (machineUIManager == null) machineUIManager = FindAnyObjectByType<MachineUIManager>();
                    if (machineUIManager != null) machineUIManager.OpenRoostBreeder(_currentRoostBreeder);
                    return;
                }
                if (_currentRoostCollector != null)
                {
                    _cooldownTimer = 0.35f;
                    if (machineUIManager == null) machineUIManager = FindAnyObjectByType<MachineUIManager>();
                    if (machineUIManager != null) machineUIManager.OpenRoostCollector(_currentRoostCollector);
                    return;
                }
                if (_currentStation != null)
                {
                    _cooldownTimer = 0.35f;
                    InteractWithCurrentStation();
                    return;
                }
                if (_currentChest != null)
                {
                    _cooldownTimer = 0.35f;
                    InteractWithCurrentChest();
                    return;
                }

                // If holding a Pipe in hotbar -> launch Pipe Ghost Placement directly!
                if (inventory != null && inventory.IsHoldingPipe(out PipeKind heldPipeKind))
                {
                    _cooldownTimer = 0.35f;
                    if (placementController != null)
                        placementController.BeginPlacement(BuildMenuManager.GetPipeBuildableKind(heldPipeKind));
                    return;
                }

                // If holding Wrench and not aiming at a Pipe -> brief hint
                if (inventory != null && inventory.IsHoldingWrench())
                {
                    _cooldownTimer = 0.35f;
                    ShowExternalToast("Visez un Tuyau pour changer Extraction / Insertion !", new Color(1.0f, 0.82f, 0.32f));
                    return;
                }

                // If holding an upgrade card and not aiming at a chest, don't swing pickaxe
                if (inventory != null && inventory.IsHoldingUpgradeCard(out _))
                {
                    _cooldownTimer = 0.35f;
                    ShowExternalToast("Visez un coffre pour appliquer la carte !", new Color(1.0f, 0.82f, 0.32f));
                    return;
                }

                if (inventory != null && !inventory.IsPickaxeEquipped)
                {
                    inventory.SelectSlot(0);
                }
                TriggerSwing();
            }
        }

        public bool InteractWithCurrentPipe()
        {
            if (_currentPipe == null) return false;
            if (inventory == null || !inventory.IsHoldingWrench())
            {
                ShowExternalToast("Équipez la Clé à molette pour régler le tuyau !", new Color(1.0f, 0.78f, 0.28f));
                return false;
            }
            _currentPipe.CycleModeWithWrench(out string msg);
            PlayHitAudio(ResourceType.Iron, false);
            ShowExternalToast(msg, new Color(0.45f, 0.96f, 1.0f));
            return true;
        }

        public bool InteractWithCurrentFurnace()
        {
            if (_currentFurnace == null) return false;
            if (machineUIManager == null) machineUIManager = FindAnyObjectByType<MachineUIManager>();
            if (machineUIManager != null)
            {
                machineUIManager.OpenFurnace(_currentFurnace);
                return true;
            }
            return false;
        }

        public bool InteractWithCurrentGenerator()
        {
            if (_currentGenerator == null) return false;
            if (_currentGenerator.generatorKind == GeneratorKind.Coal)
            {
                if (machineUIManager == null) machineUIManager = FindAnyObjectByType<MachineUIManager>();
                if (machineUIManager != null)
                {
                    machineUIManager.OpenCoalGenerator(_currentGenerator);
                    return true;
                }
            }
            else
            {
                ShowExternalToast(_currentGenerator.GetInteractionPrompt(), new Color(0.45f, 0.96f, 1.0f));
            }
            return true;
        }

        public bool InteractWithCurrentStation()
        {
            if (_currentStation == null) return false;
            if (upgradeStationUIManager == null)
                upgradeStationUIManager = FindAnyObjectByType<UpgradeStationUIManager>();
            if (upgradeStationUIManager != null)
            {
                upgradeStationUIManager.OpenStation();
                return true;
            }
            return false;
        }

        public bool InteractWithCurrentChest()
        {
            if (_currentChest == null) return false;

            if (inventory != null && inventory.IsHoldingUpgradeCard(out ResourceType heldCard))
            {
                bool upgraded = _currentChest.TryUpgradeWithCard(heldCard, out string msg);
                if (upgraded)
                {
                    inventory.ConsumeOneFromSelectedSlot();
                    ShowExternalToast(msg, new Color(1.0f, 0.90f, 0.28f));
                }
                else
                {
                    ShowExternalToast(msg, new Color(1.0f, 0.38f, 0.30f));
                }
                return upgraded;
            }

            if (chestUIManager != null)
            {
                chestUIManager.OpenChest(_currentChest);
                return true;
            }
            return false;
        }

        public void ShowExternalToast(string message, Color color)
        {
            ShowToast(message, color);
        }

        public void TriggerSwing()
        {
            _swingTimer = swingDuration;
            _cooldownTimer = swingCooldown;

            if (_hasValidHit && _currentTarget != null)
            {
                Vector3 strikeDir = playerCamera != null ? playerCamera.transform.forward : transform.forward;
                Vector3 hitPos = _resolvedHitPoint;
                Vector3 hitNorm = _resolvedHitNormal.sqrMagnitude > 0.001f ? _resolvedHitNormal : -strikeDir;
                EmitHitParticles(hitPos, hitNorm, _currentTarget.hitParticleColor);
                PlayHitAudio(_currentTarget.resourceType, false);

                bool broken = _currentTarget.TakeDamage(1, strikeDir);
                if (broken)
                {
                    PlayHitAudio(_currentTarget.resourceType, true);
                    GameObject preferredDrop = _currentTarget.dropPrefab;
                    _currentTarget.DestroyAndSpawnDrops(strikeDir, (pos, type, cnt) => SpawnDropsAt(pos, type, cnt, preferredDrop));
                }
            }
        }

        /// <summary>
        /// Spawns 2-3 parabolic 3D ResourceDrops arcing outward around the broken resource.
        /// </summary>
        public void SpawnDropsAt(Vector3 origin, ResourceType type, int count, GameObject overridePrefab = null)
        {
            GameObject prefab = overridePrefab != null ? overridePrefab : GetDropPrefab(type);
            if (prefab == null) return;

            Terrain terrain = Terrain.activeTerrain;
            float baseAngle = Random.Range(0f, Mathf.PI * 2f);

            for (int i = 0; i < count; i++)
            {
                float angle = baseAngle + i * (Mathf.PI * 2f / Mathf.Max(1, count)) + Random.Range(-0.45f, 0.45f);
                float dist = Random.Range(1.1f, 2.2f);
                Vector3 landingXZ = new Vector3(
                    origin.x + Mathf.Cos(angle) * dist,
                    origin.y,
                    origin.z + Mathf.Sin(angle) * dist
                );

                GameObject dropGo = Instantiate(prefab, origin, Quaternion.identity);
                var drop = dropGo.GetComponent<ResourceDrop>();
                if (drop != null)
                {
                    drop.resourceType = type;
                    drop.Launch(origin, landingXZ, terrain, this, inventory);
                }
            }
        }

        private GameObject GetDropPrefab(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Wood:    return dropWoodPrefab;
                case ResourceType.Stone:   return dropStonePrefab;
                case ResourceType.Coal:    return dropCoalPrefab;
                case ResourceType.Copper:  return dropCopperPrefab;
                case ResourceType.Iron:    return dropIronPrefab;
                case ResourceType.Diamond: return dropDiamondPrefab;
                default:                   return dropStonePrefab;
            }
        }

        public void OnDropPickedUp(ResourceType type, int amount)
        {
            if (_audioSource != null && _pickupChimeClip != null)
            {
                _audioSource.pitch = Random.Range(0.96f, 1.10f);
                _audioSource.PlayOneShot(_pickupChimeClip, 0.72f);
            }
            string matName = ResourceNode.GetMaterialDisplayName(type);
            ShowToast($"+{amount} {matName}", new Color(0.95f, 1.00f, 0.42f, 1f));
        }

        public void NotifyInventoryFull()
        {
            if (_fullNotifyCooldown > 0f) return;
            _fullNotifyCooldown = 2.0f;
            ShowToast("Inventaire plein !", new Color(1.00f, 0.36f, 0.28f, 1f));
        }

        private void UpdatePickaxeMotion()
        {
            bool pickActive = pickaxeRoot != null && pickaxeRoot.gameObject.activeSelf;
            bool cardActive = heldCardPivot != null && heldCardPivot.gameObject.activeSelf;
            bool wrenchActive = heldWrenchPivot != null && heldWrenchPivot.gameObject.activeSelf;
            if (!pickActive && !cardActive && !wrenchActive) return;

            // 1. Idle breathing & smooth walk bobbing / sway
            float horizSpeed = 0f;
            if (characterController != null && characterController.isGrounded)
            {
                Vector3 v = characterController.velocity;
                horizSpeed = new Vector2(v.x, v.z).magnitude;
            }

            Vector3 bobOffset = Vector3.zero;
            Vector3 swayEuler = Vector3.zero;
            if (horizSpeed > 0.4f)
            {
                _bobPhase += Time.deltaTime * Mathf.Clamp(horizSpeed * 1.45f, 6.5f, 12.5f);
                float cos = Mathf.Cos(_bobPhase);
                float sin = Mathf.Sin(_bobPhase);
                bobOffset.x = cos * 0.016f;
                bobOffset.y = Mathf.Abs(sin) * 0.020f;
                swayEuler.z = -cos * 2.2f;
                swayEuler.x = Mathf.Abs(sin) * 1.8f;
            }
            else
            {
                _bobPhase += Time.deltaTime * 1.7f;
                float breath = Mathf.Sin(_bobPhase);
                bobOffset.y = breath * 0.005f;
                bobOffset.x = Mathf.Cos(_bobPhase * 0.5f) * 0.0025f;
                swayEuler.x = breath * 0.6f;
            }

            // 2. Crisp 3-phase FPS pickaxe swing around rest rotation:
            //    Phase 1 (0.10s): Fast back-arming windup (X=-22, Z=-10)
            //    Phase 2 (0.14s): Sharp forward/inward strike (X=+58, Y=-42, Z=+25)
            //    Phase 3 (0.20s): Smooth elastic return to rest (0, 0, 0)
            Vector3 swingPos = Vector3.zero;
            Vector3 swingEuler = Vector3.zero;
            if (_swingTimer > 0f)
            {
                _swingTimer = Mathf.Max(0f, _swingTimer - Time.deltaTime);
                float elapsed = swingDuration - _swingTimer;

                const float tWindup = 0.10f;
                const float tStrike = 0.14f;
                const float tReturn = 0.20f;

                Vector3 windupRot = new Vector3(-22f, 0f, -10f);
                Vector3 strikeRot = new Vector3(58f, -42f, 25f);
                Vector3 windupPos = new Vector3(0.02f, 0.03f, -0.04f);
                Vector3 strikePos = new Vector3(-0.08f, -0.04f, 0.10f);

                if (elapsed < tWindup)
                {
                    float a = Mathf.Clamp01(elapsed / tWindup);
                    float ease = Mathf.Sin(a * Mathf.PI * 0.5f);
                    swingEuler = Vector3.Lerp(Vector3.zero, windupRot, ease);
                    swingPos = Vector3.Lerp(Vector3.zero, windupPos, ease);
                }
                else if (elapsed < tWindup + tStrike)
                {
                    float a = Mathf.Clamp01((elapsed - tWindup) / tStrike);
                    // Fast accelerating snap into impact
                    float snap = a * a * (3f - 2f * a);
                    swingEuler = Vector3.Lerp(windupRot, strikeRot, snap);
                    swingPos = Vector3.Lerp(windupPos, strikePos, snap);
                }
                else
                {
                    float a = Mathf.Clamp01((elapsed - tWindup - tStrike) / tReturn);
                    // Smooth elastic ease-out back to rest pose
                    float inv = 1f - a;
                    float elastic = 1f - (inv * inv * inv) + Mathf.Sin(a * Mathf.PI) * 0.06f * inv;
                    swingEuler = Vector3.LerpUnclamped(strikeRot, Vector3.zero, elastic);
                    swingPos = Vector3.LerpUnclamped(strikePos, Vector3.zero, elastic);
                }
            }

            if (pickaxeRoot != null && pickaxeRoot.gameObject.activeSelf)
            {
                pickaxeRoot.localPosition = restLocalPos + bobOffset + swingPos;
                pickaxeRoot.localRotation = Quaternion.Euler(restLocalEuler + swayEuler + swingEuler);
            }

            if (heldCardPivot != null && heldCardPivot.gameObject.activeSelf)
            {
                heldCardPivot.localPosition = cardRestLocalPos + bobOffset * 0.7f;
                heldCardPivot.localRotation = Quaternion.Euler(cardRestLocalEuler + swayEuler * 0.8f);
            }

            if (heldWrenchPivot != null && heldWrenchPivot.gameObject.activeSelf)
            {
                heldWrenchPivot.localPosition = wrenchRestLocalPos + bobOffset * 0.85f;
                heldWrenchPivot.localRotation = Quaternion.Euler(wrenchRestLocalEuler + swayEuler);
            }
        }

        private void ShowToast(string message, Color color)
        {
            if (floatingToastText == null) return;
            floatingToastText.text = message;
            floatingToastText.color = color;
            floatingToastText.gameObject.SetActive(true);
            _toastTimer = 1.25f;
            if (floatingToastRect != null) floatingToastRect.anchoredPosition = _toastBasePos;
        }

        private void UpdateToastAnimation()
        {
            if (_toastTimer <= 0f || floatingToastText == null) return;
            _toastTimer -= Time.deltaTime;
            float u = 1f - Mathf.Clamp01(_toastTimer / 1.25f);
            if (floatingToastRect != null)
                floatingToastRect.anchoredPosition = _toastBasePos + new Vector2(0f, u * 75f);

            Color c = floatingToastText.color;
            c.a = u < 0.7f ? 1f : Mathf.Lerp(1f, 0f, (u - 0.7f) / 0.3f);
            floatingToastText.color = c;

            if (_toastTimer <= 0f) floatingToastText.gameObject.SetActive(false);
        }

        private void CreatePooledCubicParticles()
        {
            var go = new GameObject("MiningHitParticles");
            _hitParticles = go.AddComponent<ParticleSystem>();
            _hitParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = _hitParticles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.4f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.48f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            main.gravityModifier = 1.8f;
            main.maxParticles = 40;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, 3.14f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, 3.14f);

            var emission = _hitParticles.emission;
            emission.enabled = false;
            var shape = _hitParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.14f;

            var sizeOverLife = _hitParticles.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));

            _hitParticleRenderer = go.GetComponent<ParticleSystemRenderer>();
            _hitParticleRenderer.renderMode = ParticleSystemRenderMode.Mesh;
            var tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _hitParticleRenderer.mesh = tempCube.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tempCube);

            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            _particleMat = new Material(sh) { enableInstancing = true };
            _hitParticleRenderer.sharedMaterial = _particleMat;
            _hitParticleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _hitParticleRenderer.receiveShadows = false;
        }

        private void EmitHitParticles(Vector3 pos, Vector3 normal, Color col)
        {
            if (_hitParticles == null) return;
            _hitParticles.transform.position = pos + normal * 0.05f;
            _hitParticles.transform.rotation = Quaternion.LookRotation(normal.sqrMagnitude > 0.01f ? normal : Vector3.up);
            if (_particleMat != null) _particleMat.color = col;
            var main = _hitParticles.main;
            main.startColor = col;
            _hitParticles.Emit(11);
        }

        private void GenerateProceduralAudioClips()
        {
            const int sr = 22050;
            _woodHitClip = MakeSynthClip("WoodHit", sr, 0.11f, (t, n) =>
            {
                float env = Mathf.Exp(-t * 34f);
                float tone = Mathf.Sin(2f * Mathf.PI * (190f - t * 650f) * t) * 0.7f
                           + Mathf.Sin(2f * Mathf.PI * 360f * t) * 0.25f;
                return (tone + n * 0.22f * Mathf.Exp(-t * 60f)) * env * 0.75f;
            });

            _stoneHitClip = MakeSynthClip("StoneHit", sr, 0.11f, (t, n) =>
            {
                float env = Mathf.Exp(-t * 38f);
                float ping = Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.45f
                           + Mathf.Sin(2f * Mathf.PI * 910f * t) * 0.28f;
                return (ping + n * 0.45f * Mathf.Exp(-t * 50f)) * env * 0.7f;
            });

            _oreHitClip = MakeSynthClip("OreHit", sr, 0.16f, (t, n) =>
            {
                float env = Mathf.Exp(-t * 22f);
                float chime = Mathf.Sin(2f * Mathf.PI * 1080f * t) * 0.45f
                            + Mathf.Sin(2f * Mathf.PI * 1620f * t) * 0.35f;
                return (chime + n * 0.30f * Mathf.Exp(-t * 65f)) * env * 0.65f;
            });

            _breakClip = MakeSynthClip("BreakPop", sr, 0.18f, (t, n) =>
            {
                float env = Mathf.Exp(-t * 16f);
                float pop = Mathf.Sin(2f * Mathf.PI * (420f + t * 1300f) * t) * 0.45f
                          + Mathf.Sin(2f * Mathf.PI * 840f * t) * 0.30f;
                return (pop + n * 0.25f * Mathf.Exp(-t * 45f)) * env * 0.75f;
            });

            // Crystalline pickup bell arpeggio (C6 -> E6 -> G6)
            _pickupChimeClip = MakeSynthClip("PickupChime", sr, 0.20f, (t, n) =>
            {
                float f1 = t < 0.065f ? 1046.5f : (t < 0.13f ? 1318.5f : 1568.0f);
                float env = Mathf.Exp(-t * 15f);
                float bell = Mathf.Sin(2f * Mathf.PI * f1 * t) * 0.62f
                           + Mathf.Sin(2f * Mathf.PI * (f1 * 2f) * t) * 0.24f;
                return bell * env * 0.78f;
            });
        }

        private static AudioClip MakeSynthClip(string clipName, int sampleRate, float duration, System.Func<float, float, float> eval)
        {
            int len = Mathf.Max(64, Mathf.RoundToInt(sampleRate * duration));
            float[] data = new float[len];
            var rng = new System.Random(clipName.GetHashCode());
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sampleRate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                data[i] = Mathf.Clamp(eval(t, noise), -0.95f, 0.95f);
            }
            var clip = AudioClip.Create(clipName, len, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void PlayHitAudio(ResourceType type, bool isBreak)
        {
            if (_audioSource == null) return;
            _audioSource.pitch = Random.Range(0.92f, 1.08f);
            if (isBreak)
            {
                _audioSource.PlayOneShot(_breakClip, 0.9f);
                return;
            }
            AudioClip clip = type == ResourceType.Wood ? _woodHitClip
                           : type == ResourceType.Stone ? _stoneHitClip
                           : _oreHitClip;
            _audioSource.PlayOneShot(clip, 0.85f);
        }
    }
}
