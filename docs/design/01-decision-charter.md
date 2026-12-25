# `dracokith` — Phase 2A Architectural Decision Charter (LOCKED)

> **Status:** **RATIFIED** (Locked December 24, 2026)  
> **Supersedes:** Preliminary defaults in [`08-spiritual-successor-design-blueprint.md`](../research/breath-of-fire/08-spiritual-successor-design-blueprint.md#6-strategic-design-decision-matrix-open-architectural-tradeoffs-for-phase-2) wherever explicitly customized below.  
> **IP Hygiene Mandate:** `dracokith` is a 100% original intellectual property. Archetype silhouettes, systems lineage, and tonal craft honor classic *Breath of Fire* (1993–2002) without reusing Capcom IP, names, or lore.

---

## 1. Executive Lock Summary

| Domain | Locked Decision | Key Delta vs. Phase 1 Default |
| :--- | :--- | :--- |
| **Campaign Scale** | **40–60h expansive classic multi-continent epic JRPG** (full *BoF III/IV* breadth) | Upgraded from 30–40h to full multi-continent epic breadth |
| **Engine & Tech Stack** | **Godot 4** using **C# (.NET)**; PC & Steam Deck primary targets | Explicitly locked (replaces engine-agnostic placeholder) |
| **Visual Pipeline** | **2.5D HD-2D**: **Crisp Hi-Bit Pixel Art Sprites** (*BoF IV* / *Sea of Stars* / *Octopath* fidelity; 100% 2D-consistent Dragons & Bosses) on painterly isometric 3D environments + **Yoshikawa-inspired illustrated dialogue portraits** | Locked pixel fidelity + illustrated portraits |
| **Audio Identity** | **Eclectic *BoF III + IV* Fusion**: acoustic folk & Rhodes/upright-bass jazz-fusion grooves, distinct regional world instruments per continent, diegetic percussive Fishing cues, stark solo grief motifs | Ratified |
| **Tonal Alchemy** | **Classic *BoF III/IV* contrast**: warm pastoral everyday life & eccentric camaraderie amplifying melancholic, anti-dogmatic mythic tragedy & buried ancient sci-fi horror | Ratified |
| **World Traversal** | **Interconnected handcrafted regional zones** with visible ecology + **illustrated regional fast-travel map** + late-game regional transit upgrades | Ratified |
| **Encounters** | **Visible roaming enemies** with **simple field-strike initiative** & **instant weak-mob field-clear** (zero step-RNG) | **Streamlined:** Removed field bait/snare traps for brisker exploration |
| **Combat Staging** | **6-hero ensemble** on **pure 3 Front / 3 Back Isometric Lanes**, zero-cost swaps, back-row `CP`/AP regen, automatic Reserve Assists, universal 6-way EXP, emergency back-row vault on Front-Row collapse | **Streamlined:** Pure 3+3 lanes (no spatial grid hazards or push/pull displacement) |
| **Combat Tempo & Depth** | **Full *BoF III + IV* Synthesis**: deterministic initiative-ribbon Directional 4-Element & Buff-Broadcast Combos + Agility/armor-Weight EX Turns (with cooldown) + 5 free-swap Formations | Ratified |
| **Dragon Architecture** | **Modular 3-Slot Aspect Loom** (Chassis + Affinity + Catalyst, incl. Ally-Resonance Hybrids) with layered 2D pixel sprites/palettes/auras + world Mythic Patron shrines | Ratified |
| **Dragon Risk & Signature Twist** | Bounded AP upkeep (`<=25%` entry) + **Per-Delve Recoverable Dragon Strain (0%–100%)** + **Any-Row Party Strain Siphoning ("Kith Resonance")** w/ **1 Dedicated Reserve Vent Order/Round**, **Fixed Character Elements**, & **Lingering Delve Strain Carryover** (+ opt-in *Ironbound* mode) | **Major Original Pillar:** Shared party Strain-Siphoning engine (*Draco + Kith*) |
| **Progression & Mentors** | **10–12 Transparent Task-Based Mentors** (*BoF IV* evolved): tracked feats unlock party-wide skills, visible bounded growth curves, passive Creeds, free Camp switching, safe Act-2 Respec | Ratified |
| **Enemy Skill Learning** | **Guard OR Weakness-Break Learning** (100% deterministic, zero RNG) feeding a **completely open Party Skill Codex** with free Camp slotting and zero singleton caps | **Opened:** Added Weakness-Break trigger and removed singleton caps |
| **Difficulty Curve** | **Tactically Engaging Normal** (*Chained Echoes* / *BoF IV* sweet spot: brisk 1–2 round trash fights; bosses demand rotation, combos, debuffs & Strain Siphoning) + **Story** & **Hard / Ironbound** presets | Ratified |
| **Settlement / Haven** | **Physical Multi-Clan Frontier Haven** on the world map, instantly reachable via **Camp Fast-Beacon** (battle-ticked, 12–16 reassignable residents, zero permadeath/lockouts, evolving into late-game transit) | Ratified |
| **Optional Side-Loops** | **5 Core Loops (100% Optional):** Rhythm Fishing + Amphibious Barter, Diegetic Campfire + Banter, Campfire Cooking, Wildlife Hunting & Foraging Groves, Combat Arena / Boss Rush & Tactics Practice Dummy | **Tailored:** Added Arena/Boss Rush & Hunting; **excluded** abstract 50-floor roguelike Spire |
| **Narrative Spine** | **Single-Timeline Multi-Continent Pilgrimage** with **Companion Spotlight Chapters** (100% complete main story on Playthrough 1) | Replaced Dual-Protagonist split with steady 6-hero focus + Spotlight Chapters |
| **Endings & NG+** | **Multiple Endings** shaped by clearly telegraphed moral choices & companion bonds (zero blind lockouts) + **Replay-Rewarded NG+** (*SOL*-style antagonist/world perspective scenes & hidden vaults) | Ratified multi-ending + NG+ perspective layer |
| **Protagonist & Cast** | **Fully spoken male Dragon-kin lead**, **athletic male Feline best-bro** (with his own partner waiting in his home village), and **4 attractive female companions** echoing classic silhouettes (Winged Co-Lead, Heavy Armored/Beast Vanguard, Eccentric Tinkerer/Sharpshooter, Ancient Relic-Vessel/Botanical Mystic) | **Locked Cast Identity:** Spoken male lead, non-rival male bro, 4 attractive female companions |
| **Bonding & Romance** | **Pro-Harem Optional Bond & Romance System**: Campfire vignettes, Spotlight Chapters & combat synergy advance a loyal bro-bond with the Feline Buddy and **mutually harmonious romance routes across all 4 female companions** (with optional Kith/Ally-Hybrid flavor bonuses & ending impact) | **Explicitly Locked** |

---

## 2. Signature Gameplay Architecture: "Kith Resonance" (Dragon Strain Siphoning)

The defining mechanical innovation of `dracokith`—literally uniting **Draco** (Dragon) and **Kith** (Companions)—turns Dragon Strain from a solitary penalty meter into a **6-character shared resource ecosystem**:

```mermaid
flowchart LR
    DRG["Dragon Aspect Loom (Chassis + Affinity + Catalyst)"] -->|"Transform, Upkeep & Overclock (+Strain 0% to 100%)"| STRAIN["Per-Delve Dragon Strain (Harmonic / 50% Overdrive / 80% Feral / 100% Overburn)"]
    STRAIN -->|"Front-Row Siphon (15% to 35% Strain)"| FRONT["Front-Row Kith Arts (Fixed Companion Elements -> Directional Combo Links)"]
    STRAIN -->|"Back-Row Reserve Vent (1 Order per Round)"| BACK["Back-Row Kith Venting (Party Heals, Barriers, Cleanses & Strain Relief)"]
    STRAIN -->|"Post-Battle or Overburn Carryover"| DELVE["Lingering Delve Strain (Tappable in Later Fights or Purged at Camp / Inn)"]
    DELVE -->|"Siphoned in Next Battle"| FRONT
    DELVE -->|"Siphoned in Next Battle"| BACK
    FRONT -->|"4-Element & Buff Combos"| COMBAT["3+3 Kinetic Isometric Combat"]
    BACK -->|"Sustains Dragon Below 100% & Stabilizes Front Line"| COMBAT
```

### Locked Mechanical Rules for Kith Resonance
1. **Dual-Resource Dragon Economy:**
   * Bounded AP entry/upkeep (`12% / 18% / 25%` Max AP entry; `5% / 8% / 10%` per-turn upkeep across 1/2/3-slot splices).
   * **Recoverable Strain Bands:** `0%–49%` Harmonic (65% ally healing efficacy), `50%–79%` Resonant Overdrive (`+20%` Dragon potency, `+15%` incoming damage), `80%–99%` Feral Brink (`+35%` potency, pierces Flat Boss Barriers, triggers Feral Check unless calmed/anchored), `100%` Overburn Backlash (automatic parting shockwave, forced reversion with `Drained` status for that fight, leaves `30%` Lingering Delve Strain—**never save-ending** outside opt-in *Ironbound* mode).
2. **Any-Row Party Siphoning:**
   * Every companion possesses dedicated **Kith Resonance Arts** (on top of their normal skill kits, Mentor unlocks, and Enemy Codex skills) that **consume Dragon Strain as their fuel**—simultaneously unleashing empowered party moves *and* bleeding down Strain to keep the Dragon dancing safely in the `50%–95%` high-power zone.
   * **Front-Row Siphoning:** Offensive Kith bursts executed during normal Front-Row turn orders.
   * **Back-Row Siphoning (1 Dedicated "Reserve Vent" Order/Round):** Keeps turn pacing crisp at **3 Front-Row orders + 1 optional Back-Row Kith Vent/Support order per round** (for healing, barriers, cleanses, or emergency Strain venting), operating alongside automatic passive Reserve Assists (*Cheer*-style stabilize, combo follow-up volley, emergency intercept).
3. **Fixed Character Elements:**
   * Each companion's Kith Arts retain **their own signature element and mechanical identity** (rather than inheriting the Dragon's current Affinity). This preserves each hero's distinct niche and turns **Dragon Affinity selection + Companion pairing** into a deliberate puzzle for closing links on the `Fire -> Wind -> Water -> Earth -> Fire` Directional Combo Wheel.
4. **Lingering Delve Strain Carryover:**
   * Strain left over after reverting or triggering Overburn persists across the dungeon delve until cleared via a **Campfire Grounding Ritual** or Town Inn.
   * Crucially, **allies can siphon Lingering Delve Strain in subsequent fights even while the protagonist is in human form**, transforming dungeon Strain into an exciting tactical risk-reward fuel tank between camps.

---

## 3. Core Combat, Progression & Exploration Rules

### 3.1 Pure 3+3 Kinetic Isometric Combat
* **Staging:** 3 Front / 3 Back lanes on Capcom's signature diagonal isometric battle plane; zero-cost round-start swaps; Back Row regenerates `CP` (`12%–20%` Max AP/turn + minor HP) and cannot be directly targeted. If all 3 Front-Row heroes fall simultaneously, the 3 Back-Row reserves emergency vault forward with a 1-turn `Rattled` (`-25% DEF/AGL`) penalty; only all-6 KO ends the fight.
* **Combos, EX Turns & Formations:**
  * Explicit top-edge Initiative Ribbon with glowing **Chain Brackets** and exact preview of fused spells/buff broadcasts (100% deterministic linking whenever no enemy acts between queued allies).
  * Clockwise `Fire -> Wind -> Water -> Earth -> Fire` combo wheel (`Radiant`/`Umbral` amplifiers), low-AP primers, signature martial finishers, Dragon Tier-4 Catastrophes, and bounded Buff Broadcasting (`Might`/`Aegis`/`Haste` + party heal; invulnerability wards broadcast as 50% barriers with personal cooldown).
  * Equipment Weight affects Agility (`AGL`); reaching `>= 1.75x` Average Enemy AGL AND `>=` Max Enemy AGL (or breaking a boss Stagger Shield) grants a **1-round cooldown EX Turn**.
  * **5 Free-Swap Formations:** `Standard`, `Vanguard` (counter-tank), `Bulwark` (DEF + MDEF), `Relay` (Chain AGL sharing at `-40%` DEF/MDEF), `Sanctum` (back-slot caster amp). Proportional aggro retargeting on KO (banning *BoF II*'s Slot-4 mage punish).
* **Deterministic Enemy Skill Learning & Open Codex:**
  * Free `Scan` available from Minute 1; enemies flag learnable skills with an Azure Rune.
  * Acquiring a skill requires **zero RNG**: either observe it while `Guarding` (1–2 Insight Pips) **OR** defeat/stagger the enemy via a **Weakness-Break**.
  * All learned Enemy and Mentor skills enter a **completely open Party Skill Codex** freely equipped at any Campfire within each hero's active skill-slot budget (zero consumable Skill Ink tax, zero singleton caps).
* **Tactically Engaging Normal Balance:**
  * Standard encounters finish crisply in 1–2 combo rounds; weak roaming mobs (`>= 8` levels below) die instantaneously via field-strike clear with zero battle transition.
  * Bosses take partial/buildup status effects (never blanket immunity), display honest Phase Pips, and are tuned to reward 3+3 swapping, combo chains, formations, and Kith Strain Siphoning.
  * Difficulty presets: **Story**, **Normal (Default)**, **Hard**, and opt-in **Ironbound** (*Dragon Quarter*-style high-stakes graded challenge).

### 3.2 Exploration, Mentors, Haven & Cozy Side-Loops
* **Interconnected Regional Zones:** Seamless handcrafted multi-continent zones with visible roaming enemies, simple field-strike initiative (no traps/stealth bait), free Sprint from Minute 1 (zero encounter penalty), instant zero-backtrack 6-hero field verb hot-swapping (`L1`/`R1` + context prompt), foreground-wall camera transparency, and an illustrated regional fast-travel map upgraded with late-game Haven transit.
* **10–12 Transparent Task-Based Mentors:** Tracked gameplay feats unlock party-wide skills; numeric level-up growth modifiers and 10-level projections are 100% visible and bounded; active passive `Creeds`; free Camp switching once recruited; affordable Act-2 **Growth Recalibration (Respec)**.
* **Physical Multi-Clan Frontier Haven:** Grounded on the world map with an instant **Camp Fast-Beacon**, advancing deterministically on battle/discovery ticks (zero real-time idle clocks, zero resident permadeath, zero destructive copy RNG, zero permanent lockouts across 12–16 reassignable multi-clan residents). Houses Forge/Curio Shop, Fieldcraft/Fishing Supplier, **Combat Arena / Boss Rush & Tactics Practice Golem**, Commons/Archive/Jukebox, and late-game regional transit.
* **Five 100% Optional Side-Loops (Zero Mandatory Minigame Gates):**
  1. **Rhythm-Tactile Fishing & Amphibious Barter** (depth strata, lure physics, diegetic beat-luring, Stamp Cards, Camp/combat fish consumables).
  2. **Diegetic Campfire Hub** (bespoke companion animations, reactive story banter, Grounding Ritual for Strain, Mentor/Codex tuning, Haven Beacon).
  3. **Campfire Cooking** (1 active per-delve tactical buff meal from caught fish, hunted meat, and forage—zero infinite permanent stat exploits).
  4. **Wildlife Hunting & Foraging Groves** (using companion field verbs to gather rare culinary/crafting reagents).
  5. **Combat Arena / Boss Rush & Tactics Practice Golem** (live combo/DPS/Strain dummy + optional Mastery Challenge Board).

---

## 4. Cast, Narrative, Bonding & Worldbuilding Charter

* **Archetype Echoes (Original IP, Familiar Soul):** Close spiritual echoes of *Breath of Fire*'s beloved archetypes—Dragon-kin wanderer, Winged co-lead, Feline best-bro, recurring Immortal Serpent-Mage Mentor, and Paternalistic Deity antagonist—built with original names, cultures, politics, and narrative twists.
* **The 6-Hero Found Family (All Fully Authored, Zero Generic Recruits):**
  1. **Dragon-Kin Wanderer (Male, Fully Spoken Protagonist):** Active voice in campfire banter, moral debates, and personal arcs; wields Blade Slash / Resonance Cut field verb and the 3-Slot Aspect Loom.
  2. **Winged Co-Lead (Female, Attractive):** Independent moral agency and personal stakes; Updraft Glide / High-Sight field verb; aerial/support/elemental combat niche + healing/barrier Kith Arts.
  3. **Feline Best-Bro (Male, Athletic & Lean):** Loyal, witty brotherhood foil with his own romantic partner waiting back at his home village (zero romantic rivalry); Pick Lock / Track Scent field verb; high-speed striker/EX-Turn engine.
  4. **Heavy Armored / Beast Vanguard (Female, Attractive):** Commanding frontline powerhouse; Smash / Heavy Push field verb; counter-tank/Vanguard formation anchor & hard-hitting physical Kith Arts.
  5. **Eccentric Tinkerer / Sharpshooter (Female, Attractive):** Sharp, charming ranged artisan/ancient-tech specialist; Trick Shot / Mech Interface field verb; elemental ammo/combo conductor & ranged reserve fire.
  6. **Ancient Relic-Vessel / Botanical Mystic (Female, Attractive):** Alluring ancient mystic/construct/botanical sage; Aquatic Dive / Root Commune field verb; status/alchemy/arcane specialist & deep lore anchor.
* **Pro-Harem Bond & Romance System:** Affinity progresses organically through Campfire vignettes, Companion Spotlight Chapters, gift/meal preferences, and combat synergy. Unlocks a deep, heartfelt brotherhood arc with the Feline Buddy (plus side moments visiting/supporting his relationship at his home village) and **mutually harmonious, affectionate romance arcs across all four female companions** (zero forced "pick only one" jealousy lockouts), awarding optional Kith/Ally-Resonance flavor bonuses and shaping epilogue scenes.
* **Pacing, Endings & NG+:** Single-timeline multi-continent journey with dedicated **Companion Spotlight Chapters** ensuring balanced screen time across all 6 heroes. Delivers a **100% complete, resolved story on Playthrough 1** with **Multiple Endings** governed by clearly telegraphed moral choices and companion bonds. **Replay-Rewarded NG+** introduces *SOL*-inspired antagonist/world perspective vignettes and secret vaults that recontextualize events without withholding Playthrough 1 comprehension.

---

## 5. Technical & Production Architecture (Godot 4 + C# .NET)

* **Engine Lock:** **Godot 4 (.NET / C#)** targeting Windows/Linux/Steam Deck natively (60 FPS controller-first UX, instant battle transitions, 1x/2x combat speed toggle, anywhere quick-save + auto-save, zero intrusive DRM).
* **Core Simulation Separation:** Architect the RPG rules engine (`CombatEngine`, `AspectLoom`, `StrainEngine`, `ComboResolver`, `MentorProgression`, `SaveState`) as pure, deterministic C# libraries decoupled from Godot scene nodes so combat math, EX-turn thresholds, Strain Siphoning, and combo chains are 100% unit-testable via `dotnet test` from Day 1.
* **2.5D HD-2D Production Discipline:**
  * Painterly isometric 3D environments with warm Four-Register color grading and automatic foreground-wall dither cutouts.
  * Crisp hi-bit pixel art sprites (`Sprite3D` / billboarding with custom Godot 4 lighting/normal-map shaders) + high-res Yoshikawa-inspired illustrated portraits for dialogue/camp/menu moments.
  * **Modular 2D Dragon Pipeline:** Author distinct hi-bit pixel base sheets for the **Chassis** forms + bespoke **Ally-Resonance Hybrids**, while **Affinities** and **Catalysts** drive clean shader palette swaps, elemental aura overlays, breath VFX, and modular crest/armor accents—preventing exponential 2D animation scope blowup across a 40–60h game.
* **Trunk-Based Development & Continuous Sync:** Keep `main` continuously shippable and pushed to `origin/main` in small, verified increments—never leave long-lived uncommitted or local-only milestones stranded on one machine. Every push to `main` must pass `dotnet build Dracokith.sln -warnaserror`, `dotnet test`, and headless Godot 4.8 `--smoke-test` (for runtime changes).

---

## 6. Non-Negotiable Anti-Pattern Guardrails

All ten rules from [`08-spiritual-successor-design-blueprint.md`](../research/breath-of-fire/08-spiritual-successor-design-blueprint.md#5-the-anti-pattern-blacklist-10-failure-modes-dracokith-must-explicitly-reject) remain binding:
1. Zero invisible random-step encounters and zero sprint-encounter penalties.
2. Zero binary dragon extremes (no all-AP one-shot nukes, no unpayable AP locks, no save-ending D-Counter in standard play).
3. Zero mandatory non-combat minigame walls on the critical path; geometric QA on every directional riddle.
4. Zero hidden build/stat traps or permanent settlement/ending lockouts.
5. Zero bench rot (100% 6-way EXP) and zero Camp-locked field-ability backtracking.
6. Zero slot-machine skill-learn RNG, resident permadeath, destructive item-copy RNG, or real-time idle gates.
7. Zero blanket boss status immunity, lying boss HP bars, or Slot-4 mage-punishing KO redirects.
8. Zero Act-4 pacing compression or Playthrough-1 story withholding.
9. Zero punitive save friction, sluggish transitions, mixed 2D-vs-low-poly-3D art clashes, or single-track dungeon audio burnout.
10. 100% premium offline single-player integrity (zero gacha, stamina, microtransactions, or intrusive DRM).

---

## 7. Next Phase 2A / 2B Milestones

1. **World, Clans, 6-Hero Cast & Story Bible (`docs/design/02-world-cast-and-narrative-bible.md`):** Establish original names, world geography/continents, clan cultures, detailed character profiles/arcs/bonds/field verbs, the Immortal Mentor & Paternalistic Deity antagonist, and the 3-Act plot outline + Multiple Endings + NG+ perspective hooks.
2. **Combat, Aspect Loom & Kith Resonance Math Specification (`docs/design/03-combat-and-kith-resonance-spec.md`):** Lock concrete formulas, AP/CP/Strain tables, complete 3-Slot Aspect Loom matrix, all 6 companions' Front-Row Kith Arts & Back-Row Reserve Vents, Directional Combo table, EX-Turn/Weight math, and 5 Formations ready for direct C# implementation.
3. **Godot 4 C# Project & Greybox Combat Prototype (`src/`):** Scaffold the Godot 4 `.NET` solution with deterministic unit-tested C# combat/Aspect-Loom/Strain-Siphoning simulation and a playable 3+3 isometric greybox arena.
