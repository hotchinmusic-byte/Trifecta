using System;
using Trifecta.Core.Data;

namespace Trifecta.Core.Simulation
{
    /// <summary>
    /// Tracks an AI-controlled or allied settlement's tech level, alliance standing,
    /// upkeep supply status, and trade discount rate.
    /// </summary>
    [Serializable]
    public class SettlementEconomyState
    {
        public string SettlementId;
        public string Name;
        public FactionId Faction;
        public TechTier CurrentTechTier;
        public bool IsAlliedWithPlayer;
        public bool HasSustainedSupplies;
        public float TradeDiscountPercent;
        public int AvailableCredits;
    }

    public struct UpliftResult
    {
        public bool Upgraded;
        public TechTier NewTechTier;
        public int CreditsEarned;
        public string Message;
    }

    /// <summary>
    /// Simulates a Traveling Tradesman / Engineer upgrading an allied settlement's tech tier
    /// (for example, turning a Bronze Age farming village into a mechanized/automated hub)
    /// as long as alliance and supply requirements are satisfied.
    /// </summary>
    public static class SettlementUpliftSim
    {
        public static UpliftResult ApplyTravelingTradesmanVisit(
            UnitRecord tradesman,
            SettlementEconomyState settlement,
            bool suppliesDelivered)
        {
            if (tradesman.UnitClass != UnitClass.TravelingTradesman && tradesman.UnitClass != UnitClass.Engineer)
            {
                return new UpliftResult
                {
                    Upgraded = false,
                    NewTechTier = settlement.CurrentTechTier,
                    CreditsEarned = 0,
                    Message = "Only a Traveling Tradesman or Engineer can uplift settlement technology."
                };
            }

            if (!settlement.IsAlliedWithPlayer)
            {
                return new UpliftResult
                {
                    Upgraded = false,
                    NewTechTier = settlement.CurrentTechTier,
                    CreditsEarned = 0,
                    Message = "Settlement is not allied — broker an alliance with a Diplomat first."
                };
            }

            settlement.HasSustainedSupplies = suppliesDelivered;
            int credits = tradesman.Level * 250;
            settlement.AvailableCredits += credits;

            if (!suppliesDelivered)
            {
                return new UpliftResult
                {
                    Upgraded = false,
                    NewTechTier = settlement.CurrentTechTier,
                    CreditsEarned = credits / 2,
                    Message = "Job completed for partial pay, but tech uplift requires sustained supplies."
                };
            }

            int targetTier = Math.Min(4, Math.Max((int)TechTier.Tier1_BronzeSalvage, tradesman.Level));
            if (targetTier > (int)settlement.CurrentTechTier)
            {
                settlement.CurrentTechTier = (TechTier)targetTier;
                settlement.TradeDiscountPercent = Math.Min(35f, targetTier * 8f);
                return new UpliftResult
                {
                    Upgraded = true,
                    NewTechTier = settlement.CurrentTechTier,
                    CreditsEarned = credits,
                    Message = settlement.Name + " upgraded to " + settlement.CurrentTechTier + "!"
                };
            }

            return new UpliftResult
            {
                Upgraded = false,
                NewTechTier = settlement.CurrentTechTier,
                CreditsEarned = credits,
                Message = settlement.Name + " is already at or above the tradesman's tier."
            };
        }
    }
}
