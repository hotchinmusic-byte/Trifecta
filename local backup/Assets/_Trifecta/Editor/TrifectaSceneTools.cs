#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using Trifecta.Core.Data;
using Trifecta.Gameplay;
using Trifecta.World;

namespace Trifecta.EditorTools
{
    public static class TrifectaSceneTools
    {
        [MenuItem("Tools/Trifecta/Wire Active Scene Systems")]
        public static void WireActiveSceneSystems()
        {
            GameObject root = GameObject.Find("Trifecta_RuntimeSystems");
            if (root == null)
            {
                root = new GameObject("Trifecta_RuntimeSystems");
                Undo.RegisterCreatedObjectUndo(root, "Create Trifecta Runtime Systems");
            }

            EnsureComponent<SettlementEconomyManager>(root);
            EnsureComponent<SettlementPersistenceManager>(root);
            EnsureComponent<CombatProjectileSystem>(root);
            EnsureComponent<RtsUnitSelector>(root);
            EnsureComponent<TrifectaHud>(root);

            SectorHeightmapFoundation world = Object.FindFirstObjectByType<SectorHeightmapFoundation>();
            if (world != null)
            {
                SectorEnvironmentDresser dresser = EnsureComponent<SectorEnvironmentDresser>(root);
                dresser.worldFoundation = world;
            }

            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                GameObject es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
                Undo.RegisterCreatedObjectUndo(es, "Create InputSystem EventSystem");
            }

            Selection.activeGameObject = root;
            Debug.Log("[Trifecta] Active scene systems wired (Economy, Persistence, Combat, RTS Selector, Environment, HUD, EventSystem).");
        }

        [MenuItem("Tools/Trifecta/Rebuild & Dress Sector Map")]
        public static void RebuildAndDressMap()
        {
            SectorHeightmapFoundation world = Object.FindFirstObjectByType<SectorHeightmapFoundation>();
            if (world == null)
            {
                GameObject wgo = new GameObject("Sector01_World");
                world = wgo.AddComponent<SectorHeightmapFoundation>();
                Undo.RegisterCreatedObjectUndo(wgo, "Create Sector World");
            }

            world.BuildSectorFoundation();

            SectorEnvironmentDresser dresser = Object.FindFirstObjectByType<SectorEnvironmentDresser>();
            if (dresser == null)
                dresser = world.gameObject.AddComponent<SectorEnvironmentDresser>();
            dresser.worldFoundation = world;
            dresser.DressSectorNow();

            Debug.Log("[Trifecta] Rebuilt 2000m terrain, procedural splatmap, lighting, water, ruins, and resource deposits.");
        }

        [MenuItem("Tools/Trifecta/Generate Grayscale Settler Prefab")]
        public static void GenerateGrayscaleSettlerPrefab()
        {
            const string prefabPath = "Assets/_Trifecta/Gameplay/Units/Settler_Grayscale.prefab";

            GameObject go = new GameObject("Settler_Grayscale");
            CharacterController cc = go.AddComponent<CharacterController>();
            cc.height = 2.0f;
            cc.radius = 0.45f;
            cc.center = Vector3.zero;

            NpcSquadAgent agent = go.AddComponent<NpcSquadAgent>();
            agent.unitName = "Settler";
            agent.faction = FactionId.Player;
            agent.isFriendlyToPlayer = true;
            agent.useGrayscaleHumanoidRig = true;

            GrayscaleHumanoidBuilder.EnsureHumanoidVisual(go, true);

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            Object.DestroyImmediate(go);
            AssetDatabase.SaveAssets();
            Selection.activeObject = saved;
            Debug.Log($"[Trifecta] Saved grayscale settler prefab to {prefabPath}.");
        }

        [MenuItem("Tools/Trifecta/Spawn Test Squad (2 Friendly, 2 Hostile)")]
        public static void SpawnTestSquad()
        {
            SectorHeightmapFoundation world = Object.FindFirstObjectByType<SectorHeightmapFoundation>();
            SettlerController settler = Object.FindFirstObjectByType<SettlerController>();

            Vector3 anchor = settler != null
                ? settler.transform.position
                : (world != null && world.targetTerrain != null
                    ? world.targetTerrain.transform.position + new Vector3(
                        world.apronNormalizedCenter.x * world.targetTerrain.terrainData.size.x,
                        world.apronHeightMeters,
                        world.apronNormalizedCenter.y * world.targetTerrain.terrainData.size.z)
                    : Vector3.zero);

            GameObject group = GameObject.Find("Trifecta_TestSquad");
            if (group == null)
            {
                group = new GameObject("Trifecta_TestSquad");
                Undo.RegisterCreatedObjectUndo(group, "Create Test Squad");
            }

            SpawnAgent(group.transform, world, "Ally Vanguard", FactionId.Player, true, 18f, 1, 80f, anchor + new Vector3(-3f, 0f, -2f), new Color(0.25f, 0.78f, 0.48f));
            SpawnAgent(group.transform, world, "Ally Engineer", FactionId.AlliedSurvivors, true, 12f, 1, 75f, anchor + new Vector3(3f, 0f, -2f), new Color(0.32f, 0.68f, 0.95f));
            SpawnAgent(group.transform, world, "Rival Scout", FactionId.RivalFaction, false, 10f, 1, 45f, anchor + new Vector3(-4f, 0f, 10f), new Color(0.92f, 0.34f, 0.28f));
            SpawnAgent(group.transform, world, "Rival Enforcer", FactionId.RivalFaction, false, 22f, 2, 85f, anchor + new Vector3(4f, 0f, 12f), new Color(0.85f, 0.22f, 0.22f));

            Selection.activeGameObject = group;
            Debug.Log("[Trifecta] Spawned 2 friendly and 2 hostile test NPC squad agents.");
        }

        private static void SpawnAgent(
            Transform parent,
            SectorHeightmapFoundation world,
            string name,
            FactionId faction,
            bool friendly,
            float combatLevel,
            int gearLevel,
            float loyalty,
            Vector3 pos,
            Color color)
        {
            if (world != null)
                pos.y = world.SampleHeightAtWorld(pos) + 1.1f;

            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, true);
            go.transform.position = pos;

            CharacterController cc = go.AddComponent<CharacterController>();
            cc.height = 2f;
            cc.radius = 0.45f;
            cc.center = Vector3.zero;

            NpcSquadAgent agent = go.AddComponent<NpcSquadAgent>();
            agent.unitName = name;
            agent.faction = faction;
            agent.isFriendlyToPlayer = friendly;
            agent.combatLevel = combatLevel;
            agent.gearCombatLevel = gearLevel;
            agent.factionLoyalty = loyalty;
            agent.worldFoundation = world;
            agent.useGrayscaleHumanoidRig = true;

            GrayscaleHumanoidBuilder.EnsureHumanoidVisual(go, friendly);

            Undo.RegisterCreatedObjectUndo(go, "Spawn " + name);
        }

        private static T EnsureComponent<T>(GameObject target) where T : Component
        {
            T existing = Object.FindFirstObjectByType<T>();
            if (existing != null) return existing;
            return Undo.AddComponent<T>(target);
        }
    }
}
#endif

