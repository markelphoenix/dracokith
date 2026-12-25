# `dracokith`

An original single-player RPG project—built as a 2026+ spiritual successor honoring the tactile systems craft, dignified anthropomorphic worldbuilding, fearless musical identity, and warm-yet-melancholic soul of classic *Breath of Fire* (1993–2002), while embracing modern UX velocity and zero live-service compromise.

> **Current Project Status:** **Phase 2 Vertical Slice Complete & Verified — All 14 Locked Systems Playable in Godot 4.8 (.NET / C#)**  
> **Tech Stack:** **Godot 4.8-stable (.NET / C#)** · **.NET 10 (`net10.0`)** · Pure-C# Deterministic Simulation (`Dracokith.Core`) · External Hot-Reloadable `data/*.json` Tables · 2.5D HD-2D Greybox Vertical Slice (**Sunspire Reach**)  
> **Verification Status:** `dotnet build Dracokith.sln --no-incremental -warnaserror` (**0 warnings, 0 errors**) · `dotnet test` (**38/38 passing**) · `godot4 --headless --path godot -- --smoke-test` (**`[SMOKE TEST PASS]` 6/6 stages, 0 errors, 0 ObjectDB leaks**)

---

## Quickstart & Rapid Playtesting Guide

### Prerequisites
- **[Godot 4.8-stable (.NET / Mono)](https://godotengine.org/)** (`godot4` on `PATH` or the Godot 4.8 .NET Editor)
- **[.NET 10 SDK](https://dotnet.microsoft.com/)** (`net10.0`)

### Build, Test & Run Commands
```bash
# 1. Build the full .NET solution (Core simulation, tests, and Godot C# project)
dotnet build Dracokith.sln

# 2. Run the pure-C# deterministic simulation test suite (38 tests)
dotnet test

# 3. Launch the playable Sunspire Reach vertical slice in Godot 4.8
#    (Windows one-click launcher — auto-locates Godot 4.8 .NET and rebuilds C# if stale)
.\playtest.cmd
#    (Or run directly with Godot 4.8 .NET on PATH / open godot/project.godot and press F5)
godot4 --path godot

# 4. Create a Windows Desktop playtest shortcut pointing to this repo
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\create-playtest-shortcut.ps1

# 5. Run the automated headless Godot 4.8 runtime integration smoke test
.\playtest.cmd -SmokeTest
#    (Or directly: godot4 --headless --path godot -- --smoke-test)
```

> **Windows Playtest Shortcut & Flags:** Running `scripts/create-playtest-shortcut.ps1` creates **`Dracokith Playtest.lnk`** on your Desktop pointing to this repo so edits to `data/*.json` hot-reload live (`F1`) and C# changes rebuild automatically before launch. Useful launcher flags for `playtest.cmd` / `scripts/playtest.ps1`: `-Editor` (open in Godot 4.8 Editor), `-ForceBuild`, `-NoBuild`, `-SmokeTest`, or `-GodotPath <exe>` (`create-playtest-shortcut.ps1` also supports `-Direct`, `-Editor`, `-Name`, and `-Destination`).

> **Tip:** From the Title Screen you can start a fresh journey in **Alderbrook Vale** with any of the 4 difficulty presets (`Story`, `Normal`, `Hard`, `Ironbound`) + optional **NG+ Mode**, load any saved playtest snapshot, or jump straight into the **Practice Golem Arena** / **3-Boss Rush Sandbox**.

---

### Controls Quick-Reference (Desktop & Gamepad / Steam Deck)

| Context | Action | Keyboard / Mouse | Gamepad / Steam Deck |
| :--- | :--- | :--- | :--- |
| **Global** | Toggle `F1` Rapid-Playtest Overlay | `F1` or `` ` `` | `L3 + R3` or `Select + R3` |
| **Exploration** | Move Party (Isometric 2.5D) | `WASD` / Arrow Keys | Left Stick / D-Pad |
| **Exploration** | Free Sprint (`1.55x`, 0 penalty) | `Shift` | `L2` |
| **Exploration** | Hot-Swap Active Field Leader (6 Heroes) | `Q` (Prev) / `Tab` or `R` (Next) | `L1` / `R1` |
| **Exploration** | Context Interact / Auto-Step Field Verb | `E` / `Enter` / `Space` | `A` (South) |
| **Exploration** | Field-Strike (EX Ambush / Instant Clear) | `F` / Left-Click | `X` (West) |
| **Exploration** | Campfire (Valley) / Regional World Map | `C` | `Y` (North) |
| **Exploration** | Open Skill Codex, Mentors, Party & Bonds | `M` | `Select` / View |
| **Combat (3+3)** | Cycle Front-Row Hero / Navigate Menus | `Q` / `Tab` / `R` / Mouse / Arrows | `L1` / `R1` / D-Pad |
| **Combat (3+3)** | Confirm Command / Cancel Sub-Menu | `E` / `Enter` / `Space` / `Esc` | `A` Confirm / `B` Back |
| **Combat (3+3)** | Toggle Playback Speed (`1x` / `2x` / `4x`) | `V` | `R2` |
| **Rhythm Fishing** | Twitch Lure on `100 BPM` Beat (`TECH 1–4`) | `E` / `Space` / `Enter` / Left-Click | `A` (South) |
| **Rhythm Fishing** | Strike / Roll Bite (during Luring) | `F` / Right-Click | `X` (West) |
| **Overlays & Modals** | Confirm / Close Overlay | `E` / `Enter` / Click / `Esc` | `A` Confirm / `B` Close |

---

### `F1` Rapid-Playtest Overlay & Live JSON Hot-Reload

Press **`F1`** (or `L3+R3` / `Select+R3` on controller) anywhere—Title Screen, 3D exploration, mid-combat, or inside any overlay—to open the 4-tab Rapid-Playtest Drawer:

1. **Warp & Combat:** 1-click teleports to every Sunspire Reach zone & landmark (`Alderbrook Vale`, `Campfire Hub`, `Fishing Hole`, `Hunting Grove`, `Hidden Aspect Shrine`, `Sunken Reliquary`, `Moral Choice Cradle`, `NG+ Solvayne Vault`, `Starter Haven`, and all 4 Haven plots), direct combat launchers for **Boss 1 (Swarmqueen)**, **Boss 2 (Aegis-Warden)**, **Boss 3 (Hollow Arbiter)**, **Practice Golem**, and **3-Boss Rush** (with optional **Opening EX Ambush** toggle), plus direct overlay shortcuts.
2. **Strain & Combat Tuning:** Live active + lingering Dragon Strain quick-sets (`0%`, `30%`, `55% Overdrive`, `85% Feral Brink`, `98% Edge`), full party HP/AP/Exhaustion restore, `1x / 2x / 4x` combat speed, live Difficulty switching (`Story / Normal / Hard / Ironbound`), **Neutral RNG (`0.50`)** lock, **Exact Combat Math Log** toggle, `NG+` toggle, and Moral Choice reset.
3. **Unlocks, Live Hot-Reload & Snapshots:** 1-click unlocks for all `3×4×3` Aspects, 3 Mentors, Party Skill Codex, Meals/Fishing supplies, Tier-2 Haven plots, `+3 Haven Ticks`, `+1000 Zenny`, Party Levels (`10 / 15 / 20`), Max Slice Bonds (`Rank 2`), and **Unlock All Slice Content**. Includes **Reload External `data/*.json` Live** (edit any of the 8 balance JSON files in `data/` and hot-reload safely without restarting Godot; invalid JSON preserves the previous valid database!) and deterministic disk snapshots (`slot_1`–`slot_3` + custom slots in `user://playtest_snapshots/`).
4. **Live Telemetry Console:** Filterable real-time feed of combat Damage/DPS, Directional & Buff-Broadcast Combos, Dragon Strain deltas, Phase-1 Reserve Vents, EX Turns, and Boss Disrupt breaks.

---

## Design North Star (All 14 Locked Systems Implemented in Slice)

`dracokith` synthesizes the highest peaks of classic and experimental JRPG craft into one cohesive, low-friction whole:

* **Modular Dragon Splicing & "Kith Resonance" Strain Siphoning:** Persistent multi-turn dragon forms spliced via a 3-slot Aspect Loom (`3 Chassis [incl. 5 Ally-Resonance Hybrids] × 4 Affinities × 3 Catalysts`) and governed by bounded AP (`12%/18%/25%` entry, `5%/8%/10%` upkeep) plus a **Per-Delve Recoverable Dragon Strain (`0%–100%`)** economy—where **allies actively siphon Dragon Strain** from both Front Row (fixed-element offensive Kith Arts) and Back Row (1 dedicated Phase-1 Reserve Vent order/round), including Lingering Delve Strain across fights.
* **Kinetic 3+3 Isometric Turn-Based Combat:** Visible roaming enemies with snappy field-strike Opening EX Ambushes and Instant Field-Clear (`>= 8` levels below) flowing into pure 6-member Front/Back isometric lanes, zero-cost swaps, deterministic Directional 4-Element & Buff-Broadcast Combos, Agility/Weight EX Turns, 5 free-swap Formations, Honest Boss Phase Pips/Barriers/Disrupt meters, and deterministic `Guard` OR `Weakness-Break` Azure Rune skill learning feeding a completely open Party Skill Codex.
* **Party-Driven Exploration & Five Optional Cozy Loops:** Zero-backtrack 6-hero field abilities across 3 interconnected 2.5D zones (with foreground wall-dither cutout shader), an intimate Diegetic Campfire hub (banter, cooking, Grounding Ritual, harmonious bonding), `100 BPM` Rhythm-Tactile Fishing & Kipp's Amphibious Barter + 6-Box Stamp Card, Wildlife Hunting & Foraging Grove, a Tactics Practice Golem & 3-Boss Rush Arena, and a Battle-Ticked Starter Frontier Haven reachable via Camp Fast-Beacon.
* **Pastoral Warmth Meets Anti-Dogmatic Mythic Tragedy:** A fully spoken male Dragon-kin lead (`Kael`), athletic feline best-bro (`Torin`, devoted to Mina at Amberhearth), and four distinct female companions (`Lyra`, `Brenna`, `Juno`, `Nyssa`) with harmonious pro-harem bonding, Task-Based Mentors with live `+10`-level growth projections & respec, a clearly telegraphed Reliquary Moral Choice with Ending Summary, and a *SOL*-inspired Replay-Rewarded NG+ Antagonist Perspective Vault (`vault_solvayne_echo_01`).

---

## Documentation & Design Corpus

### Phase 2 — Active `dracokith` Design & Math Specifications
* **[Phase 2A Architectural Decision Charter (LOCKED)](./docs/design/01-decision-charter.md)** — Authoritative lock of all 14 ratified systems, Godot 4 C# architecture, 2.5D visual/audio direction, combat, Kith Resonance Strain-Siphoning, cast/bonding, Haven, and narrative/NG+ decisions.
* **[Working Cast & Vertical Slice Specification ("All-Systems Micro-Continent")](./docs/design/02-working-cast-and-slice-spec.md)** — Canonical `snake_case` ID registry, 6-hero cast profiles & palettes, harmonious bond rules, Sunspire Reach 3-zone topology, and `F1` Playtest Overlay spec.
* **[Combat, Aspect Loom & Kith Resonance Math Specification](./docs/design/03-combat-and-kith-resonance-spec.md)** — Exact C# formulas for 4-phase 3+3 combat, Directional/Buff-Broadcast combos, Weight/AGL EX Turns, 3-Slot Aspect Loom & Strain math, Azure Rune learning, Task-Based Mentors, Fishing, Cooking, Haven, and JSON schemas.

### Phase 1 — Foundational *Breath of Fire* Research Corpus
An exhaustive, cross-verified 8-dossier research foundation analyzing every *Breath of Fire* mainline entry (*I–6*), primary developer/composer interviews, ROM-level mechanics, community ROM-hack QoL data, and modern spiritual-successor case studies:

* **[Breath of Fire Research Corpus — Master Executive Index & Reading Guide](./docs/research/breath-of-fire/README.md)** — Executive summary, corpus directory, and discipline-specific reading paths.
* **[`dracokith` Spiritual Successor Design Blueprint (Design North Star)](./docs/research/breath-of-fire/08-spiritual-successor-design-blueprint.md)** — Phase 1 architectural blueprint, System Synergy Web, deep-dive system foundations, and the 10-item Anti-Pattern Blacklist.
* **[Cross-Series Comparative Evolution & Systems Matrix (I–6)](./docs/research/breath-of-fire/07-comparative-evolution-and-systems-matrix.md)** — Exhaustive comparative matrices, Mermaid gameplay-loop evolution diagrams, and the 10-pillar DNA diagnostic.

---

## Repository Structure

```text
dracokith/
├── README.md
├── Dracokith.sln                                               # .NET 10 solution (Core, Tests, Godot)
├── playtest.cmd                                                # Double-clickable Windows playtest launcher (auto-builds C# when stale)
├── scripts/
│   ├── playtest.ps1                                            # Godot 4.8 (.NET) discovery, incremental C# build, and playtest/editor/smoke launcher
│   └── create-playtest-shortcut.ps1                            # Creates Windows Desktop shortcut (.lnk) pointing to this repo
├── data/                                                       # 8 external hot-reloadable JSON balance tables
│   ├── aspects.json                                            # 3 Chassis, 5 Bond Hybrids, 4 Affinities, 3 Catalysts, Strain rules
│   ├── enemies.json                                            # 9 enemies/bosses/Practice Golem & 9 encounter packs
│   ├── haven.json                                              # 4 battle-ticked Haven plots, 4 residents, recipes & Arena Rush
│   ├── heroes.json                                             # 6 found-family heroes, palettes, stats, field verbs & Kith links
│   ├── items_and_crafting.json                                 # Weapons, armors, accessories, consumables, reagents, meals & fishing
│   ├── mentors.json                                            # 3 Task-Based Mentors, Creeds, growth deltas & 9 tracked feats
│   ├── skills.json                                             # 96 skills (Base, Kith Arts, Reserve Vents, Dragon, Codex, Fusions)
│   └── world_slice.json                                        # 3 zones, 9 obstacles, 4 forage nodes, shrine, vignettes, moral choice & NG+ vault
├── src/
│   └── Dracokith.Core/                                         # Pure .NET 10 deterministic RPG engine (zero Godot dependencies)
│       ├── Combat/                                             # CombatEngine, ComboResolver, ExTurnCalculator, FormationRules, StatusEngine, EnemyAi
│       ├── Data/                                               # BalanceDatabase & hot-reloadable BalanceDataLoader
│       ├── Dragon/                                             # AspectLoomEngine, StrainEngine, KithResonanceEngine, HeroStatCalculator
│       ├── MetaLoops/                                          # FishingEngine, CookingEngine, HuntingForagingEngine, HavenEngine
│       ├── Models/                                             # CanonicalIds, Enums, GameState, CombatState, TelemetryModels & schemas
│       ├── Progression/                                        # SkillCodexEngine, MentorEngine, BondEngine
│       ├── Rng/                                                # SplitMix64Rng & NeutralDeterministicRng
│       └── World/                                              # MicroContinentEngine & PlaytestDebugService
├── tests/
│   └── Dracokith.Core.Tests/                                   # 38 xUnit automated tests covering all 14 locked systems
│       ├── CombatAndComboTests.cs
│       ├── DragonAndKithResonanceTests.cs
│       ├── MicroContinentEndToEndTests.cs
│       └── ProgressionAndMetaLoopsTests.cs
├── godot/                                                      # Godot 4.8 (.NET / C#) playable vertical slice project
│   ├── project.godot                                           # 1280x720 GL Compatibility, GameSession & Audio autoloads, dual KB/Gamepad InputMap
│   ├── Dracokith.csproj                                        # Godot.NET.Sdk/4.8.0 (net10.0) referencing Dracokith.Core
│   ├── assets/shaders/                                         # billboard_sprite_25d.gdshader & wall_dither_cutout.gdshader
│   ├── scenes/
│   │   ├── Main.tscn                                           # Top-level scene orchestrator
│   │   ├── world/                                              # PastoralValley.tscn, AncientMiniRuins.tscn, StarterHaven.tscn
│   │   ├── combat/                                             # IsometricCombatArena.tscn
│   │   └── ui/                                                 # TitleScreen, CombatHud, AspectLoomModal, 6 Cozy/System Overlays, PlaytestDebugOverlay
│   └── scripts/
│       ├── App/                                                # GameSession, MainController, TitleScreenController, ProceduralAudioEngine, ProceduralSpriteFactory, UiThemeFactory
│       ├── World/                                              # ZoneBase3D, IsometricCamera3D, PlayerPartyController3D, RoamingEnemy3D, InteractableNode3D, ExplorationHud & 3 zones
│       ├── Combat/                                             # IsometricCombatArenaController, CombatBillboardActor3D, CombatHudController, AspectLoomModalController
│       ├── Systems/                                            # OverlayBase & Campfire, Fishing/Barter, Haven, Codex/Mentor, Dialogue/Bond, WorldMap controllers
│       └── Debug/                                              # PlaytestDebugOverlayController (F1) & HeadlessSmokeTest (--smoke-test)
└── docs/
    ├── design/
    │   ├── 01-decision-charter.md                              # LOCKED Phase 2A Architectural Decision Charter
    │   ├── 02-working-cast-and-slice-spec.md                   # Working Cast, Canonical IDs & Sunspire Reach Slice Spec
    │   └── 03-combat-and-kith-resonance-spec.md                # Deterministic Combat, Aspect Loom & Meta-Loop Math Spec
    └── research/
        └── breath-of-fire/                                     # Complete 8-dossier Phase 1 Breath of Fire Research Corpus
            ├── README.md                                       # Master Executive Index & Reading Guide
            ├── 01-bof1-and-bof2-16bit-era.md                   # BoF I & II (1993–1995) systems & history
            ├── 02-bof3-ps1-golden-era.md                       # BoF III (1997) systems & history
            ├── 03-bof4-ps1-pinnacle.md                         # BoF IV (2000) systems & history
            ├── 04-bof5-dragon-quarter-and-bof6.md              # BoF V (2002) & BoF 6 (2016) teardown
            ├── 05-art-audio-worldbuilding-narrative.md         # Visuals, music, clans & tonal alchemy
            ├── 06-player-sentiment-reception-and-community.md  # Reception, polls, ROM hacks & benchmarks
            ├── 07-comparative-evolution-and-systems-matrix.md  # Cross-series matrices & loop diagrams
            └── 08-spiritual-successor-design-blueprint.md      # Phase 1 Design North Star blueprint
```
