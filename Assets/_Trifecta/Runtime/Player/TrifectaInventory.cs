using System.Collections.Generic;
using Trifecta.Core.Data;
using UnityEngine;

namespace Trifecta.Runtime.Player
{
    /// <summary>
    /// Tracks the player's scavenged resources and Scavenger carry-weight limit.
    /// </summary>
    public class TrifectaInventory : MonoBehaviour
    {
        [Header("Scavenger Carry Weight")]
        public float MaxCarryWeightKg = 40f;
        public float CurrentCarryWeightKg;

        private readonly Dictionary<ResourceType, int> _resources = new Dictionary<ResourceType, int>();

        private void Awake()
        {
            _resources[ResourceType.ScrapMetal] = 0;
            _resources[ResourceType.Alloy] = 0;
            _resources[ResourceType.Fuel] = 10;
            _resources[ResourceType.Food] = 10;
            _resources[ResourceType.Electronics] = 0;
            _resources[ResourceType.FirstWaveTech] = 0;
            _resources[ResourceType.Credits] = 100;
        }

        public int GetAmount(ResourceType type)
        {
            return _resources.TryGetValue(type, out int val) ? val : 0;
        }

        public bool TryAddResource(ResourceType type, int amount, float weightPerUnit, bool ignoreCarryLimit = false)
        {
            if (amount <= 0) return false;
            float addedWeight = amount * weightPerUnit;
            if (!ignoreCarryLimit && (CurrentCarryWeightKg + addedWeight) > MaxCarryWeightKg)
            {
                return false;
            }

            _resources[type] = GetAmount(type) + amount;
            if (!ignoreCarryLimit)
            {
                CurrentCarryWeightKg += addedWeight;
            }
            return true;
        }

        /// <summary>
        /// Deposits carried salvage into base storage when returning to camp (resets carry weight).
        /// </summary>
        public void DepositAtCamp()
        {
            CurrentCarryWeightKg = 0f;
        }
    }
}
