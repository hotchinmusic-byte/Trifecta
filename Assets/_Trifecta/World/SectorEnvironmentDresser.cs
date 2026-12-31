using System.Collections.Generic;
using UnityEngine;
using Trifecta.Core.Data;
using Trifecta.Gameplay;

namespace Trifecta.World
{
    /// <summary>
    /// Dresses the 2000m sector map with golden-hour lighting, matching horizon fog,
    /// water basin surface, rock formations, deadwood/scrub trees, ruin pillars,
    /// road beacons, and distinct resource deposits + rare loot caches.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SectorEnvironmentDresser : MonoBehaviour
    {
        public SectorHeightmapFoundation worldFoundation;
        public bool autoDressOnStart = true;
        public int scatterSeed = 4049;

        private const string DressRootName = "Sector01_Dressing";
        private readonly List<Material> _createdMaterials = new List<Material>();

        private void Start()
        {
            if (worldFoundation == null)
                worldFoundation = FindAnyObjectByType<SectorHeightmapFoundation>();

            if (autoDressOnStart && GameObject.Find(DressRootName) == null)
                DressSectorNow();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _createdMaterials.Count; i++)
            {
                if (_createdMaterials[i] != null)
                    Destroy(_createdMaterials[i]);
            }
            _createdMaterials.Clear();
        }

        [ContextMenu("Dress Sector Map")]
        public void DressSectorNow()
        {
            if (worldFoundation == null)
                worldFoundation = FindAnyObjectByType<SectorHeightmapFoundation>();
            if (worldFoundation == null || worldFoundation.targetTerrain == null)
                return;

            GameObject old = GameObject.Find(DressRootName);
            if (old != null)
            {
                if (Application.isPlaying) Destroy(old);
                else DestroyImmediate(old);
            }

            GameObject root = new GameObject(DressRootName);
            root.transform.SetParent(transform, false);

            ApplyAtmosphereAndLighting();
            CreateWaterBasin(root.transform);

            Random.State prevState = Random.state;
            Random.InitState(scatterSeed);

            ScatterRocks(root.transform, 110);
            ScatterScrubTrees(root.transform, 150);
            BuildWarnoRoadNetwork(root.transform);
            BuildWarnoTownAndOutposts(root.transform);
            BuildHedgerowsAndForestBelts(root.transform);
            ScatterRuinsAndLandmarks(root.transform);
            SpawnResourceDepositsAndLoot(root.transform);

            Random.state = prevState;
        }

        private void ApplyAtmosphereAndLighting()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.64f, 0.62f, 0.56f, 1f);
            RenderSettings.fogDensity = 0.00085f;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.56f, 0.63f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.41f, 0.36f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.20f, 0.17f);

            Light[] lights = FindObjectsByType<Light>();
            Light sun = null;
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional)
                {
                    sun = lights[i];
                    break;
                }
            }

            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(36f, -38f, 0f);
                sun.color = new Color(1f, 0.91f, 0.76f);
                sun.intensity = 1.28f;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = 0.72f;
            }
        }

        private void CreateWaterBasin(Transform parent)
        {
            Vector3 origin = worldFoundation.targetTerrain.transform.position;
            Vector3 size = worldFoundation.targetTerrain.terrainData.size;

            GameObject water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "Sector_WaterPlane";
            water.transform.SetParent(parent, false);
            water.transform.position = origin + new Vector3(size.x * 0.5f, worldFoundation.waterLevel, size.z * 0.5f);
            water.transform.localScale = new Vector3(size.x / 10f, 1f, size.z / 10f);

            Collider col = water.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }

            Material waterMat = CreateMaterial("Water_Mat", new Color(0.16f, 0.31f, 0.36f, 0.78f), 0.72f, 0.15f, transparent: true);
            Renderer r = water.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = waterMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private void ScatterRocks(Transform parent, int count)
        {
            GameObject group = new GameObject("Rocks");
            group.transform.SetParent(parent, false);

            Material rockMatA = CreateMaterial("Rock_Slate", new Color(0.37f, 0.34f, 0.32f), 0.08f, 0f);
            Material rockMatB = CreateMaterial("Rock_Sandstone", new Color(0.45f, 0.39f, 0.33f), 0.06f, 0f);

            Vector3 origin = worldFoundation.targetTerrain.transform.position;
            Vector3 size = worldFoundation.targetTerrain.terrainData.size;

            for (int i = 0; i < count; i++)
            {
                float nx = Random.Range(0.05f, 0.95f);
                float nz = Random.Range(0.05f, 0.95f);
                if (IsInsideKeepoutZone(new Vector2(nx, nz))) continue;

                Vector3 pos = origin + new Vector3(nx * size.x, 0f, nz * size.z);
                pos.y = worldFoundation.SampleHeightAtWorld(pos);
                if (pos.y < worldFoundation.waterLevel + 1f) continue;

                float scale = Random.Range(2.8f, 9.5f);
                float h = scale * Random.Range(0.6f, 1.15f);
                GameObject cluster = new GameObject("RockCluster_" + i);
                cluster.transform.SetParent(group.transform, true);
                // Sink anchor slightly so boulders stay solidly planted even on steeper slopes
                cluster.transform.position = pos - Vector3.up * (h * 0.28f);
                cluster.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

                Material mat = (i % 2 == 0) ? rockMatA : rockMatB;
                GameObject mainRock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                mainRock.transform.SetParent(cluster.transform, false);
                mainRock.transform.localPosition = new Vector3(0f, h * 0.42f, 0f);
                mainRock.transform.localRotation = Quaternion.Euler(Random.Range(-10f, 10f), Random.Range(0f, 360f), Random.Range(-10f, 10f));
                mainRock.transform.localScale = new Vector3(scale * Random.Range(0.9f, 1.4f), h, scale * Random.Range(0.8f, 1.3f));
                mainRock.GetComponent<Renderer>().sharedMaterial = mat;

                GameObject subRock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                subRock.transform.SetParent(cluster.transform, false);
                subRock.transform.localPosition = new Vector3(scale * 0.42f, h * 0.28f, scale * 0.25f);
                subRock.transform.localRotation = Quaternion.Euler(Random.Range(-14f, 14f), Random.Range(0f, 360f), Random.Range(-14f, 14f));
                subRock.transform.localScale = new Vector3(scale * 0.65f, h * 0.62f, scale * 0.6f);
                subRock.GetComponent<Renderer>().sharedMaterial = (i % 2 == 0) ? rockMatB : rockMatA;
                DestroyCollider(subRock);
            }
        }

        private void ScatterScrubTrees(Transform parent, int count)
        {
            GameObject group = new GameObject("ScrubTrees");
            group.transform.SetParent(parent, false);

            Material trunkMat = CreateMaterial("Tree_Trunk", new Color(0.28f, 0.22f, 0.17f), 0.04f, 0f);
            Material foliageA = CreateMaterial("Tree_PineSage", new Color(0.22f, 0.30f, 0.19f), 0.04f, 0f);
            Material foliageB = CreateMaterial("Tree_DryOlive", new Color(0.32f, 0.34f, 0.20f), 0.04f, 0f);

            Vector3 origin = worldFoundation.targetTerrain.transform.position;
            Vector3 size = worldFoundation.targetTerrain.terrainData.size;

            for (int i = 0; i < count; i++)
            {
                float nx = Random.Range(0.06f, 0.94f);
                float nz = Random.Range(0.06f, 0.94f);
                if (IsInsideKeepoutZone(new Vector2(nx, nz))) continue;

                Vector3 pos = origin + new Vector3(nx * size.x, 0f, nz * size.z);
                pos.y = worldFoundation.SampleHeightAtWorld(pos);
                if (pos.y < worldFoundation.waterLevel + 3f || pos.y > worldFoundation.apronHeightMeters + 26f) continue;

                float h = Random.Range(5.5f, 11f);
                GameObject tree = new GameObject("Tree_" + i);
                tree.transform.SetParent(group.transform, true);
                tree.transform.position = pos - Vector3.up * 0.6f;
                tree.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

                GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                trunk.transform.SetParent(tree.transform, false);
                trunk.transform.localPosition = new Vector3(0f, h * 0.28f, 0f);
                trunk.transform.localScale = new Vector3(0.46f, h * 0.28f, 0.46f);
                trunk.GetComponent<Renderer>().sharedMaterial = trunkMat;

                Material fMat = (i % 3 == 0) ? foliageB : foliageA;
                for (int tier = 0; tier < 3; tier++)
                {
                    float frac = tier / 2f;
                    float w = Mathf.Lerp(h * 0.56f, h * 0.22f, frac);
                    float y = Mathf.Lerp(h * 0.48f, h * 0.88f, frac);
                    GameObject bough = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    bough.transform.SetParent(tree.transform, false);
                    bough.transform.localPosition = new Vector3(0f, y, 0f);
                    bough.transform.localRotation = Quaternion.Euler(0f, tier * 35f, 0f);
                    bough.transform.localScale = new Vector3(w, h * 0.22f, w);
                    bough.GetComponent<Renderer>().sharedMaterial = fMat;
                    DestroyCollider(bough);
                }
            }
        }

        private void BuildWarnoRoadNetwork(Transform parent)
        {
            GameObject group = new GameObject("WARNO_Roads");
            group.transform.SetParent(parent, false);

            Material asphalt = CreateMaterial("Road_Asphalt", new Color(0.18f, 0.19f, 0.21f), 0.10f, 0f);
            Material stripe = CreateMaterial("Road_Stripe", new Color(0.86f, 0.78f, 0.42f), 0.15f, 0f);

            // Main highway: NW Settler Apron -> Crossroads Village -> SE Rival Bandit Mesa
            BuildRoadSegmentSequence(group.transform, worldFoundation.apronNormalizedCenter, new Vector2(0.49f, 0.51f), 26, 9.5f, asphalt, stripe);
            BuildRoadSegmentSequence(group.transform, new Vector2(0.49f, 0.51f), worldFoundation.rivalMesaNormalized, 26, 9.5f, asphalt, stripe);
            // Cross-country secondary road: SW -> Crossroads Village -> NE
            BuildRoadSegmentSequence(group.transform, new Vector2(0.18f, 0.22f), new Vector2(0.49f, 0.51f), 22, 7.2f, asphalt, stripe);
            BuildRoadSegmentSequence(group.transform, new Vector2(0.49f, 0.51f), new Vector2(0.82f, 0.80f), 22, 7.2f, asphalt, stripe);
        }

        private void BuildRoadSegmentSequence(Transform parent, Vector2 startUV, Vector2 endUV, int steps, float width, Material roadMat, Material stripeMat)
        {
            for (int i = 0; i < steps; i++)
            {
                float t0 = i / (float)steps;
                float t1 = (i + 1) / (float)steps;
                Vector3 p0 = worldFoundation.GetWorldFromNormalized(Vector2.Lerp(startUV, endUV, t0));
                Vector3 p1 = worldFoundation.GetWorldFromNormalized(Vector2.Lerp(startUV, endUV, t1));
                if (p0.y < worldFoundation.waterLevel - 0.5f && p1.y < worldFoundation.waterLevel - 0.5f)
                    continue;

                Vector3 mid = (p0 + p1) * 0.5f + Vector3.up * 0.14f;
                Vector3 dir = p1 - p0;
                float len = dir.magnitude + 0.8f;
                if (len < 0.1f) continue;

                GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = "RoadSeg";
                seg.transform.SetParent(parent, true);
                seg.transform.position = mid;
                seg.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                seg.transform.localScale = new Vector3(width, 0.24f, len);
                seg.GetComponent<Renderer>().sharedMaterial = roadMat;
                DestroyCollider(seg);

                if (i % 2 == 0)
                {
                    GameObject dash = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    dash.transform.SetParent(seg.transform, false);
                    dash.transform.localPosition = new Vector3(0f, 0.55f, 0f);
                    dash.transform.localScale = new Vector3(0.05f, 0.2f, 0.55f);
                    dash.GetComponent<Renderer>().sharedMaterial = stripeMat;
                    DestroyCollider(dash);
                }
            }
        }

        private void BuildWarnoTownAndOutposts(Transform parent)
        {
            GameObject town = new GameObject("WARNO_CrossroadsTown");
            town.transform.SetParent(parent, false);

            Material concrete = CreateMaterial("Town_Concrete", new Color(0.56f, 0.54f, 0.50f), 0.08f, 0f);
            Material brick = CreateMaterial("Town_Brick", new Color(0.52f, 0.34f, 0.28f), 0.06f, 0f);
            Material roofDark = CreateMaterial("Town_Roof", new Color(0.24f, 0.26f, 0.29f), 0.12f, 0.1f);
            Material windowMat = CreateMaterial("Town_Window", new Color(0.16f, 0.22f, 0.28f), 0.72f, 0.3f);

            // Central WARNO Urban High-Rise District (enterable/collapsible concrete Panelki blocks + parking lots)
            Vector2 cityUV = new Vector2(0.53f, 0.54f);
            Vector2[] cityOffsets =
            {
                new Vector2(-0.022f,  0.018f),
                new Vector2( 0.018f,  0.022f),
                new Vector2(-0.024f, -0.018f),
                new Vector2( 0.022f, -0.016f),
                new Vector2(-0.004f,  0.034f),
                new Vector2( 0.008f, -0.032f),
                new Vector2( 0.036f,  0.004f),
                new Vector2(-0.038f, -0.002f),
                new Vector2( 0.028f,  0.034f),
                new Vector2(-0.030f,  0.032f)
            };

            for (int i = 0; i < cityOffsets.Length; i++)
            {
                Vector3 pos = worldFoundation.GetWorldFromNormalized(cityUV + cityOffsets[i]);
                if (pos.y < worldFoundation.waterLevel + 0.5f) continue;

                bool highRise = (i % 2 == 0);
                Vector3 size = highRise ? new Vector3(16f, 18f + (i % 3) * 4f, 10f) : new Vector3(11f, 7.5f, 8.5f);
                SpawnDestructibleBuilding(town.transform, $"CityBlock_{i + 1}", pos, (i % 4) * 90f, size,
                    highRise ? concrete : brick, roofDark, windowMat, StructureCategory.Shelter, FactionId.NeutralDerelict, highRise ? 480f : 320f);
            }

            // Lakeside Town overlooking the West Coast Lake
            Vector2 lakeTownUV = new Vector2(0.25f, 0.60f);
            Vector2[] lakeOffsets =
            {
                new Vector2(0.012f,  0.015f),
                new Vector2(0.016f, -0.012f),
                new Vector2(0.028f,  0.006f),
                new Vector2(0.026f, -0.022f)
            };
            for (int i = 0; i < lakeOffsets.Length; i++)
            {
                Vector3 pos = worldFoundation.GetWorldFromNormalized(lakeTownUV + lakeOffsets[i]);
                if (pos.y < worldFoundation.waterLevel + 0.8f) continue;
                Vector3 size = (i == 0) ? new Vector3(15f, 16f, 9f) : new Vector3(10f, 5.5f, 8f);
                SpawnDestructibleBuilding(town.transform, $"LakesideBlock_{i + 1}", pos, 90f, size,
                    (i == 0) ? concrete : brick, roofDark, windowMat, StructureCategory.Shelter, FactionId.NeutralDerelict, 340f);
            }

            // Starter Bandit Camp outpost on SE road approach (destructible cover + walls!)
            Vector2 banditUV = worldFoundation.rivalMesaNormalized;
            Vector3 campCenter = worldFoundation.GetWorldFromNormalized(banditUV);
            SpawnDestructibleBuilding(town.transform, "BanditCamp_HQ", campCenter + new Vector3(0f, 0f, 12f), 0f, new Vector3(15f, 8f, 10f), concrete, roofDark, windowMat, StructureCategory.Factory, FactionId.RivalFaction, 420f);
            SpawnDestructibleBuilding(town.transform, "BanditCamp_WallW", campCenter + new Vector3(-16f, 0f, 0f), 90f, new Vector3(16f, 3.8f, 2f), brick, roofDark, windowMat, StructureCategory.DefenseWall, FactionId.RivalFaction, 260f);
            SpawnDestructibleBuilding(town.transform, "BanditCamp_WallE", campCenter + new Vector3(16f, 0f, 0f), 90f, new Vector3(16f, 3.8f, 2f), brick, roofDark, windowMat, StructureCategory.DefenseWall, FactionId.RivalFaction, 260f);

            // Home Base Starter Shelter on NW Apron
            Vector3 apronPos = worldFoundation.GetWorldFromNormalized(worldFoundation.apronNormalizedCenter);
            SpawnDestructibleBuilding(town.transform, "HomeBase_Shelter", apronPos + new Vector3(-8f, 0f, 8f), 0f, new Vector3(11f, 5.5f, 8f), concrete, roofDark, windowMat, StructureCategory.Shelter, FactionId.Player, 500f);
        }

        private static void SpawnDestructibleBuilding(
            Transform parent,
            string name,
            Vector3 groundPos,
            float yaw,
            Vector3 size,
            Material wallMat,
            Material roofMat,
            Material windowMat,
            StructureCategory category,
            FactionId faction,
            float maxHp)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, true);
            root.transform.position = groundPos;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            float wallThick = Mathf.Clamp(Mathf.Min(size.x, size.z) * 0.08f, 0.35f, 0.7f);
            float h = Mathf.Max(3.2f, size.y);
            float w = Mathf.Max(4.5f, size.x);
            float d = Mathf.Max(4.5f, size.z);
            float doorWidth = Mathf.Clamp(w * 0.28f, 2.0f, 3.2f);
            float sideWallW = Mathf.Max(0.8f, (w - doorWidth) * 0.5f);
            float segHp = Mathf.Max(45f, maxHp * 0.25f);

            // Concrete floor slab
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(root.transform, false);
            floor.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            floor.transform.localScale = new Vector3(w, 0.25f, d);
            floor.GetComponent<Renderer>().sharedMaterial = roofMat;

            // Enterable, individually collapsible wall & roof segments
            SpawnBuildingSegment(root.transform, $"{name}_WallBack", new Vector3(0f, h * 0.5f, -d * 0.5f + wallThick * 0.5f), new Vector3(w, h, wallThick), wallMat, category, faction, segHp);
            SpawnBuildingSegment(root.transform, $"{name}_WallLeft", new Vector3(-w * 0.5f + wallThick * 0.5f, h * 0.5f, 0f), new Vector3(wallThick, h, d - wallThick * 2f), wallMat, category, faction, segHp);
            SpawnBuildingSegment(root.transform, $"{name}_WallRight", new Vector3(w * 0.5f - wallThick * 0.5f, h * 0.5f, 0f), new Vector3(wallThick, h, d - wallThick * 2f), wallMat, category, faction, segHp);

            // Front wall split with open doorway so units & players can enter
            float frontZ = d * 0.5f - wallThick * 0.5f;
            SpawnBuildingSegment(root.transform, $"{name}_FrontL", new Vector3(-w * 0.5f + sideWallW * 0.5f, h * 0.5f, frontZ), new Vector3(sideWallW, h, wallThick), wallMat, category, faction, segHp);
            SpawnBuildingSegment(root.transform, $"{name}_FrontR", new Vector3(w * 0.5f - sideWallW * 0.5f, h * 0.5f, frontZ), new Vector3(sideWallW, h, wallThick), wallMat, category, faction, segHp);
            float lintelH = Mathf.Max(0.7f, h - 2.6f);
            SpawnBuildingSegment(root.transform, $"{name}_Lintel", new Vector3(0f, h - lintelH * 0.5f, frontZ), new Vector3(doorWidth, lintelH, wallThick), wallMat, category, faction, segHp * 0.7f);

            // Collapsible roof slab
            SpawnBuildingSegment(root.transform, $"{name}_Roof", new Vector3(0f, h + 0.2f, 0f), new Vector3(w + 0.4f, 0.4f, d + 0.4f), roofMat, category, faction, segHp);
        }

        private static void SpawnBuildingSegment(
            Transform parent,
            string segName,
            Vector3 localPos,
            Vector3 localScale,
            Material mat,
            StructureCategory category,
            FactionId faction,
            float hp)
        {
            GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            seg.name = segName;
            seg.transform.SetParent(parent, false);
            seg.transform.localPosition = localPos;
            seg.transform.localScale = localScale;
            seg.GetComponent<Renderer>().sharedMaterial = mat;

            StructureBridge bridge = seg.AddComponent<StructureBridge>();
            bridge.useFallbackTint = true;
            bridge.Initialize(new StructureRecord
            {
                StructureId = segName,
                Category = category,
                Tier = TechTier.Tier1_BronzeSalvage,
                Position = new Vector3Data(seg.transform.position.x, seg.transform.position.y, seg.transform.position.z),
                RotationY = seg.transform.eulerAngles.y,
                HalfExtents = new Vector3Data(localScale.x * 0.5f, localScale.y * 0.5f, localScale.z * 0.5f),
                CurrentHp = hp,
                MaxHp = hp,
                DamageState = DamageState.Intact,
                IsCover = true,
                Faction = faction,
                IsDerelict = faction == FactionId.NeutralDerelict
            });
        }

        private void BuildHedgerowsAndForestBelts(Transform parent)
        {
            GameObject group = new GameObject("WARNO_Hedgerows");
            group.transform.SetParent(parent, false);

            Material hedgeMat = CreateMaterial("Hedge_Olive", new Color(0.20f, 0.28f, 0.16f), 0.03f, 0f);
            // Field hedgerow lines dividing sectors like WARNO agricultural bocage
            Vector2[][] hedges =
            {
                new[] { new Vector2(0.32f, 0.72f), new Vector2(0.42f, 0.62f) },
                new[] { new Vector2(0.36f, 0.44f), new Vector2(0.46f, 0.36f) },
                new[] { new Vector2(0.58f, 0.60f), new Vector2(0.70f, 0.64f) },
                new[] { new Vector2(0.58f, 0.40f), new Vector2(0.70f, 0.38f) }
            };

            for (int h = 0; h < hedges.Length; h++)
            {
                for (int s = 0; s < 10; s++)
                {
                    float t = s / 9f;
                    Vector3 p = worldFoundation.GetWorldFromNormalized(Vector2.Lerp(hedges[h][0], hedges[h][1], t));
                    if (p.y < worldFoundation.waterLevel + 1f) continue;

                    GameObject bush = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    bush.transform.SetParent(group.transform, true);
                    bush.transform.position = p + Vector3.up * 1.1f;
                    bush.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 45f), 0f);
                    bush.transform.localScale = new Vector3(Random.Range(4.5f, 7.5f), Random.Range(2.4f, 3.6f), Random.Range(3.2f, 4.8f));
                    bush.GetComponent<Renderer>().sharedMaterial = hedgeMat;
                    DestroyCollider(bush);
                }
            }
        }

        private void ScatterRuinsAndLandmarks(Transform parent)
        {
            GameObject group = new GameObject("RuinsAndMarkers");
            group.transform.SetParent(parent, false);

            Material concreteMat = CreateMaterial("Ruin_Concrete", new Color(0.50f, 0.48f, 0.44f), 0.05f, 0f);
            Material hazardMat = CreateMaterial("Marker_Hazard", new Color(0.84f, 0.58f, 0.16f), 0.25f, 0.1f);

            // Guide road pylons stretching from NW Settler Apron toward Rival Mesa
            for (int i = 0; i < 10; i++)
            {
                float t = Mathf.Lerp(0.08f, 0.92f, i / 9f);
                Vector2 uv = Vector2.Lerp(worldFoundation.apronNormalizedCenter, worldFoundation.rivalMesaNormalized, t);
                Vector3 pos = worldFoundation.GetWorldFromNormalized(uv);
                if (pos.y < worldFoundation.waterLevel + 0.5f) continue;

                GameObject pylon = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pylon.name = "RoadMarker_" + i;
                pylon.transform.SetParent(group.transform, true);
                pylon.transform.position = pos + Vector3.up * 2.2f;
                pylon.transform.localScale = new Vector3(0.75f, 4.4f, 0.75f);
                pylon.GetComponent<Renderer>().sharedMaterial = hazardMat;
            }

            // Broken overpass pillars near sector center
            Vector2[] ruinUVs =
            {
                new Vector2(0.45f, 0.58f),
                new Vector2(0.48f, 0.55f),
                new Vector2(0.52f, 0.52f),
                new Vector2(0.56f, 0.49f),
                new Vector2(0.32f, 0.62f),
                new Vector2(0.66f, 0.68f),
                new Vector2(0.28f, 0.34f)
            };

            for (int i = 0; i < ruinUVs.Length; i++)
            {
                Vector3 pos = worldFoundation.GetWorldFromNormalized(ruinUVs[i]);
                if (pos.y < worldFoundation.waterLevel) continue;

                float ph = Random.Range(7f, 15f);
                GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pillar.name = "RuinPillar_" + i;
                pillar.transform.SetParent(group.transform, true);
                pillar.transform.position = pos + Vector3.up * (ph * 0.45f);
                pillar.transform.rotation = Quaternion.Euler(Random.Range(-6f, 6f), Random.Range(0f, 360f), Random.Range(-6f, 6f));
                pillar.transform.localScale = new Vector3(2.8f, ph, 2.2f);
                pillar.GetComponent<Renderer>().sharedMaterial = concreteMat;
            }
        }

        private void SpawnResourceDepositsAndLoot(Transform parent)
        {
            GameObject group = new GameObject("ResourceDeposits");
            group.transform.SetParent(parent, false);

            Vector2 apron = worldFoundation.apronNormalizedCenter;

            // Starter deposits right outside the NW Settler Apron for instant gameplay!
            SpawnDeposit(group.transform, apron + new Vector2(0.025f, -0.02f), "Apron Scrap Wreck", ResourceType.ScrapMetal, DepositVisualKind.ScrapPile, 180, false, 0);
            SpawnDeposit(group.transform, apron + new Vector2(-0.028f, -0.015f), "Reserve Fuel Drums", ResourceType.Fuel, DepositVisualKind.FuelSiloCluster, 120, false, 0);
            SpawnDeposit(group.transform, apron + new Vector2(0.018f, 0.028f), "Emergency Ration Cache", ResourceType.Food, DepositVisualKind.FoodSupplyCache, 100, true, 120);

            // Spread deposits across the 2000m sector
            ScatterDepositType(group.transform, 10, "Scrap Hull Pile", ResourceType.ScrapMetal, DepositVisualKind.ScrapPile, 160, false, 0);
            ScatterDepositType(group.transform, 7, "Fuel Tanker Cluster", ResourceType.Fuel, DepositVisualKind.FuelSiloCluster, 120, false, 0);
            ScatterDepositType(group.transform, 7, "Hydroponic Crate", ResourceType.Food, DepositVisualKind.FoodSupplyCache, 95, false, 0);
            ScatterDepositType(group.transform, 6, "Alloy Ore Vein", ResourceType.Alloy, DepositVisualKind.AlloyOreVein, 100, false, 0);
            ScatterDepositType(group.transform, 5, "Comms Relay Wreck", ResourceType.Electronics, DepositVisualKind.ElectronicsRelayWreck, 70, true, 180);
            ScatterDepositType(group.transform, 4, "First-Wave Relic Pod", ResourceType.FirstWaveTech, DepositVisualKind.FirstWaveRelicPod, 18, true, 350);
            ScatterDepositType(group.transform, 6, "Supply Loot Cache", ResourceType.Credits, DepositVisualKind.LootCrateCache, 220, true, 150);
        }

        private void ScatterDepositType(
            Transform parent,
            int count,
            string baseName,
            ResourceType type,
            DepositVisualKind visual,
            int amount,
            bool isLoot,
            int bonusCr)
        {
            for (int i = 0; i < count; i++)
            {
                for (int tries = 0; tries < 12; tries++)
                {
                    Vector2 uv = new Vector2(Random.Range(0.10f, 0.90f), Random.Range(0.10f, 0.90f));
                    if (Vector2.Distance(uv, worldFoundation.apronNormalizedCenter) < 0.055f) continue;

                    Vector3 p = worldFoundation.GetWorldFromNormalized(uv);
                    if (p.y < worldFoundation.waterLevel + 1.5f) continue;

                    SpawnDeposit(parent, uv, baseName + " " + (i + 1), type, visual, amount, isLoot, bonusCr);
                    break;
                }
            }
        }

        private void SpawnDeposit(
            Transform parent,
            Vector2 uv,
            string displayName,
            ResourceType type,
            DepositVisualKind visual,
            int amount,
            bool isLoot,
            int bonusCr)
        {
            Vector3 pos = worldFoundation.GetWorldFromNormalized(uv);
            GameObject go = new GameObject("Deposit_" + type + "_" + displayName.Replace(' ', '_'));
            go.transform.SetParent(parent, true);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            SphereCollider clickCol = go.AddComponent<SphereCollider>();
            clickCol.center = new Vector3(0f, 1.5f, 0f);
            clickCol.radius = 3.2f;

            ResourceDepositNode node = go.AddComponent<ResourceDepositNode>();
            node.displayName = displayName;
            node.resourceType = type;
            node.visualKind = visual;
            node.maxAmount = amount;
            node.remainingAmount = amount;
            node.isLootCache = isLoot;
            node.bonusCredits = bonusCr;

            Color accent = ResourceDepositNode.GetResourceColor(type);
            Material accentMat = CreateMaterial("Dep_" + type, accent, 0.35f, type == ResourceType.Alloy ? 0.55f : 0.15f);
            Material darkMat = CreateMaterial("Dep_MetalDark", new Color(0.26f, 0.27f, 0.29f), 0.3f, 0.45f);

            switch (visual)
            {
                case DepositVisualKind.FuelSiloCluster:
                    BuildCylinder(go.transform, new Vector3(-0.9f, 1.4f, 0f), new Vector3(1.1f, 1.4f, 1.1f), accentMat);
                    BuildCylinder(go.transform, new Vector3(0.9f, 1.1f, 0.6f), new Vector3(0.9f, 1.1f, 0.9f), darkMat);
                    BuildCylinder(go.transform, new Vector3(0.2f, 1.0f, -0.9f), new Vector3(0.8f, 1.0f, 0.8f), accentMat);
                    break;
                case DepositVisualKind.FirstWaveRelicPod:
                    BuildBox(go.transform, new Vector3(0f, 0.3f, 0f), new Vector3(3.4f, 0.6f, 3.4f), darkMat);
                    BuildCylinder(go.transform, new Vector3(0f, 1.9f, 0f), new Vector3(1.25f, 1.7f, 1.25f), accentMat);
                    BuildBox(go.transform, new Vector3(0f, 4.4f, 0f), new Vector3(0.25f, 2.2f, 0.25f), accentMat);
                    break;
                case DepositVisualKind.ElectronicsRelayWreck:
                    BuildBox(go.transform, new Vector3(0f, 1.1f, 0f), new Vector3(2.4f, 2.2f, 1.6f), darkMat);
                    BuildBox(go.transform, new Vector3(0.6f, 3.2f, 0f), new Vector3(0.22f, 3.2f, 0.22f), accentMat);
                    BuildBox(go.transform, new Vector3(-0.8f, 0.6f, 0.9f), new Vector3(1.4f, 1.2f, 1.2f), accentMat);
                    break;
                case DepositVisualKind.AlloyOreVein:
                    BuildBox(go.transform, new Vector3(0f, 1.1f, 0f), new Vector3(3.2f, 2.2f, 2.6f), darkMat, new Vector3(10f, 20f, -8f));
                    BuildBox(go.transform, new Vector3(1.2f, 1.6f, 0.4f), new Vector3(1.6f, 2.6f, 1.4f), accentMat, new Vector3(-12f, 35f, 15f));
                    break;
                case DepositVisualKind.FoodSupplyCache:
                case DepositVisualKind.LootCrateCache:
                    BuildBox(go.transform, new Vector3(-0.7f, 0.65f, 0f), new Vector3(1.4f, 1.3f, 1.4f), accentMat);
                    BuildBox(go.transform, new Vector3(0.8f, 0.55f, 0.5f), new Vector3(1.2f, 1.1f, 1.2f), darkMat);
                    BuildBox(go.transform, new Vector3(0.1f, 1.65f, -0.3f), new Vector3(1.0f, 0.8f, 1.0f), accentMat);
                    break;
                case DepositVisualKind.ScrapPile:
                default:
                    BuildBox(go.transform, new Vector3(0f, 0.8f, 0f), new Vector3(3.6f, 1.6f, 2.6f), darkMat, new Vector3(8f, 14f, 5f));
                    BuildBox(go.transform, new Vector3(0.9f, 1.4f, -0.5f), new Vector3(2.1f, 1.2f, 1.8f), accentMat, new Vector3(-14f, 40f, 10f));
                    break;
            }
        }

        private bool IsInsideKeepoutZone(Vector2 uv)
        {
            if (Vector2.Distance(uv, worldFoundation.apronNormalizedCenter) < 0.068f) return true;
            if (Vector2.Distance(uv, worldFoundation.rivalMesaNormalized) < 0.055f) return true;
            if (Vector2.Distance(uv, new Vector2(0.49f, 0.51f)) < 0.058f) return true;
            return false;
        }

        private static void BuildBox(Transform parent, Vector3 localPos, Vector3 scale, Material mat, Vector3 euler = default)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = localPos;
            g.transform.localRotation = Quaternion.Euler(euler);
            g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = mat;
            DestroyCollider(g);
        }

        private static void BuildCylinder(Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = localPos;
            g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = mat;
            DestroyCollider(g);
        }

        private static void DestroyCollider(GameObject go)
        {
            Collider c = go.GetComponent<Collider>();
            if (c == null) return;
            if (Application.isPlaying) Destroy(c);
            else DestroyImmediate(c);
        }

        private Material CreateMaterial(string name, Color color, float smoothness, float metallic, bool transparent = false)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            Material mat = new Material(shader);
            mat.name = name;
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

            if (transparent)
            {
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = 3000;
            }

            _createdMaterials.Add(mat);
            return mat;
        }
    }
}

