using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Trifecta.Core.Data;
using Trifecta.World;

namespace Trifecta.Gameplay
{
    public enum NpcOrderType
    {
        HoldPosition,
        FollowPlayer,
        EscortUnit,
        HealUnit,
        IntimidateUnit,
        MoveToPoint,
        Patrol,
        GatherDeposit,
        MineGround,
        DigTrench,
        AttackTarget,
        AttackStructure,
        RepairStructure,
        SalvageStructure,
        ReturnToBase,
        EscortToPrison,
        ImprisonedAtBase,
        SurrenderAndCapture
    }

    public enum NpcMoraleState
    {
        Calm,
        Intimidated,
        Standoff,
        Distressed,
        Captured,
        Imprisoned
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class NpcSquadAgent : MonoBehaviour
    {
        [Header("Identity")]
        public FactionId faction = FactionId.Player;
        public string unitName = "Settler NPC";
        public bool isFriendlyToPlayer = true;
        [Range(1, 4)] public int gearCombatLevel = 1;
        [Range(0f, 100f)] public float factionLoyalty = 60f;

        [Header("Health, Ammo, Combat & Morale")]
        public float maxHp = 100f;
        public float currentHp = 100f;
        public int maxAmmo = 12;
        public int currentAmmo = 12;
        public int lowAmmoThreshold = 2;
        [Range(0f, 100f)] public float combatLevel = 10f;
        [Range(0f, 100f)] public float morale = 100f;
        public NpcMoraleState moraleState = NpcMoraleState.Calm;
        public bool distressCallActive = false;
        public float distressCooldown = 16f;
        public bool autoCombatEnabled = true;
        public float attackRange = 16f;
        public float attackDamage = 5f;
        public float attackCooldown = 2.8f;

        [Header("Personal Carry Inventory")]
        public int carryCapacity = 40;
        public int carriedAmount = 0;
        public ResourceType carriedResourceType = ResourceType.ScrapMetal;
        public int lootCredits = 35;
        public int lootRations = 4;
        public int lootMeds = 2;
        public int lootAmmo = 8;
        public bool lootConfiscated = false;

        [Header("Standoff & Prisoner State")]
        public float standoffDuration = 4.5f;
        private float _standoffTimer;
        private Transform _standoffCaptor;
        private bool _returningForResupply;
        private ResourceDepositNode _resumeDeposit;

        [Header("Movement & Orders")]
        public SectorHeightmapFoundation worldFoundation;
        public NpcOrderType currentOrder = NpcOrderType.HoldPosition;
        public Transform followTarget;
        public Vector3 orderPoint;
        public ResourceDepositNode targetDeposit;
        public NpcSquadAgent attackTarget;
        public NpcSquadAgent targetAllyAgent;
        public SettlerController targetSettler;
        public StructureBridge targetStructure;
        public Vector3 patrolPointA;
        public Vector3 patrolPointB;
        private bool _patrolHeadingToB = true;
        private float _supportActionTimer;
        public float harvestInterval = 3.0f;
        public float moveSpeed = 3.4f;
        public float followDistance = 4.2f;
        public float arriveDistance = 1.6f;
        public float gravity = -22f;
        public float obstacleAvoidDistance = 2.6f;

        [Header("Capture / Intimidation Settings")]
        public float intimidationRadius = 18f;
        public float distressBroadcastRadius = 35f;
        public bool showOverheadStatus = true;
        public bool useGrayscaleHumanoidRig = true;

        private CharacterController _controller;
        private NavMeshAgent _navAgent;
        private HumanoidAnimatorLite _humanoidAnim;
        private bool _usingNavMesh;
        private float _verticalVelocity;
        private float _distressTimer;
        private float _attackTimer;
        private float _harvestTimer;
        private float _calmRegenDelay;

        private static readonly List<NpcSquadAgent> _allAgents = new List<NpcSquadAgent>();
        public static IReadOnlyList<NpcSquadAgent> AllAgents => _allAgents;

        public static event Action<NpcSquadAgent, string, Color> OnAnyAgentAlert;

        public bool IsUsingNavMesh => _usingNavMesh;
        public bool IsDefeated => currentHp <= 0f;
        public bool IsSelected { get; private set; }
        public bool IsInCeasefire => moraleState == NpcMoraleState.Standoff || moraleState == NpcMoraleState.Captured || moraleState == NpcMoraleState.Imprisoned;
        public bool IsPrisoner => moraleState == NpcMoraleState.Captured || moraleState == NpcMoraleState.Imprisoned;
        public bool IsInventoryFull => carriedAmount >= carryCapacity;
        public bool IsAmmoLow => currentAmmo <= lowAmmoThreshold;
        public float StandoffRemaining => _standoffTimer;

        private static bool _globalCeasefireActive;
        private static float _globalCeasefireTimer;
        public static bool GlobalCeasefireActive => _globalCeasefireActive;

        private bool _evaluatingCeasefire;
        private float _ceasefireEvalTimer;
        private float _ceasefirePressure;
        private Transform _ceasefireCaptor;

        public static void TriggerGlobalCeasefire(float durationSeconds, Transform commander, float playerPower)
        {
            _globalCeasefireActive = true;
            _globalCeasefireTimer = Mathf.Max(1.5f, durationSeconds);

            for (int i = 0; i < _allAgents.Count; i++)
            {
                NpcSquadAgent agent = _allAgents[i];
                if (agent == null || agent.IsDefeated) continue;

                agent.attackTarget = null;
                if (!agent.isFriendlyToPlayer && !agent.IsPrisoner)
                {
                    agent._evaluatingCeasefire = true;
                    agent._ceasefireEvalTimer = _globalCeasefireTimer;
                    agent._ceasefirePressure = playerPower;
                    agent._ceasefireCaptor = commander;
                    if (agent._humanoidAnim != null)
                        agent._humanoidAnim.isIntimidating = true;
                }
            }
        }

        public static void TriggerGlobalCeasefire(float seconds)
        {
            _globalCeasefireActive = true;
            _globalCeasefireTimer = Mathf.Max(_globalCeasefireTimer, seconds);
        }

        private void OnEnable()
        {
            if (!_allAgents.Contains(this))
                _allAgents.Add(this);
        }

        private void OnDisable()
        {
            _allAgents.Remove(this);
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _navAgent = GetComponent<NavMeshAgent>();
            if (worldFoundation == null)
                worldFoundation = FindAnyObjectByType<SectorHeightmapFoundation>();

            currentHp = Mathf.Clamp(currentHp <= 0f ? maxHp : currentHp, 1f, maxHp);

            if (showOverheadStatus && GetComponent<NpcOverheadStatus>() == null)
                gameObject.AddComponent<NpcOverheadStatus>();

            if (useGrayscaleHumanoidRig)
                _humanoidAnim = GrayscaleHumanoidBuilder.EnsureHumanoidVisual(gameObject, isFriendlyToPlayer);

            TryConfigureNavMeshAgent();
        }

        public void SetSelected(bool selected)
        {
            IsSelected = selected;
            if (_humanoidAnim != null)
                _humanoidAnim.SetSelectedVisual(selected);
        }

        private void Start()
        {
            if (!_usingNavMesh)
                TryConfigureNavMeshAgent();
        }

        private void Update()
        {
            if (IsDefeated) return;

            if (_globalCeasefireActive && _allAgents.Count > 0 && _allAgents[0] == this)
            {
                _globalCeasefireTimer -= Time.deltaTime;
                if (_globalCeasefireTimer <= 0f)
                    _globalCeasefireActive = false;
            }

            if (_distressTimer > 0f)
                _distressTimer -= Time.deltaTime;

            if (_attackTimer > 0f)
                _attackTimer -= Time.deltaTime;

            if (_evaluatingCeasefire)
            {
                _ceasefireEvalTimer -= Time.deltaTime;
                if (_humanoidAnim != null)
                    _humanoidAnim.isIntimidating = true;

                if (_ceasefireCaptor != null)
                {
                    Vector3 look = _ceasefireCaptor.position - transform.position;
                    look.y = 0f;
                    if (look.sqrMagnitude > 0.01f)
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look.normalized), 8f * Time.deltaTime);
                }

                if (_ceasefireEvalTimer <= 0f)
                {
                    _evaluatingCeasefire = false;
                    if (_humanoidAnim != null)
                        _humanoidAnim.isIntimidating = false;

                    float enemyWill = (combatLevel * 1.15f) + (factionLoyalty * 0.25f) + (morale * 0.25f);
                    if (_ceasefirePressure >= enemyWill)
                    {
                        OnAnyAgentAlert?.Invoke(this, $"[SURRENDER] {unitName} evaluated odds and surrendered!", new Color(0.45f, 0.95f, 0.65f));
                        ForceCapture(_ceasefireCaptor);
                    }
                    else
                    {
                        moraleState = NpcMoraleState.Calm;
                        morale = Mathf.Max(morale, 60f);
                        OnAnyAgentAlert?.Invoke(this, $"[FIGHT TO THE DEATH] {unitName} (Lv {combatLevel:0}, Loyalty {factionLoyalty:0}%) refuses surrender!", new Color(1f, 0.30f, 0.24f));
                    }
                }
                else
                {
                    ApplyGravityOnly();
                    return;
                }
            }

            // Standoff & Ceasefire countdown -> resolves into Captured (hands up, loot confiscated!)
            if (moraleState == NpcMoraleState.Standoff)
            {
                _standoffTimer -= Time.deltaTime;
                if (_humanoidAnim != null)
                {
                    _humanoidAnim.isHandsUp = false;
                    _humanoidAnim.isIntimidating = true;
                }

                if (_standoffCaptor != null)
                {
                    Vector3 look = _standoffCaptor.position - transform.position;
                    look.y = 0f;
                    if (look.sqrMagnitude > 0.01f)
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look.normalized), 8f * Time.deltaTime);
                }

                if (_standoffTimer <= 0f)
                    ForceCapture(_standoffCaptor);
                else
                    ApplyGravityOnly();
                return;
            }

            if (_calmRegenDelay > 0f)
            {
                _calmRegenDelay -= Time.deltaTime;
            }
            else if (!isFriendlyToPlayer && !IsPrisoner && morale < 100f)
            {
                morale = Mathf.Min(100f, morale + 1.2f * Time.deltaTime);
                if (morale > 75f && moraleState != NpcMoraleState.Calm)
                {
                    moraleState = NpcMoraleState.Calm;
                    distressCallActive = false;
                }
            }

            // Friendly autonomous low-ammo / low-HP return-to-base check
            if (isFriendlyToPlayer && !IsPrisoner &&
                currentOrder != NpcOrderType.ReturnToBase &&
                currentOrder != NpcOrderType.ImprisonedAtBase &&
                (IsAmmoLow || currentHp <= maxHp * 0.28f))
            {
                if (BaseResupplyZone.Instance != null)
                {
                    _returningForResupply = true;
                    _resumeDeposit = targetDeposit;
                    currentOrder = NpcOrderType.ReturnToBase;
                    orderPoint = BaseResupplyZone.Instance.transform.position;
                    OnAnyAgentAlert?.Invoke(this, $"{unitName} returning to base ({(IsAmmoLow ? "low ammo" : "low HP")}).", new Color(0.95f, 0.82f, 0.35f));
                }
            }

            UpdateOrderMovement();

            if (autoCombatEnabled && !IsInCeasefire && !_globalCeasefireActive && _attackTimer <= 0f)
                TryAutoAttackNearestHostile();
        }

        public bool TryConfigureNavMeshAgent()
        {
            if (_navAgent == null)
            {
                _usingNavMesh = false;
                return false;
            }

            bool onNav = NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2.5f, NavMesh.AllAreas);
            if (!onNav)
            {
                _navAgent.enabled = false;
                _controller.enabled = true;
                _usingNavMesh = false;
                return false;
            }

            _controller.enabled = false;
            _navAgent.enabled = true;
            _navAgent.speed = moveSpeed;
            _navAgent.stoppingDistance = arriveDistance;
            _navAgent.Warp(hit.position);
            _usingNavMesh = _navAgent.isOnNavMesh;
            return _usingNavMesh;
        }

        public void IssueOrder(NpcOrderType order, Transform leader, Vector3 worldPoint)
        {
            if (!isFriendlyToPlayer && order != NpcOrderType.SurrenderAndCapture)
                return;

            currentOrder = order;
            followTarget = leader;
            orderPoint = worldPoint;
            if (order != NpcOrderType.GatherDeposit) targetDeposit = null;
            if (order != NpcOrderType.AttackTarget) attackTarget = null;

            if (_usingNavMesh && _navAgent != null && _navAgent.isOnNavMesh)
            {
                if (order == NpcOrderType.HoldPosition)
                    _navAgent.ResetPath();
                else if (order == NpcOrderType.MoveToPoint)
                    _navAgent.SetDestination(worldPoint);
            }
        }

        public void IssueGatherOrder(ResourceDepositNode deposit)
        {
            if (!isFriendlyToPlayer || deposit == null) return;
            targetDeposit = deposit;
            attackTarget = null;
            currentOrder = NpcOrderType.GatherDeposit;
            orderPoint = deposit.transform.position;
            _harvestTimer = 0.25f;
            if (_usingNavMesh && _navAgent != null && _navAgent.isOnNavMesh)
                _navAgent.SetDestination(orderPoint);
        }

        public void IssueAttackOrder(NpcSquadAgent target)
        {
            if (!isFriendlyToPlayer || target == null || target.isFriendlyToPlayer) return;
            ClearContextTargets();
            attackTarget = target;
            currentOrder = NpcOrderType.AttackTarget;
            orderPoint = target.transform.position;
        }

        public void IssueEscortOrder(Transform friendlyTarget)
        {
            if (!isFriendlyToPlayer || friendlyTarget == null || IsPrisoner) return;
            ClearContextTargets();
            followTarget = friendlyTarget;
            currentOrder = NpcOrderType.EscortUnit;
        }

        public void IssueHealOrder(NpcSquadAgent ally, SettlerController settler = null)
        {
            if (!isFriendlyToPlayer || IsPrisoner) return;
            if (ally == null && settler == null) return;
            ClearContextTargets();
            targetAllyAgent = ally;
            targetSettler = settler;
            followTarget = ally != null ? ally.transform : settler.transform;
            currentOrder = NpcOrderType.HealUnit;
            _supportActionTimer = 0.25f;
        }

        public void IssueIntimidateOrder(NpcSquadAgent hostile)
        {
            if (!isFriendlyToPlayer || hostile == null || hostile.isFriendlyToPlayer || IsPrisoner) return;
            ClearContextTargets();
            attackTarget = hostile;
            currentOrder = NpcOrderType.IntimidateUnit;
            orderPoint = hostile.transform.position;
        }

        public void IssueRepairStructureOrder(StructureBridge structure)
        {
            if (!isFriendlyToPlayer || structure == null || IsPrisoner) return;
            ClearContextTargets();
            targetStructure = structure;
            currentOrder = NpcOrderType.RepairStructure;
            orderPoint = structure.transform.position;
            _supportActionTimer = 0.3f;
        }

        public void IssueSalvageStructureOrder(StructureBridge structure)
        {
            if (!isFriendlyToPlayer || structure == null || IsPrisoner) return;
            ClearContextTargets();
            targetStructure = structure;
            currentOrder = NpcOrderType.SalvageStructure;
            orderPoint = structure.transform.position;
            _supportActionTimer = 0.35f;
        }

        public void IssueAttackStructureOrder(StructureBridge structure)
        {
            if (!isFriendlyToPlayer || structure == null || IsPrisoner) return;
            ClearContextTargets();
            targetStructure = structure;
            currentOrder = NpcOrderType.AttackStructure;
            orderPoint = structure.transform.position;
        }

        public void IssuePatrolOrder(Vector3 pointA, Vector3 pointB)
        {
            if (!isFriendlyToPlayer || IsPrisoner) return;
            ClearContextTargets();
            patrolPointA = pointA;
            patrolPointB = pointB;
            _patrolHeadingToB = true;
            orderPoint = pointB;
            currentOrder = NpcOrderType.Patrol;
        }

        private void ClearContextTargets()
        {
            targetDeposit = null;
            attackTarget = null;
            targetAllyAgent = null;
            targetSettler = null;
            targetStructure = null;
        }

        public void BeginStandoff(Transform captor)
        {
            if (isFriendlyToPlayer || IsPrisoner || moraleState == NpcMoraleState.Standoff) return;

            moraleState = NpcMoraleState.Standoff;
            _standoffTimer = standoffDuration;
            _standoffCaptor = captor;
            distressCallActive = false;
            currentOrder = NpcOrderType.HoldPosition;
            TriggerGlobalCeasefire(standoffDuration);
            OnAnyAgentAlert?.Invoke(this, $"[STANDOFF] Ceasefire! {unitName} weighing surrender ({standoffDuration:0}s)...", new Color(1f, 0.85f, 0.25f));
        }

        public void ForceCapture(Transform captor)
        {
            if (IsPrisoner) return;

            morale = 0f;
            moraleState = NpcMoraleState.Captured;
            isFriendlyToPlayer = true;
            faction = FactionId.Player;
            distressCallActive = false;
            autoCombatEnabled = false;
            _standoffTimer = 0f;

            ConfiscateAllLoot();

            // Stay right where captured (hands up) — player decides whether to escort to prison, keep, or release.
            currentOrder = NpcOrderType.HoldPosition;
            orderPoint = transform.position;
            followTarget = null;

            GrayscaleHumanoidBuilder.UpdateFactionAccent(gameObject, true);
            OnAnyAgentAlert?.Invoke(this, $"[CAPTURED] {unitName} surrendered! Holding here — [P] Send to Prison or [U] Release.", new Color(0.96f, 0.72f, 0.26f));
        }

        public void SendToBasePrison()
        {
            if (!IsPrisoner) return;
            if (BaseResupplyZone.Instance == null)
            {
                OnAnyAgentAlert?.Invoke(this, "No Base Prison pad found.", new Color(1f, 0.45f, 0.35f));
                return;
            }
            currentOrder = NpcOrderType.EscortToPrison;
            orderPoint = BaseResupplyZone.Instance.GetPrisonWorldPosition();
            OnAnyAgentAlert?.Invoke(this, $"Escorting {unitName} to Base Prison.", new Color(0.96f, 0.76f, 0.28f));
        }

        public void IssueMineGroundOrder(Vector3 groundPos)
        {
            if (!isFriendlyToPlayer || IsPrisoner) return;
            targetDeposit = null;
            attackTarget = null;
            currentOrder = NpcOrderType.MineGround;
            orderPoint = groundPos;
            _harvestTimer = 0.4f;
        }

        public void IssueDigTrenchOrder(Vector3 targetPos)
        {
            if (!isFriendlyToPlayer || IsPrisoner) return;
            targetDeposit = null;
            attackTarget = null;
            currentOrder = NpcOrderType.DigTrench;
            orderPoint = targetPos;
            _harvestTimer = 0.3f;
        }

        public void ReleasePrisoner()
        {
            if (!IsPrisoner) return;

            moraleState = NpcMoraleState.Calm;
            morale = 70f;
            autoCombatEnabled = true;
            currentOrder = NpcOrderType.FollowPlayer;
            if (SettlementEconomyManager.Instance != null)
                SettlementEconomyManager.Instance.Notify($"[RELEASED] {unitName} released on parole and pledged loyalty (+recruit).", new Color(0.42f, 0.95f, 0.65f));
        }

        public void ConfiscateAllLoot()
        {
            if (lootConfiscated) return;
            lootConfiscated = true;

            if (SettlementEconomyManager.Instance != null)
            {
                var inv = SettlementEconomyManager.Instance.Inventory;
                var parts = new List<string>();

                if (carriedAmount > 0)
                {
                    inv.Add(carriedResourceType, carriedAmount);
                    parts.Add($"{carriedAmount} {Trifecta.Core.Economy.ResourceCost.ShortName(carriedResourceType)}");
                    carriedAmount = 0;
                }
                if (lootCredits > 0) { inv.Add(ResourceType.Credits, lootCredits); parts.Add($"{lootCredits} Cr"); lootCredits = 0; }
                if (lootRations > 0) { inv.Add(ResourceType.FoodRations, lootRations); parts.Add($"{lootRations} Rations"); lootRations = 0; }
                if (lootMeds > 0) { inv.Add(ResourceType.MedicalSupplies, lootMeds); parts.Add($"{lootMeds} Meds"); lootMeds = 0; }
                if (lootAmmo > 0) { inv.Add(ResourceType.Ammo, lootAmmo); parts.Add($"{lootAmmo} Ammo"); lootAmmo = 0; }

                string lootSummary = parts.Count > 0 ? string.Join(", ", parts) : "no loot";
                SettlementEconomyManager.Instance.Notify($"[CONFISCATED] From {unitName}: {lootSummary}", new Color(1f, 0.85f, 0.35f));
            }
        }

        public void UnloadInventoryToBase()
        {
            if (carriedAmount <= 0 || SettlementEconomyManager.Instance == null) return;
            SettlementEconomyManager.Instance.Inventory.Add(carriedResourceType, carriedAmount);
            SettlementEconomyManager.Instance.Notify(
                $"{unitName} deposited {carriedAmount} {Trifecta.Core.Economy.ResourceCost.ShortName(carriedResourceType)} at base.",
                ResourceDepositNode.GetResourceColor(carriedResourceType));
            carriedAmount = 0;
        }

        public void ApplyIntimidation(float pressurePower, Transform captor)
        {
            if (isFriendlyToPlayer || IsPrisoner || moraleState == NpcMoraleState.Standoff)
                return;

            _calmRegenDelay = 10f;
            float resistance = Mathf.Max(1f, combatLevel);
            float moraleDrop = (pressurePower / resistance) * 24f;
            morale = Mathf.Clamp(morale - moraleDrop, 0f, 100f);

            if (morale <= 22f)
            {
                BeginStandoff(captor);
                return;
            }

            if (morale <= 48f)
            {
                moraleState = NpcMoraleState.Distressed;
                if (_distressTimer <= 0f)
                {
                    TriggerDistressCall();
                    _distressTimer = distressCooldown;
                }
            }
            else if (morale <= 78f)
            {
                moraleState = NpcMoraleState.Intimidated;
                OnAnyAgentAlert?.Invoke(this, $"[INTIMIDATED] {unitName} morale dropped to {morale:0}", new Color(1f, 0.85f, 0.35f));
            }
        }

        public void TakeDamage(float amount, Transform attacker)
        {
            if (IsDefeated || amount <= 0f) return;

            currentHp = Mathf.Max(0f, currentHp - amount);
            if (!isFriendlyToPlayer && moraleState != NpcMoraleState.Captured)
            {
                ApplyIntimidation(amount * 0.2f, attacker);
            }

            if (currentHp <= 0f)
            {
                OnAnyAgentAlert?.Invoke(this, $"[DOWN] {unitName} was neutralized.", new Color(1f, 0.45f, 0.35f));
                if (_humanoidAnim != null)
                {
                    Vector3 impulse = attacker != null ? (transform.position - attacker.position).normalized * 4f : Vector3.back * 3f;
                    _humanoidAnim.TriggerRagdoll(impulse);
                }
                else
                {
                    gameObject.SetActive(false);
                }
            }
        }

        public void TriggerDistressCall()
        {
            distressCallActive = true;
            OnAnyAgentAlert?.Invoke(this, $"[DISTRESS] {unitName} calling backup ({distressBroadcastRadius:0}m)!", new Color(1f, 0.38f, 0.3f));

            for (int i = 0; i < _allAgents.Count; i++)
            {
                NpcSquadAgent other = _allAgents[i];
                if (other == null || other == this || other.isFriendlyToPlayer || other.IsDefeated)
                    continue;

                float dist = Vector3.Distance(transform.position, other.transform.position);
                if (dist <= distressBroadcastRadius)
                {
                    other.IssueBackupMove(transform.position);
                }
            }
        }

        private void IssueBackupMove(Vector3 targetPos)
        {
            if (moraleState == NpcMoraleState.Captured)
                return;

            currentOrder = NpcOrderType.MoveToPoint;
            orderPoint = targetPos;
            if (_usingNavMesh && _navAgent != null && _navAgent.isOnNavMesh)
                _navAgent.SetDestination(targetPos);
        }

        private void TryAutoAttackNearestHostile()
        {
            if (_globalCeasefireActive || currentAmmo <= 0) return;

            NpcSquadAgent closest = null;
            float bestDist = attackRange;

            for (int i = 0; i < _allAgents.Count; i++)
            {
                NpcSquadAgent other = _allAgents[i];
                if (other == null || other == this || other.IsDefeated || other.IsInCeasefire)
                    continue;
                if (other.isFriendlyToPlayer == isFriendlyToPlayer)
                    continue;

                float d = Vector3.Distance(transform.position, other.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    closest = other;
                }
            }

            SettlerController targetCommander = null;
            if (!isFriendlyToPlayer)
            {
                SettlerController sc = targetSettler != null ? targetSettler : FindAnyObjectByType<SettlerController>();
                if (sc != null && sc.currentHp > 0f)
                {
                    float d = Vector3.Distance(transform.position, sc.transform.position);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        targetCommander = sc;
                        closest = null;
                    }
                }
            }

            if (closest == null && targetCommander == null) return;

            _attackTimer = attackCooldown;
            currentAmmo = Mathf.Max(0, currentAmmo - 1);
            Vector3 from = transform.position + Vector3.up * 1.3f;
            Vector3 to = (targetCommander != null ? targetCommander.transform.position : closest.transform.position) + Vector3.up * 1.2f;
            Color beamColor = isFriendlyToPlayer
                ? new Color(0.35f, 0.85f, 1f, 0.9f)
                : new Color(1f, 0.35f, 0.25f, 0.9f);

            if (CombatProjectileSystem.Instance != null)
                CombatProjectileSystem.Instance.SpawnTracer(from, to, beamColor, 0.16f);

            if (targetCommander != null)
                targetCommander.TakeDamage(attackDamage, transform);
            else
                closest.TakeDamage(attackDamage, transform);
        }

        private void UpdateOrderMovement()
        {
            Vector3 desiredTarget = transform.position;
            bool shouldMove = false;
            bool gatheringNow = false;
            bool aimingNow = false;

            if ((currentOrder == NpcOrderType.FollowPlayer || currentOrder == NpcOrderType.EscortUnit) && followTarget != null)
            {
                float dist = Vector3.Distance(transform.position, followTarget.position);
                float desiredGap = currentOrder == NpcOrderType.EscortUnit ? 3.2f : followDistance;
                if (dist > desiredGap)
                {
                    desiredTarget = followTarget.position;
                    shouldMove = true;
                }
            }
            else if (currentOrder == NpcOrderType.HealUnit)
            {
                Transform healTr = targetAllyAgent != null ? targetAllyAgent.transform : (targetSettler != null ? targetSettler.transform : null);
                if (healTr == null)
                {
                    currentOrder = NpcOrderType.HoldPosition;
                }
                else
                {
                    float dist = Vector3.Distance(transform.position, healTr.position);
                    if (dist > 3.6f)
                    {
                        desiredTarget = healTr.position;
                        shouldMove = true;
                    }
                    else
                    {
                        gatheringNow = true;
                        _supportActionTimer -= Time.deltaTime;
                        if (_supportActionTimer <= 0f)
                        {
                            _supportActionTimer = 1.6f;
                            var econ = SettlementEconomyManager.Instance;
                            bool hasMeds = econ != null && econ.Inventory.GetAmount(ResourceType.MedicalSupplies) > 0;
                            if (targetAllyAgent != null)
                            {
                                if (targetAllyAgent.currentHp >= targetAllyAgent.maxHp - 0.5f)
                                {
                                    currentOrder = NpcOrderType.FollowPlayer;
                                    followTarget = healTr;
                                }
                                else if (hasMeds)
                                {
                                    econ.Inventory.Add(ResourceType.MedicalSupplies, -1);
                                    targetAllyAgent.currentHp = Mathf.Min(targetAllyAgent.maxHp, targetAllyAgent.currentHp + 14f);
                                    OnAnyAgentAlert?.Invoke(this, $"{unitName} healed {targetAllyAgent.unitName} (+14 HP).", new Color(0.45f, 0.95f, 0.65f));
                                }
                                else
                                {
                                    OnAnyAgentAlert?.Invoke(this, "Out of Medical Supplies — cannot heal!", new Color(1f, 0.45f, 0.35f));
                                    currentOrder = NpcOrderType.HoldPosition;
                                }
                            }
                            else if (targetSettler != null)
                            {
                                if (targetSettler.currentHp >= targetSettler.maxHp - 0.5f)
                                {
                                    currentOrder = NpcOrderType.FollowPlayer;
                                    followTarget = healTr;
                                }
                                else if (hasMeds)
                                {
                                    econ.Inventory.Add(ResourceType.MedicalSupplies, -1);
                                    targetSettler.currentHp = Mathf.Min(targetSettler.maxHp, targetSettler.currentHp + 14f);
                                    OnAnyAgentAlert?.Invoke(this, $"{unitName} healed Commander (+14 HP).", new Color(0.45f, 0.95f, 0.65f));
                                }
                                else
                                {
                                    OnAnyAgentAlert?.Invoke(this, "Out of Medical Supplies — cannot heal!", new Color(1f, 0.45f, 0.35f));
                                    currentOrder = NpcOrderType.HoldPosition;
                                }
                            }
                        }
                    }
                }
            }
            else if (currentOrder == NpcOrderType.IntimidateUnit)
            {
                if (attackTarget == null || attackTarget.IsDefeated || attackTarget.isFriendlyToPlayer || attackTarget.IsPrisoner)
                {
                    attackTarget = null;
                    currentOrder = NpcOrderType.HoldPosition;
                }
                else
                {
                    float dist = Vector3.Distance(transform.position, attackTarget.transform.position);
                    if (dist > 7.5f)
                    {
                        desiredTarget = attackTarget.transform.position;
                        shouldMove = true;
                    }
                    else
                    {
                        attackTarget.ApplyIntimidation(Mathf.Max(18f, combatLevel * 1.4f), transform);
                        if (attackTarget.moraleState == NpcMoraleState.Standoff || attackTarget.IsPrisoner)
                            currentOrder = NpcOrderType.HoldPosition;
                    }
                }
            }
            else if (currentOrder == NpcOrderType.RepairStructure)
            {
                if (targetStructure == null)
                {
                    currentOrder = NpcOrderType.HoldPosition;
                }
                else
                {
                    float reach = Mathf.Max(targetStructure.Record.HalfExtents.X, targetStructure.Record.HalfExtents.Z) + 4.0f;
                    if (Vector3.Distance(transform.position, targetStructure.transform.position) > reach)
                    {
                        desiredTarget = targetStructure.transform.position;
                        shouldMove = true;
                    }
                    else
                    {
                        gatheringNow = true;
                        _supportActionTimer -= Time.deltaTime;
                        if (_supportActionTimer <= 0f)
                        {
                            _supportActionTimer = 1.8f;
                            if (SettlementEconomyManager.Instance != null)
                            {
                                bool did = SettlementEconomyManager.Instance.TryRepairStructure(targetStructure, 30f, out _);
                                if (!did) currentOrder = NpcOrderType.HoldPosition;
                            }
                        }
                    }
                }
            }
            else if (currentOrder == NpcOrderType.SalvageStructure)
            {
                if (targetStructure == null || targetStructure.Record.DamageState == DamageState.Rubble)
                {
                    targetStructure = null;
                    currentOrder = NpcOrderType.HoldPosition;
                }
                else
                {
                    float reach = Mathf.Max(targetStructure.Record.HalfExtents.X, targetStructure.Record.HalfExtents.Z) + 4.2f;
                    if (Vector3.Distance(transform.position, targetStructure.transform.position) > reach)
                    {
                        desiredTarget = targetStructure.transform.position;
                        shouldMove = true;
                    }
                    else
                    {
                        gatheringNow = true;
                        _supportActionTimer -= Time.deltaTime;
                        if (_supportActionTimer <= 0f)
                        {
                            _supportActionTimer = 2.0f;
                            targetStructure.ApplyDamage(28f, DamageKind.MiningDemolition);
                            if (carriedAmount == 0) carriedResourceType = ResourceType.ScrapMetal;
                            carriedAmount = Mathf.Min(carryCapacity, carriedAmount + 10);
                            if (IsInventoryFull && BaseResupplyZone.Instance != null)
                            {
                                _returningForResupply = true;
                                currentOrder = NpcOrderType.ReturnToBase;
                                orderPoint = BaseResupplyZone.Instance.transform.position;
                                OnAnyAgentAlert?.Invoke(this, $"{unitName} full from salvaging — returning to base.", new Color(0.95f, 0.85f, 0.35f));
                            }
                        }
                    }
                }
            }
            else if (currentOrder == NpcOrderType.AttackStructure)
            {
                if (targetStructure == null || targetStructure.Record.DamageState == DamageState.Rubble || targetStructure.Record.DamageState == DamageState.Breached)
                {
                    targetStructure = null;
                    currentOrder = NpcOrderType.HoldPosition;
                }
                else
                {
                    aimingNow = true;
                    float dist = Vector3.Distance(transform.position, targetStructure.transform.position);
                    if (dist > attackRange * 0.85f)
                    {
                        desiredTarget = targetStructure.transform.position;
                        shouldMove = true;
                    }
                    else if (_attackTimer <= 0f && currentAmmo > 0 && !GlobalCeasefireActive)
                    {
                        _attackTimer = attackCooldown;
                        currentAmmo = Mathf.Max(0, currentAmmo - 1);
                        if (CombatProjectileSystem.Instance != null)
                            CombatProjectileSystem.Instance.SpawnTracer(transform.position + Vector3.up * 1.3f, targetStructure.transform.position, new Color(1f, 0.65f, 0.25f, 0.9f), 0.16f);
                        targetStructure.ApplyDamage(attackDamage * 1.5f, DamageKind.Ballistic);
                    }
                }
            }
            else if (currentOrder == NpcOrderType.Patrol)
            {
                Vector3 wp = _patrolHeadingToB ? patrolPointB : patrolPointA;
                Vector3 flat = wp - transform.position;
                flat.y = 0f;
                if (flat.magnitude > arriveDistance + 0.5f)
                {
                    desiredTarget = wp;
                    shouldMove = true;
                }
                else
                {
                    _patrolHeadingToB = !_patrolHeadingToB;
                }
            }
            else if (currentOrder == NpcOrderType.GatherDeposit)
            {
                if (targetDeposit == null || targetDeposit.IsDepleted)
                {
                    targetDeposit = ResourceDepositNode.FindNearestAvailable(transform.position, 22f);
                    if (targetDeposit == null)
                        currentOrder = NpcOrderType.HoldPosition;
                }
                else
                {
                    float dist = Vector3.Distance(transform.position, targetDeposit.transform.position);
                    if (dist > targetDeposit.harvestRadius)
                    {
                        desiredTarget = targetDeposit.transform.position;
                        shouldMove = true;
                    }
                    else
                    {
                        gatheringNow = true;
                        Vector3 look = targetDeposit.transform.position - transform.position;
                        look.y = 0f;
                        if (look.sqrMagnitude > 0.01f)
                            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look.normalized), 10f * Time.deltaTime);

                        _harvestTimer -= Time.deltaTime;
                        if (_harvestTimer <= 0f)
                        {
                            _harvestTimer = harvestInterval;
                            int spaceLeft = Mathf.Max(0, carryCapacity - carriedAmount);
                            if (spaceLeft > 0)
                            {
                                // Harvest into personal inventory first; auto-return to base when full!
                                int harvested = Mathf.Min(targetDeposit.remainingAmount, Mathf.Min(targetDeposit.harvestPerCycle, spaceLeft));
                                if (harvested > 0)
                                {
                                    if (carriedAmount == 0) carriedResourceType = targetDeposit.resourceType;
                                    targetDeposit.remainingAmount -= harvested;
                                    carriedAmount += harvested;
                                }
                            }

                            if (IsInventoryFull && BaseResupplyZone.Instance != null)
                            {
                                _resumeDeposit = targetDeposit.IsDepleted ? null : targetDeposit;
                                _returningForResupply = true;
                                currentOrder = NpcOrderType.ReturnToBase;
                                orderPoint = BaseResupplyZone.Instance.transform.position;
                                OnAnyAgentAlert?.Invoke(this, $"{unitName} inventory full ({carriedAmount}/{carryCapacity}) — returning to base.", new Color(0.95f, 0.85f, 0.35f));
                            }
                        }
                    }
                }
            }
            else if (currentOrder == NpcOrderType.MineGround)
            {
                gatheringNow = true;
                _harvestTimer -= Time.deltaTime;
                if (_harvestTimer <= 0f)
                {
                    _harvestTimer = harvestInterval;
                    if (TerrainCavityFloodSystem.Instance != null)
                        TerrainCavityFloodSystem.Instance.CarveTrenchOrPit(transform.position, 2.8f, 0.85f, raiseRimBerm: false);

                    bool wet = DynamicWaterSimSystem.Instance != null && DynamicWaterSimSystem.Instance.SampleWaterDepth(transform.position) > 0.1f;
                    ResourceType minedType = wet ? ResourceType.WaterReserves : ResourceType.Minerals;
                    if (carriedAmount == 0) carriedResourceType = minedType;
                    int add = Mathf.Min(10, Mathf.Max(0, carryCapacity - carriedAmount));
                    carriedAmount += add;

                    if (IsInventoryFull && BaseResupplyZone.Instance != null)
                    {
                        _returningForResupply = true;
                        currentOrder = NpcOrderType.ReturnToBase;
                        orderPoint = BaseResupplyZone.Instance.transform.position;
                        OnAnyAgentAlert?.Invoke(this, $"{unitName} filled carry load mining {minedType} — returning to base.", new Color(0.95f, 0.85f, 0.35f));
                    }
                }
            }
            else if (currentOrder == NpcOrderType.DigTrench)
            {
                Vector3 flat = orderPoint - transform.position;
                flat.y = 0f;
                if (flat.magnitude > 2.2f)
                {
                    desiredTarget = orderPoint;
                    shouldMove = true;
                }

                gatheringNow = true;
                _harvestTimer -= Time.deltaTime;
                if (_harvestTimer <= 0f)
                {
                    _harvestTimer = 1.15f;
                    if (TerrainCavityFloodSystem.Instance != null)
                    {
                        float carved = TerrainCavityFloodSystem.Instance.CarveTrenchOrPit(transform.position, 3.0f, 1.35f, raiseRimBerm: true);
                        if (carved > 0.05f && SettlementEconomyManager.Instance != null)
                            SettlementEconomyManager.Instance.Inventory.Add(ResourceType.Minerals, 3);
                    }

                    if (flat.magnitude <= 2.2f)
                    {
                        currentOrder = NpcOrderType.HoldPosition;
                        OnAnyAgentAlert?.Invoke(this, $"{unitName} finished trench segment.", new Color(0.55f, 0.92f, 0.65f));
                    }
                }
            }
            else if (currentOrder == NpcOrderType.ReturnToBase)
            {
                Vector3 basePos = BaseResupplyZone.Instance != null
                    ? BaseResupplyZone.Instance.transform.position
                    : orderPoint;
                float dist = Vector3.Distance(transform.position, basePos);
                if (dist > 6.5f)
                {
                    desiredTarget = basePos;
                    shouldMove = true;
                }
                else
                {
                    UnloadInventoryToBase();
                    bool toppedUp = currentAmmo >= maxAmmo - 1 && currentHp >= maxHp - 2f;
                    if (toppedUp && _returningForResupply && _resumeDeposit != null && !_resumeDeposit.IsDepleted)
                    {
                        _returningForResupply = false;
                        IssueGatherOrder(_resumeDeposit);
                    }
                    else if (toppedUp && _returningForResupply)
                    {
                        _returningForResupply = false;
                        currentOrder = NpcOrderType.HoldPosition;
                    }
                }
            }
            else if (currentOrder == NpcOrderType.EscortToPrison)
            {
                Vector3 prisonPos = BaseResupplyZone.Instance != null
                    ? BaseResupplyZone.Instance.GetPrisonWorldPosition()
                    : orderPoint;
                float dist = Vector3.Distance(transform.position, prisonPos);
                if (dist > 2.8f)
                {
                    desiredTarget = prisonPos;
                    shouldMove = true;
                }
                else
                {
                    moraleState = NpcMoraleState.Imprisoned;
                    currentOrder = NpcOrderType.ImprisonedAtBase;
                    OnAnyAgentAlert?.Invoke(this, $"{unitName} secured in Base Prison.", new Color(0.95f, 0.72f, 0.25f));
                }
            }
            else if (currentOrder == NpcOrderType.ImprisonedAtBase)
            {
                shouldMove = false;
            }
            else if (currentOrder == NpcOrderType.AttackTarget)
            {
                if (attackTarget == null || attackTarget.IsDefeated || attackTarget.isFriendlyToPlayer)
                {
                    attackTarget = null;
                    currentOrder = NpcOrderType.HoldPosition;
                }
                else
                {
                    aimingNow = true;
                    float dist = Vector3.Distance(transform.position, attackTarget.transform.position);
                    if (dist > attackRange * 0.85f)
                    {
                        desiredTarget = attackTarget.transform.position;
                        shouldMove = true;
                    }
                    else
                    {
                        Vector3 look = attackTarget.transform.position - transform.position;
                        look.y = 0f;
                        if (look.sqrMagnitude > 0.01f)
                            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look.normalized), 12f * Time.deltaTime);
                    }
                }
            }
            else if (currentOrder == NpcOrderType.MoveToPoint)
            {
                Vector3 flat = orderPoint - transform.position;
                flat.y = 0f;
                if (flat.magnitude > arriveDistance)
                {
                    desiredTarget = orderPoint;
                    shouldMove = true;
                }
                else
                {
                    currentOrder = NpcOrderType.HoldPosition;
                }
            }

            if (_humanoidAnim != null)
            {
                _humanoidAnim.isGathering = gatheringNow;
                _humanoidAnim.isAiming = aimingNow;
                _humanoidAnim.isHandsUp = IsPrisoner;
                _humanoidAnim.isIntimidating = moraleState == NpcMoraleState.Standoff;
            }

            if (_usingNavMesh && _navAgent != null && _navAgent.isOnNavMesh)
            {
                if (shouldMove)
                {
                    _navAgent.stoppingDistance = currentOrder == NpcOrderType.FollowPlayer ? followDistance : arriveDistance;
                    _navAgent.SetDestination(desiredTarget);
                }
                else if (_navAgent.hasPath)
                {
                    _navAgent.ResetPath();
                }
                return;
            }

            if (shouldMove)
            {
                Vector3 dir = desiredTarget - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                {
                    dir = SteerAroundObstacles(dir.normalized);
                    Quaternion targetRot = Quaternion.LookRotation(dir, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 10f * Time.deltaTime);

                    ApplyGravityOnly();
                    _controller.Move((dir * moveSpeed + Vector3.up * _verticalVelocity) * Time.deltaTime);
                    return;
                }
            }

            ApplyGravityOnly();
        }

        private Vector3 SteerAroundObstacles(Vector3 desiredDir)
        {
            Vector3 origin = transform.position + Vector3.up * 1.0f;
            if (!Physics.Raycast(origin, desiredDir, obstacleAvoidDistance))
                return desiredDir;

            Vector3 leftDir = Quaternion.Euler(0f, -45f, 0f) * desiredDir;
            Vector3 rightDir = Quaternion.Euler(0f, 45f, 0f) * desiredDir;

            bool leftClear = !Physics.Raycast(origin, leftDir, obstacleAvoidDistance);
            bool rightClear = !Physics.Raycast(origin, rightDir, obstacleAvoidDistance);

            if (leftClear && !rightClear) return leftDir;
            if (rightClear && !leftClear) return rightDir;

            Vector3 wideRight = Quaternion.Euler(0f, 75f, 0f) * desiredDir;
            return !Physics.Raycast(origin, wideRight, obstacleAvoidDistance)
                ? wideRight
                : Quaternion.Euler(0f, -75f, 0f) * desiredDir;
        }

        private void ApplyGravityOnly()
        {
            if (_controller == null || !_controller.enabled) return;

            if (_controller.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = -2f;
            else
                _verticalVelocity += gravity * Time.deltaTime;

            _controller.Move(Vector3.up * _verticalVelocity * Time.deltaTime);
        }
    }
}