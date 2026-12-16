using UnityEngine;
using UnityEngine.InputSystem;

namespace CubicTycoon
{
    /// <summary>
    /// Hybrid FPS controller built on CharacterController for iPhone 16e (iOS / WebGL)
    /// and Unity Editor / Desktop:
    /// - Movement: Left Virtual Joystick OR ZQSD / WASD
    /// - Camera Look: Right-side Invisible Floating Touch Joystick + Keyboard Arrow Keys + Right-Mouse Drag
    /// - Actions: Jump (Space / JUMP button) + Sprint (Shift / RUN button / full joystick push)
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerFPSController : MonoBehaviour
    {
        [Header("Camera")]
        public Transform cameraPivot;
        [SerializeField] private float cameraHeight = 1.70f;
        [SerializeField] private float fieldOfView = 80f;
        [SerializeField] private float maxPitch = 82f;

        [Header("Movement Tuning")]
        [SerializeField] private float walkSpeed = 6.5f;
        [SerializeField] private float sprintSpeed = 10.5f;
        [SerializeField] private float jumpHeight = 1.65f;
        [SerializeField] private float gravity = -24.0f;
        [SerializeField] private float groundStickForce = -3.0f;
        [SerializeField] private float coyoteTime = 0.12f;

        [Header("Look Sensitivity")]
        [SerializeField] private float mouseSensitivity = 0.16f;
        [SerializeField] private float arrowLookSpeed = 105f;
        [SerializeField] private bool lockCursorOnPlayDesktop = false;

        [Header("Mobile Touch Controls (iPhone 16e)")]
        public VirtualJoystick virtualJoystick;
        public TouchLookArea touchLookArea;
        public TouchButtonHold jumpButton;
        public TouchButtonHold sprintButton;

        private CharacterController _controller;
        private Camera _playerCamera;
        private float _verticalVelocity;
        private float _pitch;
        private float _coyoteTimer;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (cameraPivot != null)
            {
                cameraPivot.localPosition = new Vector3(0f, cameraHeight, 0f);
                _playerCamera = cameraPivot.GetComponentInChildren<Camera>();
                if (_playerCamera != null)
                {
                    _playerCamera.fieldOfView = fieldOfView;
                }
            }

            // Guarantee TerrainCollider is active, synced, and solid on Layer 0 BEFORE first physics frame!
            EnsureTerrainColliderReady();
        }

        private void Start()
        {
            if (lockCursorOnPlayDesktop && !Application.isMobilePlatform)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            // Safe initial spawn snap (always above terrain surface; never buried underneath heightfield)
            SnapAboveGroundIfNeeded(forceLift: true);
        }

        /// <summary>
        /// Ensures active Terrain has a valid, enabled TerrainCollider on Default layer synchronized
        /// with TerrainData before gravity or raycasts run.
        /// </summary>
        public static void EnsureTerrainColliderReady()
        {
            Terrain t = Terrain.activeTerrain != null ? Terrain.activeTerrain : FindAnyObjectByType<Terrain>();
            if (t == null || t.terrainData == null) return;

            if (t.gameObject.layer == 2) t.gameObject.layer = 0; // Never IgnoreRaycast

            TerrainCollider tc = t.GetComponent<TerrainCollider>();
            if (tc == null) tc = t.gameObject.AddComponent<TerrainCollider>();
            if (tc.terrainData != t.terrainData)
            {
                tc.terrainData = null;
                tc.terrainData = t.terrainData;
            }
            tc.enabled = true;
            Physics.SyncTransforms();
        }

        /// <summary>
        /// Samples exact terrain / ground surface height at (x, z) using TerrainCollider Raycast + Terrain.SampleHeight.
        /// Ignores trees, resources, and player collider so we always land cleanly on solid ground.
        /// </summary>
        public static float SampleTerrainSurfaceY(float x, float z, out bool withinTerrain)
        {
            Terrain t = Terrain.activeTerrain != null ? Terrain.activeTerrain : FindAnyObjectByType<Terrain>();
            withinTerrain = false;

            if (t != null && t.terrainData != null)
            {
                Vector3 tPos = t.transform.position;
                Vector3 tSize = t.terrainData.size;
                if (x >= tPos.x + 1f && x <= tPos.x + tSize.x - 1f &&
                    z >= tPos.z + 1f && z <= tPos.z + tSize.z - 1f)
                {
                    withinTerrain = true;
                    float sampledY = tPos.y + t.SampleHeight(new Vector3(x, 0f, z));

                    // Also check direct raycast against TerrainCollider / ground MeshColliders
                    TerrainCollider tc = t.GetComponent<TerrainCollider>();
                    if (tc != null && tc.enabled &&
                        tc.Raycast(new Ray(new Vector3(x, tPos.y + tSize.y + 100f, z), Vector3.down), out RaycastHit hit, tSize.y + 250f))
                    {
                        return Mathf.Max(sampledY, hit.point.y);
                    }
                    return sampledY;
                }
            }

            // Fallback Physics.Raycast against any non-player ground MeshCollider
            if (Physics.Raycast(new Vector3(x, 250f, z), Vector3.down, out RaycastHit genericHit, 450f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (genericHit.collider != null && genericHit.collider.GetComponentInParent<PlayerFPSController>() == null)
                {
                    withinTerrain = true;
                    return genericHit.point.y;
                }
            }

            return 13.5f;
        }

        /// <summary>
        /// Safely teleports the player by temporarily disabling CharacterController, guaranteeing Y is safely
        /// above terrain surface, resetting vertical velocity, and syncing Physics transforms.
        /// </summary>
        public void TeleportSafely(Vector3 targetPos, float? yaw = null)
        {
            if (_controller == null) _controller = GetComponent<CharacterController>();

            float groundY = SampleTerrainSurfaceY(targetPos.x, targetPos.z, out bool validGround);
            if (!validGround)
            {
                // Out of world bounds -> rescue safely to central factory plain
                targetPos.x = 236f;
                targetPos.z = 248f;
                groundY = SampleTerrainSurfaceY(targetPos.x, targetPos.z, out _);
            }

            float safeY = (float.IsNaN(targetPos.y) || float.IsInfinity(targetPos.y) || targetPos.y < groundY + 0.35f)
                ? groundY + 1.5f
                : targetPos.y;

            if (_controller != null) _controller.enabled = false;
            transform.position = new Vector3(targetPos.x, safeY, targetPos.z);
            if (yaw.HasValue)
            {
                transform.rotation = Quaternion.Euler(0f, yaw.Value, 0f);
            }
            _verticalVelocity = 0f;
            _coyoteTimer = coyoteTime;
            Physics.SyncTransforms();
            if (_controller != null) _controller.enabled = true;
        }

        private void SnapAboveGroundIfNeeded(bool forceLift)
        {
            Vector3 p = transform.position;
            float groundY = SampleTerrainSurfaceY(p.x, p.z, out bool validGround);

            if (!validGround)
            {
                if (p.y < -10f || forceLift)
                {
                    TeleportSafely(new Vector3(236f, groundY + 1.5f, 248f));
                }
                return;
            }

            // Hard anti-fall & anti-subsurface rescue: NEVER let player fall below ground or into void!
            if (p.y < -20f || p.y < groundY - 0.55f || (forceLift && p.y < groundY + 0.35f))
            {
                TeleportSafely(new Vector3(p.x, groundY + 1.5f, p.z));
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ResetAllTouchInputs();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus) ResetAllTouchInputs();
        }

        private void ResetAllTouchInputs()
        {
            if (touchLookArea != null) touchLookArea.ResetState();
            if (virtualJoystick != null) virtualJoystick.ResetJoystick();
            if (jumpButton != null) jumpButton.Release();
            if (sprintButton != null) sprintButton.ResetToggle();
        }

        private bool _wasMenuOpen;

        private void Update()
        {
            bool menuOpen = MainMenuController.IsBlockingGameplay ||
                            SkillTreeManager.IsAnyMenuOpen ||
                            (BuildMenuManager.Instance != null && BuildMenuManager.Instance.IsBuildMenuOpen);
            if (menuOpen)
            {
                // Reset gameplay touch state once when entering a menu without interfering with UI touches every frame
                if (!_wasMenuOpen)
                {
                    ResetAllTouchInputs();
                    _wasMenuOpen = true;
                }
                return;
            }
            _wasMenuOpen = false;
            HandleLook();
            HandleMovement();
        }

        private void HandleLook()
        {
            Vector2 lookDelta = Vector2.zero;

            // 1. Mobile Invisible Floating Camera Joystick (right side of screen)
            if (touchLookArea != null)
            {
                lookDelta += touchLookArea.ConsumeLookDelta();
            }

            // 2. Desktop Keyboard Arrow Keys (smooth yaw & pitch)
            float yawInput = 0f;
            float pitchInput = 0f;

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.rightArrowKey.isPressed) yawInput += 1f;
                if (kb.leftArrowKey.isPressed) yawInput -= 1f;
                if (kb.upArrowKey.isPressed) pitchInput += 1f;
                if (kb.downArrowKey.isPressed) pitchInput -= 1f;
            }

            if (Mathf.Abs(yawInput) > 0.01f || Mathf.Abs(pitchInput) > 0.01f)
            {
                float dtSpeed = arrowLookSpeed * Mathf.Min(Time.deltaTime, 0.05f);
                lookDelta.x += Mathf.Clamp(yawInput, -1f, 1f) * dtSpeed;
                lookDelta.y += Mathf.Clamp(pitchInput, -1f, 1f) * dtSpeed;
            }

            // 3. Desktop / Unity Editor Mouse Look (locked cursor OR right-mouse drag, spike-clamped)
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed || Cursor.lockState == CursorLockMode.Locked)
                {
                    Vector2 rawMouseDelta = Vector2.ClampMagnitude(mouse.delta.ReadValue(), 80f);
                    lookDelta += rawMouseDelta * mouseSensitivity;
                }

                if (kb != null && kb.escapeKey.wasPressedThisFrame)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
            }

            if (lookDelta.sqrMagnitude > 0.00001f)
            {
                transform.Rotate(Vector3.up, lookDelta.x, Space.World);
                _pitch = Mathf.Clamp(_pitch - lookDelta.y, -maxPitch, maxPitch);
                if (cameraPivot != null)
                {
                    cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
                }
            }
        }

        private void HandleMovement()
        {
            Vector2 moveInput = Vector2.zero;
            bool sprintPressed = false;
            bool jumpPressed = false;

            // 1. Virtual Joystick + Mobile Jump/Sprint
            if (virtualJoystick != null)
            {
                moveInput += virtualJoystick.InputVector;
                if (virtualJoystick.IsSprinting) sprintPressed = true;
            }
            if (jumpButton != null && jumpButton.ConsumePressed())
            {
                jumpPressed = true;
            }
            if (sprintButton != null && sprintButton.IsActive)
            {
                sprintPressed = true;
            }

            // 2. Keyboard Movement: ZQSD / WASD (physical keys in InputSystem; arrows reserved for camera)
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                float h = 0f;
                float v = 0f;
                if (kb.dKey.isPressed) h += 1f;
                if (kb.aKey.isPressed) h -= 1f;
                if (kb.wKey.isPressed) v += 1f;
                if (kb.sKey.isPressed) v -= 1f;

                Vector2 kbVec = new Vector2(h, v);
                if (kbVec.sqrMagnitude > 0.01f)
                {
                    moveInput += kbVec.normalized;
                }

                if (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)
                {
                    sprintPressed = true;
                }

                if (kb.spaceKey.wasPressedThisFrame)
                {
                    jumpPressed = true;
                }
            }

            if (moveInput.sqrMagnitude > 1f)
            {
                moveInput.Normalize();
            }

            // Clamp deltaTime so WebGL / Safari mobile startup spikes can NEVER tunnel through TerrainCollider!
            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            // Grounding + Coyote Time
            if (_controller.isGrounded)
            {
                _coyoteTimer = coyoteTime;
                if (_verticalVelocity < 0f)
                {
                    _verticalVelocity = groundStickForce;
                }
            }
            else
            {
                _coyoteTimer -= dt;
            }

            if (jumpPressed && _coyoteTimer > 0f)
            {
                _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                _coyoteTimer = 0f;
            }

            _verticalVelocity = Mathf.Max(_verticalVelocity + gravity * dt, -35f);

            float speed = sprintPressed ? sprintSpeed : walkSpeed;
            Vector3 horizontalMove = (transform.right * moveInput.x + transform.forward * moveInput.y) * speed;
            Vector3 velocity = horizontalMove + Vector3.up * _verticalVelocity;

            _controller.Move(velocity * dt);

            // Continuous anti-fall & subsurface rescue (guaranteed zero fall-through!)
            SnapAboveGroundIfNeeded(forceLift: false);
        }
    }
}
