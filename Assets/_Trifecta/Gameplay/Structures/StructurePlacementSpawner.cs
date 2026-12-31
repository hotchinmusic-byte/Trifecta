using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Trifecta.Core.Data;
using Trifecta.Core.Persistence;
using Trifecta.World;

namespace Trifecta.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class StructurePlacementSpawner : MonoBehaviour
    {
        [Header("World Reference")]
        public SectorHeightmapFoundation worldFoundation;

        [Header("Placement Defaults")]
        public StructureBridge defaultStructurePrefab;
        public float safetyPaddingMeters = 0.5f;
        public Transform spawnedParent;
        public bool attachNavMeshObstacle = true;
        public bool requireResourcesToBuild = true;

        private readonly List<StructureBridge> _spawnedStructures = new List<StructureBridge>();

        public IReadOnlyList<StructureBridge> SpawnedStructures => _spawnedStructures;

        public Vector3 GetGroundedCenter(Vector3 desiredWorldPos, Vector3 halfExtents)
        {
            float groundY = worldFoundation != null
                ? worldFoundation.SampleHeightAtWorld(desiredWorldPos)
                : desiredWorldPos.y;

            return new Vector3(
                desiredWorldPos.x,
                groundY + halfExtents.y,
                desiredWorldPos.z
            );
        }

        public bool CanPlaceStructure(
            Vector3 desiredWorldPos,
            Vector3 halfExtents,
            StructureCategory category,
            TechTier tier,
            out Vector3 groundedCenter,
            out string failureReason,
            bool checkResources = true)
        {
            groundedCenter = GetGroundedCenter(desiredWorldPos, halfExtents);
            failureReason = string.Empty;

            if (defaultStructurePrefab == null)
            {
                failureReason = "No StructureBridge prefab assigned.";
                return false;
            }

            if (worldFoundation != null && worldFoundation.IsUnderwater(groundedCenter - Vector3.up * halfExtents.y))
            {
                bool aquatic = category == StructureCategory.PortDock || category == StructureCategory.OffshoreRig;
                if (!aquatic)
                {
                    failureReason = "Cannot build land structure underwater.";
                    return false;
                }
            }

            CleanupNullEntries();

            BoundsData candidateBounds = new BoundsData(
                new Vector3Data(groundedCenter.x, groundedCenter.y, groundedCenter.z),
                new Vector3Data(halfExtents.x, halfExtents.y, halfExtents.z)
            );

            List<StructureRecord> existingRecords = new List<StructureRecord>(_spawnedStructures.Count);
            for (int i = 0; i < _spawnedStructures.Count; i++)
            {
                StructureBridge existing = _spawnedStructures[i];
                if (existing != null && existing.Record != null)
                {
                    existingRecords.Add(existing.Record);
                }
            }

            var incomingList = new List<StructureRecord>
            {
                new StructureRecord
                {
                    StructureId = "candidate",
                    Position = candidateBounds.Center,
                    HalfExtents = candidateBounds.HalfExtents
                }
            };

            ConflictCheckResult conflict = FootprintConflictChecker.ValidatePlacement(
                incomingList,
                existingRecords,
                safetyPaddingMeters
            );

            if (conflict.HasConflicts)
            {
                failureReason = "Footprint overlaps an existing structure.";
                return false;
            }

            if (checkResources && requireResourcesToBuild && SettlementEconomyManager.Instance != null)
            {
                if (!SettlementEconomyManager.Instance.CanAffordBuild(category, tier, out string missing))
                {
                    failureReason = missing;
                    return false;
                }
            }

            return true;
        }

        public bool TrySpawnStructure(
            Vector3 desiredWorldPos,
            float rotationY,
            Vector3 halfExtents,
            StructureCategory category,
            TechTier tier,
            FactionId faction,
            float maxHp,
            string ownerPlayerId,
            out StructureBridge createdBridge,
            out string failureReason,
            StructureBridge prefabOverride = null)
        {
            createdBridge = null;
            failureReason = string.Empty;

            StructureBridge prefab = prefabOverride != null ? prefabOverride : defaultStructurePrefab;
            if (prefab == null)
            {
                failureReason = "No StructureBridge prefab assigned.";
                return false;
            }

            if (!CanPlaceStructure(
                desiredWorldPos,
                halfExtents,
                category,
                tier,
                out Vector3 groundedCenter,
                out failureReason,
                checkResources: requireResourcesToBuild))
            {
                return false;
            }

            if (requireResourcesToBuild && SettlementEconomyManager.Instance != null)
            {
                if (!SettlementEconomyManager.Instance.TrySpendForBuild(category, tier, out failureReason))
                    return false;
            }

            Transform parent = spawnedParent != null ? spawnedParent : transform;
            createdBridge = Instantiate(prefab, groundedCenter, Quaternion.Euler(0f, rotationY, 0f), parent);
            createdBridge.name = $"{category}_{System.Guid.NewGuid().ToString("N").Substring(0, 6)}";
            createdBridge.transform.localScale = halfExtents * 2f;

            var record = new StructureRecord
            {
                StructureId = createdBridge.name,
                BlueprintKey = prefab.name,
                Category = category,
                Tier = tier,
                Position = new Vector3Data(groundedCenter.x, groundedCenter.y, groundedCenter.z),
                RotationY = rotationY,
                HalfExtents = new Vector3Data(halfExtents.x, halfExtents.y, halfExtents.z),
                CurrentHp = maxHp,
                MaxHp = maxHp,
                DamageState = DamageState.Intact,
                IsCover = category == StructureCategory.CoverBarrier || category == StructureCategory.DefenseWall,
                IsTunnelSeal = category == StructureCategory.BunkerTunnelSeal,
                OwnerPlayerId = ownerPlayerId,
                Faction = faction,
                IsDerelict = false
            };

            AttachNavObstacleIfNeeded(createdBridge);
            createdBridge.Initialize(record);
            _spawnedStructures.Add(createdBridge);
            return true;
        }

        public bool TrySpawnFromRecord(StructureRecord record, out StructureBridge createdBridge)
        {
            createdBridge = null;
            if (record == null || defaultStructurePrefab == null)
                return false;

            Transform parent = spawnedParent != null ? spawnedParent : transform;
            Vector3 pos = new Vector3(record.Position.X, record.Position.Y, record.Position.Z);
            Vector3 halfExtents = new Vector3(
                Mathf.Max(0.5f, record.HalfExtents.X),
                Mathf.Max(0.5f, record.HalfExtents.Y),
                Mathf.Max(0.5f, record.HalfExtents.Z));

            createdBridge = Instantiate(defaultStructurePrefab, pos, Quaternion.Euler(0f, record.RotationY, 0f), parent);
            createdBridge.name = string.IsNullOrEmpty(record.StructureId)
                ? $"{record.Category}_{System.Guid.NewGuid().ToString("N").Substring(0, 6)}"
                : record.StructureId;
            createdBridge.transform.localScale = halfExtents * 2f;

            AttachNavObstacleIfNeeded(createdBridge);
            createdBridge.Initialize(SettlementSaveService.CloneRecord(record));
            _spawnedStructures.Add(createdBridge);
            return true;
        }

        public List<StructureRecord> ExportRecords()
        {
            CleanupNullEntries();
            var list = new List<StructureRecord>(_spawnedStructures.Count);
            for (int i = 0; i < _spawnedStructures.Count; i++)
            {
                StructureBridge bridge = _spawnedStructures[i];
                if (bridge != null && bridge.Record != null)
                    list.Add(SettlementSaveService.CloneRecord(bridge.Record));
            }
            return list;
        }

        public void ClearAllSpawned()
        {
            for (int i = 0; i < _spawnedStructures.Count; i++)
            {
                if (_spawnedStructures[i] != null)
                    Destroy(_spawnedStructures[i].gameObject);
            }
            _spawnedStructures.Clear();
        }

        public StructureBridge FindStructureById(string structureId)
        {
            for (int i = 0; i < _spawnedStructures.Count; i++)
            {
                StructureBridge b = _spawnedStructures[i];
                if (b != null && b.Record != null && b.Record.StructureId == structureId)
                    return b;
            }
            return null;
        }

        private void AttachNavObstacleIfNeeded(StructureBridge bridge)
        {
            if (!attachNavMeshObstacle || bridge == null) return;
            NavMeshObstacle obstacle = bridge.GetComponent<NavMeshObstacle>();
            if (obstacle == null)
                obstacle = bridge.gameObject.AddComponent<NavMeshObstacle>();

            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = Vector3.zero;
            obstacle.size = Vector3.one;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;
        }

        private void CleanupNullEntries()
        {
            for (int i = _spawnedStructures.Count - 1; i >= 0; i--)
            {
                if (_spawnedStructures[i] == null)
                    _spawnedStructures.RemoveAt(i);
            }
        }

        [ContextMenu("Spawn Test Shelter On Apron")]
        public void SpawnTestShelterOnApron()
        {
            Vector3 testPos = transform.position;
            if (worldFoundation != null && worldFoundation.targetTerrain != null)
            {
                Vector3 terrainSize = worldFoundation.targetTerrain.terrainData.size;
                Vector2 apron = worldFoundation.apronNormalizedCenter;
                testPos = worldFoundation.targetTerrain.transform.position + new Vector3(
                    apron.x * terrainSize.x,
                    0f,
                    apron.y * terrainSize.z
                );
            }

            if (TrySpawnStructure(
                testPos,
                0f,
                new Vector3(4f, 2f, 4f),
                StructureCategory.Shelter,
                TechTier.Tier1_BronzeSalvage,
                FactionId.Player,
                250f,
                "local_player",
                out StructureBridge bridge,
                out string reason))
            {
                Debug.Log($"Spawned {bridge.name} at {bridge.transform.position}");
            }
            else
            {
                Debug.LogWarning($"Placement blocked: {reason}");
            }
        }
    }
}