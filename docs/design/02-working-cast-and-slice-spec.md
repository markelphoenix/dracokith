# `dracokith` — Working Cast & Vertical Slice Specification ("All-Systems Micro-Continent")

> **Status:** **CANONICAL SPECIFICATION** (Updated for 6-Stage Organic Recruitment & *BoF III/IV* Combat UX; Binding for Data, Core Engine & Godot 4 Vertical Slice)  
> **Governing Charter:** [`01-decision-charter.md`](./01-decision-charter.md) (100% Locked — Zero Drift)  
> **Companion Math & Schema Spec:** [`03-combat-and-kith-resonance-spec.md`](./03-combat-and-kith-resonance-spec.md)  
> **Companion UI & Onboarding Spec:** [`04-combat-ui-and-onboarding-spec.md`](./04-combat-ui-and-onboarding-spec.md)  
> **IP Hygiene Mandate:** 100% original intellectual property (`Vaelora`, `Sunspire Reach`, original cast/clans/deities). Honors classic *Breath of Fire* archetype silhouettes and tonal alchemy without reusing any Capcom IP, names, or lore.

---

## 1. Vertical Slice Mandate & 14-System Coverage Matrix

The `dracokith` playable vertical slice is set in **Sunspire Reach** (`region_sunspire_reach`) and ships with **two complementary entry modes** so first-time players experience authentic *Breath of Fire III/IV* incremental discovery while QA and developers retain instant full-roster sandbox access:
- **Default — `StoryCampaign` (*Start New Adventure*, `GameState.CreateStoryCampaignStart`):** A brisk **20–30 minute 6-Stage `Travel → Story Beat → Recruit` organic arc** starting with Solo `hero_kael` (Lv 10), where companions and mechanics layer on naturally one beat at a time across Stages `0..5`.
- **QA / Sandbox — `VerticalSliceSandbox` (*Full-Roster Sandbox (Lv 10)*, `GameState.CreateVerticalSliceDefault`):** Preserves the instant all-6-hero Lv 10 full-unlock testbed via the Title Screen secondary CTA and the `F1` Playtest Overlay (`AdvanceToStoryStage` / `UnlockAllCampaignProgression`).

Every single one of the **14 locked systems** ratified in [`01-decision-charter.md`](./01-decision-charter.md) is playable end-to-end with zero cut corners and zero charter drift:

| # | Locked Charter System | Vertical Slice Expression (Organic `StoryCampaign` & `VerticalSliceSandbox`) | Primary Zone(s) |
| :-: | :--- | :--- | :--- |
| **1** | **Visible Roaming Encounters & Simple Field-Strike** | Scripted Stage-0 ridge encounter (`pack_valley_scout`, `is_roaming: false`) plus visible patrolling packs (`pack_valley_weak`, `pack_valley_boars`, `pack_valley_kites`, `pack_ruins_sentinels`, `pack_ruins_mites`), simple field-strike Opening EX Ambush, and Instant Field-Clear (`>= 8` levels below). **Zero step-RNG; zero field traps or stealth bait.** | `zone_pastoral_valley`, `zone_ancient_ruins` |
| **2** | **Zero-Backtrack Roster Field Verbs (`1→6`)** | Instant `L1`/`R1` leader cycle + auto context prompt across **6 Valley obstacles/secrets** + **3 Ruins puzzles**. Verbs unlock organically as each companion joins (`1→6`), showing warm diegetic hints on obstacles needing unrecruited companions; all 6 active immediately in `VerticalSliceSandbox`. | `zone_pastoral_valley`, `zone_ancient_ruins` |
| **3** | **Pure 3+3 Kinetic Isometric Combat (Variable `1..6`)** | Dynamic variable party size `1..6` (`PartyState.EmptySlot = -1`) scaling seamlessly into pure 3 Front / 3 Back lanes (**zero spatial hazards or knockback displacement**), organically unlocking Back Row, zero-cost swaps, Back-Row `CP` regen (`12%–20%` AP + `5%` HP), passive Reserve Assists, and Emergency Vault (`Rattled`) at Stage 3 (`+hero_brenna`); 100% Universal EXP across all recruited heroes + Party XP Bank (zero bench rot because recruits join at `PartyLeaderLevel`). | All Combat Zones + Haven Arena |
| **4** | **Full *BoF III + IV* Tactical Stack** | Slim Top Initiative Ribbon with live Chain Brackets, deterministic Directional `Fire -> Wind -> Water -> Earth -> Fire` (+ `Radiant`/`Umbral` amps) & Buff-Broadcast Combos (Stage 1+), Weight/AGL EX Turns (`>= 1.75x Avg` & `>= Max`, 1-round CD), and 5 Free-Swap Formations (Stage 2+; locked to `formation_standard` at `Party == 1`). | All Combat Zones + Haven Arena |
| **5** | **3-Slot Modular Aspect Loom & Recoverable Strain** | **3 Chassis** (`Whelp`, `Vanguard`, `Bond` w/ 5 Ally Hybrids) × **4 Affinities** (`Ember`, `Gale`, `Tide`, `Stone`) × **3 Catalysts** (`Invert`, `Ascend`, `Anchor`); bounded AP (`12%/18%/25%` entry, `5%/8%/10%` upkeep); Blended Breath; `0%–100%` Per-Delve Strain + opt-in *Ironbound*. Awakens at Stage 2 (`+hero_lyra`) and expands organically across Stages 2–5 + `shrine_stone_bastion` (default aspects unlocked immediately in `VerticalSliceSandbox`). | All Combat + `shrine_stone_bastion` |
| **6** | **Any-Row Kith Resonance (Strain Siphoning)** | Front-Row **Fixed-Element** Kith Arts (`15–35` Strain, Stage 2 `+hero_lyra`) + Back-Row **1 Dedicated "Reserve Vent" Order/Round** (Stage 3 `+hero_brenna`) + **Lingering Delve Strain Carryover** tappable even in human form. | Sequential fights in `zone_ancient_ruins` |
| **7** | **Deterministic Enemy Skill Learning & Open Codex** | Free `0-AP` `Scan` (`QuickInspect`), Azure Rune badge, **Guard OR Weakness-Break** (`1–2` Insight Pips, zero RNG) -> **completely open Party Skill Codex** (8 active slots, free Camp slotting, **zero singleton caps**). Opens at Stage 1 (`beat_01_recruit_torin`, coinciding with the first Azure Rune encounter `pack_valley_boars`) and Frame 1 in `VerticalSliceSandbox`. | All Combat + `camp_alder_hearth` |
| **8** | **Transparent Task-Based Mentors & Respec** | **3 Task-Based Mentors** with tracked feat thresholds, visible bounded growth curves (+10-level preview), passive Creeds, free Camp switching, and Haven Growth Respec Shrine. Unlocks organically starting Stage 3 (`mentor_halda` Stage 3, `mentor_osric` Stage 4, `mentor_vess` Stage 5; default `mentor_osric` unlocked in `VerticalSliceSandbox`). | All 3 Zones + `plot_respec_shrine` |
| **9** | **Rhythm-Tactile Fishing & Amphibious Barter** | Underwater depth strata (`shallow`/`mid`/`deep`), 2 rods, 4 lures, 6 species, `100 BPM` beat-luring (`TECH 1–4`), tension reeling, 6-box Stamp Card, Amphibious Barter Trader. Unlocks organically at Stage 4 (`beat_04_recruit_juno`, `feature_cozy_loops`; open immediately in `VerticalSliceSandbox`). | `fish_hole_alder_bend` (`zone_pastoral_valley`) |
| **10** | **Wildlife Hunting & Foraging Grove** | Companion field-verb gathering nodes yielding game meat, wild herbs, and spice reagents for Campfire Cooking and Haven crafting. Opens fully at Stage 4 (`feature_cozy_loops`; open immediately in `VerticalSliceSandbox`). | `grove_alder_glade` (`zone_pastoral_valley`) |
| **11** | **Diegetic Campfire Hub, Cooking & Bonding** | Dynamic `1..6` recruited heroes animating around the fire, reactive banter, **1 bond vignette per companion** (harmonious pro-harem across 4 female heroes + loyal bro-bond w/ Torin, isolated to recruited heroes), Out-of-Combat Party Lineup & Formation Editor, 1 active per-delve Camp Meal (Stage 4), Strain Grounding Ritual, Loadout Desk, Haven Fast-Beacon (Stage 3). Opens Stage 2 (`feature_campfire_loops`; open immediately in `VerticalSliceSandbox`). | `camp_alder_hearth` (`zone_pastoral_valley`) |
| **12** | **Starter Physical Frontier Haven** | World-map reachable + Camp Fast-Beacon; battle-ticked construction (**4 buildable plots**, **4 reassignable residents**, zero permadeath/lockouts); Forge/Curio Shop; Fieldcraft/Fishing Supplier; **Combat Arena / Boss Rush & Tactics Practice Golem**; Respec Shrine. (**No abstract 50-floor roguelike Spire.**) Unlocks organically at Stage 3 (`beat_03_recruit_brenna_reserve`, `feature_haven_hub`; open immediately in `VerticalSliceSandbox`). | `zone_frontier_haven` |
| **13** | **3 Contrasting Boss Archetypes & 4 Difficulty Presets** | (1) Elemental-Reactive Swarm Boss, (2) Flat-Barrier Guardian, (3) Status-Vulnerable Multi-Phase Duelist — tuned for **Tactically Engaging Normal** plus **Story**, **Hard**, and **Ironbound** presets. Accessible organically at Stage 5 (`zone_ancient_ruins`) and immediately in `VerticalSliceSandbox`. | `zone_ancient_ruins` + `plot_arena` |
| **14** | **Telegraphed Moral Choice & NG+ Perspective Vault** | Clear non-hidden moral decision at the Reliquary Core affecting ending flags & companion reactions + Replay-Rewarded NG+ Antagonist Perspective Vault Stub (`vault_solvayne_echo_01`). | `zone_ancient_ruins` |

---

## 2. Master Canonical `snake_case` Identifier Registry

Every JSON author (`data/*.json`), C# simulation module (`Dracokith.Core`), and Godot 4 scene script **MUST** use these exact `snake_case` IDs verbatim. Zero aliases, zero ad-hoc renaming.

### 2.1 Playable Heroes & Field Verbs
| Canonical Hero ID | Display Name | Field Verb ID | Field Verb Display Name | Fixed Element(s) |
| :--- | :--- | :--- | :--- | :--- |
| `hero_kael` | Kael Vyrn | `verb_blade_slash` | Blade Slash / Resonance Cut | `physical` (All Loom Affinities) |
| `hero_lyra` | Lyra Solis | `verb_updraft_glide` | Updraft Glide / High-Sight | `wind`, `radiant` |
| `hero_torin` | Torin Varro | `verb_pick_lock` | Pick Lock / Track Scent | `wind` |
| `hero_brenna` | Brenna Korr | `verb_heavy_push` | Heavy Push / Smash | `earth` |
| `hero_juno` | Juno Greaves | `verb_trick_shot` | Trick Shot / Tech Relay | `fire` |
| `hero_nyssa` | Nyssa Orin | `verb_aquatic_dive` | Aquatic Dive / Root Commune | `water`, `umbral` |

### 2.2 Zones, Landmarks & Interactables (`data/world_slice.json`)
| Category | Canonical ID | Zone | Display Name & Function |
| :--- | :--- | :--- | :--- |
| **Zones (3)** | `zone_pastoral_valley` | — | **Alderbrook Vale** (Register 1 Pastoral Hub & Overworld) |
| | `zone_ancient_ruins` | — | **Sunken Reliquary of Veyl** (Register 3/4 Magitech Sub-Dungeon) |
| | `zone_frontier_haven` | — | **Hearthward Haven** (Register 2 Frontier Settlement) |
| **Core Hubs (4)** | `camp_alder_hearth` | `zone_pastoral_valley` | **Alderbrook Sanctuary Hearth** (Diegetic Campfire Hub) |
| | `grove_alder_glade` | `zone_pastoral_valley` | **Sunleaf Hunting & Foraging Grove** |
| | `fish_hole_alder_bend` | `zone_pastoral_valley` | **Alder Bend Fishing Pier** (+ `npc_kipp_barter`) |
| | `shrine_stone_bastion` | `zone_pastoral_valley` | **Hidden Aspect Shrine: Monolith of Anchor & Stone** |
| **Valley Obstacles (6)** | `obs_valley_bramble_gate` | `zone_pastoral_valley` | Thorn-choked shrine trail (`verb_blade_slash`) |
| | `obs_valley_cliff_chasm` | `zone_pastoral_valley` | Broken stone span to outlook chest (`verb_updraft_glide`) |
| | `obs_valley_locked_cache` | `zone_pastoral_valley` | Ironbound supply strongbox + fox-scent trail (`verb_pick_lock`) |
| | `obs_valley_cracked_boulder` | `zone_pastoral_valley` | Collapsed shale blocking Hidden Aspect Shrine (`verb_heavy_push`) |
| | `obs_valley_distant_winch` | `zone_pastoral_valley` | Cross-river drawbridge lever (`verb_trick_shot`) |
| | `obs_valley_sunken_pool` | `zone_pastoral_valley` | Submerged reed-cache & Whispering Elder Tree (`verb_aquatic_dive`) |
| **Forage Nodes (4)** | `forage_sun_hare` | `zone_pastoral_valley` | Darting Sun-Hare (`grove_alder_glade`, `verb_trick_shot` -> `reagent_venison_cut` ×2) |
| | `forage_truffle_patch` | `zone_pastoral_valley` | Scent-Hidden Truffle Patch (`grove_alder_glade`, `verb_pick_lock` -> `reagent_ember_pepper` ×2) |
| | `forage_orchard_tree` | `zone_pastoral_valley` | Orchard Fruit Tree (`grove_alder_glade`, `verb_heavy_push` -> `reagent_orchard_berry` ×2) |
| | `forage_dew_spring` | `zone_pastoral_valley` | Dew-Moss Spring (`grove_alder_glade`, `verb_aquatic_dive` -> `reagent_sunleaf_herb` ×2) |
| **Ruins Puzzles (3)** | `obs_ruins_conduit_relay` | `zone_ancient_ruins` | Oxidized magitech laser-prism relay (`verb_trick_shot`) |
| | `obs_ruins_obelisk_seal` | `zone_ancient_ruins` | Resonant Dragon Obelisk lock (`verb_blade_slash`) |
| | `obs_ruins_flooded_sluice` | `zone_ancient_ruins` | Submerged coolant valve + heavy bulkhead (`verb_aquatic_dive` + `verb_heavy_push`) |
| **Narrative Nodes (2)** | `choice_reliquary_seal` | `zone_ancient_ruins` | **Telegraphed Moral Choice:** The Stasis Cradle of Veyl |
| | `vault_solvayne_echo_01` | `zone_ancient_ruins` | **NG+ Antagonist Perspective Vault Stub:** *Archon Solvayne's Log 01* |
| **Recruit NPCs (5)** *(StoryCampaign)* | `npc_recruit_torin` | `zone_pastoral_valley` | Pre-recruitment Torin Varro landmark NPC (Alderbrook Ranger Trail / `beat_01_recruit_torin`) |
| | `npc_recruit_lyra` | `zone_pastoral_valley` | Pre-recruitment Lyra Solis landmark NPC (Sanctuary Hearth / `beat_02_recruit_lyra_loom`) |
| | `npc_recruit_brenna` | `zone_pastoral_valley` | Pre-recruitment Brenna Korr landmark NPC (Western Haven Road / `beat_03_recruit_brenna_reserve`) |
| | `npc_recruit_juno` | `zone_pastoral_valley` | Pre-recruitment Juno Greaves landmark NPC (Alder Brook Drawbridge / Pier / `beat_04_recruit_juno`) |
| | `npc_recruit_nyssa` | `zone_pastoral_valley` | Pre-recruitment Nyssa Orin landmark NPC (Whispering Waterfall Pool / Reliquary Threshold / `beat_05_recruit_nyssa_bond`) |

### 2.3 Enemies, Bosses & Encounter Packs (`data/enemies.json`)
| Category | Canonical ID | Display Name | Archetype / Slice Role |
| :--- | :--- | :--- | :--- |
| **Intro Solo Pack** *(StoryCampaign)* | `pack_valley_scout` | Alderbrook Ridge Scout (Lv 8) | Scripted Stage 0 Solo-Kael intro battle (`zone_pastoral_valley`, `pack_level: 8`, `par_rounds: 3`, `is_boss_encounter: false`, `is_roaming: false`, `base_exp: 130`, `enemy_ids: ["enemy_thorn_boar"]`; `10 - 8 = 2 < 8` avoids Instant Field-Clear; crisp 2–3 round Battle 1 — 3 rounds baseline with `Ember Cut` at neutral RNG against `310 HP`) |
| **Weak Mob (Field-Clear)** | `enemy_meadow_slime` | Dewdrop Hopper (Lv 2) | Roaming pack `pack_valley_weak` (`>= 8` levels below Lv 10 -> Instant Field-Clear) |
| **Valley Normal Foes** | `enemy_thorn_boar` | Briar Tusk (Lv 9) | Roaming pack `pack_valley_boars` (Fire weak; Azure Rune: `skill_codex_gore_rush`) |
| | `enemy_gale_harpy` | Windcrest Kite (Lv 9) | Roaming pack `pack_valley_kites` (Earth weak; Azure Rune: `skill_codex_tailwind_step`) |
| **Ruins Normal Foes** | `enemy_copper_drone` | Oxidized Sentinel (Lv 10) | Sequential Ruins pack `pack_ruins_sentinels` (Water weak; Azure Rune: `skill_codex_arc_jolt`) |
| | `enemy_spore_mite` | Blight Mite (Lv 10) | Ruins pack `pack_ruins_mites` & Swarm Boss adds (Fire/Wind weak) |
| **3 Contrasting Bosses** | `boss_mire_broodmother` | Blight-Husk Swarmqueen (Lv 11) | **Boss 1:** Elemental-Reactive Swarm Boss (`pack_boss_swarm`, 2 Phase Pips) |
| | `boss_aegis_warden` | Reliquary Aegis-Warden (Lv 12) | **Boss 2:** Flat-Barrier Guardian (`pack_boss_warden`, 2 Phase Pips) |
| | `boss_hollow_arbiter` | Thalor, Hollow Arbiter (Lv 13) | **Boss 3:** Status-Vulnerable Multi-Phase Duelist (`pack_boss_duelist`, 3 Phase Pips) |
| **Practice Dummy** | `enemy_practice_golem` | Hearthward Tactics Golem (Lv 10) | Regenerating live combo/DPS/Strain dummy (`pack_haven_golem`) |

### 2.4 Aspect Loom, Mentors, Haven, Fishing, Meals & Presets
| Domain | Canonical IDs |
| :--- | :--- |
| **Formations (5)** | `formation_standard`, `formation_vanguard`, `formation_bulwark`, `formation_relay`, `formation_sanctum` |
| **Aspect Chassis (3)** | `chassis_whelp`, `chassis_vanguard`, `chassis_bond` |
| **Ally Hybrids (5)** | `hybrid_lyra`, `hybrid_torin`, `hybrid_brenna`, `hybrid_juno`, `hybrid_nyssa` |
| **Aspect Affinities (4)** | `affinity_ember`, `affinity_gale`, `affinity_tide`, `affinity_stone` |
| **Aspect Catalysts (3)** | `catalyst_invert`, `catalyst_ascend`, `catalyst_anchor` |
| **Task Mentors (3)** | `mentor_vess` (Vessira — Combo Tactician), `mentor_osric` (Old Osric — Naturalist/Angler), `mentor_halda` (Halda — Haven Architect) |
| **Haven Plots (4)** | `plot_forge`, `plot_fieldcraft`, `plot_arena`, `plot_respec_shrine` |
| **Haven Residents (4)** | `resident_bram`, `resident_tilli`, `resident_corvo`, `resident_sable` |
| **Key NPCs (2)** | `npc_kipp_barter` (Amphibious Barter Trader), `npc_respec_keeper` (Archivist Orlo) |
| **Fishing Rods (2)** | `rod_willow_caster`, `rod_river_carbon` |
| **Fishing Lures (4)** | `lure_topwater_popper`, `lure_minnow_spinner`, `lure_iron_jig`, `lure_brass_coin` |
| **Fish Species (6)** | `fish_sun_dace`, `fish_brook_trout`, `fish_amber_perch`, `fish_river_bass`, `fish_crag_catfish`, `fish_gilded_koi` |
| **Forage/Hunt Reagents (4)** | `reagent_venison_cut`, `reagent_sunleaf_herb`, `reagent_ember_pepper`, `reagent_orchard_berry` |
| **Campfire Meals (4)** | `meal_river_charred_bass`, `meal_spiced_steppe_stew`, `meal_sweet_orchard_tart`, `meal_gilded_broth` |
| **Difficulty Presets (4)** | `difficulty_story`, `difficulty_normal`, `difficulty_hard`, `difficulty_ironbound` |
| **Moral Choice Outcomes (2)** | `moral_release_remnants` (*Shatter the Cradle — Mortal Freedom*), `moral_preserve_archive` (*Tap the Cradle — Measured Stewardship*) |

### 2.5 Equipment, Accessories, Consumables, Vignettes & Arena Challenges
| Domain | Canonical IDs |
| :--- | :--- |
| **Starting Weapons (6)** | `wpn_kael_saber`, `wpn_lyra_sunrod`, `wpn_torin_daggers`, `wpn_brenna_maul`, `wpn_juno_carbine`, `wpn_nyssa_lantern` |
| **Starting Armors (6)** | `arm_traveler_cloak`, `arm_skykin_vestment`, `arm_felkin_jerkin`, `arm_ironhorn_plate`, `arm_gearwright_coat`, `arm_porcelain_mantle` |
| **Forge Upgrade Gear (2)** | `wpn_iron_saber` (Tier-1 Forge saber), `arm_frontier_brigandine` (*Hearthward Brigandine* — Tier-1 Forge universal armor wearable by any hero) |
| **Tactical Accessories (10)** | `acc_gale_feather` (Cliff chest), `acc_combo_band` (Forge T2), `acc_strain_stabilizer` (Forge T2), `acc_featherweight_harness` (Forge T2), `acc_angler_cork_ring` (3 Stamps), `acc_tide_metronome` (6 Stamps), `acc_arena_crest` (Boss Rush), `acc_unbound_crest` (Moral: Defiance), `acc_archive_lens` (Moral: Stewardship), `acc_solvayne_prism` (NG+ Vault) |
| **Consumables (2)** | `consumable_herb_salve` (Heal HP), `consumable_ether_tonic` (Restore AP) *(Note: caught fish also act as combat consumables; **ZERO** field traps, stealth bait, or Skill Ink!)* |
| **Bond Vignettes (5)** | `vignette_lyra_01`, `vignette_torin_01`, `vignette_brenna_01`, `vignette_juno_01`, `vignette_nyssa_01` |
| **Arena Gauntlets (1)** | `arena_boss_rush` (Sequential 3-Boss Rush: `pack_boss_swarm` -> `pack_boss_warden` -> `pack_boss_duelist`) |

### 2.6 Story Beats, Canonical Feature Flags & Start Modes (`data/world_slice.json` & `Dracokith.Core.Models`)
| Domain | Canonical IDs / Symbols |
| :--- | :--- |
| **Story Beats (6)** | `beat_00_valley_arrival`, `beat_01_recruit_torin`, `beat_02_recruit_lyra_loom`, `beat_03_recruit_brenna_reserve`, `beat_04_recruit_juno`, `beat_05_recruit_nyssa_bond` |
| **`CanonicalFeatureFlags` (13)** | `feature_basic_combat`, `feature_hero_skills`, `feature_scan_codex`, `feature_elemental_combos`, `feature_dragon_loom`, `feature_formations`, `feature_kith_resonance`, `feature_reserve_lanes`, `feature_campfire_loops`, `feature_mentors_codex`, `feature_haven_hub`, `feature_fast_travel`, `feature_cozy_loops` |
| **`GameStartMode` (2)** | `StoryCampaign` (default organic 6-stage adventure via `GameState.CreateStoryCampaignStart`) · `VerticalSliceSandbox` (instant Lv 10 6-hero sandbox via `GameState.CreateVerticalSliceDefault`) |
| **`StoryBeatTriggerType` (7)** | `Manual`, `OnZoneEnter`, `OnPackDefeated`, `OnObstacleCleared`, `OnInteractLandmark`, `OnCampRest`, `OnShrineLooted` |

---

## 3. Working Cast Bible (The 6 Found-Family Heroes)

In default **`StoryCampaign`** mode (`GameState.CreateStoryCampaignStart`), `hero_kael` begins solo at Stage 0 (Lv 10) and organically recruits all five companions (`hero_torin` → `hero_lyra` → `hero_brenna` → `hero_juno` → `hero_nyssa`) via the 6-Stage **`Travel → Story Beat → Recruit`** loop across Sunspire Reach. Every newly recruited companion joins at `PartyLeaderLevel` with default equipment equipped and Bond Rank 1 initialized, immediately entering 100% Universal EXP sharing—guaranteeing **zero bench rot and zero Camp-swap backtracking once recruited**. Slot assignment differs cleanly by start mode:
- **`StoryCampaign` Default Join Layout (`AssignHeroToFirstOpenSlot`):** Front `[Kael(0), Torin(1), Lyra(2)]` / Back `[Brenna(3), Juno(4), Nyssa(5)]` (vacant slots hold `PartyState.EmptySlot = -1`; Aspect & Mentor rosters start empty and unlock organically across Stages 2–5 + `shrine_stone_bastion`).
- **`VerticalSliceSandbox` Default Layout (`GameState.CreateVerticalSliceDefault` / `data/heroes.json` `starting_slot`):** Front `[Kael(0), Brenna(1), Lyra(2)]` / Back `[Torin(3), Juno(4), Nyssa(5)]`, loading all `unlocked_by_default` Aspects (`data/aspects.json`) and `mentor_osric` (`data/mentors.json`) immediately while preserving `affinity_stone` and `catalyst_anchor` as `shrine_stone_bastion` discoveries in both modes.

Silhouettes follow Yoshikawa-inspired watercolor harmony paired with crisp joint/garment segmentation so every hero reads instantly in both 2.5D greybox blocks and future hi-bit pixel art.

### 3.1 Cast Overview & 2.5D Greybox Palette Spec

| Hero ID | Name & Lineage | Gender & Build | Primary Hex | Secondary Hex | Accent Hex | Silhouette Shape (Greybox) |
| :--- | :--- | :--- | :---: | :---: | :---: | :--- |
| `hero_kael` | **Kael Vyrn** *(Dragon-Kin)* | Male, lean swordsman (21) | `#3B5B8A` (Indigo Cloak) | `#D99B52` (Ochre Leather) | `#38D4E8` (Draconic Azure) | Swept scarf + curved saber + collar rune-glow |
| `hero_lyra` | **Lyra Solis** *(Skykin)* | Female, graceful/attractive (20) | `#E8ECF2` (Ivory Plume) | `#4C88C4` (Cerulean Sash) | `#F2C94C` (Sun-Gold Crest) | Articulated feathered wings + sun-rod |
| `hero_torin` | **Torin Varro** *(Felkin)* | Male, athletic/lean (22) | `#C87D44` (Tawny Fur) | `#3D6B4F` (Forest Scarf) | `#F0B45B` (Amber Eyes) | Striped feline ears/tail + twin curved daggers |
| `hero_brenna` | **Brenna Korr** *(Ironhorn Clan)* | Female, tall/commanding/attractive (24) | `#A84A32` (Terracotta Plate) | `#D4A76A` (Burnished Bronze) | `#68A357` (Jade Plume) | Curved ram-crest horns + heavy tower-maul |
| `hero_juno` | **Juno Greaves** *(Gearwright)* | Female, sharp/charming/attractive (21) | `#B8432E` (Crimson Coat) | `#5B4B49` (Workshop Slate) | `#FF9E3D` (Brass Goggles/Flame) | Brass brow-goggles + copper-coil rotary carbine |
| `hero_nyssa` | **Nyssa Orin** *(Relic-Vessel / Botanical)* | Female, alluring/ethereal (ageless) | `#2F7A70` (Deep Jade) | `#E6DFD1` (Porcelain Filigree) | `#9B6BFF` (Umbral Blossom) | Flowing vine-hair + porcelain pauldrons + lantern staff |

### 3.2 Individual Character Profiles, Personalities & Arcs

#### 1. `hero_kael` — Kael Vyrn *(Fully Spoken Male Dragon-Kin Protagonist)*
- **Personality & Voice:** Grounded, warm-hearted, quietly sharp, and **fully spoken** across campfire banter, moral arguments, and companion vignettes. Unlike a silent blank slate, Kael jokes freely with Torin, listens intently to his companions' histories, and speaks with dry steel whenever paternalistic dogma threatens mortal freedom.
- **Role & Field Verb:** Balanced vanguard & anchor of the **3-Slot Aspect Loom** (all 4 Affinities in slice). Field verb **`verb_blade_slash` (*Blade Slash / Resonance Cut*)** slices bramble barricades, triggers crystal switches, and awakens Dragon Obelisks.
- **Arc Hook:** Carries an unsealed Dragon-Heart splinter that pulls him toward Precursor Reliquaries—and dreads losing himself to Strain until he realizes his companions can literally *share the fire* through Kith Resonance.

#### 2. `hero_lyra` — Lyra Solis *(Attractive Female Winged Co-Lead)*
- **Personality & Agency:** Radiant, quick-witted, and fiercely independent—an exiled Sky-Aerie diplomat-scholar who rejected her elders' cold neutrality toward surface suffering. Challenges Kael when he gets reckless and stands as his moral co-lead, never a passive damsel.
- **Role & Fixed Elements:** Aerial caster/support anchor; Fixed Elements **Wind / Radiant**. Field verb **`verb_updraft_glide` (*Updraft Glide / High-Sight*)** vaults chasms and raises camera vantage to expose hidden paths.
- **Campfire Bond Vignette (`vignette_lyra_01` — *"Feathers Above the Smog"*):** Lyra trims a scorched pinion by the fire after the party glimpses the Sunken Reliquary's copper spires. She confides why she left the Sky-Aerie and gently presses Kael's hand to her collarbone to steady his lingering draconic pulse—opening a warm, reciprocal romance thread (`bond_rank` 1 -> 2).

#### 3. `hero_torin` — Torin Varro *(Athletic/Lean Male Feline Best-Bro — Zero Romantic Rivalry)*
- **Personality & Loyalty:** Sun-striped Felkin scout with effortless agility, mischievous grin, and ride-or-die loyalty to Kael. **Torin is joyfully devoted to his sweetheart Mina waiting back at his terraced mountain village, Amberhearth**—completely eliminating romantic love-triangle friction while making his brotherhood with Kael feel richly adult and grounded.
- **Role & Fixed Element:** High-speed EX-Turn engine and Wind physical striker; Fixed Element **Wind**. Field verb **`verb_pick_lock` (*Pick Lock / Track Scent*)** cracks locked strongboxes and illuminates hidden game/forage trails.
- **Campfire Bro-Bond Vignette (`vignette_torin_01` — *"Carving for Amberhearth"*):** Torin whittles a tiny river-stone pendant by the fire to mail home to **Mina** once Haven's courier route opens. He teases Kael about how the four women in camp keep hovering around him whenever his Dragon Strain flares, then clinks mugs with Kael in an unshakable pact: *"You keep us breathing down in those ruins, brother, and I'll make sure you're best man when Mina finally makes me put down my knives."*

#### 4. `hero_brenna` — Brenna Korr *(Attractive Female Heavy Armored / Beast Vanguard)*
- **Personality & Presence:** Tall, statuesque, warm-laughing Ironhorn warrior whose sculpted plate and curved ram-crest horns radiate effortless authority. Proud of her clan's smithing traditions, fiercely protective of smaller allies, and secretly loves sweet orchard tarts and quiet sparring sessions under starlight.
- **Role & Fixed Element:** Frontline Counter-Tank (`Vanguard` Formation anchor) & Flat-Barrier crusher; Fixed Element **Earth**. Field verb **`verb_heavy_push` (*Heavy Push / Smash*)** shatters cracked shale walls, pushes stone blocks, and shakes reagent trees.
- **Campfire Bond Vignette (`vignette_brenna_01` — *"Weight of the Hammer"*):** Brenna polishes her tower-maul beside the flames and invites Kael to test her stance. When Kael holds firm against her shoulder-check, she grins approvingly, lowers her helm, and murmurs that she has never met a man who could bear the heat of a Dragon *and* still have gentle hands afterward—deepening her affectionate warrior-courtship arc.

#### 5. `hero_juno` — Juno Greaves *(Attractive Female Eccentric Tinkerer / Sharpshooter)*
- **Personality & Spark:** Fast-talking, brilliant, disarmingly playful Gearwright artisan who wears brass goggles pushed into tousled crimson hair and treats ancient sci-fi tech like a fascinating puzzle box. Her swagger hides genuine empathy for anyone crushed by old-world machinery.
- **Role & Fixed Element:** Ranged artillery primer/closer & biggest emergency Back-Row Strain Vent (*Thermal Heat-Sink*); Fixed Element **Fire**. Field verb **`verb_trick_shot` (*Trick Shot / Tech Relay*)** hits distant river winches, energizes magitech relays, and tags swift wildlife in the Hunting Grove.
- **Campfire Bond Vignette (`vignette_juno_01` — *"Calibration Check"*):** Juno recalibrates her rotary carbine's heat-sink coils to sync with Kael's draconic resonance frequency. Leaning brazenly close with a smudge of soot on her cheek, she asks Kael to let her measure his heartbeat "strictly for thermal diagnostics," laughing softly when his pulse spikes—launching her lively, flirtatious romance arc.

#### 6. `hero_nyssa` — Nyssa Orin *(Attractive Female Ancient Relic-Vessel / Botanical Mystic)*
- **Personality & Mystique:** Alluring, poised, softly poetic living porcelain-and-jade vessel tended for centuries by a sunken Precursor conservatory. Speaks with dry ancient wit, fascination for warm mortal habits (like toasted fish and laughter), and haunting firsthand fragments of Archon Solvayne's era.
- **Role & Fixed Elements:** Arcane alchemy, status/Disrupt specialist, and deep lore anchor; Fixed Elements **Water / Umbral**. Field verb **`verb_aquatic_dive` (*Aquatic Dive / Root Commune*)** dives into submerged caches, turns flooded dungeon valves, and communes with ancient Living Trees.
- **Campfire Bond Vignette (`vignette_nyssa_01` — *"Warmth in Porcelain"*):** Nyssa holds her cool porcelain palms near the embers, marveling that her mossy vine-hair only blooms when Kael's fire is near. She asks Kael to teach her what mortals mean by "belonging to someone without being owned"—initiating a tender, deeply romantic bond arc.

### 3.3 Pro-Harem Harmonious Bonding & Bro-Bond Rules
- **Zero Jealousy Lockouts:** Advancing romance ranks (`Rank 1 -> Rank 5` full campaign; `Rank 1 -> Rank 2` in the vertical slice) with `hero_lyra`, `hero_brenna`, `hero_juno`, and `hero_nyssa` is **100% mutually harmonious**. All four female companions openly respect and cherish Kael's devotion to the entire found family—no hidden point-decay, no forced "pick only one" lockout, and harmonious shared banter triggers when multiple companions reach Rank 2+.
- **Loyal Bro-Bond (`hero_torin`):** Tracks identically on the `BondRank` scale (`1 -> 5`) as **Sworn Brotherhood**, honoring Torin's loving commitment to **Mina** at Amberhearth with zero romantic competition.
- **Unrecruited-Hero Isolation (Organic Progression Guard):** Favorite-meal Bond XP (`BondEngine.RecordFavoriteMealBond`), moral-choice Bond affirmations (`MicroContinentEngine.SelectMoralChoice`), available Campfire Vignettes (`BondEngine.GetAvailableVignettes`), and Campfire Banter (`BondEngine.GetAvailableCampfireBanter` — requiring ALL `participant_hero_ids` to be recruited) operate **strictly** on heroes currently recruited in `game.Party.Heroes`. Zero XP, vignette, or banter leakage ever occurs for unrecruited companions.
- **How Bond Progresses in the Slice:**
  - `+15` Bond XP: Completing a companion's Campfire Vignette (`vignette_<hero>_01`).
  - `+10` Bond XP: Cooking their Favorite Camp Meal (`meal_sweet_orchard_tart` -> Brenna & Lyra; `meal_river_charred_bass` -> Torin & Nyssa; `meal_spiced_steppe_stew` -> Juno & Brenna; `meal_gilded_broth` -> All 5!).
  - `+5` Bond XP: Executing that companion's Front-Row Kith Art or Back-Row Reserve Vent in combat (capped `+15` per battle), OR merging into their **Ally-Resonance Hybrid** (`chassis_bond`).
- **Bond Rank Threshold & Mechanical Flavor Bonus:**
  - Reaching **Bond Rank 2 (`>= 25` Bond XP)** unlocks a clean, transparent synergy bonus: **`+5%` Kith Art potency** AND **`+5%` all stats when merged into that companion's `chassis_bond` Ally-Resonance Hybrid**, plus an extra Campfire dialogue line and Ending Flag contribution!

---

## 4. Micro-Continent Walkthrough & World Topology

### 4.1 6-Stage Organic `Travel → Story Beat → Recruit` Arc (Default `StoryCampaign` Flow)

Honoring *Breath of Fire III*'s Act I cadence and *Breath of Fire IV*'s Chapters 1–2 onboarding (especially holding back the Back Row until Hero #4 joins), `StoryCampaign` uses six authored `story_beats` in `data/world_slice.json` to expand the party from `1 → 6` and reveal all 13 `CanonicalFeatureFlags`, all 10 Aspects (8 via beats + 2 via `shrine_stone_bastion`), all 3 Mentors, and all 3 Zones organically:

| Stage | Canonical Beat ID | Zone & Trigger (`Target`) | Recruited Hero & Slot | Unlocked `CanonicalFeatureFlags` | Unlocked Zones / Aspects / Mentors | Core Gameplay & Field-Verb Payoff |
| :-: | :--- | :--- | :--- | :--- | :--- | :--- |
| **0** | `beat_00_valley_arrival` | `zone_pastoral_valley` · `OnZoneEnter` | Solo `hero_kael` (Front Slot 0, Lv 10; Party = 1) | `feature_basic_combat`, `feature_hero_skills` | Zone: `zone_pastoral_valley` | Clean 4-cmd solo HUD (`Attack`, `Skill`, `Guard`, `Item`); slice `obs_valley_bramble_gate` (`verb_blade_slash`); clear scripted `pack_valley_scout` (**Alderbrook Ridge Scout**, Lv 8, `par_rounds: 3`, `is_roaming: false`) heading east along Alderbrook Ridge to find Torin. |
| **1** | `beat_01_recruit_torin` | `zone_pastoral_valley` · `OnPackDefeated` / `OnInteractLandmark` (`pack_valley_scout` / `npc_recruit_torin`) | `+hero_torin` (Front Slot 1; Party = 2) | `feature_elemental_combos`, `feature_scan_codex` | — | Field Leader Swap (`L1`/`R1`), Turn-1 deterministic 2-Step Finisher (`Gale Fang` [Torin, Init `52`] → `Azure Crescent` [Kael, Init `26`] = **`Zephyr Edge`** [`finisher_zephyr_edge`] w/ Chain Brackets), Free `0-AP` `Scan` (`QuickInspect`) & Guard/Weakness-Break Codex learning (`pack_valley_boars` / `skill_codex_gore_rush`), EX Turn feedback, `verb_pick_lock` (`obs_valley_locked_cache`). |
| **2** | `beat_02_recruit_lyra_loom` | `zone_pastoral_valley` · `OnInteractLandmark` (`npc_recruit_lyra`) | `+hero_lyra` (Front Slot 2; Full 3-Hero Front Row!) | `feature_dragon_loom`, `feature_kith_resonance`, `feature_formations`, `feature_campfire_loops` | Aspects: `chassis_whelp`, `affinity_ember`, `affinity_gale` | Dragon Awakening vs `pack_valley_kites`! Aspect Loom (`Dragon` cmd + Strain Pill), Stage 2 synergies (`Quickstep` [`57`] → `Windchime Rally` [`32`] = Buff Broadcast; `Gale Fang` [`52`] → `Sunburst` [`32`] = Radiant Resonance Amp — native Turn-1 in `formation_standard` vs slower Valley packs like `pack_valley_boars` [Init `20`], or vs `pack_valley_kites` [`enemy_gale_harpy` Turn-1 `skill_codex_tailwind_step` Init `40`] on Opening EX Ambush or under `formation_relay` with `hero_torin` Slot 0 `42` lifting Lyra to `42 > 40` and Kael guarding/not intervening) + speed-tuned Fire→Wind Fusions (`Ember Cut` → `Gale Needle` via `formation_relay` [`hero_torin` Slot 0 guarding/buffing ⇒ Tier-2 **`Thermal Gale`** `combo_fire_wind`; `hero_torin` Slot 0 acting offensively `42 → 42 → 42`, `StepCount >= 2` ⇒ Tier-3 **`Cinder Cyclone`** `combo_fire_wind_t3`] or `acc_gale_feather` on Kael in `formation_standard` [`32` S0 → `32` S2 = **`Thermal Gale`** `combo_fire_wind`, clean even vs `pack_valley_kites` after Harpies act at `40`]), Front-Row Kith Arts Strain Siphoning, 5 Free-Swap Formations (in `Tactics`), Diegetic Campfire (`camp_alder_hearth`), `verb_updraft_glide` (`obs_valley_cliff_chasm`). |
| **3** | `beat_03_recruit_brenna_reserve` | `zone_pastoral_valley` / `zone_frontier_haven` road · `OnInteractLandmark` (`npc_recruit_brenna`) | `+hero_brenna` (Back Slot 3; **4th-Hero *BoF IV* Milestone!**) | `feature_reserve_lanes`, `feature_haven_hub`, `feature_mentors_codex`, `feature_fast_travel` | Zone: `zone_frontier_haven`<br>Aspects: `chassis_vanguard`, `chassis_bond`<br>Mentor: `mentor_halda` | **3+3 Back Row unlocks!** Inline 0-cost Row Swapping, Back-Row `CP` regen, Passive Reserve Assists, contextual Phase-1 Reserve Vent (`✦ Vent [R]`), Hearthward Haven (4 plots, Practice Golem, Respec), Task Mentors & Fast-Travel. `verb_heavy_push` clears `obs_valley_cracked_boulder` → `shrine_stone_bastion` (`affinity_stone` + `catalyst_anchor`). |
| **4** | `beat_04_recruit_juno` | `zone_pastoral_valley` drawbridge/pier · `OnInteractLandmark` (`npc_recruit_juno`) | `+hero_juno` (Back Slot 4; `3+2`) | `feature_cozy_loops` | Aspects: `catalyst_invert`, `catalyst_ascend`<br>Mentor: `mentor_osric` | Rhythm-Tactile Fishing & Kipp Barter (`fish_hole_alder_bend`), Wildlife Hunting/Foraging Grove (`grove_alder_glade`), Campfire Cooking, `formation_relay` Earth→Fire chains anchored by **`hero_torin` (`EffAGL 42`) at Slot 0** (unconditionally Torin-safe whether Torin attacks or guards: `Tectonic Rend` [Brenna Slot 1, `42`] → `Flare Buckshot` [Juno Slot 2, `42`] = **`Magma Salvo`** [`finisher_magma_salvo`], and `Taunt Slam` [Brenna Slot 1, `47`] → `Spark Shot` [Juno Slot 2, `47`] = **`Magma Eruption`** [`combo_earth_fire`, escalating to **`Caldera Cataclysm`** `combo_earth_fire_t3` if Torin opens with a fast attack]; `Taunt Slam` [Brenna Slot 1, `47`] → `Flare Buckshot` [Juno Slot 2, `42`] = **`Magma Salvo`** requires Torin Slot 0 to `Guard` [`1042`] or use a fast skill [`Gale Fang` `52` / `Quickstep` `57` / `Gale Rend` `57`] so Torin [`42`, Slot 0 < Slot 2] does not cut between Brenna and Juno), Juno's **`Thermal Heat-Sink`** (`vent_juno_heat_sink`, `-35` Strain), `verb_trick_shot` (`obs_valley_distant_winch` & `forage_sun_hare`). |
| **5** | `beat_05_recruit_nyssa_bond` | `zone_pastoral_valley` waterfall pool / Reliquary threshold · `OnInteractLandmark` (`npc_recruit_nyssa`) | `+hero_nyssa` (Back Slot 5; **Full 3+3 Ensemble!**) | *(All 13 flags unlocked)* | Zone: `zone_ancient_ruins`<br>Aspect: `affinity_tide`<br>Mentor: `mentor_vess` | Full 3+3 Slick Rotation, Emergency Back-Row Vault, Water→Earth finisher **`Mudslide Crush`** (`finisher_mudslide_crush`: `Brook Lash` [Nyssa] → `Cragbreaker` [Brenna] — executes cleanly in `formation_standard` [Init `23` → `1`] vs fast bosses like `boss_hollow_arbiter` [Init `46 > 23`] or on Opening EX Ambush, and across standard Ruins packs [`enemy_copper_drone` `22`, `boss_aegis_warden` `15`] via `formation_relay` with `hero_torin` Slot 0 `42` → `hero_nyssa` Slot 1 `42` → `hero_brenna` Slot 2 `42 - 10 = 32 > 22/15`), Water/Umbral Disrupt Alchemy, Sunken Reliquary 3-Boss Lingering Strain delve, `verb_aquatic_dive` (`obs_valley_sunken_pool` & `obs_ruins_flooded_sluice`), `choice_reliquary_seal`, and `vault_solvayne_echo_01`. |

- **Complete Progression Coverage Check:** Beats 2–5 grant `8` Aspects (`3` Chassis, `3` Affinities, `2` Catalysts) + `shrine_stone_bastion` grants `2` (`affinity_stone`, `catalyst_anchor`) = **`10/10` Aspects**, plus **`3/3` Mentors** (`mentor_halda`, `mentor_osric`, `mentor_vess`) and **`13/13` `CanonicalFeatureFlags`** with zero gaps.
- **Lineup Flexibility & Warm Field Hints:** Players may rearrange Front/Back slots and formations out of combat via the **Party Lineup & Formation Editor**, which opens at **Stage 2+** via `CampfireOverlayController` (`feature_campfire_loops`) and is mirrored in `CodexMentorOverlayController` at **Stage 3+** (`feature_mentors_codex`) — with Front-Row ordering available whenever `PartySize >= 2` (Stage 2+ Campfire), 5-Formation selection strictly gated on `HasFeature(feature_formations)` (Stage 2+), and Back-Row slots visible strictly when `PartySize >= 4 && HasFeature(feature_reserve_lanes)` (Stage 3+). Inspecting any field obstacle whose companion is not yet recruited surfaces a **warm diegetic companion hint** (e.g., *"Too heavy for us right now — someone with Ironhorn strength down the western road to Hearthward Haven could shatter this!"*) instead of a raw error string.
- **Data-Driven Presentation:** Each `StoryBeatDefinition`'s `NextObjectiveText`, `MechanicSpotlightTitle`, `MechanicSpotlightBody`, and `DialogueLines` (with per-line `Expression`) drives the Exploration Objective Banner, bottom-frame live-world dialogue, celebratory `CompanionRecruitedBanner`, and World Map `!` destination pins (see [`04-combat-ui-and-onboarding-spec.md`](./04-combat-ui-and-onboarding-spec.md) §6).

### 4.2 Interconnected Zone Graph (`region_sunspire_reach`)

```mermaid
flowchart LR
    HAVEN["zone_frontier_haven: Hearthward Haven (Stage 3+ / Sandbox)"]
    VALLEY["zone_pastoral_valley: Alderbrook Vale (Stage 0+ / Roaming Packs, 6 Field Verbs)"]
    CAMP["camp_alder_hearth: Diegetic Campfire Hub (Stage 2+ / Dynamic 1-6 Heroes)"]
    GROVE["grove_alder_glade: Hunting and Foraging Grove (Stage 4+ / Sandbox)"]
    FISH["fish_hole_alder_bend: Rhythm Fishing Hole and Kipp Barter (Stage 4+ / Sandbox)"]
    SHRINE["shrine_stone_bastion: Hidden Aspect Shrine (Stone + Anchor)"]
    RUINS["zone_ancient_ruins: Sunken Reliquary of Veyl (Stage 5+ / Sandbox)"]
    MORAL["choice_reliquary_seal: Moral Choice Core + NG+ Vault Stub"]

    HAVEN <-->|"Western Frontier Road or Illustrated Map (Stage 3+ / Sandbox)"| VALLEY
    CAMP <-->|"Instant Camp Fast-Beacon (Stage 3+ / Sandbox)"| HAVEN
    VALLEY --- CAMP
    VALLEY --- GROVE
    VALLEY --- FISH
    VALLEY -->|"verb_heavy_push + verb_blade_slash"| SHRINE
    VALLEY <-->|"Eastern Cliff Archway / mentor_vess (Stage 5+ / Sandbox)"| RUINS
    RUINS -->|"Defeat 3 Boss Archetypes"| MORAL
```

### 4.3 Zone 1: `zone_pastoral_valley` — Alderbrook Vale (Register 1: Pastoral Warmth)
- **Atmosphere & Layout:** Sun-warmed hillside river valley (`120m × 90m` compact 2.5D isometric diorama with foreground-wall dither transparency). Free Sprint from the first step (`1.55x` move speed, zero encounter penalty).
- **Encounters (Scripted Stage-0 Scout + Visible Roaming Packs — Zero Step-RNG, Zero Field Traps/Stealth Bait):**
  0. `pack_valley_scout` (**Alderbrook Ridge Scout**, Lv 8, `par_rounds: 3`, `is_boss_encounter: false`, `is_roaming: false`, `base_exp: 130`, `enemy_ids: ["enemy_thorn_boar"]`): Scripted encounter positioned along Alderbrook Ridge for Stage 0 Solo Kael's crisp 2–3 round introductory battle (3 rounds baseline with `Ember Cut` at neutral RNG against `310 HP`; never triggers Instant Field-Clear since `10 - 8 = 2 < 8`).
  1. `pack_valley_weak` (2× `enemy_meadow_slime` — **Dewdrop Hopper**, Lv 2): Bouncing by the west footpath. Striking with ANY field verb triggers **Instant Field-Clear** (`>= 8` levels below Lv 10 party -> `0` battle cut, `+50%` EXP, drop + `+1` Haven Tick!).
  2. `pack_valley_boars` (2× `enemy_thorn_boar` — **Briar Tusk**, Lv 9): Grazing near the southern terrace. Field-striking opens combat with a **Non-Bankable Opening EX Turn**. Teaches Fire weakness-break, Free `Scan`, & Guard-Observe (`skill_codex_gore_rush`) at Stage 1+.
  3. `pack_valley_kites` (2× `enemy_gale_harpy` — **Windcrest Kite** [Turn-1 `skill_codex_tailwind_step` Init `40`] + 1× `enemy_thorn_boar`, Lv 9): Circling the eastern bridge approach. Teaches Stage 2 initiative-ribbon timing: `Quickstep` (`57`) → `Windchime Rally` (`32`) Buff Broadcast and `Gale Fang` (`52`) → `Sunburst` (`32`) Radiant Resonance Amp fire on Opening EX Ambush or under `formation_relay` (`hero_torin` Slot 0 `42` lifting Lyra to `42 > 40` with Kael guarding; native `formation_standard` Turn-1 vs slower `pack_valley_boars` Init `20`), while `Ember Cut` → `Gale Needle` resolves via `formation_relay` (Torin Slot 0 guarding/buffing ⇒ **`Thermal Gale`** `combo_fire_wind`; Torin acting offensively `42 → 42 → 42` ⇒ Tier-3 **`Cinder Cyclone`** `combo_fire_wind_t3`) or `acc_gale_feather` on Kael in `formation_standard` (`32` S0 → `32` S2 = **`Thermal Gale`** after Harpies act at `40`), alongside Dragon Awakening (Stage 2) & Azure Rune (`skill_codex_tailwind_step`).
- **6 Zero-Backtrack Field-Verb Obstacles & Secrets (All 6 Heroes Used; Warm Diegetic Hints When Unrecruited!):**
  1. `obs_valley_bramble_gate` (`verb_blade_slash` — Kael, Stage 0+): Cuts briars blocking the lower creek shortcut -> reveals `reagent_sunleaf_herb` ×2 & path toward Shrine.
  2. `obs_valley_cliff_chasm` (`verb_updraft_glide` — Lyra, Stage 2+): Glides across broken stone bridge -> chest containing `acc_gale_feather` (`+6 AGL, Weight 0`).
  3. `obs_valley_locked_cache` (`verb_pick_lock` — Torin, Stage 1+): Tracks paw-scent to camouflaged ranger crate and picks lock -> yields `consumable_ether_tonic` ×2 & `reagent_ember_pepper` ×2.
  4. `obs_valley_cracked_boulder` (`verb_heavy_push` — Brenna, Stage 3+): Shatters collapsed limestone sealing the alcove to **`shrine_stone_bastion`**!
  5. `obs_valley_distant_winch` (`verb_trick_shot` — Juno, Stage 4+): Shoots brass counterweight across Alder Brook -> lowers timber footbridge directly linking Campfire to Fishing Pier & Ruins trail.
  6. `obs_valley_sunken_pool` (`verb_aquatic_dive` — Nyssa, Stage 5+): Dives beneath waterfall reeds for `lure_iron_jig` (deep fishing lure) and communes with the Whispering Elder Tree for lore hinting at Archon Solvayne's Reliquary.
  - *(Interacting with any obstacle before recruiting its companion displays a warm diegetic party hint rather than an error.)*
- **`grove_alder_glade` (Wildlife Hunting & Foraging Grove — Full Access Stage 4+ / Sandbox):**
  - 4 interactive respawning nodes (refresh on Camp or Zone re-entry) using companion verbs (`feature_cozy_loops` at `beat_04_recruit_juno`; immediately open in `VerticalSliceSandbox`):
    - `forage_sun_hare` — *Darting Sun-Hare* (`verb_trick_shot` -> `reagent_venison_cut` ×2)
    - `forage_truffle_patch` — *Scent-Hidden Truffle Patch* (`verb_pick_lock` -> `reagent_ember_pepper` ×2)
    - `forage_orchard_tree` — *Orchard Fruit Tree* (`verb_heavy_push` -> `reagent_orchard_berry` ×2)
    - `forage_dew_spring` — *Dew-Moss Spring* (`verb_aquatic_dive` -> `reagent_sunleaf_herb` ×2)
- **`fish_hole_alder_bend` (Rhythm-Tactile Fishing Hole + Amphibious Barter Trader — Full Access Stage 4+ / Sandbox):**
  - Wooden pier overlooking a cross-section underwater tank (`shallow` 0–2.5m, `mid` 2.5–6.0m, `deep` 6.0–10.0m), opened organically at Stage 4 (`beat_04_recruit_juno` / `feature_cozy_loops` + `mentor_osric`; immediately open in `VerticalSliceSandbox`).
  - **2 Rods:** `rod_willow_caster` (starting), `rod_river_carbon` (unlocked via Stamp Card / Haven Tier-2 Fieldcraft / Barter).
  - **4 Lures:** `lure_topwater_popper` (start), `lure_minnow_spinner` (start), `lure_iron_jig` (sunken pool / shop), `lure_brass_coin` (barter/Haven; summons Kipp's Secret Stock or lures `fish_gilded_koi`).
  - **6 Species:** `fish_sun_dace` (Shallow), `fish_brook_trout` (Shallow), `fish_amber_perch` (Mid), `fish_river_bass` (Mid), `fish_crag_catfish` (Deep), `fish_gilded_koi` (Deep/Trophy).
  - **NPCs on Pier:** `mentor_osric` (Old Osric Fin — Field Naturalist/Angler Mentor) & `npc_kipp_barter` (Kipp the Pearl-Gill — exchanges caught fish directly for tactical accessories, lures, healing consumables, and stamps the **6-Box Angler Stamp Card**).
- **`shrine_stone_bastion` (Hidden Aspect Shrine):**
  - Accessed via `obs_valley_bramble_gate` + `obs_valley_cracked_boulder`. Touching the moss-draped obsidian obelisk with Kael grants **`affinity_stone`** (Earth Dragon Affinity) and **`catalyst_anchor`** (Feral-stabilizing Anchor Catalyst) + `+1` Haven Tick!
- **`camp_alder_hearth` (Diegetic Campfire Hub — Opens Stage 2+ / Sandbox):**
  - **Dynamic `1..6` Recruited Party Presence:** All currently recruited heroes (`1..6`) dynamically animate around the fire (expanding from Kael, Torin, and Lyra at Stage 2 up to the full 6-hero found family by Stage 5; all 6 animate immediately in `VerticalSliceSandbox` — Kael stoking embers, Lyra preening wings, Torin whittling for Mina, Brenna honing her maul, Juno adjusting goggles, Nyssa warming porcelain fingers).
  - **7 Camp Actions (Progressively Revealed per `CanonicalFeatureFlags`):**
    1. **Talk / Bond Vignettes (Stage 2+):** Reactive story banter + 1 authored Bond Vignette per companion (`vignette_lyra_01`, `vignette_torin_01`, `vignette_brenna_01`, `vignette_juno_01`, `vignette_nyssa_01`), strictly filtered to currently recruited heroes (`BondEngine` isolation).
    2. **Party Lineup & Formation Editor (Stage 2+ / `feature_campfire_loops`):** Out-of-combat **3+3 Front/Back slot swap** and **5-Formation selector** (mirrored in `CodexMentorOverlayController` at **Stage 3+** / `feature_mentors_codex` — Front-Row ordering available whenever `PartySize >= 2`, 5-Formation selection gated on `HasFeature(feature_formations)`, Back-Row slots visible strictly when `PartySize >= 4 && HasFeature(feature_reserve_lanes)`, enforcing the Empty Front-Row guard).
    3. **Campfire Cooking (Stage 4+ / `feature_cozy_loops`):** Combine reagents/fish to cook **1 Active Party Meal** (persists across battles until next Camp/Inn; never permanent stat exploits).
    4. **Strain Grounding Ritual & Rest (Stage 2+):** Restores 100% HP/AP (up to EffectiveMaxHP) and purges **Lingering Delve Strain** cleanly back to `0%`.
    5. **Mentor & Skill Codex Desk (Stage 3+ / `feature_mentors_codex`):** Freely switch any recruited hero's apprenticed Mentor and equip up to **8 Active Skills** from the open Party Skill Codex (`0` cost, zero singleton caps) + spend **Party XP Efficiency Bank**.
    6. **Aspect Loom Codex (Stage 2+ / `feature_dragon_loom`):** Inspect all discovered/undiscovered `3×4×3` splices and recruited Ally Hybrids with stat previews.
    7. **Haven Fast-Beacon (Stage 3+ / `feature_fast_travel`):** Instant 1-click travel to `zone_frontier_haven` (and return to `camp_alder_hearth`).

### 4.4 Zone 2: `zone_ancient_ruins` — Sunken Reliquary of Veyl (Register 3 -> 4 Hint — Unlocks Stage 5 / Sandbox)
- **Atmosphere & Pacing:** Unlocks organically upon completing `beat_05_recruit_nyssa_bond` (and immediately in `VerticalSliceSandbox`). Oxidized copper conduits, glass containment vats, muted teal lighting, and quiet mechanical hum contrasting sharply against Alderbrook Vale's acoustic warmth. `mentor_vess` (Vessira the Coiled — Combo Tactician Mentor) greets the party at the threshold archway.
- **Lingering Delve Strain Showcase:** No Campfire exists inside the 3-wing gauntlet (though the player can always retreat out to Camp). Fighting `pack_ruins_sentinels` -> `pack_ruins_mites` -> `boss_mire_broodmother` -> `boss_aegis_warden` -> `boss_hollow_arbiter` lets players feel **Lingering Delve Strain** carrying forward from battle to battle—allowing companions to siphon leftover Strain in human form on Turn 1 of the next encounter!
- **3 Ruins Field-Verb Puzzles:**
  1. `obs_ruins_conduit_relay` (`verb_trick_shot` — Juno): Energizes twin copper relays across a chasm to drop the plasma barrier into the Swarm Chamber.
  2. `obs_ruins_obelisk_seal` (`verb_blade_slash` — Kael): Resonates with the Dragon Seal locking the Guardian Vault.
  3. `obs_ruins_flooded_sluice` (`verb_aquatic_dive` — Nyssa + `verb_heavy_push` — Brenna): Nyssa vents the submerged coolant lock so Brenna can shove the oxidized bulkhead into the Inner Sanctum.
- **3 Contrasting Boss Encounters (Full Math in `03`):**
  1. **Wing A — `boss_mire_broodmother` (Elemental-Reactive Swarm Boss):** Rewards `Fire -> Wind` Directional Combos, AoE primers, and avoiding Water hits that heal her Blight Mite adds.
  2. **Wing B — `boss_aegis_warden` (Flat-Barrier Guardian):** Projects a visible `95`/`130` Flat Barrier. Rewards pushing Kael's Dragon to **Feral Brink (`80%–99%`)** (using `catalyst_anchor` or Back-Row Reserve Vents to stay safe), Brenna's barrier-piercing Earth Kith Art, and high-tier combos.
  3. **Inner Sanctum — `boss_hollow_arbiter` (Status-Vulnerable Multi-Phase Duelist):** 3 Honest Phase Pips; high AGL tests `Relay` Formation / `Slow` debuffs / EX Turns, while telegraphed **Judgment Charge** rewards filling his `100`-point **Disrupt Meter** with Nyssa's alchemy & status skills.
- **Climax — `choice_reliquary_seal` (Telegraphed Moral Choice) & `vault_solvayne_echo_01` (NG+ Vault Stub):**
  - Behind Thalor stands the **Stasis Cradle of Veyl**—an ancient Precursor vat keeping twelve slumbering mortal minds suspended in painless artificial bliss per Archon Solvayne's decree.
  - **Clearly Telegraphed Choice UI** displays exact thematic weight & flag outcome (zero blind lockouts):
    1. `moral_release_remnants` (**Shatter the Cradle — Mortal Freedom**): Frees the sleeping echoes into peace; Lyra & Brenna warmly affirm Kael's defiance against gilded stasis (`ending_flag_defiance = true`, grants `acc_unbound_crest`).
    2. `moral_preserve_archive` (**Tap the Cradle — Measured Stewardship**): Transfers their memories into Haven's archive without feeding Solvayne's lattice; Juno & Nyssa praise Kael's careful preservation of lost history (`ending_flag_stewardship = true`, grants `acc_archive_lens`).
  - **NG+ Perspective Vault Stub (`vault_solvayne_echo_01`):** Adjacent sealed alcove bearing Archon Solvayne's crest. On Playthrough 1 (`ng_plus_unlocked == false`), inspecting it explains: *"Sealed by Resonance Echo — unlocks on New Game+ (or via F1 Playtest Flag) to reveal Archon Solvayne's private memory log."* When `ng_plus_unlocked == true`, opening the vault triggers a playable/readable *SOL*-inspired antagonist vignette (**"Log 01: The Mercy of Glass"**) recontextualizing why Solvayne feared mortal Dragon Strain, and awards the secret NG+ cosmetic banner + `acc_solvayne_prism`.

### 4.5 Zone 3: `zone_frontier_haven` — Hearthward Haven (Register 2: Frontier Settlement — Unlocks Stage 3 / Sandbox)
- **Access:** Unlocks organically at Stage 3 (`beat_03_recruit_brenna_reserve` + `feature_haven_hub` + `feature_fast_travel` + `mentor_halda`, and immediately in `VerticalSliceSandbox`). Walk west from Alderbrook Vale, select on the Illustrated Regional Map, OR use the instant **Camp Fast-Beacon**.
- **Deterministic Battle-Tick Engine:** Every won battle (including Instant Field-Clear) and every first-time Field-Verb Secret / Aspect Shrine discovery adds **`+1` Haven Tick**. Zero real-time idle clocks, zero resident permadeath, zero destructive RNG, zero permanent lockouts.
- **4 Buildable Plots & 4 Reassignable Multi-Clan Residents:**
  - `mentor_halda` (Haven Architect Mentor) manages the Haven Ledger; `npc_respec_keeper` (Archivist Orlo) oversees the Respec Shrine & Tactics Golem.
  - Residents (`resident_bram`, `resident_tilli`, `resident_corvo`, `resident_sable`) can be reassigned freely between any of the 4 plots at any time (`0` cost). Matching a resident to their specialty plot cuts Tier-2 build ticks by `-1` (min `1`) and unlocks specialty perks!
  1. `plot_forge` (**Artisan Forge & Curio Shop** — Specialty: `resident_bram`): Tier 1 stocks base slice weapons/armor (`wpn_iron_saber`, `arm_frontier_brigandine`) & consumables; Tier 2 (`3` ticks, `2` w/ Bram) unlocks tactical accessories (`acc_combo_band`, `acc_strain_stabilizer`, `acc_featherweight_harness`).
  2. `plot_fieldcraft` (**Fieldcraft & Fishing Supplier** — Specialty: `resident_tilli`): Tier 1 stocks `lure_topwater_popper`, `lure_minnow_spinner`, `lure_iron_jig`, camp rations & tonics (**ZERO field traps or stealth bait!**); Tier 2 (`3` ticks, `2` w/ Tilli) stocks `rod_river_carbon`, `lure_brass_coin`, rare reagents, and decodes the **Aspect Lore Tablet** pointing to `shrine_stone_bastion`.
  3. `plot_arena` (**Combat Arena / Boss Rush & Tactics Practice Golem** — Specialty: `resident_corvo`): Tier 1 offers the live regenerating **Tactics Practice Golem** (`enemy_practice_golem`) displaying real-time Combo, DPS, EX Turn, and Strain telemetry; Tier 2 (`4` ticks, `3` w/ Corvo) unlocks the **3-Boss Rush Gauntlet** (`arena_boss_rush`) and Mastery Challenge Board. (**NO abstract 50-floor roguelike Mastery Spire!**)
  4. `plot_respec_shrine` (**Mentor Growth Respec Shrine & Archive** — Specialty: `resident_sable`): Tier 1 offers Sanctuary Rest (cures **KO Exhaustion** trauma stacks like a Town Inn), Bestiary/Aspect Codex viewing, and free Mentor switching; Tier 2 (`3` ticks, `2` w/ Sable) activates affordable **Mentor Growth Recalibration (Respec)** (`150` Gold, strips accumulated Mentor level-up deltas and replays them cleanly under any unlocked Mentor).

---

## 5. Title Screen Dual-Mode Entry & `F1` Rapid-Playtest Overlay Specification

### 5.1 Title Screen Entry Split (`TitleScreenController.cs`)
- **Primary CTA — `Start New Adventure` (`GameStartMode.StoryCampaign`):** Invokes `GameState.CreateStoryCampaignStart(...)`, launching Stage 0 Solo `hero_kael` (Lv 10) into the organic 6-Stage `Travel → Story Beat → Recruit` loop.
- **Secondary CTA — `Full-Roster Sandbox (Lv 10)` (`GameStartMode.VerticalSliceSandbox`):** Invokes `GameState.CreateVerticalSliceDefault(...)`, launching directly with the full 6-hero Lv 10 ensemble (`heroes.json` `starting_slot` layout), all 3 zones, all default aspects, and all side-loops unlocked for rapid testing and regression parity.

### 5.2 `F1` Rapid-Playtest Overlay (`PlaytestDebugOverlayController.cs`)
To let developers, designers, and automated QA verify all 14 systems in seconds during the vertical slice, pressing **`F1`**, `` ` ``, or controller **`L3 + R3` / `Select + R3`** toggles the non-intrusive debug overlay (`godot/scripts/Debug/PlaytestDebugOverlayController.cs`) backed directly by `GameState` and `PlaytestDebugService`:

| Section | Playtest Controls | Purpose |
| :--- | :--- | :--- |
| **Story Stage & Sandbox Presets** | `Jump to Stage 0..5` (`StoryProgressionEngine.AdvanceToStoryStage`), `Unlock Full 6-Hero Sandbox` (`StoryProgressionEngine.UnlockAllCampaignProgression`), `Vertical Slice QA Completion Checklist` | Idempotently advance to any recruitment beat (`0..5`) or unlock the full 6-hero sandbox without duplicating heroes or items; houses the 10-item QA tracker moved off the player-facing World Map (which now displays `!` story pins and an in-world Adventure Chronicle). |
| **Zone Warp** | `Alderbrook Vale`, `Campfire Hub`, `Fishing Pier`, `Hunting Grove`, `Hidden Shrine`, `Sunken Reliquary`, `Moral Choice Core`, `Hearthward Haven` | 1-click teleport to test any zone or cozy side-loop immediately (bypasses `IsZoneAccessible` progression gate). |
| **Instant Combat Launch** | `Valley Intro Scout (pack_valley_scout)`, `Valley Boars`, `Ruins Sentinels`, `Boss 1: Swarmqueen`, `Boss 2: Aegis-Warden`, `Boss 3: Hollow Arbiter`, `Practice Golem`, `Boss Rush` | Launch any encounter directly with optional `Opening EX Ambush` toggle. |
| **Strain & Loom Controls** | Set `DelveStrain` (`0 / 30 / 55 / 85 / 95`), `Unlock All Aspects (3×4×3)`, `Full HP/AP`, `Clear KO Exhaustion` | Verify Harmonic, Overdrive, Feral Brink, Overburn, and human-form Lingering Strain siphoning on demand. |
| **Progression & Meta** | `+1 / +5 Haven Ticks`, `Unlock All 3 Mentors`, `Add +500 Gold`, `Add All Reagents & Fish`, `Set Party Lv (10 / 15 / 20)`, `Max Bond Rank 2` | Test Instant Field-Clear (`>= 8` lvl delta), Haven upgrades, Cooking, Respec, and Bond bonuses. |
| **Difficulty & NG+** | Cycle Difficulty (`Story` / `Normal` / `Hard` / `Ironbound`), Toggle `ng_plus_unlocked`, Reset `choice_reliquary_seal` | Verify Ironbound Overburn defeat, NG+ Perspective Vault (`vault_solvayne_echo_01`), and moral choice branches. |
| **Combat Telemetry HUD** | Toggle `1x / 2x / 4x Battle Speed`, `Deterministic Neutral RNG (0.5)` lock, `Show Exact Math Log` *(strictly in F1 & on-demand `Log [L]`, zero permanent Combat HUD button)* | Verify deterministic C# combat formulas live inside Godot 4 without cluttering the player-facing battle screen. |
