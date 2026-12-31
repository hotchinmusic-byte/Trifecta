using System;
using System.Collections.Generic;
using Trifecta.Core.Data;
using Trifecta.Core.Economy;

namespace Trifecta.Core.Persistence
{
    /// <summary>
    /// Extended save envelope combining the portable structure-only snapshot with
    /// local resource balances so solo sessions restore cleanly while keeping
    /// PortableSettlementSnapshot strictly structure-only for cross-server transfers.
    /// </summary>
    [Serializable]
    public class LocalSettlementSaveData
    {
        public string SchemaVersion = "1.0";
        public string SavedAtUtc;
        public PortableSettlementSnapshot Snapshot = new PortableSettlementSnapshot();
        public List<ResourceEntry> Resources = new List<ResourceEntry>();
    }

    public struct SnapshotValidationResult
    {
        public bool IsValid;
        public string Error;
    }

    public static class SettlementSaveService
    {
        public const string CurrentSchemaVersion = "1.0";

        public static SnapshotValidationResult ValidateSnapshot(PortableSettlementSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return new SnapshotValidationResult { IsValid = false, Error = "Snapshot is null." };
            }

            if (string.IsNullOrEmpty(snapshot.SchemaVersion))
            {
                return new SnapshotValidationResult { IsValid = false, Error = "Snapshot SchemaVersion is missing." };
            }

            if (snapshot.Structures == null)
            {
                return new SnapshotValidationResult { IsValid = false, Error = "Snapshot Structures list is null." };
            }

            var seenIds = new HashSet<string>();
            for (int i = 0; i < snapshot.Structures.Count; i++)
            {
                StructureRecord rec = snapshot.Structures[i];
                if (rec == null)
                {
                    return new SnapshotValidationResult { IsValid = false, Error = "Structure record at index " + i + " is null." };
                }

                if (string.IsNullOrEmpty(rec.StructureId))
                {
                    return new SnapshotValidationResult { IsValid = false, Error = "Structure record at index " + i + " has an empty StructureId." };
                }

                if (!seenIds.Add(rec.StructureId))
                {
                    return new SnapshotValidationResult { IsValid = false, Error = "Duplicate StructureId: " + rec.StructureId };
                }

                if (rec.HalfExtents.X <= 0f || rec.HalfExtents.Y <= 0f || rec.HalfExtents.Z <= 0f)
                {
                    return new SnapshotValidationResult { IsValid = false, Error = "Structure " + rec.StructureId + " has invalid HalfExtents." };
                }
            }

            return new SnapshotValidationResult { IsValid = true, Error = string.Empty };
        }

        public static PortableSettlementSnapshot BuildPortableSnapshot(
            string ownerPlayerId,
            SettlementTier tier,
            SettlementDomain domain,
            List<StructureRecord> records)
        {
            var snapshot = new PortableSettlementSnapshot
            {
                SchemaVersion = CurrentSchemaVersion,
                OwnerPlayerId = ownerPlayerId ?? string.Empty,
                SettlementTier = tier,
                Domain = domain,
                HighestUnlockedTech = TechTier.Tier1_BronzeSalvage,
                Structures = new List<StructureRecord>()
            };

            if (records == null)
                return snapshot;

            int maxTech = (int)TechTier.Tier1_BronzeSalvage;
            for (int i = 0; i < records.Count; i++)
            {
                StructureRecord rec = records[i];
                if (rec == null) continue;

                snapshot.Structures.Add(CloneRecord(rec));
                if ((int)rec.Tier > maxTech)
                    maxTech = (int)rec.Tier;
            }

            snapshot.HighestUnlockedTech = (TechTier)maxTech;
            return snapshot;
        }

        public static StructureRecord CloneRecord(StructureRecord source)
        {
            if (source == null) return null;
            return new StructureRecord
            {
                StructureId = source.StructureId,
                BlueprintKey = source.BlueprintKey,
                Category = source.Category,
                Tier = source.Tier,
                Position = source.Position,
                RotationY = source.RotationY,
                HalfExtents = source.HalfExtents,
                CurrentHp = source.CurrentHp,
                MaxHp = source.MaxHp,
                DamageState = source.DamageState,
                IsCover = source.IsCover,
                IsTunnelSeal = source.IsTunnelSeal,
                OwnerPlayerId = source.OwnerPlayerId,
                Faction = source.Faction,
                IsDerelict = source.IsDerelict
            };
        }
    }
}

