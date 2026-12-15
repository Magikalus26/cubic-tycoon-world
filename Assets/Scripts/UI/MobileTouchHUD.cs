using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Unified iPhone 16e Mobile Touch HUD controller:
    /// - Manages the Nano Banana stylized Virtual Joystick (Base + Knob) and action buttons
    ///   (Mine, Jump, Run, Contextual Interact)
    /// - Provides smooth tactile press feedback (scale 0.90) & luminous sprint glow pulse
    /// - Allows cleanly showing/hiding touch controls from the Settings menu on PC without
    ///   affecting the hotbar or top HUD buttons
    /// - Respects iOS Safe Area (Dynamic Island + Home Indicator) via SafeAreaFitter
    /// </summary>
    public class MobileTouchHUD : MonoBehaviour
    {
        [Header("Touch Control Roots (Hidden when Touch Toggle = OFF on PC)")]
        public GameObject[] touchControlObjects;

        [Header("Stylized Touch Sprites")]
        public Image joystickBaseImage;
        public Image joystickKnobImage;
        public TouchButtonHold mineHoldButton;
        public TouchButtonHold jumpHoldButton;
        public TouchButtonHold runHoldButton;
        public Button interactButton;

        [Header("Run Button Active Glow")]
        public Image runButtonImage;
        public Outline runActiveOutline;

        private float _runPulsePhase;
        private Vector3 _interactBaseScale = Vector3.one;
        private bool _interactPressed;

        private void Awake()
        {
            if (interactButton != null)
            {
                _interactBaseScale = interactButton.transform.localScale;
                var punch = interactButton.GetComponent<TactileButtonPunch>();
                if (punch == null) interactButton.gameObject.AddComponent<TactileButtonPunch>();
            }
        }

        public void SetTouchControlsVisible(bool visible)
        {
            if (touchControlObjects == null) return;
            for (int i = 0; i < touchControlObjects.Length; i++)
            {
                if (touchControlObjects[i] != null)
                    touchControlObjects[i].SetActive(visible);
            }
        }

        private void Update()
        {
            // Luminous golden-lime sprint glow when RUN is actively held
            if (runHoldButton != null && runButtonImage != null)
            {
                if (runHoldButton.IsHeld)
                {
                    _runPulsePhase += Time.unscaledDeltaTime * 9f;
                    float glow = 0.85f + Mathf.Sin(_runPulsePhase) * 0.15f;
                    runButtonImage.color = new Color(1f, 1f, glow, 1f);
                    if (runActiveOutline != null)
                    {
                        runActiveOutline.enabled = true;
                        runActiveOutline.effectColor = new Color(1.0f, 0.96f, 0.35f, 0.95f);
                    }
                }
                else
                {
                    runButtonImage.color = Color.white;
                    if (runActiveOutline != null) runActiveOutline.enabled = false;
                }
            }
        }
    }

    /// <summary>
    /// Lightweight zero-allocation tactile scale punch (0.90x on pointer down) for standard Unity Buttons.
    /// </summary>
    public class TactileButtonPunch : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField] private float pressedScale = 0.90f;
        private Vector3 _restScale = Vector3.one;
        private bool _captured;

        private void EnsureBase()
        {
            if (!_captured)
            {
                _restScale = transform.localScale;
                _captured = true;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            EnsureBase();
            transform.localScale = _restScale * pressedScale;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_captured) transform.localScale = _restScale;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (_captured) transform.localScale = _restScale;
        }

        private void OnDisable()
        {
            if (_captured) transform.localScale = _restScale;
        }
    }
}
