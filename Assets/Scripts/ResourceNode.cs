using System.Collections;
using UnityEngine;

namespace CubicTycoon
{
    public enum ResourceType
    {
        Wood,
        Stone,
        Coal,
        Copper,
        Iron,
        Diamond
    }

    /// <summary>
    /// Harvestable world resource (Tree, Rock, or Ore) with hit punch feedback,
    /// diegetic HP info, and automatic 30-second Forager-style respawn with pop animation.
    /// </summary>
    public class ResourceNode : MonoBehaviour
    {
        [Header("Resource Identity")]
        public ResourceType resourceType = ResourceType.Stone;
        public string displayName = "Pierre";
        public Color hitParticleColor = new Color(0.55f, 0.58f, 0.65f, 1f);

        [Header("Health & Yield")]
        public int maxHealth = 3;
        public int currentHealth = 3;
        public int yieldPerHarvest = 1;
        public float respawnDelay = 30f;

        [Header("Hit & Respawn Feedback")]
        [SerializeField] private float hitBounceDuration = 0.14f;
        [SerializeField] private float hitBounceScale = 0.88f;
        [SerializeField] private float popDuration = 0.35f;

        public bool IsDepleted => _isDepleted;

        private Vector3 _baseScale;
        private float _bounceTimer;
        private bool _isDepleted;
        private Renderer[] _renderers;
        private Collider[] _colliders;
        private Coroutine _respawnRoutine;

        private void Awake()
        {
            _baseScale = transform.localScale;
            if (_baseScale.sqrMagnitude < 0.0001f) _baseScale = Vector3.one;
            currentHealth = maxHealth;
            _renderers = GetComponentsInChildren<Renderer>(true);
            _colliders = GetComponentsInChildren<Collider>(true);
        }

        public void SetBaseScale(Vector3 scale)
        {
            _baseScale = scale;
            transform.localScale = scale;
        }

        private void Update()
        {
            if (_bounceTimer > 0f && !_isDepleted)
            {
                _bounceTimer -= Time.deltaTime;
                float t = Mathf.Clamp01(_bounceTimer / hitBounceDuration);
                float wave = Mathf.Sin(t * Mathf.PI);
                float xz = Mathf.Lerp(1f, 1f + (1f - hitBounceScale) * 0.6f, wave);
                float y = Mathf.Lerp(1f, hitBounceScale, wave);
                transform.localScale = new Vector3(_baseScale.x * xz, _baseScale.y * y, _baseScale.z * xz);
                if (_bounceTimer <= 0f)
                {
                    transform.localScale = _baseScale;
                }
            }
        }

        /// <summary>
        /// Deals mining damage. Returns true if this hit reduced HP to 0 (ready to harvest).
        /// </summary>
        public bool TakeDamage(int amount)
        {
            if (_isDepleted) return false;

            currentHealth = Mathf.Max(0, currentHealth - Mathf.Max(1, amount));
            _bounceTimer = hitBounceDuration;
            return currentHealth <= 0;
        }

        /// <summary>
        /// Called once the mined resource has been collected into the inventory (or confirmed broken).
        /// Hides the node and respawns it automatically after respawnDelay (30s) with an elastic pop.
        /// </summary>
        public void BreakAndScheduleRespawn()
        {
            if (_isDepleted) return;
            _isDepleted = true;
            _bounceTimer = 0f;
            SetVisibleAndCollidable(false);

            if (_respawnRoutine != null) StopCoroutine(_respawnRoutine);
            _respawnRoutine = StartCoroutine(RespawnRoutine());
        }

        /// <summary>
        /// Restores 1 HP if inventory was full so the player can retry after clearing space.
        /// </summary>
        public void RestoreLastHitPoint()
        {
            if (!_isDepleted && currentHealth <= 0)
            {
                currentHealth = 1;
            }
        }

        private IEnumerator RespawnRoutine()
        {
            yield return new WaitForSeconds(respawnDelay);

            currentHealth = maxHealth;
            _isDepleted = false;
            SetVisibleAndCollidable(true);

            // Elastic Forager-style pop-in animation (0 -> 1.18 -> 1.0)
            float elapsed = 0f;
            while (elapsed < popDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / popDuration);
                float s = t < 0.65f
                    ? Mathf.Lerp(0.01f, 1.18f, Mathf.SmoothStep(0f, 1f, t / 0.65f))
                    : Mathf.Lerp(1.18f, 1.0f, (t - 0.65f) / 0.35f);
                transform.localScale = _baseScale * s;
                yield return null;
            }
            transform.localScale = _baseScale;
            _respawnRoutine = null;
        }

        private void SetVisibleAndCollidable(bool active)
        {
            if (_renderers != null)
            {
                for (int i = 0; i < _renderers.Length; i++)
                {
                    if (_renderers[i] != null) _renderers[i].enabled = active;
                }
            }
            if (_colliders != null)
            {
                for (int i = 0; i < _colliders.Length; i++)
                {
                    if (_colliders[i] != null) _colliders[i].enabled = active;
                }
            }
        }

        public static string GetMaterialDisplayName(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Wood:    return "Bois";
                case ResourceType.Stone:   return "Pierre";
                case ResourceType.Coal:    return "Charbon";
                case ResourceType.Copper:  return "Cuivre";
                case ResourceType.Iron:    return "Fer";
                case ResourceType.Diamond: return "Diamant";
                default:                   return "Ressource";
            }
        }
    }
}
