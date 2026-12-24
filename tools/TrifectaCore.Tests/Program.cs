using System;
using System.Collections.Generic;
using Trifecta.Core.Data;
using Trifecta.Core.Persistence;
using Trifecta.Core.Simulation;

namespace TrifectaCore.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("Destructible cover & mining salvage", TestDestructibleSegment);
            Run("Bunker tunnel breach with BunkerBuster", TestBunkerTunnelBreach);
            Run("Mech loadout weight, EN & mobility", TestMechLoadout);
            Run("Diplomat intimidation & loyalty standoff", TestDiplomatStandoff);
            Run("AI village tech uplift by Traveling Tradesman", TestSettlementUplift);
            Run("Portable settlement conflict check & Abandon Camp", TestPortableSettlementAndAbandon);
            Run("Solo clean-shutdown sentinel (power-cycle reset)", TestShutdownSentinel);

            Console.WriteLine();
            Console.WriteLine("Results: " + _passed + " passed, " + _failed + " failed.");
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name + " -> " + ex.Message);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void TestDestructibleSegment()
        {
            var barrier = new DestructibleSegment(
                "wall-1",
                StructureCategory.CoverBarrier,
                100f,
                5f,
                true,
                false,
                ResourceType.ScrapMetal,
                20);

            Assert(barrier.ProvidesCover, "Intact barrier should provide cover.");
            DamageResult hit1 = barrier.ApplyDamage(40f, DamageKind.Ballistic);
            Assert(hit1.NewState == DamageState.Damaged, "Expected Damaged state after partial hit.");
            Assert(barrier.ProvidesCover, "Damaged barrier should still provide cover.");

            DamageResult hit2 = barrier.ApplyDamage(60f, DamageKind.Explosive);
            Assert(hit2.WasBreachedOrDestroyed, "Expected barrier to be destroyed.");
            Assert(hit2.NewState == DamageState.Rubble, "Expected Rubble state.");
            Assert(!barrier.ProvidesCover, "Destroyed barrier must no longer provide cover.");
            Assert(hit2.SalvageDrops.Count == 1 && hit2.SalvageDrops[0].Resource == ResourceType.ScrapMetal,
                "Expected ScrapMetal salvage drop on destruction.");
        }

        private static void TestBunkerTunnelBreach()
        {
            var seal = new DestructibleSegment(
                "tunnel-01",
                StructureCategory.BunkerTunnelSeal,
                200f,
                10f,
                true,
                true,
                ResourceType.Alloy,
                40);

            Assert(!seal.TunnelIsOpen, "Sealed tunnel must start closed.");
            DamageResult breach = seal.ApplyDamage(110f, DamageKind.BunkerBuster);
            Assert(breach.NewState == DamageState.Breached, "Bunker buster should breach tunnel seal.");
            Assert(seal.TunnelIsOpen, "Tunnel should be open after breach.");
            Assert(breach.SalvageDrops[0].Amount == 50, "Expected 1.25x demolition salvage yield (50 Alloy).");
        }

        private static void TestMechLoadout()
        {
            var mech = new MechLoadout
            {
                MechId = "ac-01",
                Callsign = "SCRAP-STRIDER",
                BaseTier = TechTier.Tier1_BronzeSalvage,
                MaxLoadCapacityTons = 100f,
                GeneratorOutput = 1000f,
                BaseBoostThrust = 250f,
                Core = new MechPartSpec { WeightTons = 40f, EnergyDrain = 300f, ArmorPoints = 1800f },
                Legs = new MechPartSpec { WeightTons = 25f, EnergyDrain = 200f, ArmorPoints = 1200f },
                LeftArmWeapon = new MechPartSpec { WeightTons = 15f, EnergyDrain = 150f },
                RightArmWeapon = new MechPartSpec { WeightTons = 10f, EnergyDrain = 150f }
            };

            Assert(mech.GetTotalWeightTons() == 90f, "Expected 90t total weight.");
            Assert(!mech.IsOverweight(), "90t should fit under 100t cap.");
            Assert(!mech.IsEnergyDeficit(), "800 EN should fit under 1000 output.");
            Assert(mech.GetTotalArmorPoints() == 3000f, "Expected 3000 AP.");
            float normalMobility = mech.GetMobilityFactor();

            mech.RightShoulderWeapon = new MechPartSpec { WeightTons = 25f, EnergyDrain = 300f };
            Assert(mech.IsOverweight(), "115t should exceed 100t cap.");
            Assert(mech.IsEnergyDeficit(), "1100 EN should exceed 1000 output.");
            Assert(mech.GetMobilityFactor() < normalMobility, "Overweight mech must lose mobility.");
        }

        private static void TestDiplomatStandoff()
        {
            var diplomat = new UnitRecord("u-dip", "Vex", UnitClass.Diplomat, FactionId.Player)
            {
                GearCombatLevel = 3
            };

            Assert(DiplomatResolver.Evaluate(diplomat, 1, 95f).Outcome == DiplomaticOutcome.AutoSurrender,
                "Level 3 vs Level 1 should auto-surrender.");
            Assert(DiplomatResolver.Evaluate(diplomat, 2, 85f).Outcome == DiplomaticOutcome.Standoff,
                "Level 3 vs high-loyalty Level 2 should trigger standoff.");
            Assert(DiplomatResolver.Evaluate(diplomat, 2, 40f).Outcome == DiplomaticOutcome.AutoSurrender,
                "Level 3 vs low-loyalty Level 2 should surrender.");
            Assert(DiplomatResolver.Evaluate(diplomat, 3, 50f).Outcome == DiplomaticOutcome.NegotiationRequired,
                "Even levels should require negotiation.");
            Assert(DiplomatResolver.Evaluate(diplomat, 4, 50f).Outcome == DiplomaticOutcome.HostileRefusal,
                "Outgunned diplomat should risk hostile refusal.");
        }

        private static void TestSettlementUplift()
        {
            var tradesman = new UnitRecord("u-trd", "Mira", UnitClass.TravelingTradesman, FactionId.Player)
            {
                Level = 4
            };
            var farmVillage = new SettlementEconomyState
            {
                SettlementId = "set-farm-1",
                Name = "Dustbowl Farm",
                Faction = FactionId.AlliedSurvivors,
                CurrentTechTier = TechTier.Tier1_BronzeSalvage,
                IsAlliedWithPlayer = true
            };

            UpliftResult noSupply = SettlementUpliftSim.ApplyTravelingTradesmanVisit(tradesman, farmVillage, false);
            Assert(!noSupply.Upgraded, "Uplift must not trigger without sustained supplies.");

            UpliftResult withSupply = SettlementUpliftSim.ApplyTravelingTradesmanVisit(tradesman, farmVillage, true);
            Assert(withSupply.Upgraded && withSupply.NewTechTier == TechTier.Tier4_FuturisticOrbital,
                "Expected allied farm village to jump to Tier 4 with Level 4 tradesman and supplies.");
            Assert(farmVillage.TradeDiscountPercent > 0f, "Expected discounted allied trade rate.");
        }

        private static void TestPortableSettlementAndAbandon()
        {
            var incoming = new PortableSettlementSnapshot
            {
                OwnerPlayerId = "player-1",
                SettlementTier = SettlementTier.Corporation,
                Domain = SettlementDomain.Land,
                HighestUnlockedTech = TechTier.Tier3_ModernCorp,
                Structures = new List<StructureRecord>
                {
                    new StructureRecord
                    {
                        StructureId = "inc-1",
                        Position = new Vector3Data(10f, 0f, 10f),
                        HalfExtents = new Vector3Data(5f, 3f, 5f),
                        OwnerPlayerId = "player-1",
                        Faction = FactionId.Player
                    }
                }
            };

            var worldClear = new List<StructureRecord>
            {
                new StructureRecord
                {
                    StructureId = "ext-clear",
                    Position = new Vector3Data(100f, 0f, 100f),
                    HalfExtents = new Vector3Data(5f, 3f, 5f)
                }
            };
            Assert(!FootprintConflictChecker.ValidatePlacement(incoming.Structures, worldClear).HasConflicts,
                "Distant structures should not conflict.");

            var worldBlocked = new List<StructureRecord>
            {
                new StructureRecord
                {
                    StructureId = "ext-overlap",
                    Position = new Vector3Data(12f, 0f, 10f),
                    HalfExtents = new Vector3Data(5f, 3f, 5f)
                }
            };
            Assert(FootprintConflictChecker.ValidatePlacement(incoming.Structures, worldBlocked).HasConflicts,
                "Overlapping structures must be flagged as a conflict.");

            incoming.AbandonCamp();
            Assert(incoming.Structures[0].IsDerelict && incoming.Structures[0].Faction == FactionId.NeutralDerelict,
                "Abandoned camp must become neutral derelict.");
        }

        private static void TestShutdownSentinel()
        {
            var state = new SoloWorldResetState
            {
                LastExitWasClean = true,
                EnemySpawnSeed = 1001,
                DefeatedEncounterIds = new List<string> { "convoy-alpha" }
            };

            // Normal boot after graceful quit: keep enemies defeated and keep seed.
            BootEvaluation boot1 = ShutdownSentinel.EvaluateOnBoot(state, 2002);
            Assert(boot1.ShowResumeGame && !boot1.ResetEnemiesAndSpawns,
                "Graceful quit must keep defeated enemies defeated.");
            Assert(state.DefeatedEncounterIds.Count == 1, "Expected defeated encounter to persist.");

            // Graceful menu exit keeps clean flag true.
            ShutdownSentinel.MarkCleanShutdown(state);
            BootEvaluation boot2 = ShutdownSentinel.EvaluateOnBoot(state, 3003);
            Assert(!boot2.ResetEnemiesAndSpawns, "Menu quit must NOT reset enemies.");

            // Do NOT call MarkCleanShutdown (simulates power cycle!).
            BootEvaluation boot3 = ShutdownSentinel.EvaluateOnBoot(state, 4004);
            Assert(boot3.ShowResumeGame && boot3.ResetEnemiesAndSpawns,
                "Ungraceful shutdown (power cycle) must reset enemies & keep Resume Game.");
            Assert(state.DefeatedEncounterIds.Count == 0 && state.EnemySpawnSeed == 4004,
                "Expected defeated list cleared and new procedural spawn seed rolled.");
        }
    }
}
