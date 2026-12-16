using System;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Mekanism-inspired Multi-Slot Smelting Factory (Build cost: 16 IronIngot + 8 TungstenIngot + 4 Glass):
    /// - 1 base active parallel smelting column + up to 4 SlotUpgradeCards = 5 simultaneous smelting columns!
    /// - Up to 2 SpeedUpgradeCards (+35% smelting speed per card: 1.00x -> 1.35x -> 1.70x; base 3.5s/item).
    /// - Supported parallel recipes: RawCopper->CopperIngot, RawIron->IronIngot, RawTungsten->TungstenIngot, Sand->Glass (+ Dusts).
    /// - Full Laser_Node compatibility: INPUT smartly load-balances ores across all unlocked slots; OUTPUT extracts from all 5 slots.
    /// - Strict anti-loss guard: blocks removing a SlotUpgradeCard while the corresponding column still holds input/output items.
    /// - Zero-GC MaterialPropertyBlock individual lighting on 3D FurnaceWindow_1..5!
    /// </summary>
    public class SmeltingFactory : FactoryMachineBase, IItemContainer
    {
        public const int MAX_COLUMNS = 5;
        public const int MAX_SLOT_CARDS = 4;
        public const int MAX_SPEED_CARDS = 2;
        public const float BASE_SMELT_DURATION = 3.5f;
        public const int MAX_SLOT_STACK = 40;

        public struct SmeltColumn
        {
            public ResourceType inputType;
            public int inputCount;
            public ResourceType outputType;
            public int outputCount;
            public float progress; // 0..EffectiveSmeltDuration
            public bool isSmelting;
        }

        private readonly SmeltColumn[] _columns = new SmeltColumn[MAX_COLUMNS];
        public int EquippedSlotCards { get; private set; }  // 0..4
        public int EquippedSpeedCards { get; private set; } // 0..2

        public int ActiveSlotCount => Mathf.Clamp(1 + EquippedSlotCards, 1, MAX_COLUMNS);
        public float SpeedMultiplier => 1.0f + 0.35f * EquippedSpeedCards;
        public float EffectiveSmeltDuration => BASE_SMELT_DURATION / SpeedMultiplier;

        public override bool IsWorking
        {
            get
            {
                for (int i = 0; i < ActiveSlotCount; i++)
                    if (_columns[i].isSmelting) return true;
                return false;
            }
        }

        public event Action OnFactoryChanged;

        private readonly Renderer[] _windowRenderers = new Renderer[MAX_COLUMNS];
        private MaterialPropertyBlock _winMpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static readonly Color LockedWindowColor = new Color(0.08f, 0.10f, 0.14f, 1f);
        private static readonly Color IdleWindowColor = new Color(0.18f, 0.28f, 0.38f, 1f);
        private static readonly Color ActiveOrangeColor = new Color(1.00f, 0.48f, 0.10f, 1f);
        private static readonly Color ActiveCyanColor = new Color(0.16f, 0.88f, 1.00f, 1f);

        protected override void Awake()
        {
            base.Awake();
            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.center = new Vector3(0f, 0.72f, 0f);
            col.size = new Vector3(1.86f, 1.46f, 1.36f);
            gameObject.layer = 0;

            DismantleableBuilding.EnsureOn(gameObject);
            _winMpb = new MaterialPropertyBlock();
            ResolveWindowRenderers();
            UpdateWindowVisuals();
        }

        private void ResolveWindowRenderers()
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                string n = r.gameObject.name;
                for (int i = 0; i < MAX_COLUMNS; i++)
                {
                    if (n.IndexOf($"FurnaceWindow_{i + 1}", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _windowRenderers[i] = r;
                        break;
                    }
                }
            }
        }

        public override string GetMachineDisplayName() => "Fonderie Multi-Slots";

        public string GetInteractionPrompt()
        {
            int active = ActiveSlotCount;
            int working = 0;
            for (int i = 0; i < active; i++)
                if (_columns[i].isSmelting) working++;
            return $"Fonderie ({active}/5 slots • {working} en chauffe • x{SpeedMultiplier:0.00}) [E / F]";
        }

        public static bool TryGetSmeltResult(ResourceType input, out ResourceType output)
        {
            switch (input)
            {
                case ResourceType.RawCopper:
                case ResourceType.CopperDust:
                    output = ResourceType.CopperIngot; return true;
                case ResourceType.RawIron:
                case ResourceType.IronDust:
                    output = ResourceType.IronIngot; return true;
                case ResourceType.RawTungsten:
                    output = ResourceType.TungstenIngot; return true;
                case ResourceType.Sand:
                    output = ResourceType.Glass; return true;
                default:
                    output = ResourceType.CopperIngot; return false;
            }
        }

        public bool IsColumnUnlocked(int colIndex) => colIndex >= 0 && colIndex < ActiveSlotCount;

        public SmeltColumn GetColumn(int colIndex)
        {
            if (colIndex < 0 || colIndex >= MAX_COLUMNS) return default;
            return _columns[colIndex];
        }

        public float GetColumnProgressNormalized(int colIndex)
        {
            if (colIndex < 0 || colIndex >= MAX_COLUMNS) return 0f;
            return Mathf.Clamp01(_columns[colIndex].progress / Mathf.Max(0.1f, EffectiveSmeltDuration));
        }

        public override void OnFactoryTick(float tickDelta)
        {
            bool changed = false;
            bool needSave = false;
            float dur = EffectiveSmeltDuration;
            int unlocked = ActiveSlotCount;

            for (int i = 0; i < unlocked; i++)
            {
                ref SmeltColumn c = ref _columns[i];
                if (c.inputCount > 0 && TryGetSmeltResult(c.inputType, out ResourceType outType) &&
                    c.outputCount < MAX_SLOT_STACK && (c.outputCount == 0 || c.outputType == outType))
                {
                    c.isSmelting = true;
                    c.progress += tickDelta;
                    changed = true;

                    if (c.progress >= dur - 0.001f)
                    {
                        c.progress = 0f;
                        c.inputCount--;
                        c.outputType = outType;
                        c.outputCount++;
                        if (c.inputCount <= 0) c.isSmelting = false;
                        needSave = true;
                    }
                }
                else
                {
                    if (c.isSmelting || c.progress > 0f)
                    {
                        c.isSmelting = false;
                        c.progress = 0f;
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                UpdateWindowVisuals();
                OnFactoryChanged?.Invoke();
            }
            if (needSave)
                SaveSystem.RequestImmediateSave();
        }

        // =========================================================================
        // UPGRADE CARDS (4x SlotUpgradeCard + 2x SpeedUpgradeCard) + ANTI-LOSS GUARD
        // =========================================================================
        public bool TryAddSlotCard(out string msg)
        {
            if (EquippedSlotCards >= MAX_SLOT_CARDS)
            {
                msg = "Tous les 5 slots sont déjà débloqués !";
                return false;
            }
            EquippedSlotCards++;
            UpdateWindowVisuals();
            OnFactoryChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            msg = $"Slot {ActiveSlotCount}/5 débloqué !";
            return true;
        }

        public bool TryRemoveSlotCard(out string errorMsg)
        {
            errorMsg = null;
            if (EquippedSlotCards <= 0) return false;

            int topSlotIdx = ActiveSlotCount - 1; // Slot that would become locked
            var topCol = _columns[topSlotIdx];
            if (topCol.inputCount > 0 || topCol.outputCount > 0)
            {
                errorMsg = $"Videz d'abord le Slot {topSlotIdx + 1} avant de retirer cette carte !";
                return false;
            }

            EquippedSlotCards--;
            _columns[topSlotIdx].progress = 0f;
            _columns[topSlotIdx].isSmelting = false;
            UpdateWindowVisuals();
            OnFactoryChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        public bool TryAddSpeedCard(out string msg)
        {
            if (EquippedSpeedCards >= MAX_SPEED_CARDS)
            {
                msg = "Maximum 2 Cartes de Vitesse atteint !";
                return false;
            }
            EquippedSpeedCards++;
            OnFactoryChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            msg = $"Vitesse augmentée : +{EquippedSpeedCards * 35}% (x{SpeedMultiplier:0.00}) !";
            return true;
        }

        public bool TryRemoveSpeedCard()
        {
            if (EquippedSpeedCards <= 0) return false;
            EquippedSpeedCards--;
            OnFactoryChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return true;
        }

        // =========================================================================
        // PER-COLUMN INPUT / OUTPUT OPERATIONS + SMART LASER LOAD BALANCING
        // =========================================================================
        public int AddInputToColumn(int colIndex, ResourceType type, int amount)
        {
            if (!IsColumnUnlocked(colIndex) || amount <= 0 || !TryGetSmeltResult(type, out _)) return 0;
            ref SmeltColumn c = ref _columns[colIndex];
            if (c.inputCount > 0 && c.inputType != type) return 0;

            int add = Mathf.Min(MAX_SLOT_STACK - c.inputCount, amount);
            if (add > 0)
            {
                c.inputType = type;
                c.inputCount += add;
                UpdateWindowVisuals();
                OnFactoryChanged?.Invoke();
                SaveSystem.RequestImmediateSave();
            }
            return add;
        }

        public int RemoveInputFromColumn(int colIndex, int amount, out ResourceType type)
        {
            type = ResourceType.RawCopper;
            if (colIndex < 0 || colIndex >= MAX_COLUMNS || amount <= 0) return 0;
            ref SmeltColumn c = ref _columns[colIndex];
            if (c.inputCount <= 0) return 0;

            type = c.inputType;
            int taken = Mathf.Min(c.inputCount, amount);
            c.inputCount -= taken;
            if (c.inputCount <= 0) { c.progress = 0f; c.isSmelting = false; }
            UpdateWindowVisuals();
            OnFactoryChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        public int CollectOutputFromColumn(int colIndex, int amount, out ResourceType type)
        {
            type = ResourceType.CopperIngot;
            if (colIndex < 0 || colIndex >= MAX_COLUMNS || amount <= 0) return 0;
            ref SmeltColumn c = ref _columns[colIndex];
            if (c.outputCount <= 0) return 0;

            type = c.outputType;
            int taken = Mathf.Min(c.outputCount, amount);
            c.outputCount -= taken;
            UpdateWindowVisuals();
            OnFactoryChanged?.Invoke();
            SaveSystem.RequestImmediateSave();
            return taken;
        }

        /// <summary>
        /// Smart Laser_Node INPUT load-balancing: distributes incoming ore into the unlocked column
        /// with the lowest input count (prefers empty columns or matching-ore columns with lowest load).
        /// </summary>
        public bool TryInsertItem(ResourceType type, int amount)
        {
            if (amount <= 0 || !TryGetSmeltResult(type, out _)) return false;

            int unlocked = ActiveSlotCount;
            int remaining = amount;
            int totalInserted = 0;

            // Distribute 1-by-1 (or smallest batches) across unlocked slots so all 5 columns run in parallel!
            while (remaining > 0)
            {
                int bestCol = -1;
                int bestLoad = int.MaxValue;

                for (int i = 0; i < unlocked; i++)
                {
                    var c = _columns[i];
                    if (c.inputCount >= MAX_SLOT_STACK) continue;
                    if (c.inputCount > 0 && c.inputType != type) continue;
                    if (c.inputCount < bestLoad)
                    {
                        bestLoad = c.inputCount;
                        bestCol = i;
                    }
                }

                if (bestCol < 0) break;
                _columns[bestCol].inputType = type;
                _columns[bestCol].inputCount++;
                remaining--;
                totalInserted++;
            }

            if (totalInserted > 0)
            {
                UpdateWindowVisuals();
                OnFactoryChanged?.Invoke();
                SaveSystem.RequestImmediateSave();
            }
            return totalInserted > 0;
        }

        /// <summary>
        /// Laser_Node OUTPUT extraction: extracts finished ingots/glass across all 5 output slots!
        /// </summary>
        public bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted)
        {
            type = ResourceType.CopperIngot;
            extracted = 0;
            if (maxAmount <= 0) return false;

            for (int i = 0; i < MAX_COLUMNS; i++)
            {
                if (_columns[i].outputCount > 0)
                {
                    extracted = CollectOutputFromColumn(i, maxAmount, out type);
                    return extracted > 0;
                }
            }
            return false;
        }

        public void UpdateWindowVisuals()
        {
            if (_winMpb == null) _winMpb = new MaterialPropertyBlock();
            int unlocked = ActiveSlotCount;

            for (int i = 0; i < MAX_COLUMNS; i++)
            {
                var rend = _windowRenderers[i];
                if (rend == null) continue;

                Color baseCol;
                Color emisCol;
                if (i >= unlocked)
                {
                    baseCol = LockedWindowColor;
                    emisCol = Color.black;
                }
                else if (_columns[i].isSmelting)
                {
                    // High-temp Tungsten glows hot cyan-orange; copper/iron/sand glow bright furnace orange!
                    bool isHighTemp = _columns[i].inputType == ResourceType.RawTungsten;
                    baseCol = isHighTemp ? ActiveCyanColor : ActiveOrangeColor;
                    emisCol = baseCol * 2.4f;
                }
                else
                {
                    baseCol = IdleWindowColor;
                    emisCol = IdleWindowColor * 0.45f;
                }

                rend.GetPropertyBlock(_winMpb);
                _winMpb.SetColor(BaseColorId, baseCol);
                _winMpb.SetColor(ColorId, baseCol);
                _winMpb.SetColor(EmissionColorId, emisCol);
                rend.SetPropertyBlock(_winMpb);
            }
        }

        public void RestoreState(int slotCards, int speedCards, SmeltColumn[] savedCols)
        {
            EquippedSlotCards = Mathf.Clamp(slotCards, 0, MAX_SLOT_CARDS);
            EquippedSpeedCards = Mathf.Clamp(speedCards, 0, MAX_SPEED_CARDS);
            for (int i = 0; i < MAX_COLUMNS; i++)
            {
                if (savedCols != null && i < savedCols.Length)
                {
                    _columns[i] = savedCols[i];
                    _columns[i].inputCount = Mathf.Clamp(_columns[i].inputCount, 0, MAX_SLOT_STACK);
                    _columns[i].outputCount = Mathf.Clamp(_columns[i].outputCount, 0, MAX_SLOT_STACK);
                    _columns[i].progress = Mathf.Clamp(_columns[i].progress, 0f, EffectiveSmeltDuration);
                }
                else
                {
                    _columns[i] = default;
                }
            }
            UpdateWindowVisuals();
            OnFactoryChanged?.Invoke();
        }
    }
}
