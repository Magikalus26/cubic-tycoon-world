using System;
using UnityEngine;

namespace CubicTycoon
{
    public enum CardAssemblerRecipe
    {
        SlotUpgradeCard = 0,  // 4 CopperIngot + 4 IronIngot + 2 Glass + 1 TungstenIngot -> 1 SlotUpgradeCard (4s)
        SpeedUpgradeCard = 1  // 4 CopperIngot + 2 TungstenIngot -> 1 SpeedUpgradeCard (4s)
    }

    /// <summary>
    /// Industrial Card Assembler (Build cost: 12 IronIngot + 8 CopperIngot + 4 Glass):
    /// - Crafts SlotUpgradeCard & SpeedUpgradeCard in 4.0 seconds (20 ticks on FactoryTickManager at 5 Hz).
    /// - Full Laser_Node IItemContainer support (auto-inserts required ingredients, auto-extracts finished cards).
    /// - Animates its 3D LaserArm_Bone precision engraving head cleanly while crafting at 60 FPS on iPhone 16e.
    /// </summary>
    public class CardAssembler : FactoryMachineBase, IItemContainer
    {
        public const float CRAFT_DURATION = 4.0f;
        public const int MAX_SLOT_STACK = 40;

        public CardAssemblerRecipe SelectedRecipe { get; private set; } = CardAssemblerRecipe.SlotUpgradeCard;

        // 4 dedicated ingredient buffers: [0]=CopperIngot, [1]=IronIngot, [2]=Glass, [3]=TungstenIngot
        public int CopperBuffer { get; private set; }
        public int IronBuffer { get; private set; }
        public int GlassBuffer { get; private set; }
        public int TungstenBuffer { get; private set; }

        public bool HasOutput => OutputCount > 0;
        public ResourceType OutputType { get; private set; } = ResourceType.SlotUpgradeCard;
        public int OutputCount { get; private set; }

        public float CraftProgress { get; private set; }
        public float CraftProgressNormalized => Mathf.Clamp01(CraftProgress / CRAFT_DURATION);
        public bool IsCraftingNow { get; private set; }
        public override bool IsWorking => IsCraftingNow;

        public event Action OnAssemblerChanged;

        private Transform _laserArm;
        private Vector3 _armBaseLocalPos;
        private Quaternion _armBaseLocalRot = Quaternion.identity;
        private float _armAnimPhase;

        protected override void Awake()
        {
            base.Awake();
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.62f, 0f);
            col.size = new Vector3(1.26f, 1.24f, 1.06f);
            gameObject.layer = 0;

            DismantleableBuilding.EnsureOn(gameObject);
            ResolveLaserArm();
        }

        private void ResolveLaserArm()
        {
            if (_laserArm != null) return;
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name.IndexOf("LaserArm", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _laserArm = t;
                    _armBaseLocalPos = t.localPosition;
                    _armBaseLocalRot = t.localRotation;
                    break;
                }
            }
        }

        private void Update()
        {
            if (_laserArm == null) return;
            if (IsCraftingNow)
            {
                _armAnimPhase += Time.deltaTime * 5.2f;
                float swayX = Mathf.Sin(_armAnimPhase) * 0.14f;
                float bobY = Mathf.Sin(_armAnimPhase * 2.1f) * 0.025f;
                _laserArm.localPosition = _armBaseLocalPos + new Vector3(swayX, bobY, 0f);
                _laserArm.localRotation = _armBaseLocalRot * Quaternion.Euler(Mathf.Sin(_armAnimPhase * 1.4f) * 6f, swayX * 32f, 0f);
            }
            else if (_armAnimPhase > 0.001f)
            {
                _armAnimPhase = 0f;
                _laserArm.localPosition = _armBaseLocalPos;
                _laserArm.localRotation = _armBaseLocalRot;
            }
        }

        public override string GetMachineDisplayName() => "Assembleur de Cartes";

        public string GetInteractionPrompt()
        {
            string rec = SelectedRecipe == CardAssemblerRecipe.SlotUpgradeCard ? "Carte Slot" : "Carte Vitesse";
            string st = IsCraftingNow ? $"{Mathf.RoundToInt(CraftProgressNormalized * 100f)}%" : (OutputCount > 0 ? $"Prêt ({OutputCount})" : "En attente");
            return $"Assembleur de Cartes ({rec} • {st}) [E / F]";
        }

        public static void GetRecipeRequirements(CardAssemblerRecipe recipe, out int reqCopper, out int reqIron, out int reqGlass, out int reqTungsten, out ResourceType outputType)
        {
            if (recipe == CardAssemblerRecipe.SpeedUpgradeCard)
            {
                reqCopper = 4;
                reqIron = 0;
                reqGlass = 0;
                reqTungsten = 2;
                outputType = ResourceType.SpeedUpgradeCard;
            }
            else
            {
                reqCopper = 4;
                reqIron = 4;
                reqGlass = 2;
                reqTungsten = 1;
                outputType = ResourceType.SlotUpgradeCard;
            }
        }

        public static bool IsValidIngredient(ResourceType type)
        {
            return type == ResourceType.CopperIngot ||
                   type == ResourceType.IronIngot ||
                   type == ResourceType.Glass ||
                   type == ResourceType.TungstenIngot;
        }

        public static ResourceType GetSlotResourceType(int slotIndex)
        {
            switch (slotIndex)
            {
                case 0: return ResourceType.CopperIngot;
                case 1: return ResourceType.IronIngot;
                case 2: return ResourceType.Glass;
                default: return ResourceType.TungstenIngot;
            }
        }

        public int GetIngredientCount(int slotIndex)
        {
            switch (slotIndex)
            {
                case 0: return CopperBuffer;
                case 1: return IronBuffer;
                case 2: return GlassBuffer;
                case 3: return TungstenBuffer;
                default: return 0;
            }
        }

        public void SetRecipe(CardAssemblerRecipe recipe)
        {
            if (SelectedRecipe == recipe) return;
            SelectedRecipe = recipe;
            CraftProgress = 0f;
            IsCraftingNow = false;
            OnAssemblerChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
        }

        public bool HasIngredientsForCurrentRecipe()
        {
            GetRecipeRequirements(SelectedRecipe, out int c, out int ir, out int g, out int t, out _);
            return CopperBuffer >= c && IronBuffer >= ir && GlassBuffer >= g && TungstenBuffer >= t;
        }

        public override void OnFactoryTick(float tickDelta)
        {
            GetRecipeRequirements(SelectedRecipe, out int reqC, out int reqI, out int reqG, out int reqT, out ResourceType outType);
            bool hasRes = CopperBuffer >= reqC && IronBuffer >= reqI && GlassBuffer >= reqG && TungstenBuffer >= reqT;
            bool outFits = OutputCount < MAX_SLOT_STACK && (OutputCount == 0 || OutputType == outType);

            if (!hasRes || !outFits)
            {
                if (IsCraftingNow || CraftProgress > 0f)
                {
                    IsCraftingNow = false;
                    CraftProgress = 0f;
                    OnAssemblerChanged?.Invoke();
                }
                return;
            }

            IsCraftingNow = true;
            CraftProgress += tickDelta;
            if (CraftProgress >= CRAFT_DURATION - 0.001f)
            {
                CraftProgress = 0f;
                CopperBuffer -= reqC;
                IronBuffer -= reqI;
                GlassBuffer -= reqG;
                TungstenBuffer -= reqT;
                OutputType = outType;
                OutputCount++;
                IsCraftingNow = HasIngredientsForCurrentRecipe() && OutputCount < MAX_SLOT_STACK;
                SaveSystem.RequestImmediateSave();
            }
            OnAssemblerChanged?.Invoke();
        }

        public int AddIngredient(ResourceType type, int amount)
        {
            if (amount <= 0 || !IsValidIngredient(type)) return 0;
            int added = 0;
            switch (type)
            {
                case ResourceType.CopperIngot:
                    added = Mathf.Min(MAX_SLOT_STACK - CopperBuffer, amount);
                    CopperBuffer += added;
                    break;
                case ResourceType.IronIngot:
                    added = Mathf.Min(MAX_SLOT_STACK - IronBuffer, amount);
                    IronBuffer += added;
                    break;
                case ResourceType.Glass:
                    added = Mathf.Min(MAX_SLOT_STACK - GlassBuffer, amount);
                    GlassBuffer += added;
                    break;
                case ResourceType.TungstenIngot:
                    added = Mathf.Min(MAX_SLOT_STACK - TungstenBuffer, amount);
                    TungstenBuffer += added;
                    break;
            }
            if (added > 0)
            {
                OnAssemblerChanged?.Invoke();
                SaveSystem.RequestImmediateSave();
            }
            return added;
        }

        public int RemoveIngredient(int slotIndex, int amount, out ResourceType type)
        {
            type = GetSlotResourceType(slotIndex);
            if (amount <= 0) return 0;
            int taken = 0;
            switch (slotIndex)
            {
                case 0: taken = Mathf.Min(CopperBuffer, amount); CopperBuffer -= taken; break;
                case 1: taken = Mathf.Min(IronBuffer, amount); IronBuffer -= taken; break;
                case 2: taken = Mathf.Min(GlassBuffer, amount); GlassBuffer -= taken; break;
                case 3: taken = Mathf.Min(TungstenBuffer, amount); TungstenBuffer -= taken; break;
            }
            if (taken > 0)
            {
                if (!HasIngredientsForCurrentRecipe()) { CraftProgress = 0f; IsCraftingNow = false; }
                OnAssemblerChanged?.Invoke();
                SaveSystem.RequestImmediateSave();
            }
            return taken;
        }

        public int CollectOutput(int amount, out ResourceType type)
        {
            type = OutputType;
            if (amount <= 0 || OutputCount <= 0) return 0;
            int taken = Mathf.Min(OutputCount, amount);
            OutputCount -= taken;
            OnAssemblerChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        // IItemContainer — 100% compatible with physical Laser_Node (INPUT ingredients / OUTPUT crafted cards)
        public bool TryInsertItem(ResourceType type, int amount)
        {
            if (amount <= 0 || !IsValidIngredient(type)) return false;
            return AddIngredient(type, amount) > 0;
        }

        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            extracted = CollectOutput(maxAmount, out type);
            return extracted > 0;
        }

        public void RestoreState(CardAssemblerRecipe recipe, int copper, int iron, int glass, int tungsten, ResourceType outType, int outCount, float progress)
        {
            SelectedRecipe = recipe;
            CopperBuffer = Mathf.Clamp(copper, 0, MAX_SLOT_STACK);
            IronBuffer = Mathf.Clamp(iron, 0, MAX_SLOT_STACK);
            GlassBuffer = Mathf.Clamp(glass, 0, MAX_SLOT_STACK);
            TungstenBuffer = Mathf.Clamp(tungsten, 0, MAX_SLOT_STACK);
            OutputType = (outType == ResourceType.SpeedUpgradeCard) ? ResourceType.SpeedUpgradeCard : ResourceType.SlotUpgradeCard;
            OutputCount = Mathf.Clamp(outCount, 0, MAX_SLOT_STACK);
            CraftProgress = Mathf.Clamp(progress, 0f, CRAFT_DURATION);
            IsCraftingNow = CraftProgress > 0.01f && HasIngredientsForCurrentRecipe();
            OnAssemblerChanged?.Invoke();
        }
    }
}
