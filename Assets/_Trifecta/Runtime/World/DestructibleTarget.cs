using Trifecta.Core.Data;
using Trifecta.Core.Simulation;
using UnityEngine;

namespace Trifecta.Runtime.World
{
    /// <summary>
    /// Unity wrapper around Trifecta.Core.Simulation.DestructibleSegment.
    /// Drives cover walls, building segments, resource nodes, and bunker tunnel seals.
    /// </summary>
    public class DestructibleTarget : MonoBehaviour
    {
        [Header("Segment Spec")]
        public string DisplayLabel = "Cover Barrier";
        public StructureCategory Category = StructureCategory.CoverBarrier;
        public float MaxHp = 120f;
        public float ArmorThreshold = 4f;
        public bool IsCover = true;
        public bool IsTunnelSeal;
        public ResourceType PrimarySalvageType = ResourceType.ScrapMetal;
        public int BaseSalvageOnDestroy = 15;
        public int RubbleChunkCount = 6;

        [Header("Optional Damage Visuals")]
        public Color IntactColor = new Color(0.52f, 0.54f, 0.56f);
        public Color DamagedColor = new Color(0.68f, 0.48f, 0.25f);
        public Color CriticalColor = new Color(0.75f, 0.24f, 0.16f);

        public DestructibleSegment Segment { get; private set; }

        private Renderer _renderer;
        private Collider _collider;
        private Material _runtimeMaterial;

        private void Awake()
        {
            Segment = new DestructibleSegment(
                gameObject.name,
                Category,
                MaxHp,
                ArmorThreshold,
                IsCover,
                IsTunnelSeal,
                PrimarySalvageType,
                BaseSalvageOnDestroy);

            _renderer = GetComponent<Renderer>();
            _collider = GetComponent<Collider>();

            if (_renderer != null)
            {
                _runtimeMaterial = _renderer.material;
                if (_runtimeMaterial.HasProperty("_BaseColor"))
                {
                    IntactColor = _runtimeMaterial.GetColor("_BaseColor");
                }
            }
        }

        public DamageResult ApplyHit(float rawDamage, DamageKind kind, Vector3 hitPoint, Vector3 hitDirection, float demolitionBonus = 1f)
        {
            if (Segment == null)
            {
                Awake();
            }

            DamageResult result = Segment.ApplyDamage(rawDamage, kind, demolitionBonus);

            if (result.StateChanged)
            {
                UpdateVisualColor(result.NewState);
            }

            if (result.WasBreachedOrDestroyed)
            {
                HandleBreachOrDestroy(hitPoint, hitDirection, result);
            }

            return result;
        }

        private void UpdateVisualColor(DamageState state)
        {
            if (_runtimeMaterial == null) return;
            Color target = state == DamageState.Critical
                ? CriticalColor
                : (state == DamageState.Damaged ? DamagedColor : IntactColor);

            if (_runtimeMaterial.HasProperty("_BaseColor")) _runtimeMaterial.SetColor("_BaseColor", target);
            if (_runtimeMaterial.HasProperty("_Color")) _runtimeMaterial.SetColor("_Color", target);
        }

        private void HandleBreachOrDestroy(Vector3 hitPoint, Vector3 hitDirection, DamageResult result)
        {
            // Spawn salvage pickups tied directly to TRIFECTA's economy.
            for (int i = 0; i < result.SalvageDrops.Count; i++)
            {
                SalvageDrop drop = result.SalvageDrops[i];
                Vector3 dropPos = transform.position + new Vector3(Random.Range(-1f, 1f), 0.2f, Random.Range(-1f, 1f));
                SalvagePickup.Spawn(dropPos, drop.Resource, drop.Amount);
            }

            // Spawn flying rubble chunks using Unity 6 Rigidbody.linearVelocity.
            int chunks = Mathf.Clamp(RubbleChunkCount, 2, 12);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Vector3 boundsSize = _collider != null ? _collider.bounds.size : transform.localScale;
            for (int i = 0; i < chunks; i++)
            {
                GameObject chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chunk.name = "RubbleChunk";
                float scale = Random.Range(0.28f, 0.72f);
                chunk.transform.localScale = new Vector3(scale, scale * Random.Range(0.6f, 1.3f), scale);
                chunk.transform.position = transform.position + new Vector3(
                    Random.Range(-boundsSize.x * 0.35f, boundsSize.x * 0.35f),
                    Random.Range(0.2f, boundsSize.y * 0.45f),
                    Random.Range(-boundsSize.z * 0.35f, boundsSize.z * 0.35f));

                Renderer r = chunk.GetComponent<Renderer>();
                if (r != null)
                {
                    Material m = new Material(shader);
                    Color c = Color.Lerp(DamagedColor, new Color(0.28f, 0.27f, 0.26f), Random.value);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", c);
                    r.material = m;
                }

                Rigidbody rb = chunk.AddComponent<Rigidbody>();
                rb.mass = 2.5f;
                Vector3 burst = (chunk.transform.position - hitPoint).normalized + hitDirection.normalized * 0.5f + Vector3.up * 0.65f;
                rb.linearVelocity = burst.normalized * Random.Range(5f, 12f);
                rb.angularVelocity = Random.insideUnitSphere * 6f;
                Destroy(chunk, 8f);
            }

            if (IsTunnelSeal)
            {
                // Disable seal so the player can walk/boost directly into the bunker tunnel!
                if (_collider != null) _collider.enabled = false;
                if (_renderer != null) _renderer.enabled = false;
                gameObject.SetActive(false);
            }
            else
            {
                // Turn tall cover into low impassable-free rubble strip so loss of cover is visually obvious.
                if (_collider != null) _collider.enabled = false;
                Vector3 s = transform.localScale;
                transform.localScale = new Vector3(s.x * 1.05f, 0.22f, s.z * 1.05f);
                Vector3 p = transform.position;
                p.y -= (s.y * 0.5f - 0.11f);
                transform.position = p;
                UpdateVisualColor(DamageState.Rubble);
            }
        }
    }
}
