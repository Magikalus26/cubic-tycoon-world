using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// High-visibility mobile-friendly (60 FPS iPhone 16e) visual cooking indicator for CoalFurnace & ElectricFurnace:
    /// 1. Pulsing HDR emissive front firebox hearth + iron grate bars + warm local PointLight (active ONLY while cooking)
    /// 2. Lightweight World-Space Billboard badge floating above the furnace (distance-culled at 15m, hidden when idle & empty):
    ///    - Animated Flame / Lightning icon + smooth fill progress bar during smelting
    ///    - Vivid green "PRÊT xN" badge whenever cooked items await collection in output
    /// </summary>
    public class FurnaceVisualIndicator : MonoBehaviour
    {
        private const float MAX_BILLBOARD_DIST = 15.0f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private CoalFurnace _coalFurnace;
        private ElectricFurnace _electricFurnace;
        private bool _isElectric;

        private Renderer _hearthGlowRenderer;
        private Light _hearthLight;
        private MaterialPropertyBlock _mpb;

        private GameObject _billboardRoot;
        private Image _badgeBg;
        private Outline _badgeOutline;
        private Image _iconImage;
        private Image _progressFill;
        private Text _statusText;
        private Text _readyPillText;
        private GameObject _readyPillGo;

        private float _pulseTime;
        private bool _built;

        private static Material _sharedHearthMat;
        private static Material _sharedGrateMat;

        public static FurnaceVisualIndicator EnsureOn(GameObject go)
        {
            if (go == null) return null;
            var existing = go.GetComponent<FurnaceVisualIndicator>();
            if (existing != null) return existing;
            return go.AddComponent<FurnaceVisualIndicator>();
        }

        private void Awake()
        {
            _coalFurnace = GetComponent<CoalFurnace>();
            _electricFurnace = GetComponent<ElectricFurnace>();
            _isElectric = _electricFurnace != null && _coalFurnace == null;
            _mpb = new MaterialPropertyBlock();
            BuildVisuals();
        }

        private void BuildVisuals()
        {
            if (_built) return;
            _built = true;

            if (_sharedHearthMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                _sharedHearthMat = new Material(sh);
                _sharedHearthMat.color = new Color(0.18f, 0.14f, 0.12f, 1f);
            }
            if (_sharedGrateMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                _sharedGrateMat = new Material(sh);
                _sharedGrateMat.color = new Color(0.12f, 0.13f, 0.16f, 1f);
            }

            // 1. Front Hearth Glowing Chamber + Iron Grate Bars (visible clearly on +Z front face!)
            float frontZ = _isElectric ? 0.715f : 0.665f;
            float hearthY = _isElectric ? 0.74f : 0.56f;
            Vector3 hearthScale = _isElectric ? new Vector3(0.66f, 0.50f, 0.05f) : new Vector3(0.62f, 0.44f, 0.05f);

            var hearthRoot = new GameObject("FurnaceHearthFX");
            hearthRoot.transform.SetParent(transform, false);
            hearthRoot.transform.localPosition = new Vector3(0f, hearthY, frontZ);

            var glowCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            glowCube.name = "HearthGlowCore";
            glowCube.transform.SetParent(hearthRoot.transform, false);
            glowCube.transform.localScale = hearthScale;
            var gc = glowCube.GetComponent<Collider>();
            if (gc != null) Destroy(gc);
            _hearthGlowRenderer = glowCube.GetComponent<Renderer>();
            _hearthGlowRenderer.sharedMaterial = _sharedHearthMat;
            _hearthGlowRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _hearthGlowRenderer.receiveShadows = false;

            // 3 crisp iron firebox grate bars in front of the glowing core
            for (int i = -1; i <= 1; i++)
            {
                var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.name = $"GrateBar_{i + 1}";
                bar.transform.SetParent(hearthRoot.transform, false);
                bar.transform.localPosition = new Vector3(i * 0.16f, 0f, 0.028f);
                bar.transform.localScale = new Vector3(0.036f, hearthScale.y * 0.96f, 0.025f);
                var bc = bar.GetComponent<Collider>();
                if (bc != null) Destroy(bc);
                var br = bar.GetComponent<Renderer>();
                br.sharedMaterial = _sharedGrateMat;
                br.shadowCastingMode = ShadowCastingMode.Off;
                br.receiveShadows = false;
            }

            // 2. Warm Local PointLight right in front of the firebox (Shadows=None for 60 FPS mobile!)
            var lightGo = new GameObject("HearthWarmLight");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = new Vector3(0f, hearthY + 0.12f, frontZ + 0.36f);
            _hearthLight = lightGo.AddComponent<Light>();
            _hearthLight.type = LightType.Point;
            _hearthLight.color = _isElectric ? new Color(1.0f, 0.68f, 0.28f) : new Color(1.0f, 0.52f, 0.14f);
            _hearthLight.range = 4.8f;
            _hearthLight.intensity = 0f;
            _hearthLight.shadows = LightShadows.None;
            _hearthLight.enabled = false;

            // 3. Lightweight World-Space Floating Billboard Badge (<= 15m, auto-hidden when idle & empty!)
            BuildBillboardUI(_isElectric ? 2.04f : 1.92f);
            ApplyHearthState(working: false, pulse: 0f);
        }

        private void BuildBillboardUI(float heightY)
        {
            _billboardRoot = new GameObject("FurnaceBillboardHUD", typeof(RectTransform), typeof(Canvas));
            _billboardRoot.transform.SetParent(transform, false);
            _billboardRoot.transform.localPosition = new Vector3(0f, heightY, 0f);
            _billboardRoot.transform.localScale = Vector3.one * 0.0056f;

            var canvas = _billboardRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 12;

            var rootRt = _billboardRoot.GetComponent<RectTransform>();
            rootRt.sizeDelta = new Vector2(220f, 72f);

            var cardGo = new GameObject("BadgeCard", typeof(RectTransform), typeof(Image), typeof(Outline));
            cardGo.transform.SetParent(_billboardRoot.transform, false);
            var cardRt = cardGo.GetComponent<RectTransform>();
            cardRt.anchorMin = Vector2.zero;
            cardRt.anchorMax = Vector2.one;
            cardRt.offsetMin = Vector2.zero;
            cardRt.offsetMax = Vector2.zero;

            _badgeBg = cardGo.GetComponent<Image>();
            _badgeBg.color = new Color(0.06f, 0.10f, 0.18f, 0.90f);
            _badgeBg.raycastTarget = false;

            _badgeOutline = cardGo.GetComponent<Outline>();
            _badgeOutline.effectColor = new Color(1.0f, 0.62f, 0.16f, 0.95f);
            _badgeOutline.effectDistance = new Vector2(3f, -3f);

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var hudCtrl = MachineHUDController.FindOrGet();

            // Left animated Flame / Energy icon
            var icoGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            icoGo.transform.SetParent(cardGo.transform, false);
            var icoRt = icoGo.GetComponent<RectTransform>();
            icoRt.anchorMin = new Vector2(0f, 0.5f);
            icoRt.anchorMax = new Vector2(0f, 0.5f);
            icoRt.pivot = new Vector2(0f, 0.5f);
            icoRt.anchoredPosition = new Vector2(10f, 0f);
            icoRt.sizeDelta = new Vector2(44f, 44f);
            _iconImage = icoGo.GetComponent<Image>();
            _iconImage.preserveAspect = true;
            _iconImage.raycastTarget = false;
            if (hudCtrl != null)
                _iconImage.sprite = _isElectric ? hudCtrl.energyBarFill : hudCtrl.flameFill;
            _iconImage.color = _isElectric ? new Color(0.28f, 0.92f, 1.0f) : new Color(1.0f, 0.68f, 0.16f);

            // Top status label ("CUISSON 65%" or "PRÊT ×4")
            var stGo = new GameObject("StatusText", typeof(RectTransform), typeof(Text), typeof(Outline));
            stGo.transform.SetParent(cardGo.transform, false);
            var stRt = stGo.GetComponent<RectTransform>();
            stRt.anchorMin = new Vector2(0f, 0.5f);
            stRt.anchorMax = new Vector2(1f, 1f);
            stRt.offsetMin = new Vector2(60f, 2f);
            stRt.offsetMax = new Vector2(-10f, -6f);
            _statusText = stGo.GetComponent<Text>();
            _statusText.font = font;
            _statusText.fontSize = 20;
            _statusText.fontStyle = FontStyle.Bold;
            _statusText.alignment = TextAnchor.MiddleLeft;
            _statusText.color = Color.white;
            _statusText.raycastTarget = false;
            var stOut = stGo.GetComponent<Outline>();
            stOut.effectColor = Color.black;
            stOut.effectDistance = new Vector2(1.5f, -1.5f);

            // Bottom progress bar background + fill
            var barBgGo = new GameObject("BarBg", typeof(RectTransform), typeof(Image));
            barBgGo.transform.SetParent(cardGo.transform, false);
            var barBgRt = barBgGo.GetComponent<RectTransform>();
            barBgRt.anchorMin = new Vector2(0f, 0f);
            barBgRt.anchorMax = new Vector2(1f, 0f);
            barBgRt.pivot = new Vector2(0.5f, 0f);
            barBgRt.offsetMin = new Vector2(60f, 12f);
            barBgRt.offsetMax = new Vector2(-12f, 30f);
            barBgGo.GetComponent<Image>().color = new Color(0.14f, 0.18f, 0.26f, 0.96f);

            var fillGo = new GameObject("BarFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(barBgGo.transform, false);
            var fillRt = fillGo.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = new Vector2(2f, 2f);
            fillRt.offsetMax = new Vector2(-2f, -2f);
            _progressFill = fillGo.GetComponent<Image>();
            _progressFill.type = Image.Type.Filled;
            _progressFill.fillMethod = Image.FillMethod.Horizontal;
            _progressFill.fillOrigin = 0;
            _progressFill.fillAmount = 0f;
            _progressFill.color = _isElectric ? new Color(0.22f, 0.88f, 1.0f) : new Color(1.0f, 0.56f, 0.12f);
            _progressFill.raycastTarget = false;

            // Optional top-right green READY pill when cooking AND output already has ingots waiting!
            _readyPillGo = new GameObject("ReadyPill", typeof(RectTransform), typeof(Image));
            _readyPillGo.transform.SetParent(cardGo.transform, false);
            var rpRt = _readyPillGo.GetComponent<RectTransform>();
            rpRt.anchorMin = new Vector2(1f, 1f);
            rpRt.anchorMax = new Vector2(1f, 1f);
            rpRt.pivot = new Vector2(1f, 0f);
            rpRt.anchoredPosition = new Vector2(-4f, 4f);
            rpRt.sizeDelta = new Vector2(98f, 28f);
            _readyPillGo.GetComponent<Image>().color = new Color(0.14f, 0.78f, 0.34f, 0.96f);

            var rpTxtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            rpTxtGo.transform.SetParent(_readyPillGo.transform, false);
            var rptRt = rpTxtGo.GetComponent<RectTransform>();
            rptRt.anchorMin = Vector2.zero;
            rptRt.anchorMax = Vector2.one;
            rptRt.offsetMin = Vector2.zero;
            rptRt.offsetMax = Vector2.zero;
            _readyPillText = rpTxtGo.GetComponent<Text>();
            _readyPillText.font = font;
            _readyPillText.fontSize = 16;
            _readyPillText.fontStyle = FontStyle.Bold;
            _readyPillText.alignment = TextAnchor.MiddleCenter;
            _readyPillText.color = Color.white;
            _readyPillText.raycastTarget = false;
            _readyPillGo.SetActive(false);

            _billboardRoot.SetActive(false);
        }

        private void Update()
        {
            EvaluateState(out bool isWorking, out float progress, out int outputCount);

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (isWorking || outputCount > 0)
                _pulseTime += dt * 7.5f;

            float pulse = 0.5f + 0.5f * Mathf.Sin(_pulseTime);
            ApplyHearthState(isWorking, pulse);

            // Distance-culled floating billboard (<= 15m, hidden when idle & empty for 60 FPS iPhone 16e!)
            if (_billboardRoot == null) return;
            Camera cam = Camera.main;
            bool inRange = cam != null && (cam.transform.position - transform.position).sqrMagnitude <= MAX_BILLBOARD_DIST * MAX_BILLBOARD_DIST;
            bool shouldShow = inRange && (isWorking || outputCount > 0);

            if (_billboardRoot.activeSelf != shouldShow)
                _billboardRoot.SetActive(shouldShow);

            if (!shouldShow) return;

            // Crisp camera-aligned billboard
            _billboardRoot.transform.rotation = Quaternion.LookRotation(cam.transform.forward, Vector3.up);

            if (isWorking)
            {
                int pct = Mathf.Clamp(Mathf.RoundToInt(progress * 100f), 0, 100);
                if (_statusText != null)
                {
                    _statusText.text = $"CUISSON {pct}%";
                    _statusText.color = Color.white;
                }
                if (_progressFill != null)
                {
                    _progressFill.fillAmount = Mathf.Clamp01(progress);
                    _progressFill.color = _isElectric
                        ? Color.Lerp(new Color(0.18f, 0.84f, 1.0f), new Color(1.0f, 0.64f, 0.18f), pulse * 0.45f)
                        : Color.Lerp(new Color(1.0f, 0.48f, 0.10f), new Color(1.0f, 0.84f, 0.22f), pulse);
                }
                if (_badgeOutline != null)
                    _badgeOutline.effectColor = _isElectric ? new Color(0.24f, 0.90f, 1.0f, 0.95f) : new Color(1.0f, 0.58f, 0.14f, 0.95f);
                if (_iconImage != null)
                {
                    float s = 0.92f + pulse * 0.18f;
                    _iconImage.transform.localScale = new Vector3(s, s, 1f);
                    _iconImage.color = _isElectric ? new Color(0.32f, 0.94f, 1.0f) : Color.Lerp(new Color(1.0f, 0.52f, 0.10f), new Color(1.0f, 0.92f, 0.30f), pulse);
                }
                if (_readyPillGo != null)
                {
                    bool hasReady = outputCount > 0;
                    _readyPillGo.SetActive(hasReady);
                    if (hasReady && _readyPillText != null) _readyPillText.text = $"PRÊT ×{outputCount}";
                }
            }
            else if (outputCount > 0)
            {
                // Idle with cooked ingots waiting -> vivid green PRÊT state!
                if (_statusText != null)
                {
                    _statusText.text = $"PRÊT  ×{outputCount}";
                    _statusText.color = new Color(0.45f, 1.0f, 0.58f);
                }
                if (_progressFill != null)
                {
                    _progressFill.fillAmount = 1f;
                    _progressFill.color = new Color(0.20f, 0.88f, 0.42f);
                }
                if (_badgeOutline != null)
                    _badgeOutline.effectColor = new Color(0.26f, 0.96f, 0.48f, 0.75f + pulse * 0.25f);
                if (_iconImage != null)
                {
                    _iconImage.transform.localScale = Vector3.one;
                    _iconImage.color = new Color(0.34f, 1.0f, 0.52f);
                }
                if (_readyPillGo != null) _readyPillGo.SetActive(false);
            }
        }

        private void EvaluateState(out bool isWorking, out float progress, out int outputCount)
        {
            if (_coalFurnace != null)
            {
                isWorking = _coalFurnace.IsWorking;
                progress = _coalFurnace.SmeltProgressNormalized;
                outputCount = _coalFurnace.OutputCount;
                return;
            }
            if (_electricFurnace != null)
            {
                isWorking = _electricFurnace.HasInput &&
                            _electricFurnace.EnergyStored >= ElectricFurnace.FE_PER_TICK &&
                            _electricFurnace.OutputCount < ElectricFurnace.MAX_SLOT_STACK;
                progress = _electricFurnace.SmeltProgressNormalized;
                outputCount = _electricFurnace.OutputCount;
                return;
            }
            isWorking = false;
            progress = 0f;
            outputCount = 0;
        }

        private void ApplyHearthState(bool working, float pulse)
        {
            if (_hearthGlowRenderer != null)
            {
                Color col;
                if (working)
                {
                    col = _isElectric
                        ? Color.Lerp(new Color(0.24f, 0.86f, 1.0f), new Color(1.0f, 0.62f, 0.16f), 0.35f + pulse * 0.40f)
                        : Color.Lerp(new Color(1.0f, 0.40f, 0.06f), new Color(1.0f, 0.86f, 0.22f), pulse);
                    // Boost HDR brightness cleanly for vivid bloom/glow
                    Color hdr = col * (1.55f + pulse * 0.65f);
                    hdr.a = 1f;
                    _hearthGlowRenderer.GetPropertyBlock(_mpb);
                    _mpb.SetColor(BaseColorId, hdr);
                    _mpb.SetColor(ColorId, hdr);
                    _mpb.SetColor(EmissionColorId, hdr);
                    _hearthGlowRenderer.SetPropertyBlock(_mpb);
                }
                else
                {
                    Color dark = new Color(0.14f, 0.12f, 0.12f, 1f);
                    _hearthGlowRenderer.GetPropertyBlock(_mpb);
                    _mpb.SetColor(BaseColorId, dark);
                    _mpb.SetColor(ColorId, dark);
                    _mpb.SetColor(EmissionColorId, Color.black);
                    _hearthGlowRenderer.SetPropertyBlock(_mpb);
                }
            }

            if (_hearthLight != null)
            {
                _hearthLight.enabled = working;
                if (working)
                    _hearthLight.intensity = 1.85f + pulse * 0.95f;
            }
        }
    }
}
