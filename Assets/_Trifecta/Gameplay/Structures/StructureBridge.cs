using System;
using UnityEngine;
using UnityEngine.AI;
using Trifecta.Core.Data;
using Trifecta.Core.Simulation;

namespace Trifecta.Gameplay
{
    public sealed class StructureBridge : MonoBehaviour
    {
        public StructureRecord Record = new StructureRecord();
        public DestructibleSegment Segment { get; private set; }

        [Header("Damage State Visuals")]
        public GameObject intactVisual;
        public GameObject damagedVisual;
        public GameObject rubbleVisual;

        [Header("Fallback Tint Colors (When State Visuals Aren't Assigned)")]
        public bool useFallbackTint = true;
        public Color intactColor = new Color(0.72f, 0.76f, 0.8f, 1f);
        public Color damagedColor = new Color(0.88f, 0.62f, 0.25f, 1f);
        public Color criticalColor = new Color(0.85f, 0.28f, 0.22f, 1f);
        public Color rubbleColor = new Color(0.28f, 0.26f, 0.25f, 1f);
        public Color derelictColor = new Color(0.48f, 0.45f, 0.38f, 1f);

        private Renderer _cachedRenderer;
        private Collider _cachedCollider;
        private NavMeshObstacle _cachedObstacle;
        private MaterialPropertyBlock _propBlock;
        private Vector3 _baseScale;
        private bool _baseScaleCaptured;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public event Action<StructureBridge, DamageState> OnDamageStateChanged;

        private void Awake()
        {
            CacheComponents();
        }

        private void CacheComponents()
        {
            if (_cachedRenderer == null) _cachedRenderer = GetComponent<Renderer>();
            if (_cachedCollider == null) _cachedCollider = GetComponent<Collider>();
            if (_cachedObstacle == null) _cachedObstacle = GetComponent<NavMeshObstacle>();
            if (_propBlock == null) _propBlock = new MaterialPropertyBlock();
            if (!_baseScaleCaptured)
            {
                _baseScale = transform.localScale;
                _baseScaleCaptured = true;
            }
        }

        public void Initialize(StructureRecord record, float armorThreshold = 25f, int salvageAmount = 15)
        {
            CacheComponents();
            Record = record;

            float maxHp = Mathf.Max(1f, record.MaxHp);
            float currentHp = Mathf.Clamp(record.CurrentHp > 0f ? record.CurrentHp : maxHp, 0f, maxHp);

            Segment = new DestructibleSegment(
                record.StructureId,
                record.Category,
                maxHp,
                armorThreshold,
                record.IsCover,
                record.IsTunnelSeal,
                ResourceType.ScrapMetal,
                salvageAmount
            );

            if (currentHp < maxHp)
            {
                float missing = maxHp - currentHp;
                // Sync restored HP without triggering salvage drops during snapshot load.
                Segment.ApplyDamage(missing + armorThreshold, DamageKind.Ballistic);
                float drift = currentHp - Segment.CurrentHp;
                if (drift > 0f)
                    Segment.Repair(drift);
            }

            Record.MaxHp = Segment.MaxHp;
            Record.CurrentHp = Segment.CurrentHp;
            Record.DamageState = Segment.State;
            RefreshVisuals();
        }

        public DamageResult ApplyDamage(float amount, DamageKind kind, float demolitionBonus = 1f)
        {
            if (Segment == null)
                Initialize(Record);

            DamageResult result = Segment.ApplyDamage(amount, kind, demolitionBonus);
            Record.CurrentHp = Segment.CurrentHp;
            Record.DamageState = Segment.State;
            RefreshVisuals();

            if (result.SalvageDrops != null && result.SalvageDrops.Count > 0 && SettlementEconomyManager.Instance != null)
            {
                SettlementEconomyManager.Instance.AwardSalvage(result.SalvageDrops, name);
            }

            if (result.StateChanged)
                OnDamageStateChanged?.Invoke(this, result.NewState);

            return result;
        }

        public RepairResult Repair(float amount)
        {
            if (Segment == null)
                Initialize(Record);

            RepairResult result = Segment.Repair(amount);
            Record.CurrentHp = Segment.CurrentHp;
            Record.DamageState = Segment.State;
            RefreshVisuals();

            if (result.StateChanged)
                OnDamageStateChanged?.Invoke(this, result.NewState);

            return result;
        }

        public void RefreshVisuals()
        {
            CacheComponents();
            DamageState state = Segment != null ? Segment.State : Record.DamageState;
            bool isRubble = state == DamageState.Breached || state == DamageState.Rubble;
            bool isDamaged = !isRubble && (state == DamageState.Damaged || state == DamageState.Critical);

            if (intactVisual != null) intactVisual.SetActive(!isDamaged && !isRubble);
            if (damagedVisual != null) damagedVisual.SetActive(isDamaged);
            if (rubbleVisual != null) rubbleVisual.SetActive(isRubble);

            // Tunnel seals open physically when breached so units can pass through.
            if (_cachedCollider != null && Record.IsTunnelSeal)
                _cachedCollider.enabled = !isRubble;
            if (_cachedObstacle != null)
                _cachedObstacle.enabled = !isRubble;

            bool hasExplicitVisuals = intactVisual != null || damagedVisual != null || rubbleVisual != null;
            if (!hasExplicitVisuals && useFallbackTint && _cachedRenderer != null)
            {
                Color c = intactColor;
                if (Record.IsDerelict && !isRubble)
                    c = derelictColor;
                else if (isRubble)
                    c = rubbleColor;
                else if (state == DamageState.Critical)
                    c = criticalColor;
                else if (state == DamageState.Damaged)
                    c = damagedColor;

                _cachedRenderer.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(BaseColorId, c);
                _propBlock.SetColor(ColorId, c);
                _cachedRenderer.SetPropertyBlock(_propBlock);

                if (_baseScaleCaptured)
                {
                    float yScale = isRubble ? _baseScale.y * 0.28f : _baseScale.y;
                    transform.localScale = new Vector3(_baseScale.x, yScale, _baseScale.z);
                }
            }
        }
    }
}