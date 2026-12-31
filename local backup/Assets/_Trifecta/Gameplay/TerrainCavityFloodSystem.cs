using System.Collections.Generic;
using UnityEngine;
using Trifecta.World;

namespace Trifecta.Gameplay
{
    /// <summary>
    /// Dynamic terrain crater deformation & water cavity filling after explosive conflicts.
    /// Carves real craters into TerrainData heightmaps and fills deep cavities with
    /// groundwater seepage (matching Trifecta lore: terrain deformation & redirecting water).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TerrainCavityFloodSystem : MonoBehaviour
    {
        public static TerrainCavityFloodSystem Instance { get; private set; }

        public SectorHeightmapFoundation worldFoundation;
        public float groundwaterTableOffset = 1.6f; // Water fills cavities below (initial crater rim - offset)
        private Material _cavityWaterMat;
        private readonly List<GameObject> _floodPools = new List<GameObject>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            if (worldFoundation == null)
                worldFoundation = FindFirstObjectByType<SectorHeightmapFoundation>();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            if (_cavityWaterMat != null)
                Destroy(_cavityWaterMat);
        }

        public void CarveCraterAndFlood(Vector3 worldPos, float radiusMeters = 7.5f, float depthMeters = 3.2f)
        {
            if (worldFoundation == null)
                worldFoundation = FindFirstObjectByType<SectorHeightmapFoundation>();
            if (worldFoundation == null || worldFoundation.targetTerrain == null)
                return;

            Terrain terrain = worldFoundation.targetTerrain;
            TerrainData data = terrain.terrainData;
            Vector3 tPos = terrain.transform.position;
            Vector3 tSize = data.size;
            int res = data.heightmapResolution;

            float normX = (worldPos.x - tPos.x) / tSize.x;
            float normZ = (worldPos.z - tPos.z) / tSize.z;
            if (normX < 0f || normX > 1f || normZ < 0f || normZ > 1f) return;

            int centerX = Mathf.RoundToInt(normX * (res - 1));
            int centerZ = Mathf.RoundToInt(normZ * (res - 1));
            int radSamples = Mathf.Max(2, Mathf.CeilToInt((radiusMeters / tSize.x) * res));

            int startX = Mathf.Clamp(centerX - radSamples, 0, res - 1);
            int startZ = Mathf.Clamp(centerZ - radSamples, 0, res - 1);
            int width = Mathf.Clamp(radSamples * 2 + 1, 1, res - startX);
            int height = Mathf.Clamp(radSamples * 2 + 1, 1, res - startZ);

            float[,] patch = data.GetHeights(startX, startZ, width, height);
            float normDepth = depthMeters / tSize.y;
            float rimH = data.GetInterpolatedHeight(normX, normZ);
            float minWorldY = float.MaxValue;

            for (int z = 0; z < height; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    float dx = (startX + x) - centerX;
                    float dz = (startZ + z) - centerZ;
                    float dist = Mathf.Sqrt(dx * dx + dz * dz) / radSamples;
                    if (dist > 1f) continue;

                    // Bowl depression + slight raised ejecta lip on rim
                    float factor = dist < 0.78f
                        ? (1f - (dist / 0.78f) * (dist / 0.78f))
                        : -0.15f * Mathf.Sin(((dist - 0.78f) / 0.22f) * Mathf.PI);

                    float newH = Mathf.Clamp01(patch[z, x] - factor * normDepth);
                    patch[z, x] = newH;
                    float worldY = tPos.y + newH * tSize.y;
                    if (worldY < minWorldY) minWorldY = worldY;
                }
            }

            data.SetHeights(startX, startZ, patch);
            data.SyncHeightmap();
            terrain.Flush();

            // Sync flowing physics water sim with the newly carved crater/trench & splash outward!
            if (DynamicWaterSimSystem.Instance != null)
            {
                DynamicWaterSimSystem.Instance.SyncTerrainPatch(worldPos, radiusMeters + 4f);
                float fillLevel = worldFoundation.waterLevel;
                if (depthMeters >= 1.5f)
                {
                    float targetFill = Mathf.Max(fillLevel, rimH + tPos.y - groundwaterTableOffset);
                    float seepage = Mathf.Max(0f, targetFill - minWorldY);
                    if (seepage > 0.25f)
                        DynamicWaterSimSystem.Instance.AddWaterVolume(worldPos, radiusMeters * 0.65f, Mathf.Min(seepage * 0.55f, 2.2f));
                }
                DynamicWaterSimSystem.Instance.ApplySplashImpulse(worldPos, radiusMeters * 1.4f, Mathf.Clamp(depthMeters * 3.2f, 4f, 16f), 14);
            }
            else if (depthMeters >= 1.5f)
            {
                float fillLevel = Mathf.Max(worldFoundation.waterLevel, rimH + tPos.y - groundwaterTableOffset);
                if (fillLevel > minWorldY + 0.15f)
                    SpawnFloodPool(new Vector3(worldPos.x, fillLevel, worldPos.z), radiusMeters * 0.78f);
            }
        }

        /// <summary>
        /// Carves a mining pit or connected trench segment into the live TerrainData heightmap,
        /// optionally piling spoil berms along the trench rims and letting flowing water rush in.
        /// </summary>
        public float CarveTrenchOrPit(Vector3 worldPos, float radiusMeters = 2.6f, float depthMeters = 1.6f, bool raiseRimBerm = true)
        {
            if (worldFoundation == null)
                worldFoundation = FindFirstObjectByType<SectorHeightmapFoundation>();
            if (worldFoundation == null || worldFoundation.targetTerrain == null)
                return 0f;

            Terrain terrain = worldFoundation.targetTerrain;
            TerrainData data = terrain.terrainData;
            Vector3 tPos = terrain.transform.position;
            Vector3 tSize = data.size;
            int res = data.heightmapResolution;

            float normX = (worldPos.x - tPos.x) / tSize.x;
            float normZ = (worldPos.z - tPos.z) / tSize.z;
            if (normX < 0f || normX > 1f || normZ < 0f || normZ > 1f) return 0f;

            int centerX = Mathf.RoundToInt(normX * (res - 1));
            int centerZ = Mathf.RoundToInt(normZ * (res - 1));
            int radSamples = Mathf.Max(2, Mathf.CeilToInt((radiusMeters / tSize.x) * res));

            int startX = Mathf.Clamp(centerX - radSamples, 0, res - 1);
            int startZ = Mathf.Clamp(centerZ - radSamples, 0, res - 1);
            int width = Mathf.Clamp(radSamples * 2 + 1, 1, res - startX);
            int height = Mathf.Clamp(radSamples * 2 + 1, 1, res - startZ);

            float[,] patch = data.GetHeights(startX, startZ, width, height);
            float normDepth = depthMeters / tSize.y;
            float removedTotal = 0f;

            for (int z = 0; z < height; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    float dx = (startX + x) - centerX;
                    float dz = (startZ + z) - centerZ;
                    float dist = Mathf.Sqrt(dx * dx + dz * dz) / radSamples;
                    if (dist > 1f) continue;

                    float delta = 0f;
                    if (dist < 0.7f)
                        delta = (1f - (dist / 0.7f) * (dist / 0.7f)) * normDepth;
                    else if (raiseRimBerm)
                        delta = -0.22f * Mathf.Sin(((dist - 0.7f) / 0.3f) * Mathf.PI) * normDepth;

                    float next = Mathf.Clamp01(patch[z, x] - delta);
                    removedTotal += Mathf.Max(0f, patch[z, x] - next);
                    patch[z, x] = next;
                }
            }

            data.SetHeights(startX, startZ, patch);
            data.SyncHeightmap();
            terrain.Flush();

            if (DynamicWaterSimSystem.Instance != null)
            {
                DynamicWaterSimSystem.Instance.SyncTerrainPatch(worldPos, radiusMeters + 4f);
                DynamicWaterSimSystem.Instance.ApplySplashImpulse(worldPos, radiusMeters * 1.2f, 4.5f, 5);
            }

            return removedTotal * tSize.y;
        }

        private void SpawnFloodPool(Vector3 waterCenter, float radius)
        {
            if (_cavityWaterMat == null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Lit");
                if (s == null) s = Shader.Find("Standard");
                _cavityWaterMat = new Material(s);
                Color c = new Color(0.14f, 0.34f, 0.42f, 0.80f);
                _cavityWaterMat.color = c;
                if (_cavityWaterMat.HasProperty("_BaseColor")) _cavityWaterMat.SetColor("_BaseColor", c);
                if (_cavityWaterMat.HasProperty("_Smoothness")) _cavityWaterMat.SetFloat("_Smoothness", 0.78f);
                if (_cavityWaterMat.HasProperty("_Surface")) _cavityWaterMat.SetFloat("_Surface", 1f);
                if (_cavityWaterMat.HasProperty("_SrcBlend")) _cavityWaterMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (_cavityWaterMat.HasProperty("_DstBlend")) _cavityWaterMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (_cavityWaterMat.HasProperty("_ZWrite")) _cavityWaterMat.SetFloat("_ZWrite", 0f);
                _cavityWaterMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                _cavityWaterMat.renderQueue = 3000;
            }

            GameObject pool = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pool.name = "FloodedCavity_" + _floodPools.Count;
            pool.transform.SetParent(transform, true);
            pool.transform.position = waterCenter;
            pool.transform.localScale = new Vector3(radius * 2f, 0.08f, radius * 2f);

            Collider col = pool.GetComponent<Collider>();
            if (col != null) Destroy(col);
            Renderer r = pool.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = _cavityWaterMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            _floodPools.Add(pool);
        }
    }
}

