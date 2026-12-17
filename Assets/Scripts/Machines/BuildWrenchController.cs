using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace CubicTycoon
{
    /// <summary>
    /// Modular Architectural Construction Controller driven by BuildWrench (60 FPS on iPhone 16e Safari WebGL):
    /// - Rectangular dynamic Floor dragging (N x M Wood/Stone tiles on 1m x 1m grid, auto-capped to affordable resources)
    /// - Linear dynamic Wall dragging (cardinal X or Z wall runs with seamless corner snapping)
    /// - Smart In-Wall Carving: aiming at any existing Wall with Door / DoorFrame / WindowFrame aligns automatically
    ///   and replaces that wall segment directly (refunding the replaced wall's materials!)
    /// - Zero-GC pooled green/red translucent ghost previews & first-person BuildWrench viewmodel.
    /// </summary>
    public class BuildWrenchController : MonoBehaviour
    {
        public const float GRID_SIZE = 1.0f;
        public const float MAX_AIM_DISTANCE = 14.0f;
        public const int MAX_GHOST_POOL = 64;
        public const int MAX_FLOOR_SIDE = 8;
        public const int MAX_WALL_LEN = 16;

        public static BuildWrenchController Instance { get; private set; }

        [Header("Core References")]
        public Camera playerCamera;
        public InventorySystem inventory;
        public PlayerMining playerMining;

        [Header("7 Modular Piece Prefabs (0:FloorWood, 1:FloorStone, 2:WallWood, 3:WallStone, 4:DoorFrame, 5:Door, 6:WindowFrame)")]
        public GameObject[] modularPiecePrefabs;

        [Header("FPS Tool Viewmodel")]
        public GameObject buildWrenchViewmodelPrefab;

        public ModularPieceKind SelectedKind { get; private set; } = ModularPieceKind.FloorWood;
        public bool IsHoldingBuildWrench { get; private set; }
        public bool IsDraggingStretch { get; private set; }
        public float ManualYawDeg { get; private set; }
        public ModularBuildingPiece AimedWallForOpening { get; private set; }

        public int PreviewTotalCount { get; private set; }
        public int PreviewAffordableCount { get; private set; }
        public int PreviewDimA { get; private set; }
        public int PreviewDimB { get; private set; }
        public string LiveCostSummary { get; private set; } = "";
        public bool PreviewIsFullyAffordable => PreviewTotalCount > 0 && PreviewAffordableCount >= PreviewTotalCount;
        public bool PreviewCanPlaceAny => PreviewTotalCount > 0 && PreviewAffordableCount > 0;

        public event Action OnBuildWrenchStateChanged;

        private struct PreviewCell
        {
            public Vector3 worldPos;
            public float rotY;
            public ModularBuildingPiece wallToReplace;
        }

        private readonly List<PreviewCell> _previewCells = new List<PreviewCell>(MAX_GHOST_POOL);
        private readonly List<GameObject> _ghostPool = new List<GameObject>(MAX_GHOST_POOL);
        private readonly List<Renderer> _ghostRenderers = new List<Renderer>(MAX_GHOST_POOL);

        private Material _ghostGreenMat;
        private Material _ghostRedMat;
        private Transform _ghostRoot;
        private GameObject _viewmodelInstance;

        private Vector3Int _dragStartCell;
        private Vector3Int _dragEndCell;
        private float _dragBaseY;
        private bool _wasHolding;
        private bool _touchHoldingBuildBtn;
        private AudioSource _audioSource;
        private static AudioClip _placeBuildClip;

        public static BuildWrenchController EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<BuildWrenchController>(FindObjectsInactive.Include);
            if (Instance != null) return Instance;
            var go = new GameObject("BuildWrenchController");
            Instance = go.AddComponent<BuildWrenchController>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            ResolveReferences();
            InitGhostPool();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_ghostRoot != null) Destroy(_ghostRoot.gameObject);
            if (_viewmodelInstance != null) Destroy(_viewmodelInstance);
        }

        private void ResolveReferences()
        {
            if (playerCamera == null) playerCamera = Camera.main;
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>(FindObjectsInactive.Include);
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>(FindObjectsInactive.Include);
            if (_audioSource == null)
            {
                _audioSource = GetComponent<AudioSource>();
                if (_audioSource == null) _audioSource = gameObject.AddComponent<AudioSource>();
                _audioSource.playOnAwake = false;
                _audioSource.spatialBlend = 0f;
            }
        }

        private void InitGhostPool()
        {
            if (_ghostRoot != null) return;
            var rootGo = new GameObject("_BuildWrenchGhostPool");
            _ghostRoot = rootGo.transform;

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _ghostGreenMat = MakeGhostMat(unlit, new Color(0.16f, 0.95f, 0.44f, 0.46f));
            _ghostRedMat   = MakeGhostMat(unlit, new Color(0.98f, 0.22f, 0.22f, 0.48f));

            for (int i = 0; i < MAX_GHOST_POOL; i++)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                c.name = $"GhostCell_{i}";
                c.transform.SetParent(_ghostRoot, false);
                var col = c.GetComponent<Collider>();
                if (col != null) Destroy(col);
                var r = c.GetComponent<Renderer>();
                r.sharedMaterial = _ghostGreenMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                c.SetActive(false);
                _ghostPool.Add(c);
                _ghostRenderers.Add(r);
            }
        }

        private static Material MakeGhostMat(Shader sh, Color col)
        {
            var m = new Material(sh);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent + 15;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            return m;
        }

        public void SetSelectedKind(ModularPieceKind kind)
        {
            if (SelectedKind == kind) return;
            SelectedKind = kind;
            CancelStretch();
            OnBuildWrenchStateChanged?.Invoke();
        }

        public void RotatePreview90()
        {
            ManualYawDeg = (ManualYawDeg + 90f) % 360f;
            OnBuildWrenchStateChanged?.Invoke();
        }

        public void CancelStretch()
        {
            IsDraggingStretch = false;
            _touchHoldingBuildBtn = false;
            HideAllGhosts();
            OnBuildWrenchStateChanged?.Invoke();
        }

        public void OnTouchBuildDown()
        {
            if (!IsHoldingBuildWrench) return;
            _touchHoldingBuildBtn = true;
            BeginBuildGesture();
        }

        public void OnTouchBuildUp()
        {
            if (!_touchHoldingBuildBtn) return;
            _touchHoldingBuildBtn = false;
            CompleteBuildGesture();
        }

        private void Update()
        {
            ResolveReferences();

            bool blocked = SkillTreeManager.IsAnyMenuOpen || MainMenuController.IsBlockingGameplay ||
                           (BuildPlacementController.FindAnyObjectByType<BuildPlacementController>() is BuildPlacementController bpc && bpc.IsPlacing);

            bool holdingNow = !blocked && inventory != null && !inventory.IsPickaxeEquipped &&
                              inventory.TryGetHeldItem(out ResourceType held) && held == ResourceType.BuildWrench;
            IsHoldingBuildWrench = holdingNow;

            if (holdingNow != _wasHolding)
            {
                _wasHolding = holdingNow;
                if (!holdingNow) CancelStretch();
                UpdateViewmodelVisibility(holdingNow);
                BuildWrenchHUD.EnsureInstance();
                OnBuildWrenchStateChanged?.Invoke();
            }

            if (!holdingNow)
            {
                HideAllGhosts();
                return;
            }

            // Keyboard shortcuts (PC / Bluetooth keyboard)
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.rKey.wasPressedThisFrame) RotatePreview90();
                if (kb.escapeKey.wasPressedThisFrame && IsDraggingStretch) CancelStretch();
            }

            var mouse = Mouse.current;
            if (mouse != null && !IsPointerOverUI())
            {
                if (mouse.rightButton.wasPressedThisFrame && IsDraggingStretch)
                    CancelStretch();

                if (mouse.leftButton.wasPressedThisFrame)
                    BeginBuildGesture();
                else if (mouse.leftButton.wasReleasedThisFrame && IsDraggingStretch)
                    CompleteBuildGesture();
            }

            UpdateLivePreview();
        }

        private void UpdateViewmodelVisibility(bool show)
        {
            if (playerCamera == null) return;
            if (show && _viewmodelInstance == null && buildWrenchViewmodelPrefab != null)
            {
                _viewmodelInstance = Instantiate(buildWrenchViewmodelPrefab, playerCamera.transform);
                _viewmodelInstance.name = "BuildWrench_Viewmodel";
                _viewmodelInstance.transform.localPosition = new Vector3(0.40f, -0.34f, 0.56f);
                _viewmodelInstance.transform.localRotation = Quaternion.Euler(22f, -24f, 10f);
                _viewmodelInstance.transform.localScale = Vector3.one * 0.52f;
                foreach (var c in _viewmodelInstance.GetComponentsInChildren<Collider>(true)) Destroy(c);
            }
            if (_viewmodelInstance != null)
                _viewmodelInstance.SetActive(show);
        }

        private static bool IsPointerOverUI()
        {
            if (EventSystem.current == null) return false;
            return EventSystem.current.IsPointerOverGameObject();
        }

        // =====================================================================
        // LIVE AIM RAYCASTING & DYNAMIC PREVIEW COMPUTATION
        // =====================================================================
        private bool SampleAimPoint(out Vector3 worldPoint, out ModularBuildingPiece hitPiece, out Vector3 hitNormal)
        {
            worldPoint = Vector3.zero;
            hitPiece = null;
            hitNormal = Vector3.up;
            if (playerCamera == null) return false;

            Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
            if (Physics.Raycast(ray, out RaycastHit hit, MAX_AIM_DISTANCE, ~0, QueryTriggerInteraction.Ignore))
            {
                worldPoint = hit.point;
                hitNormal = hit.normal;
                hitPiece = hit.collider != null ? hit.collider.GetComponentInParent<ModularBuildingPiece>() : null;
                return true;
            }

            // Fallback plane at player's feet height if aiming into air
            float planeY = playerMining != null ? playerMining.transform.position.y : playerCamera.transform.position.y - 1.6f;
            if (Mathf.Abs(ray.direction.y) > 0.05f)
            {
                float t = (planeY - ray.origin.y) / ray.direction.y;
                if (t > 1.0f && t <= MAX_AIM_DISTANCE)
                {
                    worldPoint = ray.origin + ray.direction * t;
                    return true;
                }
            }
            worldPoint = ray.origin + ray.direction * 5.0f;
            return true;
        }

        private float ResolveGroundOrFloorY(Vector3 xzPos, bool forWallOrOpening)
        {
            // Check if a Modular Floor sits at this grid cell so walls/openings & adjacent floors snap cleanly!
            float gx = Mathf.Round(xzPos.x);
            float gz = Mathf.Round(xzPos.z);
            var pieces = ModularBuildingPiece.ActivePieces;
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                if (p == null || !p.IsFloor) continue;
                if (Mathf.Abs(p.transform.position.x - gx) < 0.35f && Mathf.Abs(p.transform.position.z - gz) < 0.35f)
                    return forWallOrOpening ? (p.transform.position.y + 0.16f) : p.transform.position.y;
            }

            // Otherwise sample terrain surface cleanly
            if (Physics.Raycast(new Vector3(gx, xzPos.y + 30f, gz), Vector3.down, out RaycastHit h, 80f, ~0, QueryTriggerInteraction.Ignore))
                return h.point.y;
            float terrainY = PlayerFPSController.SampleTerrainSurfaceY(gx, gz, out bool ok);
            return ok ? terrainY : xzPos.y;
        }

        private bool IsOpeningKind(ModularPieceKind k) =>
            k == ModularPieceKind.Door || k == ModularPieceKind.DoorFrame || k == ModularPieceKind.WindowFrame;

        private bool IsFloorKind(ModularPieceKind k) =>
            k == ModularPieceKind.FloorWood || k == ModularPieceKind.FloorStone;

        private void BeginBuildGesture()
        {
            if (!SampleAimPoint(out Vector3 pt, out ModularBuildingPiece hitPiece, out _))
                return;

            // Openings (Door / DoorFrame / WindowFrame) place immediately on single press/tap!
            if (IsOpeningKind(SelectedKind))
            {
                UpdateLivePreview();
                CommitCurrentPreview();
                return;
            }

            // Floors & Walls begin dynamic drag stretch!
            float baseY = hitPiece != null && hitPiece.IsFloor
                ? (IsFloorKind(SelectedKind) ? hitPiece.transform.position.y : hitPiece.transform.position.y + 0.16f)
                : ResolveGroundOrFloorY(pt, !IsFloorKind(SelectedKind));

            _dragStartCell = new Vector3Int(Mathf.RoundToInt(pt.x), 0, Mathf.RoundToInt(pt.z));
            _dragEndCell = _dragStartCell;
            _dragBaseY = baseY;
            IsDraggingStretch = true;
            UpdateLivePreview();
            OnBuildWrenchStateChanged?.Invoke();
        }

        private void CompleteBuildGesture()
        {
            if (!IsDraggingStretch) return;
            UpdateLivePreview();
            CommitCurrentPreview();
            IsDraggingStretch = false;
            OnBuildWrenchStateChanged?.Invoke();
        }

        private void UpdateLivePreview()
        {
            _previewCells.Clear();
            AimedWallForOpening = null;

            if (!SampleAimPoint(out Vector3 aimPt, out ModularBuildingPiece hitPiece, out _))
            {
                HideAllGhosts();
                return;
            }

            if (IsOpeningKind(SelectedKind))
            {
                // Smart In-Wall Carving: snap straight into an aimed wall segment!
                if (hitPiece != null && hitPiece.IsWall)
                {
                    AimedWallForOpening = hitPiece;
                    _previewCells.Add(new PreviewCell
                    {
                        worldPos = hitPiece.transform.position,
                        rotY = hitPiece.transform.eulerAngles.y,
                        wallToReplace = hitPiece
                    });
                }
                else
                {
                    float gx = Mathf.Round(aimPt.x);
                    float gz = Mathf.Round(aimPt.z);
                    float gy = hitPiece != null && hitPiece.IsFloor ? hitPiece.transform.position.y + 0.16f : ResolveGroundOrFloorY(aimPt, true);
                    _previewCells.Add(new PreviewCell { worldPos = new Vector3(gx, gy, gz), rotY = ManualYawDeg });
                }
                PreviewDimA = 1;
                PreviewDimB = 1;
            }
            else if (IsFloorKind(SelectedKind))
            {
                Vector3Int endCell = new Vector3Int(Mathf.RoundToInt(aimPt.x), 0, Mathf.RoundToInt(aimPt.z));
                Vector3Int startCell = IsDraggingStretch ? _dragStartCell : endCell;
                float y = IsDraggingStretch ? _dragBaseY : (hitPiece != null && hitPiece.IsFloor ? hitPiece.transform.position.y : ResolveGroundOrFloorY(aimPt, false));

                int dx = Mathf.Clamp(endCell.x - startCell.x, -(MAX_FLOOR_SIDE - 1), MAX_FLOOR_SIDE - 1);
                int dz = Mathf.Clamp(endCell.z - startCell.z, -(MAX_FLOOR_SIDE - 1), MAX_FLOOR_SIDE - 1);
                _dragEndCell = new Vector3Int(startCell.x + dx, 0, startCell.z + dz);

                int stepX = dx >= 0 ? 1 : -1;
                int stepZ = dz >= 0 ? 1 : -1;
                int countX = Mathf.Abs(dx) + 1;
                int countZ = Mathf.Abs(dz) + 1;
                PreviewDimA = countX;
                PreviewDimB = countZ;

                for (int ix = 0; ix < countX && _previewCells.Count < MAX_GHOST_POOL; ix++)
                {
                    for (int iz = 0; iz < countZ && _previewCells.Count < MAX_GHOST_POOL; iz++)
                    {
                        int cx = startCell.x + ix * stepX;
                        int cz = startCell.z + iz * stepZ;
                        _previewCells.Add(new PreviewCell { worldPos = new Vector3(cx, y, cz), rotY = 0f });
                    }
                }
            }
            else
            {
                // Linear Wall Stretch (WallWood / WallStone) along cardinal X or Z!
                Vector3Int endCell = new Vector3Int(Mathf.RoundToInt(aimPt.x), 0, Mathf.RoundToInt(aimPt.z));
                Vector3Int startCell = IsDraggingStretch ? _dragStartCell : endCell;
                float y = IsDraggingStretch ? _dragBaseY : (hitPiece != null && hitPiece.IsFloor ? hitPiece.transform.position.y + 0.16f : ResolveGroundOrFloorY(aimPt, true));

                int dx = endCell.x - startCell.x;
                int dz = endCell.z - startCell.z;
                bool alongX = !IsDraggingStretch
                    ? (Mathf.RoundToInt(ManualYawDeg / 90f) % 2 == 0)
                    : (Mathf.Abs(dx) >= Mathf.Abs(dz));

                int len = alongX ? Mathf.Clamp(Mathf.Abs(dx) + 1, 1, MAX_WALL_LEN) : Mathf.Clamp(Mathf.Abs(dz) + 1, 1, MAX_WALL_LEN);
                int step = alongX ? (dx >= 0 ? 1 : -1) : (dz >= 0 ? 1 : -1);
                float rotY = alongX ? 0f : 90f;
                PreviewDimA = len;
                PreviewDimB = 1;

                for (int i = 0; i < len && _previewCells.Count < MAX_GHOST_POOL; i++)
                {
                    int cx = alongX ? startCell.x + i * step : startCell.x;
                    int cz = alongX ? startCell.z : startCell.z + i * step;
                    _previewCells.Add(new PreviewCell { worldPos = new Vector3(cx, y, cz), rotY = rotY });
                }
            }

            PreviewTotalCount = _previewCells.Count;
            PreviewAffordableCount = ComputeMaxAffordableCount(SelectedKind, _previewCells);
            LiveCostSummary = FormatLiveCostSummary();
            RenderGhostPool();
        }

        private int ComputeMaxAffordableCount(ModularPieceKind kind, List<PreviewCell> cells)
        {
            if (inventory == null || cells.Count == 0) return 0;
            var unitCosts = ModularBuildingPiece.GetPieceCosts(kind);

            // Account for wall refund if replacing an existing wall with an opening!
            Dictionary<ResourceType, int> bonusRefund = null;
            if (cells.Count == 1 && cells[0].wallToReplace != null)
            {
                bonusRefund = new Dictionary<ResourceType, int>(2);
                var refList = ModularBuildingPiece.GetPieceCosts(cells[0].wallToReplace.pieceKind);
                for (int i = 0; i < refList.Count; i++)
                    bonusRefund[refList[i].resourceType] = bonusRefund.TryGetValue(refList[i].resourceType, out int cur) ? cur + refList[i].amount : refList[i].amount;
            }

            int maxPossible = cells.Count;
            for (int i = 0; i < unitCosts.Count; i++)
            {
                var c = unitCosts[i];
                if (c.amount <= 0) continue;
                int owned = inventory.GetResourceCount(c.resourceType);
                if (bonusRefund != null && bonusRefund.TryGetValue(c.resourceType, out int extra))
                    owned += extra;
                maxPossible = Mathf.Min(maxPossible, owned / c.amount);
            }
            return Mathf.Clamp(maxPossible, 0, cells.Count);
        }

        private string FormatLiveCostSummary()
        {
            var unitCosts = ModularBuildingPiece.GetPieceCosts(SelectedKind);
            int n = Mathf.Max(1, PreviewTotalCount);
            string shape = IsFloorKind(SelectedKind)
                ? $"{PreviewDimA}×{PreviewDimB} ({n})"
                : (IsOpeningKind(SelectedKind)
                    ? (AimedWallForOpening != null ? "DÉCOUPE MUR" : "POSE LIBRE")
                    : $"Mur ×{n}");

            string costStr = "";
            for (int i = 0; i < unitCosts.Count; i++)
            {
                var c = unitCosts[i];
                int req = c.amount * n;
                int owned = inventory != null ? inventory.GetResourceCount(c.resourceType) : 0;
                if (i > 0) costStr += " + ";
                costStr += $"{owned}/{req} {ResourceNode.GetMaterialDisplayName(c.resourceType)}";
            }
            return $"{ModularBuildingPiece.GetDisplayName(SelectedKind)} {shape} • {costStr}";
        }

        private void RenderGhostPool()
        {
            Vector3 ghostScale = IsFloorKind(SelectedKind)
                ? new Vector3(0.98f, 0.18f, 0.98f)
                : new Vector3(0.98f, 2.48f, 0.26f);
            float yOffset = IsFloorKind(SelectedKind) ? 0.09f : 1.24f;

            for (int i = 0; i < _ghostPool.Count; i++)
            {
                if (i < _previewCells.Count)
                {
                    var cell = _previewCells[i];
                    var go = _ghostPool[i];
                    go.SetActive(true);
                    go.transform.position = cell.worldPos + new Vector3(0f, yOffset, 0f);
                    go.transform.rotation = Quaternion.Euler(0f, cell.rotY, 0f);
                    go.transform.localScale = ghostScale;
                    _ghostRenderers[i].sharedMaterial = (i < PreviewAffordableCount) ? _ghostGreenMat : _ghostRedMat;
                }
                else if (_ghostPool[i].activeSelf)
                {
                    _ghostPool[i].SetActive(false);
                }
            }
        }

        private void HideAllGhosts()
        {
            for (int i = 0; i < _ghostPool.Count; i++)
                if (_ghostPool[i] != null && _ghostPool[i].activeSelf)
                    _ghostPool[i].SetActive(false);
        }

        private int CommitCurrentPreview()
        {
            int placed = PlaceCellsInternal(SelectedKind, _previewCells);
            HideAllGhosts();
            return placed;
        }

        // =====================================================================
        // PUBLIC PROGRAMMATIC API (USED BY BOTH LIVE CONTROLS & PLAY MODE TESTS)
        // =====================================================================
        public int PlaceFloorRect(ModularPieceKind floorKind, Vector3 startWorld, Vector3 endWorld)
        {
            if (!IsFloorKind(floorKind)) return 0;
            float baseY = ResolveGroundOrFloorY(startWorld, false);
            int sx = Mathf.RoundToInt(startWorld.x), sz = Mathf.RoundToInt(startWorld.z);
            int ex = Mathf.RoundToInt(endWorld.x),   ez = Mathf.RoundToInt(endWorld.z);
            int dx = Mathf.Clamp(ex - sx, -(MAX_FLOOR_SIDE - 1), MAX_FLOOR_SIDE - 1);
            int dz = Mathf.Clamp(ez - sz, -(MAX_FLOOR_SIDE - 1), MAX_FLOOR_SIDE - 1);
            int stepX = dx >= 0 ? 1 : -1;
            int stepZ = dz >= 0 ? 1 : -1;

            var cells = new List<PreviewCell>(64);
            for (int ix = 0; ix <= Mathf.Abs(dx); ix++)
                for (int iz = 0; iz <= Mathf.Abs(dz); iz++)
                    cells.Add(new PreviewCell { worldPos = new Vector3(sx + ix * stepX, baseY, sz + iz * stepZ), rotY = 0f });

            return PlaceCellsInternal(floorKind, cells);
        }

        public int PlaceWallLine(ModularPieceKind wallKind, Vector3 startWorld, Vector3 endWorld)
        {
            if (wallKind != ModularPieceKind.WallWood && wallKind != ModularPieceKind.WallStone) return 0;
            float baseY = ResolveGroundOrFloorY(startWorld, true);
            int sx = Mathf.RoundToInt(startWorld.x), sz = Mathf.RoundToInt(startWorld.z);
            int ex = Mathf.RoundToInt(endWorld.x),   ez = Mathf.RoundToInt(endWorld.z);
            int dx = ex - sx, dz = ez - sz;
            bool alongX = Mathf.Abs(dx) >= Mathf.Abs(dz);
            int len = alongX ? Mathf.Clamp(Mathf.Abs(dx) + 1, 1, MAX_WALL_LEN) : Mathf.Clamp(Mathf.Abs(dz) + 1, 1, MAX_WALL_LEN);
            int step = alongX ? (dx >= 0 ? 1 : -1) : (dz >= 0 ? 1 : -1);
            float rotY = alongX ? 0f : 90f;

            var cells = new List<PreviewCell>(len);
            for (int i = 0; i < len; i++)
                cells.Add(new PreviewCell
                {
                    worldPos = new Vector3(alongX ? sx + i * step : sx, baseY, alongX ? sz : sz + i * step),
                    rotY = rotY
                });

            return PlaceCellsInternal(wallKind, cells);
        }

        public ModularBuildingPiece InsertOpeningIntoWall(ModularBuildingPiece wall, ModularPieceKind openingKind)
        {
            if (wall == null || !wall.IsWall || !IsOpeningKind(openingKind)) return null;
            var cells = new List<PreviewCell>
            {
                new PreviewCell { worldPos = wall.transform.position, rotY = wall.transform.eulerAngles.y, wallToReplace = wall }
            };
            int placed = PlaceCellsInternal(openingKind, cells, out ModularBuildingPiece lastSpawned);
            return placed > 0 ? lastSpawned : null;
        }

        private int PlaceCellsInternal(ModularPieceKind kind, List<PreviewCell> cells)
        {
            return PlaceCellsInternal(kind, cells, out _);
        }

        private int PlaceCellsInternal(ModularPieceKind kind, List<PreviewCell> cells, out ModularBuildingPiece lastSpawned)
        {
            lastSpawned = null;
            ResolveReferences();
            if (inventory == null || modularPiecePrefabs == null || (int)kind >= modularPiecePrefabs.Length) return 0;
            GameObject prefab = modularPiecePrefabs[(int)kind];
            if (prefab == null || cells == null || cells.Count == 0) return 0;

            int affordable = ComputeMaxAffordableCount(kind, cells);
            if (affordable <= 0)
            {
                playerMining?.ShowExternalToast("Ressources insuffisantes !", new Color(1f, 0.36f, 0.28f));
                return 0;
            }

            var unitCosts = ModularBuildingPiece.GetPieceCosts(kind);
            int actuallyPlaced = 0;
            bool carvedWall = false;

            for (int i = 0; i < affordable; i++)
            {
                var cell = cells[i];

                // Skip duplicate floor/wall at exact same grid coordinate (unless intentionally carving a wall!)
                if (cell.wallToReplace == null && HasDuplicatePieceAt(kind, cell.worldPos, cell.rotY))
                    continue;

                // If carving an existing wall, refund its material FIRST so net cost works seamlessly!
                if (cell.wallToReplace != null)
                {
                    var refund = ModularBuildingPiece.GetPieceCosts(cell.wallToReplace.pieceKind);
                    for (int r = 0; r < refund.Count; r++)
                        inventory.TryAddResourcePartial(refund[r].resourceType, refund[r].amount);

                    cell.wallToReplace.gameObject.SetActive(false);
                    Destroy(cell.wallToReplace.gameObject);
                    carvedWall = true;
                }

                // Deduct exact unit cost
                for (int c = 0; c < unitCosts.Count; c++)
                    inventory.ConsumeResource(unitCosts[c].resourceType, unitCosts[c].amount);

                var spawned = Instantiate(prefab, cell.worldPos, Quaternion.Euler(0f, cell.rotY, 0f));
                spawned.name = $"Modular_{kind}";
                lastSpawned = spawned.GetComponent<ModularBuildingPiece>();
                actuallyPlaced++;
            }

            if (actuallyPlaced > 0)
            {
                Physics.SyncTransforms();
                PlayPlaceSfx();
                SaveSystem.RequestImmediateSave();
                string msg = carvedWall
                    ? $"{ModularBuildingPiece.GetDisplayName(kind)} inséré dans le mur !"
                    : $"{ModularBuildingPiece.GetDisplayName(kind)} ×{actuallyPlaced} posé !";
                playerMining?.ShowExternalToast(msg, new Color(0.32f, 0.96f, 0.64f));
            }
            return actuallyPlaced;
        }

        private bool HasDuplicatePieceAt(ModularPieceKind kind, Vector3 pos, float rotY)
        {
            bool isFl = IsFloorKind(kind);
            var list = ModularBuildingPiece.ActivePieces;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p == null) continue;
                if (isFl != p.IsFloor) continue;
                if (Vector3.SqrMagnitude(p.transform.position - pos) < 0.08f)
                {
                    if (isFl || Mathf.Abs(Mathf.DeltaAngle(p.transform.eulerAngles.y, rotY)) < 15f)
                        return true;
                }
            }
            return false;
        }

        private void PlayPlaceSfx()
        {
            if (_placeBuildClip == null)
            {
                const int sr = 22050;
                int len = Mathf.RoundToInt(sr * 0.10f);
                float[] data = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = (float)i / sr;
                    data[i] = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 110f, t / 0.10f) * t) * Mathf.Exp(-t * 36f) * 0.55f;
                }
                _placeBuildClip = AudioClip.Create("ModularPlaceSFX", len, 1, sr, false);
                _placeBuildClip.SetData(data, 0);
            }
            if (_audioSource != null) _audioSource.PlayOneShot(_placeBuildClip, 0.6f);
        }
    }
}
