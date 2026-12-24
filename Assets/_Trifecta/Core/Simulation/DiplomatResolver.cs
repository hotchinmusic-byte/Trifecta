using Trifecta.Core.Data;

namespace Trifecta.Core.Simulation
{
    public enum DiplomaticOutcome
    {
        AutoSurrender,
        Standoff,
        NegotiationRequired,
        HostileRefusal
    }

    public struct DiplomaticCheckResult
    {
        public DiplomaticOutcome Outcome;
        public string Summary;
    }

    /// <summary>
    /// Resolves Diplomat intimidation and alliance checks using equipped Gear Combat Level
    /// versus the target's combat level and faction loyalty.
    /// </summary>
    public static class DiplomatResolver
    {
        public const float HighLoyaltyStandoffThreshold = 70f;

        public static DiplomaticCheckResult Evaluate(UnitRecord diplomat, int targetCombatLevel, float targetFactionLoyalty)
        {
            int diff = diplomat.GearCombatLevel - targetCombatLevel;

            if (diff >= 2)
            {
                return new DiplomaticCheckResult
                {
                    Outcome = DiplomaticOutcome.AutoSurrender,
                    Summary = "Target yields immediately due to overwhelming combat gear advantage."
                };
            }

            if (diff == 1)
            {
                if (targetFactionLoyalty >= HighLoyaltyStandoffThreshold)
                {
                    return new DiplomaticCheckResult
                    {
                        Outcome = DiplomaticOutcome.Standoff,
                        Summary = "Target is outgunned but highly loyal — standoff triggered."
                    };
                }

                return new DiplomaticCheckResult
                {
                    Outcome = DiplomaticOutcome.AutoSurrender,
                    Summary = "Target backs down and accepts diplomatic terms."
                };
            }

            if (diff == 0)
            {
                return new DiplomaticCheckResult
                {
                    Outcome = DiplomaticOutcome.NegotiationRequired,
                    Summary = "Evenly matched — requires reputation, credits, or trade incentives."
                };
            }

            return new DiplomaticCheckResult
            {
                Outcome = DiplomaticOutcome.HostileRefusal,
                Summary = "Diplomat is outgunned — target refuses demands or turns hostile."
            };
        }
    }
}
