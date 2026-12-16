using System.Collections.Generic;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Lightweight zero-Rigidbody pickup drop for WebGL & iPhone 16e 60 FPS:
    /// 1) Pops out on a parabolic arc to Terrain.SampleHeight + 0.45m
    /// 2) Gently bobs & spins with a glowing ground halo
    /// 3) Magnetically accelerates toward the player within 3.2m (if inventory has room),
    ///    shrinking smoothly to 0 and granting +1 resource with crystalline chime & toast.
    /// </summary>
    public class ResourceDrop : MonoBehaviour
    {
        public ResourceType resourceType = ResourceType.Wood;
        public int amount = 1;
        public string cellUuid = "";
        public Transform visualMesh;
        public Transform groundHalo;

        [Header("Motion Tuning")]
        [SerializeField] private float hoverHeight = 0.45f;
        [SerializeField] private float bobAmplitude = 0.085f;
        [SerializeField] private float bobSpeed = 3.2f;
        [SerializeField] private float spinSpeed = 115f;
        [SerializeField] private float magnetRadius = 3.2f;
        [SerializeField] private float pickupDistance = 0.55f;
        [SerializeField] private float maxLifetime = 120f;

        private enum DropState { Arcing, Idle, Magnetizing }
        private DropState _state = DropState.Arcing;

        private Vector3 _arcStart;
        private Vector3 _arcEnd;
        private float _arcApex = 1.15f;
        private float _arcDuration = 0.44f;
        private float _arcTimer;

        private float _groundY;
        private float _bobPhase;
        private float _lifeTimer;
        private float _magnetSpeed;
        private Vector3 _initialScale = Vector3.one;

        private PlayerMining _playerMining;
        private InventorySystem _inventory;
        private Transform _playerTarget;

        private static readonly List<ResourceDrop> ActiveDrops = new List<ResourceDrop>(128);
        private const int MAX_ACTIVE_DROPS = 128;

        public static IReadOnlyList<ResourceDrop> GetActiveDrops() => ActiveDrops;

        public void Launch(Vector3 spawnPos, Vector3 landingXZ, Terrain terrain, PlayerMining mining, InventorySystem inventory)
        {
            _playerMining = mining;
            _inventory = inventory;
            _playerTarget = mining != null && mining.playerCamera != null
                ? mining.playerCamera.transform
                : (Camera.main != null ? Camera.main.transform : null);

            float surfaceY = PlayerFPSController.SampleTerrainSurfaceY(landingXZ.x, landingXZ.z, out bool validGround);
            if (validGround)
            {
                _groundY = surfaceY;
            }
            else if (terrain != null)
            {
                _groundY = terrain.SampleHeight(landingXZ) + terrain.transform.position.y;
            }
            else if (Physics.Raycast(new Vector3(landingXZ.x, spawnPos.y + 4.0f, landingXZ.z), Vector3.down, out RaycastHit gh, 20f, ~0, QueryTriggerInteraction.Ignore))
            {
                _groundY = gh.point.y;
            }
            else
            {
                _groundY = Mathf.Max(0f, spawnPos.y - 0.50f);
            }

            _arcStart = spawnPos;
            _arcEnd = new Vector3(landingXZ.x, _groundY + hoverHeight, landingXZ.z);
            _arcApex = Random.Range(0.95f, 1.40f);
            _arcDuration = Random.Range(0.38f, 0.50f);
            _arcTimer = 0f;
            _bobPhase = Random.Range(0f, Mathf.PI * 2f);
            _initialScale = transform.localScale;
            _state = DropState.Arcing;

            transform.position = _arcStart;
            UpdateHaloGroundPos();

            ActiveDrops.Add(this);
            while (ActiveDrops.Count > MAX_ACTIVE_DROPS)
            {
                ResourceDrop oldest = ActiveDrops[0];
                ActiveDrops.RemoveAt(0);
                if (oldest != null && oldest != this) Destroy(oldest.gameObject);
            }
        }

        private void OnDestroy()
        {
            ActiveDrops.Remove(this);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _lifeTimer += dt;
            if (_lifeTimer >= maxLifetime)
            {
                Destroy(gameObject);
                return;
            }

            // Continuous smooth Y rotation on the visual mesh
            if (visualMesh != null)
            {
                visualMesh.Rotate(Vector3.up, spinSpeed * dt, Space.World);
            }
            else
            {
                transform.Rotate(Vector3.up, spinSpeed * dt, Space.World);
            }

            switch (_state)
            {
                case DropState.Arcing:
                    UpdateArc(dt);
                    break;
                case DropState.Idle:
                    UpdateIdle(dt);
                    break;
                case DropState.Magnetizing:
                    UpdateMagnet(dt);
                    break;
            }
        }

        private void UpdateArc(float dt)
        {
            _arcTimer += dt;
            float t = Mathf.Clamp01(_arcTimer / _arcDuration);
            Vector3 pos = Vector3.Lerp(_arcStart, _arcEnd, t);
            // Smooth parabolic hop
            pos.y += Mathf.Sin(t * Mathf.PI) * _arcApex;
            transform.position = pos;

            // Quick pop-in scale during first 25% of arc
            float pop = Mathf.Clamp01(t / 0.25f);
            transform.localScale = _initialScale * Mathf.Lerp(0.25f, 1.0f, pop);
            UpdateHaloGroundPos();

            if (t >= 1f)
            {
                transform.position = _arcEnd;
                transform.localScale = _initialScale;
                _state = DropState.Idle;
            }
        }

        private void UpdateIdle(float dt)
        {
            _bobPhase += dt * bobSpeed;
            float yOff = Mathf.Sin(_bobPhase) * bobAmplitude;
            transform.position = new Vector3(_arcEnd.x, _arcEnd.y + yOff, _arcEnd.z);
            UpdateHaloGroundPos();

            if (_playerTarget == null) return;

            Vector3 targetPos = _playerTarget.position - Vector3.up * 0.35f;
            float distSq = (targetPos - transform.position).sqrMagnitude;
            if (distSq <= magnetRadius * magnetRadius)
            {
                if (_inventory == null || _inventory.CanAddResource(resourceType))
                {
                    _state = DropState.Magnetizing;
                    _magnetSpeed = 6.5f;
                    if (groundHalo != null) groundHalo.gameObject.SetActive(false);
                }
                else if (distSq <= 2.2f * 2.2f && _playerMining != null)
                {
                    _playerMining.NotifyInventoryFull();
                }
            }
        }

        private void UpdateMagnet(float dt)
        {
            if (_playerTarget == null)
            {
                _state = DropState.Idle;
                return;
            }

            // Re-check room in case another drop filled the last slot mid-flight
            if (_inventory != null && !_inventory.CanAddResource(resourceType))
            {
                _state = DropState.Idle;
                transform.localScale = _initialScale;
                if (groundHalo != null) groundHalo.gameObject.SetActive(true);
                return;
            }

            Vector3 targetPos = _playerTarget.position - Vector3.up * 0.25f + _playerTarget.right * 0.15f;
            Vector3 toTarget = targetPos - transform.position;
            float dist = toTarget.magnitude;

            _magnetSpeed = Mathf.Min(26f, _magnetSpeed + 34f * dt);
            transform.position += toTarget.normalized * Mathf.Min(dist, _magnetSpeed * dt);

            // Smooth shrink toward 0 right before reaching the player's hand/camera
            float shrinkFactor = Mathf.Clamp01(dist / 1.45f);
            transform.localScale = _initialScale * Mathf.Lerp(0.10f, 1.0f, shrinkFactor);

            if (dist <= pickupDistance)
            {
                Collect();
            }
        }

        private void Collect()
        {
            int qty = Mathf.Max(1, amount);
            int collectedNow = qty;
            if (_inventory != null)
            {
                if (!string.IsNullOrEmpty(cellUuid) &&
                    ResourceNode.IsAEDisk(resourceType, out AECellCategory cat, out AECellTier tier))
                {
                    var cell = AENetworkManager.EnsureInstance().GetOrCreateCell(cellUuid, cat, tier);
                    collectedNow = _inventory.TryAddDiskWithCell(cell) ? 1 : 0;
                    qty = 1;
                }
                else if (SealedDrawerRegistry.IsSealedDrawerUuid(cellUuid))
                {
                    collectedNow = _inventory.TryAddSealedItem(resourceType, cellUuid) ? 1 : 0;
                    qty = 1;
                }
                else
                {
                    collectedNow = _inventory.TryAddResourcePartial(resourceType, qty);
                }

                if (collectedNow <= 0)
                {
                    if (_playerMining != null) _playerMining.NotifyInventoryFull();
                    _state = DropState.Idle;
                    transform.localScale = _initialScale;
                    if (groundHalo != null) groundHalo.gameObject.SetActive(true);
                    return;
                }

                if (collectedNow < qty)
                {
                    // Partial stack collected — keep exact remainder alive on the ground with ZERO loss!
                    amount = qty - collectedNow;
                    if (_playerMining != null)
                    {
                        _playerMining.OnDropPickedUp(resourceType, collectedNow);
                        _playerMining.NotifyInventoryFull();
                    }
                    _state = DropState.Idle;
                    transform.localScale = _initialScale;
                    if (groundHalo != null) groundHalo.gameObject.SetActive(true);
                    return;
                }
            }

            if (_playerMining != null)
            {
                _playerMining.OnDropPickedUp(resourceType, collectedNow);
            }

            Destroy(gameObject);
        }

        private void UpdateHaloGroundPos()
        {
            if (groundHalo == null) return;
            groundHalo.position = new Vector3(transform.position.x, _groundY + 0.06f, transform.position.z);
            groundHalo.rotation = Quaternion.Euler(90f, 0f, 0f);
            float pulse = 1f + Mathf.Sin(_bobPhase * 1.4f) * 0.10f;
            groundHalo.localScale = new Vector3(0.68f * pulse, 0.68f * pulse, 1f);
        }
    }
}
