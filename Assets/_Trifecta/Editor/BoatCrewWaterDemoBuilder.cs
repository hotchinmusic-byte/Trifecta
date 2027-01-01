using Trifecta.Runtime.Water;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Trifecta.Editor
{
    /// <summary>
    /// One-click scene builder creating a playable Boat Crew-style ocean testbed:
    /// - BoatCrewOcean (6-layer Gerstner Pacific swell + real-time 2D wake & shell-splash wave grid)
    /// - Greybox PT Boat with BoatCrewVesselController (multi-point buoyancy, planing, keel anti-drift, wake pads)
    /// - Floating target buoys that physically bob on both ocean swells and your boat's Kelvin wakes
    /// - Smooth orbital follow camera
    /// </summary>
    public static class BoatCrewWaterDemoBuilder
    {
        private const string ContentRoot = "Assets/_Trifecta/Content";
        private const string MaterialsDir = ContentRoot + "/Materials";
        private const string ScenesDir = "Assets/_Trifecta/Scenes";
        private const string ScenePath = ScenesDir + "/BoatCrewOceanTest.unity";
        private const string WaterMatPath = MaterialsDir + "/Mat_BoatCrewWater.mat";

        [MenuItem("Trifecta/Build Boat Crew Water Test Scene")]
        public static void BuildBoatCrewWaterDemo()
        {
            EnsureFolder("Assets/_Trifecta");
            EnsureFolder(ContentRoot);
            EnsureFolder(MaterialsDir);
            EnsureFolder(ScenesDir);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Pacific sunlight & ocean horizon fog
            SetupPacificLighting();

            // Create/load BoatCrewWater URP material
            Shader waterShader = Shader.Find("Trifecta/BoatCrewWater");
            if (waterShader == null)
            {
                Debug.LogWarning("Shader 'Trifecta/BoatCrewWater' not found yet; falling back to URP Lit. Re-run after Unity compiles shaders.");
                waterShader = Shader.Find("Universal Render Pipeline/Lit");
            }

            Material waterMat = AssetDatabase.LoadAssetAtPath<Material>(WaterMatPath);
            if (waterMat == null)
            {
                waterMat = new Material(waterShader);
                AssetDatabase.CreateAsset(waterMat, WaterMatPath);
            }
            else
            {
                waterMat.shader = waterShader;
            }

            Material hullMat = CreateSimpleMaterial("Mat_PTBoatHull", new Color(0.27f, 0.34f, 0.38f), 0.15f, 0.38f);
            Material deckMat = CreateSimpleMaterial("Mat_PTBoatDeck", new Color(0.20f, 0.25f, 0.27f), 0.10f, 0.30f);
            Material gunMat = CreateSimpleMaterial("Mat_PTBoatGuns", new Color(0.14f, 0.15f, 0.17f), 0.55f, 0.45f);
            Material buoyMat = CreateSimpleMaterial("Mat_TargetBuoy", new Color(0.92f, 0.36f, 0.12f), 0.10f, 0.40f);

            // 1. Ocean object
            GameObject oceanGo = new GameObject("BoatCrewOcean");
            BoatCrewOcean ocean = oceanGo.AddComponent<BoatCrewOcean>();
            ocean.WaterLevel = 0f;
            ocean.SeaState = 0.55f;
            ocean.WaterMaterial = waterMat;

            // 2. Playable PT Boat
            BoatCrewVesselController ptBoat = BuildGreyboxPTBoat(new Vector3(0f, 1.2f, 0f), ocean, hullMat, deckMat, gunMat);
            ocean.FollowTarget = ptBoat.transform;

            // 3. Floating marker buoys around the water so you can see wakes rock other floating objects
            GameObject buoysRoot = new GameObject("FloatingBuoys");
            Vector3[] buoyPositions =
            {
                new Vector3(14f, 1f, 22f),
                new Vector3(-16f, 1f, 30f),
                new Vector3(24f, 1f, -12f),
                new Vector3(-22f, 1f, -18f),
                new Vector3(0f, 1f, 48f)
            };
            for (int i = 0; i < buoyPositions.Length; i++)
            {
                BuildFloatingBuoy("TargetBuoy_" + (i + 1), buoysRoot.transform, buoyPositions[i], ocean, buoyMat);
            }

            // 4. Orbital chase camera
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 900f;
            cam.fieldOfView = 58f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.54f, 0.72f, 0.85f);
            camGo.AddComponent<AudioListener>();

            BoatCrewFollowCamera follow = camGo.AddComponent<BoatCrewFollowCamera>();
            follow.Target = ptBoat.transform;
            follow.Distance = 28f;
            follow.Pitch = 24f;
            camGo.transform.position = new Vector3(0f, 14f, -26f);
            camGo.transform.LookAt(ptBoat.transform.position);

            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();

            Selection.activeGameObject = ptBoat.gameObject;
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath));
            Debug.Log("Boat Crew Water Test Scene built at " + ScenePath + ". Press Play to sail (W/S throttle, A/D rudder, Q/E sea state, Space shell splash)!");
        }

        private static void SetupPacificLighting()
        {
            GameObject sunGo = new GameObject("Directional Light");
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.95f, 0.84f);
            sun.intensity = 1.85f;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(34f, -42f, 0f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.52f, 0.70f, 0.88f);
            RenderSettings.ambientEquatorColor = new Color(0.38f, 0.56f, 0.66f);
            RenderSettings.ambientGroundColor = new Color(0.08f, 0.16f, 0.24f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.54f, 0.72f, 0.85f);
            RenderSettings.fogDensity = 0.0024f;
        }

        private static BoatCrewVesselController BuildGreyboxPTBoat(
            Vector3 pos,
            BoatCrewOcean ocean,
            Material hullMat,
            Material deckMat,
            Material gunMat)
        {
            GameObject boat = new GameObject("PT_Boat_Player");
            boat.transform.position = pos;

            Rigidbody rb = boat.AddComponent<Rigidbody>();
            rb.mass = 12000f;
            rb.linearDamping = 0.08f;
            rb.angularDamping = 1.6f;

            BoxCollider hullCol = boat.AddComponent<BoxCollider>();
            hullCol.center = new Vector3(0f, 0.1f, 0f);
            hullCol.size = new Vector3(4.2f, 1.8f, 13.5f);

            // Hull silhouette (80' Elco PT Boat proportions)
            CreatePart("Hull_Main", boat.transform, new Vector3(0f, 0.0f, -0.4f), new Vector3(4.2f, 1.6f, 11.0f), hullMat);
            CreatePart("Hull_Bow", boat.transform, new Vector3(0f, 0.15f, 6.0f), new Vector3(2.8f, 1.5f, 3.2f), hullMat);
            CreatePart("Deck_Plate", boat.transform, new Vector3(0f, 0.85f, -0.2f), new Vector3(4.0f, 0.16f, 11.4f), deckMat);
            CreatePart("Bridge_Cabin", boat.transform, new Vector3(0f, 1.65f, 1.2f), new Vector3(2.4f, 1.5f, 3.6f), hullMat);
            CreatePart("Mast", boat.transform, new Vector3(0f, 3.4f, 0.2f), new Vector3(0.18f, 2.6f, 0.18f), gunMat);

            // Fore & Aft Deck Guns + Torpedo Tubes
            CreatePart("Gun_Bow", boat.transform, new Vector3(0f, 1.35f, 4.9f), new Vector3(0.45f, 0.55f, 1.4f), gunMat);
            CreatePart("Gun_Stern_Bofors", boat.transform, new Vector3(0f, 1.45f, -4.6f), new Vector3(0.65f, 0.7f, 1.8f), gunMat);
            CreatePart("TorpedoTube_L", boat.transform, new Vector3(-1.85f, 1.2f, -0.8f), new Vector3(0.55f, 0.55f, 4.8f), gunMat);
            CreatePart("TorpedoTube_R", boat.transform, new Vector3( 1.85f, 1.2f, -0.8f), new Vector3(0.55f, 0.55f, 4.8f), gunMat);

            BoatCrewVesselController ctrl = boat.AddComponent<BoatCrewVesselController>();
            ctrl.Ocean = ocean;
            ctrl.PlayerControlled = true;
            return ctrl;
        }

        private static void BuildFloatingBuoy(string name, Transform parent, Vector3 pos, BoatCrewOcean ocean, Material mat)
        {
            GameObject buoy = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            buoy.name = name;
            buoy.transform.SetParent(parent);
            buoy.transform.position = pos;
            buoy.transform.localScale = new Vector3(1.8f, 1.2f, 1.8f);
            buoy.GetComponent<Renderer>().sharedMaterial = mat;

            Rigidbody rb = buoy.AddComponent<Rigidbody>();
            rb.mass = 450f;
            rb.linearDamping = 0.25f;
            rb.angularDamping = 2.0f;

            BoatCrewVesselController floater = buoy.AddComponent<BoatCrewVesselController>();
            floater.Ocean = ocean;
            floater.PlayerControlled = false;
            floater.ShowHud = false;
            floater.EmitWakes = false;
            floater.FloatPoints = new Vector3[]
            {
                new Vector3( 0.0f, -0.5f,  0.65f),
                new Vector3( 0.0f, -0.5f, -0.65f),
                new Vector3( 0.65f, -0.5f,  0.0f),
                new Vector3(-0.65f, -0.5f,  0.0f)
            };
            floater.FullSubmersionDepth = 1.1f;
            floater.BuoyancyStrength = 2.0f;
            floater.SelfRightingTorque = 4.0f;
            floater.CenterOfMassOffset = new Vector3(0f, -0.4f, 0f);
        }

        private static void CreatePart(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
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

        private static Material CreateSimpleMaterial(string name, Color color, float metallic, float smoothness)
        {
            string path = MaterialsDir + "/" + name + ".mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");
            Material mat = new Material(urpLit);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            string child = path.Substring(slash + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, child);
        }
    }
}
