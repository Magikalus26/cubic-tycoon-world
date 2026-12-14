using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Handles Ghost Preview placement of Storage Chests aligned on terrain:
    /// - Translucent green (valid) / red (invalid: underwater or blocked) preview in front of player
    /// - Rotate with R or mobile PIVOTER button (45 deg steps)
    /// - Confirm with F / Left Click / mobile POSER button (deducts 10 Iron & spawns StorageChest)
    /// - Cancel with Escape / Right Click / mobile ANNULER button
    /// </summary>
    public class BuildPlacementController : MonoBehaviour
    {
        [Header("Core References")]
        public Camera playerCamera;
        public InventorySystem inventory;
        public PlayerMining playerMining;

        [Header("Prefabs & Costs")]
        public GameObject storageChestPrefab;
        public GameObject ghostVisualPrefab;
        [SerializeField] private int chestWoodCost = 10;
        [SerializeField] private float placementDistance = 3.8f;
        [SerializeField] private float waterElevation = 8.0f;

        [Header("Mobile Placement Action Bar UI")]
        public GameObject placementHudBar;
        public Button rotateButton;
        public Button confirmButton;
        public Button cancelButton;
        public Text placementHintText;

        public bool IsPlacing { get; private set; }
        public StorageChest LastPlacedChest { get; private set; }

        private GameObject _ghostInstance;
        private Renderer[] _ghostRenderers;
        private Material _validMat;
        private Material _invalidMat;
        private float _yawAngle;
        private bool _canPlaceHere;
        private Vector3 _currentPlacementPos;
        private AudioSource _audioSource;
        private AudioClip _placeClip;

        private void Awake()
        {
            if (playerCamera == null) playerCamera = Camera.main;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();

            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.65f;
            _placeClip = CreateBuildThudClip();

            _validMat = CreateGhostMaterial(new Color(0.18f, 0.95f, 0.42f, 0.52f));
            _invalidMat = CreateGhostMaterial(new Color(0.98f, 0.22f, 0.22f, 0.52f));
        }

        private void Start()
        {
            if (rotateButton != null) rotateButton.onClick.AddListener(RotateGhost);
            if (confirmButton != null) confirmButton.onClick.AddListener(() => TryConfirmPlacement());
            if (cancelButton != null) cancelButton.onClick.AddListener(CancelPlacement);
            if (placementHudBar != null) placementHudBar.SetActive(false);
        }

        private void Update()
        {
            if (!IsPlacing) return;

            UpdateGhostPose();

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.rKey.wasPressedThisFrame) RotateGhost();
                else if (kb.fKey.wasPressedThisFrame) TryConfirmPlacement();
                else if (kb.escapeKey.wasPressedThisFrame) CancelPlacement();
            }

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame)
                {
                    CancelPlacement();
                }
                else if (mouse.leftButton.wasPressedThisFrame)
                {
                    if (!IsPointerOverPlacementUI(mouse.position.ReadValue()))
                    {
                        TryConfirmPlacement();
                    }
                }
            }
        }

        public bool BeginChestPlacement()
        {
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (inventory == null || !inventory.HasResources(BuildMenuManager.PetitCoffreCosts))
                return false;

            SkillTreeManager.CloseAllMenusExcept(null);
            IsPlacing = true;
            _yawAngle = playerCamera != null ? Mathf.Round(playerCamera.transform.eulerAngles.y / 45f) * 45f : 0f;

            if (_ghostInstance == null && ghostVisualPrefab != null)
            {
                _ghostInstance = Instantiate(ghostVisualPrefab);
                _ghostInstance.name = "Chest_GhostPreview";
                var cols = _ghostInstance.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) Destroy(cols[i]);
                _ghostRenderers = _ghostInstance.GetComponentsInChildren<Renderer>(true);
                foreach (var r in _ghostRenderers)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
            }

            if (_ghostInstance != null) _ghostInstance.SetActive(true);
            if (placementHudBar != null) placementHudBar.SetActive(true);
            UpdateGhostPose();
            return true;
        }

        public void RotateGhost()
        {
            _yawAngle = (_yawAngle + 45f) % 360f;
            if (_ghostInstance != null)
                _ghostInstance.transform.rotation = Quaternion.Euler(0f, _yawAngle, 0f);
        }

        public void CancelPlacement()
        {
            IsPlacing = false;
            if (_ghostInstance != null) _ghostInstance.SetActive(false);
            if (placementHudBar != null) placementHudBar.SetActive(false);
        }

        public bool TryConfirmPlacement()
        {
            if (!IsPlacing) return false;
            UpdateGhostPose();
            if (!_canPlaceHere)
            {
                if (playerMining != null) playerMining.ShowExternalToast("Zone bloquée ou sous l'eau !", new Color(1f, 0.35f, 0.28f));
                return false;
            }
            if (inventory == null || !inventory.ConsumeResources(BuildMenuManager.PetitCoffreCosts))
            {
                if (playerMining != null) playerMining.ShowExternalToast($"Il faut {chestWoodCost} Bois !", new Color(1f, 0.35f, 0.28f));
                CancelPlacement();
                return false;
            }

            GameObject placed = Instantiate(storageChestPrefab, _currentPlacementPos, Quaternion.Euler(0f, _yawAngle, 0f));
            placed.name = "StorageChest_Placed";
            LastPlacedChest = placed.GetComponent<StorageChest>();

            if (_audioSource != null && _placeClip != null)
                _audioSource.PlayOneShot(_placeClip, 0.8f);

            SpawnBuildDust(_currentPlacementPos);

            if (playerMining != null)
                playerMining.ShowExternalToast("Petit Coffre posé ! (6 slots)", new Color(0.45f, 1.0f, 0.55f));

            CancelPlacement();
            return true;
        }

        private void UpdateGhostPose()
        {
            if (playerCamera == null) return;

            Vector3 camPos = playerCamera.transform.position;
            Vector3 flatFwd = playerCamera.transform.forward;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            Vector3 targetXZ = camPos + flatFwd * placementDistance;
            Terrain terrain = Terrain.activeTerrain;
            float groundY = terrain != null
                ? terrain.SampleHeight(targetXZ) + terrain.transform.position.y
                : camPos.y - 1.7f;

            _currentPlacementPos = new Vector3(targetXZ.x, groundY, targetXZ.z);

            // Validate: above water & no overlap with other chests / mineables / player
            bool aboveWater = groundY >= waterElevation + 0.35f;
            bool clear = true;
            Collider[] overlaps = Physics.OverlapBox(_currentPlacementPos + Vector3.up * 0.55f, new Vector3(0.55f, 0.42f, 0.42f), Quaternion.Euler(0f, _yawAngle, 0f), ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < overlaps.Length; i++)
            {
                var c = overlaps[i];
                if (c == null || c is TerrainCollider) continue;
                if (c.GetComponentInParent<PlayerFPSController>() != null) { clear = false; break; }
                if (c.GetComponentInParent<StorageChest>() != null || c.GetComponentInParent<ResourceNode>() != null)
                {
                    clear = false;
                    break;
                }
            }

            _canPlaceHere = aboveWater && clear && inventory != null && inventory.HasResources(BuildMenuManager.PetitCoffreCosts);

            if (_ghostInstance != null)
            {
                _ghostInstance.transform.position = _currentPlacementPos;
                _ghostInstance.transform.rotation = Quaternion.Euler(0f, _yawAngle, 0f);
                Material mat = _canPlaceHere ? _validMat : _invalidMat;
                if (_ghostRenderers != null && mat != null)
                {
                    for (int i = 0; i < _ghostRenderers.Length; i++)
                    {
                        var r = _ghostRenderers[i];
                        if (r == null) continue;
                        var mats = r.sharedMaterials;
                        for (int m = 0; m < mats.Length; m++) mats[m] = mat;
                        r.sharedMaterials = mats;
                    }
                }
            }

            if (placementHintText != null)
            {
                placementHintText.text = _canPlaceHere
                    ? "POSER COFFRE : [F / Clic]  •  PIVOTER : [R]  •  ANNULER : [Échap]"
                    : "Emplacement invalide (eau ou obstacle)";
                placementHintText.color = _canPlaceHere ? Color.white : new Color(1f, 0.45f, 0.40f);
            }
        }

        private bool IsPointerOverPlacementUI(Vector2 pos)
        {
            if (EventSystem.current == null) return false;
            var ped = new PointerEventData(EventSystem.current) { position = pos };
            var results = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(ped, results);
            for (int i = 0; i < results.Count; i++)
            {
                var go = results[i].gameObject;
                if (go == null || go.GetComponent<TouchLookArea>() != null) continue;
                if (go.GetComponentInParent<Button>() != null || go.GetComponentInParent<VirtualJoystick>() != null)
                    return true;
            }
            return false;
        }

        private static Material CreateGhostMaterial(Color tint)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Sprites/Default");
            var m = new Material(s);
            m.color = tint;
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f); // Transparent
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
            return m;
        }

        private static void SpawnBuildDust(Vector3 pos)
        {
            var go = new GameObject("BuildDustBurst");
            go.transform.position = pos + Vector3.up * 0.35f;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.4f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 3.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.16f);
            main.gravityModifier = 1.1f;
            main.startColor = new Color(0.85f, 0.72f, 0.48f, 1f);
            var em = ps.emission; em.enabled = false;
            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            GameObject c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            psr.mesh = c.GetComponent<MeshFilter>().sharedMesh;
            Destroy(c);
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            Shader u = Shader.Find("Universal Render Pipeline/Unlit");
            if (u != null) { var mat = new Material(u); mat.color = new Color(0.85f, 0.72f, 0.48f, 1f); psr.sharedMaterial = mat; }
            ps.Emit(16);
            Destroy(go, 1.0f);
        }

        private static AudioClip CreateBuildThudClip()
        {
            const int sr = 22050;
            int len = Mathf.RoundToInt(sr * 0.18f);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 22f);
                float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(135f, 55f, t / 0.18f) * t);
                float click = Mathf.Sin(2f * Mathf.PI * 520f * t) * Mathf.Exp(-t * 55f) * 0.35f;
                data[i] = (thud * 0.65f + click) * env * 0.55f;
            }
            var clip = AudioClip.Create("BuildThud", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
