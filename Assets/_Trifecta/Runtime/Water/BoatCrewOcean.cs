using System;
using UnityEngine;

namespace Trifecta.Runtime.Water
{
    /// <summary>
    /// Boat Crew-style dynamic ocean system for Unity 6 (URP).
    /// Combines:
    /// 1) 6-layer multi-directional Gerstner ocean swells & wind chop (synced identically on CPU & GPU),
    /// 2) A real-time 2D shallow-water wave propagation grid following the vessel/camera so boat hulls
    ///    carve persistent Kelvin wakes and shell/torpedo splashes emit expanding physical waves,
    /// 3) A unified CPU sampling API (<see cref="SampleWater"/>) for multi-point hull buoyancy.
    /// </summary>
    [DisallowMultipleComponent]
    public class BoatCrewOcean : MonoBehaviour
    {
        public static BoatCrewOcean Instance { get; private set; }

        [Serializable]
        public struct GerstnerWave
        {
            [Tooltip("Wave travel direction in degrees (0 = +X, 90 = +Z).")]
            public float DirectionDegrees;
            [Tooltip("Distance between crests in meters.")]
            public float Wavelength;
            [Tooltip("Wave steepness (0..0.35). Keep sum across all waves <= 0.85 to avoid crest folding.")]
            [Range(0f, 0.35f)] public float Steepness;
            [Tooltip("Speed multiplier relative to physical deep-water dispersion.")]
            public float SpeedScale;
        }

        [Header("Ocean Surface & Tracking")]
        [Tooltip("Base water plane Y elevation in world space.")]
        public float WaterLevel = 0f;
        [Tooltip("Transform to center the ocean mesh & dynamic wake simulation around (e.g., player boat or camera).")]
        public Transform FollowTarget;
        [Tooltip("Generate a high-density skirted ocean mesh automatically if no MeshFilter mesh is assigned.")]
        public bool AutoBuildMesh = true;
        [Tooltip("Inner high-detail mesh radius around FollowTarget (meters).")]
        public float MeshSize = 360f;
        [Tooltip("Subdivisions per axis for the generated ocean mesh (96-160 is a good balance).")]
        [Range(32, 200)] public int MeshSubdivisions = 128;
        [Tooltip("Material using the Trifecta/BoatCrewWater URP shader.")]
        public Material WaterMaterial;

        [Header("Sea State (Weather & Swell)")]
        [Tooltip("0 = calm lagoon, 0.5 = Pacific patrol swell, 1.0 = rough storm seas.")]
        [Range(0f, 1.5f)] public float SeaState = 0.55f;
        [Tooltip("Global wind heading offset added to all wave directions (degrees).")]
        public float WindHeadingOffset = 0f;
        [Tooltip("Time multiplier for wave speed.")]
        public float TimeScale = 1f;

        [Tooltip("Up to 6 Gerstner wave components (long swells + cross-swell + short wind chop).")]
        public GerstnerWave[] Waves = new GerstnerWave[]
        {
            // Primary Pacific swell
            new GerstnerWave { DirectionDegrees = 22f,  Wavelength = 62f, Steepness = 0.19f, SpeedScale = 1.00f },
            // Secondary cross-swell (creates authentic rolling pitch/roll)
            new GerstnerWave { DirectionDegrees = 68f,  Wavelength = 37f, Steepness = 0.15f, SpeedScale = 1.05f },
            // Medium wind waves
            new GerstnerWave { DirectionDegrees = -14f, Wavelength = 21f, Steepness = 0.13f, SpeedScale = 1.12f },
            new GerstnerWave { DirectionDegrees = 112f, Wavelength = 14f, Steepness = 0.10f, SpeedScale = 1.15f },
            // Fine surface chop
            new GerstnerWave { DirectionDegrees = 40f,  Wavelength = 8.5f, Steepness = 0.08f, SpeedScale = 1.25f },
            new GerstnerWave { DirectionDegrees = -52f, Wavelength = 5.2f, Steepness = 0.06f, SpeedScale = 1.30f }
        };

        [Header("Dynamic Wake & Splash Wave Simulation")]
        [Tooltip("Resolution of the square 2D wave solver grid (128 gives crisp wakes with <0.3ms CPU cost).")]
        [Range(64, 256)] public int DynamicGridResolution = 128;
        [Tooltip("World-space width/length of the interactive wake/splash simulation box (meters).")]
        public float DynamicGridWorldSize = 180f;
        [Tooltip("Wave propagation speed in meters/sec for wakes and shell ripples.")]
        public float RipplePropagationSpeed = 9.5f;
        [Tooltip("Per-step wave energy retention (0.975-0.994 gives long trailing PT-boat wakes).")]
        [Range(0.92f, 0.996f)] public float RippleDamping = 0.986f;
        [Tooltip("How quickly wake & splash foam fades (seconds^-1).")]
        public float FoamDecayRate = 0.28f;
        [Tooltip("Vertical scale applied to dynamic wake & splash heights.")]
        public float DynamicHeightScale = 1.0f;
        [Tooltip("Maximum clamped wave height in the dynamic buffer (prevents extreme spikes).")]
        public float MaxDynamicWaveHeight = 3.5f;

        private const int MaxShaderWaves = 6;
        private const float Gravity = 9.81f;

        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;

        // Dynamic 2D shallow-water simulation buffers
        private int _res;
        private float[] _curr;
        private float[] _prev;
        private float[] _next;
        private float[] _foam;
        private float[] _foamTemp;
        private Color[] _uploadPixels;
        private Texture2D _dynamicTex;
        private Vector2 _gridOriginXZ; // World XZ of cell (0,0)
        private float _cellSize;

        // Cached shader wave vectors: (dirX, dirZ, steepnessScaled, wavelength)
        private readonly Vector4[] _shaderWavesA = new Vector4[MaxShaderWaves];
        // Cached shader wave params: (speedScale, 0, 0, 0)
        private readonly Vector4[] _shaderWavesB = new Vector4[MaxShaderWaves];
        private float _oceanTime;

        // Shader property IDs
        private static readonly int PropOceanTime = Shader.PropertyToID("_OceanTime");
        private static readonly int PropWaterLevel = Shader.PropertyToID("_WaterLevel");
        private static readonly int PropWaveCount = Shader.PropertyToID("_WaveCount");
        private static readonly int PropWavesA = Shader.PropertyToID("_GerstnerWavesA");
        private static readonly int PropWavesB = Shader.PropertyToID("_GerstnerWavesB");
        private static readonly int PropDynamicTex = Shader.PropertyToID("_DynamicWaveTex");
        private static readonly int PropDynamicRect = Shader.PropertyToID("_DynamicWaveRect");
        private static readonly int PropDynamicScale = Shader.PropertyToID("_DynamicHeightScale");

        private void Awake()
        {
            Instance = this;
            InitializeMeshAndRenderer();
            InitializeDynamicGrid();
            CacheWaveArrays();
            PushShaderGlobals();
        }

        private void OnEnable()
        {
            if (Instance == null) Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_dynamicTex != null)
            {
                Destroy(_dynamicTex);
                _dynamicTex = null;
            }
        }

        private void Update()
        {
            _oceanTime += Time.deltaTime * TimeScale;
            CacheWaveArrays();
            UpdateFollowPosition();
            PushShaderGlobals();
        }

        private void FixedUpdate()
        {
            RecenterDynamicGridIfNeeded();
            StepDynamicWaveEquation(Time.fixedDeltaTime);
            UploadDynamicTexture();
        }

        /// <summary>
        /// Samples combined ocean height (world Y), surface normal, and surface foam [0..1]
        /// at the given world position. Matches the GPU shader's Gerstner + dynamic wake displacement.
        /// </summary>
        public void SampleWater(Vector3 worldPos, out float waterHeight, out Vector3 waterNormal, out float foam)
        {
            // Two fixed-point iterations invert the horizontal Gerstner displacement so
            // querying at world (x, z) lands on the true displaced crest/trough.
            Vector2 queryXZ = new Vector2(worldPos.x, worldPos.z);
            EvaluateGerstner(queryXZ, out Vector3 disp0, out _, out _);
            Vector2 sampleXZ = queryXZ - new Vector2(disp0.x, disp0.z);
            EvaluateGerstner(sampleXZ, out Vector3 disp1, out _, out _);
            sampleXZ = queryXZ - new Vector2(disp1.x, disp1.z);
            EvaluateGerstner(sampleXZ, out Vector3 finalDisp, out Vector3 gerstnerNormal, out float crestFoam);

            SampleDynamicField(worldPos.x, worldPos.z, out float dynH, out float gradX, out float gradZ, out float dynFoam);

            waterHeight = WaterLevel + finalDisp.y + dynH * DynamicHeightScale;

            // Combine Gerstner normal with dynamic wake/ripple surface slope
            Vector3 combinedNormal = new Vector3(
                gerstnerNormal.x - gradX * DynamicHeightScale,
                gerstnerNormal.y,
                gerstnerNormal.z - gradZ * DynamicHeightScale
            );
            waterNormal = combinedNormal.sqrMagnitude > 1e-6f ? combinedNormal.normalized : Vector3.up;
            foam = Mathf.Clamp01(crestFoam + dynFoam);
        }

        /// <summary>
        /// Convenience helper returning only world-space water surface Y.
        /// </summary>
        public float GetWaterHeight(Vector3 worldPos)
        {
            SampleWater(worldPos, out float h, out _, out _);
            return h;
        }

        /// <summary>
        /// Injects an expanding circular wave & foam ring (e.g., artillery shell impact, depth charge,
        /// torpedo entry, or crashing aircraft—just like Boat Crew's dynamic shell splashes).
        /// </summary>
        /// <param name="worldPos">Impact position on the water surface.</param>
        /// <param name="radius">Radius of the initial water depression/ring in meters.</param>
        /// <param name="strength">Wave amplitude impulse (positive pushes down then rebounds upward into a plume/ring).</param>
        /// <param name="foamAmount">Foam intensity stamped at the splash site [0..1.5].</param>
        public void AddSplashImpulse(Vector3 worldPos, float radius, float strength, float foamAmount = 1.0f)
        {
            if (_curr == null || radius <= 0.05f) return;

            float fx = (worldPos.x - _gridOriginXZ.x) / _cellSize;
            float fz = (worldPos.z - _gridOriginXZ.y) / _cellSize;
            int rCells = Mathf.Max(1, Mathf.CeilToInt(radius / _cellSize));

            int minX = Mathf.Max(2, Mathf.FloorToInt(fx) - rCells);
            int maxX = Mathf.Min(_res - 3, Mathf.CeilToInt(fx) + rCells);
            int minZ = Mathf.Max(2, Mathf.FloorToInt(fz) - rCells);
            int maxZ = Mathf.Min(_res - 3, Mathf.CeilToInt(fz) + rCells);

            float invR = 1f / radius;
            for (int z = minZ; z <= maxZ; z++)
            {
                float dz = (z - fz) * _cellSize;
                for (int x = minX; x <= maxX; x++)
                {
                    float dx = (x - fx) * _cellSize;
                    float dist = Mathf.Sqrt(dx * dx + dz * dz);
                    if (dist >= radius) continue;

                    // Mexican-hat / cosine crater profile creates a crisp outward-traveling ring wave
                    float u = dist * invR;
                    float crater = Mathf.Cos(u * Mathf.PI * 0.5f);
                    crater *= crater;

                    int idx = z * _res + x;
                    _curr[idx] = Mathf.Clamp(_curr[idx] - strength * crater, -MaxDynamicWaveHeight, MaxDynamicWaveHeight);
                    _foam[idx] = Mathf.Clamp01(_foam[idx] + foamAmount * crater);
                }
            }
        }

        /// <summary>
        /// Continuous wake disturbance stamped by moving boat hull interaction pads (bow wave + stern trough + foam).
        /// </summary>
        public void AddWakeDisturbance(Vector3 worldPos, Vector3 velocity, float padRadius, float waveStrength, float foamStrength)
        {
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            if (speed < 0.35f || _curr == null) return;

            float speedFactor = Mathf.Clamp01(speed / 14f);
            float dtScale = Mathf.Clamp(Time.fixedDeltaTime * 60f, 0.25f, 2f);
            AddSplashImpulse(
                worldPos,
                Mathf.Max(padRadius, _cellSize * 1.15f),
                waveStrength * speedFactor * dtScale,
                foamStrength * speedFactor * dtScale
            );
        }

        private void InitializeMeshAndRenderer()
        {
            _meshFilter = GetComponent<MeshFilter>();
            if (_meshFilter == null) _meshFilter = gameObject.AddComponent<MeshFilter>();

            _meshRenderer = GetComponent<MeshRenderer>();
            if (_meshRenderer == null) _meshRenderer = gameObject.AddComponent<MeshRenderer>();

            if (AutoBuildMesh && _meshFilter.sharedMesh == null)
            {
                _meshFilter.sharedMesh = BuildOceanGridMesh(MeshSize, MeshSubdivisions);
            }

            if (WaterMaterial != null)
            {
                _meshRenderer.sharedMaterial = WaterMaterial;
            }
            else if (_meshRenderer.sharedMaterial == null)
            {
                Shader shader = Shader.Find("Trifecta/BoatCrewWater");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader != null)
                {
                    WaterMaterial = new Material(shader) { name = "Mat_BoatCrewWater_Runtime" };
                    _meshRenderer.sharedMaterial = WaterMaterial;
                }
            }
            else
            {
                WaterMaterial = _meshRenderer.sharedMaterial;
            }

            _meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _meshRenderer.receiveShadows = true;
        }

        private static Mesh BuildOceanGridMesh(float size, int subdivisions)
        {
            int vertsPerAxis = subdivisions + 1;
            int vertCount = vertsPerAxis * vertsPerAxis;

            Vector3[] vertices = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            int[] triangles = new int[subdivisions * subdivisions * 6];

            float half = size * 0.5f;
            float invSub = 1f / subdivisions;

            for (int z = 0; z < vertsPerAxis; z++)
            {
                float tz = z * invSub;
                // Slightly concentrate vertices near center for sharper wakes near the player boat
                float sz = tz * 2f - 1f;
                float shapedZ = Mathf.Sign(sz) * Mathf.Lerp(Mathf.Abs(sz), sz * sz, 0.35f) * half;

                for (int x = 0; x < vertsPerAxis; x++)
                {
                    float tx = x * invSub;
                    float sx = tx * 2f - 1f;
                    float shapedX = Mathf.Sign(sx) * Mathf.Lerp(Mathf.Abs(sx), sx * sx, 0.35f) * half;

                    int i = z * vertsPerAxis + x;
                    vertices[i] = new Vector3(shapedX, 0f, shapedZ);
                    uvs[i] = new Vector2(tx, tz);
                }
            }

            int tri = 0;
            for (int z = 0; z < subdivisions; z++)
            {
                for (int x = 0; x < subdivisions; x++)
                {
                    int bl = z * vertsPerAxis + x;
                    int br = bl + 1;
                    int tl = bl + vertsPerAxis;
                    int tr = tl + 1;

                    triangles[tri++] = bl;
                    triangles[tri++] = tl;
                    triangles[tri++] = tr;

                    triangles[tri++] = bl;
                    triangles[tri++] = tr;
                    triangles[tri++] = br;
                }
            }

            Mesh mesh = new Mesh
            {
                name = "BoatCrewOceanMesh",
                indexFormat = vertCount > 65000
                    ? UnityEngine.Rendering.IndexFormat.UInt32
                    : UnityEngine.Rendering.IndexFormat.UInt16
            };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            // Expand vertical bounds so vertex-displaced crests never frustum-cull
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(size * 1.1f, 32f, size * 1.1f));
            return mesh;
        }

        private void InitializeDynamicGrid()
        {
            _res = Mathf.Clamp(DynamicGridResolution, 32, 256);
            _cellSize = DynamicGridWorldSize / _res;
            int total = _res * _res;

            _curr = new float[total];
            _prev = new float[total];
            _next = new float[total];
            _foam = new float[total];
            _foamTemp = new float[total];
            _uploadPixels = new Color[total];

            TextureFormat fmt = SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf)
                ? TextureFormat.RGBAHalf
                : TextureFormat.RGBAFloat;

            _dynamicTex = new Texture2D(_res, _res, fmt, false, true)
            {
                name = "BoatCrew_DynamicWaveTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Vector3 anchor = FollowTarget != null ? FollowTarget.position : transform.position;
            _gridOriginXZ = SnapOriginToCell(new Vector2(anchor.x, anchor.z));
        }

        private Vector2 SnapOriginToCell(Vector2 centerXZ)
        {
            float half = DynamicGridWorldSize * 0.5f;
            float ox = Mathf.Floor((centerXZ.x - half) / _cellSize) * _cellSize;
            float oz = Mathf.Floor((centerXZ.y - half) / _cellSize) * _cellSize;
            return new Vector2(ox, oz);
        }

        private void UpdateFollowPosition()
        {
            if (FollowTarget == null)
            {
                Vector3 p = transform.position;
                p.y = WaterLevel;
                transform.position = p;
                return;
            }

            // Snap mesh position to a coarse step to eliminate vertex-swimming shimmer
            float snap = Mathf.Max(2f, MeshSize / Mathf.Max(1, MeshSubdivisions));
            float sx = Mathf.Round(FollowTarget.position.x / snap) * snap;
            float sz = Mathf.Round(FollowTarget.position.z / snap) * snap;
            transform.position = new Vector3(sx, WaterLevel, sz);
        }

        private void RecenterDynamicGridIfNeeded()
        {
            if (FollowTarget == null || _curr == null) return;

            Vector2 desiredOrigin = SnapOriginToCell(new Vector2(FollowTarget.position.x, FollowTarget.position.z));
            int shiftX = Mathf.RoundToInt((desiredOrigin.x - _gridOriginXZ.x) / _cellSize);
            int shiftZ = Mathf.RoundToInt((desiredOrigin.y - _gridOriginXZ.y) / _cellSize);

            if (shiftX == 0 && shiftZ == 0) return;

            ShiftBuffer(_curr, _next, shiftX, shiftZ);
            Array.Copy(_next, _curr, _curr.Length);

            ShiftBuffer(_prev, _next, shiftX, shiftZ);
            Array.Copy(_next, _prev, _prev.Length);

            ShiftBuffer(_foam, _foamTemp, shiftX, shiftZ);
            Array.Copy(_foamTemp, _foam, _foam.Length);

            _gridOriginXZ = desiredOrigin;
        }

        private void ShiftBuffer(float[] src, float[] dst, int shiftX, int shiftZ)
        {
            Array.Clear(dst, 0, dst.Length);
            for (int z = 0; z < _res; z++)
            {
                int srcZ = z + shiftZ;
                if (srcZ < 0 || srcZ >= _res) continue;
                int dstRow = z * _res;
                int srcRow = srcZ * _res;

                for (int x = 0; x < _res; x++)
                {
                    int srcX = x + shiftX;
                    if (srcX < 0 || srcX >= _res) continue;
                    dst[dstRow + x] = src[srcRow + srcX];
                }
            }
        }

        private void StepDynamicWaveEquation(float dt)
        {
            if (_curr == null) return;

            // Clamp Courant number (c * dt / dx)^2 <= 0.42 for unconditional 2D stability
            float courant = (RipplePropagationSpeed * dt) / _cellSize;
            float c2 = Mathf.Min(0.42f, courant * courant);
            float foamDecay = Mathf.Exp(-FoamDecayRate * dt);
            int edgeMargin = 6;

            for (int z = 1; z < _res - 1; z++)
            {
                int row = z * _res;
                int edgeDistZ = Mathf.Min(z, _res - 1 - z);

                for (int x = 1; x < _res - 1; x++)
                {
                    int i = row + x;
                    float laplacian =
                        _curr[i - 1] + _curr[i + 1] +
                        _curr[i - _res] + _curr[i + _res] -
                        4f * _curr[i];

                    float h = (2f * _curr[i] - _prev[i] + c2 * laplacian) * RippleDamping;

                    // Soft absorbing sponge border prevents wake reflections off simulation bounds
                    int edgeDist = Mathf.Min(edgeDistZ, Mathf.Min(x, _res - 1 - x));
                    if (edgeDist < edgeMargin)
                    {
                        float sponge = edgeDist / (float)edgeMargin;
                        h *= Mathf.Lerp(0.82f, 1.0f, sponge);
                    }

                    _next[i] = Mathf.Clamp(h, -MaxDynamicWaveHeight, MaxDynamicWaveHeight);

                    // Gently diffuse & decay foam so wakes soften into white trails behind boats
                    float avgFoam = (
                        _foam[i] * 4f +
                        _foam[i - 1] + _foam[i + 1] +
                        _foam[i - _res] + _foam[i + _res]
                    ) * 0.125f;

                    // Add slight whitecap foam on sharp positive dynamic wave crests
                    float crestBoost = Mathf.Max(0f, h - 0.35f) * 0.18f * dt;
                    _foamTemp[i] = Mathf.Clamp01(avgFoam * foamDecay + crestBoost);
                }
            }

            // Rotate simulation ring buffers (zero allocations)
            float[] temp = _prev;
            _prev = _curr;
            _curr = _next;
            _next = temp;

            float[] fTemp = _foam;
            _foam = _foamTemp;
            _foamTemp = fTemp;
        }

        private void UploadDynamicTexture()
        {
            if (_dynamicTex == null) return;

            float invTwoCell = 0.5f / _cellSize;
            for (int z = 0; z < _res; z++)
            {
                int row = z * _res;
                int zm = z > 0 ? z - 1 : 0;
                int zp = z < _res - 1 ? z + 1 : _res - 1;

                for (int x = 0; x < _res; x++)
                {
                    int i = row + x;
                    int xm = x > 0 ? x - 1 : 0;
                    int xp = x < _res - 1 ? x + 1 : _res - 1;

                    float gradX = (_curr[row + xp] - _curr[row + xm]) * invTwoCell;
                    float gradZ = (_curr[zp * _res + x] - _curr[zm * _res + x]) * invTwoCell;

                    // R = height, G = foam, B = dH/dx, A = dH/dz
                    _uploadPixels[i] = new Color(_curr[i], _foam[i], gradX, gradZ);
                }
            }

            _dynamicTex.SetPixels(_uploadPixels);
            _dynamicTex.Apply(false, false);
        }

        private void SampleDynamicField(float worldX, float worldZ, out float height, out float gradX, out float gradZ, out float foam)
        {
            height = 0f;
            gradX = 0f;
            gradZ = 0f;
            foam = 0f;

            if (_curr == null) return;

            float u = (worldX - _gridOriginXZ.x) / _cellSize;
            float v = (worldZ - _gridOriginXZ.y) / _cellSize;
            if (u < 1f || u >= _res - 2 || v < 1f || v >= _res - 2) return;

            int x0 = (int)u;
            int z0 = (int)v;
            float tx = u - x0;
            float tz = v - z0;

            int i00 = z0 * _res + x0;
            int i10 = i00 + 1;
            int i01 = i00 + _res;
            int i11 = i01 + 1;

            float h0 = Mathf.Lerp(_curr[i00], _curr[i10], tx);
            float h1 = Mathf.Lerp(_curr[i01], _curr[i11], tx);
            height = Mathf.Lerp(h0, h1, tz);

            float f0 = Mathf.Lerp(_foam[i00], _foam[i10], tx);
            float f1 = Mathf.Lerp(_foam[i01], _foam[i11], tx);
            foam = Mathf.Lerp(f0, f1, tz);

            float invTwoCell = 0.5f / _cellSize;
            gradX = (_curr[i10] - _curr[i00 - 1]) * invTwoCell;
            gradZ = (_curr[i01] - _curr[i00 - _res]) * invTwoCell;
        }

        private void CacheWaveArrays()
        {
            int count = Waves != null ? Mathf.Min(Waves.Length, MaxShaderWaves) : 0;
            float steepSum = 0f;
            for (int i = 0; i < count; i++)
            {
                steepSum += Mathf.Max(0f, Waves[i].Steepness) * SeaState;
            }
            // Prevent Gerstner loops even if SeaState is cranked up past 1.0
            float normScale = steepSum > 0.85f ? (0.85f / steepSum) : 1f;

            for (int i = 0; i < MaxShaderWaves; i++)
            {
                if (i < count && Waves[i].Wavelength > 0.1f)
                {
                    float rad = (Waves[i].DirectionDegrees + WindHeadingOffset) * Mathf.Deg2Rad;
                    float dx = Mathf.Cos(rad);
                    float dz = Mathf.Sin(rad);
                    float q = Mathf.Max(0f, Waves[i].Steepness) * SeaState * normScale;
                    _shaderWavesA[i] = new Vector4(dx, dz, q, Waves[i].Wavelength);
                    _shaderWavesB[i] = new Vector4(Mathf.Max(0.05f, Waves[i].SpeedScale), 0f, 0f, 0f);
                }
                else
                {
                    _shaderWavesA[i] = new Vector4(1f, 0f, 0f, 10f);
                    _shaderWavesB[i] = Vector4.one;
                }
            }
        }

        private void EvaluateGerstner(Vector2 worldXZ, out Vector3 displacement, out Vector3 normal, out float crestFoam)
        {
            displacement = Vector3.zero;
            Vector3 tangent = new Vector3(1f, 0f, 0f);
            Vector3 binormal = new Vector3(0f, 0f, 1f);
            float foamAccum = 0f;

            int count = Waves != null ? Mathf.Min(Waves.Length, MaxShaderWaves) : 0;
            for (int i = 0; i < count; i++)
            {
                Vector4 wA = _shaderWavesA[i];
                float steepness = wA.z;
                if (steepness <= 0.0001f) continue;

                float dx = wA.x;
                float dz = wA.y;
                float wavelength = wA.w;
                float speedScale = _shaderWavesB[i].x;

                float k = (2f * Mathf.PI) / wavelength;
                float c = Mathf.Sqrt(Gravity / k) * speedScale;
                float f = k * (dx * worldXZ.x + dz * worldXZ.y - c * _oceanTime);
                float a = steepness / k;

                float cosF = Mathf.Cos(f);
                float sinF = Mathf.Sin(f);

                displacement.x += dx * (a * cosF);
                displacement.y += a * sinF;
                displacement.z += dz * (a * cosF);

                tangent.x -= dx * dx * (steepness * sinF);
                tangent.y += dx * (steepness * cosF);
                tangent.z -= dx * dz * (steepness * sinF);

                binormal.x -= dx * dz * (steepness * sinF);
                binormal.y += dz * (steepness * cosF);
                binormal.z -= dz * dz * (steepness * sinF);

                // Crests (sinF near +1) with high steepness generate natural Pacific whitecaps
                foamAccum += Mathf.Max(0f, sinF - 0.55f) * steepness * 2.2f;
            }

            normal = Vector3.Cross(binormal, tangent).normalized;
            crestFoam = Mathf.Clamp01(foamAccum);
        }

        private void PushShaderGlobals()
        {
            int count = Waves != null ? Mathf.Min(Waves.Length, MaxShaderWaves) : 0;
            Shader.SetGlobalFloat(PropOceanTime, _oceanTime);
            Shader.SetGlobalFloat(PropWaterLevel, WaterLevel);
            Shader.SetGlobalInt(PropWaveCount, count);
            Shader.SetGlobalVectorArray(PropWavesA, _shaderWavesA);
            Shader.SetGlobalVectorArray(PropWavesB, _shaderWavesB);

            if (_dynamicTex != null)
            {
                Shader.SetGlobalTexture(PropDynamicTex, _dynamicTex);
                Shader.SetGlobalVector(PropDynamicRect, new Vector4(
                    _gridOriginXZ.x,
                    _gridOriginXZ.y,
                    1f / DynamicGridWorldSize,
                    DynamicGridWorldSize
                ));
                Shader.SetGlobalFloat(PropDynamicScale, DynamicHeightScale);
            }
        }
    }
}
