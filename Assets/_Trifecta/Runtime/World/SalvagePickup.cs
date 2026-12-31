using Trifecta.Core.Data;
using Trifecta.Runtime.Player;
using UnityEngine;

namespace Trifecta.Runtime.World
{
    /// <summary>
    /// Physical salvage drop spawned when destructible cover, resource nodes,
    /// bunker seals, or hostile drones break apart.
    /// </summary>
    public class SalvagePickup : MonoBehaviour
    {
        public ResourceType ResourceType = ResourceType.ScrapMetal;
        public int Amount = 10;
        public float WeightPerUnit = 0.25f;

        private Vector3 _basePosition;
        private float _phase;
        private bool _collected;

        private void Start()
        {
            _basePosition = transform.position;
            _phase = Random.Range(0f, Mathf.PI * 2f);
        }

        private void Update()
        {
            transform.Rotate(0f, 70f * Time.deltaTime, 0f, Space.World);
            float bob = Mathf.Sin(Time.time * 2.4f + _phase) * 0.14f;
            Vector3 p = transform.position;
            p.y = _basePosition.y + bob;
            transform.position = p;
        }

        public bool TryCollect(TrifectaInventory inventory, bool ignoreCarryLimit)
        {
            if (_collected || inventory == null) return false;
            bool added = inventory.TryAddResource(ResourceType, Amount, WeightPerUnit, ignoreCarryLimit);
            if (added)
            {
                _collected = true;
                Destroy(gameObject);
            }
            return added;
        }

        public static void Spawn(Vector3 position, ResourceType type, int amount)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Salvage_" + type + "_" + amount;
            go.transform.position = position + Vector3.up * 0.7f;
            go.transform.localScale = Vector3.one * 0.55f;

            Collider col = go.GetComponent<Collider>();
            if (col != null) col.isTrigger = true;

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Material mat = new Material(shader);
                Color color = type == ResourceType.Alloy
                    ? new Color(0.28f, 0.85f, 1.0f)
                    : (type == ResourceType.FirstWaveTech
                        ? new Color(1.0f, 0.3f, 0.85f)
                        : new Color(1.0f, 0.75f, 0.18f));
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
                if (mat.HasProperty("_EmissionColor"))
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", color * 0.75f);
                }
                if (Application.isPlaying)
                {
                    rend.material = mat;
                }
                else
                {
                    rend.sharedMaterial = mat;
                }
            }

            SalvagePickup pickup = go.AddComponent<SalvagePickup>();
            pickup.ResourceType = type;
            pickup.Amount = amount;
        }
    }
}
