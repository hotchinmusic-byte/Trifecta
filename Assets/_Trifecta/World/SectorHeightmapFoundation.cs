using UnityEngine;

namespace Trifecta.World
{
    [DisallowMultipleComponent]
    public sealed class SectorHeightmapFoundation : MonoBehaviour
    {
        [Header("Terrain & Datum")]
        public Terrain targetTerrain;
        public float waterLevel = 16f;
        public bool autoPaintOnAwakeIfUntextured = true;
        public bool autoSculptIfFlat = true;

        [Header("Sector Size & Sculpting")]
        public int terrainSizeXZ = 2000;
        public float terrainHeight = 140f;
        public int heightmapResolution = 513;
        public float noiseScale = 0.0028f;
        public int seed = 1337;

        [Header("Northwest Settler Apron")]
        public Vector2 apronNormalizedCenter = new Vector2(0.22f, 0.78f);
        public float apronRadiusMeters = 125f;
        public float apronBlendMeters = 85f;
        public float apronHeightMeters = 32f;

        [Header("Rival & Resource Landmarks")]
        public Vector2 rivalMesaNormalized = new Vector2(0.76f, 0.24f);
        public Vector2 riverBasinStart = new Vector2(0.05f, 0.12f);
        public Vector2 riverBasinEnd = new Vector2(0.95f, 0.68f);

        private Material _terrainMaterialInstance;

        private void Awake()
        {
            if (targetTerrain == null)
                targetTerrain = GetComponentInChildren<Terrain>();
            if (targetTerrain == null)
                targetTerrain = FindAnyObjectByType<Terrain>();

            bool needsSculpt = targetTerrain == null || targetTerrain.terrainData == null;
            if (!needsSculpt && autoSculptIfFlat)
            {
                needsSculpt = IsTerrainNearlyFlat(targetTerrain.terrainData);
            }

            if (needsSculpt)
            {
                BuildSectorFoundation();
            }
            else
            {
                EnsureValidTerrainRendering(targetTerrain);
                bool layersInvalid = targetTerrain.terrainData.terrainLayers == null
                    || targetTerrain.terrainData.terrainLayers.Length == 0
                    || targetTerrain.terrainData.terrainLayers.Length > 4
                    || targetTerrain.terrainData.terrainLayers[0] == null
                    || targetTerrain.terrainData.terrainLayers[0].diffuseTexture == null;

                if (autoPaintOnAwakeIfUntextured && layersInvalid)
                    ApplyProceduralTerrainPainting(targetTerrain.terrainData);
            }
        }

        private void OnDestroy()
        {
            if (_terrainMaterialInstance != null)
                Destroy(_terrainMaterialInstance);
        }

        [ContextMenu("Build Sector Foundation")]
        public void BuildSectorFoundation()
        {
            if (targetTerrain == null)
            {
                GameObject terrainObj = new GameObject("Sector01_Terrain");
                terrainObj.transform.SetParent(transform, false);
                targetTerrain = terrainObj.AddComponent<Terrain>();
                terrainObj.AddComponent<TerrainCollider>();
            }

            TerrainData data = targetTerrain.terrainData;
            if (data == null)
            {
                data = new TerrainData();
                targetTerrain.terrainData = data;
            }

            data.heightmapResolution = heightmapResolution;
            data.size = new Vector3(terrainSizeXZ, terrainHeight, terrainSizeXZ);

            float[,] heights = new float[heightmapResolution, heightmapResolution];
            float offsetX = (seed % 997) * 17.3f;
            float offsetZ = ((seed / 997) % 997) * 31.7f;

            float apronNormRadius = apronRadiusMeters / terrainSizeXZ;
            float apronNormBlend = Mathf.Max(0.001f, apronBlendMeters / terrainSizeXZ);
            float targetNormHeight = Mathf.Clamp01(apronHeightMeters / terrainHeight);
            float waterNorm = Mathf.Clamp01(waterLevel / terrainHeight);
            float mesaNormHeight = Mathf.Clamp01((apronHeightMeters + 22f) / terrainHeight);

            for (int z = 0; z < heightmapResolution; z++)
            {
                float nz = (float)z / (heightmapResolution - 1);
                for (int x = 0; x < heightmapResolution; x++)
                {
                    float nx = (float)x / (heightmapResolution - 1);
                    Vector2 uv = new Vector2(nx, nz);

                    // Broad rolling terrain + ridges + micro detail
                    float broad = Mathf.PerlinNoise(nx * terrainSizeXZ * noiseScale * 0.45f + offsetX, nz * terrainSizeXZ * noiseScale * 0.45f + offsetZ);
                    float mid = Mathf.PerlinNoise(nx * terrainSizeXZ * noiseScale + offsetX * 1.4f, nz * terrainSizeXZ * noiseScale + offsetZ * 1.4f);
                    float ridgeRaw = Mathf.PerlinNoise(nx * terrainSizeXZ * noiseScale * 1.7f + offsetX * 2.1f, nz * terrainSizeXZ * noiseScale * 1.7f + offsetZ * 2.1f);
                    float ridge = 1f - Mathf.Abs(ridgeRaw * 2f - 1f);
                    float detail = Mathf.PerlinNoise(nx * terrainSizeXZ * noiseScale * 4.8f + offsetX * 3.1f, nz * terrainSizeXZ * noiseScale * 4.8f + offsetZ * 3.1f);

                    float h = broad * 0.34f + mid * 0.24f + (ridge * ridge) * 0.22f + detail * 0.05f;
                    h = Mathf.Clamp01(h);

                    // Slight bowl raise around outer edges for natural canyon/ridge walls
                    float edgeDist = Mathf.Min(Mathf.Min(nx, 1f - nx), Mathf.Min(nz, 1f - nz));
                    if (edgeDist < 0.09f)
                    {
                        float rim = 1f - Smooth01(edgeDist / 0.09f);
                        h = Mathf.Clamp01(h + rim * 0.38f);
                    }

                    // Carving a gentle river/channel basin that winds across the sector
                    float riverDist = DistanceToRiverCurve(uv);
                    if (riverDist < 0.095f)
                    {
                        float t = Smooth01(riverDist / 0.095f);
                        float channelH = waterNorm * 0.58f;
                        h = Mathf.Lerp(channelH, h, t);
                    }

                    // Worms-style procedural crater bowls & tactical passes across the sector
                    float[] cx = { 0.34f, 0.58f, 0.44f, 0.68f, 0.19f };
                    float[] cz = { 0.62f, 0.66f, 0.38f, 0.46f, 0.36f };
                    float[] cr = { 0.045f, 0.055f, 0.048f, 0.038f, 0.052f };
                    for (int c = 0; c < cx.Length; c++)
                    {
                        float d = Vector2.Distance(uv, new Vector2(cx[c], cz[c]));
                        if (d < cr[c])
                        {
                            float ct = d / cr[c];
                            float bowl = (1f - ct * ct) * 0.095f;
                            float rim = ct > 0.72f ? Mathf.Sin(((ct - 0.72f) / 0.28f) * Mathf.PI) * 0.025f : 0f;
                            h = Mathf.Clamp01(h - bowl + rim);
                        }
                    }

                    // Crossroads Village plateau (WARNO-style flat tactical town center)
                    float townDist = Vector2.Distance(uv, new Vector2(0.49f, 0.51f));
                    if (townDist < 0.095f)
                    {
                        float tt = Smooth01((townDist - 0.05f) / 0.045f);
                        h = Mathf.Lerp(Mathf.Clamp01((apronHeightMeters - 4f) / terrainHeight), h, tt);
                    }

                    // Northwest Settler Apron (clean, buildable plateau)
                    float apronDist = Vector2.Distance(uv, apronNormalizedCenter);
                    if (apronDist < apronNormRadius + apronNormBlend)
                    {
                        float t = Smooth01((apronDist - apronNormRadius) / apronNormBlend);
                        h = Mathf.Lerp(targetNormHeight, h, t);
                    }

                    // Rival Mesa Plateau (SE sector landmark)
                    float mesaDist = Vector2.Distance(uv, rivalMesaNormalized);
                    if (mesaDist < 0.09f)
                    {
                        float t = Smooth01((mesaDist - 0.045f) / 0.045f);
                        h = Mathf.Lerp(mesaNormHeight, h, t);
                    }

                    heights[z, x] = Mathf.Clamp01(h);
                }
            }

            data.SetHeights(0, 0, heights);

            TerrainCollider collider = targetTerrain.GetComponent<TerrainCollider>();
            if (collider != null)
                collider.terrainData = data;

            // Apply rock-solid URP Terrain rendering settings before flushing
            EnsureValidTerrainRendering(targetTerrain);
            ApplyProceduralTerrainPainting(data);
            data.SyncHeightmap();
            targetTerrain.Flush();
        }

        public void EnsureValidTerrainRendering(Terrain terrain)
        {
            if (terrain == null) return;

            terrain.gameObject.SetActive(true);
            terrain.enabled = true;
            terrain.drawHeightmap = true;
            terrain.drawTreesAndFoliage = true;
            // Non-instanced rendering avoids invisible runtime terrain in URP Forward+ when layers are generated in memory.
            terrain.drawInstanced = false;
            terrain.heightmapPixelError = 5f;
            terrain.basemapDistance = 2200f;
            terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

            bool needsMat = terrain.materialTemplate == null
                || terrain.materialTemplate.shader == null
                || !terrain.materialTemplate.shader.isSupported
                || !terrain.materialTemplate.shader.name.Contains("Universal Render Pipeline/Terrain");

            if (needsMat)
            {
                Shader terrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
                if (terrainShader == null)
                    terrainShader = Shader.Find("Nature/Terrain/Standard");
                if (terrainShader == null)
                    terrainShader = Shader.Find("Standard");

                if (terrainShader != null)
                {
                    if (_terrainMaterialInstance == null || _terrainMaterialInstance.shader != terrainShader)
                    {
                        _terrainMaterialInstance = new Material(terrainShader);
                        _terrainMaterialInstance.name = "Trifecta_RuntimeTerrainLit";
                    }
                    terrain.materialTemplate = _terrainMaterialInstance;
                }
                else
                {
                    Debug.LogError("[Trifecta] Could not find a Terrain shader. Add 'Universal Render Pipeline/Terrain/Lit' to Always Included Shaders.");
                }
            }
        }

        public void ApplyProceduralTerrainPainting(TerrainData data)
        {
            if (data == null) return;

            // Keep strictly to 4 TerrainLayers so URP TerrainLit renders everything in a single pass.
            TerrainLayer[] layers = new TerrainLayer[4];
            // 0: Riverbed / Damp Silt
            layers[0] = CreateProceduralLayer("Silt", new Color(0.24f, 0.22f, 0.19f), new Color(0.32f, 0.29f, 0.24f), 26f, 0.14f, 11);
            // 1: Dry Frontier Dust / Apron Sandstone
            layers[1] = CreateProceduralLayer("ShaleDust", new Color(0.47f, 0.41f, 0.33f), new Color(0.56f, 0.48f, 0.38f), 24f, 0.05f, 23);
            // 2: Olive-Sage Scrubland (Midlands)
            layers[2] = CreateProceduralLayer("SageScrub", new Color(0.29f, 0.33f, 0.22f), new Color(0.39f, 0.42f, 0.27f), 22f, 0.04f, 37);
            // 3: Exposed Rock / Slate Cliffs & Peaks
            layers[3] = CreateProceduralLayer("CliffRock", new Color(0.36f, 0.33f, 0.31f), new Color(0.27f, 0.25f, 0.24f), 18f, 0.08f, 53);

            data.terrainLayers = layers;

            int alphaRes = 512;
            data.alphamapResolution = alphaRes;
            float[,,] alpha = new float[alphaRes, alphaRes, layers.Length];

            float apronNormRadius = apronRadiusMeters / terrainSizeXZ;
            float apronNormBlend = Mathf.Max(0.001f, apronBlendMeters / terrainSizeXZ);

            for (int z = 0; z < alphaRes; z++)
            {
                float nz = (float)z / (alphaRes - 1);
                for (int x = 0; x < alphaRes; x++)
                {
                    float nx = (float)x / (alphaRes - 1);
                    Vector2 uv = new Vector2(nx, nz);

                    float worldH = data.GetInterpolatedHeight(nx, nz);
                    float steep = data.GetSteepness(nx, nz);
                    float noise = Mathf.PerlinNoise(nx * 14f + 5.1f, nz * 14f + 9.7f);

                    float siltW = 0f;
                    float dustW = 0.28f;
                    float scrubW = 0f;
                    float rockW = 0f;

                    // Damp silt near and below water
                    if (worldH < waterLevel + 8f)
                        siltW = 1f - Smooth01((worldH - (waterLevel - 2f)) / 10f);

                    // Olive-sage scrub on gentle midlands
                    if (worldH > waterLevel + 4f && worldH < apronHeightMeters + 24f && steep < 22f)
                        scrubW = Mathf.Clamp01(noise * 1.25f - 0.12f) * (1f - Smooth01(steep / 24f));

                    // Cliff rock on steep slopes and high peaks
                    if (steep > 16f)
                        rockW = Mathf.Max(rockW, Smooth01((steep - 16f) / 18f));
                    if (worldH > apronHeightMeters + 25f)
                        rockW = Mathf.Max(rockW, Smooth01((worldH - (apronHeightMeters + 25f)) / 24f) * 0.9f);

                    // Clean compacted dusty-sandstone apron & Rival Mesa pads
                    float apronDist = Vector2.Distance(uv, apronNormalizedCenter);
                    if (apronDist < apronNormRadius + apronNormBlend * 0.45f)
                    {
                        float apronMask = 1f - Smooth01((apronDist - apronNormRadius * 0.78f) / (apronNormBlend * 0.6f));
                        dustW = Mathf.Max(dustW, apronMask * 1.6f);
                        scrubW *= (1f - apronMask * 0.85f);
                        rockW *= (1f - apronMask * 0.8f);
                    }

                    float mesaDist = Vector2.Distance(uv, rivalMesaNormalized);
                    if (mesaDist < 0.068f)
                    {
                        float mesaMask = 1f - Smooth01((mesaDist - 0.036f) / 0.032f);
                        rockW = Mathf.Max(rockW, mesaMask * 0.7f);
                        scrubW *= (1f - mesaMask * 0.85f);
                    }

                    float sum = siltW + dustW + scrubW + rockW;
                    if (sum <= 0.0001f) sum = 1f;

                    alpha[z, x, 0] = siltW / sum;
                    alpha[z, x, 1] = dustW / sum;
                    alpha[z, x, 2] = scrubW / sum;
                    alpha[z, x, 3] = rockW / sum;
                }
            }

            data.SetAlphamaps(0, 0, alpha);
            if (targetTerrain != null)
            {
                EnsureValidTerrainRendering(targetTerrain);
                targetTerrain.Flush();
            }
        }

        private static TerrainLayer CreateProceduralLayer(
            string name,
            Color colorA,
            Color colorB,
            float tileSize,
            float smoothness,
            int texSeed)
        {
            const int res = 128;
            Texture2D diffuse = new Texture2D(res, res, TextureFormat.RGBA32, true);
            diffuse.name = "Trifecta_Tex_" + name;
            diffuse.wrapMode = TextureWrapMode.Repeat;
            diffuse.filterMode = FilterMode.Bilinear;

            Color[] pixels = new Color[res * res];
            float ox = texSeed * 13.7f;
            float oz = texSeed * 29.3f;

            for (int y = 0; y < res; y++)
            {
                for (int x = 0; x < res; x++)
                {
                    // Seamless periodic blend approximation
                    float u = (float)x / res;
                    float v = (float)y / res;
                    float n1 = Mathf.PerlinNoise(Mathf.Cos(u * Mathf.PI * 2f) * 1.4f + ox, Mathf.Sin(v * Mathf.PI * 2f) * 1.4f + oz);
                    float n2 = Mathf.PerlinNoise(u * 12f + ox, v * 12f + oz) * 0.35f;
                    float grain = (((x * 73856093) ^ (y * 19349663) ^ (texSeed * 83492791)) & 0xFF) / 255f;
                    float t = Mathf.Clamp01(n1 * 0.65f + n2 * 0.25f + grain * 0.1f);
                    pixels[y * res + x] = Color.Lerp(colorA, colorB, t);
                }
            }

            diffuse.SetPixels(pixels);
            diffuse.Apply(true, false);

            TerrainLayer layer = new TerrainLayer();
            layer.name = "Trifecta_Layer_" + name;
            layer.diffuseTexture = diffuse;
            layer.tileSize = new Vector2(tileSize, tileSize);
            layer.smoothness = smoothness;
            layer.metallic = 0f;
            return layer;
        }

        private float DistanceToRiverCurve(Vector2 uv)
        {
            float best = 10f;
            const int samples = 18;
            for (int i = 0; i <= samples; i++)
            {
                float t = (float)i / samples;
                Vector2 p = Vector2.Lerp(riverBasinStart, riverBasinEnd, t);
                p.y += Mathf.Sin(t * Mathf.PI * 2.2f) * 0.08f;
                p.x += Mathf.Cos(t * Mathf.PI * 1.5f) * 0.04f;
                float d = Vector2.Distance(uv, p);
                if (d < best) best = d;
            }
            return best;
        }

        private static bool IsTerrainNearlyFlat(TerrainData data)
        {
            float min = float.MaxValue;
            float max = float.MinValue;
            for (int z = 0; z < 8; z++)
            {
                for (int x = 0; x < 8; x++)
                {
                    float h = data.GetInterpolatedHeight(x / 7f, z / 7f);
                    if (h < min) min = h;
                    if (h > max) max = h;
                }
            }
            return (max - min) < 0.5f;
        }

        private static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        public Vector3 GetWorldFromNormalized(Vector2 normUV)
        {
            if (targetTerrain == null)
                return new Vector3(normUV.x * terrainSizeXZ, apronHeightMeters, normUV.y * terrainSizeXZ);

            Vector3 origin = targetTerrain.transform.position;
            Vector3 size = targetTerrain.terrainData.size;
            Vector3 p = origin + new Vector3(normUV.x * size.x, 0f, normUV.y * size.z);
            p.y = SampleHeightAtWorld(p);
            return p;
        }

        public float SampleHeightAtWorld(Vector3 worldPos)
        {
            if (targetTerrain == null) return 0f;
            return targetTerrain.SampleHeight(worldPos) + targetTerrain.transform.position.y;
        }

        public bool IsUnderwater(Vector3 worldPos)
        {
            return worldPos.y < waterLevel;
        }
    }
}