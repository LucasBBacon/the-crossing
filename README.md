# The Crossing

A turn-based RPG played in runs through a randomly generated dungeon. The goal is tabletop-style character building
(species, class, multiclassing, a meaningful choice at almost every level) with a different build and a different
dungeon every run. A run takes 1-2 hours, death ends it, and some progress carries over between runs.

The hard part is the rules, not the rendering. The project is set up so the rules stay cheap to test, simulate and
change: they live in plain C# library with no Godot dependency, and Godot only draws what the library says happened.

> **Status:** milestone **M0 (Skeleton)**. The rules core, its tests and a placeholder isometric scene that moves one
> unit are in place. Most of the game exists in design.

## Quick Start

Requirements:

- [.NET SDK 10](https://dotnet.microsoft.com/download) (pinned in [`global.json`](global.json))
- [Godot 4.7, .NET build](https://godotengine.org/download) (to run the game scene)

Build and test the rules core:

```powershell
dotnet test Crossing.sln
```

Build the Godot project (it is not part of `Crossing.sln`):

```powershell
dotnet build game/Game.csproj
```

Run the game: open [`game/project.godot`](game/project.godot) in Godot 4.7 (.NET) and press Play. The main scene is [
`Main.tscn`](game/Main.tscn).

### Controls (M0 demo)

| Input      | Action                                 |
|------------|----------------------------------------|
| Left click | Move the unit to a square              |
| Q / E      | Rotate the camera                      |
| 1 / 2/ 3   | Choose an option in a pending decision |

All inputs are Godot input actions, so they can be remapped in the project settings.

## Repository layout

```
Crossing.sln                Core , Sim, the analyzer and their tests (not the Godot project)
Direcotry.Build.props       Shared settings: net10.0, nullable, warnings as errors
src/Core/                   Crossing.Core: the rules engine (no Godot)
    Engine/                 Commands, events, Engine.Apply
    State/                  Immutable GameState (with its run key) and its core-state digest
    Grid/                   GridPos, GriddMap
    Queries/                Read-only questions, e.g. pathfinding
    Random/                 Key algebra (SplitMix64) and run streams
    Run/                    Reproducibility key, run configuration and unlock snapshots (SV 4.6)
    Persistence/            Versioned snapshots, command logs, replay
    Canonical/              CanonicalWriter, CanonicalReader, SHA-256 Digest (SV 4.5)
    Content/                Content loader (strict JSON, integers and p/q rationals, ASCII rule strings), ContentSet, the three content hashes (ContentHashes.g.cs is generated)
    Validation/             Validator framework: CheckRow/ReportRow/ArmRow registries, phases, failure classes, build tiers 0-6, read-set cache; Checks/ holds V19.ClassDeclared, V7.NameRegistry, V24 r1/r2/r6 and the content load check
src/Sim/                    Dungeon.Sim: console app for headless simulations (balance) and the two content generators below
src/Analyzers               Crossing.Analyzers: Roslyn analyzer enforcing determinism rules on Core
tests/Core.Tests/           xUnit tests, including architecture rules
tests/Analyzers.Tests/      xUnit tests for the analyzer, one fixture per rule
tests/AnalyzerSmoke/        Must fail to build with DUN001, proves the analyzer is wired (not in Crossing.sln)
build/Determinism.props     Wires the analyzer and checked arithmetic into Core
content/                    Json data files: classes, species, feats, items, minsters, tables
    registry/               Check, report and simulator-arm registries (SV 9.1)
    naming/                 Name list and retired naems (generated from the naming-pass appendix), greyed-reason registry
    strings/                English strings table
game/                       Godot 4.7 C# project (display layer)
    scripts/                GameController, BoardView, UnitView, IsoCamera, DecisionPanel
```

## Content pipeline

Content is JSON under [`content/`](content/README.md), loaded by `src/Core/Content` and checked by
`src/Core/Validation`. A bad reference, a missing field or duplicate id fails with the file nad the field named. The
validators run as part of `dotnet test`.

Three generated outputs are committed, and a test fails if any is stale:

```powershell
dotnet run --project src/Sim -- name-list       # content/naming/name_list.json and retired_names.json, from the naming-pass appendix
dotnet run --project src/Sim -- content-hashes  # src/Core/Content/ContentHashes.g.cs (manifestHash, displayHash, genContentHash)
dotnet run --project src/Sim -- stream-handles  # src/Core/Random/StreamHandles.g.cs, the typed stream handles, from registry/streams.json
```

run `name-list` after editing the appendix, and `content-hashes` after any changes under `content/`

## Architecture

```
input ──► GameController ──► Command ──► Engine.Apply(state, command) ──► (new state, events)
                ▲                                                                │
                └──────────── plays events as animation, one at a time ◄─────────┘
```

- **`src/Core` is the only place game rules live.** `Engine.Apply` is a pure function: it takes an immutable `GameState`
  and a command and returns a new state plus a list of events.
- **The Godot project never changes the game state.** It turns clicks into commands and plays back the events it gets.
  What is legal comes form `Engine.Apply` and the query functions.
- **Runs are deterministic.** The same seed and the same commands always produce the same run, so a run can be saved as
  a command log and replayed exactly.
- **Pending Decisions.** When rules need a choice, a decision is raised and the only valid command is an answer to it.

### Rules for the core

- Core has no floating point, `System.Random`, clocks, runtime hashing, culture-sensitive string
  operations, hash-ordered enumeration, sorts without a registered total comparer, parallelism, Godot,
  signed `/` and `%` outside `IntMath`, or wrapping arithmetic outside one named file. The determinism
  analyzer (`src/Analyzers`, rules DUN001–DUN011) enforces this at compile time; it implements DS11, rule 11
  of the draw-stability rules in section 4.5 of the seeds and validation design ("SV").
  See `src/Analyzers/Rules.cs`. Code Roslyn treats as generated (`<auto-generated>` headers,
  `*.g.cs`/`*.designer.cs`/`*.generated.cs`, `[GeneratedCode]`, source-generator output) is checked
  too: source-generated Core code must follow the same rules, including the output of any .NET
  generator Core adopts (`[GeneratedRegex]`, JSON source generation). Generated code that needs
  wrapping arithmetic must call the key-algebra file, never emit `unchecked`. The no-Godot-in-Core
  rule is also covered by `ArchitectureTests`.
- All randomness comes from the keys derived from the 60-bit run seed (SplitMix64 key algebra, SV 4.1), a stream is a
  key and a counter, and every rule draws a fixed number of values.
- Core is meant to open streams only through the generated `StreamHandles` (DS1, SV 4.2): a key comes from the generated
  derivation chain (`Streams.Dungeon(runSeed).Floor(n)...`), and a stream from that key's `Open()` or its `Handle` given
  to a `StageRun`. DUN012 reports, in any file not named by the `DungeonKeyDerivationFiles` property (Core names
  `Random/KeyAlgebra.cs`, `Random/KeyedSort.cs`, `Random/StreamRegistry.cs` and `Random/StreamHandles.g.cs`): a call to,
  or method group of, `KeyAlgebra.Derive`, `KeyAlgebra.H`, `KeyAlgebra.Absorb` or `DrawStream.Open`; and a `new`, an
  explicit `default` or a `with` of a `DrawStream`, a `StreamHandle` or a generated `[StreamKey]` key struct (whose
  constructors are internal and whose properties are get-only). It does not see an implicitly zeroed `DrawStream`,
  `StreamHandle` or key struct (array element, unassigned field), or `Draw`/`Mix` on a key computed by hand; review
  covers those. A handle's `Open()` returns a plain `DrawStream` that no ledger
  counts; only a `StageRun` ledgers draws.
- Saves carry a version number, a corrupt or newer save fails with a typed error and never half-loads.
- CI fails if rule checks (`IsWalkable`, `CheckStep`, `.Step(`) show up in `game/scripts`.

Grid convention: square grid, 8 directions, diagonals cost the same as orthogonal steps, no corner cutting past walls.
`X` grows east, `Y` grows south.

## Continuous integration

[`.github/workflows/ci.yml`](.github/workflows/ci.yml) runs on every push and pull request, on
Ubuntu and Windows:

1. `dotnet test Crossing.sln`
2. `dotnet build game/Game.csproj`, so a core change cannot silently break the
   Godot project
3. A check that the display layer contains no rule logic

## Roadmap

| Milestone                 | Contents                                                                                        |
|---------------------------|-------------------------------------------------------------------------------------------------|
| **M0 Skeleton** (current) | Solution, tests, command and event loop, placeholder isometric grid, one moving unit            |
| M1 Vertical slice         | One class, levels 1–3, one generated floor, three enemy types, one boss, basic loot, permadeath |
| M2 Full run               | Four classes, companions, five floors, level 10, pick-one-of-three offers, save and resume      |
| M3 Between runs           | Profile, Stairtop hub, unlocks, starting boons, difficulty ladder                               |
| M4 Breadth                | Species, multiclassing, more content, balance passes with the simulator                         |
