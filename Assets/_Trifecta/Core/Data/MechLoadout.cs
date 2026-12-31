using System;

namespace Trifecta.Core.Data
{
    /// <summary>
    /// Single modular weapon/part slot for Armored Core-style mech customization.
    /// </summary>
    [Serializable]
    public class MechPartSpec
    {
        public string PartId;
        public string Name;
        public TechTier Tier;
        public float WeightTons;
        public float EnergyDrain;
        public float ArmorPoints;
        public float DamagePerHit;
        public float DemolitionMultiplier;
        public DamageKind DamageKind;
    }

    /// <summary>
    /// Tracks a customizable mech's total load, armor points (AP), energy balance,
    /// boost capability, and structural demolition effectiveness.
    /// </summary>
    [Serializable]
    public class MechLoadout
    {
        public string MechId;
        public string Callsign;
        public TechTier BaseTier;

        public float MaxLoadCapacityTons;
        public float GeneratorOutput;
        public float BaseBoostThrust;

        public MechPartSpec Core;
        public MechPartSpec Legs;
        public MechPartSpec LeftArmWeapon;
        public MechPartSpec RightArmWeapon;
        public MechPartSpec LeftShoulderWeapon;
        public MechPartSpec RightShoulderWeapon;

        public float GetTotalWeightTons()
        {
            float total = 0f;
            if (Core != null) total += Core.WeightTons;
            if (Legs != null) total += Legs.WeightTons;
            if (LeftArmWeapon != null) total += LeftArmWeapon.WeightTons;
            if (RightArmWeapon != null) total += RightArmWeapon.WeightTons;
            if (LeftShoulderWeapon != null) total += LeftShoulderWeapon.WeightTons;
            if (RightShoulderWeapon != null) total += RightShoulderWeapon.WeightTons;
            return total;
        }

        public float GetTotalEnergyDrain()
        {
            float drain = 0f;
            if (Core != null) drain += Core.EnergyDrain;
            if (Legs != null) drain += Legs.EnergyDrain;
            if (LeftArmWeapon != null) drain += LeftArmWeapon.EnergyDrain;
            if (RightArmWeapon != null) drain += RightArmWeapon.EnergyDrain;
            if (LeftShoulderWeapon != null) drain += LeftShoulderWeapon.EnergyDrain;
            if (RightShoulderWeapon != null) drain += RightShoulderWeapon.EnergyDrain;
            return drain;
        }

        public float GetTotalArmorPoints()
        {
            float ap = 0f;
            if (Core != null) ap += Core.ArmorPoints;
            if (Legs != null) ap += Legs.ArmorPoints;
            return ap;
        }

        public float GetDemolitionPower()
        {
            float total = 0f;
            total += GetWeaponDemolition(LeftArmWeapon);
            total += GetWeaponDemolition(RightArmWeapon);
            total += GetWeaponDemolition(LeftShoulderWeapon);
            total += GetWeaponDemolition(RightShoulderWeapon);
            return total;
        }

        private static float GetWeaponDemolition(MechPartSpec part)
        {
            if (part == null) return 0f;
            float mult = part.DemolitionMultiplier > 0f ? part.DemolitionMultiplier : 1f;
            return part.DamagePerHit * mult;
        }

        public bool IsOverweight()
        {
            return GetTotalWeightTons() > MaxLoadCapacityTons;
        }

        public bool IsEnergyDeficit()
        {
            return GetTotalEnergyDrain() > GeneratorOutput;
        }

        /// <summary>
        /// Effective boost speed factor (lower when heavy, penalized if overweight).
        /// </summary>
        public float GetMobilityFactor()
        {
            if (MaxLoadCapacityTons <= 0f) return 0f;
            float loadRatio = GetTotalWeightTons() / MaxLoadCapacityTons;
            if (loadRatio > 1f)
            {
                return Math.Max(0.2f, 0.55f - (loadRatio - 1f));
            }
            return Math.Max(0.45f, 1.25f - (loadRatio * 0.65f));
        }

        public float GetEnergyRecoveryRate()
        {
            float surplus = GeneratorOutput - GetTotalEnergyDrain();
            if (surplus <= 0f) return 5f;
            return 10f + (surplus * 0.5f);
        }
    }
}