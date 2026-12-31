using Trifecta.Core.Data;
using Trifecta.Runtime.Vehicles;
using Trifecta.Runtime.World;
using UnityEngine;

namespace Trifecta.Runtime.AI
{
    /// <summary>
    /// Simple hostile Legion drone / rival mech target that fires slow telegraphed plasma bolts
    /// so players can test taking cover behind destructible barriers until they crumble.
    /// </summary>
    public class HostileDummyUnit : MonoBehaviour
    {
        public string UnitLabel = "Legion Scout Drone";
        public float MaxHp = 180f;
        public float CurrentHp;
        public float DetectionRange = 75f;
        public float FireInterval = 2.4f;
        public float ProjectileSpeed = 30f;
        public float ProjectileDamage = 35f;
        public ResourceType DropType = ResourceType.FirstWaveTech;
        public int DropAmount = 12;

        private float _fireTimer;
        private Transform _playerRef;
        private Vector3 _startPos;
        private bool _destroyed;

        private void Start()
        {
            CurrentHp = MaxHp;
            _startPos = transform.position;
            _fireTimer = Random.Range(0.8f, FireInterval);

            GameObject player = GameObject.Find("PlayerScavenger");
            if (player != null) _playerRef = player.transform;
        }

        private void Update()
        {
            if (_destroyed) return;

            // Gentle hover/sway so enemy drones feel alive in the canyon lane.
            float hover = Mathf.Sin(Time.time * 1.8f + _startPos.x) * 0.35f;
            Vector3 p = transform.position;
            p.y = _startPos.y + hover;
            transform.position = p;

            if (_playerRef == null) return;

            // Check distance to player (or piloted mech).
            Transform target = _playerRef;
            MechRig mech = Object.FindFirstObjectByType<MechRig>();
            if (mech != null && mech.IsHotwired)
            {
                float dPlayer = Vector3.Distance(transform.position, _playerRef.position);
                float dMech = Vector3.Distance(transform.position, mech.transform.position);
                if (dMech < dPlayer && dMech <= DetectionRange && _playerRef.gameObject.activeInHierarchy == false)
                {
                    target = mech.transform;
                }
            }

            Vector3 toTarget = (target.position + Vector3.up * 1.5f) - transform.position;
            float dist = toTarget.magnitude;
            if (dist > DetectionRange) return;

            Vector3 flatLook = new Vector3(toTarget.x, 0f, toTarget.z);
            if (flatLook.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flatLook), Time.deltaTime * 3.5f);
            }

            _fireTimer -= Time.deltaTime;
            if (_fireTimer <= 0f)
            {
                _fireTimer = FireInterval;
                FireBolt(toTarget.normalized);
            }
        }

        public void ApplyHit(float damage, Vector3 hitDirection)
        {
            if (_destroyed) return;
            CurrentHp -= damage;

            if (CurrentHp <= 0f)
            {
                _destroyed = true;
                SalvagePickup.Spawn(transform.position, DropType, DropAmount);
                Destroy(gameObject);
            }
        }

        private void FireBolt(Vector3 dir)
        {
            GameObject bolt = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bolt.name = "LegionPlasmaBolt";
            bolt.transform.position = transform.position + dir * 1.8f;
            bolt.transform.localScale = Vector3.one * 0.45f;

            Collider col = bolt.GetComponent<Collider>();
            if (col != null) col.isTrigger = true;

            Renderer r = bolt.GetComponent<Renderer>();
            if (r != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Material mat = new Material(shader);
                Color c = new Color(1.0f, 0.25f, 0.12f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                if (mat.HasProperty("_EmissionColor"))
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", c * 2.5f);
                }
                r.material = mat;
            }

            HostileBolt proj = bolt.AddComponent<HostileBolt>();
            proj.Velocity = dir * ProjectileSpeed;
            proj.Damage = ProjectileDamage;
        }
    }

    public class HostileBolt : MonoBehaviour
    {
        public Vector3 Velocity;
        public float Damage;
        private float _life = 4.5f;

        private void Update()
        {
            float dt = Time.deltaTime;
            _life -= dt;
            if (_life <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 step = Velocity * dt;
            if (Physics.Raycast(transform.position, Velocity.normalized, out RaycastHit hit, step.magnitude + 0.2f))
            {
                DestructibleTarget destructible = hit.collider.GetComponentInParent<DestructibleTarget>();
                if (destructible != null)
                {
                    destructible.ApplyHit(Damage * 0.8f, DamageKind.Energy, hit.point, Velocity.normalized);
                    Destroy(gameObject);
                    return;
                }

                MechRig mech = hit.collider.GetComponentInParent<MechRig>();
                if (mech != null)
                {
                    mech.ApplyIncomingDamage(Damage);
                    Destroy(gameObject);
                    return;
                }

                if (hit.collider.gameObject.name != "LegionPlasmaBolt" && hit.collider.GetComponentInParent<HostileDummyUnit>() == null)
                {
                    Destroy(gameObject);
                    return;
                }
            }

            transform.position += step;
        }
    }
}
