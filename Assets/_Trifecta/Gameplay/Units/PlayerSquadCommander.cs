using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Trifecta.Core.Simulation;

namespace Trifecta.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class PlayerSquadCommander : MonoBehaviour
    {
        [Header("Player Combat Presence")]
        public float playerCombatLevel = 25f;
        public float orderRadius = 25f;
        public float intimidateRadius = 18f;
        public Camera activeCamera;

        public static event Action<string, Color> OnCommandFeedback;

        private SettlerController _settler;

        private void Awake()
        {
            if (activeCamera == null)
                activeCamera = Camera.main;
            _settler = GetComponent<SettlerController>();
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            if (_settler != null && _settler.IsPossessed)
            {
                // 1 = Nearby friendlies Follow you
                if (kb.digit1Key.wasPressedThisFrame)
                    BroadcastFriendlyOrder(NpcOrderType.FollowPlayer, transform.position);

                // 2 = Nearby friendlies Hold Position
                if (kb.digit2Key.wasPressedThisFrame)
                    BroadcastFriendlyOrder(NpcOrderType.HoldPosition, transform.position);

                // 3 = Nearby friendlies Move to where you are aiming
                if (kb.digit3Key.wasPressedThisFrame)
                {
                    if (TryGetAimPoint(out Vector3 aimPoint))
                        BroadcastFriendlyOrder(NpcOrderType.MoveToPoint, aimPoint);
                }
            }

            // F = Global Ceasefire & Morale/Combat Evaluation (Surrender vs Fight to the Death)
            if (kb.fKey.wasPressedThisFrame)
                TriggerCeasefireStandoff();

            // U = Release prisoner(s), P = Send prisoner(s) to Base Prison
            if (kb.uKey.wasPressedThisFrame && RtsUnitSelector.Instance != null)
                RtsUnitSelector.Instance.ReleaseSelectedPrisoners();
            if (kb.pKey.wasPressedThisFrame && RtsUnitSelector.Instance != null)
                RtsUnitSelector.Instance.OrderSendPrisonersToBase();

            // M = Mine ground at player feet, N = Dig trench segment ahead
            if (_settler != null && _settler.IsPossessed && TerrainCavityFloodSystem.Instance != null)
            {
                if (kb.mKey.wasPressedThisFrame)
                {
                    TerrainCavityFloodSystem.Instance.CarveTrenchOrPit(transform.position, 2.8f, 0.9f, raiseRimBerm: false);
                    bool wet = DynamicWaterSimSystem.Instance != null && DynamicWaterSimSystem.Instance.SampleWaterDepth(transform.position) > 0.1f;
                    var res = wet ? Trifecta.Core.Data.ResourceType.WaterReserves : Trifecta.Core.Data.ResourceType.Minerals;
                    if (SettlementEconomyManager.Instance != null)
                    {
                        SettlementEconomyManager.Instance.Inventory.Add(res, 8);
                        SettlementEconomyManager.Instance.Notify($"Mined +8 {Trifecta.Core.Economy.ResourceCost.ShortName(res)} from ground.", ResourceDepositNode.GetResourceColor(res));
                    }
                }
                if (kb.nKey.wasPressedThisFrame)
                {
                    Vector3 spot = transform.position + transform.forward * 2.5f;
                    TerrainCavityFloodSystem.Instance.CarveTrenchOrPit(spot, 3.0f, 1.4f, raiseRimBerm: true);
                    OnCommandFeedback?.Invoke("Dug defensive trench segment.", new Color(0.75f, 0.85f, 0.55f));
                }
            }

            // G = Run DiplomatResolver check on nearest enemy NPC
            if (kb.gKey.wasPressedThisFrame)
                RunDiplomacyOnNearestEnemy();

            // T = Dispatch Traveling Tradesman uplift on allied settlement
            if (kb.tKey.wasPressedThisFrame && SettlementEconomyManager.Instance != null)
                SettlementEconomyManager.Instance.TryUpliftAlliedSettlement();

            // Possession-mode combat, ammo kind switch, gather, and repair
            if (_settler != null && _settler.IsPossessed)
            {
                if (kb.eKey.wasPressedThisFrame)
                {
                    ResourceDepositNode dep = ResourceDepositNode.FindNearestAvailable(transform.position, 6.5f);
                    if (dep != null)
                        dep.Harvest();
                }

                if (kb.xKey.wasPressedThisFrame && CombatProjectileSystem.Instance != null)
                {
                    var kind = CombatProjectileSystem.Instance.CycleDamageKind();
                    OnCommandFeedback?.Invoke($"Weapon Mode: {kind}", CombatProjectileSystem.GetDamageKindColor(kind));
                }

                Mouse mouse = Mouse.current;
                if (mouse != null && mouse.leftButton.wasPressedThisFrame && CombatProjectileSystem.Instance != null)
                {
                    if (CombatProjectileSystem.Instance.FirePlayerShot(activeCamera != null ? activeCamera : Camera.main, transform, out string feedback))
                        OnCommandFeedback?.Invoke(feedback, new Color(1f, 0.85f, 0.45f));
                }

                if (kb.rKey.wasPressedThisFrame)
                    TryRepairTargetedStructure();
            }
        }

        private void BroadcastFriendlyOrder(NpcOrderType order, Vector3 point)
        {
            int count = 0;
            var all = NpcSquadAgent.AllAgents;
            for (int i = 0; i < all.Count; i++)
            {
                NpcSquadAgent npc = all[i];
                if (npc == null || !npc.isFriendlyToPlayer || npc.IsDefeated)
                    continue;

                if (Vector3.Distance(transform.position, npc.transform.position) <= orderRadius)
                {
                    npc.IssueOrder(order, transform, point);
                    count++;
                }
            }

            OnCommandFeedback?.Invoke($"Issued {order} to {count} friendly NPC(s).", new Color(0.45f, 0.92f, 1f));
        }

        private void TriggerCeasefireStandoff()
        {
            float totalPower = playerCombatLevel;
            var all = NpcSquadAgent.AllAgents;
            for (int i = 0; i < all.Count; i++)
            {
                NpcSquadAgent ally = all[i];
                if (ally != null && ally.isFriendlyToPlayer && !ally.IsDefeated &&
                    Vector3.Distance(transform.position, ally.transform.position) <= orderRadius)
                {
                    totalPower += ally.combatLevel * 0.5f;
                }
            }

            NpcSquadAgent.TriggerGlobalCeasefire(4.5f, transform, totalPower);
            OnCommandFeedback?.Invoke("CEASEFIRE (4.5s)! Enemies evaluating combat level & morale — press [G] for Diplomat.", new Color(1f, 0.85f, 0.35f));
        }

        private void BroadcastIntimidation()
        {
            float totalPower = playerCombatLevel;
            var all = NpcSquadAgent.AllAgents;
            for (int i = 0; i < all.Count; i++)
            {
                NpcSquadAgent ally = all[i];
                if (ally != null && ally.isFriendlyToPlayer && !ally.IsDefeated &&
                    Vector3.Distance(transform.position, ally.transform.position) <= orderRadius)
                {
                    totalPower += ally.combatLevel * 0.5f;
                }
            }

            int affected = 0;
            for (int i = 0; i < all.Count; i++)
            {
                NpcSquadAgent enemy = all[i];
                if (enemy == null || enemy.isFriendlyToPlayer || enemy.moraleState == NpcMoraleState.Captured || enemy.IsDefeated)
                    continue;

                if (Vector3.Distance(transform.position, enemy.transform.position) <= intimidateRadius)
                {
                    enemy.ApplyIntimidation(totalPower, transform);
                    affected++;
                }
            }

            OnCommandFeedback?.Invoke($"Intimidated {affected} enemy NPC(s) (pressure {totalPower:0}).", new Color(1f, 0.82f, 0.35f));
        }

        public void RunDiplomacyOnNearestEnemy()
        {
            if (SettlementEconomyManager.Instance == null) return;

            NpcSquadAgent nearest = null;
            float best = intimidateRadius;
            var all = NpcSquadAgent.AllAgents;
            for (int i = 0; i < all.Count; i++)
            {
                NpcSquadAgent enemy = all[i];
                if (enemy == null || enemy.isFriendlyToPlayer || enemy.IsDefeated) continue;
                float d = Vector3.Distance(transform.position, enemy.transform.position);
                if (d < best)
                {
                    best = d;
                    nearest = enemy;
                }
            }

            if (nearest == null)
            {
                OnCommandFeedback?.Invoke("No rival NPC within diplomacy range.", new Color(1f, 0.8f, 0.4f));
                return;
            }

            DiplomaticCheckResult result = SettlementEconomyManager.Instance.EvaluateDiplomacy(
                nearest.gearCombatLevel,
                nearest.factionLoyalty);

            if (result.Outcome == DiplomaticOutcome.AutoSurrender)
            {
                nearest.ForceCapture(transform);
            }
            else if (result.Outcome == DiplomaticOutcome.Standoff)
            {
                nearest.ApplyIntimidation(playerCombatLevel, transform);
            }
        }

        private void TryRepairTargetedStructure()
        {
            Camera cam = activeCamera != null ? activeCamera : Camera.main;
            if (cam == null || SettlementEconomyManager.Instance == null) return;

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            if (Physics.Raycast(ray, out RaycastHit hit, 25f))
            {
                StructureBridge bridge = hit.collider.GetComponentInParent<StructureBridge>();
                if (bridge != null)
                {
                    SettlementEconomyManager.Instance.TryRepairStructure(bridge, 60f, out _);
                }
            }
        }

        private bool TryGetAimPoint(out Vector3 hitPoint)
        {
            if (activeCamera == null)
                activeCamera = Camera.main;

            if (activeCamera != null)
            {
                Ray ray = new Ray(activeCamera.transform.position, activeCamera.transform.forward);
                if (Physics.Raycast(ray, out RaycastHit hit, 150f))
                {
                    hitPoint = hit.point;
                    return true;
                }
            }

            hitPoint = transform.position + transform.forward * 12f;
            return true;
        }
    }
}