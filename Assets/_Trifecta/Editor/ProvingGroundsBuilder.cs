using System.IO;
using Trifecta.Core.Data;
using Trifecta.Runtime.AI;
using Trifecta.Runtime.Player;
using Trifecta.Runtime.Vehicles;
using Trifecta.Runtime.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Trifecta.Editor
{
    /// <summary>
    /// One-click scene builder creating TRIFECTA's playable Phase 1 "Proving Grounds" sandbox:
    /// - 512x512m coastal wasteland heightmap terrain + ocean plane
    /// - Tier 1 survivor camp pad
    /// - Derelict hotwireable SCRAP-STRIDER mech
    /// - Destructible cover barriers, multi-segment bunker wall, resource nodes & sealed bunker tunnel
    /// - Hostile Legion scout drones firing telegraphed plasma bolts
    /// - Seamless Scavenger (FPS/TPS) <-> Mech <-> RTS Overhead controller
    /// </summary>
    public static class ProvingGroundsBuilder
    {
        private const string ContentRoot = "Assets/_Trifecta/Content";
        private const string TexturesDir = ContentRoot + "/Textures";
        private const string MaterialsDir = ContentRoot + "/Materials";
        private const string ScenesDir = "Assets/_Trifecta/Scenes";
        private const string ScenePath = ScenesDir + "/ProvingGrounds.unity";
        private const string TerrainAssetPath = ContentRoot + "/ProvingGrounds_Terrain.asset";

        [MenuItem("Trifecta/Build Proving Grounds Scene")]
        public static void BuildProvingGrounds()
        {
            EnsureFolder("Assets/_Trifecta");
            EnsureFolder(ContentRoot);
            EnsureFolder(TexturesDir);
            EnsureFolder(MaterialsDir);
            EnsureFolder(ScenesDir);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Lighting & atmosphere (modern dusty wasteland sun)
            SetupLighting();

            // Shared URP materials
            Material campMat = CreateLitMaterial("Mat_CampSteel", new Color(0.36f, 0.39f, 0.42f), 0.35f, 0.45f);
            Material rustMat = CreateLitMaterial("Mat_RustSalvage", new Color(0.58f, 0.31f, 0.18f), 0.25f, 0.35f);
            Material coverMat = CreateLitMaterial("Mat_ConcreteCover", new Color(0.56f, 0.54f, 0.50f), 0.05f, 0.20f);
            Material bunkerMat = CreateLitMaterial("Mat_BunkerWall", new Color(0.32f, 0.34f, 0.36f), 0.20f, 0.30f);
            Material sealMat = CreateLitMaterial("Mat_TunnelSeal", new Color(0.86f, 0.62f, 0.16f), 0.35f, 0.40f, new Color(0.55f, 0.30f, 0.04f));
            Material nodeMat = CreateLitMaterial("Mat_AlloyNode", new Color(0.22f, 0.62f, 0.72f), 0.55f, 0.50f, new Color(0.06f, 0.28f, 0.36f));
            Material waterMat = CreateLitMaterial("Mat_OceanWater", new Color(0.09f, 0.28f, 0.36f), 0.15f, 0.85f);
            Material mechBodyMat = CreateLitMaterial("Mat_MechBody", new Color(0.28f, 0.32f, 0.34f), 0.65f, 0.50f);
            Material mechAccentMat = CreateLitMaterial("Mat_MechAccent", new Color(0.88f, 0.48f, 0.14f), 0.35f, 0.48f);
            Material thrusterMat = CreateLitMaterial("Mat_ThrusterCyan", new Color(0.18f, 0.78f, 1.0f), 0.1f, 0.9f, new Color(0.18f, 0.78f, 1.0f) * 1.4f);
            Material droneMat = CreateLitMaterial("Mat_LegionDrone", new Color(0.16f, 0.15f, 0.18f), 0.75f, 0.65f);
            Material droneEyeMat = CreateLitMaterial("Mat_LegionEye", new Color(1.0f, 0.20f, 0.10f), 0.1f, 0.9f, new Color(1.0f, 0.20f, 0.10f) * 2.2f);
            Material playerMat = CreateLitMaterial("Mat_ScavengerSuit", new Color(0.24f, 0.44f, 0.32f), 0.1f, 0.35f);

            // Heightmap terrain + water plane
            Terrain terrain = CreateCoastalTerrain();
            CreateWaterPlane(waterMat, 7.2f);

            // World folders
            GameObject campRoot = new GameObject("Tier1_SurvivorCamp");
            GameObject combatRoot = new GameObject("Destructible_CombatYard");
            GameObject nodesRoot = new GameObject("ResourceNodes");
            GameObject enemiesRoot = new GameObject("HostileUnits");

            // 1. Tier 1 Survivor Camp pad (near coast, facing canyon combat yard along +Z)
            Vector3 campCenter = OnTerrain(terrain, 220f, 195f);
            BuildStarterCamp(terrain, campRoot.transform, campCenter, campMat, rustMat, thrusterMat);

            // 2. Derelict SCRAP-STRIDER Mech parked right ahead of camp
            Vector3 mechPos = OnTerrain(terrain, 232f, 212f);
            MechRig mech = BuildScrapStriderMech(mechPos, mechBodyMat, mechAccentMat, thrusterMat);

            // 3. Tactical destructible cover lane + multi-segment bunker wall
            BuildCombatYard(terrain, combatRoot.transform, coverMat, bunkerMat, sealMat);

            // 4. Resource nodes for unconventional mining/demolition
            SpawnResourceNode(terrain, nodesRoot.transform, "AlloyNode_West", 206f, 238f, ResourceType.Alloy, 25, nodeMat);
            SpawnResourceNode(terrain, nodesRoot.transform, "ScrapNode_East", 268f, 228f, ResourceType.ScrapMetal, 30, rustMat);
            SpawnResourceNode(terrain, nodesRoot.transform, "AlloyNode_Bunker", 252f, 286f, ResourceType.Alloy, 35, nodeMat);

            // 5. Two hostile Legion Scout Drones in the canyon yard
            SpawnLegionDrone(terrain, enemiesRoot.transform, "LegionDrone_Alpha", 232f, 272f, 4.2f, droneMat, droneEyeMat);
            SpawnLegionDrone(terrain, enemiesRoot.transform, "LegionDrone_Bravo", 258f, 264f, 5.2f, droneMat, droneEyeMat);

            // 6. Player Scavenger + Camera + Unified Controller
            Vector3 spawnPos = OnTerrain(terrain, 226f, 202f) + Vector3.up * 1.1f;
            GameObject player = BuildPlayerScavenger(spawnPos, playerMat);
            Camera mainCam = BuildMainCamera(spawnPos + new Vector3(0f, 2f, -5f));

            GameObject controllerGo = new GameObject("TrifectaGameController");
            TrifectaGameController controller = controllerGo.AddComponent<TrifectaGameController>();
            controller.ScavengerRoot = player;
            controller.ScavengerController = player.GetComponent<CharacterController>();
            controller.ScavengerCameraAnchor = player.transform.Find("HeadAnchor");
            Transform bodyMesh = player.transform.Find("BodyMesh");
            if (bodyMesh != null) controller.ScavengerMesh = bodyMesh.gameObject;
            controller.Inventory = player.GetComponent<TrifectaInventory>();
            controller.ActiveMech = mech;
            controller.MainCamera = mainCam;

            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();

            Selection.activeGameObject = mech.gameObject;
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath));
            Debug.Log("TRIFECTA Proving Grounds built and saved to " + ScenePath + ". Press Play to test!");
        }

        private static void SetupLighting()
        {
            GameObject sunGo = new GameObject("Directional Light");
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.93f, 0.80f);
            sun.intensity = 1.6f;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(42f, -32f, 0f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.65f, 0.78f);
            RenderSettings.ambientEquatorColor = new Color(0.50f, 0.45f, 0.39f);
            RenderSettings.ambientGroundColor = new Color(0.24f, 0.21f, 0.18f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.68f, 0.65f, 0.58f);
            RenderSettings.fogDensity = 0.0022f;
        }

        private static Terrain CreateCoastalTerrain()
        {
            int res = 257;
            float sizeX = 512f;
            float sizeY = 60f;
            float sizeZ = 512f;

            TerrainData data = new TerrainData();
            data.heightmapResolution = res;
            data.size = new Vector3(sizeX, sizeY, sizeZ);

            float[,] heights = new float[res, res];
            for (int z = 0; z < res; z++)
            {
                float wz = (z / (float)(res - 1)) * sizeZ;
                for (int x = 0; x < res; x++)
                {
                    float wx = (x / (float)(res - 1)) * sizeX;

                    // Base undulating wasteland terrain
                    float n1 = Mathf.PerlinNoise(wx * 0.012f + 10f, wz * 0.012f + 10f);
                    float n2 = Mathf.PerlinNoise(wx * 0.035f + 50f, wz * 0.035f + 50f) * 0.28f;
                    float h = 0.18f + (n1 * 0.16f + n2 * 0.08f);

                    // Slope down into ocean on the south edge (low Z)
                    if (wz < 170f)
                    {
                        float shoreT = Mathf.Clamp01((wz - 90f) / 80f);
                        h = Mathf.Lerp(0.04f, h, shoreT);
                    }

                    // Flatten Tier 1 survivor camp & combat yard slightly for clean footing
                    float dCamp = Vector2.Distance(new Vector2(wx, wz), new Vector2(226f, 204f));
                    if (dCamp < 44f)
                    {
                        float t = Mathf.SmoothStep(0f, 1f, dCamp / 44f);
                        h = Mathf.Lerp(0.20f, h, t);
                    }

                    float dYard = Vector2.Distance(new Vector2(wx, wz), new Vector2(240f, 255f));
                    if (dYard < 52f)
                    {
                        float t = Mathf.SmoothStep(0f, 1f, dYard / 52f);
                        h = Mathf.Lerp(0.20f, h, t);
                    }

                    // Flanking canyon ridges (left and right of the combat yard)
                    float ridgeWest = Mathf.Clamp01(1f - Mathf.Abs(wx - 172f) / 26f) * Mathf.Clamp01(1f - Mathf.Abs(wz - 265f) / 80f);
                    float ridgeEast = Mathf.Clamp01(1f - Mathf.Abs(wx - 310f) / 26f) * Mathf.Clamp01(1f - Mathf.Abs(wz - 265f) / 80f);
                    h += (ridgeWest + ridgeEast) * 0.24f;

                    // Bunker mesa on north end of combat yard
                    float dMesa = Vector2.Distance(new Vector2(wx, wz), new Vector2(240f, 326f));
                    if (dMesa < 46f)
                    {
                        float t = Mathf.SmoothStep(0f, 1f, dMesa / 46f);
                        h = Mathf.Lerp(0.56f, h, t);
                    }

                    heights[z, x] = Mathf.Clamp01(h);
                }
            }
            data.SetHeights(0, 0, heights);

            // Generate 2 crisp procedural terrain textures (sand/dust & dark rock) so speed & depth read clearly
            Texture2D sandTex = CreateNoiseTexture(TexturesDir + "/terrain_dust.png", new Color(0.54f, 0.46f, 0.36f), new Color(0.41f, 0.35f, 0.28f), 14f);
            Texture2D rockTex = CreateNoiseTexture(TexturesDir + "/terrain_rock.png", new Color(0.32f, 0.31f, 0.30f), new Color(0.20f, 0.19f, 0.18f), 22f);

            TerrainLayer dustLayer = CreateTerrainLayer("Layer_WastelandDust", sandTex, 18f);
            TerrainLayer rockLayer = CreateTerrainLayer("Layer_Rock", rockTex, 22f);
            data.terrainLayers = new TerrainLayer[] { dustLayer, rockLayer };

            // Paint rock on steeper slopes and higher mesa ridges
            int alphaRes = 128;
            data.alphamapResolution = alphaRes;
            float[,,] alphas = new float[alphaRes, alphaRes, 2];
            for (int z = 0; z < alphaRes; z++)
            {
                for (int x = 0; x < alphaRes; x++)
                {
                    float nx = x / (float)(alphaRes - 1);
                    float nz = z / (float)(alphaRes - 1);
                    float steep = data.GetSteepness(nx, nz);
                    float rockWeight = Mathf.Clamp01((steep - 16f) / 18f);
                    alphas[z, x, 0] = 1f - rockWeight;
                    alphas[z, x, 1] = rockWeight;
                }
            }
            data.SetAlphamaps(0, 0, alphas);

            if (AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainAssetPath) != null)
            {
                AssetDatabase.DeleteAsset(TerrainAssetPath);
            }
            AssetDatabase.CreateAsset(data, TerrainAssetPath);

            GameObject terrainGo = Terrain.CreateTerrainGameObject(data);
            terrainGo.name = "ProvingGrounds_Terrain";
            terrainGo.transform.position = Vector3.zero;
            return terrainGo.GetComponent<Terrain>();
        }

        private static void CreateWaterPlane(Material waterMat, float waterHeight)
        {
            GameObject water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "CoastalOcean";
            water.transform.position = new Vector3(256f, waterHeight, 95f);
            water.transform.localScale = new Vector3(60f, 1f, 24f);
            Collider c = water.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
            water.GetComponent<Renderer>().sharedMaterial = waterMat;
        }

        private static void BuildStarterCamp(Terrain terrain, Transform parent, Vector3 center, Material steelMat, Material rustMat, Material beaconMat)
        {
            // Concrete camp foundation slab
            GameObject pad = CreateBox("CampFoundation", parent, center + new Vector3(0f, 0.1f, 0f), new Vector3(18f, 0.4f, 16f), steelMat);
            pad.transform.rotation = Quaternion.identity;

            // Scrap shelter shack
            Vector3 shackBase = center + new Vector3(-5f, 0.3f, -2f);
            CreateBox("CampShelter_Main", parent, shackBase + new Vector3(0f, 1.8f, 0f), new Vector3(6.5f, 3.6f, 5.2f), rustMat);
            CreateBox("CampShelter_Roof", parent, shackBase + new Vector3(0f, 3.75f, 0f), new Vector3(7.2f, 0.35f, 5.8f), steelMat);

            // Beacon tower (landmark so you can spot camp from RTS & across the canyon)
            Vector3 towerBase = center + new Vector3(5.5f, 0.3f, -4.5f);
            CreateBox("CampBeacon_Pole", parent, towerBase + new Vector3(0f, 4.5f, 0f), new Vector3(0.55f, 9f, 0.55f), steelMat);
            GameObject glow = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            glow.name = "CampBeacon_Light";
            glow.transform.SetParent(parent);
            glow.transform.position = towerBase + new Vector3(0f, 9.2f, 0f);
            glow.transform.localScale = Vector3.one * 1.15f;
            glow.GetComponent<Renderer>().sharedMaterial = beaconMat;

            // Starter supply crate
            CreateBox("CampSupplyCrate", parent, center + new Vector3(2f, 0.9f, -1f), new Vector3(1.8f, 1.2f, 1.4f), rustMat);
        }

        private static MechRig BuildScrapStriderMech(Vector3 pos, Material bodyMat, Material accentMat, Material thrusterMat)
        {
            GameObject root = new GameObject("SCRAP-STRIDER");
            root.transform.position = pos;

            CharacterController cc = root.AddComponent<CharacterController>();
            cc.height = 5.4f;
            cc.radius = 1.6f;
            cc.center = new Vector3(0f, 2.7f, 0f);

            // Visual articulated greybox mech silhouette (Armored Core industrial feel)
            CreateChildBox("Leg_L", root.transform, new Vector3(-1.0f, 1.3f, 0f), new Vector3(0.85f, 2.6f, 1.0f), bodyMat);
            CreateChildBox("Leg_R", root.transform, new Vector3(1.0f, 1.3f, 0f), new Vector3(0.85f, 2.6f, 1.0f), bodyMat);
            CreateChildBox("Pelvis", root.transform, new Vector3(0f, 2.55f, 0f), new Vector3(2.4f, 0.65f, 1.5f), accentMat);
            CreateChildBox("CoreTorso", root.transform, new Vector3(0f, 3.85f, 0.1f), new Vector3(2.5f, 2.0f, 2.0f), bodyMat);
            CreateChildBox("HeadSensor", root.transform, new Vector3(0f, 5.15f, 0.2f), new Vector3(1.0f, 0.65f, 1.1f), accentMat);
            CreateChildBox("Shoulder_L", root.transform, new Vector3(-1.9f, 4.4f, 0f), new Vector3(1.2f, 1.2f, 1.6f), accentMat);
            CreateChildBox("Shoulder_R", root.transform, new Vector3(1.9f, 4.4f, 0f), new Vector3(1.2f, 1.2f, 1.6f), accentMat);
            CreateChildBox("Autocannon_L", root.transform, new Vector3(-2.1f, 3.4f, 1.2f), new Vector3(0.55f, 0.6f, 2.8f), bodyMat);
            CreateChildBox("BunkerBuster_R", root.transform, new Vector3(2.1f, 3.4f, 1.2f), new Vector3(0.75f, 0.85f, 2.5f), accentMat);

            GameObject thrusters = new GameObject("Thrusters");
            thrusters.transform.SetParent(root.transform, false);
            CreateChildBox("BoostNozzle_L", thrusters.transform, new Vector3(-0.85f, 3.7f, -1.15f), new Vector3(0.5f, 0.7f, 0.45f), thrusterMat);
            CreateChildBox("BoostNozzle_R", thrusters.transform, new Vector3(0.85f, 3.7f, -1.15f), new Vector3(0.5f, 0.7f, 0.45f), thrusterMat);

            GameObject cockpit = new GameObject("CockpitAnchor");
            cockpit.transform.SetParent(root.transform, false);
            cockpit.transform.localPosition = new Vector3(0f, 4.7f, 0.7f);

            MechRig rig = root.AddComponent<MechRig>();
            rig.CockpitAnchor = cockpit.transform;
            return rig;
        }

        private static void BuildCombatYard(Terrain terrain, Transform parent, Material coverMat, Material bunkerMat, Material sealMat)
        {
            // Cover barriers staggered across the mech combat canyon
            SpawnDestructible(terrain, parent, "CoverBarrier_NearLeft", 224f, 232f, new Vector3(6.5f, 3.2f, 1.4f), 0f, coverMat, StructureCategory.CoverBarrier, 120f, 4f, true, false, ResourceType.ScrapMetal, 15);
            SpawnDestructible(terrain, parent, "CoverBarrier_NearRight", 244f, 236f, new Vector3(6.5f, 3.2f, 1.4f), -12f, coverMat, StructureCategory.CoverBarrier, 120f, 4f, true, false, ResourceType.ScrapMetal, 15);
            SpawnDestructible(terrain, parent, "CoverBarrier_MidCenter", 236f, 250f, new Vector3(8.5f, 3.8f, 1.6f), 6f, coverMat, StructureCategory.CoverBarrier, 150f, 5f, true, false, ResourceType.ScrapMetal, 20);
            SpawnDestructible(terrain, parent, "CoverBarrier_FlankEast", 256f, 248f, new Vector3(6.0f, 3.2f, 1.4f), -25f, coverMat, StructureCategory.CoverBarrier, 120f, 4f, true, false, ResourceType.ScrapMetal, 15);

            // Multi-segment destructible bunker wall (shoot holes in one segment to flank!)
            for (int i = -1; i <= 1; i++)
            {
                SpawnDestructible(
                    terrain,
                    parent,
                    "BunkerWall_Seg" + (i + 2),
                    240f + i * 5.2f,
                    264f,
                    new Vector3(5.0f, 5.2f, 1.8f),
                    0f,
                    bunkerMat,
                    StructureCategory.DefenseWall,
                    180f,
                    6f,
                    true,
                    false,
                    ResourceType.ScrapMetal,
                    22);
            }

            // Sealed Bunker Tunnel Entrance embedded against the north mesa
            Vector3 tunnelBase = OnTerrain(terrain, 240f, 294f);
            CreateBox("TunnelFrame_Left", parent, tunnelBase + new Vector3(-4.2f, 3.2f, 0f), new Vector3(2.2f, 6.4f, 7.5f), bunkerMat);
            CreateBox("TunnelFrame_Right", parent, tunnelBase + new Vector3(4.2f, 3.2f, 0f), new Vector3(2.2f, 6.4f, 7.5f), bunkerMat);
            CreateBox("TunnelFrame_Roof", parent, tunnelBase + new Vector3(0f, 6.4f, 0f), new Vector3(10.6f, 1.6f, 7.5f), bunkerMat);
            CreateBox("TunnelInterior_Back", parent, tunnelBase + new Vector3(0f, 3.2f, 3.4f), new Vector3(6.2f, 6.0f, 0.8f), bunkerMat);

            // Destructible seal blocking the tunnel — weak to Bunker-Buster (RMB)!
            GameObject seal = CreateBox("BunkerTunnel_Seal", parent, tunnelBase + new Vector3(0f, 2.8f, -2.5f), new Vector3(6.2f, 5.6f, 1.2f), sealMat);
            DestructibleTarget sealDt = seal.AddComponent<DestructibleTarget>();
            sealDt.DisplayLabel = "Bunker Tunnel Seal";
            sealDt.Category = StructureCategory.BunkerTunnelSeal;
            sealDt.MaxHp = 240f;
            sealDt.ArmorThreshold = 8f;
            sealDt.IsCover = true;
            sealDt.IsTunnelSeal = true;
            sealDt.PrimarySalvageType = ResourceType.Alloy;
            sealDt.BaseSalvageOnDestroy = 40;
            sealDt.IntactColor = new Color(0.86f, 0.62f, 0.16f);

            // Reward cache sitting inside the sealed bunker tunnel
            SalvagePickup.Spawn(tunnelBase + new Vector3(0f, 0.4f, 0.8f), ResourceType.FirstWaveTech, 25);
        }

        private static void SpawnDestructible(
            Terrain terrain,
            Transform parent,
            string name,
            float wx,
            float wz,
            Vector3 size,
            float rotY,
            Material mat,
            StructureCategory category,
            float maxHp,
            float armor,
            bool isCover,
            bool isTunnelSeal,
            ResourceType salvageType,
            int salvageAmount)
        {
            Vector3 pos = OnTerrain(terrain, wx, wz) + Vector3.up * (size.y * 0.5f - 0.1f);
            GameObject go = CreateBox(name, parent, pos, size, mat);
            go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
            DestructibleTarget dt = go.AddComponent<DestructibleTarget>();
            dt.DisplayLabel = name.Replace("_", " ");
            dt.Category = category;
            dt.MaxHp = maxHp;
            dt.ArmorThreshold = armor;
            dt.IsCover = isCover;
            dt.IsTunnelSeal = isTunnelSeal;
            dt.PrimarySalvageType = salvageType;
            dt.BaseSalvageOnDestroy = salvageAmount;
            dt.IntactColor = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.gray;
        }

        private static void SpawnResourceNode(Terrain terrain, Transform parent, string name, float wx, float wz, ResourceType type, int amount, Material mat)
        {
            Vector3 pos = OnTerrain(terrain, wx, wz) + Vector3.up * 1.4f;
            GameObject go = CreateBox(name, parent, pos, new Vector3(3.0f, 2.8f, 2.8f), mat);
            go.transform.rotation = Quaternion.Euler(8f, 32f, -6f);
            DestructibleTarget dt = go.AddComponent<DestructibleTarget>();
            dt.DisplayLabel = type + " Node";
            dt.Category = StructureCategory.ResourceNode;
            dt.MaxHp = 110f;
            dt.ArmorThreshold = 3f;
            dt.IsCover = true;
            dt.IsTunnelSeal = false;
            dt.PrimarySalvageType = type;
            dt.BaseSalvageOnDestroy = amount;
            dt.IntactColor = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.cyan;
        }

        private static void SpawnLegionDrone(Terrain terrain, Transform parent, string name, float wx, float wz, float hoverHeight, Material bodyMat, Material eyeMat)
        {
            Vector3 pos = OnTerrain(terrain, wx, wz) + Vector3.up * hoverHeight;
            GameObject drone = GameObject.CreatePrimitive(PrimitiveType.Cube);
            drone.name = name;
            drone.transform.SetParent(parent);
            drone.transform.position = pos;
            drone.transform.localScale = new Vector3(2.2f, 1.4f, 2.2f);
            drone.GetComponent<Renderer>().sharedMaterial = bodyMat;

            CreateChildBox("DroneEye", drone.transform, new Vector3(0f, 0f, 0.52f), new Vector3(0.6f, 0.3f, 0.15f), eyeMat);
            CreateChildBox("Wing_L", drone.transform, new Vector3(-0.78f, 0.1f, 0f), new Vector3(0.55f, 0.15f, 0.9f), bodyMat);
            CreateChildBox("Wing_R", drone.transform, new Vector3(0.78f, 0.1f, 0f), new Vector3(0.55f, 0.15f, 0.9f), bodyMat);

            HostileDummyUnit ai = drone.AddComponent<HostileDummyUnit>();
            ai.UnitLabel = name.Replace("_", " ");
        }

        private static GameObject BuildPlayerScavenger(Vector3 pos, Material suitMat)
        {
            GameObject root = new GameObject("PlayerScavenger");
            root.transform.position = pos;

            CharacterController cc = root.AddComponent<CharacterController>();
            cc.height = 1.9f;
            cc.radius = 0.45f;
            cc.center = new Vector3(0f, 0.95f, 0f);

            root.AddComponent<TrifectaInventory>();

            GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            mesh.name = "BodyMesh";
            mesh.transform.SetParent(root.transform, false);
            mesh.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            Collider col = mesh.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            mesh.GetComponent<Renderer>().sharedMaterial = suitMat;

            GameObject head = new GameObject("HeadAnchor");
            head.transform.SetParent(root.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.65f, 0f);

            return root;
        }

        private static Camera BuildMainCamera(Vector3 pos)
        {
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = pos;
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 68f;
            cam.farClipPlane = 1000f;
            camGo.AddComponent<AudioListener>();
            return cam;
        }

        private static Vector3 OnTerrain(Terrain terrain, float wx, float wz)
        {
            float y = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + terrain.transform.position.y;
            return new Vector3(wx, y, wz);
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static void CreateChildBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            Collider c = go.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private static Material CreateLitMaterial(string name, Color color, float metallic, float smoothness, Color? emission = null)
        {
            string path = MaterialsDir + "/" + name + ".mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = existing != null ? existing : new Material(shader);
            mat.shader = shader;

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }

            if (existing == null)
            {
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        private static Texture2D CreateNoiseTexture(string assetPath, Color colA, Color colB, float freq)
        {
            int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    float n = Mathf.PerlinNoise(u * freq, v * freq) * 0.7f + Mathf.PerlinNoise(u * freq * 2.5f + 7f, v * freq * 2.5f + 7f) * 0.3f;
                    tex.SetPixel(x, y, Color.Lerp(colA, colB, n));
                }
            }
            tex.Apply();

            string fullPath = Path.Combine(Directory.GetCurrentDirectory(), assetPath);
            File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static TerrainLayer CreateTerrainLayer(string name, Texture2D diffuse, float tileSize)
        {
            string path = TexturesDir + "/" + name + ".terrainlayer";
            TerrainLayer existing = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            TerrainLayer layer = existing != null ? existing : new TerrainLayer();
            layer.diffuseTexture = diffuse;
            layer.tileSize = new Vector2(tileSize, tileSize);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(layer, path);
            }
            else
            {
                EditorUtility.SetDirty(layer);
            }
            return layer;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace("\\", "/");
            string name = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }
    }
}
