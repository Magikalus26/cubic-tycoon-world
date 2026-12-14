using UnityEngine;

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
        }
    }
}
