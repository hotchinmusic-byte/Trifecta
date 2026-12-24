# TRIFECTA — Game Design & Unity Technical Blueprint

> [!NOTE]
> This blueprint organizes your **TRIFECTA** lore into a buildable **Unity + Visual Studio** architecture, keeping every core mechanic intact while sequencing development into achievable milestones.

---

## 1. Core Identity & Progression Loop

**TRIFECTA** blends **extraction FPS/TPS**, **survival settlement building**, **colony automation**, **RTS command**, and **multi-theater 4X** across a destructible, harvestable world divided into connected sandboxes (land, underground, sea/undersea, air, and orbital).

### Four-Tier Progression Matrix

| Tier | Settlement Scale | Player Role | Tech Baseline | Core Capabilities & Unlock Focus |
| :--- | :--- | :--- | :--- | :--- |
| **Lvl 1** | **Camp** | Scavenger | Bronze Age / Salvage | Low carry weight, hotwire derelict vehicles, rescue settlers, extract loot, defend fragile outpost |
| **Lvl 2** | **Settlement** (e.g., Sea Port) | Settler | Industrial / Early Modern | Trade routes, diplomats, explorers, guarded caravans, allied village uplift, basic port/fortifications |
| **Lvl 3** | **Corporation** | CEO | Modern / Advanced Automation | R&D reverse-engineering, automated logistics, offshore mining, seafloor/subterranean access, mobile faction diplomacy/conflict |
| **Lvl 4** | **Superpower** | Commander-in-Chief | Futuristic / Orbital | Naval fleets (destroyers, cruisers, subs), **Fleet Carriers** ferrying assets across sandboxes, orbital fortresses, ICBMs, Legion/Locust endgame |

### Core Loop Flow

```mermaid
flowchart LR
    A["Deploy & Extract (FPS/TPS)"] --> B["Salvage, Hotwire & Rescue"]
    B --> C["Break Down & Reverse-Engineer"]
    C --> D["Automate Routes & Uplift Allies"]
    D --> E["Command & Expand (RTS / 4X)"]
    E --> F["Confront Nomads, Legion & Locusts"]
    F --> A
```

---

## 2. World Entities, Factions & Mobile Settlements

### Major Factions
- **The Legion:** Covert megacorporation harvesting first-wave tech, deploying killer drones, and breaching subterranean tunnels to unleash the Locust Army.
- **The Locust Army:** Giant subterranean insect hive disturbed by the first nuclear devastation; expands upward wherever tunnels breach.
- **Rival Factions & Rogue AI:** Competing survivors, splinter powers, and autonomous weaponized corporate AI contesting relics, nodes, and supply lines.
- **Nomadic Factions:** Migrating mobile settlements causing dynamic regional events based on faction alignment and immediate choices:
  - *Merchant Convoys* (rare tech, trading hubs)
  - *Rival Marauder Cities* (plunder threats)
  - *Scavenger Fleets* (opportunistic salvage/diplomacy)

### Settlement Archetypes
- **Static / Anchored:** Land & Underground Bunkers; Sea Ports & Deep-Water/Undersea Facilities; Orbital Fortresses (surveillance, orbital drop/strike).
- **Mobile Fortresses:**
  - *Flying Fortress:* Airborne cargo/logistics hub and heavy air support.
  - *Rolling Fortress:* Land mobile war machine, roving marketplace, or forward outpost.
  - *Aircraft / Hovercraft Carrier:* Cross-theater transport for armor, troops, and goods (waterways + flat terrain) equipped with deck guns, missiles, and ICBMs.
  - *Fleet Carriers (Lvl 4):* Strategic ferry bridging separate sandboxes so late-game materials can reinforce border camps and allied settlements.

---

## 3. Unit Classes, Tiers & Signature Mechanics

All units progress through **Levels 1–4** and arrive dynamically through migration tied to settlement status, size, and facilities (plus preset backgrounds such as *Spy/Informant*, *Blacksmith*, *Merchant*, *Engineer*, *Diplomat*, *Explorer*).

| Class | Primary Responsibilities |
| :--- | :--- |
| **Settler / Scavenger** | Hauling, labor, facility staffing, base gathering |
| **Construction Worker** | Builds simple structures and accelerates projects (with or without an Architect) |
| **Architect** | Required to lay out and unlock complex buildings and expansions |
| **Engineer** | R&D, reverse-engineering, repairs, upgrades |
| **Medic** | Settlement healthcare and frontline combat healing |
| **Mercenary** | Combat specialist with varied perks, skills, and loadouts |
| **Explorer** | Scouts salvageable sites, ruins, and resource deposits; marks targets for Architects. Requires supplied manifest (food, fuel, weapons, reinforcements) or expedition fails |
| **Diplomat** | Maintains relations, brokers safe-passage trade deals, executes armed intimidation/negotiation checks |
| **Traveling Tradesman** | Generates credits on allied jobs and uplifts an allied settlement's tech tier (up to the Tradesman's tier) once supplied |

### Signature Mechanic 1: Diplomat Standoff Resolution
Diplomats carry a **Gear Combat Level (1–4)** plus faction standing. Conceptual resolution formula:
- Compare `diplomatCombatLevel` vs `targetCombatLevel` and `targetFactionLoyalty`:
  - `diplomatLevel >= targetLevel + 2`: Immediate surrender / favorable deal without combat.
  - `diplomatLevel == targetLevel + 1`: High compliance unless target loyalty exceeds a standoff threshold, triggering a timed standoff (negotiate, intimidate, or skirmish).
  - `diplomatLevel <= targetLevel`: Hostile risk or counter-demands; relies on diplomatic reputation, bribes, or escort backup.

### Signature Mechanic 2: AI Settlement Tech-Uplift
Example: Rescue a Bronze-Age farming village from a rogue Legion drone → gain **Allied** status → send a **Diplomat** for a food-for-protection pact → deploy a **Level 4 Traveling Engineer/Tradesman** with materials. The AI settlement automatically upgrades production (e.g., manual tools → mechanized tractors → automated agritech), trains higher-tier troops, and opens discounted caravan/carrier routes *so long as upkeep supplies remain sustained*.

---

## 4. Persistence, Multiplayer Portability & World Reset Design

### A. Cross-Server Portable Settlements (Structure-Only Transfer)
When saving in a sandbox, your **Progression Profile** (unlocked blueprints, player tier, credits, resource bank) and **Settlement Blueprint Snapshot** (world-anchored structure prefabs, local transforms, HP, rotation, footprint bounds, and tier metadata) are serialized independently of active units.

```mermaid
sequenceDiagram
    participant C as Joining Client
    participant H as Server / Host
    participant W as World Spatial Index

    C->>H: Connect + Send SettlementSnapshot (chunk + AABB footprints)
    H->>W: Check conflicts against existing player buildings & terrain bounds
    alt Conflict Detected
        H-->>C: Reject / Offer offset or alternate spawn zone
    else Clear Footprint
        H-->>C: Reserve plot & stream structures gradually (throttled instantiation)
        Note over C,H: Structures only — units, supply routes & commands reset
        C->>H: Player spawns/assigns units & re-establishes routes on host
    end
```

### B. Disconnect vs. Abandon Camp
- **Resume Game (Default):** Keeps your ownership slot bound to that server session so you can reconnect later.
- **Abandon Camp:** Unbinds your player ownership from the existing structures on that server, converting the base into a **Neutral / Derelict Settlement** (raidable, dismantlable, or capturable by NPCs and other players). This supports your strategic pivot loop—e.g., abandoning an inland Tier 3 Corporation, re-entering fresh on the coast as a Tier 1 Scavenger, and salvaging your own old corp to bootstrap an undersea base.

### C. Solo "Power-Cycle" Reset (Intentional Loot Farming)
To honor your exact rule—*quitting to menu or closing normally keeps defeated enemies dead and always shows "Resume Game", whereas power-cycling the system resets defeated enemies and regenerates procedural spawn points*—implement a **Clean-Shutdown Sentinel**:
- On normal startup: Check for a sentinel flag (`lastExitWasClean`) saved in the local persistent save manifest.
  - **First write on boot:** Immediately set `lastExitWasClean = false` and flush to disk.
  - **On Menu Quit / `Application.quitting` / graceful `WM_CLOSE`:** Set `lastExitWasClean = true`, save world state (including dead enemy IDs & current spawn seeds), and flush.
  - **On next boot:** Always show **Resume Game** (preserving your player progression & structures). If `lastExitWasClean == false` (hard power cut / ungraceful halt), roll a new `enemySpawnSeed` and clear the `defeatedEncounterIds` table so convoys and raiders respawn at new procedural points while your base and inventory remain intact.

> [!IMPORTANT]
> On Windows/PC, there is no OS API that cleanly separates a literal wall-power loss from a hard crash or forced Task Manager kill—both leave the sentinel `false`. If you want to prevent trivial Alt+F4 abuse vs. allowing it as a single-player quirk, we can decide that policy during Phase 0.

---

## 5. Recommended Unity + Visual Studio Architecture

### Stack Recommendation
- **Engine:** **Unity 6 LTS** (or Unity 2022.3 LTS if you already have it installed—we should confirm).
- **Render Pipeline:** **URP (Universal Render Pipeline)** — far better suited than HDRP for huge multi-theater worlds, RTS zoom-outs, many units, destructible terrain, and mobile fortresses.
- **IDE:** **Visual Studio 2022** with the *Game development with Unity* workload (`.sln`/`.csproj` managed automatically by Unity).
- **Input:** **Unity Input System** package (clean action-map switching between `FPS_TPS`, `Vehicle`, `RTS_Command`, and `UI`).
- **Networking (for Phase 2+):** **FishNet** or **Unity Netcode for GameObjects (NGO)** — NGO is official and straightforward for listen-server/host-client play; FishNet scales better if you eventually want large dynamic player counts and heavy mobile-base physics sync.
- **Serialization:** `System.Text.Json` or MessagePack / Newtonsoft JSON (built-in via `com.unity.nuget.newtonsoft-json`) for versioned portable base snapshots.

### Separation of Concerns (Folder Structure)

Keeping simulation data decoupled from `MonoBehaviour` visuals makes unit tests, cross-server transfers, and multi-camera mode switching dramatically cleaner:

```text
Assets/
  _Trifecta/
    Core/               # Pure C# domain models, enums, formulas (testable w/o scenes)
      Data/             # Tiers, UnitStats, FactionRules, TechTree definitions
      Persistence/      # PortableBaseSerializer, FootprintValidator, ShutdownSentinel
      Simulation/       # ExpeditionSim, DiplomatResolver, SettlementUpliftSim
    Runtime/            # Unity MonoBehaviours & scene glue
      Camera/           # ModeSwitcher (FPS/TPS <-> RTS <-> Map/4X)
      Player/           # ScavengerController, Inventory/Weight, HotwireInteraction
      Units/            # UnitAgent, RoleControllers, MigrationSpawner
      Buildings/        # StructureEntity, PlacementGhost, Grid/SpatialIndex
      Vehicles/         # Conventional, MobileFortress, CarrierTransfer
      World/            # Terrain/Destructibility, Biomes, ProceduralSpawners
      Networking/       # HostAuthority, ConflictCheckRPC, ThrottledBaseLoader
      AI/               # Legion/Locust directors, NomadRouteScheduler, VillageAI
    Content/            # ScriptableObjects, Prefabs, Materials, UI (UXML/Canvas)
    Tests/
      EditMode/         # Pure C# logic tests (I can help write & run these logic suites)
      PlayMode/         # Integration tests run in Unity Editor
```

### Key Architectural Principles for Massive Scope
1. **Single Source of Truth in Data:** Define every unit class, tier (1–4), tech item, building footprint, and faction via `ScriptableObject` definitions + pure C# runtime structs (`UnitRecord`, `StructureRecord`, `SettlementState`).
2. **Spatial Partitioning from Day 1:** Chunked world coordinates (e.g., `64×64m` or `128×128m` chunks) so conflict checking on join, streamed loading, destructibility masks, and mobile fortress transitions stay fast.
3. **Throttled Structure Streaming:** Instantiate loaded player settlements over multiple frames (budgeted e.g. 5–15 structures/frame) with a loading status bar to make server-join loading smooth and predictable rather than freezing the host/client.
4. **Tiered Simulation Fidelity (LOD for Logic):** Distant allied settlements, caravans, and nomadic convoys simulate mathematically (inputs/outputs/timers/combat power) instead of keeping thousands of live GameObjects active, then hydrate into full 3D entities when the player approaches.

---

## 6. Realistic Vertical Slice Roadmap

Building FPS/TPS + RTS + 4X + naval/air/orbital + destructible terrain + multiplayer simultaneously is AAA-scale. The safest path to a playable game is a **strict vertical slice** that proves the *soul* of TRIFECTA first:

| Phase | Milestone | Deliverable (Playable in Unity) |
| :--- | :--- | :--- |
| **Phase 0** | Project Bootstrap | Unity 6 + Visual Studio + GitHub repo + `Core/` pure C# data models, destructibility contracts & EditMode tests |
| **Phase 1** | **Tier 1–2 Core Loop + Mech Combat Slice** | One coastal/land sandbox: FPS/TPS scavenger with carry weight → loot & hotwire a derelict vehicle/mech → **Armored Core-style mech combat** with destructible cover, buildings & resource nodes → extract to Tier 1 camp → toggle to RTS overhead view |
| **Phase 2** | **Units, Diplomacy & Uplift** | Core unit classes (Settler, Worker, Architect, Engineer, Explorer, Diplomat, Traveling Tradesman), 4-tier stats, allied farming village AI rescue + tech uplift, Diplomat standoff check |
| **Phase 3** | **Nomads, Persistence & Reset** | One migrating Merchant Convoy / Marauder City, Portable Settlement JSON snapshot, Clean-Shutdown Sentinel ("power-cycle" solo reset), Abandon Camp state conversion |
| **Phase 4** | **Multiplayer Portability** | Host/Client listen server with footprint conflict check & throttled structure-only base streaming; client resets units & routes on join |
| **Phase 5** | **Cross-Theater Expansion** | Bunker tunnel demolition/breaching, Sea/Undersea & Mobile Fortresses, Fleet Carrier sandbox transfer, Legion drones & Locust subterranean breach endgame |

---

## 7. Locked Decisions

- **Engine & IDE:** Latest **Unity (Unity 6 LTS, URP)** and latest **Visual Studio** on PC.
- **Visual Direction:** **Modern + Futuristic rags-to-riches** — worn, improvised post-apocalyptic bronze-age/salvage gear transitioning into sleek industrial corporate assets and high-tech orbital/space-age hardware, with enough close-up surface detail for crisp **FPS/TPS** play while keeping RTS/4X zoom-outs performant.
- **Terrain & Destructibility:** **Heightmap terrain + destructible buildings, resource nodes, and bunker tunnels.** Destruction is a core tactical mechanic supporting **Armored Core-style mech-on-mech combat** (creating/eliminating cover, collapsing structures, breaching bunker tunnels, and unconventional demolition/mining).
  - *Implementation approach:* Modular damageable segments/chunks (intact → damaged → breached/rubble) with debris/salvage drop spawns linked directly to the resource economy, plus structural integrity checks for upper segments and bunker tunnel entrances.
- **Networking Sequence:** **Single-player first**, with network-ready pure C# data models (`Core/`) so host-authority multiplayer and portable base conflict checks slot in cleanly later.
- **Source Control:** **GitHub sync** — we will create a `Trifecta` repository once GitHub is connected and guide you step by step (no prior GitHub experience needed) on how to pull updates into Unity and Visual Studio.
