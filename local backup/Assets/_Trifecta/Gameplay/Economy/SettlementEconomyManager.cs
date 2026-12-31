using System;
using System.Collections.Generic;
using UnityEngine;
using Trifecta.Core.Data;
using Trifecta.Core.Economy;
using Trifecta.Core.Simulation;

namespace Trifecta.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class SettlementEconomyManager : MonoBehaviour
    {
        public static SettlementEconomyManager Instance { get; private set; }

        [Header("Progression")]
        public SettlementTier settlementTier = SettlementTier.Camp;
        public SettlementDomain settlementDomain = SettlementDomain.Land;
        public TechTier highestUnlockedTech = TechTier.Tier1_BronzeSalvage;
        public int activeTradesmanLevel = 2;
        public int diplomatGearCombatLevel = 2;
        public string defaultAlliedSettlementId = "sector01_haven";

        public ResourceInventory Inventory { get; private set; }
        public SettlementWorldCoordinator Coordinator { get; private set; }

        public event Action<string, Color> OnEconomyNotification;
        public event Action OnInventoryUpdated;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            InitializeDefaults();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void InitializeDefaults()
        {
            if (Inventory == null)
            {
                Inventory = ResourceInventory.CreateStarterInventory();
                Inventory.OnResourceChanged += HandleResourceChanged;
            }

            if (Coordinator == null)
            {
                Coordinator = new SettlementWorldCoordinator(Inventory);
                Coordinator.SeedDefaultSettlements();
            }
        }

        private void HandleResourceChanged(ResourceType type, int amount)
        {
            OnInventoryUpdated?.Invoke();
        }

        public ResourceCost GetBuildCost(StructureCategory category, TechTier tier)
        {
            EnsureReady();
            return ResourceInventory.GetBuildCost(category, tier);
        }

        public bool CanAffordBuild(StructureCategory category, TechTier tier, out string missingSummary)
        {
            EnsureReady();
            ResourceCost cost = ResourceInventory.GetBuildCost(category, tier);
            if (Inventory.CanAfford(cost))
            {
                missingSummary = string.Empty;
                return true;
            }

            var missing = new List<string>();
            for (int i = 0; i < cost.Entries.Count; i++)
            {
                ResourceEntry entry = cost.Entries[i];
                int have = Inventory.GetAmount(entry.Type);
                if (entry.Amount > 0 && have < entry.Amount)
                    missing.Add((entry.Amount - have) + " " + ResourceCost.ShortName(entry.Type));
            }
            missingSummary = "Need " + string.Join(", ", missing);
            return false;
        }

        public bool TrySpendForBuild(StructureCategory category, TechTier tier, out string missingSummary)
        {
            EnsureReady();
            ResourceCost cost = ResourceInventory.GetBuildCost(category, tier);
            bool ok = Inventory.TrySpend(cost, out missingSummary);
            if (ok && (int)tier > (int)highestUnlockedTech)
                highestUnlockedTech = tier;
            return ok;
        }

        public bool TryRepairStructure(StructureBridge bridge, float repairAmount, out string status)
        {
            EnsureReady();
            if (bridge == null)
            {
                status = "No structure selected.";
                return false;
            }

            float missingHp = Mathf.Max(0f, bridge.Record.MaxHp - bridge.Record.CurrentHp);
            if (missingHp <= 0.1f)
            {
                status = $"{bridge.name} is already intact.";
                return false;
            }

            float actualRepair = Mathf.Min(repairAmount, missingHp);
            ResourceCost cost = ResourceInventory.GetRepairCost(actualRepair, bridge.Record.Tier);
            if (!Inventory.TrySpend(cost, out string missing))
            {
                status = $"Repair blocked: {missing}";
                Notify(status, new Color(1f, 0.45f, 0.35f));
                return false;
            }

            RepairResult result = bridge.Repair(actualRepair);
            status = $"Repaired {bridge.name} (+{result.RepairedAmount:0} HP) for {cost.FormatShort()}.";
            Notify(status, new Color(0.45f, 0.92f, 0.6f));
            return true;
        }

        public void AwardSalvage(List<SalvageDrop> drops, string sourceName)
        {
            EnsureReady();
            if (drops == null || drops.Count == 0) return;

            Coordinator.CollectSalvage(drops);
            var parts = new string[drops.Count];
            for (int i = 0; i < drops.Count; i++)
            {
                parts[i] = $"+{drops[i].Amount} {ResourceCost.ShortName(drops[i].Resource)}";
            }
            Notify($"Salvaged {string.Join(", ", parts)} from {sourceName}", new Color(1f, 0.85f, 0.35f));
        }

        public DiplomaticCheckResult EvaluateDiplomacy(int targetCombatLevel, float targetLoyalty, string settlementId = null)
        {
            EnsureReady();
            DiplomaticCheckResult result = Coordinator.RunDiplomaticCheck(
                diplomatGearCombatLevel,
                targetCombatLevel,
                targetLoyalty,
                settlementId);

            Color col = result.Outcome == DiplomaticOutcome.AutoSurrender
                ? new Color(0.4f, 0.95f, 0.6f)
                : result.Outcome == DiplomaticOutcome.HostileRefusal
                    ? new Color(1f, 0.4f, 0.35f)
                    : new Color(1f, 0.8f, 0.35f);

            Notify($"[DIPLOMACY: {result.Outcome}] {result.Summary}", col);
            return result;
        }

        public UpliftResult TryUpliftAlliedSettlement()
        {
            EnsureReady();
            UpliftResult result = Coordinator.RunTradesmanUplift(defaultAlliedSettlementId, activeTradesmanLevel);
            Color col = result.Upgraded
                ? new Color(0.45f, 0.92f, 1f)
                : new Color(1f, 0.82f, 0.4f);

            Notify($"[UPLIFT] {result.Message}" + (result.CreditsEarned > 0 ? $" (+{result.CreditsEarned} Cr)" : ""), col);
            if (result.Upgraded && (int)result.NewTechTier > (int)highestUnlockedTech)
                highestUnlockedTech = result.NewTechTier;
            return result;
        }

        public void RestoreResources(List<ResourceEntry> entries)
        {
            EnsureReady();
            if (entries == null || entries.Count == 0) return;
            var copy = new ResourceInventory();
            copy.Balances = new List<ResourceEntry>(entries);
            copy.EnsureAllTypesInitialized();
            Inventory.CopyFrom(copy);
        }

        public void Notify(string message, Color color)
        {
            OnEconomyNotification?.Invoke(message, color);
        }

        private void EnsureReady()
        {
            if (Inventory == null || Coordinator == null)
                InitializeDefaults();
        }
    }
}

