using UnityEngine;

namespace CubicTycoon
{
    public enum ResourceType
    {
        Stone,
        Coal,
        Copper,
        Iron,
        Diamond
    }

    /// <summary>
    /// Interactive resource deposit placed across the multi-biome open world.
    /// Ready for future Tycoon mining / harvesting loops.
    /// </summary>
    public class ResourceNode : MonoBehaviour
    {
        [Header("Resource Identity")]
        public ResourceType resourceType = ResourceType.Stone;
        public string displayName = "Pierre";

        [Header("Health & Yield")]
        public int maxHealth = 100;
        public int currentHealth = 100;
        public int yieldPerHarvest = 5;

        [Header("Hit Feedback")]
        [SerializeField] private float hitBounceDuration = 0.12f;
        [SerializeField] private float hitBounceScale = 0.92f;

        private Vector3 _baseScale;
        private float _bounceTimer;

        private void Awake()
        {
            _baseScale = transform.localScale;
            currentHealth = maxHealth;
        }

        private void Update()
        {
            if (_bounceTimer > 0f)
            {
                _bounceTimer -= Time.deltaTime;
                float t = Mathf.Clamp01(_bounceTimer / hitBounceDuration);
                float s = Mathf.Lerp(1f, hitBounceScale, Mathf.Sin(t * Mathf.PI));
                transform.localScale = _baseScale * s;
                if (_bounceTimer <= 0f)
                {
                    transform.localScale = _baseScale;
                }
            }
        }

        /// <summary>
        /// Applies mining damage to the node and returns true when depleted.
        /// </summary>
        public bool TakeDamage(int amount)
        {
            if (currentHealth <= 0) return true;

            currentHealth = Mathf.Max(0, currentHealth - Mathf.Max(1, amount));
            _bounceTimer = hitBounceDuration;

            if (currentHealth <= 0)
            {
                OnDepleted();
                return true;
            }

            return false;
        }

        private void OnDepleted()
        {
            gameObject.SetActive(false);
        }
    }
}
