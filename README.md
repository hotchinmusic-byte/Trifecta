# TRIFECTA

A hybrid **extraction sandbox**, **settlement builder**, **simulation**, **RTS / FPS / TPS**, **Armored Core-style mech combat**, and **4X** game spanning land, underground, sea/undersea, air, and orbital theaters — built with **Unity 6 (URP)** and **Visual Studio**.

## Start Here (New to Unity, Visual Studio, or GitHub?)
- Read **[docs/BEGINNER_SETUP.md](docs/BEGINNER_SETUP.md)** for click-by-click setup instructions.
- Read **[docs/TRIFECTA_BLUEPRINT.md](docs/TRIFECTA_BLUEPRINT.md)** for the full game design & technical architecture blueprint.

## What's In This Repository Right Now (Phase 0)
- `Assets/_Trifecta/Core/` — Pure C# 9 game logic (works directly inside Unity 6 **and** Visual Studio, with no extra packages needed):
  - **Data:** Tiers, factions, mobile settlements, unit classes, destructibility states, mech loadouts, structure/unit records
  - **Simulation:** Tactical destructible segments (cover loss, demolition, mining salvage), Diplomat standoff checks, AI village tech-uplift
  - **Persistence:** Structure-only portable settlement snapshots, footprint conflict checker, Abandon Camp converter, solo clean-shutdown ("power-cycle") reset sentinel
- `tools/TrifectaCore.Tests/` — Standalone verification runner so core logic is tested outside Unity.
