using System.Collections.Generic;
using UnityEngine;
using Trifecta.World;

namespace Trifecta.Gameplay
{
    /// <summary>
    /// Worms Battlegrounds-inspired flowing shallow-water physics simulation.
    /// - Grid-based hydrostatic flux solver: water physically flows downhill through
    ///   newly carved craters and dug trenches, pooling naturally in cavities.
    /// - Dynamic wave & radial displacement impulses from gunfire, explosives, and mining.
    /// - 3D splash droplet bursts spawned on impacts.
    /// - Depth- and foam-shaded URP translucent dynamic mesh updated at fixed sim intervals.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DynamicWaterSimSystem : MonoBehaviour
    {
        public static DynamicWaterSimSystem Instance { get; private set; }

        [Header("Simulation Grid")]
        public SectorHeightmapFoundation worldFoundation;
        public int gridResolution = 160;
        public float simTickInterval = 0.06f;
        public float flowRate = 11.5f;
        public float waveDamping = 0.94f;
        public float evaporationRate = 0.002f;
        public float minVisibleDepth = 0.06f;

        [Header("Splash VFX")]
        public int maxActiveDroplets = 260;

        private float[] _terrainH;
        private float[] _waterDepth;
        private float[] _waveOffset;
        private float[] _waveVel;
        private float[] _fluxL;
        private float[] _fluxR;
        private float[] _fluxU;
        private float[] _fluxD;

        private Vector3 _gridOrigin;
        private Vector2 _gridSize;
        private float _cellSizeX;
        private float _cellSizeZ;
        private float _simTimer;
        private bool _initialized;

        private Mesh _waterMesh;
        private Vector3[] _verts;
        private Color[] _colors;
        private GameObject _meshObj;
        private Material _waterMat;
        private Material _dropletMat;

        private struct SplashDroplet
        {
            public Transform Tr;
            public Vector3 Vel;
            public float Life;
            public float MaxLife;
        }

        private readonly List<SplashDroplet> _droplets = new List<SplashDroplet>();
        private readonly Queue<Transform> _dropletPool = new Queue<Transform>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            if (worldFoundation == null)
                worldFoundation = FindAnyObjectByType<SectorHeightmapFoundation>();
        }

        private void Start()
        {
            InitializeGridFromTerrain();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            if (_waterMat != null) Destroy(_waterMat);
            if (_dropletMat != null) Destroy(_dropletMat);
            if (_waterMesh != null) Destroy(_waterMesh);
        }

        public void InitializeGridFromTerrain()
        {
            if (worldFoundation == null)
                worldFoundation = FindAnyObjectByType<SectorHeightmapFoundation>();
            if (worldFoundation == null || worldFoundation.targetTerrain == null)
                return;

            Terrain terrain = worldFoundation.targetTerrain;
            _gridOrigin = terrain.transform.position;
            Vector3 tSize = terrain.terrainData.size;
            _gridSize = new Vector2(tSize.x, tSize.z);
            _cellSizeX = _gridSize.x / (gridResolution - 1);
            _cellSizeZ = _gridSize.y / (gridResolution - 1);

            int total = gridResolution * gridResolution;
            _terrainH = new float[total];
            _waterDepth = new float[total];
            _waveOffset = new float[total];
            _waveVel = new float[total];
            _fluxL = new float[total];
            _fluxR = new float[total];
            _fluxU = new float[total];
            _fluxD = new float[total];

            float waterTable = worldFoundation.waterLevel;
            for (int z = 0; z < gridResolution; z++)
            {
                float wz = _gridOrigin.z + z * _cellSizeZ;
                for (int x = 0; x < gridResolution; x++)
                {
                    float wx = _gridOrigin.x + x * _cellSizeX;
                    int i = z * gridResolution + x;
                    float h = worldFoundation.SampleHeightAtWorld(new Vector3(wx, 0f, wz));
                    _terrainH[i] = h;
                    _waterDepth[i] = Mathf.Max(0f, waterTable - h);
                }
            }

            // Keep Sector_WaterPlane as the smooth, flat lake/river surface without striped coarse-grid z-fighting
            _initialized = true;
        }

        public void SyncTerrainPatch(Vector3 worldCenter, float worldRadius)
        {
            if (!_initialized || worldFoundation == null) return;

            int minX = Mathf.Clamp(Mathf.FloorToInt(((worldCenter.x - worldRadius) - _gridOrigin.x) / _cellSizeX) - 2, 0, gridResolution - 1);
            int maxX = Mathf.Clamp(Mathf.CeilToInt(((worldCenter.x + worldRadius) - _gridOrigin.x) / _cellSizeX) + 2, 0, gridResolution - 1);
            int minZ = Mathf.Clamp(Mathf.FloorToInt(((worldCenter.z - worldRadius) - _gridOrigin.z) / _cellSizeZ) - 2, 0, gridResolution - 1);
            int maxZ = Mathf.Clamp(Mathf.CeilToInt(((worldCenter.z + worldRadius) - _gridOrigin.z) / _cellSizeZ) + 2, 0, gridResolution - 1);

            for (int z = minZ; z <= maxZ; z++)
            {
                float wz = _gridOrigin.z + z * _cellSizeZ;
                for (int x = minX; x <= maxX; x++)
                {
                    float wx = _gridOrigin.x + x * _cellSizeX;
                    int i = z * gridResolution + x;
                    _terrainH[i] = worldFoundation.SampleHeightAtWorld(new Vector3(wx, 0f, wz));
                }
            }
        }

        public void AddWaterVolume(Vector3 worldPos, float radiusMeters, float depthToAdd)
        {
            if (!_initialized) return;

            int cx = WorldToCellX(worldPos.x);
            int cz = WorldToCellZ(worldPos.z);
            int rad = Mathf.Max(1, Mathf.CeilToInt(radiusMeters / Mathf.Max(1f, _cellSizeX)));

            for (int dz = -rad; dz <= rad; dz++)
            {
                int z = cz + dz;
                if (z < 0 || z >= gridResolution) continue;
                for (int dx = -rad; dx <= rad; dx++)
                {
                    int x = cx + dx;
                    if (x < 0 || x >= gridResolution) continue;
                    float dist = Mathf.Sqrt(dx * dx + dz * dz) / rad;
                    if (dist > 1f) continue;
                    int i = z * gridResolution + x;
                    _waterDepth[i] = Mathf.Max(0f, _waterDepth[i] + depthToAdd * (1f - dist * dist));
                }
            }
        }

        /// <summary>
        /// Triggers radial water wave displacement and 3D splash droplets (gunfire, explosions, mining).
        /// </summary>
        public void ApplySplashImpulse(Vector3 worldPos, float radiusMeters, float waveStrength, int dropletCount)
        {
            if (!_initialized) return;

            int cx = WorldToCellX(worldPos.x);
            int cz = WorldToCellZ(worldPos.z);
            int rad = Mathf.Max(1, Mathf.CeilToInt(radiusMeters / Mathf.Max(1f, _cellSizeX)));
            bool hitWater = false;

            for (int dz = -rad; dz <= rad; dz++)
            {
                int z = cz + dz;
                if (z < 1 || z >= gridResolution - 1) continue;
                for (int dx = -rad; dx <= rad; dx++)
                {
                    int x = cx + dx;
                    if (x < 1 || x >= gridResolution - 1) continue;
                    float dist = Mathf.Sqrt(dx * dx + dz * dz) / rad;
                    if (dist > 1f) continue;

                    int i = z * gridResolution + x;
                    if (_waterDepth[i] > minVisibleDepth)
                    {
                        hitWater = true;
                        // Depress center & push ring outward just like a real splash!
                        float profile = dist < 0.45f ? -1f : 0.75f;
                        _waveVel[i] += profile * waveStrength * (1f - dist * 0.5f);
                    }
                }
            }

            if (hitWater && dropletCount > 0)
            {
                float surfaceY = SampleWaterSurfaceY(worldPos);
                SpawnSplashDroplets(new Vector3(worldPos.x, surfaceY + 0.15f, worldPos.z), dropletCount, Mathf.Clamp(waveStrength * 0.55f, 3f, 14f));
            }
        }

        public float SampleWaterDepth(Vector3 worldPos)
        {
            if (!_initialized) return 0f;
            int x = Mathf.Clamp(WorldToCellX(worldPos.x), 0, gridResolution - 1);
            int z = Mathf.Clamp(WorldToCellZ(worldPos.z), 0, gridResolution - 1);
            return _waterDepth[z * gridResolution + x];
        }

        public float SampleWaterSurfaceY(Vector3 worldPos)
        {
            if (!_initialized) return worldFoundation != null ? worldFoundation.waterLevel : 0f;
            int x = Mathf.Clamp(WorldToCellX(worldPos.x), 0, gridResolution - 1);
            int z = Mathf.Clamp(WorldToCellZ(worldPos.z), 0, gridResolution - 1);
            int i = z * gridResolution + x;
            return _terrainH[i] + _waterDepth[i] + _waveOffset[i];
        }

        private void Update()
        {
            UpdateDroplets(Time.deltaTime);

            if (!_initialized) return;

            _simTimer -= Time.deltaTime;
            if (_simTimer > 0f) return;
            _simTimer = simTickInterval;

            StepShallowWaterFlow(simTickInterval);
            StepWaveDisplacement(simTickInterval);
        }

        private void StepShallowWaterFlow(float dt)
        {
            int n = gridResolution;
            float pipeScale = flowRate * dt;

            // 1) Compute hydrostatic head-driven outflow across 4 neighbors
            for (int z = 1; z < n - 1; z++)
            {
                for (int x = 1; x < n - 1; x++)
                {
                    int i = z * n + x;
                    float d = _waterDepth[i];
                    if (d <= 0.001f)
                    {
                        _fluxL[i] = _fluxR[i] = _fluxU[i] = _fluxD[i] = 0f;
                        continue;
                    }

                    float h = _terrainH[i] + d;
                    float fL = Mathf.Max(0f, (h - (_terrainH[i - 1] + _waterDepth[i - 1])) * pipeScale);
                    float fR = Mathf.Max(0f, (h - (_terrainH[i + 1] + _waterDepth[i + 1])) * pipeScale);
                    float fD = Mathf.Max(0f, (h - (_terrainH[i - n] + _waterDepth[i - n])) * pipeScale);
                    float fU = Mathf.Max(0f, (h - (_terrainH[i + n] + _waterDepth[i + n])) * pipeScale);

                    float totalOut = fL + fR + fD + fU;
                    if (totalOut > d * 0.85f)
                    {
                        float k = (d * 0.85f) / Mathf.Max(0.0001f, totalOut);
                        fL *= k; fR *= k; fD *= k; fU *= k;
                    }

                    _fluxL[i] = fL; _fluxR[i] = fR; _fluxD[i] = fD; _fluxU[i] = fU;
                }
            }

            // 2) Apply net flux conservation
            for (int z = 1; z < n - 1; z++)
            {
                for (int x = 1; x < n - 1; x++)
                {
                    int i = z * n + x;
                    float inflow = _fluxR[i - 1] + _fluxL[i + 1] + _fluxU[i - n] + _fluxD[i + n];
                    float outflow = _fluxL[i] + _fluxR[i] + _fluxD[i] + _fluxU[i];
                    float nextD = _waterDepth[i] + inflow - outflow;
                    // Gentle evaporation keeps stray puddles realistic while preserving deep pools/rivers
                    if (nextD > 0f && nextD < 0.25f)
                        nextD -= evaporationRate * dt;
                    _waterDepth[i] = Mathf.Max(0f, nextD);
                }
            }
        }

        private void StepWaveDisplacement(float dt)
        {
            int n = gridResolution;
            float stiffness = 22f;

            for (int z = 1; z < n - 1; z++)
            {
                for (int x = 1; x < n - 1; x++)
                {
                    int i = z * n + x;
                    if (_waterDepth[i] <= minVisibleDepth)
                    {
                        _waveOffset[i] = 0f;
                        _waveVel[i] = 0f;
                        continue;
                    }

                    float neighborAvg = (_waveOffset[i - 1] + _waveOffset[i + 1] + _waveOffset[i - n] + _waveOffset[i + n]) * 0.25f;
                    float accel = (neighborAvg - _waveOffset[i]) * stiffness;
                    _waveVel[i] = (_waveVel[i] + accel * dt) * waveDamping;
                }
            }

            for (int i = 0; i < n * n; i++)
            {
                _waveOffset[i] = Mathf.Clamp(_waveOffset[i] + _waveVel[i] * dt, -3.5f, 3.5f);
            }
        }

        private void BuildWaterMesh()
        {
            if (_meshObj != null) Destroy(_meshObj);

            _meshObj = new GameObject("DynamicFlowingWater_Mesh");
            _meshObj.transform.SetParent(transform, false);

            MeshFilter mf = _meshObj.AddComponent<MeshFilter>();
            MeshRenderer mr = _meshObj.AddComponent<MeshRenderer>();

            int n = gridResolution;
            _verts = new Vector3[n * n];
            _colors = new Color[n * n];
            int[] tris = new int[(n - 1) * (n - 1) * 6];
            int ti = 0;

            for (int z = 0; z < n - 1; z++)
            {
                for (int x = 0; x < n - 1; x++)
                {
                    int i0 = z * n + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + n;
                    int i3 = i2 + 1;

                    tris[ti++] = i0; tris[ti++] = i2; tris[ti++] = i1;
                    tris[ti++] = i1; tris[ti++] = i2; tris[ti++] = i3;
                }
            }

            _waterMesh = new Mesh();
            _waterMesh.name = "Trifecta_FlowingWater";
            _waterMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            _waterMesh.vertices = _verts;
            _waterMesh.colors = _colors;
            _waterMesh.triangles = tris;
            mf.sharedMesh = _waterMesh;

            Shader s = Shader.Find("Sprites/Default");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");
            _waterMat = new Material(s);
            _waterMat.name = "DynamicWater_VertexColorMat";
            _waterMat.renderQueue = 3000;
            mr.sharedMaterial = _waterMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Shader ds = Shader.Find("Universal Render Pipeline/Unlit");
            if (ds == null) ds = Shader.Find("Sprites/Default");
            _dropletMat = new Material(ds);
            _dropletMat.color = new Color(0.76f, 0.92f, 0.98f, 0.9f);
            if (_dropletMat.HasProperty("_BaseColor")) _dropletMat.SetColor("_BaseColor", _dropletMat.color);
        }

        private void UpdateWaterMeshGeometry()
        {
            int n = gridResolution;
            float waterTable = worldFoundation != null ? worldFoundation.waterLevel : 16f;
            Color shallow = new Color(0.18f, 0.50f, 0.58f, 0.62f);
            Color deep = new Color(0.05f, 0.18f, 0.28f, 0.88f);
            Color foam = new Color(0.86f, 0.95f, 0.98f, 0.85f);

            for (int z = 0; z < n; z++)
            {
                float wz = _gridOrigin.z + z * _cellSizeZ;
                for (int x = 0; x < n; x++)
                {
                    float wx = _gridOrigin.x + x * _cellSizeX;
                    int i = z * n + x;
                    float d = _waterDepth[i];

                    if (d <= minVisibleDepth)
                    {
                        // Keep dry edge vertices near the water plane so shoreline triangles stay flat and smooth
                        float dryY = Mathf.Min(_terrainH[i] - 0.05f, waterTable - 0.05f);
                        _verts[i] = new Vector3(wx, dryY, wz);
                        _colors[i] = new Color(shallow.r, shallow.g, shallow.b, 0f);
                    }
                    else
                    {
                        float surfY = _terrainH[i] + d + _waveOffset[i];
                        _verts[i] = new Vector3(wx, surfY, wz);
                        float depthT = Mathf.Clamp01(d / 7.5f);
                        Color baseCol = Color.Lerp(shallow, deep, depthT);
                        float foamT = Mathf.Clamp01(Mathf.Abs(_waveOffset[i]) * 0.9f + (d < 0.35f ? 0.18f : 0f));
                        _colors[i] = Color.Lerp(baseCol, foam, foamT);
                    }
                }
            }

            _waterMesh.vertices = _verts;
            _waterMesh.colors = _colors;
            _waterMesh.RecalculateNormals();
            _waterMesh.RecalculateBounds();
        }

        private void SpawnSplashDroplets(Vector3 origin, int count, float speed)
        {
            for (int i = 0; i < count; i++)
            {
                if (_droplets.Count >= maxActiveDroplets) break;

                Transform tr;
                if (_dropletPool.Count > 0)
                {
                    tr = _dropletPool.Dequeue();
                    tr.gameObject.SetActive(true);
                }
                else
                {
                    if (_dropletMat == null)
                    {
                        Shader ds = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                        _dropletMat = new Material(ds);
                        _dropletMat.color = new Color(0.26f, 0.72f, 0.92f, 0.85f);
                        if (_dropletMat.HasProperty("_BaseColor")) _dropletMat.SetColor("_BaseColor", _dropletMat.color);
                        if (_dropletMat.HasProperty("_Smoothness")) _dropletMat.SetFloat("_Smoothness", 0.92f);
                    }
                    GameObject d = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    d.name = "WaterPhysicsDroplet";
                    d.transform.SetParent(transform, false);
                    Collider col = d.GetComponent<Collider>();
                    if (col != null) Destroy(col);
                    d.GetComponent<Renderer>().sharedMaterial = _dropletMat;
                    tr = d.transform;
                }

                float s = Random.Range(0.42f, 0.95f);
                tr.localScale = Vector3.one * s;
                tr.position = origin + new Vector3(Random.Range(-1.4f, 1.4f), 0.35f, Random.Range(-1.4f, 1.4f));
                Vector3 vel = new Vector3(Random.Range(-speed * 0.7f, speed * 0.7f), Random.Range(speed * 0.65f, speed * 1.25f), Random.Range(-speed * 0.7f, speed * 0.7f));
                float life = Random.Range(6.5f, 12.0f);
                _droplets.Add(new SplashDroplet { Tr = tr, Vel = vel, Life = life, MaxLife = life });
            }
        }

        private void UpdateDroplets(float dt)
        {
            float clampedDt = Mathf.Min(dt, 0.05f);

            // SPH-lite droplet-to-droplet repulsion so water spreads & fills craters/trenches naturally
            for (int i = 0; i < _droplets.Count; i++)
            {
                if (_droplets[i].Tr == null) continue;
                Vector3 pi = _droplets[i].Tr.position;
                for (int j = i + 1; j < _droplets.Count; j++)
                {
                    if (_droplets[j].Tr == null) continue;
                    Vector3 diff = pi - _droplets[j].Tr.position;
                    float distSq = diff.sqrMagnitude;
                    if (distSq > 0.0001f && distSq < 0.85f)
                    {
                        float dist = Mathf.Sqrt(distSq);
                        Vector3 push = (diff / dist) * ((0.92f - dist) * 10f * clampedDt);
                        SplashDroplet di = _droplets[i];
                        SplashDroplet dj = _droplets[j];
                        di.Vel += push;
                        dj.Vel -= push;
                        _droplets[i] = di;
                        _droplets[j] = dj;
                    }
                }
            }

            for (int i = _droplets.Count - 1; i >= 0; i--)
            {
                SplashDroplet d = _droplets[i];
                d.Life -= clampedDt;
                if (d.Life <= 0f || d.Tr == null)
                {
                    if (d.Tr != null)
                    {
                        d.Tr.gameObject.SetActive(false);
                        _dropletPool.Enqueue(d.Tr);
                    }
                    _droplets.RemoveAt(i);
                    continue;
                }

                // Gravity
                d.Vel.y -= 22f * clampedDt;
                Vector3 nextPos = d.Tr.position + d.Vel * clampedDt;

                // Terrain collision & downhill flow (Worms Battlegrounds-style)
                if (worldFoundation != null)
                {
                    float groundY = worldFoundation.SampleHeightAtWorld(nextPos);
                    float radius = d.Tr.localScale.x * 0.4f;
                    if (nextPos.y <= groundY + radius)
                    {
                        nextPos.y = groundY + radius;
                        if (d.Vel.y < -2.5f)
                            d.Vel.y = -d.Vel.y * 0.28f; // subtle splash bounce
                        else
                            d.Vel.y = 0f;

                        // Sample terrain gradient so water accelerates downhill into craters & trenches
                        float hR = worldFoundation.SampleHeightAtWorld(nextPos + new Vector3(0.8f, 0f, 0f));
                        float hL = worldFoundation.SampleHeightAtWorld(nextPos + new Vector3(-0.8f, 0f, 0f));
                        float hF = worldFoundation.SampleHeightAtWorld(nextPos + new Vector3(0f, 0f, 0.8f));
                        float hB = worldFoundation.SampleHeightAtWorld(nextPos + new Vector3(0f, 0f, -0.8f));
                        Vector3 slopeFlow = new Vector3(hL - hR, 0f, hB - hF) * 14f;
                        d.Vel.x = (d.Vel.x + slopeFlow.x * clampedDt) * (1f - 2.2f * clampedDt);
                        d.Vel.z = (d.Vel.z + slopeFlow.z * clampedDt) * (1f - 2.2f * clampedDt);
                    }
                }

                d.Tr.position = nextPos;
                float fade = Mathf.Clamp01(d.Life / 1.5f);
                if (d.Life < 1.5f)
                    d.Tr.localScale = Vector3.one * (0.55f * fade + 0.08f);
                _droplets[i] = d;
            }
        }

        private int WorldToCellX(float wx)
        {
            return Mathf.Clamp(Mathf.RoundToInt((wx - _gridOrigin.x) / _cellSizeX), 0, gridResolution - 1);
        }

        private int WorldToCellZ(float wz)
        {
            return Mathf.Clamp(Mathf.RoundToInt((wz - _gridOrigin.z) / _cellSizeZ), 0, gridResolution - 1);
        }
    }
}