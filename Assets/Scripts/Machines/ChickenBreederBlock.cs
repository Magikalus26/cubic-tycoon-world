using System;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Genetic Crossbreeding Pen (Nid de Reproduction — Tab Automatisation, 16 Wood + 8 Stone + 4 IronIngot):
    /// - 2 Parent Slots (ParentA, ParentB) displayed in 3D on Anchor_ParentA (-0.275m) & Anchor_ParentB (+0.275m) (0.55m apart, ZERO overlap!).
    /// - 1 Output Slot (extractable manually or via Laser_Node).
    /// - 10.0s cycle on FactoryTickManager (5 Hz) — optional Wood/Gravel bedding boosts speed to 7.0s.
    /// - Random Crossbreeding Table (the ONLY way to obtain Coal, Copper, Iron & Diamond chickens!):
    ///     * Stone + Gravel              -> 35% Coal | 35% Copper | 30% Iron
    ///     * Wood + Stone / Wood + Gravel -> 50% ParentA | 50% ParentB
    ///     * Identical (X + X)           -> 100% X
    ///     * Mineral A + Mineral B (Coal/Copper/Iron, A != B) -> 25% Diamond | 37.5% ParentA | 37.5% ParentB
    /// </summary>
    public class ChickenBreederBlock : FactoryMachineBase, IItemContainer
    {
        public const float BREED_DURATION = 10.0f;
        public const float BOOSTED_DURATION = 7.0f;
        public const int MAX_OFFSPRING_STACK = 16;
        public const int MAX_BEDDING_STACK = 40;

        [Header("9 Cel-Shaded 3D Chicken Models (0:Wood, 1:Stone, 2:Coal, 3:Copper, 4:Iron, 5:Diamond, 6:Gravel, 7:Sand, 8:Water)")]
        public GameObject[] chickenModelPrefabs;
        public Transform anchorParentA;
        public Transform anchorParentB;
        public float chickenVisualScale = 0.78f;

        public bool HasParentA { get; private set; }
        public ResourceType ParentA { get; private set; } = ResourceType.ChickenStone;
        public bool HasParentB { get; private set; }
        public ResourceType ParentB { get; private set; } = ResourceType.ChickenGravel;

        public bool HasOutput => OffspringCount > 0;
        public ResourceType OffspringType { get; private set; } = ResourceType.ChickenCoal;
        public int OffspringCount { get; private set; }

        public int BeddingCount { get; private set; }
        public float BreedProgress { get; private set; }
        public float ActiveCycleDuration => BeddingCount > 0 ? BOOSTED_DURATION : BREED_DURATION;
        public float BreedProgressNormalized => Mathf.Clamp01(BreedProgress / Mathf.Max(0.1f, ActiveCycleDuration));

        public bool CanBreedNow => HasParentA && HasParentB && OffspringCount < MAX_OFFSPRING_STACK;
        public override bool IsWorking => CanBreedNow;

        public event Action OnBreederChanged;

        private GameObject _visualA;
        private GameObject _visualB;
        private Transform _wingAL, _wingAR, _wingBL, _wingBR;
        private float _animTime;
        private ParticleSystem _heartParticles;

        protected override void Awake()
        {
            base.Awake();
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.54f, 0f);
            col.size = new Vector3(1.62f, 1.12f, 1.24f);
            gameObject.layer = 0;
            DismantleableBuilding.EnsureOn(gameObject);
            EnsureAnchors();
            EnsureHeartParticles();
            RefreshParentVisuals();
        }

        private void EnsureAnchors()
        {
            if (anchorParentA == null)
            {
                Transform t = transform.Find("Anchor_ParentA");
                if (t == null) { var go = new GameObject("Anchor_ParentA"); go.transform.SetParent(transform, false); t = go.transform; }
                anchorParentA = t;
            }
            if (anchorParentB == null)
            {
                Transform t = transform.Find("Anchor_ParentB");
                if (t == null) { var go = new GameObject("Anchor_ParentB"); go.transform.SetParent(transform, false); t = go.transform; }
                anchorParentB = t;
            }
            // Exact 0.55m horizontal spacing so the two 3D chickens NEVER touch or overlap!
            anchorParentA.localPosition = new Vector3(-0.275f, 0.20f, 0.04f);
            anchorParentA.localRotation = Quaternion.Euler(0f, 22f, 0f);
            anchorParentA.localScale = Vector3.one;

            anchorParentB.localPosition = new Vector3(0.275f, 0.20f, 0.04f);
            anchorParentB.localRotation = Quaternion.Euler(0f, -22f, 0f);
            anchorParentB.localScale = Vector3.one;
        }

        private void EnsureHeartParticles()
        {
            if (_heartParticles != null) return;
            var psGo = new GameObject("BreedingHearts_FX");
            psGo.transform.SetParent(transform, false);
            psGo.transform.localPosition = new Vector3(0f, 0.85f, 0.05f);
            _heartParticles = psGo.AddComponent<ParticleSystem>();
            _heartParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _heartParticles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 1.4f;
            main.startLifetime = 1.2f;
            main.startSpeed = 0.65f;
            main.startSize = 0.12f;
            main.startColor = new Color(1.0f, 0.22f, 0.36f, 1f);
            main.maxParticles = 12;
            var emission = _heartParticles.emission;
            emission.rateOverTime = 3.2f;
            var shape = _heartParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.55f, 0.1f, 0.25f);
            var rend = psGo.GetComponent<ParticleSystemRenderer>();
            if (rend != null)
            {
                rend.renderMode = ParticleSystemRenderMode.Mesh;
                rend.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                var mat = new Material(shader);
                mat.color = new Color(1.0f, 0.22f, 0.36f, 1f);
                rend.sharedMaterial = mat;
            }
            _heartParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        public override string GetMachineDisplayName() => "Nid de Reproduction";

        public string GetInteractionPrompt()
        {
            if (!HasParentA || !HasParentB)
                return "Nid de Reproduction (Insérez 2 Poules Parents) [E / F]";
            int pct = Mathf.RoundToInt(BreedProgressNormalized * 100f);
            return $"Nid de Reproduction ({pct}% • Sortie: {OffspringCount}) [E / F]";
        }

        public static bool IsMineralTier(ResourceType t)
        {
            return t == ResourceType.ChickenCoal ||
                   t == ResourceType.ChickenCopper ||
                   t == ResourceType.ChickenIron;
        }

        /// <summary>
        /// Deterministic-signature genetic crossbreeding resolver (0.0..1.0 roll).
        /// </summary>
        public static ResourceType ResolveRandomOffspring(ResourceType a, ResourceType b, float roll01)
        {
            roll01 = Mathf.Clamp01(roll01);

            // Croisement 3: Two identical chickens -> 100% clone of that same chicken!
            if (a == b) return a;

            // Croisement 1: Stone + Gravel (any order) -> 35% Coal | 35% Copper | 30% Iron
            bool isStoneGravel = (a == ResourceType.ChickenStone && b == ResourceType.ChickenGravel) ||
                                 (a == ResourceType.ChickenGravel && b == ResourceType.ChickenStone);
            if (isStoneGravel)
            {
                if (roll01 < 0.35f) return ResourceType.ChickenCoal;
                if (roll01 < 0.70f) return ResourceType.ChickenCopper;
                return ResourceType.ChickenIron;
            }

            // Croisement Eau : Sand + Gravel -> 40% Poule à Eau | 30% ParentA | 30% ParentB (60% un des 2 parents)
            bool isSandGravel = (a == ResourceType.ChickenSand && b == ResourceType.ChickenGravel) ||
                                (a == ResourceType.ChickenGravel && b == ResourceType.ChickenSand);
            if (isSandGravel)
            {
                if (roll01 < 0.40f) return ResourceType.ChickenWater;
                return roll01 < 0.70f ? a : b;
            }

            // Croisement Sable : Sand + Stone -> 20% Copper | 40% ParentA | 40% ParentB
            bool isSandStone = (a == ResourceType.ChickenSand && b == ResourceType.ChickenStone) ||
                               (a == ResourceType.ChickenStone && b == ResourceType.ChickenSand);
            if (isSandStone)
            {
                if (roll01 < 0.20f) return ResourceType.ChickenCopper;
                return roll01 < 0.60f ? a : b;
            }

            // Croisement 4: Two DIFFERENT mineral chickens (Coal/Copper/Iron) -> 25% Diamond | 37.5% A | 37.5% B
            if (IsMineralTier(a) && IsMineralTier(b))
            {
                if (roll01 < 0.25f) return ResourceType.ChickenDiamond;
                return roll01 < 0.625f ? a : b;
            }

            // Croisement 2 (Wood + Stone / Wood + Gravel / Wood + Sand) & all other mixed pairs -> 50% Parent A | 50% Parent B
            return roll01 < 0.50f ? a : b;
        }

        public static string DescribeOdds(bool hasA, ResourceType a, bool hasB, ResourceType b)
        {
            if (!hasA || !hasB) return "Placez 2 poules parents pour lancer la reproduction (10s)";
            if (a == b)
                return $"100 % {ResourceNode.GetMaterialDisplayName(a)} (Multiplication)";

            bool isStoneGravel = (a == ResourceType.ChickenStone && b == ResourceType.ChickenGravel) ||
                                 (a == ResourceType.ChickenGravel && b == ResourceType.ChickenStone);
            if (isStoneGravel)
                return "35 % Charbon  •  35 % Cuivre  •  30 % Fer";

            bool isSandGravel = (a == ResourceType.ChickenSand && b == ResourceType.ChickenGravel) ||
                                (a == ResourceType.ChickenGravel && b == ResourceType.ChickenSand);
            if (isSandGravel)
                return $"40 % Poule à Eau  •  30 % {ResourceNode.GetMaterialDisplayName(a)}  •  30 % {ResourceNode.GetMaterialDisplayName(b)}";

            bool isSandStone = (a == ResourceType.ChickenSand && b == ResourceType.ChickenStone) ||
                               (a == ResourceType.ChickenStone && b == ResourceType.ChickenSand);
            if (isSandStone)
                return $"20 % Poule Cuivre  •  40 % {ResourceNode.GetMaterialDisplayName(a)}  •  40 % {ResourceNode.GetMaterialDisplayName(b)}";

            if (IsMineralTier(a) && IsMineralTier(b))
                return $"25 % Poule Diamant  •  37,5 % {ResourceNode.GetMaterialDisplayName(a)}  •  37,5 % {ResourceNode.GetMaterialDisplayName(b)}";

            return $"50 % {ResourceNode.GetMaterialDisplayName(a)}  •  50 % {ResourceNode.GetMaterialDisplayName(b)}";
        }

        public override void OnFactoryTick(float tickDelta)
        {
            if (!CanBreedNow)
            {
                if (BreedProgress > 0f)
                {
                    BreedProgress = 0f;
                    OnBreederChanged?.Invoke();
                }
                return;
            }

            BreedProgress += tickDelta;
            if (BreedProgress >= ActiveCycleDuration - 0.001f)
            {
                ResourceType rolled = ResolveRandomOffspring(ParentA, ParentB, UnityEngine.Random.value);

                // Output slot holds 1 type stack at a time: if already holding another chicken type, wait until collected!
                if (OffspringCount > 0 && OffspringType != rolled)
                {
                    // Keep deterministic compatibility when output already has an uncollected chicken:
                    // wait at 99% OR if same type stack freely
                    BreedProgress = ActiveCycleDuration;
                    return;
                }

                BreedProgress = 0f;
                if (BeddingCount > 0) BeddingCount--;
                OffspringType = rolled;
                OffspringCount = Mathf.Min(MAX_OFFSPRING_STACK, OffspringCount + 1);
                SaveSystem.RequestImmediateSave();
            }

            OnBreederChanged?.Invoke();
        }

        private void Update()
        {
            bool breeding = CanBreedNow;
            if (_heartParticles != null)
            {
                if (breeding && !_heartParticles.isPlaying) _heartParticles.Play();
                else if (!breeding && _heartParticles.isPlaying) _heartParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            if (_visualA == null && _visualB == null) return;
            _animTime += Time.deltaTime * (breeding ? 7.5f : 3.0f);

            AnimateChicken(_visualA, _wingAL, _wingAR, _animTime, breeding ? 0.08f : 0.02f, breeding ? 26f : 8f);
            AnimateChicken(_visualB, _wingBL, _wingBR, _animTime + 1.6f, breeding ? 0.08f : 0.02f, breeding ? 26f : 8f);
        }

        private static void AnimateChicken(GameObject visual, Transform wl, Transform wr, float phase, float hopHeight, float flapDeg)
        {
            if (visual == null) return;
            float hop = Mathf.Abs(Mathf.Sin(phase)) * hopHeight;
            visual.transform.localPosition = new Vector3(0f, hop, 0f);
            float flap = Mathf.Sin(phase * 2.2f) * flapDeg;
            if (wl != null) wl.localRotation = Quaternion.Euler(0f, 0f, flap);
            if (wr != null) wr.localRotation = Quaternion.Euler(0f, 0f, -flap);
        }

        public bool InsertParent(ResourceType chickenType)
        {
            if (!ResourceNode.IsChicken(chickenType)) return false;
            if (!HasParentA) return SetParentA(chickenType);
            if (!HasParentB) return SetParentB(chickenType);
            return false;
        }

        public bool SetParentA(ResourceType chickenType)
        {
            if (!ResourceNode.IsChicken(chickenType)) return false;
            HasParentA = true;
            ParentA = chickenType;
            BreedProgress = 0f;
            RefreshParentVisuals();
            OnBreederChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public bool SetParentB(ResourceType chickenType)
        {
            if (!ResourceNode.IsChicken(chickenType)) return false;
            HasParentB = true;
            ParentB = chickenType;
            BreedProgress = 0f;
            RefreshParentVisuals();
            OnBreederChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public int RemoveBedding(int maxAmount)
        {
            if (maxAmount <= 0 || BeddingCount <= 0) return 0;
            int taken = Mathf.Min(BeddingCount, maxAmount);
            BeddingCount -= taken;
            OnBreederChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public bool RemoveParentA(out ResourceType removed)
        {
            removed = ParentA;
            if (!HasParentA) return false;
            HasParentA = false;
            BreedProgress = 0f;
            RefreshParentVisuals();
            OnBreederChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public bool RemoveParentB(out ResourceType removed)
        {
            removed = ParentB;
            if (!HasParentB) return false;
            HasParentB = false;
            BreedProgress = 0f;
            RefreshParentVisuals();
            OnBreederChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public int AddBedding(ResourceType type, int amount)
        {
            if (amount <= 0 || (type != ResourceType.Wood && type != ResourceType.Gravel)) return 0;
            int add = Mathf.Min(MAX_BEDDING_STACK - BeddingCount, amount);
            if (add > 0)
            {
                BeddingCount += add;
                OnBreederChanged?.Invoke();
                SaveSystem.RequestImmediateSave();
            }
            return add;
        }

        public int CollectOffspring(int maxAmount, out ResourceType type)
        {
            type = OffspringType;
            if (maxAmount <= 0 || OffspringCount <= 0) return 0;
            int taken = Mathf.Min(OffspringCount, maxAmount);
            OffspringCount -= taken;
            OnBreederChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        // IItemContainer: Laser_Node can insert bedding or parent chickens and extract bred offspring automatically!
        public bool TryInsertItem(ResourceType type, int amount)
        {
            if (amount <= 0) return false;
            if (ResourceNode.IsChicken(type)) return InsertParent(type);
            if (type == ResourceType.Wood || type == ResourceType.Gravel) return AddBedding(type, amount) > 0;
            return false;
        }

        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            extracted = CollectOffspring(maxAmount, out type);
            return extracted > 0;
        }

        public void RestoreState(bool hasA, ResourceType parentA, bool hasB, ResourceType parentB,
            ResourceType outType, int outCount, float progress, int bedding)
        {
            HasParentA = hasA && ResourceNode.IsChicken(parentA);
            ParentA = HasParentA ? parentA : ResourceType.ChickenStone;
            HasParentB = hasB && ResourceNode.IsChicken(parentB);
            ParentB = HasParentB ? parentB : ResourceType.ChickenGravel;
            OffspringType = ResourceNode.IsChicken(outType) ? outType : ResourceType.ChickenCoal;
            OffspringCount = Mathf.Clamp(outCount, 0, MAX_OFFSPRING_STACK);
            BeddingCount = Mathf.Clamp(bedding, 0, MAX_BEDDING_STACK);
            BreedProgress = Mathf.Clamp(progress, 0f, BREED_DURATION);
            RefreshParentVisuals();
            OnBreederChanged?.Invoke();
        }

        public void RefreshParentVisuals()
        {
            EnsureAnchors();
            SpawnOnAnchor(anchorParentA, HasParentA, ParentA, ref _visualA, out _wingAL, out _wingAR);
            SpawnOnAnchor(anchorParentB, HasParentB, ParentB, ref _visualB, out _wingBL, out _wingBR);
        }

        private void SpawnOnAnchor(Transform anchor, bool active, ResourceType chickenType,
            ref GameObject current, out Transform wingL, out Transform wingR)
        {
            wingL = null;
            wingR = null;

            if (current != null)
            {
                current.SetActive(false);
                current.transform.SetParent(null, false);
                Destroy(current);
                current = null;
            }
            for (int i = anchor.childCount - 1; i >= 0; i--)
            {
                var ch = anchor.GetChild(i).gameObject;
                ch.SetActive(false);
                ch.transform.SetParent(null, false);
                Destroy(ch);
            }

            if (!active || chickenModelPrefabs == null || chickenModelPrefabs.Length == 0) return;

            int idx = RoostSingle.GetChickenModelIndex(chickenType);
            if (idx < 0 || idx >= chickenModelPrefabs.Length) idx = 0;
            GameObject prefab = chickenModelPrefabs[idx];
            if (prefab == null) return;

            current = Instantiate(prefab, anchor);
            current.name = "BreederChicken_3D";
            current.transform.localPosition = Vector3.zero;
            current.transform.localRotation = Quaternion.identity;
            current.transform.localScale = Vector3.one * chickenVisualScale;
            foreach (var c in current.GetComponentsInChildren<Collider>(true)) Destroy(c);

            foreach (var t in current.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Wing_L") wingL = t;
                else if (t.name == "Wing_R") wingR = t;
            }
        }
    }
}
