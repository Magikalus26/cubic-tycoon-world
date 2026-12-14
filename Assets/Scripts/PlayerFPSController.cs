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
        }

        private void Start()
        {
            if (lockCursorOnPlayDesktop && !Application.isMobilePlatform)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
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
            if (sprintButton != null) sprintButton.Release();
        }

        private void Update()
        {
            if (SkillTreeManager.IsAnyMenuOpen)
            {
                // Keep all touch controls cleanly reset while any modal UI is open
                ResetAllTouchInputs();
                return;
            }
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
            if (sprintButton != null && sprintButton.IsHeld)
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
                _coyoteTimer -= Time.deltaTime;
            }

            if (jumpPressed && _coyoteTimer > 0f)
            {
                _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                _coyoteTimer = 0f;
            }

            _verticalVelocity += gravity * Time.deltaTime;

            float speed = sprintPressed ? sprintSpeed : walkSpeed;
            Vector3 horizontalMove = (transform.right * moveInput.x + transform.forward * moveInput.y) * speed;
            Vector3 velocity = horizontalMove + Vector3.up * _verticalVelocity;

            _controller.Move(velocity * Time.deltaTime);
        }
    }
}
