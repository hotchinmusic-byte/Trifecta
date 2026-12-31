using System.Collections.Generic;
using UnityEngine;
using Trifecta.Core.Data;
using Trifecta.Core.Simulation;

namespace Trifecta.Gameplay
{
    /// <summary>
    /// Lightweight combat tracer & hitscan/demolition loop shared by player possession
    /// and NPC auto-defend fire. Connects directly to StructureBridge (DestructibleSegment)
    /// and NpcSquadAgent so armor thresholds, cover breach, and salvage drops work live.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CombatProjectileSystem : MonoBehaviour
    {
        public static CombatProjectileSystem Instance { get; private set; }

        [Header("Player Weapon Defaults")]
        public float baseDamage = 55f;
        public float range = 160f;
        public DamageKind activeDamageKind = DamageKind.Ballistic;

        private struct ActiveTracer
        {
            public LineRenderer Line;
            public float Remaining;
            public float Total;
            public Color StartColor;
        }

        private readonly List<ActiveTracer> _tracers = new List<ActiveTracer>();
        private Material _tracerMaterial;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            Shader s = Shader.Find("Sprites/Default");
            if (s != null)
                _tracerMaterial = new Material(s);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            if (_tracerMaterial != null)
                Destroy(_tracerMaterial);
        }

        private void Update()
        {
            for (int i = _tracers.Count - 1; i >= 0; i--)
            {
                ActiveTracer t = _tracers[i];
                t.Remaining -= Time.deltaTime;
                if (t.Remaining <= 0f || t.Line == null)
                {
                    if (t.Line != null)
                        Destroy(t.Line.gameObject);
                    _tracers.RemoveAt(i);
                    continue;
                }

                float alpha = Mathf.Clamp01(t.Remaining / t.Total);
                Color c = new Color(t.StartColor.r, t.StartColor.g, t.StartColor.b, alpha);
                t.Line.startColor = c;
                t.Line.endColor = c;
                _tracers[i] = t;
            }
        }

        public DamageKind CycleDamageKind()
        {
            DamageKind[] all = (DamageKind[])System.Enum.GetValues(typeof(DamageKind));
            int idx = System.Array.IndexOf(all, activeDamageKind);
            idx = (idx + 1) % all.Length;
            activeDamageKind = all[idx];
            return activeDamageKind;
        }

        public bool FirePlayerShot(Camera cam, Transform shooter, out string feedback)
        {
            feedback = string.Empty;
            if (cam == null) return false;

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            Vector3 origin = shooter != null
                ? shooter.position + Vector3.up * 1.4f + shooter.forward * 0.6f
                : cam.transform.position + cam.transform.forward * 0.8f;

            Vector3 endPoint = ray.GetPoint(range);
            Color beamColor = GetDamageKindColor(activeDamageKind);

            if (Physics.Raycast(ray, out RaycastHit hit, range))
            {
                endPoint = hit.point;

                // Gunfire always displaces water & triggers splash spray if hitting near water
                if (DynamicWaterSimSystem.Instance != null)
                {
                    bool explosive = activeDamageKind == DamageKind.Explosive
                        || activeDamageKind == DamageKind.MiningDemolition
                        || activeDamageKind == DamageKind.BunkerBuster;
                    DynamicWaterSimSystem.Instance.ApplySplashImpulse(
                        hit.point,
                        explosive ? 22f : 12f,
                        explosive ? 13f : 4.5f,
                        explosive ? 18 : 6);
                }

                if (TerrainCavityFloodSystem.Instance != null)
                {
                    bool isHeavy = activeDamageKind == DamageKind.Explosive
                        || activeDamageKind == DamageKind.MiningDemolition
                        || activeDamageKind == DamageKind.BunkerBuster;
                    float rad = activeDamageKind == DamageKind.BunkerBuster ? 10.5f : (isHeavy ? 7.0f : 2.2f);
                    float depth = activeDamageKind == DamageKind.BunkerBuster ? 4.8f : (isHeavy ? 3.0f : 0.45f);
                    TerrainCavityFloodSystem.Instance.CarveCraterAndFlood(hit.point, rad, depth);
                }

                NpcSquadAgent npc = hit.collider.GetComponentInParent<NpcSquadAgent>();
                if (npc != null && !npc.isFriendlyToPlayer)
                {
                    npc.TakeDamage(baseDamage * 0.6f, shooter);
                    feedback = $"Hit {npc.unitName} ({npc.currentHp:0}/{npc.maxHp:0} HP)";
                    SpawnTracer(origin, endPoint, beamColor, 0.16f);
                    return true;
                }

                StructureBridge bridge = hit.collider.GetComponentInParent<StructureBridge>();
                if (bridge != null)
                {
                    DamageResult result = bridge.ApplyDamage(baseDamage, activeDamageKind);
                    feedback = $"{bridge.name}: -{result.AppliedDamage:0} [{activeDamageKind}] → {result.NewState} ({bridge.Record.CurrentHp:0}/{bridge.Record.MaxHp:0})";
                    SpawnTracer(origin, endPoint, beamColor, 0.18f);
                    return true;
                }
            }

            SpawnTracer(origin, endPoint, beamColor, 0.12f);
            return false;
        }

        public void SpawnTracer(Vector3 start, Vector3 end, Color color, float duration)
        {
            GameObject go = new GameObject("CombatTracer");
            go.transform.SetParent(transform, false);

            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
            lr.startWidth = 0.08f;
            lr.endWidth = 0.04f;
            lr.startColor = color;
            lr.endColor = color;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (_tracerMaterial != null)
                lr.material = _tracerMaterial;

            _tracers.Add(new ActiveTracer
            {
                Line = lr,
                Remaining = duration,
                Total = Mathf.Max(0.01f, duration),
                StartColor = color
            });
        }

        public static Color GetDamageKindColor(DamageKind kind)
        {
            switch (kind)
            {
                case DamageKind.Energy: return new Color(0.3f, 0.9f, 1f, 0.95f);
                case DamageKind.Explosive: return new Color(1f, 0.55f, 0.2f, 0.95f);
                case DamageKind.MiningDemolition: return new Color(1f, 0.88f, 0.25f, 0.95f);
                case DamageKind.BunkerBuster: return new Color(1f, 0.28f, 0.28f, 0.95f);
                case DamageKind.Ballistic:
                default: return new Color(1f, 0.95f, 0.72f, 0.95f);
            }
        }
    }
}

