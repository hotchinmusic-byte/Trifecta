using System;

namespace Trifecta.Core.Data
{
    /// <summary>
    /// Pure C# 3D vector so core simulation and persistence work both inside Unity
    /// and in standalone headless tests without referencing UnityEngine.
    /// </summary>
    [Serializable]
    public struct Vector3Data
    {
        public float X;
        public float Y;
        public float Z;

        public Vector3Data(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public override string ToString()
        {
            return "(" + X.ToString("0.##") + ", " + Y.ToString("0.##") + ", " + Z.ToString("0.##") + ")";
        }
    }

    /// <summary>
    /// Axis-aligned bounding box used for cross-server settlement footprint conflict checks.
    /// </summary>
    [Serializable]
    public struct BoundsData
    {
        public Vector3Data Center;
        public Vector3Data HalfExtents;

        public BoundsData(Vector3Data center, Vector3Data halfExtents)
        {
            Center = center;
            HalfExtents = halfExtents;
        }

        /// <summary>
        /// Returns true if this box overlaps another box (with optional safety padding in meters).
        /// </summary>
        public bool Overlaps(BoundsData other, float padding = 0f)
        {
            bool overlapX = Math.Abs(Center.X - other.Center.X) < (HalfExtents.X + other.HalfExtents.X + padding);
            bool overlapY = Math.Abs(Center.Y - other.Center.Y) < (HalfExtents.Y + other.HalfExtents.Y + padding);
            bool overlapZ = Math.Abs(Center.Z - other.Center.Z) < (HalfExtents.Z + other.HalfExtents.Z + padding);
            return overlapX && overlapY && overlapZ;
        }
    }
}
