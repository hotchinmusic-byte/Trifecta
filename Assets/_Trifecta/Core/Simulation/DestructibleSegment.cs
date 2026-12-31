using System;
using System.Collections.Generic;
using Trifecta.Core.Data;

namespace Trifecta.Core.Simulation
{
    public struct SalvageDrop
    {
        public ResourceType Resource;
        public int Amount;

        public SalvageDrop(ResourceType resource, int amount)
        {
            Resource = resource;
            Amount = amount;
        }
    }

    public struct RepairResult
    {
        public float RepairedAmount;
        public DamageState PreviousState;
        public DamageState NewState;
        public bool StateChanged;
    }

    public struct DamageResult
    {
        public float AppliedDamage;
        public DamageState PreviousState;
        public DamageState NewState;
        public bool StateChanged;
        public bool WasBreachedOrDestroyed;
        public bool ProvidesCoverAfterHit;
        public List<SalvageDrop> SalvageDrops;
    }

    /// <summary>
    /// Tactical destructibility simulator for buildings, cover barriers, resource nodes,
    /// and bunker tunnel seals. Destruction directly affects mech combat cover and
    /// feeds unconventional demolition/mining salvage back into the economy.
    /// </summary>
    public class DestructibleSegment
    {
        public string SegmentId { get; private set; }
        public StructureCategory Category { get; private set; }
        public float MaxHp { get; private set; }
        public float CurrentHp { get; private set; }
        public float ArmorThreshold { get; private set; }
        public bool IsCover { get; private set; }
        public bool IsTunnelSeal { get; private set; }
        public ResourceType PrimarySalvageType { get; private set; }
        public int BaseSalvageOnDestroy { get; private set; }
        public DamageState State { get; private set; }

        public bool ProvidesCover
        {
            get { return IsCover && State != DamageState.Breached && State != DamageState.Rubble; }
        }

        public bool TunnelIsOpen
        {
            get { return IsTunnelSeal && (State == DamageState.Breached || State == DamageState.Rubble); }
        }

        public bool IsBreachedOrRubble
        {
            get { return State == DamageState.Breached || State == DamageState.Rubble; }
        }

        public float HpRatio
        {
            get { return MaxHp > 0f ? CurrentHp / MaxHp : 0f; }
        }

        public DestructibleSegment(
            string segmentId,
            StructureCategory category,
            float maxHp,
            float armorThreshold,
            bool isCover,
            bool isTunnelSeal,
            ResourceType primarySalvageType,
            int baseSalvageOnDestroy)
        {
            SegmentId = segmentId;
            Category = category;
            MaxHp = Math.Max(1f, maxHp);
            CurrentHp = MaxHp;
            ArmorThreshold = Math.Max(0f, armorThreshold);
            IsCover = isCover;
            IsTunnelSeal = isTunnelSeal;
            PrimarySalvageType = primarySalvageType;
            BaseSalvageOnDestroy = Math.Max(0, baseSalvageOnDestroy);
            State = DamageState.Intact;
        }

        public DamageResult ApplyDamage(float rawDamage, DamageKind kind, float demolitionBonus = 1f)
        {
            DamageState prevState = State;
            var drops = new List<SalvageDrop>();

            if (rawDamage <= 0f || State == DamageState.Rubble)
            {
                return new DamageResult
                {
                    AppliedDamage = 0f,
                    PreviousState = prevState,
                    NewState = State,
                    StateChanged = false,
                    WasBreachedOrDestroyed = false,
                    ProvidesCoverAfterHit = ProvidesCover,
                    SalvageDrops = drops
                };
            }

            float kindMultiplier = GetDamageKindMultiplier(kind);
            float effectiveRaw = rawDamage * kindMultiplier * Math.Max(0.1f, demolitionBonus);
            float applied = Math.Max(1f, effectiveRaw - ArmorThreshold);

            CurrentHp = Math.Max(0f, CurrentHp - applied);
            State = EvaluateState(CurrentHp / MaxHp, IsTunnelSeal);

            bool newlyBreached = (prevState != DamageState.Breached && prevState != DamageState.Rubble)
                                 && (State == DamageState.Breached || State == DamageState.Rubble);

            // Unconventional mining & demolition yield salvage directly when breaking nodes or cover.
            if (newlyBreached && BaseSalvageOnDestroy > 0)
            {
                float yieldFactor = (kind == DamageKind.MiningDemolition || kind == DamageKind.BunkerBuster) ? 1.25f : 0.85f;
                int yieldAmount = Math.Max(1, (int)Math.Round(BaseSalvageOnDestroy * yieldFactor));
                drops.Add(new SalvageDrop(PrimarySalvageType, yieldAmount));
            }

            return new DamageResult
            {
                AppliedDamage = applied,
                PreviousState = prevState,
                NewState = State,
                StateChanged = prevState != State,
                WasBreachedOrDestroyed = newlyBreached,
                ProvidesCoverAfterHit = ProvidesCover,
                SalvageDrops = drops
            };
        }

        public RepairResult Repair(float repairAmount)
        {
            DamageState prevState = State;
            if (repairAmount <= 0f || CurrentHp >= MaxHp)
            {
                return new RepairResult
                {
                    RepairedAmount = 0f,
                    PreviousState = prevState,
                    NewState = State,
                    StateChanged = false
                };
            }

            float before = CurrentHp;
            CurrentHp = Math.Min(MaxHp, CurrentHp + repairAmount);
            State = EvaluateState(CurrentHp / MaxHp, IsTunnelSeal);

            return new RepairResult
            {
                RepairedAmount = CurrentHp - before,
                PreviousState = prevState,
                NewState = State,
                StateChanged = prevState != State
            };
        }

        private float GetDamageKindMultiplier(DamageKind kind)
        {
            if (IsTunnelSeal)
            {
                if (kind == DamageKind.BunkerBuster) return 2.25f;
                if (kind == DamageKind.Explosive || kind == DamageKind.MiningDemolition) return 1.5f;
                return 0.6f;
            }

            if (Category == StructureCategory.ResourceNode)
            {
                if (kind == DamageKind.MiningDemolition) return 2.0f;
                if (kind == DamageKind.Explosive || kind == DamageKind.BunkerBuster) return 1.35f;
                return 0.75f;
            }

            // Buildings and cover walls
            if (kind == DamageKind.Explosive || kind == DamageKind.BunkerBuster) return 1.5f;
            if (kind == DamageKind.MiningDemolition) return 1.25f;
            return 1.0f;
        }

        private static DamageState EvaluateState(float hpRatio, bool isTunnelSeal)
        {
            if (hpRatio <= 0f)
            {
                return isTunnelSeal ? DamageState.Breached : DamageState.Rubble;
            }
            if (hpRatio <= 0.25f) return DamageState.Critical;
            if (hpRatio <= 0.65f) return DamageState.Damaged;
            return DamageState.Intact;
        }
    }
}
