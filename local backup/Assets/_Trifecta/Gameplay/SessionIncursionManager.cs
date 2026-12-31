using System;
using UnityEngine;
using Trifecta.Core.Data;
using Trifecta.World;

namespace Trifecta.Gameplay
{
    /// <summary>
    /// Tracks the Trifecta session countdown before a Locust Swarm Incursion erupts
    /// from subterranean tunnels. Players can extract and advance sessions or stay
    /// for high-risk, high-reward combat.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SessionIncursionManager : MonoBehaviour
    {
        public static SessionIncursionManager Instance { get; private set; }

        public int sessionNumber = 1;
        public float peaceWindowSeconds = 18f * 60f; // 18:00 calm expedition window
        public float timeRemainingSeconds;
        public bool incursionActive;

        public event Action<string, Color> OnIncursionAlert;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            timeRemainingSeconds = peaceWindowSeconds;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            if (incursionActive) return;

            timeRemainingSeconds = Mathf.Max(0f, timeRemainingSeconds - Time.deltaTime);
            if (timeRemainingSeconds <= 0f)
                TriggerLocustIncursion();
        }

        public string FormatTimer()
        {
            if (incursionActive) return "LOCUST SWARM ACTIVE";
            int mins = Mathf.FloorToInt(timeRemainingSeconds / 60f);
            int secs = Mathf.FloorToInt(timeRemainingSeconds % 60f);
            return $"S{sessionNumber} INCURSION {mins:00}:{secs:00}";
        }

        public void TriggerLocustIncursion()
        {
            incursionActive = true;
            SectorHeightmapFoundation world = FindFirstObjectByType<SectorHeightmapFoundation>();
            Vector3 basePos = BaseResupplyZone.Instance != null
                ? BaseResupplyZone.Instance.transform.position
                : (world != null ? world.GetWorldFromNormalized(world.apronNormalizedCenter) : Vector3.zero);

            int swarmCount = 3 + sessionNumber;
            GameObject swarmGroup = new GameObject($"LocustSwarm_S{sessionNumber}");
            for (int i = 0; i < swarmCount; i++)
            {
                float angle = (i / (float)swarmCount) * Mathf.PI * 2f;
                Vector3 pos = basePos + new Vector3(Mathf.Cos(angle) * 65f, 0f, Mathf.Sin(angle) * 65f);
                if (world != null) pos.y = world.SampleHeightAtWorld(pos) + 1.05f;

                GameObject go = new GameObject($"Locust Drone {i + 1}");
                go.transform.SetParent(swarmGroup.transform, true);
                go.transform.position = pos;

                CharacterController cc = go.AddComponent<CharacterController>();
                cc.height = 1.9f;
                cc.radius = 0.5f;

                NpcSquadAgent agent = go.AddComponent<NpcSquadAgent>();
                agent.unitName = $"Locust Drone {i + 1}";
                agent.faction = FactionId.LocustArmy;
                agent.isFriendlyToPlayer = false;
                agent.combatLevel = 14f + sessionNumber * 4f;
                agent.maxHp = 85f + sessionNumber * 20f;
                agent.currentHp = agent.maxHp;
                agent.moveSpeed = 3.8f;
                agent.worldFoundation = world;
                agent.currentOrder = NpcOrderType.MoveToPoint;
                agent.orderPoint = basePos;
                GrayscaleHumanoidBuilder.EnsureHumanoidVisual(go, false);
            }

            OnIncursionAlert?.Invoke($"[INCURSION] Session {sessionNumber} Locust Swarm breached surface tunnels ({swarmCount} drones)!", new Color(1f, 0.28f, 0.24f));
        }

        public void ExtractAndAdvanceSession()
        {
            sessionNumber++;
            incursionActive = false;
            timeRemainingSeconds = peaceWindowSeconds;
            if (SettlementEconomyManager.Instance != null)
            {
                SettlementEconomyManager.Instance.Inventory.Add(ResourceType.Credits, 150);
                SettlementEconomyManager.Instance.Inventory.Add(ResourceType.FoodRations, 15);
                SettlementEconomyManager.Instance.Inventory.Add(ResourceType.Ammo, 40);
            }
            OnIncursionAlert?.Invoke($"[EXTRACTED] Session {sessionNumber} begun! Restocked +15 Rations, +40 Ammo, +150 Cr.", new Color(0.45f, 0.95f, 0.65f));
        }
    }
}

