using System;
using System.Collections.Generic;
using Trifecta.Core.Data;

namespace Trifecta.Core.Economy
{
    [Serializable]
    public struct ResourceEntry
    {
        public ResourceType Type;
        public int Amount;

        public ResourceEntry(ResourceType type, int amount)
        {
            Type = type;
            Amount = amount;
        }
    }

    [Serializable]
    public class ResourceCost
    {
        public List<ResourceEntry> Entries = new List<ResourceEntry>();

        public ResourceCost() { }

        public ResourceCost(params ResourceEntry[] entries)
        {
            if (entries != null)
            {
                Entries.AddRange(entries);
            }
        }

        public string FormatShort()
        {
            if (Entries == null || Entries.Count == 0)
                return "Free";

            var parts = new string[Entries.Count];
            for (int i = 0; i < Entries.Count; i++)
            {
                parts[i] = Entries[i].Amount + " " + ShortName(Entries[i].Type);
            }
            return string.Join(", ", parts);
        }

        public static string ShortName(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.ScrapMetal: return "Scrap";
                case ResourceType.Fuel: return "Fuel";
                case ResourceType.Food: return "Food";
                case ResourceType.Alloy: return "Alloy";
                case ResourceType.Electronics: return "Elec";
                case ResourceType.FirstWaveTech: return "1stW";
                case ResourceType.Credits: return "Cr";
                case ResourceType.WaterReserves: return "Water";
                case ResourceType.Minerals: return "Min";
                case ResourceType.OrganicMatter: return "Org";
                case ResourceType.EnergyGeneration: return "Energy";
                case ResourceType.MechanicalParts: return "Parts";
                case ResourceType.FoodRations: return "Rations";
                case ResourceType.MedicalSupplies: return "Meds";
                case ResourceType.Ammo: return "Ammo";
                default: return type.ToString();
            }
        }
    }

    /// <summary>
    /// Pure C# resource ledger for settlements. Uses a flat serializable entry list
    /// so Unity JsonUtility can persist balances cleanly without dictionary workarounds.
    /// </summary>
    [Serializable]
    public class ResourceInventory
    {
        public List<ResourceEntry> Balances = new List<ResourceEntry>();

        public event Action<ResourceType, int> OnResourceChanged;

        public ResourceInventory()
        {
            EnsureAllTypesInitialized();
        }

        public static ResourceInventory CreateStarterInventory()
        {
            var inv = new ResourceInventory();
            // 9 core lore resources (Level 1 Bronze Age camp starting scarcity)
            inv.SetAmount(ResourceType.ScrapMetal, 180);
            inv.SetAmount(ResourceType.Fuel, 80);
            inv.SetAmount(ResourceType.Food, 90);
            inv.SetAmount(ResourceType.WaterReserves, 100);
            inv.SetAmount(ResourceType.Minerals, 60);
            inv.SetAmount(ResourceType.OrganicMatter, 35);
            inv.SetAmount(ResourceType.EnergyGeneration, 25);
            inv.SetAmount(ResourceType.MechanicalParts, 20);
            inv.SetAmount(ResourceType.Electronics, 15);
            // Tier/tech extras
            inv.SetAmount(ResourceType.Alloy, 25);
            inv.SetAmount(ResourceType.FirstWaveTech, 2);
            inv.SetAmount(ResourceType.Credits, 350);
            // Base proximity resupply provisions
            inv.SetAmount(ResourceType.FoodRations, 45);
            inv.SetAmount(ResourceType.MedicalSupplies, 30);
            inv.SetAmount(ResourceType.Ammo, 120);
            return inv;
        }

        public void EnsureAllTypesInitialized()
        {
            Array values = Enum.GetValues(typeof(ResourceType));
            for (int i = 0; i < values.Length; i++)
            {
                ResourceType t = (ResourceType)values.GetValue(i);
                if (FindIndex(t) < 0)
                {
                    Balances.Add(new ResourceEntry(t, 0));
                }
            }
        }

        public int GetAmount(ResourceType type)
        {
            int idx = FindIndex(type);
            return idx >= 0 ? Balances[idx].Amount : 0;
        }

        public void SetAmount(ResourceType type, int amount)
        {
            int clamped = Math.Max(0, amount);
            int idx = FindIndex(type);
            if (idx >= 0)
                Balances[idx] = new ResourceEntry(type, clamped);
            else
                Balances.Add(new ResourceEntry(type, clamped));

            OnResourceChanged?.Invoke(type, clamped);
        }

        public void Add(ResourceType type, int delta)
        {
            if (delta == 0) return;
            SetAmount(type, GetAmount(type) + delta);
        }

        public bool CanAfford(ResourceCost cost)
        {
            if (cost == null || cost.Entries == null)
                return true;

            for (int i = 0; i < cost.Entries.Count; i++)
            {
                ResourceEntry entry = cost.Entries[i];
                if (entry.Amount > 0 && GetAmount(entry.Type) < entry.Amount)
                    return false;
            }
            return true;
        }

        public bool TrySpend(ResourceCost cost, out string missingSummary)
        {
            missingSummary = string.Empty;
            if (cost == null || cost.Entries == null || cost.Entries.Count == 0)
                return true;

            var missing = new List<string>();
            for (int i = 0; i < cost.Entries.Count; i++)
            {
                ResourceEntry entry = cost.Entries[i];
                int have = GetAmount(entry.Type);
                if (entry.Amount > 0 && have < entry.Amount)
                {
                    missing.Add((entry.Amount - have) + " " + ResourceCost.ShortName(entry.Type));
                }
            }

            if (missing.Count > 0)
            {
                missingSummary = "Need " + string.Join(", ", missing);
                return false;
            }

            for (int i = 0; i < cost.Entries.Count; i++)
            {
                ResourceEntry entry = cost.Entries[i];
                if (entry.Amount > 0)
                {
                    SetAmount(entry.Type, GetAmount(entry.Type) - entry.Amount);
                }
            }

            return true;
        }

        public void CopyFrom(ResourceInventory other)
        {
            if (other == null) return;
            Balances.Clear();
            for (int i = 0; i < other.Balances.Count; i++)
            {
                Balances.Add(other.Balances[i]);
            }
            EnsureAllTypesInitialized();
            for (int i = 0; i < Balances.Count; i++)
            {
                OnResourceChanged?.Invoke(Balances[i].Type, Balances[i].Amount);
            }
        }

        public static ResourceCost GetBuildCost(StructureCategory category, TechTier tier)
        {
            int t = Math.Max(1, (int)tier);
            switch (category)
            {
                case StructureCategory.Shelter:
                    return new ResourceCost(
                        new ResourceEntry(ResourceType.ScrapMetal, 20 * t),
                        new ResourceEntry(ResourceType.Food, 5 * t));
                case StructureCategory.DefenseWall:
                    return new ResourceCost(
                        new ResourceEntry(ResourceType.ScrapMetal, 25 * t),
                        new ResourceEntry(ResourceType.Alloy, Math.Max(0, (t - 1) * 8)));
                case StructureCategory.CoverBarrier:
                    return new ResourceCost(
                        new ResourceEntry(ResourceType.ScrapMetal, 10 * t));
                case StructureCategory.Factory:
                    return new ResourceCost(
                        new ResourceEntry(ResourceType.ScrapMetal, 45 * t),
                        new ResourceEntry(ResourceType.Fuel, 15 * t),
                        new ResourceEntry(ResourceType.Alloy, 10 * t));
                case StructureCategory.ResearchLab:
                    return new ResourceCost(
                        new ResourceEntry(ResourceType.ScrapMetal, 35 * t),
                        new ResourceEntry(ResourceType.Electronics, 10 * t),
                        new ResourceEntry(ResourceType.Credits, 60 * t));
                case StructureCategory.SupplyDepot:
                    return new ResourceCost(
                        new ResourceEntry(ResourceType.ScrapMetal, 30 * t),
                        new ResourceEntry(ResourceType.Fuel, 10 * t));
                case StructureCategory.BunkerTunnelSeal:
                    return new ResourceCost(
                        new ResourceEntry(ResourceType.ScrapMetal, 40 * t),
                        new ResourceEntry(ResourceType.Alloy, 12 * t));
                case StructureCategory.PortDock:
                case StructureCategory.OffshoreRig:
                    return new ResourceCost(
                        new ResourceEntry(ResourceType.ScrapMetal, 55 * t),
                        new ResourceEntry(ResourceType.Fuel, 20 * t),
                        new ResourceEntry(ResourceType.Alloy, 15 * t));
                case StructureCategory.OrbitalUplink:
                    return new ResourceCost(
                        new ResourceEntry(ResourceType.Alloy, 30 * t),
                        new ResourceEntry(ResourceType.Electronics, 20 * t),
                        new ResourceEntry(ResourceType.FirstWaveTech, Math.Max(1, t - 1)));
                case StructureCategory.ResourceNode:
                default:
                    return new ResourceCost(
                        new ResourceEntry(ResourceType.ScrapMetal, 15 * t));
            }
        }

        public static ResourceCost GetRepairCost(float missingHp, TechTier tier)
        {
            if (missingHp <= 0.1f)
                return new ResourceCost();

            int scrap = Math.Max(1, (int)Math.Ceiling((missingHp / 25f) * Math.Max(1, (int)tier)));
            return new ResourceCost(new ResourceEntry(ResourceType.ScrapMetal, scrap));
        }

        private int FindIndex(ResourceType type)
        {
            for (int i = 0; i < Balances.Count; i++)
            {
                if (Balances[i].Type == type)
                    return i;
            }
            return -1;
        }
    }
}

