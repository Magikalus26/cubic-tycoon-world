using UnityEngine;
using UnityEngine.Rendering;

namespace CubicTycoon
{
    /// <summary>
    /// Zero-GameObject GPU-instanced visual flow pulse renderer (Graphics.DrawMeshInstanced)
    /// animating lightweight moving markers along active Item / Energy / Fluid pipes at 60 FPS on iPhone 16e.
    /// </summary>
    public class PipeFlowVisualizer : MonoBehaviour
    {
        private struct FlowPulse
        {
            public Vector3 start;
            public Vector3 end;
            public float elapsed;
            public float duration;
            public PipeKind kind;
            public bool active;
        }

        private const int MAX_PULSES = 128;

        public static PipeFlowVisualizer Instance { get; private set; }

        private readonly FlowPulse[] _pulses = new FlowPulse[MAX_PULSES];
        private readonly Matrix4x4[] _itemMatrices = new Matrix4x4[MAX_PULSES];
        private readonly Matrix4x4[] _energyMatrices = new Matrix4x4[MAX_PULSES];
        private readonly Matrix4x4[] _fluidMatrices = new Matrix4x4[MAX_PULSES];

        private Mesh _cubeMesh;
        private Material _itemMat;
        private Material _energyMat;
        private Material _fluidMat;
        private int _nextWriteIdx;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            InitMeshAndMaterials();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void InitMeshAndMaterials()
        {
            GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _cubeMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);

            _itemMat   = CreateInstancedMat(new Color(1.00f, 0.72f, 0.16f, 1f)); // Warm gold item packet
            _energyMat = CreateInstancedMat(new Color(0.24f, 0.96f, 1.00f, 1f)); // Glowing cyan FE pulse
            _fluidMat  = CreateInstancedMat(new Color(0.18f, 0.56f, 1.00f, 1f)); // Blue fluid drop
        }

        private static Material CreateInstancedMat(Color c)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Sprites/Default");
            var m = new Material(s);
            m.color = c;
            m.enableInstancing = true;
            return m;
        }

        public static void SpawnPulse(Vector3 from, Vector3 to, PipeKind kind)
        {
            if (Instance == null)
            {
                var existing = FindAnyObjectByType<PipeFlowVisualizer>();
                if (existing != null) Instance = existing;
                else
                {
                    var go = new GameObject("PipeFlowVisualizer");
                    Instance = go.AddComponent<PipeFlowVisualizer>();
                }
            }
            Instance.AddPulseInternal(from, to, kind);
        }

        private void AddPulseInternal(Vector3 from, Vector3 to, PipeKind kind)
        {
            _pulses[_nextWriteIdx] = new FlowPulse
            {
                start = from,
                end = to,
                elapsed = 0f,
                duration = 0.35f,
                kind = kind,
                active = true
            };
            _nextWriteIdx = (_nextWriteIdx + 1) % MAX_PULSES;
        }

        private void LateUpdate()
        {
            if (_cubeMesh == null) return;

            float dt = Time.deltaTime;
            int itemCount = 0;
            int energyCount = 0;
            int fluidCount = 0;

            for (int i = 0; i < MAX_PULSES; i++)
            {
                if (!_pulses[i].active) continue;
                _pulses[i].elapsed += dt;
                float u = _pulses[i].elapsed / _pulses[i].duration;
                if (u >= 1f)
                {
                    _pulses[i].active = false;
                    continue;
                }

                Vector3 pos = Vector3.Lerp(_pulses[i].start, _pulses[i].end, u);
                float scale = 0.16f * (0.8f + 0.35f * Mathf.Sin(u * Mathf.PI));
                Matrix4x4 trs = Matrix4x4.TRS(pos, Quaternion.identity, Vector3.one * scale);

                switch (_pulses[i].kind)
                {
                    case PipeKind.Item:   _itemMatrices[itemCount++] = trs; break;
                    case PipeKind.Energy: _energyMatrices[energyCount++] = trs; break;
                    case PipeKind.Fluid:  _fluidMatrices[fluidCount++] = trs; break;
                }
            }

            if (itemCount > 0 && _itemMat != null)
                Graphics.DrawMeshInstanced(_cubeMesh, 0, _itemMat, _itemMatrices, itemCount, null, ShadowCastingMode.Off, false);
            if (energyCount > 0 && _energyMat != null)
                Graphics.DrawMeshInstanced(_cubeMesh, 0, _energyMat, _energyMatrices, energyCount, null, ShadowCastingMode.Off, false);
            if (fluidCount > 0 && _fluidMat != null)
                Graphics.DrawMeshInstanced(_cubeMesh, 0, _fluidMat, _fluidMatrices, fluidCount, null, ShadowCastingMode.Off, false);
        }
    }
}
