using UnityEngine;
using Trifecta.Core.Data;

namespace Trifecta.Gameplay
{
    /// <summary>
    /// Displays a green/red translucent build footprint ghost while in RTS build mode.
    /// Automatically creates a safe URP/Standard transparent material at runtime so no
    /// manual asset wiring is required.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BuildGhostPreview : MonoBehaviour
    {
        public Color validColor = new Color(0.2f, 0.92f, 0.45f, 0.38f);
        public Color invalidColor = new Color(0.95f, 0.25f, 0.22f, 0.42f);

        private GameObject _ghostObj;
        private Renderer _ghostRenderer;
        private Material _ghostMaterial;
        private LineRenderer _outlineRenderer;

        public bool IsValid { get; private set; }
        public string StatusMessage { get; private set; } = string.Empty;
        public bool IsVisible => _ghostObj != null && _ghostObj.activeSelf;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            EnsureVisuals();
            Hide();
        }

        private void OnDestroy()
        {
            if (_ghostMaterial != null)
                Destroy(_ghostMaterial);
            if (_ghostObj != null)
                Destroy(_ghostObj);
        }

        private void EnsureVisuals()
        {
            if (_ghostObj != null) return;

            _ghostObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _ghostObj.name = "BuildGhostPreview_Mesh";
            _ghostObj.transform.SetParent(transform, false);

            Collider col = _ghostObj.GetComponent<Collider>();
            if (col != null)
                Destroy(col);

            _ghostRenderer = _ghostObj.GetComponent<Renderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");
            if (shader == null)
                shader = Shader.Find("Standard");

            _ghostMaterial = new Material(shader);
            _ghostMaterial.renderQueue = 3000;
            // Configure alpha blending where supported by URP Unlit / Standard.
            if (_ghostMaterial.HasProperty("_Surface"))
                _ghostMaterial.SetFloat("_Surface", 1f);
            if (_ghostMaterial.HasProperty("_SrcBlend"))
                _ghostMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (_ghostMaterial.HasProperty("_DstBlend"))
                _ghostMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (_ghostMaterial.HasProperty("_ZWrite"))
                _ghostMaterial.SetFloat("_ZWrite", 0f);
            _ghostMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");

            _ghostRenderer.material = _ghostMaterial;
            _ghostRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ghostRenderer.receiveShadows = false;

            GameObject outlineObj = new GameObject("FootprintOutline");
            outlineObj.transform.SetParent(_ghostObj.transform, false);
            _outlineRenderer = outlineObj.AddComponent<LineRenderer>();
            _outlineRenderer.useWorldSpace = true;
            _outlineRenderer.loop = true;
            _outlineRenderer.positionCount = 4;
            _outlineRenderer.startWidth = 0.18f;
            _outlineRenderer.endWidth = 0.18f;
            _outlineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Shader lineShader = Shader.Find("Sprites/Default");
            if (lineShader != null)
                _outlineRenderer.material = new Material(lineShader);
        }

        public void UpdatePreview(
            StructurePlacementSpawner spawner,
            Vector3 desiredWorldPos,
            float rotationY,
            Vector3 halfExtents,
            StructureCategory category,
            TechTier tier)
        {
            EnsureVisuals();
            if (spawner == null)
            {
                Hide();
                return;
            }

            IsValid = spawner.CanPlaceStructure(
                desiredWorldPos,
                halfExtents,
                category,
                tier,
                out Vector3 groundedCenter,
                out string failureReason);

            StatusMessage = IsValid ? "Ready to place" : failureReason;

            _ghostObj.SetActive(true);
            _ghostObj.transform.position = groundedCenter;
            _ghostObj.transform.rotation = Quaternion.Euler(0f, rotationY, 0f);
            _ghostObj.transform.localScale = halfExtents * 2f;

            Color c = IsValid ? validColor : invalidColor;
            if (_ghostMaterial.HasProperty(BaseColorId))
                _ghostMaterial.SetColor(BaseColorId, c);
            if (_ghostMaterial.HasProperty(ColorId))
                _ghostMaterial.SetColor(ColorId, c);

            UpdateFootprintOutline(groundedCenter, halfExtents, rotationY, new Color(c.r, c.g, c.b, 0.95f));
        }

        private void UpdateFootprintOutline(Vector3 center, Vector3 halfExtents, float rotationY, Color lineColor)
        {
            if (_outlineRenderer == null) return;
            _outlineRenderer.startColor = lineColor;
            _outlineRenderer.endColor = lineColor;

            Quaternion rot = Quaternion.Euler(0f, rotationY, 0f);
            float baseY = center.y - halfExtents.y + 0.12f;

            Vector3 c0 = center + rot * new Vector3(-halfExtents.x, 0f, -halfExtents.z);
            Vector3 c1 = center + rot * new Vector3(halfExtents.x, 0f, -halfExtents.z);
            Vector3 c2 = center + rot * new Vector3(halfExtents.x, 0f, halfExtents.z);
            Vector3 c3 = center + rot * new Vector3(-halfExtents.x, 0f, halfExtents.z);

            c0.y = baseY;
            c1.y = baseY;
            c2.y = baseY;
            c3.y = baseY;

            _outlineRenderer.SetPosition(0, c0);
            _outlineRenderer.SetPosition(1, c1);
            _outlineRenderer.SetPosition(2, c2);
            _outlineRenderer.SetPosition(3, c3);
        }

        public void Hide()
        {
            if (_ghostObj != null)
                _ghostObj.SetActive(false);
            StatusMessage = string.Empty;
        }
    }
}

