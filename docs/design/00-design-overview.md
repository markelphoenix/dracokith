# `dracokith` — Game Design Overview

> **Pitch:** A 40–60 hour 2.5D HD-2D tactical JRPG spiritual successor to classic *Breath of Fire* (1993–2002)—pairing warm pastoral camaraderie with anti-dogmatic mythic tragedy, minimalist *BoF III/IV* combat ergonomics, and a shared Dragon-and-party resource engine (**Kith Resonance**).  
> **Stack & Targets:** Godot 4.8 (.NET / C#), pure-C# deterministic core simulation (`Dracokith.Core`), PC & Steam Deck, 100% offline single-player.  
> **Full Specifications:** [`01-decision-charter.md`](./01-decision-charter.md) · [`02-working-cast-and-slice-spec.md`](./02-working-cast-and-slice-spec.md) · [`03-combat-and-kith-resonance-spec.md`](./03-combat-and-kith-resonance-spec.md) · [`04-combat-ui-and-onboarding-spec.md`](./04-combat-ui-and-onboarding-spec.md)

---

## 1. Pillars & Presentation

- **2.5D HD-2D Visuals:** Crisp hi-bit pixel art sprites (100% 2D-consistent Dragons and bosses) over painterly isometric 3D environments with foreground wall-dither transparency and Yoshikawa-inspired illustrated dialogue portraits.
- **Audio & Tonal Contrast:** Eclectic *BoF III + IV* acoustic folk, Rhodes/upright-bass jazz-fusion, distinct regional world instruments, diegetic rhythm-fishing cues, and stark solo grief motifs—warm everyday life amplifying melancholic mythic tragedy and buried ancient sci-fi horror.
- **Frictionless Exploration:** Interconnected handcrafted regional zones, visible roaming enemies (zero random steps, zero field traps), simple field-strike Opening EX Ambush, instant weak-mob field-clear (`>= 8` levels below), free Sprint, illustrated fast-travel map, and zero-backtrack 6-hero field-verb hot-swapping (`L1`/`R1`).

---

## 2. Core Loop: Organic `Travel → Story Beat → Recruit`

Rather than dumping all six heroes and systems on Minute 1, progression unfolds organically as companions join:

1. **Stage 0 — Solo Kael:** Clean 4-command combat (`Attack`, `Skill`, `Guard`, `Item`) and `Blade Slash`.
2. **Stage 1 — +Torin:** Field leader swap, deterministic combos, `0-AP` free `Scan`, and Enemy Skill Codex learning.
3. **Stage 2 — +Lyra:** **Aspect Loom** dragon awakening, Front-Row **Kith Resonance**, 5 Free-Swap Formations, and Diegetic Campfire.
4. **Stage 3 — +Brenna (4th Hero):** **3+3 Back Row**, inline swaps, Back-Row `CP` regen, Reserve Vents, Task Mentors, Fast Travel, and **Frontier Haven**.
5. **Stage 4 — +Juno:** Cozy side-loops (Rhythm Fishing, Hunting/Foraging Grove, Campfire Cooking).
6. **Stage 5 — +Nyssa (Full 3+3):** Full 6-hero rotation, Emergency Back-Row Vault, multi-boss Reliquary delves, telegraphed Moral Choice, and NG+ Vault hook.

*(A separate **Full-Roster Sandbox (Lv 10)** entry mode and `F1` Playtest Overlay remain available for rapid QA.)*

---

## 3. Signature Mechanic: Kith Resonance (Aspect Loom + Shared Strain)

Uniting **Draco** (Dragon) and **Kith** (Companions), Dragon Strain becomes a 6-hero shared fuel tank instead of a solitary punishment meter:

- **3-Slot Modular Aspect Loom:** Splice **Chassis** (`Whelp`, `Vanguard`, `Bond` Ally-Resonance Hybrids) × **Affinity** (`Ember`, `Gale`, `Tide`, `Stone`) × **Catalyst** (`Invert`, `Ascend`, `Anchor`) with bounded AP entry (`12% / 18% / 25%`) and per-turn upkeep (`5% / 8% / 10%`).
- **Per-Delve Recoverable Strain (`0%–100%`):**
  - `0%–49%` **Harmonic:** Standard power; 65% ally heal efficacy on Dragon.
  - `50%–79%` **Overdrive:** `+20%` Dragon offense, `+15%` incoming damage.
  - `80%–99%` **Feral Brink:** `+35%` Dragon offense, pierces Flat Boss Barriers, Feral risk unless calmed/anchored.
  - `100%` **Overburn:** Automatic parting shockwave, forced revert with `Drained` for the fight, `30%` Lingering Strain—**never save-ending** outside opt-in *Ironbound* mode.
- **Any-Row Party Siphoning:** Companions spend Kael's Strain to unleash empowered **Fixed-Element Kith Arts** (Front Row) and **1 Dedicated Reserve Vent Order/Round** (Back Row heals, barriers, cleanses, and Strain relief).
- **Lingering Delve Strain:** Leftover Strain persists between dungeon fights (cleared at Camp/Inn) and can be siphoned by companions **even while Kael is in human form**.

---

## 4. Combat & "Less Is More" HUD Craft

- **Pure 3+3 Isometric Lanes:** 3 Front / 3 Back slots (no grid knockback hazards), zero-cost round-start swaps, untargetable Back Row regenerating `12%–20%` AP + `5%` HP/turn, passive Reserve Assists, Emergency Back-Row Vault (`Rattled`) on Front collapse, and 100% universal EXP across all recruited heroes.
- **Minimalist *BoF III/IV* HUD:** `>= 72%` unobstructed battlefield in `CommandRoot` (`>= 88%` during `Executing`), **zero permanent sidebars**, **4–5 root commands** (`Attack`, `Skill`, `Guard`, `Item`, contextual `Dragon`), inline `Left/Right` row swapping, direct 3D reticle targeting, unified `Tactics [T]` drawer, and contextual `Vent [R]` pill.
- **Tactical Stack:** Deterministic Initiative Ribbon with Chain Brackets, clockwise **`Fire → Wind → Water → Earth → Fire`** (+ `Radiant`/`Umbral` amps) & Buff-Broadcast Combos, Equipment-Weight/AGL **EX Turns** (1-round cooldown), **5 Free-Swap Formations** (`Standard`, `Vanguard`, `Bulwark`, `Relay`, `Sanctum`), and honest boss Phase Pips & Disrupt Meters (zero blanket status immunity).
- **Zero-RNG Skill Learning:** Free `Scan` flags **Azure Rune** skills; learn deterministically via **Guard-Observe OR Weakness-Break** into an open **Party Skill Codex** (free Camp slotting, zero singleton caps).
- **Difficulty Presets:** `Story`, `Normal` (tactically engaging default: brisk 1–2 round mobs, strategic bosses), `Hard`, and opt-in `Ironbound`.

---

## 5. The 6-Hero Found Family & Harmonious Bonding

| Hero | Archetype & Identity | Fixed Elements | Field Verb |
| :--- | :--- | :--- | :--- |
| **Kael Vyrn** | Fully spoken male Dragon-kin lead | Physical (All Loom Affinities) | Blade Slash / Resonance Cut |
| **Lyra Solis** | Independent Skykin diplomat co-lead (F) | Wind / Radiant | Updraft Glide / High-Sight |
| **Torin Varro** | Athletic Felkin best-bro (M; devoted to Mina at Amberhearth—zero rivalry) | Wind | Pick Lock / Track Scent |
| **Brenna Korr** | Heavy-armored Ironhorn vanguard (F) | Earth | Heavy Push / Smash |
| **Juno Greaves** | Eccentric Gearwright sharpshooter (F) | Fire | Trick Shot / Tech Relay |
| **Nyssa Orin** | Ancient porcelain-and-botanical mystic (F) | Water / Umbral | Aquatic Dive / Root Commune |

- **Bonding & Romance:** Campfire vignettes, Companion Spotlight Chapters, favorite meals, and Kith synergy build a loyal **sworn brotherhood** with Torin and **mutually harmonious pro-harem romance arcs** across Lyra, Brenna, Juno, and Nyssa (zero jealousy lockouts), granting optional Kith/Hybrid synergy bonuses and shaping epilogues.

---

## 6. Mentors, Frontier Haven & 5 Optional Cozy Loops

- **Task-Based Mentors (10–12 full game; 3 in slice):** Tracked gameplay feats unlock party-wide skills, visible bounded `+10`-level growth projections, passive Creeds, free Camp switching, and affordable Growth Respec.
- **Physical Frontier Haven (*Hearthward Haven*):** World-map settlement instantly reachable via **Camp Fast-Beacon**, advancing deterministically on battle/discovery ticks (zero real-time clocks, permadeath, or lockouts) with reassignable multi-clan residents staffing Forge, Fieldcraft, Respec Shrine, and the **Combat Arena / Boss Rush & Practice Golem**.
- **5 Optional Side-Loops (Zero Mandatory Gates):**
  1. **Rhythm-Tactile Fishing (`100 BPM`)** & Amphibious Barter + 6-Box Stamp Card.
  2. **Diegetic Campfire Hub** (dynamic party presence, banter, Strain Grounding Ritual, bonding).
  3. **Campfire Cooking** (1 active per-delve buff meal—no permanent stat exploits).
  4. **Wildlife Hunting & Foraging Groves** (companion field-verb reagent gathering).
  5. **Combat Arena / Boss Rush & Tactics Practice Golem** (no abstract 50-floor roguelike Spire).

---

## 7. Narrative Spine & Non-Negotiable Guardrails

- **Story & Replayability:** Single-timeline multi-continent pilgrimage with Companion Spotlight Chapters, a **100% complete Playthrough 1**, clearly telegraphed **Moral Choices → Multiple Endings**, and *SOL*-inspired **NG+ Antagonist Perspective Vaults** (*Archon Solvayne's* logs) that recontextualize events without withholding Playthrough 1 clarity.
- **10 Anti-Patterns Explicitly Rejected:**
  1. Zero invisible random-step encounters or sprint penalties.
  2. Zero binary dragon extremes (all-AP nukes or save-ending meters in standard play).
  3. Zero mandatory non-combat minigame walls on the critical path.
  4. Zero hidden stat/build traps or blind settlement/ending lockouts.
  5. Zero bench rot (100% universal EXP) or Camp-locked field-verb backtracking.
  6. Zero skill-learn RNG, resident permadeath, destructive copy RNG, or idle timers.
  7. Zero blanket boss status immunity, lying HP bars, or Slot-4 mage KO redirects.
  8. Zero Act-4 pacing compression or Playthrough-1 story withholding.
  9. Zero sluggish transitions, punitive save friction, or 2D-vs-low-poly-3D art clashes.
  10. 100% premium offline single-player (zero gacha, stamina, MTX, or intrusive DRM).
