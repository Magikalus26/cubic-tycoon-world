using UnityEngine;
using UnityEngine.EventSystems;

namespace CubicTycoon
{
    /// <summary>
    /// Mobile & WebGL bootstrap for iPhone 16e (Safari iOS / Apple A18):
    /// locks 60 FPS, disables VSync override, and caps dynamic render resolution
    /// so Retina displays never saturate the GPU.
    /// </summary>
    public class MobileBootstrap : MonoBehaviour
    {
        [SerializeField] private int targetFrameRate = 60;
        [SerializeField] private bool preventScreenSleep = true;
        [SerializeField] private float mobileBufferScale = 0.85f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitializeMobileDefaults()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
        }

        private void Awake()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = targetFrameRate;

            if (preventScreenSleep)
            {
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
            }

            // Cap GPU fillrate on high-DPI Retina mobile screens (iPhone 16e OLED)
            if (Application.isMobilePlatform || Screen.dpi > 260f)
            {
                float scale = Mathf.Clamp(mobileBufferScale, 0.65f, 1.0f);
                ScalableBufferManager.ResizeBuffers(scale, scale);
            }

            // Retina-friendly drag threshold so finger taps on buttons & hotbar slots never cancel
            EventSystem es = EventSystem.current != null ? EventSystem.current : FindAnyObjectByType<EventSystem>();
            if (es != null)
            {
                int threshold = Screen.dpi > 120f ? Mathf.Clamp(Mathf.RoundToInt(Screen.dpi * 0.08f), 20, 42) : 20;
                if (es.pixelDragThreshold < threshold) es.pixelDragThreshold = threshold;
            }
        }
    }
}
