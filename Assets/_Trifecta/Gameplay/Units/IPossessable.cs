using UnityEngine;

namespace Trifecta.Gameplay
{
    public interface IPossessable
    {
        Transform RootTransform { get; }
        bool IsPossessed { get; }
        void SetPossessed(bool possessed, Camera activeCamera);
        void IssueMoveTo(Vector3 worldPoint, bool queue = false);
    }
}