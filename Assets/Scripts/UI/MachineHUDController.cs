using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    public enum MachineHUDCategory
    {
        Thermal = 0,     // CoalFurnace, ElectricFurnace, Gen_Coal
        Mechanical = 1,  // Crusher, WoodCutter, StoneCutter, AutoSawmill
        Bio = 2,         // RoostSingle, RoostBreeder, RoostCollector
        Quantum = 3      // AE2 Controller/DriveBay/Terminal/Buses, UpgradeStation, future Nuclear
    }

    /// <summary>
    /// Unified Nano Banana 3 Thematic Machine HUD Theme & Widget Factory for ALL existing and future machines:
    /// - 4 thematic 9-Slice frames (Thermal, Mechanical, Bio, Quantum)
    /// - Animated Image.Type.Filled gauges: Progress Arrow (Horizontal), Combustion Flame (Vertical),
    ///   FE Energy Bar (Vertical), Fluid Tank Bar (Vertical), Breeding Heart (Vertical)
    /// - Active/Idle Status LED gem + clear French status readout (En cours, Manque d'énergie, Entrée vide, Sortie pleine)
    /// </summary>
    public class MachineHUDController : MonoBehaviour
    {
        public static MachineHUDController Instance { get; private set; }

        [Header("4 Thematic 9-Slice Machine Window Frames")]
        public Sprite thermalFrame;
        public Sprite mechanicalFrame;
        public Sprite bioFrame;
        public Sprite quantumFrame;

        [Header("Progress & Gauge Sprites (Image.Type.Filled)")]
        public Sprite arrowEmpty;
        public Sprite arrowFill;
        public Sprite flameEmpty;
        public Sprite flameFill;
        public Sprite energyBarEmpty;
        public Sprite energyBarFill;
        public Sprite fluidBarEmpty;
        public Sprite fluidBarFill;
        public Sprite heartEmpty;
        public Sprite heartProgress;

        [Header("Status LEDs")]
        public Sprite statusLedActive;
        public Sprite statusLedIdle;

        [Header("Slot, Tabs & Action Button Sprites (9-Slice)")]
        public Sprite slotNormalSprite;
        public Sprite tabUpgradeNormal;
        public Sprite tabUpgradeSelected;
        public Sprite btnActionNormal;
        public Sprite btnActionPressed;
        public Sprite cardNormalSprite;
        public Sprite cardSelectedSprite;

        private static readonly Color ActiveTextColor = new Color(0.42f, 1.00f, 0.56f);
        private static readonly Color IdleTextColor   = new Color(1.00f, 0.78f, 0.36f);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public static MachineHUDController FindOrGet()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<MachineHUDController>(FindObjectsInactive.Include);
            return Instance;
        }

        public Sprite GetFrameForCategory(MachineHUDCategory category)
        {
            switch (category)
            {
                case MachineHUDCategory.Thermal:    return thermalFrame;
                case MachineHUDCategory.Mechanical: return mechanicalFrame;
                case MachineHUDCategory.Bio:        return bioFrame;
                case MachineHUDCategory.Quantum:    return quantumFrame;
                default:                            return mechanicalFrame;
            }
        }

        public void ApplyFrameToImage(Image img, MachineHUDCategory category, float ppuMult = 1.55f)
        {
            if (img == null) return;
            Sprite sp = GetFrameForCategory(category);
            if (sp == null) return;
            img.sprite = sp;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = ppuMult;
            img.color = Color.white;
        }

        public void ApplyActionButton(Button btn, bool primaryReady = true, float ppuMult = 2.2f)
        {
            if (btn == null || btnActionNormal == null) return;
            var img = btn.GetComponent<Image>();
            if (img != null)
            {
                img.sprite = btnActionNormal;
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = ppuMult;
                img.color = primaryReady ? Color.white : new Color(0.50f, 0.54f, 0.62f, 0.88f);
            }
            if (btnActionPressed != null)
            {
                btn.transition = Selectable.Transition.SpriteSwap;
                var ss = btn.spriteState;
                ss.pressedSprite = btnActionPressed;
                ss.highlightedSprite = btnActionNormal;
                btn.spriteState = ss;
            }
            if (btn.GetComponent<TactileButtonPunch>() == null)
                btn.gameObject.AddComponent<TactileButtonPunch>();
        }

        public void UpdateStatusBadge(Image ledImg, Text statusTxt, bool isWorking, string statusLabel)
        {
            if (ledImg != null)
            {
                Sprite sp = isWorking ? statusLedActive : statusLedIdle;
                if (sp != null)
                {
                    ledImg.sprite = sp;
                    ledImg.preserveAspect = true;
                    ledImg.color = Color.white;
                }
                else
                {
                    ledImg.color = isWorking ? ActiveTextColor : IdleTextColor;
                }
            }
            if (statusTxt != null)
            {
                statusTxt.text = statusLabel;
                statusTxt.color = isWorking ? ActiveTextColor : IdleTextColor;
            }
        }

        public Image CreateFilledOverlay(Transform parent, string name, Sprite bgSprite, Sprite fillSprite,
            Image.FillMethod method, int fillOrigin, Vector2 size, out Image fillImg)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            root.transform.SetParent(parent, false);
            var rt = root.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            var le = root.GetComponent<LayoutElement>();
            le.minWidth = size.x; le.preferredWidth = size.x;
            le.minHeight = size.y; le.preferredHeight = size.y;

            var bgImg = root.GetComponent<Image>();
            bgImg.sprite = bgSprite;
            bgImg.preserveAspect = true;
            bgImg.color = Color.white;
            bgImg.raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(root.transform, false);
            var frt = fillGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;

            fillImg = fillGo.GetComponent<Image>();
            fillImg.sprite = fillSprite;
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = method;
            fillImg.fillOrigin = fillOrigin;
            fillImg.fillAmount = 0f;
            fillImg.preserveAspect = true;
            fillImg.color = Color.white;
            fillImg.raycastTarget = false;

            return bgImg;
        }

        public void CreateArrowGauge(Transform parent, Vector2 size, out Image fillImg)
        {
            CreateFilledOverlay(parent, "HUD_ArrowGauge", arrowEmpty, arrowFill,
                Image.FillMethod.Horizontal, (int)Image.OriginHorizontal.Left, size, out fillImg);
        }

        public void CreateFlameGauge(Transform parent, Vector2 size, out Image fillImg)
        {
            CreateFilledOverlay(parent, "HUD_FlameGauge", flameEmpty, flameFill,
                Image.FillMethod.Vertical, (int)Image.OriginVertical.Bottom, size, out fillImg);
        }

        public void CreateEnergyGauge(Transform parent, Vector2 size, out Image fillImg)
        {
            CreateFilledOverlay(parent, "HUD_EnergyGauge", energyBarEmpty, energyBarFill,
                Image.FillMethod.Vertical, (int)Image.OriginVertical.Bottom, size, out fillImg);
        }

        public void CreateFluidGauge(Transform parent, Vector2 size, out Image fillImg)
        {
            CreateFilledOverlay(parent, "HUD_FluidGauge", fluidBarEmpty, fluidBarFill,
                Image.FillMethod.Vertical, (int)Image.OriginVertical.Bottom, size, out fillImg);
        }

        public void CreateHeartGauge(Transform parent, Vector2 size, out Image fillImg)
        {
            CreateFilledOverlay(parent, "HUD_HeartGauge", heartEmpty, heartProgress,
                Image.FillMethod.Vertical, (int)Image.OriginVertical.Bottom, size, out fillImg);
        }
    }
}
