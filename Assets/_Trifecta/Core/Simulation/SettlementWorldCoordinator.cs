using System;
using System.Collections.Generic;
using Trifecta.Core.Data;
using Trifecta.Core.Economy;

namespace Trifecta.Core.Simulation
{
    /// <summary>
    /// Coordinates economy balances, allied/rival AI settlements, diplomacy checks,
    /// and traveling tradesman tech uplifts in pure C#.
    /// </summary>
    public class SettlementWorldCoordinator
    {
        public ResourceInventory Inventory { get; private set; }
        public List<SettlementEconomyState> Settlements { get; private set; }

        public SettlementWorldCoordinator(ResourceInventory inventory)
        {
            Inventory = inventory ?? ResourceInventory.CreateStarterInventory();
            Settlements = new List<SettlementEconomyState>();
        }

        public void SeedDefaultSettlements()
        {
            Settlements.Clear();
            Settlements.Add(new SettlementEconomyState
            {
                SettlementId = "sector01_haven",
                Name = "Dusthaven Outpost",
                Faction = FactionId.AlliedSurvivors,
                CurrentTechTier = TechTier.Tier1_BronzeSalvage,
                IsAlliedWithPlayer = true,
                HasSustainedSupplies = true,
                TradeDiscountPercent = 8f,
                AvailableCredits = 300
            });
            Settlements.Add(new SettlementEconomyState
            {
                SettlementId = "sector01_ironwall",
                Name = "Ironwall Claim",
                Faction = FactionId.RivalFaction,
                CurrentTechTier = TechTier.Tier2_Industrial,
                IsAlliedWithPlayer = false,
                HasSustainedSupplies = false,
                TradeDiscountPercent = 0f,
                AvailableCredits = 600
            });
        }

        public SettlementEconomyState GetSettlement(string settlementId)
        {
            for (int i = 0; i < Settlements.Count; i++)
            {
                if (Settlements[i].SettlementId == settlementId)
                    return Settlements[i];
            }
            return null;
        }

        public void CollectSalvage(List<SalvageDrop> drops)
        {
            if (drops == null) return;
            for (int i = 0; i < drops.Count; i++)
            {
                if (drops[i].Amount > 0)
                    Inventory.Add(drops[i].Resource, drops[i].Amount);
            }
        }

        public DiplomaticCheckResult RunDiplomaticCheck(
            int diplomatGearCombatLevel,
            int targetCombatLevel,
            float targetFactionLoyalty,
            string settlementId = null)
        {
            var diplomat = new UnitRecord("active_diplomat", "Commander", UnitClass.Diplomat, FactionId.Player)
            {
                GearCombatLevel = Math.Max(1, Math.Min(4, diplomatGearCombatLevel)),
                Level = Math.Max(1, Math.Min(4, diplomatGearCombatLevel))
            };

            DiplomaticCheckResult result = DiplomatResolver.Evaluate(diplomat, targetCombatLevel, targetFactionLoyalty);

            if (!string.IsNullOrEmpty(settlementId) && result.Outcome == DiplomaticOutcome.AutoSurrender)
            {
                SettlementEconomyState target = GetSettlement(settlementId);
                if (target != null)
                    target.IsAlliedWithPlayer = true;
            }

            return result;
        }

        public UpliftResult RunTradesmanUplift(string settlementId, int tradesmanLevel)
        {
            SettlementEconomyState settlement = GetSettlement(settlementId);
            if (settlement == null)
            {
                return new UpliftResult
                {
                    Upgraded = false,
                    NewTechTier = TechTier.Tier1_BronzeSalvage,
                    CreditsEarned = 0,
                    Message = "Settlement not found: " + settlementId
                };
            }

            var upkeepCost = new ResourceCost(
                new ResourceEntry(ResourceType.ScrapMetal, 20),
                new ResourceEntry(ResourceType.Fuel, 10));

            bool suppliesDelivered = Inventory.TrySpend(upkeepCost, out _);

            var tradesman = new UnitRecord("active_tradesman", "Field Tradesman", UnitClass.TravelingTradesman, FactionId.Player)
            {
                Level = Math.Max(1, Math.Min(4, tradesmanLevel))
            };

            UpliftResult result = SettlementUpliftSim.ApplyTravelingTradesmanVisit(tradesman, settlement, suppliesDelivered);
            if (result.CreditsEarned > 0)
            {
                Inventory.Add(ResourceType.Credits, result.CreditsEarned);
            }

            return result;
        }
    }
}

