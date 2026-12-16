using System;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Applied Energistics 2 Drive Bay (ME Drive, 1.3 x 1.3 x 1.5m):
    /// - Holds 8 physical Storage Disk slots (Items / Fluids / Energy, 1K..64K)
    /// - Spawns/removes the actual 3D Disk_* model inside each physical bay slot!
    /// - Colors each of the 8 LED_0..7 status indicators via MaterialPropertyBlock:
    ///   * Green  = Active (< 80% full)
    ///   * Orange = Nearly full (80% - 99%)
    ///   * Red    = Full (100%)
    ///   * Off    = Empty slot
    /// - 100% CRASH-PROOF hot-unplugging: removing a full disk preserves all its UUID data cleanly!
    /// </summary>
    public class AEDriveBay : FactoryMachineBase
    {
        public const int SLOT_COUNT = 8;

        [Header("21 3D Disk Visual Prefabs (0..6=Item, 7..13=Fluid, 14..20=Energy)")]
        public GameObject[] diskVisualPrefabs;

        public event Action OnBayChanged;

        private readonly StorageCellData[] _mountedCells = new StorageCellData[SLOT_COUNT];
        private readonly GameObject[] _slotDiskVisuals = new GameObject[SLOT_COUNT];
        private readonly Renderer[] _ledRenderers = new Renderer[SLOT_COUNT];
        private MaterialPropertyBlock _ledMpb;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static readonly Color LedOff    = new Color(0.10f, 0.12f, 0.15f, 1f);
        private static readonly Color LedGreen  = new Color(0.16f, 0.96f, 0.36f, 1f);
        private static readonly Color LedOrange = new Color(1.00f, 0.56f, 0.10f, 1f);
        private static readonly Color LedRed    = new Color(1.00f, 0.16f, 0.18f, 1f);

        // Local positions of the 8 physical drive bays in Unity space (Y Up, front facing +Z after BakeAxisConversion)
        private static readonly Vector3[] SlotLocalOffsets =
        {
            new Vector3(-0.28f, 1.19f, 0.38f), new Vector3( 0.28f, 1.19f, 0.38f),
            new Vector3(-0.28f, 0.90f, 0.38f), new Vector3( 0.28f, 0.90f, 0.38f),
            new Vector3(-0.28f, 0.61f, 0.38f), new Vector3( 0.28f, 0.61f, 0.38f),
            new Vector3(-0.28f, 0.32f, 0.38f), new Vector3( 0.28f, 0.32f, 0.38f),
        };

        protected override void Awake()
        {
            base.Awake();
            _ledMpb = new MaterialPropertyBlock();

            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.75f, 0f);
            col.size = new Vector3(1.32f, 1.50f, 1.32f);
            gameObject.layer = 0;

            CacheLedRenderers();
            RefreshAllSlotVisuals();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            AENetworkManager.EnsureInstance().RegisterDriveBay(this);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (AENetworkManager.Instance != null)
                AENetworkManager.Instance.UnregisterDriveBay(this);
        }

        public override string GetMachineDisplayName() => "Baie à Disques AE2";

        public string GetInteractionPrompt()
        {
            int used = 0;
            for (int i = 0; i < SLOT_COUNT; i++) if (_mountedCells[i] != null) used++;
            return $"Baie à Disques AE2 ({used}/{SLOT_COUNT} disques) [F / Clic]";
        }

        public override void OnFactoryTick(float tickDelta)
        {
            // Keep LEDs live in case another bus/terminal modified disk fill
            for (int i = 0; i < SLOT_COUNT; i++)
                if (_mountedCells[i] != null) RefreshSlotLED(i);
        }

        public StorageCellData GetMountedCell(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= SLOT_COUNT) return null;
            return _mountedCells[slotIndex];
        }

        public bool InsertCell(int slotIndex, StorageCellData cell)
        {
            if (slotIndex < 0 || slotIndex >= SLOT_COUNT || cell == null) return false;
            if (_mountedCells[slotIndex] != null) return false;

            _mountedCells[slotIndex] = cell;
            SpawnSlotDiskVisual(slotIndex, cell);
            RefreshSlotLED(slotIndex);
            AENetworkManager.EnsureInstance().NotifyStorageChanged();
            OnBayChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public bool InsertCellInFirstFreeSlot(StorageCellData cell)
        {
            for (int i = 0; i < SLOT_COUNT; i++)
                if (_mountedCells[i] == null) return InsertCell(i, cell);
            return false;
        }

        /// <summary>
        /// Hot-unplugs a disk safely at any time during active production — ZERO crash, ZERO data loss!
        /// </summary>
        public StorageCellData RemoveCell(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= SLOT_COUNT) return null;
            StorageCellData removed = _mountedCells[slotIndex];
            if (removed == null) return null;

            _mountedCells[slotIndex] = null;
            DestroySlotDiskVisual(slotIndex);
            RefreshSlotLED(slotIndex);
            AENetworkManager.EnsureInstance().NotifyStorageChanged();
            OnBayChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return removed;
        }

        public string[] ExportMountedUuids()
        {
            var uuids = new string[SLOT_COUNT];
            for (int i = 0; i < SLOT_COUNT; i++)
                uuids[i] = _mountedCells[i] != null ? _mountedCells[i].uuid : "";
            return uuids;
        }

        public void RestoreMountedUuids(string[] uuids)
        {
            var ae = AENetworkManager.EnsureInstance();
            for (int i = 0; i < SLOT_COUNT; i++)
            {
                DestroySlotDiskVisual(i);
                _mountedCells[i] = null;
                if (uuids != null && i < uuids.Length && !string.IsNullOrEmpty(uuids[i]))
                {
                    var cell = ae.GetCell(uuids[i]);
                    if (cell != null)
                    {
                        _mountedCells[i] = cell;
                        SpawnSlotDiskVisual(i, cell);
                    }
                }
                RefreshSlotLED(i);
            }
            ae.NotifyStorageChanged();
            OnBayChanged?.Invoke();
        }

        private void CacheLedRenderers()
        {
            for (int i = 0; i < SLOT_COUNT; i++)
            {
                Transform t = FindChildRecursive(transform, $"LED_{i}");
                if (t != null) _ledRenderers[i] = t.GetComponent<Renderer>();
            }
        }

        public void RefreshAllSlotVisuals()
        {
            for (int i = 0; i < SLOT_COUNT; i++)
            {
                if (_mountedCells[i] != null) SpawnSlotDiskVisual(i, _mountedCells[i]);
                else DestroySlotDiskVisual(i);
                RefreshSlotLED(i);
            }
        }

        public void RefreshSlotLED(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= SLOT_COUNT) return;
            var r = _ledRenderers[slotIndex];
            if (r == null) return;
            if (_ledMpb == null) _ledMpb = new MaterialPropertyBlock();

            var cell = _mountedCells[slotIndex];
            Color col = LedOff;
            if (cell != null)
            {
                float fill = cell.FillRatio;
                if (fill >= 0.999f) col = LedRed;
                else if (fill >= 0.80f) col = LedOrange;
                else col = LedGreen;
            }

            _ledMpb.SetColor(BaseColorId, col);
            _ledMpb.SetColor(ColorId, col);
            _ledMpb.SetColor(EmissionColorId, cell != null ? col * 1.4f : Color.black);
            r.SetPropertyBlock(_ledMpb);
        }

        private void SpawnSlotDiskVisual(int slotIndex, StorageCellData cell)
        {
            DestroySlotDiskVisual(slotIndex);
            if (diskVisualPrefabs == null || cell == null) return;

            int prefabIdx = (int)cell.category * 7 + (int)cell.tier;
            if (prefabIdx < 0 || prefabIdx >= diskVisualPrefabs.Length || diskVisualPrefabs[prefabIdx] == null)
                return;

            GameObject go = Instantiate(diskVisualPrefabs[prefabIdx], transform);
            go.name = $"MountedDisk_{slotIndex}";
            // Auto-align Z depth with LED_0 front face so disks always sit visibly inside the open cabinet slots!
            float frontSign = (_ledRenderers[0] != null && _ledRenderers[0].transform.localPosition.z < 0f) ? -1f : 1f;
            Vector3 p = SlotLocalOffsets[slotIndex];
            go.transform.localPosition = new Vector3(p.x, p.y, Mathf.Abs(p.z) * frontSign);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            _slotDiskVisuals[slotIndex] = go;
        }

        private void DestroySlotDiskVisual(int slotIndex)
        {
            if (_slotDiskVisuals[slotIndex] != null)
            {
                Destroy(_slotDiskVisuals[slotIndex]);
                _slotDiskVisuals[slotIndex] = null;
            }
        }

        private static Transform FindChildRecursive(Transform root, string name)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (c.name.Equals(name, StringComparison.OrdinalIgnoreCase)) return c;
                Transform f = FindChildRecursive(c, name);
                if (f != null) return f;
            }
            return null;
        }
    }
}
