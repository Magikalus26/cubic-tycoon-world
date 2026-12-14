using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// First-person pickaxe controller, 4.5m resource raycast detector, diegetic target HP HUD,
    /// cubic hit particles, procedural WebGL-friendly impact audio, and inventory harvesting loop.
    /// </summary>
    public class PlayerMining : MonoBehaviour
    {
        [Header("Core References")]
        public Camera playerCamera;
        public CharacterController characterController;
        public InventorySystem inventory;
        public Transform pickaxeRoot;
        public TouchButtonHold mineButton;

        [Header("Diegetic Target HUD")]
        public GameObject targetHudRoot;
        public Text targetNameText;
        public Image targetHealthFill;
        public Image crosshairImage;

        [Header("Floating Notification")]
        public Text floatingToastText;
        public RectTransform floatingToastRect;

        [Header("Tuning")]
        [SerializeField] private float mineRange = 4.5f;
        [SerializeField] private float swingDuration = 0.25f;
        [SerializeField] private float swingCooldown = 0.28f;
        [SerializeField] private Vector3 restLocalPos = new Vector3(0.50f, -0.48f, 0.64f);
        [SerializeField] private Vector3 restLocalEuler = new Vector3(12f, -16f, 10f);

        private AudioSource _audioSource;
        private AudioClip _woodHitClip;
        private AudioClip _stoneHitClip;
        private AudioClip _oreHitClip;
        private AudioClip _breakClip;

        private ParticleSystem _hitParticles;
        private ParticleSystemRenderer _hitParticleRenderer;
        private Material _particleMat;

        private ResourceNode _currentTarget;
        private RaycastHit _currentHit;
        private bool _hasValidHit;

        private float _swingTimer;
        private float _cooldownTimer;
        private float _bobPhase;
        private float _toastTimer;
        private Vector2 _toastBasePos;

        private void Awake()
        {
            if (characterController == null) characterController = GetComponent<CharacterController>();
            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();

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
                HandleSlotChanged(inventory.SelectedSlotIndex);
            }

            if (pickaxeRoot != null)
            {
                pickaxeRoot.localPosition = restLocalPos;
                pickaxeRoot.localRotation = Quaternion.Euler(restLocalEuler);
            }
        }

        private void OnDestroy()
        {
            if (inventory != null) inventory.OnSelectedSlotChanged -= HandleSlotChanged;
        }

        private void HandleSlotChanged(int slotIdx)
        {
            if (pickaxeRoot != null)
            {
                pickaxeRoot.gameObject.SetActive(slotIdx == 0);
            }
        }

        private void Update()
        {
            if (_cooldownTimer > 0f) _cooldownTimer -= Time.deltaTime;

            UpdateTargetDetection();
            HandleMineInput();
            UpdatePickaxeMotion();
            UpdateToastAnimation();
        }

        private void UpdateTargetDetection()
        {
            _currentTarget = null;
            _hasValidHit = false;

            if (playerCamera != null)
            {
                Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
                if (Physics.Raycast(ray, out RaycastHit hit, mineRange, ~0, QueryTriggerInteraction.Ignore))
                {
                    var node = hit.collider.GetComponentInParent<ResourceNode>();
                    if (node != null && !node.IsDepleted)
                    {
                        _currentTarget = node;
                        _currentHit = hit;
                        _hasValidHit = true;
                    }
                }
            }

            if (targetHudRoot != null)
            {
                bool show = _currentTarget != null;
                if (targetHudRoot.activeSelf != show) targetHudRoot.SetActive(show);
                if (show)
                {
                    if (targetNameText != null)
                    {
                        targetNameText.text = $"{_currentTarget.displayName}  {_currentTarget.currentHealth}/{_currentTarget.maxHealth}";
                    }
                    if (targetHealthFill != null)
                    {
                        targetHealthFill.fillAmount = (float)_currentTarget.currentHealth / Mathf.Max(1, _currentTarget.maxHealth);
                    }
                }
            }

            if (crosshairImage != null)
            {
                crosshairImage.color = _currentTarget != null
                    ? new Color(1.00f, 0.88f, 0.25f, 1.0f)
                    : new Color(1.00f, 1.00f, 1.00f, 0.85f);
            }
        }

        private void HandleMineInput()
        {
            bool wantMine = false;

            // 1. Mobile MINE button (tap or hold for rhythmic mining)
            if (mineButton != null && (mineButton.ConsumePressed() || mineButton.IsHeld))
            {
                wantMine = true;
            }

            // 2. Desktop Left Mouse Click (ignoring clicks over UI!)
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                if (!overUI) wantMine = true;
            }

            if (wantMine && _cooldownTimer <= 0f)
            {
                if (inventory != null && !inventory.IsPickaxeEquipped)
                {
                    inventory.SelectSlot(0);
                }
                TriggerSwing();
            }
        }

        private void TriggerSwing()
        {
            _swingTimer = swingDuration;
            _cooldownTimer = swingCooldown;

            if (_hasValidHit && _currentTarget != null)
            {
                EmitHitParticles(_currentHit.point, _currentHit.normal, _currentTarget.hitParticleColor);
                PlayHitAudio(_currentTarget.resourceType, false);

                bool broken = _currentTarget.TakeDamage(1);
                if (broken)
                {
                    if (inventory != null)
                    {
                        bool added = inventory.TryAddResource(_currentTarget.resourceType, _currentTarget.yieldPerHarvest);
                        if (added)
                        {
                            _currentTarget.BreakAndScheduleRespawn();
                            PlayHitAudio(_currentTarget.resourceType, true);
                            string matName = ResourceNode.GetMaterialDisplayName(_currentTarget.resourceType);
                            ShowToast($"+{_currentTarget.yieldPerHarvest} {matName}", new Color(0.95f, 1.00f, 0.42f, 1f));
                        }
                        else
                        {
                            _currentTarget.RestoreLastHitPoint();
                            ShowToast("Inventaire plein !", new Color(1.00f, 0.36f, 0.28f, 1f));
                        }
                    }
                    else
                    {
                        _currentTarget.BreakAndScheduleRespawn();
                    }
                }
            }
        }

        private void UpdatePickaxeMotion()
        {
            if (pickaxeRoot == null || !pickaxeRoot.gameObject.activeSelf) return;

            // Gentle walk bobbing
            float horizSpeed = 0f;
            if (characterController != null && characterController.isGrounded)
            {
                Vector3 v = characterController.velocity;
                horizSpeed = new Vector2(v.x, v.z).magnitude;
            }

            Vector3 bobOffset = Vector3.zero;
            if (horizSpeed > 0.4f)
            {
                _bobPhase += Time.deltaTime * Mathf.Clamp(horizSpeed * 1.45f, 6f, 13f);
                bobOffset.x = Mathf.Cos(_bobPhase) * 0.018f;
                bobOffset.y = Mathf.Abs(Mathf.Sin(_bobPhase)) * 0.024f;
            }
            else
            {
                _bobPhase += Time.deltaTime * 1.6f;
                bobOffset.y = Mathf.Sin(_bobPhase) * 0.005f;
            }

            // Crisp swing curve (windup -> fast strike -> smooth spring return)
            Vector3 swingPos = Vector3.zero;
            Vector3 swingEuler = Vector3.zero;
            if (_swingTimer > 0f)
            {
                _swingTimer -= Time.deltaTime;
                float u = 1f - Mathf.Clamp01(_swingTimer / swingDuration);
                float strike;
                if (u < 0.22f)
                {
                    float a = u / 0.22f;
                    strike = -0.25f * Mathf.Sin(a * Mathf.PI * 0.5f); // quick wind-up
                }
                else if (u < 0.52f)
                {
                    float a = (u - 0.22f) / 0.30f;
                    strike = Mathf.Lerp(-0.25f, 1.0f, a * a); // snappy downward strike
                }
                else
                {
                    float a = (u - 0.52f) / 0.48f;
                    strike = Mathf.Lerp(1.0f, 0f, Mathf.SmoothStep(0f, 1f, a)); // return
                }

                swingPos = new Vector3(-0.08f * strike, -0.06f * strike, 0.14f * strike);
                swingEuler = new Vector3(68f * strike, -22f * strike, -14f * strike);
            }

            pickaxeRoot.localPosition = restLocalPos + bobOffset + swingPos;
            pickaxeRoot.localRotation = Quaternion.Euler(restLocalEuler + swingEuler);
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
            {
                floatingToastRect.anchoredPosition = _toastBasePos + new Vector2(0f, u * 75f);
            }
            Color c = floatingToastText.color;
            c.a = u < 0.7f ? 1f : Mathf.Lerp(1f, 0f, (u - 0.7f) / 0.3f);
            floatingToastText.color = c;

            if (_toastTimer <= 0f)
            {
                floatingToastText.gameObject.SetActive(false);
            }
        }

        // =====================================================================
        // POOLED CUBIC HIT PARTICLES (ZERO SHADOWS, ULTRA-LIGHT FOR iPHONE 16e)
        // =====================================================================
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
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.6f);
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
            _hitParticles.Emit(10);
        }

        // =====================================================================
        // PROCEDURAL SYNTHESIZED IMPACT AUDIO (ZERO EXTERNAL FILES, WEBGL SAFE)
        // =====================================================================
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
                float pop = Mathf.Sin(2f * Mathf.PI * (440f + t * 1400f) * t) * 0.45f
                          + Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.30f;
                return (pop + n * 0.25f * Mathf.Exp(-t * 45f)) * env * 0.75f;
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
