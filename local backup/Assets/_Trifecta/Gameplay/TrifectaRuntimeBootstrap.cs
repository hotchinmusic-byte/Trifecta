using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using Trifecta.Core.Data;
using Trifecta.World;

namespace Trifecta.Gameplay
{
    /// <summary>
    /// Ensures core runtime managers, environment dressing, resource deposits, RTS selector,
    /// combat tracers, persistence, economy, EventSystem, HUD, and a starter grayscale squad
    /// exist when pressing Play in any scene containing a TrifectaCommandRig.
    /// </summary>
    public static class TrifectaRuntimeBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureSystemsExist()
        {
            TrifectaCommandRig rig = Object.FindFirstObjectByType<TrifectaCommandRig>();
            if (rig == null)
                return;

            GameObject systemsRoot = GameObject.Find("Trifecta_RuntimeSystems");
            if (systemsRoot == null)
                systemsRoot = new GameObject("Trifecta_RuntimeSystems");

            if (Object.FindFirstObjectByType<SettlementEconomyManager>() == null)
                systemsRoot.AddComponent<SettlementEconomyManager>();

            if (Object.FindFirstObjectByType<SettlementPersistenceManager>() == null)
                systemsRoot.AddComponent<SettlementPersistenceManager>();

            if (Object.FindFirstObjectByType<CombatProjectileSystem>() == null)
                systemsRoot.AddComponent<CombatProjectileSystem>();

            if (Object.FindFirstObjectByType<RtsUnitSelector>() == null)
                systemsRoot.AddComponent<RtsUnitSelector>();

            if (Object.FindFirstObjectByType<TerrainCavityFloodSystem>() == null)
                systemsRoot.AddComponent<TerrainCavityFloodSystem>();

            if (Object.FindFirstObjectByType<DynamicWaterSimSystem>() == null)
                systemsRoot.AddComponent<DynamicWaterSimSystem>();

            if (Object.FindFirstObjectByType<SessionIncursionManager>() == null)
                systemsRoot.AddComponent<SessionIncursionManager>();

            SectorHeightmapFoundation world = Object.FindFirstObjectByType<SectorHeightmapFoundation>();
            if (world != null && Object.FindFirstObjectByType<BaseResupplyZone>() == null)
            {
                GameObject baseObj = new GameObject("HomeBase_ResupplyAndPrison");
                baseObj.transform.position = world.GetWorldFromNormalized(world.apronNormalizedCenter);
                baseObj.AddComponent<BaseResupplyZone>();
            }

            if (world != null && Object.FindFirstObjectByType<SectorEnvironmentDresser>() == null)
            {
                SectorEnvironmentDresser dresser = systemsRoot.AddComponent<SectorEnvironmentDresser>();
                dresser.worldFoundation = world;
            }

            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                GameObject es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }

            if (Object.FindFirstObjectByType<TrifectaHud>() == null)
                systemsRoot.AddComponent<TrifectaHud>();

            if (NpcSquadAgent.AllAgents.Count == 0 && world != null)
            {
                SpawnStarterSquad(world, rig.activeSettler);
            }
        }

        private static void SpawnStarterSquad(SectorHeightmapFoundation world, SettlerController settler)
        {
            Vector3 anchor = settler != null
                ? settler.transform.position
                : world.GetWorldFromNormalized(world.apronNormalizedCenter);

            GameObject squadRoot = new GameObject("Trifecta_StarterSquad");
            CreateGrayscaleUnit(squadRoot.transform, world, "Vanguard-1", FactionId.Player, true, 18f, 1, 80f, anchor + new Vector3(-4f, 0f, -3f));
            CreateGrayscaleUnit(squadRoot.transform, world, "Scavenger-2", FactionId.AlliedSurvivors, true, 12f, 1, 75f, anchor + new Vector3(4f, 0f, -3f));
            CreateGrayscaleUnit(squadRoot.transform, world, "Engineer-3", FactionId.AlliedSurvivors, true, 10f, 1, 75f, anchor + new Vector3(0f, 0f, -6f));

            // Nearby Bandit Camp patrol + Legion Recon Drone downrange (lore-accurate starter encounters)
            Vector3 hostileAnchor = anchor + new Vector3(36f, 0f, -38f);
            CreateGrayscaleUnit(squadRoot.transform, world, "Bandit Scout", FactionId.RivalFaction, false, 14f, 1, 50f, hostileAnchor);
            CreateGrayscaleUnit(squadRoot.transform, world, "Bandit Guard", FactionId.RivalFaction, false, 24f, 2, 82f, hostileAnchor + new Vector3(7f, 0f, -3f));
            CreateGrayscaleUnit(squadRoot.transform, world, "Legion Drone", FactionId.TheLegion, false, 28f, 3, 95f, hostileAnchor + new Vector3(14f, 0f, -8f));
        }

        private static void CreateGrayscaleUnit(
            Transform parent,
            SectorHeightmapFoundation world,
            string unitName,
            FactionId faction,
            bool friendly,
            float combatLevel,
            int gearLevel,
            float loyalty,
            Vector3 pos)
        {
            pos.y = world.SampleHeightAtWorld(pos) + 1.05f;

            GameObject go = new GameObject(unitName);
            go.transform.SetParent(parent, true);
            go.transform.position = pos;

            CharacterController cc = go.AddComponent<CharacterController>();
            cc.height = 2.0f;
            cc.radius = 0.45f;
            cc.center = Vector3.zero;

            NpcSquadAgent agent = go.AddComponent<NpcSquadAgent>();
            agent.unitName = unitName;
            agent.faction = faction;
            agent.isFriendlyToPlayer = friendly;
            agent.combatLevel = combatLevel;
            agent.gearCombatLevel = gearLevel;
            agent.factionLoyalty = loyalty;
            agent.worldFoundation = world;
            agent.useGrayscaleHumanoidRig = true;

            GrayscaleHumanoidBuilder.EnsureHumanoidVisual(go, friendly);
        }
    }
}

