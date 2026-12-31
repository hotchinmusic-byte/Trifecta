using System.Collections.Generic;
using NUnit.Framework;
using Trifecta.Core.Data;
using Trifecta.Core.Economy;
using Trifecta.Core.Persistence;
using Trifecta.Core.Simulation;

namespace Trifecta.Core.Tests
{
    public class TrifectaCoreTests
    {
        [Test]
        public void ResourceInventory_SpendAndRefund_TracksBalancesAndRejectsShortfalls()
        {
            var inv = ResourceInventory.CreateStarterInventory();
            int startScrap = inv.GetAmount(ResourceType.ScrapMetal);

            ResourceCost shelterCost = ResourceInventory.GetBuildCost(StructureCategory.Shelter, TechTier.Tier1_BronzeSalvage);
            Assert.IsTrue(inv.CanAfford(shelterCost));
            Assert.IsTrue(inv.TrySpend(shelterCost, out string missing));
            Assert.IsEmpty(missing);
            Assert.AreEqual(startScrap - 20, inv.GetAmount(ResourceType.ScrapMetal));

            var hugeCost = new ResourceCost(new ResourceEntry(ResourceType.FirstWaveTech, 999));
            Assert.IsFalse(inv.CanAfford(hugeCost));
            Assert.IsFalse(inv.TrySpend(hugeCost, out missing));
            Assert.IsNotEmpty(missing);
        }

        [Test]
        public void DestructibleSegment_DamageBreachAndRepair_UpdatesStateAndSalvage()
        {
            var wall = new DestructibleSegment(
                "wall_01",
                StructureCategory.BunkerTunnelSeal,
                maxHp: 200f,
                armorThreshold: 10f,
                isCover: true,
                isTunnelSeal: true,
                primarySalvageType: ResourceType.ScrapMetal,
                baseSalvageOnDestroy: 20);

            Assert.IsTrue(wall.ProvidesCover);
            Assert.IsFalse(wall.TunnelIsOpen);

            DamageResult breach = wall.ApplyDamage(150f, DamageKind.BunkerBuster);
            Assert.IsTrue(breach.WasBreachedOrDestroyed);
            Assert.AreEqual(DamageState.Breached, breach.NewState);
            Assert.IsTrue(wall.TunnelIsOpen);
            Assert.IsFalse(wall.ProvidesCover);
            Assert.AreEqual(1, breach.SalvageDrops.Count);
            Assert.AreEqual(25, breach.SalvageDrops[0].Amount);

            RepairResult repair = wall.Repair(150f);
            Assert.AreEqual(150f, repair.RepairedAmount, 0.01f);
            Assert.AreEqual(DamageState.Intact, repair.NewState);
            Assert.IsTrue(wall.ProvidesCover);
            Assert.IsFalse(wall.TunnelIsOpen);
        }

        [Test]
        public void SettlementSaveService_ValidatesAndDetectsDuplicatesAndInvalidExtents()
        {
            var records = new List<StructureRecord>
            {
                new StructureRecord
                {
                    StructureId = "s1",
                    Category = StructureCategory.Shelter,
                    Tier = TechTier.Tier2_Industrial,
                    Position = new Vector3Data(10f, 2f, 10f),
                    HalfExtents = new Vector3Data(4f, 2f, 4f),
                    CurrentHp = 200f,
                    MaxHp = 200f
                }
            };

            PortableSettlementSnapshot snap = SettlementSaveService.BuildPortableSnapshot(
                "player_1", SettlementTier.Settlement, SettlementDomain.Land, records);

            Assert.AreEqual(TechTier.Tier2_Industrial, snap.HighestUnlockedTech);
            Assert.IsTrue(SettlementSaveService.ValidateSnapshot(snap).IsValid);

            snap.Structures.Add(SettlementSaveService.CloneRecord(records[0]));
            Assert.IsFalse(SettlementSaveService.ValidateSnapshot(snap).IsValid);

            snap.Structures.RemoveAt(1);
            snap.Structures[0].HalfExtents = new Vector3Data(0f, 2f, 4f);
            Assert.IsFalse(SettlementSaveService.ValidateSnapshot(snap).IsValid);
        }

        [Test]
        public void FootprintConflictChecker_DetectsOverlapWithSafetyPadding()
        {
            var existing = new List<StructureRecord>
            {
                new StructureRecord
                {
                    StructureId = "existing_1",
                    Position = new Vector3Data(0f, 2f, 0f),
                    HalfExtents = new Vector3Data(4f, 2f, 4f)
                }
            };
            var incomingBlocked = new List<StructureRecord>
            {
                new StructureRecord
                {
                    StructureId = "incoming_1",
                    Position = new Vector3Data(8.2f, 2f, 0f),
                    HalfExtents = new Vector3Data(4f, 2f, 4f)
                }
            };
            var incomingClear = new List<StructureRecord>
            {
                new StructureRecord
                {
                    StructureId = "incoming_2",
                    Position = new Vector3Data(10f, 2f, 0f),
                    HalfExtents = new Vector3Data(4f, 2f, 4f)
                }
            };

            Assert.IsTrue(FootprintConflictChecker.ValidatePlacement(incomingBlocked, existing, 0.5f).HasConflicts);
            Assert.IsFalse(FootprintConflictChecker.ValidatePlacement(incomingClear, existing, 0.5f).HasConflicts);
        }

        [Test]
        public void SettlementWorldCoordinator_DiplomacyAndTradesmanUplift_WorkEndToEnd()
        {
            var inv = ResourceInventory.CreateStarterInventory();
            var coord = new SettlementWorldCoordinator(inv);
            coord.SeedDefaultSettlements();

            DiplomaticCheckResult surrender = coord.RunDiplomaticCheck(3, 1, 50f, "sector01_ironwall");
            Assert.AreEqual(DiplomaticOutcome.AutoSurrender, surrender.Outcome);
            Assert.IsTrue(coord.GetSettlement("sector01_ironwall").IsAlliedWithPlayer);

            DiplomaticCheckResult standoff = coord.RunDiplomaticCheck(2, 1, 85f);
            Assert.AreEqual(DiplomaticOutcome.Standoff, standoff.Outcome);

            int creditsBefore = inv.GetAmount(ResourceType.Credits);
            UpliftResult uplift = coord.RunTradesmanUplift("sector01_haven", tradesmanLevel: 2);
            Assert.IsTrue(uplift.Upgraded);
            Assert.AreEqual(TechTier.Tier2_Industrial, uplift.NewTechTier);
            Assert.Greater(inv.GetAmount(ResourceType.Credits), creditsBefore);
        }

        [Test]
        public void ShutdownSentinel_ResetsOnlyAfterUngracefulExit()
        {
            var state = new SoloWorldResetState { LastExitWasClean = true, EnemySpawnSeed = 100 };
            state.DefeatedEncounterIds.Add("boss_01");

            BootEvaluation cleanBoot = ShutdownSentinel.EvaluateOnBoot(state, 999);
            Assert.IsFalse(cleanBoot.ResetEnemiesAndSpawns);
            Assert.AreEqual(100, cleanBoot.ActiveEnemySpawnSeed);
            Assert.AreEqual(1, state.DefeatedEncounterIds.Count);

            // Power cut: LastExitWasClean is already false after EvaluateOnBoot.
            BootEvaluation crashBoot = ShutdownSentinel.EvaluateOnBoot(state, 555);
            Assert.IsTrue(crashBoot.ResetEnemiesAndSpawns);
            Assert.AreEqual(555, crashBoot.ActiveEnemySpawnSeed);
            Assert.IsEmpty(state.DefeatedEncounterIds);

            ShutdownSentinel.MarkCleanShutdown(state);
            Assert.IsTrue(state.LastExitWasClean);
        }

        [Test]
        public void ResourceInventory_ContainsLoreResourcesAndBaseProvisions()
        {
            var inv = ResourceInventory.CreateStarterInventory();
            Assert.Greater(inv.GetAmount(ResourceType.WaterReserves), 0);
            Assert.Greater(inv.GetAmount(ResourceType.Minerals), 0);
            Assert.Greater(inv.GetAmount(ResourceType.OrganicMatter), 0);
            Assert.Greater(inv.GetAmount(ResourceType.EnergyGeneration), 0);
            Assert.Greater(inv.GetAmount(ResourceType.MechanicalParts), 0);
            Assert.Greater(inv.GetAmount(ResourceType.FoodRations), 0);
            Assert.Greater(inv.GetAmount(ResourceType.MedicalSupplies), 0);
            Assert.Greater(inv.GetAmount(ResourceType.Ammo), 0);
        }
    }
}

