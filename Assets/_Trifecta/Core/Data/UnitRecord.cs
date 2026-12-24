using System;

namespace Trifecta.Core.Data
{
    /// <summary>
    /// Core data record for a settler, specialist, mercenary, explorer, diplomat, or tradesman.
    /// Every unit supports progression from Level 1 to Level 4.
    /// </summary>
    [Serializable]
    public class UnitRecord
    {
        public string UnitId;
        public string DisplayName;
        public UnitClass UnitClass;
        public UnitBackground Background;
        public int Level;              // 1..4
        public int GearCombatLevel;    // 1..4, determined by equipped weapons & armor
        public float Loyalty;          // 0..100
        public float MaxCarryWeightKg;
        public float CurrentCarryWeightKg;
        public string AssignedSettlementId;
        public FactionId Faction;

        public UnitRecord(string unitId, string displayName, UnitClass unitClass, FactionId faction)
        {
            UnitId = unitId;
            DisplayName = displayName;
            UnitClass = unitClass;
            Background = UnitBackground.None;
            Level = 1;
            GearCombatLevel = 1;
            Loyalty = 50f;
            MaxCarryWeightKg = 25f;
            CurrentCarryWeightKg = 0f;
            Faction = faction;
        }

        public bool CanCarry(float additionalWeightKg)
        {
            return (CurrentCarryWeightKg + additionalWeightKg) <= MaxCarryWeightKg;
        }
    }

    /// <summary>
    /// Supplies required when dispatching an Explorer on a scouting expedition.
    /// </summary>
    [Serializable]
    public struct ExpeditionSupplies
    {
        public float Food;
        public float Fuel;
        public int Weapons;
        public int Reinforcements;

        public bool MeetsMinimum(ExpeditionSupplies required)
        {
            return Food >= required.Food
                && Fuel >= required.Fuel
                && Weapons >= required.Weapons
                && Reinforcements >= required.Reinforcements;
        }
    }
}
