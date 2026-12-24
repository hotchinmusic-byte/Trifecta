using System;

namespace Trifecta.Core.Data
{
    /// <summary>
    /// Serializable record for any placed building, cover wall, resource node, or bunker tunnel seal.
    /// Designed to be transferred across servers as structure-only data (units excluded by design).
    /// </summary>
    [Serializable]
    public class StructureRecord
    {
        public string StructureId;
        public string BlueprintKey;
        public StructureCategory Category;
        public TechTier Tier;
        public Vector3Data Position;
        public float RotationY;
        public Vector3Data HalfExtents;
        public float CurrentHp;
        public float MaxHp;
        public DamageState DamageState;
        public bool IsCover;
        public bool IsTunnelSeal;
        public string OwnerPlayerId;
        public FactionId Faction;
        public bool IsDerelict;

        public BoundsData GetWorldBounds()
        {
            return new BoundsData(Position, HalfExtents);
        }

        public int GetChunkX(float chunkSize = 64f)
        {
            return (int)Math.Floor(Position.X / chunkSize);
        }

        public int GetChunkZ(float chunkSize = 64f)
        {
            return (int)Math.Floor(Position.Z / chunkSize);
        }

        /// <summary>
        /// Converts a player-owned structure into a neutral derelict that NPCs or other players
        /// (including the same player returning on a fresh start) can dismantle or capture.
        /// </summary>
        public void MarkAbandoned()
        {
            OwnerPlayerId = string.Empty;
            Faction = FactionId.NeutralDerelict;
            IsDerelict = true;
        }
    }
}
