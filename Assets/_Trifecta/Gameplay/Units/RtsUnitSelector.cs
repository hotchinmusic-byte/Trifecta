using System;
using System.Collections.Generic;
using UnityEngine;
using Trifecta.Core.Data;
using Trifecta.World;

namespace Trifecta.Gameplay
{
    public struct RtsContextOption
    {
        public string Label;
        public Color Accent;
        public Action OnSelected;

        public RtsContextOption(string label, Color accent, Action onSelected)
        {
            Label = label;
            Accent = accent;
            OnSelected = onSelected;
        }
    }

    public enum RtsOrderMode
    {
        BoxSelect,
        CircleSelect,
        MoveArea,
        MineArea,
        AttackArea
    }

    /// <summary>
    /// PA:Titans-inspired RTS unit selection and order dispatcher:
    /// - Left-click single unit (Shift to toggle/add) or drag screen marquee / world-space circle up to full 2000m map
    /// - Order modes: CircleSelect, MoveArea, MineArea, AttackArea (drag circle from 2m to whole map!)
    /// - Right-click terrain -> formation Move, deposit -> Mine/Gather, hostile -> Attack
    /// - Release Prisoner & Return to Base helpers
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RtsUnitSelector : MonoBehaviour
    {
        public static RtsUnitSelector Instance { get; private set; }

        public float formationSpacing = 3.2f;
        public float maxCircleRadius = 2000f;
        public RtsOrderMode activeOrderMode = RtsOrderMode.BoxSelect;

        private readonly List<NpcSquadAgent> _selectedAgents = new List<NpcSquadAgent>();
        private SettlerController _selectedSettler;

        public IReadOnlyList<NpcSquadAgent> SelectedAgents => _selectedAgents;
        public SettlerController SelectedSettler => _selectedSettler;
        public int TotalSelectedCount => _selectedAgents.Count + (_selectedSettler != null ? 1 : 0);

        public bool IsBoxSelecting { get; private set; }
        public Vector2 BoxStartScreen { get; private set; }
        public Vector2 BoxEndScreen { get; private set; }

        public bool IsCircleDragging { get; private set; }
        public Vector3 CircleCenterWorld { get; private set; }
        public float CircleRadiusMeters { get; private set; }
        private LineRenderer _liveCircleLine;

        private struct OrderMarker
        {
            public LineRenderer Ring;
            public float Remaining;
            public float Total;
            public Vector3 Center;
            public Color Color;
        }

        private readonly List<OrderMarker> _markers = new List<OrderMarker>();
        private Material _markerMat;

        public event Action OnSelectionChanged;
        public event Action<string, Color> OnOrderFeedback;
        public event Action OnContextMenuChanged;

        public bool IsContextMenuOpen { get; private set; }
        public Vector2 ContextMenuScreenPos { get; private set; }
        public string ContextMenuTitle { get; private set; } = string.Empty;
        private readonly List<RtsContextOption> _contextOptions = new List<RtsContextOption>();
        public IReadOnlyList<RtsContextOption> ContextOptions => _contextOptions;

        public void CloseContextMenu()
        {
            if (!IsContextMenuOpen) return;
            IsContextMenuOpen = false;
            _contextOptions.Clear();
            OnContextMenuChanged?.Invoke();
        }

        public void ExecuteContextOption(int index)
        {
            if (!IsContextMenuOpen || index < 0 || index >= _contextOptions.Count) return;
            Action act = _contextOptions[index].OnSelected;
            CloseContextMenu();
            act?.Invoke();
        }

        /// <summary>
        /// True RTS right-click context orders: right-clicking another unit, prisoner,
        /// structure, deposit, or ground opens tailored orders (Follow, Heal, Escort,
        /// Attack, Intimidate, Diplomacy, Repair, Salvage, Patrol, Mine, Trench).
        /// </summary>
        public void OpenContextOrderAtRay(Ray ray, Vector2 screenPos, SectorHeightmapFoundation worldFoundation, bool forcePatrol = false)
        {
            CloseContextMenu();

            if (TotalSelectedCount == 0)
            {
                SettlerController fallback = FindAnyObjectByType<SettlerController>();
                if (fallback == null) return;
                _selectedSettler = fallback;
                _selectedSettler.SetSelected(true);
                OnSelectionChanged?.Invoke();
            }

            if (forcePatrol)
            {
                Vector3 target;
                if (Physics.Raycast(ray, out RaycastHit pHit, 2500f)) target = pHit.point;
                else if (worldFoundation != null)
                {
                    Plane pl = new Plane(Vector3.up, new Vector3(0f, worldFoundation.apronHeightMeters, 0f));
                    target = pl.Raycast(ray, out float enter) ? ray.GetPoint(enter) : Vector3.zero;
                }
                else return;

                IssuePatrolOrder(target);
                return;
            }

            if (!Physics.Raycast(ray, out RaycastHit hit, 2500f))
            {
                IssueContextOrder(ray, worldFoundation);
                return;
            }

            // 1) Right-click another NPC (Friendly / Hostile / Prisoner)
            NpcSquadAgent targetNpc = hit.collider.GetComponentInParent<NpcSquadAgent>();
            if (targetNpc != null && !targetNpc.IsDefeated)
            {
                _contextOptions.Clear();
                if (targetNpc.IsPrisoner)
                {
                    ContextMenuTitle = $"{targetNpc.unitName} [PRISONER]";
                    _contextOptions.Add(new RtsContextOption("Send to Prison", new Color(0.96f, 0.72f, 0.25f), () => targetNpc.SendToBasePrison()));
                    _contextOptions.Add(new RtsContextOption("Release Parole", new Color(0.42f, 0.95f, 0.65f), () => targetNpc.ReleasePrisoner()));
                    _contextOptions.Add(new RtsContextOption("Follow", new Color(0.45f, 0.88f, 1f), () => OrderFollowTransform(targetNpc.transform, targetNpc.unitName)));
                }
                else if (targetNpc.isFriendlyToPlayer)
                {
                    ContextMenuTitle = $"{targetNpc.unitName} (Ally)";
                    _contextOptions.Add(new RtsContextOption("Follow", new Color(0.45f, 0.88f, 1f), () => OrderFollowTransform(targetNpc.transform, targetNpc.unitName)));
                    _contextOptions.Add(new RtsContextOption("Escort / Guard", new Color(0.38f, 0.95f, 0.72f), () => OrderEscortTransform(targetNpc.transform, targetNpc.unitName)));
                    _contextOptions.Add(new RtsContextOption("Heal (Meds)", new Color(0.48f, 0.96f, 0.56f), () => OrderHealTarget(targetNpc, null)));
                    _contextOptions.Add(new RtsContextOption("Move Here", new Color(0.75f, 0.82f, 0.9f), () => IssueFormationMove(hit.point, worldFoundation)));
                }
                else
                {
                    ContextMenuTitle = $"{targetNpc.unitName} (Hostile)";
                    _contextOptions.Add(new RtsContextOption("Attack", new Color(1f, 0.36f, 0.28f), () => OrderAttackNpc(targetNpc)));
                    _contextOptions.Add(new RtsContextOption("Intimidate", new Color(1f, 0.82f, 0.28f), () => OrderIntimidateNpc(targetNpc)));
                    _contextOptions.Add(new RtsContextOption("Diplomacy", new Color(0.45f, 0.85f, 1f), () => OrderDiplomacyNpc(targetNpc)));
                    _contextOptions.Add(new RtsContextOption("Follow", new Color(0.78f, 0.84f, 0.9f), () => OrderFollowTransform(targetNpc.transform, targetNpc.unitName)));
                }

                ContextMenuScreenPos = screenPos;
                IsContextMenuOpen = true;
                OnContextMenuChanged?.Invoke();
                return;
            }

            // 2) Right-click Commander (SettlerController)
            SettlerController targetSettler = hit.collider.GetComponentInParent<SettlerController>();
            if (targetSettler != null)
            {
                ContextMenuTitle = "Commander (Settler)";
                _contextOptions.Clear();
                _contextOptions.Add(new RtsContextOption("Follow", new Color(0.45f, 0.88f, 1f), () => OrderFollowTransform(targetSettler.transform, "Commander")));
                _contextOptions.Add(new RtsContextOption("Escort / Guard", new Color(0.38f, 0.95f, 0.72f), () => OrderEscortTransform(targetSettler.transform, "Commander")));
                _contextOptions.Add(new RtsContextOption("Heal (Meds)", new Color(0.48f, 0.96f, 0.56f), () => OrderHealTarget(null, targetSettler)));
                ContextMenuScreenPos = screenPos;
                IsContextMenuOpen = true;
                OnContextMenuChanged?.Invoke();
                return;
            }

            // 3) Right-click Structure (Village buildings, Bandit Camp, Walls, Base Shelter)
            StructureBridge targetStruct = hit.collider.GetComponentInParent<StructureBridge>();
            if (targetStruct != null)
            {
                ContextMenuTitle = $"{targetStruct.name} [{targetStruct.Record.DamageState}]";
                _contextOptions.Clear();
                _contextOptions.Add(new RtsContextOption("Repair", new Color(0.48f, 0.95f, 0.62f), () => OrderStructure(targetStruct, NpcOrderType.RepairStructure)));
                _contextOptions.Add(new RtsContextOption("Salvage", new Color(0.98f, 0.78f, 0.30f), () => OrderStructure(targetStruct, NpcOrderType.SalvageStructure)));
                _contextOptions.Add(new RtsContextOption("Attack / Breach", new Color(1f, 0.36f, 0.28f), () => OrderStructure(targetStruct, NpcOrderType.AttackStructure)));
                _contextOptions.Add(new RtsContextOption("Guard / Move", new Color(0.45f, 0.85f, 1f), () => IssueFormationMove(hit.point, worldFoundation)));
                ContextMenuScreenPos = screenPos;
                IsContextMenuOpen = true;
                OnContextMenuChanged?.Invoke();
                return;
            }

            // 4) Resource deposit or ground -> direct snappy RTS action!
            IssueContextOrder(ray, worldFoundation);
        }

        public void IssuePatrolOrder(Vector3 destPoint)
        {
            int count = 0;
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                NpcSquadAgent a = _selectedAgents[i];
                if (a == null || a.IsPrisoner) continue;
                a.IssuePatrolOrder(a.transform.position, destPoint);
                count++;
            }
            SpawnOrderMarker(destPoint, new Color(0.38f, 0.82f, 1f), 0.8f);
            OnOrderFeedback?.Invoke($"Patrol loop set for {count} unit(s).", new Color(0.45f, 0.88f, 1f));
        }

        public void OrderFollowCommander(SettlerController commander)
        {
            if (commander == null)
                commander = FindAnyObjectByType<SettlerController>();
            if (commander == null) return;

            if (_selectedAgents.Count == 0)
            {
                var all = NpcSquadAgent.AllAgents;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i] != null && all[i].isFriendlyToPlayer && !all[i].IsDefeated && !all[i].IsPrisoner)
                        _selectedAgents.Add(all[i]);
                }
                OnSelectionChanged?.Invoke();
            }

            OrderFollowTransform(commander.transform, "Commander");
            SpawnOrderMarker(commander.transform.position, new Color(0.25f, 0.95f, 1f), 0.85f);
        }

        public void OrderFollowTransform(Transform target, string label)
        {
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                NpcSquadAgent a = _selectedAgents[i];
                if (a != null && a.transform != target && !a.IsPrisoner)
                    a.IssueOrder(NpcOrderType.FollowPlayer, target, target.position);
            }
            SpawnOrderMarker(target.position, new Color(0.45f, 0.88f, 1f), 0.65f);
            OnOrderFeedback?.Invoke($"Following {label}.", new Color(0.45f, 0.88f, 1f));
        }

        public void OrderEscortTransform(Transform target, string label)
        {
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                NpcSquadAgent a = _selectedAgents[i];
                if (a != null && a.transform != target && !a.IsPrisoner)
                    a.IssueEscortOrder(target);
            }
            SpawnOrderMarker(target.position, new Color(0.38f, 0.95f, 0.72f), 0.7f);
            OnOrderFeedback?.Invoke($"Escorting {label}.", new Color(0.38f, 0.95f, 0.72f));
        }

        public void OrderHealTarget(NpcSquadAgent ally, SettlerController settler)
        {
            Transform tr = ally != null ? ally.transform : settler.transform;
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                NpcSquadAgent a = _selectedAgents[i];
                if (a != null && a != ally && !a.IsPrisoner)
                    a.IssueHealOrder(ally, settler);
            }
            SpawnOrderMarker(tr.position, new Color(0.45f, 0.95f, 0.62f), 0.7f);
            OnOrderFeedback?.Invoke($"Healing {(ally != null ? ally.unitName : "Commander")}.", new Color(0.45f, 0.95f, 0.62f));
        }

        public void OrderAttackNpc(NpcSquadAgent enemy)
        {
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                NpcSquadAgent a = _selectedAgents[i];
                if (a != null && !a.IsPrisoner)
                    a.IssueAttackOrder(enemy);
            }
            SpawnOrderMarker(enemy.transform.position, new Color(1f, 0.34f, 0.26f), 0.75f);
            OnOrderFeedback?.Invoke($"Attacking {enemy.unitName}.", new Color(1f, 0.42f, 0.35f));
        }

        public void OrderIntimidateNpc(NpcSquadAgent enemy)
        {
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                NpcSquadAgent a = _selectedAgents[i];
                if (a != null && !a.IsPrisoner)
                    a.IssueIntimidateOrder(enemy);
            }
            SpawnOrderMarker(enemy.transform.position, new Color(1f, 0.82f, 0.28f), 0.75f);
            OnOrderFeedback?.Invoke($"Moving to intimidate {enemy.unitName}.", new Color(1f, 0.82f, 0.28f));
        }

        public void OrderDiplomacyNpc(NpcSquadAgent enemy)
        {
            if (SettlementEconomyManager.Instance == null) return;
            var res = SettlementEconomyManager.Instance.EvaluateDiplomacy(enemy.gearCombatLevel, enemy.factionLoyalty);
            if (res.Outcome == Trifecta.Core.Simulation.DiplomaticOutcome.AutoSurrender)
                enemy.ForceCapture(_selectedSettler != null ? _selectedSettler.transform : null);
            else if (res.Outcome == Trifecta.Core.Simulation.DiplomaticOutcome.Standoff)
                enemy.BeginStandoff(_selectedSettler != null ? _selectedSettler.transform : null);
        }

        public void OrderStructure(StructureBridge bridge, NpcOrderType kind)
        {
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                NpcSquadAgent a = _selectedAgents[i];
                if (a == null || a.IsPrisoner) continue;
                if (kind == NpcOrderType.RepairStructure) a.IssueRepairStructureOrder(bridge);
                else if (kind == NpcOrderType.SalvageStructure) a.IssueSalvageStructureOrder(bridge);
                else if (kind == NpcOrderType.AttackStructure) a.IssueAttackStructureOrder(bridge);
            }
            Color col = kind == NpcOrderType.RepairStructure ? new Color(0.45f, 0.95f, 0.62f)
                : kind == NpcOrderType.SalvageStructure ? new Color(0.98f, 0.78f, 0.30f)
                : new Color(1f, 0.36f, 0.28f);
            SpawnOrderMarker(bridge.transform.position, col, 0.8f);
            OnOrderFeedback?.Invoke($"{kind}: {bridge.name}", col);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            Shader s = Shader.Find("Sprites/Default");
            _markerMat = new Material(s != null ? s : Shader.Find("Universal Render Pipeline/Unlit"));
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            if (_markerMat != null)
                Destroy(_markerMat);
        }

        private void Update()
        {
            CleanupInvalidSelection();
            UpdateOrderMarkers();
        }

        public void BeginBoxSelect(Vector2 screenPos)
        {
            IsBoxSelecting = true;
            BoxStartScreen = screenPos;
            BoxEndScreen = screenPos;
        }

        public void UpdateBoxSelect(Vector2 screenPos)
        {
            if (!IsBoxSelecting) return;
            BoxEndScreen = screenPos;
        }

        public void EndBoxSelect(Camera cam, bool additive)
        {
            if (!IsBoxSelecting) return;
            IsBoxSelecting = false;

            if (cam == null) return;

            Rect rect = GetScreenRect(BoxStartScreen, BoxEndScreen);
            if (!additive)
                ClearSelection(notify: false);

            var allAgents = NpcSquadAgent.AllAgents;
            for (int i = 0; i < allAgents.Count; i++)
            {
                NpcSquadAgent npc = allAgents[i];
                if (npc == null || !npc.isFriendlyToPlayer || npc.IsDefeated) continue;
                Vector3 sp = cam.WorldToScreenPoint(npc.transform.position + Vector3.up * 0.9f);
                if (sp.z > 0f && rect.Contains(new Vector2(sp.x, sp.y)))
                    AddAgentInternal(npc);
            }

            SettlerController settler = FindAnyObjectByType<SettlerController>();
            if (settler != null)
            {
                Vector3 sp = cam.WorldToScreenPoint(settler.transform.position + Vector3.up * 0.9f);
                if (sp.z > 0f && rect.Contains(new Vector2(sp.x, sp.y)))
                {
                    _selectedSettler = settler;
                    _selectedSettler.SetSelected(true);
                }
            }

            OnSelectionChanged?.Invoke();
        }

        public void CancelBoxSelect()
        {
            IsBoxSelecting = false;
            IsCircleDragging = false;
            if (_liveCircleLine != null)
                _liveCircleLine.gameObject.SetActive(false);
        }

        public void SetOrderMode(RtsOrderMode mode)
        {
            activeOrderMode = mode;
            CancelBoxSelect();
            OnOrderFeedback?.Invoke($"Order Mode: {mode}", GetOrderModeColor(mode));
        }

        public void BeginCircleDrag(Vector3 worldCenter)
        {
            IsCircleDragging = true;
            CircleCenterWorld = worldCenter;
            CircleRadiusMeters = 2f;
            EnsureLiveCircleLine();
            _liveCircleLine.gameObject.SetActive(true);
            UpdateLiveCircleVisual();
        }

        public void UpdateCircleDrag(Vector3 currentWorldPos)
        {
            if (!IsCircleDragging) return;
            Vector3 flat = currentWorldPos - CircleCenterWorld;
            flat.y = 0f;
            CircleRadiusMeters = Mathf.Clamp(flat.magnitude, 2f, maxCircleRadius);
            UpdateLiveCircleVisual();
        }

        public void EndCircleDrag(bool additive, SectorHeightmapFoundation worldFoundation)
        {
            if (!IsCircleDragging) return;
            IsCircleDragging = false;
            if (_liveCircleLine != null)
                _liveCircleLine.gameObject.SetActive(false);

            Vector3 center = CircleCenterWorld;
            float radius = CircleRadiusMeters;
            Color col = GetOrderModeColor(activeOrderMode);

            if (activeOrderMode == RtsOrderMode.CircleSelect)
            {
                if (!additive) ClearSelection(notify: false);
                var all = NpcSquadAgent.AllAgents;
                for (int i = 0; i < all.Count; i++)
                {
                    NpcSquadAgent npc = all[i];
                    if (npc == null || !npc.isFriendlyToPlayer || npc.IsDefeated) continue;
                    Vector3 f = npc.transform.position - center;
                    f.y = 0f;
                    if (f.magnitude <= radius)
                        AddAgentInternal(npc);
                }

                SettlerController sc = FindAnyObjectByType<SettlerController>();
                if (sc != null)
                {
                    Vector3 f = sc.transform.position - center;
                    f.y = 0f;
                    if (f.magnitude <= radius)
                    {
                        _selectedSettler = sc;
                        _selectedSettler.SetSelected(true);
                    }
                }
                OnSelectionChanged?.Invoke();
                OnOrderFeedback?.Invoke($"Circle selected {TotalSelectedCount} unit(s) ({radius:0}m radius).", col);
            }
            else if (activeOrderMode == RtsOrderMode.MoveArea)
            {
                IssueFormationMove(center, worldFoundation);
                activeOrderMode = RtsOrderMode.BoxSelect;
            }
            else if (activeOrderMode == RtsOrderMode.MineArea)
            {
                int assigned = AssignMineArea(center, radius);
                OnOrderFeedback?.Invoke($"Mine area ({radius:0}m): {assigned} unit(s) dispatched.", col);
                activeOrderMode = RtsOrderMode.BoxSelect;
            }
            else if (activeOrderMode == RtsOrderMode.AttackArea)
            {
                int assigned = AssignAttackArea(center, radius);
                OnOrderFeedback?.Invoke($"Attack area ({radius:0}m): {assigned} unit(s) engaging.", col);
                activeOrderMode = RtsOrderMode.BoxSelect;
            }

            SpawnOrderMarker(center, col, 0.9f);
        }

        public void OrderReturnToBase()
        {
            if (BaseResupplyZone.Instance == null)
            {
                OnOrderFeedback?.Invoke("No home base resupply zone found.", new Color(1f, 0.45f, 0.35f));
                return;
            }

            Vector3 basePos = BaseResupplyZone.Instance.transform.position;
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                if (_selectedAgents[i] != null && !_selectedAgents[i].IsPrisoner)
                    _selectedAgents[i].IssueOrder(NpcOrderType.ReturnToBase, null, basePos);
            }
            if (_selectedSettler != null)
                _selectedSettler.IssueMoveTo(basePos);

            SpawnOrderMarker(basePos, new Color(0.28f, 0.85f, 1f), 0.85f);
            OnOrderFeedback?.Invoke("Returning selected units to base for unload/resupply.", new Color(0.35f, 0.88f, 1f));
        }

        public void ReleaseSelectedPrisoners()
        {
            int count = 0;
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                if (_selectedAgents[i] != null && _selectedAgents[i].IsPrisoner)
                {
                    _selectedAgents[i].ReleasePrisoner();
                    count++;
                }
            }

            if (count == 0)
            {
                var all = NpcSquadAgent.AllAgents;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i] != null && all[i].IsPrisoner)
                    {
                        all[i].ReleasePrisoner();
                        count++;
                    }
                }
            }

            if (count == 0)
                OnOrderFeedback?.Invoke("No captured prisoners to release.", new Color(1f, 0.78f, 0.35f));
        }

        public void OrderSendPrisonersToBase()
        {
            int count = 0;
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                if (_selectedAgents[i] != null && _selectedAgents[i].IsPrisoner)
                {
                    _selectedAgents[i].SendToBasePrison();
                    count++;
                }
            }
            if (count == 0)
            {
                var all = NpcSquadAgent.AllAgents;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i] != null && all[i].IsPrisoner && all[i].moraleState != NpcMoraleState.Imprisoned)
                    {
                        all[i].SendToBasePrison();
                        count++;
                    }
                }
            }
            if (count == 0)
                OnOrderFeedback?.Invoke("No unescorted prisoners to send to prison.", new Color(1f, 0.78f, 0.35f));
        }

        public void OrderMineGroundHere()
        {
            int count = 0;
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                NpcSquadAgent a = _selectedAgents[i];
                if (a != null && !a.IsPrisoner)
                {
                    a.IssueMineGroundOrder(a.transform.position);
                    count++;
                }
            }
            if (count > 0)
                OnOrderFeedback?.Invoke($"{count} unit(s) mining ground beneath them.", new Color(0.88f, 0.78f, 0.42f));
        }

        public void OrderDigTrenchHere()
        {
            int count = 0;
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                NpcSquadAgent a = _selectedAgents[i];
                if (a != null && !a.IsPrisoner)
                {
                    Vector3 trenchEnd = a.transform.position + a.transform.forward * 14f;
                    a.IssueDigTrenchOrder(trenchEnd);
                    count++;
                }
            }
            if (count > 0)
                OnOrderFeedback?.Invoke($"{count} unit(s) excavating defensive trench.", new Color(0.75f, 0.85f, 0.55f));
        }

        private int AssignMineArea(Vector3 center, float radius)
        {
            if (TotalSelectedCount == 0) SelectAllFriendly();

            var deposits = new List<ResourceDepositNode>();
            var allNodes = ResourceDepositNode.AllNodes;
            for (int i = 0; i < allNodes.Count; i++)
            {
                ResourceDepositNode n = allNodes[i];
                if (n == null || n.IsDepleted) continue;
                Vector3 f = n.transform.position - center;
                f.y = 0f;
                if (f.magnitude <= radius)
                    deposits.Add(n);
            }

            if (deposits.Count == 0) return 0;

            int count = 0;
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                NpcSquadAgent a = _selectedAgents[i];
                if (a == null || a.IsPrisoner) continue;
                a.IssueGatherOrder(deposits[i % deposits.Count]);
                count++;
            }
            if (_selectedSettler != null)
            {
                _selectedSettler.IssueGatherOrder(deposits[0]);
                count++;
            }
            return count;
        }

        private int AssignAttackArea(Vector3 center, float radius)
        {
            if (TotalSelectedCount == 0) SelectAllFriendly();

            NpcSquadAgent nearestEnemy = null;
            float best = radius;
            var all = NpcSquadAgent.AllAgents;
            for (int i = 0; i < all.Count; i++)
            {
                NpcSquadAgent e = all[i];
                if (e == null || e.isFriendlyToPlayer || e.IsDefeated) continue;
                Vector3 f = e.transform.position - center;
                f.y = 0f;
                if (f.magnitude <= best)
                {
                    best = f.magnitude;
                    nearestEnemy = e;
                }
            }

            int count = 0;
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                NpcSquadAgent a = _selectedAgents[i];
                if (a == null || a.IsPrisoner) continue;
                if (nearestEnemy != null) a.IssueAttackOrder(nearestEnemy);
                else a.IssueOrder(NpcOrderType.MoveToPoint, null, center);
                count++;
            }
            return count;
        }

        private void EnsureLiveCircleLine()
        {
            if (_liveCircleLine != null) return;
            GameObject go = new GameObject("PA_AreaCommandCircle");
            go.transform.SetParent(transform, false);
            _liveCircleLine = go.AddComponent<LineRenderer>();
            _liveCircleLine.useWorldSpace = true;
            _liveCircleLine.loop = true;
            _liveCircleLine.positionCount = 64;
            _liveCircleLine.sharedMaterial = _markerMat;
            _liveCircleLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void UpdateLiveCircleVisual()
        {
            if (_liveCircleLine == null) return;
            Color c = GetOrderModeColor(activeOrderMode);
            _liveCircleLine.startColor = c;
            _liveCircleLine.endColor = c;
            float lineW = Mathf.Clamp(CircleRadiusMeters * 0.015f, 0.25f, 6f);
            _liveCircleLine.startWidth = lineW;
            _liveCircleLine.endWidth = lineW;

            SectorHeightmapFoundation wf = FindAnyObjectByType<SectorHeightmapFoundation>();
            const int segs = 64;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                Vector3 p = CircleCenterWorld + new Vector3(Mathf.Cos(a) * CircleRadiusMeters, 0f, Mathf.Sin(a) * CircleRadiusMeters);
                p.y = (wf != null ? wf.SampleHeightAtWorld(p) : CircleCenterWorld.y) + 0.6f;
                _liveCircleLine.SetPosition(i, p);
            }
        }

        public static Color GetOrderModeColor(RtsOrderMode mode)
        {
            switch (mode)
            {
                case RtsOrderMode.MoveArea: return new Color(0.32f, 0.88f, 1f, 0.92f);
                case RtsOrderMode.MineArea: return new Color(1f, 0.82f, 0.25f, 0.92f);
                case RtsOrderMode.AttackArea: return new Color(1f, 0.32f, 0.26f, 0.92f);
                case RtsOrderMode.CircleSelect:
                case RtsOrderMode.BoxSelect:
                default: return new Color(0.28f, 0.96f, 0.56f, 0.92f);
            }
        }

        public bool SelectUnderRay(Ray ray, bool additive)
        {
            if (!Physics.Raycast(ray, out RaycastHit hit, 2500f))
            {
                if (!additive) ClearSelection();
                return false;
            }

            NpcSquadAgent npc = hit.collider.GetComponentInParent<NpcSquadAgent>();
            if (npc != null && npc.isFriendlyToPlayer && !npc.IsDefeated)
            {
                if (additive && _selectedAgents.Contains(npc))
                {
                    npc.SetSelected(false);
                    _selectedAgents.Remove(npc);
                }
                else
                {
                    if (!additive) ClearSelection(notify: false);
                    AddAgentInternal(npc);
                }
                OnSelectionChanged?.Invoke();
                return true;
            }

            SettlerController settler = hit.collider.GetComponentInParent<SettlerController>();
            if (settler != null)
            {
                if (additive && _selectedSettler == settler)
                {
                    _selectedSettler.SetSelected(false);
                    _selectedSettler = null;
                }
                else
                {
                    if (!additive) ClearSelection(notify: false);
                    _selectedSettler = settler;
                    _selectedSettler.SetSelected(true);
                }
                OnSelectionChanged?.Invoke();
                return true;
            }

            if (!additive) ClearSelection();
            return false;
        }

        public void SelectAllFriendly()
        {
            ClearSelection(notify: false);
            SettlerController settler = FindAnyObjectByType<SettlerController>();
            if (settler != null)
            {
                _selectedSettler = settler;
                _selectedSettler.SetSelected(true);
            }

            var all = NpcSquadAgent.AllAgents;
            for (int i = 0; i < all.Count; i++)
            {
                NpcSquadAgent npc = all[i];
                if (npc != null && npc.isFriendlyToPlayer && !npc.IsDefeated)
                    AddAgentInternal(npc);
            }

            OnSelectionChanged?.Invoke();
        }

        public void ClearSelection(bool notify = true)
        {
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                if (_selectedAgents[i] != null)
                    _selectedAgents[i].SetSelected(false);
            }
            _selectedAgents.Clear();

            if (_selectedSettler != null)
            {
                _selectedSettler.SetSelected(false);
                _selectedSettler = null;
            }

            if (notify) OnSelectionChanged?.Invoke();
        }

        public void IssueContextOrder(Ray ray, SectorHeightmapFoundation worldFoundation)
        {
            if (TotalSelectedCount == 0)
            {
                // Auto-select default settler for convenience so RMB always works out of the box
                SettlerController fallback = FindAnyObjectByType<SettlerController>();
                if (fallback == null) return;
                _selectedSettler = fallback;
                _selectedSettler.SetSelected(true);
                OnSelectionChanged?.Invoke();
            }

            if (Physics.Raycast(ray, out RaycastHit hit, 2500f))
            {
                // 1) Right-click Resource Deposit / Loot Cache -> Gather
                ResourceDepositNode deposit = hit.collider.GetComponentInParent<ResourceDepositNode>();
                if (deposit != null && !deposit.IsDepleted)
                {
                    IssueGatherToSelected(deposit);
                    SpawnOrderMarker(deposit.transform.position, ResourceDepositNode.GetResourceColor(deposit.resourceType), 0.75f);
                    return;
                }

                // 2) Right-click Commander -> Selected units Follow Commander
                SettlerController targetSettler = hit.collider.GetComponentInParent<SettlerController>();
                if (targetSettler != null)
                {
                    OrderFollowTransform(targetSettler.transform, "Commander");
                    SpawnOrderMarker(targetSettler.transform.position, new Color(0.25f, 0.95f, 1f), 0.85f);
                    return;
                }

                // 3) Right-click NPC -> Friendly: Follow | Prisoner: Send to Prison | Hostile: Attack
                NpcSquadAgent targetNpc = hit.collider.GetComponentInParent<NpcSquadAgent>();
                if (targetNpc != null && !targetNpc.IsDefeated)
                {
                    if (targetNpc.IsPrisoner)
                    {
                        targetNpc.SendToBasePrison();
                        SpawnOrderMarker(targetNpc.transform.position, new Color(0.96f, 0.72f, 0.25f), 0.75f);
                        OnOrderFeedback?.Invoke($"Captured {targetNpc.unitName} -> Base Prison", new Color(0.96f, 0.72f, 0.25f));
                        return;
                    }
                    if (targetNpc.isFriendlyToPlayer)
                    {
                        OrderFollowTransform(targetNpc.transform, targetNpc.unitName);
                        SpawnOrderMarker(targetNpc.transform.position, new Color(0.45f, 0.88f, 1f), 0.75f);
                        return;
                    }

                    for (int i = 0; i < _selectedAgents.Count; i++)
                    {
                        if (_selectedAgents[i] != null)
                            _selectedAgents[i].IssueAttackOrder(targetNpc);
                    }
                    if (_selectedSettler != null)
                        _selectedSettler.IssueMoveTo(targetNpc.transform.position);

                    SpawnOrderMarker(targetNpc.transform.position, new Color(1f, 0.30f, 0.24f), 0.7f);
                    OnOrderFeedback?.Invoke($"Attack order: {targetNpc.unitName}", new Color(1f, 0.42f, 0.35f));
                    return;
                }

                // 4) Right-click Structure -> Repair friendly or Attack/Demolish hostile/derelict
                StructureBridge bridge = hit.collider.GetComponentInParent<StructureBridge>();
                if (bridge != null && bridge.Record != null && bridge.Record.DamageState != DamageState.Rubble)
                {
                    if (bridge.Record.Faction == FactionId.Player || bridge.Record.Faction == FactionId.AlliedSurvivors)
                    {
                        OrderStructure(bridge, NpcOrderType.RepairStructure);
                        SpawnOrderMarker(bridge.transform.position, new Color(0.45f, 0.95f, 0.62f), 0.8f);
                        return;
                    }
                    if (bridge.Record.Faction == FactionId.RivalFaction || bridge.Record.Faction == FactionId.TheLegion || bridge.Record.Faction == FactionId.LocustArmy)
                    {
                        OrderStructure(bridge, NpcOrderType.AttackStructure);
                        SpawnOrderMarker(bridge.transform.position, new Color(1f, 0.35f, 0.25f), 0.8f);
                        return;
                    }
                }

                IssueFormationMove(hit.point, worldFoundation);
                return;
            }

            if (worldFoundation != null)
            {
                float approxY = worldFoundation.SampleHeightAtWorld(ray.origin + ray.direction * 100f);
                Plane fallbackPlane = new Plane(Vector3.up, new Vector3(0f, approxY, 0f));
                if (fallbackPlane.Raycast(ray, out float enter))
                    IssueFormationMove(ray.GetPoint(enter), worldFoundation);
            }
        }

        public void IssueFormationMove(Vector3 center, SectorHeightmapFoundation worldFoundation)
        {
            int count = TotalSelectedCount;
            if (count == 0) return;

            int cols = Mathf.CeilToInt(Mathf.Sqrt(count));
            int slot = 0;

            if (_selectedSettler != null)
            {
                Vector3 target = GetFormationSlot(center, slot++, count, cols, worldFoundation);
                _selectedSettler.IssueMoveTo(target);
            }

            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                NpcSquadAgent npc = _selectedAgents[i];
                if (npc == null) continue;
                Vector3 target = GetFormationSlot(center, slot++, count, cols, worldFoundation);
                npc.IssueOrder(NpcOrderType.MoveToPoint, null, target);
            }

            SpawnOrderMarker(center, new Color(0.32f, 0.95f, 0.62f), 0.65f);
            OnOrderFeedback?.Invoke($"Move order issued ({count} unit{(count == 1 ? "" : "s")}).", new Color(0.45f, 0.92f, 1f));
        }

        public void IssueGatherToSelected(ResourceDepositNode deposit)
        {
            if (deposit == null) return;
            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                if (_selectedAgents[i] != null)
                    _selectedAgents[i].IssueGatherOrder(deposit);
            }
            if (_selectedSettler != null)
                _selectedSettler.IssueGatherOrder(deposit);

            OnOrderFeedback?.Invoke($"Gather order: {deposit.displayName} ({deposit.remainingAmount} left)", ResourceDepositNode.GetResourceColor(deposit.resourceType));
        }

        public void IssueGatherNearest()
        {
            Vector3 anchor = Vector3.zero;
            if (_selectedSettler != null) anchor = _selectedSettler.transform.position;
            else if (_selectedAgents.Count > 0 && _selectedAgents[0] != null) anchor = _selectedAgents[0].transform.position;
            else return;

            ResourceDepositNode nearest = ResourceDepositNode.FindNearestAvailable(anchor);
            if (nearest != null)
            {
                IssueGatherToSelected(nearest);
                SpawnOrderMarker(nearest.transform.position, ResourceDepositNode.GetResourceColor(nearest.resourceType), 0.85f);
            }
            else
            {
                OnOrderFeedback?.Invoke("No resource deposits remaining nearby.", new Color(1f, 0.78f, 0.35f));
            }
        }

        public void IssueSimpleOrder(NpcOrderType order)
        {
            Transform leader = _selectedSettler != null ? _selectedSettler.transform : null;
            if (leader == null)
            {
                SettlerController sc = FindAnyObjectByType<SettlerController>();
                if (sc != null) leader = sc.transform;
            }

            for (int i = 0; i < _selectedAgents.Count; i++)
            {
                if (_selectedAgents[i] != null)
                    _selectedAgents[i].IssueOrder(order, leader, _selectedAgents[i].transform.position);
            }

            if (order == NpcOrderType.HoldPosition && _selectedSettler != null)
                _selectedSettler.IssueMoveTo(_selectedSettler.transform.position);

            OnOrderFeedback?.Invoke($"Order: {order} ({_selectedAgents.Count} NPC(s))", new Color(0.45f, 0.92f, 1f));
        }

        public string GetSelectionSummary()
        {
            int total = TotalSelectedCount;
            if (total == 0) return string.Empty;

            if (total == 1)
            {
                if (_selectedSettler != null)
                    return $"SELECTED: Commander (Settler)  ·  {(string.IsNullOrEmpty(_selectedSettler.targetDeposit?.displayName) ? (_selectedSettler.hasMoveOrder ? "Moving" : "Idle") : "Gathering " + _selectedSettler.targetDeposit.displayName)}";
                NpcSquadAgent a = _selectedAgents[0];
                return $"SELECTED: {a.unitName}  ·  HP {a.currentHp:0}/{a.maxHp:0}  ·  {a.currentOrder}";
            }

            return $"SELECTED: {total} Units  (RMB Ground Move · RMB Deposit Gather · RMB Enemy Attack)";
        }

        public static Rect GetScreenRect(Vector2 p1, Vector2 p2)
        {
            float x = Mathf.Min(p1.x, p2.x);
            float y = Mathf.Min(p1.y, p2.y);
            float w = Mathf.Abs(p1.x - p2.x);
            float h = Mathf.Abs(p1.y - p2.y);
            return new Rect(x, y, w, h);
        }

        private Vector3 GetFormationSlot(Vector3 center, int index, int total, int cols, SectorHeightmapFoundation world)
        {
            if (total == 1)
            {
                if (world != null) center.y = world.SampleHeightAtWorld(center);
                return center;
            }

            int row = index / cols;
            int col = index % cols;
            float offsetX = (col - (cols - 1) * 0.5f) * formationSpacing;
            float offsetZ = -row * formationSpacing;
            Vector3 p = center + new Vector3(offsetX, 0f, offsetZ);
            if (world != null) p.y = world.SampleHeightAtWorld(p);
            return p;
        }

        private void AddAgentInternal(NpcSquadAgent npc)
        {
            if (!_selectedAgents.Contains(npc))
            {
                _selectedAgents.Add(npc);
                npc.SetSelected(true);
            }
        }

        private void CleanupInvalidSelection()
        {
            bool changed = false;
            for (int i = _selectedAgents.Count - 1; i >= 0; i--)
            {
                NpcSquadAgent a = _selectedAgents[i];
                if (a == null || a.IsDefeated || !a.isFriendlyToPlayer)
                {
                    if (a != null) a.SetSelected(false);
                    _selectedAgents.RemoveAt(i);
                    changed = true;
                }
            }
            if (changed) OnSelectionChanged?.Invoke();
        }

        private void SpawnOrderMarker(Vector3 pos, Color color, float duration)
        {
            GameObject go = new GameObject("OrderMarker");
            go.transform.SetParent(transform, false);

            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = 24;
            lr.startWidth = 0.14f;
            lr.endWidth = 0.14f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.sharedMaterial = _markerMat;

            go.transform.position = pos + Vector3.up * 0.25f;
            UpdateRingVerts(lr, 1.8f);

            _markers.Add(new OrderMarker
            {
                Ring = lr,
                Remaining = duration,
                Total = duration,
                Center = pos,
                Color = color
            });
        }

        private void UpdateOrderMarkers()
        {
            for (int i = _markers.Count - 1; i >= 0; i--)
            {
                OrderMarker m = _markers[i];
                m.Remaining -= Time.deltaTime;
                if (m.Remaining <= 0f || m.Ring == null)
                {
                    if (m.Ring != null) Destroy(m.Ring.gameObject);
                    _markers.RemoveAt(i);
                    continue;
                }

                float t = 1f - (m.Remaining / m.Total);
                float radius = Mathf.Lerp(2.4f, 0.55f, t);
                UpdateRingVerts(m.Ring, radius);
                Color c = new Color(m.Color.r, m.Color.g, m.Color.b, 1f - t);
                m.Ring.startColor = c;
                m.Ring.endColor = c;
                _markers[i] = m;
            }
        }

        private static void UpdateRingVerts(LineRenderer lr, float radius)
        {
            const int segs = 24;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
        }
    }
}

