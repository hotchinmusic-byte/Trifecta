using System;
using System.Collections.Generic;
using Trifecta.Core.Data;

namespace Trifecta.Core.Persistence
{
    /// <summary>
    /// Portable snapshot saved when exporting a player's settlement between sandboxes/servers.
    /// Intentionally contains ONLY structures and progression — units, supply routes, and
    /// active RTS commands are excluded so joining clients re-assign them on the host.
    /// </summary>
    [Serializable]
    public class PortableSettlementSnapshot
    {
        public string SchemaVersion = "1.0";
        public string OwnerPlayerId;
        public SettlementTier SettlementTier;
        public SettlementDomain Domain;
        public TechTier HighestUnlockedTech;
        public List<StructureRecord> Structures = new List<StructureRecord>();

        /// <summary>
        /// Converts every structure in this snapshot into neutral derelict buildings so the
        /// settlement remains in the world for NPCs or players (including a fresh restart)
        /// to dismantle or capture.
        /// </summary>
        public void AbandonCamp()
        {
            for (int i = 0; i < Structures.Count; i++)
            {
                Structures[i].MarkAbandoned();
            }
            OwnerPlayerId = string.Empty;
        }
    }

    public struct ConflictCheckResult
    {
        public bool HasConflicts;
        public List<string> ConflictingIncomingIds;
        public List<string> ConflictingExistingIds;
    }

    /// <summary>
    /// Validates incoming portable settlement structures against existing structures in a
    /// target world/server before streaming the base in.
    /// </summary>
    public static class FootprintConflictChecker
    {
        public static ConflictCheckResult ValidatePlacement(
            List<StructureRecord> incomingStructures,
            List<StructureRecord> existingWorldStructures,
            float safetyPaddingMeters = 0.5f)
        {
            var incomingConflicts = new List<string>();
            var existingConflicts = new List<string>();

            for (int i = 0; i < incomingStructures.Count; i++)
            {
                BoundsData incomingBounds = incomingStructures[i].GetWorldBounds();
                for (int j = 0; j < existingWorldStructures.Count; j++)
                {
                    BoundsData existingBounds = existingWorldStructures[j].GetWorldBounds();
                    if (incomingBounds.Overlaps(existingBounds, safetyPaddingMeters))
                    {
                        incomingConflicts.Add(incomingStructures[i].StructureId);
                        existingConflicts.Add(existingWorldStructures[j].StructureId);
                    }
                }
            }

            return new ConflictCheckResult
            {
                HasConflicts = incomingConflicts.Count > 0,
                ConflictingIncomingIds = incomingConflicts,
                ConflictingExistingIds = existingConflicts
            };
        }
    }
}
