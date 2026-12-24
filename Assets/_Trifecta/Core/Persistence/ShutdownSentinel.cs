using System;
using System.Collections.Generic;

namespace Trifecta.Core.Persistence
{
    /// <summary>
    /// Local solo-play manifest tracking whether the previous session exited cleanly
    /// (main menu quit / normal close) vs. ungracefully (power cycle / hard stop).
    /// Always keeps Resume Game available while resetting defeated enemies and rolling
    /// new procedural spawn seeds only when the previous exit was ungraceful.
    /// </summary>
    [Serializable]
    public class SoloWorldResetState
    {
        public bool LastExitWasClean = true;
        public int EnemySpawnSeed = 1001;
        public List<string> DefeatedEncounterIds = new List<string>();
    }

    public struct BootEvaluation
    {
        public bool ShowResumeGame;
        public bool ResetEnemiesAndSpawns;
        public int ActiveEnemySpawnSeed;
    }

    public static class ShutdownSentinel
    {
        /// <summary>
        /// Call immediately at game boot, then persist state to disk.
        /// </summary>
        public static BootEvaluation EvaluateOnBoot(SoloWorldResetState state, int nextSeedCandidate)
        {
            bool shouldReset = !state.LastExitWasClean;

            if (shouldReset)
            {
                state.DefeatedEncounterIds.Clear();
                state.EnemySpawnSeed = nextSeedCandidate;
            }

            // Immediately arm the sentinel so a power cut leaves LastExitWasClean == false.
            state.LastExitWasClean = false;

            return new BootEvaluation
            {
                ShowResumeGame = true,
                ResetEnemiesAndSpawns = shouldReset,
                ActiveEnemySpawnSeed = state.EnemySpawnSeed
            };
        }

        /// <summary>
        /// Call on graceful Quit to Main Menu or Quit Game, then persist state to disk.
        /// </summary>
        public static void MarkCleanShutdown(SoloWorldResetState state)
        {
            state.LastExitWasClean = true;
        }
    }
}
