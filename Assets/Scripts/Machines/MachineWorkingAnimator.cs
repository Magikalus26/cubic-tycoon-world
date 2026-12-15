using System;
using System.Collections.Generic;
using UnityEngine;

namespace CubicTycoon
{
    public enum MachineAnimPreset
    {
        AutoDetect = 0,
        CoalFurnace,
        ElectricFurnace,
        OreCrusher,
        WoodCutter,
        AutoSawmill,
        StoneCutter,
        GenCoal,
        GenSolar,
        GenWind,
        WaterWheel,
        RoostSingle,
        RoostBreeder,
        RoostCollector,
        AEController,
        AEDriveBay,
        AETerminal,
        AEBus,
        UpgradeStation,
        GenericCustom
    }

    public enum CubicParticleStyle
    {
        None = 0,
        SmokeGrey,
        SmokeDark,
        StoneChips,
        WoodChips,
        DiamondSparks,
        PinkHearts,
        QuantumCyan,
        WarmEmbers
    }

    [Serializable]
    public struct RotatingPartConfig
    {
        public Transform target;
        public Vector3 localAxis;
        public float degreesPerSecond;
        public bool oscillateOnRail;
        public Vector3 railAxis;
        public float railAmplitude;
        public float railFrequency;
    }

    [Serializable]
    public struct BobbingPartConfig
    {
        public Transform target;
        public Vector3 localAxis;
        public float amplitude;
        public float frequency;
        public bool absHop;
    }

    /// <summary>
    /// Ultra-lightweight 60 FPS (iPhone 16e WebGL/Safari) 3D Machine Working Animator:
    /// - ZERO Animator component, ZERO Rigidbody, ZERO runtime material cloning (pure MaterialPropertyBlock!)
    /// - Smooth spin-up / spin-down inertia when IsWorking toggles on/off
    /// - Shared zero-GC pooled cubic particles (distance-culled at 48m)
    /// - Extensible via Inspector fields for every future machine (Water Pump, Nuclear Reactor, Steam Turbine, etc.)
    /// </summary>
    public class MachineWorkingAnimator : MonoBehaviour
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Header("Preset & Extensible Parts (Future-Proof)")]
        public MachineAnimPreset preset = MachineAnimPreset.AutoDetect;
        public RotatingPartConfig[] rotatingParts;
        public BobbingPartConfig[] bobbingParts;
        public Renderer[] pulsingEmissionRenderers;
        public Color activeEmissionColor = new Color(1.0f, 0.48f, 0.10f);
        public float emissionPulseSpeed = 5.0f;
        public float emissionMaxIntensity = 1.35f;

        [Header("Lightweight Body Rumble & Particles")]
        public Transform rumbleTarget;
        public float rumbleAmplitude = 0f;
        public CubicParticleStyle particleStyle = CubicParticleStyle.None;
        public Vector3 particleLocalOrigin = new Vector3(0f, 1.45f, 0f);
        public float particleInterval = 0.28f;

        public bool IsCurrentlyWorking { get; private set; }
        public float WorkBlend => _workBlend;

        private float _workBlend;
        private float _animTime;
        private float _particleTimer;
        private MaterialPropertyBlock _mpb;
        private Vector3[] _rotPartBasePos;
        private Vector3[] _bobPartBasePos;
        private Vector3 _rumbleBasePos;
        private bool _initialized;

        // Cached machine component references (resolved once in Awake, zero per-frame GetComponent!)
        private NetworkMachineBase _netBase;
        private CoalFurnace _coalFurnace;
        private ElectricFurnace _electricFurnace;
        private OreCrusher _crusher;
        private WoodCutter _woodCutter;
        private StoneCutter _stoneCutter;
        private AutoSawmill _sawmill;
        private PowerGenerator _powerGen;
        private RoostSingle _roostSingle;
        private RoostBreeder _roostBreeder;
        private RoostCollector _roostCollector;
        private AEController _aeController;
        private AEDriveBay _aeDriveBay;
        private AETerminal _aeTerminal;
        private AEImportBus _aeImportBus;
        private AEExportBus _aeExportBus;
        private AEInterfaceCraft _aeInterface;
        private UpgradeStation _upgradeStation;
        private FluxNode _fluxNode;

        // Dynamic chicken hop tracking for RoostSingle / RoostBreeder (direct anchor child refs, zero GC!)
        private readonly List<Transform> _cachedChickenVisuals = new List<Transform>(2);

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            CacheMachineComponents();
            if (preset == MachineAnimPreset.AutoDetect)
                AutoConfigurePreset();
            SnapshotBasePositions();
            _initialized = true;
        }

        private void CacheMachineComponents()
        {
            _netBase = GetComponent<NetworkMachineBase>();
            _coalFurnace = GetComponent<CoalFurnace>();
            _electricFurnace = GetComponent<ElectricFurnace>();
            _crusher = GetComponent<OreCrusher>();
            _woodCutter = GetComponent<WoodCutter>();
            _stoneCutter = GetComponent<StoneCutter>();
            _sawmill = GetComponent<AutoSawmill>();
            _powerGen = GetComponent<PowerGenerator>();
            _roostSingle = GetComponent<RoostSingle>();
            _roostBreeder = GetComponent<RoostBreeder>();
            _roostCollector = GetComponent<RoostCollector>();
            _aeController = GetComponent<AEController>();
            _aeDriveBay = GetComponent<AEDriveBay>();
            _aeTerminal = GetComponent<AETerminal>();
            _aeImportBus = GetComponent<AEImportBus>();
            _aeExportBus = GetComponent<AEExportBus>();
            _aeInterface = GetComponent<AEInterfaceCraft>();
            _upgradeStation = GetComponent<UpgradeStation>();
            _fluxNode = GetComponent<FluxNode>();
        }

        private void AutoConfigurePreset()
        {
            if (_coalFurnace != null)
            {
                preset = MachineAnimPreset.CoalFurnace;
                activeEmissionColor = new Color(1.0f, 0.44f, 0.08f);
                emissionPulseSpeed = 7.0f;
                emissionMaxIntensity = 1.45f;
                rumbleTarget = transform.Find("Visual") ?? transform;
                rumbleAmplitude = 0.005f;
                particleStyle = CubicParticleStyle.SmokeGrey;
                particleLocalOrigin = new Vector3(0f, 1.56f, 0f);
                particleInterval = 0.16f;
                BindRootRenderersIfEmpty();
            }
            else if (_electricFurnace != null)
            {
                preset = MachineAnimPreset.ElectricFurnace;
                activeEmissionColor = new Color(0.24f, 0.82f, 1.0f);
                emissionPulseSpeed = 9.0f;
                emissionMaxIntensity = 1.75f;
                particleStyle = CubicParticleStyle.WarmEmbers;
                particleLocalOrigin = new Vector3(0f, 0.96f, 0.68f);
                particleInterval = 0.16f;
                var core = FindChildDeep(transform, "ThermalCoreGlow");
                if (core != null && core.GetComponent<Renderer>() != null)
                    pulsingEmissionRenderers = new[] { core.GetComponent<Renderer>() };
                else
                    BindRootRenderersIfEmpty();
            }
            else if (_crusher != null)
            {
                preset = MachineAnimPreset.OreCrusher;
                var ra = FindChildDeep(transform, "RollerA");
                var rb = FindChildDeep(transform, "RollerB");
                var list = new List<RotatingPartConfig>();
                if (ra != null) list.Add(new RotatingPartConfig { target = ra, localAxis = Vector3.forward, degreesPerSecond = 340f });
                if (rb != null) list.Add(new RotatingPartConfig { target = rb, localAxis = Vector3.forward, degreesPerSecond = -340f });
                if (rotatingParts == null || rotatingParts.Length == 0) rotatingParts = list.ToArray();
                rumbleAmplitude = 0.005f;
                particleStyle = CubicParticleStyle.StoneChips;
                particleLocalOrigin = new Vector3(0f, 1.48f, 0f);
                particleInterval = 0.18f;
            }
            else if (_woodCutter != null)
            {
                preset = MachineAnimPreset.WoodCutter;
                var blade = FindChildDeep(transform, "CircularSawBlade");
                if ((rotatingParts == null || rotatingParts.Length == 0) && blade != null)
                {
                    rotatingParts = new[]
                    {
                        new RotatingPartConfig
                        {
                            target = blade, localAxis = Vector3.right, degreesPerSecond = 520f,
                            oscillateOnRail = true, railAxis = Vector3.forward, railAmplitude = 0.18f, railFrequency = 4.2f
                        }
                    };
                }
                particleStyle = CubicParticleStyle.WoodChips;
                particleLocalOrigin = new Vector3(0f, 1.15f, 0f);
                particleInterval = 0.17f;
            }
            else if (_sawmill != null)
            {
                preset = MachineAnimPreset.AutoSawmill;
                var blade = FindChildDeep(transform, "SawBlade");
                if ((rotatingParts == null || rotatingParts.Length == 0) && blade != null)
                {
                    rotatingParts = new[]
                    {
                        new RotatingPartConfig
                        {
                            target = blade, localAxis = Vector3.right, degreesPerSecond = 440f,
                            oscillateOnRail = true, railAxis = Vector3.forward, railAmplitude = 0.16f, railFrequency = 3.5f
                        }
                    };
                }
                particleStyle = CubicParticleStyle.WoodChips;
                particleLocalOrigin = new Vector3(0f, 1.18f, 0f);
                particleInterval = 0.20f;
            }
            else if (_stoneCutter != null)
            {
                preset = MachineAnimPreset.StoneCutter;
                var blade = FindChildDeep(transform, "DiamondBlade");
                if ((rotatingParts == null || rotatingParts.Length == 0) && blade != null)
                {
                    rotatingParts = new[]
                    {
                        new RotatingPartConfig
                        {
                            target = blade, localAxis = Vector3.right, degreesPerSecond = 580f,
                            oscillateOnRail = true, railAxis = Vector3.right, railAmplitude = 0.12f, railFrequency = 4.8f
                        }
                    };
                }
                particleStyle = CubicParticleStyle.DiamondSparks;
                particleLocalOrigin = new Vector3(0f, 1.18f, 0f);
                particleInterval = 0.14f;
            }
            else if (_powerGen != null)
            {
                if (_powerGen.generatorKind == GeneratorKind.Coal)
                {
                    preset = MachineAnimPreset.GenCoal;
                    var piston = FindChildDeep(transform, "PistonFlywheel");
                    if ((bobbingParts == null || bobbingParts.Length == 0) && piston != null)
                    {
                        bobbingParts = new[]
                        {
                            new BobbingPartConfig { target = piston, localAxis = Vector3.up, amplitude = 0.14f, frequency = 7.5f }
                        };
                    }
                    activeEmissionColor = new Color(1.0f, 0.34f, 0.05f);
                    emissionPulseSpeed = 6.0f;
                    emissionMaxIntensity = 1.15f;
                    particleStyle = CubicParticleStyle.SmokeDark;
                    particleLocalOrigin = new Vector3(0f, 1.62f, 0f);
                    particleInterval = 0.22f;
                    BindRootRenderersIfEmpty();
                }
                else if (_powerGen.generatorKind == GeneratorKind.Solar)
                {
                    preset = MachineAnimPreset.GenSolar;
                    activeEmissionColor = new Color(0.14f, 0.72f, 1.0f);
                    emissionPulseSpeed = 2.4f;
                    emissionMaxIntensity = 0.75f;
                    BindRootRenderersIfEmpty();
                }
                else if (_powerGen.generatorKind == GeneratorKind.Wind)
                {
                    preset = MachineAnimPreset.GenWind;
                    var rotor = FindChildDeep(transform, "RotorBlades");
                    if ((rotatingParts == null || rotatingParts.Length == 0) && rotor != null)
                    {
                        rotatingParts = new[]
                        {
                            new RotatingPartConfig { target = rotor, localAxis = Vector3.forward, degreesPerSecond = 175f }
                        };
                    }
                }
                else if (_powerGen.generatorKind == GeneratorKind.WaterWheel)
                {
                    preset = MachineAnimPreset.WaterWheel;
                    var wheel = FindChildDeep(transform, "WheelRotor");
                    if ((rotatingParts == null || rotatingParts.Length == 0) && wheel != null)
                    {
                        rotatingParts = new[]
                        {
                            new RotatingPartConfig { target = wheel, localAxis = Vector3.right, degreesPerSecond = 125f }
                        };
                    }
                }
            }
            else if (_roostSingle != null)
            {
                preset = MachineAnimPreset.RoostSingle;
            }
            else if (_roostBreeder != null)
            {
                preset = MachineAnimPreset.RoostBreeder;
                particleStyle = CubicParticleStyle.PinkHearts;
                particleLocalOrigin = new Vector3(0f, 1.25f, 0f);
                particleInterval = 0.42f;
            }
            else if (_roostCollector != null)
            {
                preset = MachineAnimPreset.RoostCollector;
                var halo = FindChildDeep(transform, "MagneticHaloRing");
                if ((rotatingParts == null || rotatingParts.Length == 0) && halo != null)
                {
                    rotatingParts = new[]
                    {
                        new RotatingPartConfig { target = halo, localAxis = Vector3.up, degreesPerSecond = 190f }
                    };
                }
                activeEmissionColor = new Color(1.0f, 0.82f, 0.20f);
                emissionPulseSpeed = 4.0f;
                emissionMaxIntensity = 0.90f;
            }
            else if (_aeController != null)
            {
                preset = MachineAnimPreset.AEController;
                activeEmissionColor = new Color(0.20f, 0.88f, 1.0f);
                emissionPulseSpeed = 4.2f;
                emissionMaxIntensity = 1.45f;
                particleStyle = CubicParticleStyle.QuantumCyan;
                particleLocalOrigin = new Vector3(0f, 1.45f, 0f);
                particleInterval = 0.45f;
                BindRootRenderersIfEmpty();
            }
            else if (_aeDriveBay != null)
            {
                preset = MachineAnimPreset.AEDriveBay;
                activeEmissionColor = new Color(0.18f, 0.95f, 0.62f);
                emissionPulseSpeed = 5.5f;
                emissionMaxIntensity = 1.15f;
            }
            else if (_aeTerminal != null)
            {
                preset = MachineAnimPreset.AETerminal;
                activeEmissionColor = new Color(0.18f, 0.78f, 1.0f);
                emissionPulseSpeed = 2.8f;
                emissionMaxIntensity = 0.85f;
                BindRootRenderersIfEmpty();
            }
            else if (_aeImportBus != null || _aeExportBus != null || _aeInterface != null)
            {
                preset = MachineAnimPreset.AEBus;
                activeEmissionColor = _aeImportBus != null
                    ? new Color(1.0f, 0.56f, 0.14f)
                    : (_aeExportBus != null ? new Color(0.18f, 0.82f, 1.0f) : new Color(0.18f, 0.96f, 0.52f));
                emissionPulseSpeed = 6.5f;
                emissionMaxIntensity = 1.25f;
                particleStyle = CubicParticleStyle.QuantumCyan;
                particleLocalOrigin = new Vector3(0f, 0.48f, 0f);
                particleInterval = 0.50f;
                BindRootRenderersIfEmpty();
            }
            else if (_upgradeStation != null || _fluxNode != null)
            {
                preset = MachineAnimPreset.UpgradeStation;
                activeEmissionColor = new Color(0.22f, 0.86f, 1.0f);
                emissionPulseSpeed = 3.0f;
                emissionMaxIntensity = 0.75f;
                BindRootRenderersIfEmpty();
            }
            else
            {
                preset = MachineAnimPreset.GenericCustom;
            }
        }

        private void BindRootRenderersIfEmpty()
        {
            if (pulsingEmissionRenderers != null && pulsingEmissionRenderers.Length > 0) return;
            var r = GetComponent<Renderer>() ?? GetComponentInChildren<Renderer>();
            if (r != null) pulsingEmissionRenderers = new[] { r };
        }

        private void SnapshotBasePositions()
        {
            if (rotatingParts != null && rotatingParts.Length > 0)
            {
                _rotPartBasePos = new Vector3[rotatingParts.Length];
                for (int i = 0; i < rotatingParts.Length; i++)
                    if (rotatingParts[i].target != null) _rotPartBasePos[i] = rotatingParts[i].target.localPosition;
            }
            if (bobbingParts != null && bobbingParts.Length > 0)
            {
                _bobPartBasePos = new Vector3[bobbingParts.Length];
                for (int i = 0; i < bobbingParts.Length; i++)
                    if (bobbingParts[i].target != null) _bobPartBasePos[i] = bobbingParts[i].target.localPosition;
            }
            if (rumbleTarget != null) _rumbleBasePos = rumbleTarget.localPosition;
        }

        private bool EvaluateWorkingState(out float speedScale)
        {
            speedScale = 1f;

            if (_coalFurnace != null) return _coalFurnace.IsBurning;
            if (_electricFurnace != null) return _electricFurnace.SmeltProgress > 0.001f || (_electricFurnace.HasInput && _electricFurnace.EnergyStored >= ElectricFurnace.FE_PER_TICK);
            if (_crusher != null) return _crusher.IsCrushing;
            if (_woodCutter != null) return _woodCutter.IsWorking;
            if (_stoneCutter != null) return _stoneCutter.IsWorking;
            if (_sawmill != null) return _sawmill.IsRunning;
            if (_powerGen != null)
            {
                speedScale = Mathf.Clamp(_powerGen.ProductionPerTick / 25f, 0.55f, 1.8f);
                return _powerGen.IsGenerating;
            }
            if (_roostSingle != null) return _roostSingle.HasChicken && _roostSingle.OutputCount < RoostSingle.MAX_OUTPUT_BUFFER;
            if (_roostBreeder != null) return _roostBreeder.HasParentA && _roostBreeder.HasParentB && _roostBreeder.EnergyStored >= RoostBreeder.FE_PER_TICK;
            if (_roostCollector != null) return _roostCollector.EnergyStored >= RoostCollector.FE_PER_COLLECT_TICK;
            if (_aeController != null) return _aeController.IsOnline;
            if (_aeDriveBay != null) return AENetworkManager.Instance != null && AENetworkManager.Instance.HasPoweredController;
            if (_aeTerminal != null) return AENetworkManager.Instance != null && AENetworkManager.Instance.HasPoweredController;
            if (_aeImportBus != null || _aeExportBus != null || _aeInterface != null)
                return AENetworkManager.Instance != null && AENetworkManager.Instance.HasPoweredController;
            if (_upgradeStation != null || _fluxNode != null) return true;
            if (_netBase != null)
            {
                speedScale = _netBase.WorkIntensity;
                return _netBase.IsWorking;
            }
            return false;
        }

        private void Update()
        {
            if (!_initialized) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            IsCurrentlyWorking = EvaluateWorkingState(out float speedScale);

            // Smooth mechanical spin-up / spin-down inertia
            float targetBlend = IsCurrentlyWorking ? 1f : 0f;
            _workBlend = Mathf.MoveTowards(_workBlend, targetBlend, dt * (IsCurrentlyWorking ? 3.2f : 1.8f));

            if (_workBlend <= 0.001f && !IsCurrentlyWorking)
            {
                // Restore neutral rumble, resting chicken pose & standby emission once cleanly stopped
                if (rumbleTarget != null && rumbleAmplitude > 0f)
                    rumbleTarget.localPosition = _rumbleBasePos;
                if (preset == MachineAnimPreset.RoostSingle || preset == MachineAnimPreset.RoostBreeder)
                    ResetRoostChickensIdle();
                ApplyEmission(0f);
                return;
            }

            _animTime += dt * _workBlend * speedScale;

            // 1. Rotating parts (+ optional back-and-forth saw rail oscillation!)
            if (rotatingParts != null)
            {
                for (int i = 0; i < rotatingParts.Length; i++)
                {
                    var rp = rotatingParts[i];
                    if (rp.target == null) continue;
                    rp.target.Rotate(rp.localAxis, rp.degreesPerSecond * speedScale * _workBlend * dt, Space.Self);

                    if (rp.oscillateOnRail && _rotPartBasePos != null && i < _rotPartBasePos.Length)
                    {
                        float offset = Mathf.Sin(_animTime * rp.railFrequency) * rp.railAmplitude * _workBlend;
                        rp.target.localPosition = _rotPartBasePos[i] + rp.railAxis * offset;
                    }
                }
            }

            // 2. Bobbing / Pumping parts (Gen_Coal piston, future Water Pump / Steam pistons)
            if (bobbingParts != null)
            {
                for (int i = 0; i < bobbingParts.Length; i++)
                {
                    var bp = bobbingParts[i];
                    if (bp.target == null || _bobPartBasePos == null || i >= _bobPartBasePos.Length) continue;
                    float wave = Mathf.Sin(_animTime * bp.frequency);
                    if (bp.absHop) wave = Mathf.Abs(wave);
                    bp.target.localPosition = _bobPartBasePos[i] + bp.localAxis * (wave * bp.amplitude * _workBlend);
                }
            }

            // 3. Solar panel subtle sun-tracking nod
            if (preset == MachineAnimPreset.GenSolar)
            {
                float sunYaw = Mathf.Sin(Time.time * 0.25f) * 8f * _workBlend;
                // Keep subtle emission glint without rotating collider box aggressively
                ApplyEmission((0.35f + 0.35f * Mathf.Sin(_animTime * emissionPulseSpeed + sunYaw * 0.1f)) * _workBlend);
            }
            else if (pulsingEmissionRenderers != null && pulsingEmissionRenderers.Length > 0)
            {
                // 4. MaterialPropertyBlock Emission Pulse (ZERO material allocations!)
                float pulse = 0.55f + 0.45f * Mathf.Sin(_animTime * emissionPulseSpeed);
                ApplyEmission(pulse * emissionMaxIntensity * _workBlend);
            }

            // 5. Roost Chicken cheerful hop animation
            if (preset == MachineAnimPreset.RoostSingle || preset == MachineAnimPreset.RoostBreeder)
            {
                UpdateRoostChickenHop(dt);
            }

            // 6. Subtle body rumble (distance culled < 48m)
            Camera cam = Camera.main;
            bool withinEffectRange = cam == null || (cam.transform.position - transform.position).sqrMagnitude < 48f * 48f;

            if (rumbleTarget != null && rumbleAmplitude > 0f && withinEffectRange)
            {
                float rx = Mathf.Sin(Time.time * 41f) * rumbleAmplitude * _workBlend;
                float rz = Mathf.Cos(Time.time * 37f) * rumbleAmplitude * _workBlend;
                rumbleTarget.localPosition = _rumbleBasePos + new Vector3(rx, 0f, rz);
            }

            // 7. Pooled zero-GC cubic particles (only while actively working & within 48m)
            if (IsCurrentlyWorking && particleStyle != CubicParticleStyle.None && withinEffectRange)
            {
                _particleTimer -= dt;
                if (_particleTimer <= 0f)
                {
                    _particleTimer = Mathf.Max(0.08f, particleInterval);
                    Vector3 worldOrigin = transform.TransformPoint(particleLocalOrigin);
                    CubicWorkParticlePool.Spawn(worldOrigin, particleStyle);
                }
            }
        }

        private void ApplyEmission(float intensity)
        {
            if (pulsingEmissionRenderers == null || _mpb == null) return;
            Color em = activeEmissionColor * intensity;
            for (int i = 0; i < pulsingEmissionRenderers.Length; i++)
            {
                var r = pulsingEmissionRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(EmissionColorId, em);
                r.SetPropertyBlock(_mpb);
            }
        }

        private void CollectActiveRoostChickens()
        {
            _cachedChickenVisuals.Clear();
            if (_roostSingle != null && _roostSingle.ActiveChickenVisual != null)
            {
                _cachedChickenVisuals.Add(_roostSingle.ActiveChickenVisual);
            }
            else if (_roostBreeder != null)
            {
                if (_roostBreeder.ActiveVisualA != null) _cachedChickenVisuals.Add(_roostBreeder.ActiveVisualA);
                if (_roostBreeder.ActiveVisualB != null) _cachedChickenVisuals.Add(_roostBreeder.ActiveVisualB);
            }
        }

        private void ResetRoostChickensIdle()
        {
            CollectActiveRoostChickens();
            for (int i = 0; i < _cachedChickenVisuals.Count; i++)
            {
                var ch = _cachedChickenVisuals[i];
                if (ch == null) continue;
                ch.localPosition = Vector3.zero;
                Transform wl = ch.Find("Wing_L");
                Transform wr = ch.Find("Wing_R");
                if (wl != null) wl.localRotation = Quaternion.identity;
                if (wr != null) wr.localRotation = Quaternion.identity;
            }
        }

        private void UpdateRoostChickenHop(float dt)
        {
            CollectActiveRoostChickens();

            for (int i = 0; i < _cachedChickenVisuals.Count; i++)
            {
                var ch = _cachedChickenVisuals[i];
                if (ch == null) continue;
                float phase = _animTime * 6.5f + i * 1.4f;
                // Gentle vertical hop strictly between Y=0.00m and Y=0.08m relative to ChickenAnchor_1/2
                float hop = Mathf.Abs(Mathf.Sin(phase)) * 0.08f * _workBlend;
                ch.localPosition = new Vector3(0f, hop, 0f);

                // Flap articulated Wing_L & Wing_R smoothly in rhythm with the hop!
                float flapDeg = (10f + Mathf.Abs(Mathf.Sin(phase * 1.8f)) * 32f) * _workBlend;
                Transform wl = ch.Find("Wing_L");
                Transform wr = ch.Find("Wing_R");
                if (wl != null) wl.localRotation = Quaternion.Euler(0f, 0f, -flapDeg);
                if (wr != null) wr.localRotation = Quaternion.Euler(0f, 0f,  flapDeg);
            }
        }

        private static Transform FindChildDeep(Transform root, string targetName)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (string.Equals(c.name, targetName, StringComparison.OrdinalIgnoreCase)) return c;
                Transform found = FindChildDeep(c, targetName);
                if (found != null) return found;
            }
            return null;
        }
    }

    /// <summary>
    /// Global zero-GC pooled cubic particle runner for all working machines (smoke, sparks, wood/stone chips, pink hearts).
    /// Caps active particles cleanly at 96 cubes across the entire scene to guarantee 60 FPS on iPhone 16e.
    /// </summary>
    public class CubicWorkParticlePool : MonoBehaviour
    {
        private const int POOL_SIZE = 96;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static CubicWorkParticlePool _instance;

        private struct ParticleItem
        {
            public Transform tr;
            public Renderer rend;
            public Vector3 vel;
            public float gravity;
            public float life;
            public float maxLife;
            public float baseScale;
            public bool active;
        }

        private ParticleItem[] _pool;
        private int _cursor;
        private Material _sharedMat;
        private MaterialPropertyBlock _mpb;

        public static void Spawn(Vector3 worldPos, CubicParticleStyle style)
        {
            if (_instance == null)
            {
                var go = new GameObject("CubicWorkParticlePool");
                _instance = go.AddComponent<CubicWorkParticlePool>();
            }
            _instance.SpawnInternal(worldPos, style);
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _sharedMat = new Material(sh);
            _sharedMat.enableInstancing = true;

            _pool = new ParticleItem[POOL_SIZE];
            for (int i = 0; i < POOL_SIZE; i++)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = $"WorkPfx_{i}";
                cube.transform.SetParent(transform, false);
                var col = cube.GetComponent<Collider>();
                if (col != null) Destroy(col);
                var rend = cube.GetComponent<Renderer>();
                rend.sharedMaterial = _sharedMat;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
                cube.SetActive(false);
                _pool[i] = new ParticleItem { tr = cube.transform, rend = rend, active = false };
            }
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            if (_sharedMat != null) Destroy(_sharedMat);
        }

        private void SpawnInternal(Vector3 origin, CubicParticleStyle style)
        {
            if (_pool == null) return;
            int idx = _cursor;
            _cursor = (_cursor + 1) % POOL_SIZE;

            ref var p = ref _pool[idx];
            p.active = true;
            p.life = 0f;

            Color col = Color.white;
            Color em = Color.black;
            Vector3 jitter = new Vector3(UnityEngine.Random.Range(-0.16f, 0.16f), 0f, UnityEngine.Random.Range(-0.16f, 0.16f));

            switch (style)
            {
                case CubicParticleStyle.SmokeGrey:
                    col = UnityEngine.Random.value > 0.35f ? new Color(0.92f, 0.94f, 0.97f) : new Color(0.80f, 0.83f, 0.88f);
                    p.vel = new Vector3(UnityEngine.Random.Range(-0.22f, 0.22f), UnityEngine.Random.Range(1.2f, 2.0f), UnityEngine.Random.Range(-0.22f, 0.22f));
                    p.gravity = -0.35f;
                    p.maxLife = 1.35f;
                    p.baseScale = 0.21f;
                    break;
                case CubicParticleStyle.SmokeDark:
                    col = new Color(0.24f, 0.25f, 0.28f);
                    p.vel = new Vector3(UnityEngine.Random.Range(-0.30f, 0.30f), UnityEngine.Random.Range(1.4f, 2.2f), UnityEngine.Random.Range(-0.30f, 0.30f));
                    p.gravity = -0.25f;
                    p.maxLife = 1.25f;
                    p.baseScale = 0.19f;
                    break;
                case CubicParticleStyle.StoneChips:
                    col = UnityEngine.Random.value > 0.35f ? new Color(0.55f, 0.58f, 0.62f) : new Color(0.95f, 0.52f, 0.18f);
                    p.vel = new Vector3(UnityEngine.Random.Range(-1.4f, 1.4f), UnityEngine.Random.Range(1.8f, 2.8f), UnityEngine.Random.Range(-1.4f, 1.4f));
                    p.gravity = 7.5f;
                    p.maxLife = 0.65f;
                    p.baseScale = 0.11f;
                    break;
                case CubicParticleStyle.WoodChips:
                    col = UnityEngine.Random.value > 0.4f ? new Color(0.84f, 0.64f, 0.34f) : new Color(0.62f, 0.42f, 0.20f);
                    p.vel = new Vector3(UnityEngine.Random.Range(-1.6f, 1.6f), UnityEngine.Random.Range(1.4f, 2.4f), UnityEngine.Random.Range(-1.6f, 1.6f));
                    p.gravity = 6.8f;
                    p.maxLife = 0.62f;
                    p.baseScale = 0.10f;
                    break;
                case CubicParticleStyle.DiamondSparks:
                    col = UnityEngine.Random.value > 0.45f ? new Color(0.28f, 0.96f, 1.0f) : new Color(1.0f, 0.88f, 0.28f);
                    em = col * 1.8f;
                    p.vel = new Vector3(UnityEngine.Random.Range(-2.2f, 2.2f), UnityEngine.Random.Range(1.6f, 3.0f), UnityEngine.Random.Range(-2.2f, 2.2f));
                    p.gravity = 6.0f;
                    p.maxLife = 0.45f;
                    p.baseScale = 0.08f;
                    break;
                case CubicParticleStyle.PinkHearts:
                    col = new Color(1.0f, 0.32f, 0.64f);
                    em = col * 0.9f;
                    p.vel = new Vector3(UnityEngine.Random.Range(-0.35f, 0.35f), UnityEngine.Random.Range(0.95f, 1.55f), UnityEngine.Random.Range(-0.35f, 0.35f));
                    p.gravity = -0.20f;
                    p.maxLife = 1.10f;
                    p.baseScale = 0.14f;
                    break;
                case CubicParticleStyle.QuantumCyan:
                    col = new Color(0.20f, 0.92f, 1.0f);
                    em = col * 1.6f;
                    p.vel = new Vector3(UnityEngine.Random.Range(-0.45f, 0.45f), UnityEngine.Random.Range(0.85f, 1.45f), UnityEngine.Random.Range(-0.45f, 0.45f));
                    p.gravity = -0.15f;
                    p.maxLife = 0.85f;
                    p.baseScale = 0.09f;
                    break;
                case CubicParticleStyle.WarmEmbers:
                    col = new Color(1.0f, 0.56f, 0.14f);
                    em = col * 1.8f;
                    p.vel = new Vector3(UnityEngine.Random.Range(-0.55f, 0.55f), UnityEngine.Random.Range(0.9f, 1.6f), UnityEngine.Random.Range(-0.55f, 0.55f));
                    p.gravity = 0.8f;
                    p.maxLife = 0.65f;
                    p.baseScale = 0.085f;
                    break;
            }

            p.tr.position = origin + jitter;
            p.tr.rotation = UnityEngine.Random.rotation;
            p.tr.localScale = Vector3.one * p.baseScale;
            p.tr.gameObject.SetActive(true);

            p.rend.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, col);
            _mpb.SetColor(EmissionColorId, em);
            p.rend.SetPropertyBlock(_mpb);
        }

        private void Update()
        {
            if (_pool == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            for (int i = 0; i < POOL_SIZE; i++)
            {
                if (!_pool[i].active) continue;
                ref var p = ref _pool[i];
                p.life += dt;
                if (p.life >= p.maxLife)
                {
                    p.active = false;
                    p.tr.gameObject.SetActive(false);
                    continue;
                }
                p.vel.y -= p.gravity * dt;
                p.tr.position += p.vel * dt;
                p.tr.Rotate(90f * dt, 120f * dt, 60f * dt);
                float t = p.life / p.maxLife;
                float sc = p.baseScale * (1f - t * 0.82f);
                p.tr.localScale = new Vector3(sc, sc, sc);
            }
        }
    }
}
