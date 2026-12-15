using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Slowly drifts stylized cubic sky clouds across the open world with seamless wraparound.
    /// </summary>
    public class FloatingClouds : MonoBehaviour
    {
        [SerializeField] private Vector3 windDirection = new Vector3(1.0f, 0f, 0.28f);
        [SerializeField] private float baseSpeed = 2.4f;
        [SerializeField] private float wrapMin = -620f;
        [SerializeField] private float wrapMax = 1120f;

        private Transform[] _clouds;
        private float[] _speedMultipliers;

        private void Awake()
        {
            int count = transform.childCount;
            _clouds = new Transform[count];
            _speedMultipliers = new float[count];
            for (int i = 0; i < count; i++)
            {
                _clouds[i] = transform.GetChild(i);
                _speedMultipliers[i] = 0.75f + (i % 5) * 0.14f;
            }
        }

        private void Update()
        {
            if (_clouds == null) return;
            Vector3 dir = windDirection.normalized;
            float span = wrapMax - wrapMin;
            float dt = Time.deltaTime;

            for (int i = 0; i < _clouds.Length; i++)
            {
                Transform c = _clouds[i];
                if (c == null) continue;
                Vector3 p = c.position + dir * (baseSpeed * _speedMultipliers[i] * dt);
                if (p.x > wrapMax) p.x -= span;
                if (p.z > wrapMax) p.z -= span;
                c.position = p;
            }
        }
    }
}
