using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Trifecta.Core.Data;
using Trifecta.Core.Economy;
using Trifecta.Core.Persistence;

namespace Trifecta.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class SettlementPersistenceManager : MonoBehaviour
    {
        public static SettlementPersistenceManager Instance { get; private set; }

        [Header("References")]
        public StructurePlacementSpawner spawner;
        public SettlementEconomyManager economyManager;
        public string ownerPlayerId = "local_player";
        public string saveFileName = "trifecta_settlement_save.json";
        public string sentinelFileName = "trifecta_shutdown_sentinel.json";

        public SoloWorldResetState ResetState { get; private set; } = new SoloWorldResetState();
        public BootEvaluation LastBootEvaluation { get; private set; }

        public event Action<string, Color> OnPersistenceNotification;

        public string SaveFilePath => Path.Combine(Application.persistentDataPath, saveFileName);
        public string SentinelFilePath => Path.Combine(Application.persistentDataPath, sentinelFileName);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;

            if (spawner == null)
                spawner = FindAnyObjectByType<StructurePlacementSpawner>();
            if (economyManager == null)
                economyManager = FindAnyObjectByType<SettlementEconomyManager>();

            EvaluateBootSentinel();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void OnApplicationQuit()
        {
            MarkCleanExit();
        }

        private void EvaluateBootSentinel()
        {
            try
            {
                if (File.Exists(SentinelFilePath))
                {
                    string json = File.ReadAllText(SentinelFilePath);
                    SoloWorldResetState loaded = JsonUtility.FromJson<SoloWorldResetState>(json);
                    if (loaded != null)
                        ResetState = loaded;
                }

                int nextSeed = UnityEngine.Random.Range(1000, 999999);
                LastBootEvaluation = ShutdownSentinel.EvaluateOnBoot(ResetState, nextSeed);
                WriteSentinel();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Sentinel check skipped: {ex.Message}");
            }
        }

        private void MarkCleanExit()
        {
            try
            {
                ShutdownSentinel.MarkCleanShutdown(ResetState);
                WriteSentinel();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Sentinel clean write skipped: {ex.Message}");
            }
        }

        private void WriteSentinel()
        {
            string json = JsonUtility.ToJson(ResetState, true);
            File.WriteAllText(SentinelFilePath, json);
        }

        public bool SaveSettlement(out string status)
        {
            if (spawner == null)
                spawner = FindAnyObjectByType<StructurePlacementSpawner>();
            if (economyManager == null)
                economyManager = FindAnyObjectByType<SettlementEconomyManager>();

            if (spawner == null)
            {
                status = "Save failed: StructurePlacementSpawner not found.";
                Notify(status, new Color(1f, 0.45f, 0.35f));
                return false;
            }

            List<StructureRecord> records = spawner.ExportRecords();
            SettlementTier tier = economyManager != null ? economyManager.settlementTier : SettlementTier.Camp;
            SettlementDomain domain = economyManager != null ? economyManager.settlementDomain : SettlementDomain.Land;

            PortableSettlementSnapshot snapshot = SettlementSaveService.BuildPortableSnapshot(
                ownerPlayerId, tier, domain, records);

            SnapshotValidationResult validation = SettlementSaveService.ValidateSnapshot(snapshot);
            if (!validation.IsValid)
            {
                status = $"Save blocked: {validation.Error}";
                Notify(status, new Color(1f, 0.45f, 0.35f));
                return false;
            }

            var saveData = new LocalSettlementSaveData
            {
                SchemaVersion = SettlementSaveService.CurrentSchemaVersion,
                SavedAtUtc = DateTime.UtcNow.ToString("O"),
                Snapshot = snapshot,
                Resources = economyManager != null
                    ? new List<ResourceEntry>(economyManager.Inventory.Balances)
                    : new List<ResourceEntry>()
            };

            try
            {
                string json = JsonUtility.ToJson(saveData, true);
                File.WriteAllText(SaveFilePath, json);
                status = $"Saved {snapshot.Structures.Count} structure(s) to disk.";
                Notify(status, new Color(0.45f, 0.92f, 0.6f));
                return true;
            }
            catch (Exception ex)
            {
                status = $"Save failed: {ex.Message}";
                Notify(status, new Color(1f, 0.45f, 0.35f));
                return false;
            }
        }

        public bool LoadSettlement(out string status)
        {
            if (spawner == null)
                spawner = FindAnyObjectByType<StructurePlacementSpawner>();
            if (economyManager == null)
                economyManager = FindAnyObjectByType<SettlementEconomyManager>();

            if (spawner == null)
            {
                status = "Load failed: StructurePlacementSpawner not found.";
                Notify(status, new Color(1f, 0.45f, 0.35f));
                return false;
            }

            if (!File.Exists(SaveFilePath))
            {
                status = "No save file found yet (press F5 to save).";
                Notify(status, new Color(1f, 0.8f, 0.35f));
                return false;
            }

            try
            {
                string json = File.ReadAllText(SaveFilePath);
                LocalSettlementSaveData saveData = JsonUtility.FromJson<LocalSettlementSaveData>(json);
                if (saveData == null || saveData.Snapshot == null)
                {
                    status = "Load failed: Save file is empty or corrupted.";
                    Notify(status, new Color(1f, 0.45f, 0.35f));
                    return false;
                }

                SnapshotValidationResult validation = SettlementSaveService.ValidateSnapshot(saveData.Snapshot);
                if (!validation.IsValid)
                {
                    status = $"Load blocked: {validation.Error}";
                    Notify(status, new Color(1f, 0.45f, 0.35f));
                    return false;
                }

                spawner.ClearAllSpawned();
                int spawned = 0;
                for (int i = 0; i < saveData.Snapshot.Structures.Count; i++)
                {
                    if (spawner.TrySpawnFromRecord(saveData.Snapshot.Structures[i], out _))
                        spawned++;
                }

                if (economyManager != null)
                {
                    economyManager.settlementTier = saveData.Snapshot.SettlementTier;
                    economyManager.settlementDomain = saveData.Snapshot.Domain;
                    economyManager.highestUnlockedTech = saveData.Snapshot.HighestUnlockedTech;
                    economyManager.RestoreResources(saveData.Resources);
                }

                status = $"Loaded {spawned}/{saveData.Snapshot.Structures.Count} structure(s).";
                Notify(status, new Color(0.45f, 0.92f, 1f));
                return true;
            }
            catch (Exception ex)
            {
                status = $"Load failed: {ex.Message}";
                Notify(status, new Color(1f, 0.45f, 0.35f));
                return false;
            }
        }

        public int AbandonActiveCamp()
        {
            if (spawner == null)
                spawner = FindAnyObjectByType<StructurePlacementSpawner>();
            if (spawner == null) return 0;

            List<StructureRecord> records = spawner.ExportRecords();
            PortableSettlementSnapshot snapshot = SettlementSaveService.BuildPortableSnapshot(
                ownerPlayerId,
                economyManager != null ? economyManager.settlementTier : SettlementTier.Camp,
                economyManager != null ? economyManager.settlementDomain : SettlementDomain.Land,
                records);

            snapshot.AbandonCamp();

            int count = 0;
            for (int i = 0; i < spawner.SpawnedStructures.Count; i++)
            {
                StructureBridge bridge = spawner.SpawnedStructures[i];
                if (bridge == null || bridge.Record == null) continue;
                bridge.Record.MarkAbandoned();
                bridge.RefreshVisuals();
                count++;
            }

            Notify($"Abandoned camp: {count} structure(s) marked derelict.", new Color(1f, 0.72f, 0.3f));
            return count;
        }

        private void Notify(string msg, Color color)
        {
            OnPersistenceNotification?.Invoke(msg, color);
        }
    }
}