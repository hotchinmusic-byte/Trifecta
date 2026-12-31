using System.Collections.Generic;
using UnityEngine;
using Trifecta.Core.Data;
using Trifecta.Core.Economy;

namespace Trifecta.Gameplay
{
    public enum DepositVisualKind
    {
        ScrapPile,
        FuelSiloCluster,
        FoodSupplyCache,
        AlloyOreVein,
        ElectronicsRelayWreck,
        FirstWaveRelicPod,
        LootCrateCache
    }

    /// <summary>
    /// Interactive resource deposit or lootable cache placed across the sector map.
    /// Friendly NPCs or the possessed player can harvest/loot it into SettlementEconomyManager.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResourceDepositNode : MonoBehaviour
    {
        [Header("Deposit Identity")]
        public string displayName = "Scrap Pile";
        public ResourceType resourceType = ResourceType.ScrapMetal;
        public DepositVisualKind visualKind = DepositVisualKind.ScrapPile;
        public bool isLootCache = false;
        public int bonusCredits = 0;

        [Header("Yield & State")]
        public int maxAmount = 120;
        public int remainingAmount = 120;
        public int harvestPerCycle = 12;
        public float harvestRadius = 5.5f;

        public bool IsDepleted => remainingAmount <= 0;

        private static readonly List<ResourceDepositNode> _allNodes = new List<ResourceDepositNode>();
        public static IReadOnlyList<ResourceDepositNode> AllNodes => _allNodes;

        private Vector3 _initialScale = Vector3.one;

        private void OnEnable()
        {
            if (!_allNodes.Contains(this))
                _allNodes.Add(this);
        }

        private void OnDisable()
        {
            _allNodes.Remove(this);
        }

        private void Awake()
        {
            _initialScale = transform.localScale;
            if (remainingAmount <= 0 && maxAmount > 0)
                remainingAmount = maxAmount;
        }

        public int Harvest(int requestedAmount = 0)
        {
            if (IsDepleted) return 0;

            int amount = requestedAmount > 0 ? requestedAmount : harvestPerCycle;
            int taken = Mathf.Min(remainingAmount, amount);
            remainingAmount -= taken;

            if (SettlementEconomyManager.Instance != null)
            {
                SettlementEconomyManager.Instance.Inventory.Add(resourceType, taken);
                string msg = $"+{taken} {ResourceCost.ShortName(resourceType)} from {displayName}";

                if (isLootCache && IsDepleted && bonusCredits > 0)
                {
                    SettlementEconomyManager.Instance.Inventory.Add(ResourceType.Credits, bonusCredits);
                    msg += $" (+{bonusCredits} Cr bonus!)";
                }

                SettlementEconomyManager.Instance.Notify(msg, GetResourceColor(resourceType));
            }

            if (IsDepleted)
            {
                transform.localScale = new Vector3(_initialScale.x, _initialScale.y * 0.22f, _initialScale.z);
                if (isLootCache)
                    gameObject.SetActive(false);
            }
            else
            {
                float ratio = maxAmount > 0 ? (float)remainingAmount / maxAmount : 1f;
                float scaleY = Mathf.Lerp(0.42f, 1f, ratio);
                transform.localScale = new Vector3(_initialScale.x, _initialScale.y * scaleY, _initialScale.z);
            }

            return taken;
        }

        public static Color GetResourceColor(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.ScrapMetal: return new Color(0.76f, 0.56f, 0.36f);
                case ResourceType.Fuel: return new Color(0.95f, 0.58f, 0.22f);
                case ResourceType.Food:
                case ResourceType.FoodRations: return new Color(0.48f, 0.88f, 0.42f);
                case ResourceType.WaterReserves: return new Color(0.28f, 0.72f, 0.96f);
                case ResourceType.Minerals: return new Color(0.72f, 0.66f, 0.58f);
                case ResourceType.OrganicMatter: return new Color(0.42f, 0.74f, 0.36f);
                case ResourceType.EnergyGeneration: return new Color(0.96f, 0.92f, 0.32f);
                case ResourceType.MechanicalParts: return new Color(0.68f, 0.72f, 0.78f);
                case ResourceType.MedicalSupplies: return new Color(0.92f, 0.36f, 0.42f);
                case ResourceType.Ammo: return new Color(0.86f, 0.76f, 0.38f);
                case ResourceType.Alloy: return new Color(0.66f, 0.76f, 0.88f);
                case ResourceType.Electronics: return new Color(0.32f, 0.86f, 1f);
                case ResourceType.FirstWaveTech: return new Color(0.84f, 0.46f, 1f);
                case ResourceType.Credits: return new Color(1f, 0.86f, 0.32f);
                default: return Color.white;
            }
        }

        public static ResourceDepositNode FindNearestAvailable(Vector3 position, float maxRange = 9999f)
        {
            ResourceDepositNode best = null;
            float bestDist = maxRange;
            for (int i = 0; i < _allNodes.Count; i++)
            {
                ResourceDepositNode node = _allNodes[i];
                if (node == null || node.IsDepleted) continue;
                float d = Vector3.Distance(position, node.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = node;
                }
            }
            return best;
        }
    }
}

