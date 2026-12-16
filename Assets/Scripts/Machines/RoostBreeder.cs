using System;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Chickens/Roost Breeder (cost: 20 Wood + 10 IronIngot):
    /// Consumes 10 FE/t for 8.0 seconds (40 ticks on FactoryTickManager) to crossbreed 2 parent chickens
    /// into a higher-tier resource chicken (keeping both parents!):
    /// - ChickenWood + ChickenStone   -> ChickenCoal
    /// - ChickenStone + ChickenCoal   -> ChickenCopper
    /// - ChickenCoal + ChickenCopper  -> ChickenIron
    /// - ChickenCopper + ChickenIron  -> ChickenDiamond
    /// </summary>
    public class RoostBreeder : MonoBehaviour, IFactoryTickable, IEnergyContainer, IItemContainer
    {
        public const float FE_PER_TICK = 10f;
        public const float BREED_DURATION = 8.0f;
        public const int MAX_OFFSPRING_STACK = 10;

        public float energyCapacity = 2000f;

        public float EnergyStored { get; private set; }
        public float EnergyCapacity => energyCapacity;
        public bool CanReceiveEnergy => EnergyStored < energyCapacity - 0.01f;
        public bool CanExtractEnergy => false;

        public bool HasParentA { get; private set; }
        public ResourceType ParentA { get; private set; } = ResourceType.ChickenWood;
        public bool HasParentB { get; private set; }
        public ResourceType ParentB { get; private set; } = ResourceType.ChickenStone;

        [Header("8 Cel-Shaded 3D Chicken Models (0:Wood, 1:Stone, 2:Coal, 3:Copper, 4:Iron, 5:Diamond, 6:Gravel, 7:Sand)")]
        public GameObject[] chickenModelPrefabs;
        public Transform chickenAnchor1;
        public Transform chickenAnchor2;
        public Vector3 parentAOffset = new Vector3(-0.45f, 0.15f, 0f);
        public Vector3 parentBOffset = new Vector3( 0.45f, 0.15f, 0f);
        public float chickenVisualScale = 0.78f;
        private GameObject _visualA;
        private GameObject _visualB;

        public Transform ActiveVisualA => _visualA != null ? _visualA.transform : null;
        public Transform ActiveVisualB => _visualB != null ? _visualB.transform : null;

        public bool HasOffspring => OffspringCount > 0;
        public ResourceType OffspringType { get; private set; } = ResourceType.ChickenCoal;
        public int OffspringCount { get; private set; }

        public float BreedProgress { get; private set; }
        public float BreedProgressNormalized => Mathf.Clamp01(BreedProgress / BREED_DURATION);

        public event Action OnBreederChanged;

        private void Awake()
        {
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.65f, 0f);
            col.size = new Vector3(1.84f, 1.32f, 1.24f);
            gameObject.layer = 0;
            NetworkNodeComponent.EnsureOn(gameObject);
            EnsureAnchors();
            RefreshChickenVisuals();
        }

        private void EnsureAnchors()
        {
            chickenAnchor1 = EnsureSingleAnchor(chickenAnchor1, "ChickenAnchor_1", parentAOffset);
            chickenAnchor2 = EnsureSingleAnchor(chickenAnchor2, "ChickenAnchor_2", parentBOffset);
        }

        private Transform EnsureSingleAnchor(Transform current, string anchorName, Vector3 localPos)
        {
            if (current == null)
            {
                Transform existing = transform.Find(anchorName);
                if (existing != null)
                {
                    current = existing;
                }
                else
                {
                    var go = new GameObject(anchorName);
                    go.transform.SetParent(transform, false);
                    current = go.transform;
                }
            }
            current.localPosition = localPos;
            current.localRotation = Quaternion.identity;
            current.localScale = Vector3.one;
            return current;
        }

        private void OnEnable() => FactoryTickManager.Register(this);
        private void OnDisable() => FactoryTickManager.Unregister(this);

        public string GetInteractionPrompt()
        {
            int pct = Mathf.RoundToInt(BreedProgressNormalized * 100f);
            return $"Éleveur ({Mathf.RoundToInt(EnergyStored)} FE • Éclosion {pct}%) [F / Clic]";
        }

        public static bool TryGetCrossbreedResult(ResourceType a, ResourceType b, out ResourceType offspring)
        {
            offspring = ResourceType.ChickenCoal;
            if ((a == ResourceType.ChickenWood && b == ResourceType.ChickenStone) ||
                (a == ResourceType.ChickenStone && b == ResourceType.ChickenWood))
            { offspring = ResourceType.ChickenCoal; return true; }

            if ((a == ResourceType.ChickenStone && b == ResourceType.ChickenCoal) ||
                (a == ResourceType.ChickenCoal && b == ResourceType.ChickenStone))
            { offspring = ResourceType.ChickenCopper; return true; }

            if ((a == ResourceType.ChickenCoal && b == ResourceType.ChickenCopper) ||
                (a == ResourceType.ChickenCopper && b == ResourceType.ChickenCoal))
            { offspring = ResourceType.ChickenIron; return true; }

            if ((a == ResourceType.ChickenCopper && b == ResourceType.ChickenIron) ||
                (a == ResourceType.ChickenIron && b == ResourceType.ChickenCopper))
            { offspring = ResourceType.ChickenDiamond; return true; }

            // Same-tier breeding duplicates the chicken!
            if (a == b && ResourceNode.IsChicken(a))
            { offspring = a; return true; }

            return false;
        }

        public void OnFactoryTick(float tickDelta)
        {
            if (!HasParentA || !HasParentB || !TryGetCrossbreedResult(ParentA, ParentB, out ResourceType result))
            {
                if (BreedProgress > 0f) { BreedProgress = 0f; OnBreederChanged?.Invoke(); }
                return;
            }

            if (OffspringCount >= MAX_OFFSPRING_STACK || (OffspringCount > 0 && OffspringType != result))
                return;

            if (EnergyStored < FE_PER_TICK)
                return;

            EnergyStored -= FE_PER_TICK;
            BreedProgress += tickDelta;

            if (BreedProgress >= BREED_DURATION - 0.001f)
            {
                BreedProgress = 0f;
                OffspringType = result;
                OffspringCount++;
                SaveSystem.RequestImmediateSave();
            }
            OnBreederChanged?.Invoke();
        }

        public float ReceiveEnergy(float amount)
        {
            if (amount <= 0f || EnergyStored >= energyCapacity) return 0f;
            float add = Mathf.Min(amount, energyCapacity - EnergyStored);
            EnergyStored += add;
            OnBreederChanged?.Invoke();
            return add;
        }

        public float ExtractEnergy(float maxAmount) => 0f;

        public bool InsertParent(ResourceType chickenType)
        {
            if (!ResourceNode.IsChicken(chickenType)) return false;
            if (!HasParentA) { HasParentA = true; ParentA = chickenType; }
            else if (!HasParentB) { HasParentB = true; ParentB = chickenType; }
            else return false;

            BreedProgress = 0f;
            RefreshChickenVisuals();
            OnBreederChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public bool SetParentA(ResourceType chickenType)
        {
            if (!ResourceNode.IsChicken(chickenType) || HasParentA) return false;
            HasParentA = true;
            ParentA = chickenType;
            BreedProgress = 0f;
            RefreshChickenVisuals();
            OnBreederChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public bool SetParentB(ResourceType chickenType)
        {
            if (!ResourceNode.IsChicken(chickenType) || HasParentB) return false;
            HasParentB = true;
            ParentB = chickenType;
            BreedProgress = 0f;
            RefreshChickenVisuals();
            OnBreederChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public bool RemoveParentA(out ResourceType t)
        {
            t = ParentA;
            if (!HasParentA) return false;
            HasParentA = false; BreedProgress = 0f;
            RefreshChickenVisuals();
            OnBreederChanged?.Invoke(); SaveSystem.RequestImmediateSave();
            return true;
        }

        public bool RemoveParentB(out ResourceType t)
        {
            t = ParentB;
            if (!HasParentB) return false;
            HasParentB = false; BreedProgress = 0f;
            RefreshChickenVisuals();
            OnBreederChanged?.Invoke(); SaveSystem.RequestImmediateSave();
            return true;
        }

        public int CollectOffspring(int maxAmount, out ResourceType t)
        {
            t = OffspringType;
            if (maxAmount <= 0 || OffspringCount <= 0) return 0;
            int taken = Mathf.Min(OffspringCount, maxAmount);
            OffspringCount -= taken;
            OnBreederChanged?.Invoke(); SaveSystem.RequestImmediateSave();
            return taken;
        }

        public bool TryInsertItem(ResourceType type, int amount) => amount > 0 && InsertParent(type);
        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            extracted = CollectOffspring(maxAmount, out type);
            return extracted > 0;
        }

        public void RestoreState(float energy, bool hasA, ResourceType pA, bool hasB, ResourceType pB, ResourceType outType, int outCount, float progress)
        {
            EnergyStored = Mathf.Clamp(energy, 0f, energyCapacity);
            HasParentA = hasA && ResourceNode.IsChicken(pA);
            ParentA = HasParentA ? pA : ResourceType.ChickenWood;
            HasParentB = hasB && ResourceNode.IsChicken(pB);
            ParentB = HasParentB ? pB : ResourceType.ChickenStone;
            OffspringType = outType;
            OffspringCount = Mathf.Clamp(outCount, 0, MAX_OFFSPRING_STACK);
            BreedProgress = Mathf.Clamp(progress, 0f, BREED_DURATION);
            RefreshChickenVisuals();
            OnBreederChanged?.Invoke();
        }

        public void RefreshChickenVisuals()
        {
            EnsureAnchors();
            SwapVisual(ref _visualA, chickenAnchor1, HasParentA, ParentA, Quaternion.Euler(0f, 14f, 0f), "ParentA_Chicken3D");
            SwapVisual(ref _visualB, chickenAnchor2, HasParentB, ParentB, Quaternion.Euler(0f, -14f, 0f), "ParentB_Chicken3D");
        }

        private void SwapVisual(ref GameObject slot, Transform anchor, bool active, ResourceType type, Quaternion rot, string objName)
        {
            if (slot != null)
            {
                slot.SetActive(false);
                slot.transform.SetParent(null, false);
                Destroy(slot);
                slot = null;
            }
            if (anchor != null)
            {
                for (int i = anchor.childCount - 1; i >= 0; i--)
                {
                    var child = anchor.GetChild(i).gameObject;
                    child.SetActive(false);
                    child.transform.SetParent(null, false);
                    Destroy(child);
                }
            }
            Transform legacy = transform.Find(objName);
            if (legacy != null)
            {
                legacy.gameObject.SetActive(false);
                legacy.SetParent(null, false);
                Destroy(legacy.gameObject);
            }

            if (!active || anchor == null || chickenModelPrefabs == null || chickenModelPrefabs.Length < 6) return;
            int idx = RoostSingle.GetChickenModelIndex(type);
            if (idx < 0 || idx >= chickenModelPrefabs.Length) idx = 0;
            GameObject prefab = chickenModelPrefabs[idx];
            if (prefab == null) return;
            slot = Instantiate(prefab, anchor);
            slot.name = objName;
            slot.transform.localPosition = Vector3.zero;
            slot.transform.localRotation = rot;
            slot.transform.localScale = Vector3.one * chickenVisualScale;
            foreach (var col in slot.GetComponentsInChildren<Collider>(true))
                Destroy(col);
        }
    }
}
