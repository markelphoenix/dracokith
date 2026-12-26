# `dracokith` — Combat UI Ergonomics, Progressive Disclosure & Organic Onboarding Specification

> **Status:** **CANONICAL SPECIFICATION** (Binding for M3 Combat HUD, M4 Overworld/Onboarding UI & Headless E2E Verification)  
> **Governing Charter:** [`01-decision-charter.md`](./01-decision-charter.md) (100% Locked & Preserved — Zero Drift)  
> **Companion Cast & Slice Spec:** [`02-working-cast-and-slice-spec.md`](./02-working-cast-and-slice-spec.md)  
> **Companion Math & Schema Spec:** [`03-combat-and-kith-resonance-spec.md`](./03-combat-and-kith-resonance-spec.md)  
> **Research Lineage:** [`02-bof3-ps1-golden-era.md`](../research/breath-of-fire/02-bof3-ps1-golden-era.md) (§2.1, §2.3), [`03-bof4-ps1-pinnacle.md`](../research/breath-of-fire/03-bof4-ps1-pinnacle.md) (§2.1.E, §2.3.B), [`05-art-audio-worldbuilding-narrative.md`](../research/breath-of-fire/05-art-audio-worldbuilding-narrative.md) (§1.4), [`08-spiritual-successor-design-blueprint.md`](../research/breath-of-fire/08-spiritual-successor-design-blueprint.md) (§4.2.E, §4.5.D)

---

## 1. Design Philosophy: "Less Is More" (*BoF III* & *BoF IV* Spatial Restraint)

### 1.1 Measured Legacy Playtest Failure Analysis (`CombatHudController.cs` Baseline)
Direct playtest feedback identified two severe usability regressions in the initial vertical slice (`main` @ `366794a`): (1) a cluttered combat screen (*"like a vomit of buttons"*) and (2) dumping all 6 heroes and every combat subsystem on Turn 1. Forensic measurement of the legacy `godot/scripts/Combat/CombatHudController.cs` at the `1280 × 720` baseline explains why the battle screen felt suffocating:

- **Extreme Stage Occlusion (`79.0%` Blocked):** A `102px` Top Strip, `258px` Bottom Tactical Deck, `342px` permanent Left Enemy Sidebar, and `330px` permanent Right Event Ticker (plus `6px` margins/separations across `rootVBox` and middle columns) compressed the unobstructed central battlefield spacer (`centerStageSpacer`) down to **`576 × 336 = 193,536 px²`** out of `921,600 px²` — leaving only **`21.0%` open stage** (`79.0%` occluded).
- **Button Overload (`34–41` Simultaneous Buttons):** Standard 1–3 enemy battles rendered **`34–38` visible `Button` controls simultaneously** (`31–35` excluding the 3 disabled Back-Row hero name buttons; **`39–41` visible `Button` controls** in the Practice Golem fight): 6 hero cards with 6 `⇄` swap buttons, 5 permanent Formation toggles, `Foe:` and `Ally:` target cyclers, `Scan (Free)`, 6 root action buttons, `Flee`, `Clear Order`, 3 simultaneous Reserve Vent buttons, `Clear Vent`, `EXECUTE ROUND`, `Math Log`, `1x [V]`, and per-enemy sidebar select buttons.
- **Micro-Typography & Focus Debt:** Over 20 HUD labels used `10px–12px` font overrides; `RefreshAll()` destroyed and rebuilt **8 containers** via `ClearContainer()` → `QueueFree()` on click (breaking keyboard/gamepad focus); and `CombatBillboardActor3D.cs` mounted **2 permanent overhead `Label3D` nodes** (`OverheadLabel` and `SubBadgeLabel`) above every combatant on stage.

### 1.2 *Breath of Fire III* & *IV* Guiding Craft Principles
Both PS1 summits proved that deep ensemble RPG combat feels effortless when every pixel of chrome obeys strict progressive disclosure:
- ***Breath of Fire III* (`02` §2.1):** Strictly **5 root icons** (`ATK`, `ABL`, `USE`, `DEF`, `EXA`), shoulder shortcuts (`L1=CHG`, `R1=ESC`) off root, nested `Accession` (3-slot Dragon modal) and `USE` (`ITEM`/`WEAPON`/`ARMOR`/`OPTION`) submenus, direct on-sprite targeting, zero permanent enemy/log sidebars, complete command hiding during animations, and an estimated `~75%+` open battlefield.
- ***Breath of Fire IV* (`03` §2.1.E, Official Manual pp. 14–16):** Strictly **4 root commands** (`Attack`, `Special`, `Use Item`, `Guard` absorbing skill learning), 1-line targeted enemy header, zero-clutter **inline `Left/Right` Front↔Back row swapping**, `R1` secondary side menu (`Charge` / `Escape`), `Square` non-turn-consuming free scan, peripheral **Green / Blue / Red** initiative border, execution-phase UI hiding with a 1-line top callout + context-only `HIT` combo counter, and an estimated `~74%–78%` open battlefield.

### 1.3 Target `1280 × 720` Spatial Wireframe ("Open-Stage Perimeter Layout")

```text
+------------------------------------------------------------------------------------+
| [Green/Blue/Red Rim]  [Initiative Ribbon + Live Chain Brackets]  [Strain] [1x] [☰] | <= 54px Top Strip
+------------------------------------------------------------------------------------+
|                                                                                    |
|                        UNOBSTRUCTED 2.5D ISOMETRIC STAGE                           |
|                                                                                    |
|            (>= 72.0% open in CommandRoot | >= 88.0% open in Executing)             |
|                         ZERO permanent left/right sidebars                         |
|                                                                                    |
|         [Enemy Sprites + On-Stage Reticle & Floating Nameplate on TargetSelect]    |
|                                                                                    |
|                                               [3 Front / 3 Back Hero Sprites]      |
|                                                                                    |
+----------------------------------+-------------------------------------------------+
| ◄ 1st Kael ►   [⚙ Tactics [T]]   | [Kael HP/AP] [Torin HP/AP] [Lyra HP/AP]  (Panel)| <= 136px Deck
| ▸ Attack         (Up/Down picks  | (Recessed Back-Row Mini-Chips: Stage 3+, Panel) | (Floating or
|   Skill           commands;      |                          [✦ Vent [R]] (CtxBtn) |  Compact Strip)
|   Guard           Left/Right     |                                                 |
|   Item            swaps row!)    |                                                 |
|   Dragon* (Kael)                 |                                                 |
+----------------------------------+-------------------------------------------------+
|  [E/A] Confirm  [Esc/B] Back  [◄/►] Swap  [I/X] Scan  [T/R1] Tactics  [R/L2] Vent  | <= 22px Footer
+------------------------------------------------------------------------------------+
```
*(Total Bottom Chrome = `<= 160px`, practical target `<= 158px` = `136px` deck [`24px` active-hero header row + `4–5` vertical command rows × `20–22px` at `14px` font] + `22px` footer, reconciled with the binding `<= 28.0%` combined painted area cap in §2 below.)*

### 1.4 Typography, Copy & 3D World-Space Hygiene Rules
1. **Readable Typography (`UiThemeFactory.cs`):** All primary combat labels, command buttons, and HP/AP numbers MUST use **`14px–16px`** clean typography (`>= 13px` minimum for compact secondary tags/badges; `0` `10px–11px` micro-text in player-facing combat HUD).
2. **Zero Developer Jargon on Player Chrome:** Ban raw internal labels (`PHASE 0`, `RESV -20%`, `EffAGL`, `Math Log`, `Slot 0`) from the combat HUD; surface plain, flavorful player copy (`Attack`, `Skill`, `Guard`, `Item`, `Dragon`, `Tactics`, `Vent`, `Combo Preview`). Exact mathematical telemetry lives strictly inside `F1` (`PlaytestDebugOverlayController.cs`) and the opt-in `Combat Log [L]` drawer.
3. **Clean 3D Stage (`CombatBillboardActor3D.cs`):** Remove permanent double `Label3D` text stacks over idle combatants. Show compact world-space visual feedback strictly when contextually active: floating damage numbers, `WEAK!` / `RESIST` / `GUARD` / `AZURE RUNE!` popups, brief turn-active foot ring, and the projected 2D `TargetReticleOverlay` during `TargetSelect`.

### 1.5 Five Explicitly Banned Combat UI Anti-Patterns
1. **No Permanent Sidebars:** Never mount permanent left-hand enemy stat columns or right-hand scrolling battle/math tickers.
2. **No Pre-Selection Target Cyclers:** Never put `Foe: <name>` or `Ally: <name>` cycle buttons inside the root command deck; targeting always happens **after** picking a targeted action directly on the 3D stage.
3. **No Premature-System Dumping:** Never render Back Row chips, Row Swap cues, Reserve Vent pills, Formation selectors, or Strain gauges before the player has recruited the party size or unlocked the feature flag that uses them.
4. **No Redundant Multi-Button Clones:** Never stamp 6 duplicate `⇄` swap buttons, 5 permanent Formation buttons, or 3 simultaneous Reserve Vent buttons onto the root screen.
5. **No Animation Obstruction:** Never leave the command deck or sub-drawers visible while round animations, spell fusions, or Dragon breaths execute.

---

## 2. Hard Measurable Viewport & Control Budgets (`1280 × 720` Baseline)

Every budget below is a **binary pass/fail engineering gate** verified automatically by M3/M4 `--smoke-test=combat-ux` and `--e2e-probe=<scenario>`:

| Metric (`1280 × 720` = `921,600 px²`) | Legacy Baseline (`366794a`) | Hard Binding Target | Telemetry Hook (`CombatHudController`) |
| :--- | :---: | :---: | :--- |
| **Unobstructed Stage (`CommandRoot`)** | `21.0%` (`79.0%` occluded) | **`>= 72.0%`** (`<= 28.0%` / `<= 258,048 px²` occluded) | `ComputeOccludedScreenRatio() <= 0.28` |
| **Unobstructed Stage (`Executing`)** | `21.0%` (`79.0%` occluded) | **`>= 88.0%`** (`<= 12.0%` / `<= 110,592 px²` occluded) | `ComputeOccludedScreenRatio() <= 0.12` |
| **Primary Root Command Buttons** | `6` + `5` Form + `3` Vent + `6` Swap | **`<= 5`** (`Attack`, `Skill`, `Guard`, `Item`, contextual `Dragon`/`Revert`) | `CountVisiblePrimaryCommandButtons() <= 5` |
| **Total Visible Interactive Root Controls** | `34–38` normal / `39–41` Golem | **`<= 10`** visible `BaseButton`s across entire HUD in `CommandRoot` (worst-case `3+3` Kael + Vent = **`9 <= 10`**) | `CountVisibleInteractiveButtons() <= 10` |
| **Top Chrome Height** | `102px` (`14.2%` H) | **`<= 54px`** (`<= 7.5%` H) | `GetTopChromeHeight() <= 54.0` |
| **Bottom Chrome Height (incl. `22px` Footer)** | `258px` (`35.8%` H) | **`<= 160px`** (target `<= 158px` = `136px` deck + `22px` footer) | `GetBottomChromeHeight() <= 160.0` |
| **Permanent Left / Right Sidebars** | `342px` L + `330px` R (`672px` total) | **`0px`** | `HasPermanentSidebars() == false` |
| **3-Hero Basic Attack Round Press Budget** | `>= 10` clicks (w/ mandatory `EXECUTE`) | **`<= 6` presses** (`Attack → Confirm` ×3 w/ auto-advance & auto-execute) or **`1` press** (`Charge`) | Verified via simulated input probe |

> **Critical Geometry Reconciliation (Height Caps vs. Combined Area Cap):**
> At `1280 × 720`, if BOTH the Top Chrome (`54px`) and Bottom Chrome (`160px`) spanned 100% of the `1280px` screen width as solid opaque bars, their combined height would be `214px / 720px = 29.72%` (`273,920 px²`), **violating** the binding `<= 28.0%` (`<= 258,048 px²`) occlusion ceiling (even `54 + 158 = 212px` is `29.44%`). Therefore, **BOTH** individual height ceilings (`Top <= 54px`, `Bottom <= 160px`) **AND** the binding **combined occluded area ceiling (`<= 28.0%` / `<= 258,048 px²` in `CommandRoot`, `<= 12.0%` / `<= 110,592 px²` in `Executing`)** MUST hold simultaneously. M3 satisfies this cleanly through EITHER:
> 1. **Floating Non-Full-Width Corner Chrome (Recommended — authentic *BoF III/IV*):** Compact floating Top pills (`CombatInitiativeRibbon` + `CombatStrainPill`, leaving transparent stage corners) and floating Bottom Deck + Party Strip panels whose union painted area (`ComputeOccludedScreenRatio()`) stays comfortably `<= 0.25` (`>= 75%` open stage); **OR**
> 2. **Full-Width Slim Bars:** Constraining `GetTopChromeHeight() + GetBottomChromeHeight() <= 200.0px` (`200 / 720 = 27.78% <= 28.0%`, e.g., `46px` top + `154px` bottom).
>
> **Exact `CountVisibleInteractiveButtons()` Arithmetic Proof (`<= 9 <= 10` Guaranteed):**
> `CountVisibleInteractiveButtons()` is strictly defined as the recursive count of **visible `BaseButton` controls across the entire Combat HUD in `CommandRoot`**:
> - **`<= 5` primary root `BaseButton`s:** `BtnCmdAttack`, `BtnCmdSkills`, `BtnCmdGuard`, `BtnCmdItem`, plus contextual `BtnCmdDragon` (shown ONLY on `hero_kael`'s turn once `feature_dragon_loom` is unlocked)
> - **`+ 1` `BtnCmdTactics`** (`BaseButton`)
> - **`+ 1` `BtnReserveVentPill`** (`BaseButton`, contextual — visible ONLY when `BackRowLivingCount >= 1 && HasFeature(feature_reserve_lanes) && (AvailableStrain >= minVentCost || QueuedReserveVent != null)`)
> - **`+ 1` Top Speed Pill (`1x/2x/4x [V]`)** (`BaseButton` in `CombatTopStrip`)
> - **`+ 1` Top Log Pill (`☰ [L]`)** (`BaseButton` in `CombatTopStrip`)
> - **Worst-Case Full `3+3` Kael Turn + Affordable Vent:** **`5 + 1 + 1 + 1 + 1 = 9 <= 10`**! *(Stage 0 Solo Kael = `4 + 1 + 1 + 1 = 7 <= 10`; Companions on `3+3` w/ affordable Vent = `4 + 1 + 1 + 1 + 1 = 8 <= 10`.)*
> - **Non-`BaseButton` Pointer Hit-Regions:** `CombatPartyStrip` Front Hero plates, recessed Back-Row mini-chips, and the active-hero inline `◄`/`►` swap header cues are lightweight `PanelContainer` / `HBoxContainer` nodes handling mouse clicks via `_GuiInput` (NOT `BaseButton` instances), ensuring effortless mouse interaction without ever violating `CountVisibleInteractiveButtons() <= 10`.

---

## 3. 6-State Progressive Disclosure Combat HUD FSM (`CombatUiState`)

### 3.1 State Machine Diagram

```mermaid
stateDiagram-v2
    [*] --> CommandRoot : Battle Start / New Round (Phase 0)

    CommandRoot --> CommandSubDrawer : Skill / Item / Tactics [T or R1] / Vent [R or L2]
    CommandRoot --> TargetSelect : Attack (single-target) or Self/AoE Confirm
    CommandRoot --> QuickInspect : Scan [I / X / Square / CommandRoot Right-Click Foe] (if feature_scan_codex)
    CommandRoot --> Executing : Auto-Execute (final Front Hero confirmed) / Charge / Flee

    CommandSubDrawer --> TargetSelect : Select Targeted Skill, Kith Art, or Item
    CommandSubDrawer --> CommandRoot : Cancel [Esc / B / Right-Click] / Non-Targeted Toggle / Vent Queued
    CommandSubDrawer --> Executing : Select Charge or Flee inside Tactics

    TargetSelect --> CommandRoot : Confirm -> Auto-Advance to next Front Hero OR Cancel [Esc / B / Right-Click]
    TargetSelect --> QuickInspect : Scan [I / X / Square] on focused target
    TargetSelect --> Executing : Confirm final Front Hero (Smart Auto-Execute)

    QuickInspect --> CommandRoot : Close [Esc / B / I / Right-Click] (from CommandRoot)
    QuickInspect --> TargetSelect : Close [Esc / B / I / Right-Click] (from TargetSelect)

    Executing --> CommandRoot : Next Round Begins (Battle Ongoing)
    Executing --> BattleSummary : Victory / Defeat / IronboundCollapse / Fled

    BattleSummary --> [*] : Return to Overworld / Post-Battle Story Beat Hook
```

### 3.2 State Transition, Cancel/Step-Back & Focus-Ownership Matrix

| `CombatUiState` | Entry Trigger | Confirm (`Enter`/`Space`/`E`/`A`/Click) | Cancel (`Esc`/`Backspace`/`B`/Right-Click*) | Exclusive Focus Owner |
| :--- | :--- | :--- | :--- | :--- |
| **`CommandRoot`** | Round start; advancing to next Front hero; closing drawer/inspect | Opens `CommandSubDrawer` (`Skill`/`Item`/`Tactics`/`Vent`), opens `AspectLoomModalController` (`Dragon`), executes `Guard`/`Revert`, or enters `TargetSelect` (`Attack`). (`Up`/`Down` selects vertical commands; `Left`/`Right` triggers inline *BoF IV* Row Swap with zero collision!) | If active Front hero index > first living Front hero: **clears previous hero's queued order (refunding Strain) and steps back cleanly to Hero `N-1`**! On Hero 0, plays soft boundary cue. *(See Mouse `Right-Click` Disambiguation Rule below.)* | `CombatRootDeck` vertical primary command buttons |
| **`CommandSubDrawer`** | Selecting `Skill`, `Item`, `Tactics`, or `✦ Vent [R]` | Targeted Skill/Kith/Item → `TargetSelect`; Self/AoE/Vent/Formation → commits & returns to `CommandRoot` (or auto-advances); `Charge`/`Flee` → `Executing` | **Always** pops cleanly back to `CommandRoot` (zero order loss) | Active drawer (`CombatSubDrawer` or `CombatTacticsDrawer`) |
| **`TargetSelect`** | Confirming `Attack` or targeted Skill/Kith/Item | Locks order for active hero → auto-advances to next living Front hero OR triggers Smart Auto-Execute (`Executing`) | **Always** pops cleanly back to `CommandSubDrawer` (if entered from Skill/Item) or `CommandRoot` (if entered from Attack) | On-stage target selector (`TargetReticleOverlay`) |
| **`QuickInspect`** | Pressing `I` / `X` / `Square` (in `CommandRoot` or `TargetSelect`) or Right-Clicking a 3D enemy billboard in `CommandRoot` ONLY (requires `feature_scan_codex`) | Cycles between living enemies (`Left`/`Right` or Click) without spending AP or a turn | **Always** closes and returns to exact prior state (`CommandRoot` or `TargetSelect`) | `CombatQuickInspectPopover` |
| **`Executing`** | Final Front hero confirmed (or `Charge` / `Flee` / Reserve Vent Safeguard confirmed) | Disabled (input ignored except `V`/`R2` speed toggle & `Esc`/`B` to cancel `Charge`) | Cancels active `Charge` auto-attack at end of current round | None (stage owns viewport) |
| **`BattleSummary`** | `CombatOutcome != Ongoing` | Dismisses Victory/Defeat summary and triggers `MainController.OnBattleEnded` (including post-battle story beat evaluation) | Same as Confirm on Victory; Retry/Sanctuary option on Defeat | Summary modal CTA |

> **Deterministic Mouse `Right-Click` Disambiguation Rule (Zero Overlap):**
> - Inside **`CommandSubDrawer`**, **`CombatTacticsDrawer`**, **`QuickInspect`**, or **`TargetSelect`**: **`Right-Click` ALWAYS cancels / closes / pops one layer** (never ambiguously opening `QuickInspect` when trying to cancel targeting over an enemy sprite!).
> - Inside **`CommandRoot` ONLY**: **`Right-Click` raycasts 3D enemy hitboxes first** — if an enemy billboard is hit AND `HasFeature(feature_scan_codex)`, it opens `QuickInspect` and consumes the event; otherwise (`Right-Click` on empty stage/HUD), it performs Hero step-back (`Cancel`). (`I` / `X / Square` works for `QuickInspect` in BOTH `CommandRoot` and `TargetSelect`.)

### 3.3 Widget Visibility Matrix Across All 6 FSM States

| Semantic Control `Name` | `CommandRoot` | `CommandSubDrawer` | `TargetSelect` | `QuickInspect` | `Executing` | `BattleSummary` |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| `CombatTopStrip` | Visible | Visible | Visible | Visible | Slim Banner | Hidden |
| `CombatInitiativeRibbon` | Visible | Visible | Visible | Dimmed | Hidden | Hidden |
| `CombatStrainPill` | Contextual* | Contextual* | Contextual* | Contextual* | Contextual* | Hidden |
| `CombatActionBanner` | Hidden | Hidden | Hidden | Hidden | **Visible (1-line)** | Hidden |
| `CombatComboCounter` | Hidden | Hidden | Hidden | Hidden | **Contextual (Active Chain)** | Hidden |
| `CombatBottomChrome` | Visible | Visible | Collapsed | Dimmed | **Hidden** | Hidden |
| `CombatRootDeck` | **Visible** | Dimmed | Hidden | Dimmed | **Hidden** | Hidden |
| `BtnReserveVentPill` | Contextual* | Contextual* | Hidden | Hidden | **Hidden** | Hidden |
| `CombatSubDrawer` | Hidden | **Visible** (Skill/Item/Vent) | Hidden | Hidden | **Hidden** | Hidden |
| `CombatTacticsDrawer` | Hidden | **Visible** (Tactics) | Hidden | Hidden | **Hidden** | Hidden |
| `CombatQuickInspectPopover` | Hidden | Hidden | Hidden | **Visible** | **Hidden** | Hidden |
| `CombatPartyStrip` | Visible | Visible | Compact | Visible | Compact/Hidden | Hidden |
| `TargetReticleOverlay` | Hidden | Hidden | **Visible** | Highlight | **Hidden** | Hidden |
| `EnemyTargetNameplate` | Hidden | Hidden | **Visible** | Hidden | **Hidden** | Hidden |
| `CombatHelpFooter` | Visible (`22px`) | Visible (`22px`) | Visible (`22px`) | Visible (`22px`) | **Hidden** | Hidden |

*\*Contextual gates: `CombatStrainPill` is visible ONLY when `HasFeature(feature_dragon_loom)` OR `BattleStrain > 0`. `BtnReserveVentPill` is visible ONLY when `BackRow >= 1 && HasFeature(feature_reserve_lanes) && (AvailableStrain >= minVentCost || QueuedReserveVent != null)`.*

### 3.4 Focused Sub-Widget Contracts
1. **Slim Top Strip (`CombatTopStrip`, `<= 54px`):**
   - Houses `CombatInitiativeRibbon` (compact portrait chips showing deterministic Phase 2 turn order + glowing hovering **Chain Brackets** previewing exact Initiative-valid combo results before round lock — e.g., Stage 1 Turn-1 **`Gale Fang` (Torin, Init `52`) → `Azure Crescent` (Kael, Init `26`) = `Zephyr Edge`** [`finisher_zephyr_edge`]; Stage 2 **`Quickstep` (`57`) → `Windchime Rally` (`32`) = Buff Broadcast** and **`Gale Fang` (`52`) → `Sunburst` (`32`) = Radiant Resonance Amp** [native `formation_standard` Turn-1 vs slower `pack_valley_boars` Init `20`, or vs `pack_valley_kites` (`enemy_gale_harpy` Turn-1 `skill_codex_tailwind_step` Init `40`) on Opening EX Ambush or under `formation_relay` with `hero_torin` Slot 0 `42` lifting Lyra to `42 > 40` and Kael guarding], plus speed-tuned **`Ember Cut → Gale Needle`** via `formation_relay` [`hero_torin` Slot 0 guarding/buffing ⇒ Tier-2 **`Thermal Gale`** `combo_fire_wind`; `hero_torin` Slot 0 acting offensively `42 → 42 → 42`, `StepCount >= 2` ⇒ Tier-3 **`Cinder Cyclone`** `combo_fire_wind_t3`] or `acc_gale_feather` on Kael in `formation_standard` [`32` S0 → `32` S2 = **`Thermal Gale`** `combo_fire_wind`, clean even vs `pack_valley_kites` after Harpies act at `40`]; Stage 4 `formation_relay` anchored by **`hero_torin` (`EffAGL 42`) at Slot 0** [Torin-safe whether Torin attacks or guards: **`Tectonic Rend` (Brenna S1, `42`) → `Flare Buckshot` (Juno S2, `42`) = `Magma Salvo`** `finisher_magma_salvo`, and **`Taunt Slam` (Brenna S1, `47`) → `Spark Shot` (Juno S2, `47`) = `Magma Eruption`** `combo_earth_fire` / Tier-3 `Caldera Cataclysm` `combo_earth_fire_t3` if Torin opens with a fast attack; **`Taunt Slam` (Brenna S1, `47`) → `Flare Buckshot` (Juno S2, `42`) = `Magma Salvo`** when Torin S0 uses `Guard` `1042` or a fast skill `Gale Fang` `52` / `Quickstep` `57` / `Gale Rend` `57` so Torin `42` S0 < S2 does not intervene]; Stage 5 **`Brook Lash` (Nyssa) → `Cragbreaker` (Brenna) = `Mudslide Crush`** [`finisher_mudslide_crush` — clean in `formation_standard` Init `23` → `1` vs fast bosses like `boss_hollow_arbiter` Init `46 > 23` or on Opening EX Ambush, and across standard Ruins packs `enemy_copper_drone` `22` / `boss_aegis_warden` `15` via `formation_relay` `hero_torin` S0 `42` → `hero_nyssa` S1 `42` → `hero_brenna` S2 `32 > 22/15`]; or Tier-4 Catastrophes).
   - **Peripheral *BoF IV* Color-Coded Rim:** Thin 2–3px screen-edge border signals round initiative peripherally — **Green** (Opening EX Ambush advantage), **Blue** (standard speed order), **Red** (enemy alert/ambush).
   - Compact `CombatStrainPill` (hidden until `feature_dragon_loom` unlocked or `BattleStrain > 0`, color-coded across Harmonic / Overdrive / Feral Brink), plus the **`2` Top Strip `BaseButton`s**: `1x/2x/4x [V]` Speed Pill and `☰` Log Pill (`[L]`).
   - During `Executing`, `CombatInitiativeRibbon` hides and `CombatTopStrip` displays only the 1-line `CombatActionBanner` plus the dynamic arcade `CombatComboCounter` (`N HIT!`, visible strictly while a chain is active).
2. **Compact *BoF IV*-Style Vertical 4–5 Root Command Stack (`CombatRootDeck`):**
   - Structured as a crisp **single-column vertical command stack** (`4–5` compact `BaseButton` rows × `20–22px`, `14px` font) directly beneath a `24px` Active Hero Header row (`◄ 1st Kael ►` + right-aligned `BtnCmdTactics`), fitting cleanly within `<= 136px` (`+ 22px` footer = `158px <= 160px`):
     1. **`BtnCmdAttack` (`Attack`):** Standard weapon strike → enters `TargetSelect`.
     2. **`BtnCmdSkills` (`Skill`):** Opens `CombatSubDrawer` with clean segmented tabs: `Arts & Codex` (always available once `feature_hero_skills`) and contextual `Kith Art` tab (visible ONLY for companions when `HasFeature(feature_kith_resonance)`).
     3. **`BtnCmdGuard` (`Guard`):** `50%` damage mitigation + automatic deterministic Guard-Observe learning (honoring *BoF IV* by eliminating a separate 5th `Examine` root icon).
     4. **`BtnCmdItem` (`Item`):** Opens `CombatSubDrawer` for consumables & caught fish (`consumable_herb_salve`, `consumable_ether_tonic`, `fish_*`).
     5. **`BtnCmdDragon` (`Dragon` / `Revert`):** Shown **exclusively** on `hero_kael`'s turn AND **strictly hidden** until `HasFeature(feature_dragon_loom)`. In human form opens `AspectLoomModalController`; while transformed switches label to `Revert` (`0 AP`, defensive stance).
   - Because commands stack vertically (`Up`/`Down` navigation), **`Left`/`Right`** is 100% free in `CommandRoot` for instant *BoF IV*-style inline Row Swapping on Keyboard AND Steam Deck/Gamepad! Paired with `BtnCmdTactics` (`Tactics [T/R1]`), worst-case visible `BaseButton`s stay strictly **`5 + 1 + 1 + 1 + 1 = 9 <= 10`** (`CountVisiblePrimaryCommandButtons() <= 5`, `CountVisibleInteractiveButtons() <= 10`).
3. **Inline *BoF IV* Zero-Clutter Row Swapping (Zero Navigation Collision):**
   - Completely eliminates the legacy 6× `⇄` swap buttons.
   - When `PartySize >= 4` AND `HasFeature(feature_reserve_lanes)`: the active hero header displays subtle `◄ 1st Kael ►` visual cues. Pressing **`Left`/`Right`** (`Arrows`/`A`/`D` OR Gamepad `D-Pad Left/Right` / `L-Stick Left/Right`) directly in `CommandRoot`, Keyboard `[` / `]` (`combat_swap_prev` / `combat_swap_next`), or clicking the `◄`/`►` cues or any recessed Back-Row mini-chip inside `CombatPartyStrip` performs a 0-AP, 0-turn Front↔Back swap with **zero menu-navigation collision**.
   - Both the `◄`/`►` header cues and all `CombatPartyStrip` Front Hero plates / recessed Back-Row mini-chips are implemented as lightweight `PanelContainer` / `HBoxContainer` `_GuiInput` hit-regions (NOT `BaseButton` nodes), preserving full mouse clickability without inflating `CountVisibleInteractiveButtons()`.
   - Completely hidden when `PartySize < 4` or `!HasFeature(feature_reserve_lanes)`. Swapping clears any queued order on the affected slots (plus stale `chassis_bond` transforms if the partner leaves Front) and refunds `ReservedStrainCost`. Attempting to swap an `IsMerged` Bond-Hybrid partner, move an active transformed Dragon Kael (`IsDragon == true`) into Back-Row slots `3..5` without `Revert`ing first (Front↔Front `0..2` remains legal), or violate the Empty Front-Row guard displays a 1-line toast in `CombatHelpFooter`.
4. **Contextual Reserve Vent Pill (`BtnReserveVentPill` — `✦ Vent [R]`):**
   - Define **`minVentCost` dynamically** as `min(vent.StrainCost)` across all currently living, non-merged, off-cooldown Back-Row heroes (never hardcoded to `20`: at Stage 3 when `hero_brenna` is solo in Back Slot 3, `minVentCost == 25` for `vent_brenna_stonewall_vent`; swapping `hero_kael` or `hero_torin` into Back Row lowers `minVentCost` to `20`; `hero_juno`'s **`Thermal Heat-Sink`** [`vent_juno_heat_sink`] costs `35`).
   - Visibility condition: `BackRowLivingCount >= 1 && HasFeature(feature_reserve_lanes) && (AvailableStrain >= minVentCost || QueuedReserveVent != null)`.
   - Clicking or pressing `R` / `L2` opens a compact 1–3 Vent drawer (`<= 220px` tall) displaying exact Strain cost, Phase-1 effect, and active queued indicator.
5. **Unified Secondary `Tactics` Drawer (`CombatTacticsDrawer` — `[T / R1]`):**
   - Consolidates all non-root tactical meta-controls cleanly out of `CommandRoot`:
     1. **Formation Selector (5 Pips):** `Standard`, `Vanguard`, `Bulwark`, `Relay`, `Sanctum` — **hidden/locked to `Standard`** when `PartySize == 1` or `!HasFeature(feature_formations)`.
     2. **Reserve Vent Shortcut:** Hidden when `BackRowLivingCount == 0` or `!HasFeature(feature_reserve_lanes)`.
     3. **Auto-Attack (`Charge`):** Repeats basic attacks cleanly (cancelable via `Esc` / `B` or `C` / `Y` at end of round).
     4. **Flee:** Enabled on standard packs; clearly badged locked on boss fights.
     5. **On-Demand Combat Log (`[L]`):** Toggles a scrollable combat/math ticker drawer strictly on request (never pinned permanently over the stage).
     6. **Practice Golem Drill Mode (ONLY during `pack_haven_golem`):** Exposes the **4 HUD Drill modes** (`neutral`, `counter_tester`, `flat_barrier_100`, `disrupt_test`) + `Retreat` *(aligning with `CombatHudController.cs` & top-level enum `PracticeGolemMode` [`Dracokith.Core.Combat`] with its 5 values [`Neutral`, `PassiveDummy`, `CounterTester`, `FlatBarrier100`, `DisruptTest`], while referencing `data/haven.json`'s `practice_golem_config.modes` `["neutral", "flat_barrier_100", "disrupt_test"]`)*.
6. **Direct On-Stage `TargetSelect` (`TargetReticleOverlay` + `EnemyTargetNameplate`):**
   - Replaces legacy `Foe:` and `Ally:` pre-action cycler buttons completely.
   - Projects a crisp bouncing gold reticle onto the focused 3D actor via `Camera3D.UnprojectPosition` (`TargetReticleOverlay`), backed by camera raycast click-to-target (`IsometricCombatArenaController` + `CombatBillboardActor3D`).
   - Displays a compact floating `EnemyTargetNameplate` (`Name Lv | HP Bar & Honest Phase Pips | Weak/Resist Icons | Azure Rune Badge`).
   - **Smart Snapping:** Single-surviving-enemy actions pre-focus that foe for instant 1-press confirm; `AllEnemies`, `FrontAllies`, `AllAllies`, and `Self` actions highlight affected targets cleanly for 1-press confirm.
7. **Free-Action `QuickInspect` (`CombatQuickInspectPopover` — `[I / X / Square]`):**
   - Non-turn-consuming `0-AP` free scan (honoring [`01-decision-charter.md`](./01-decision-charter.md) §3.1 — always free, never gated behind a late-game skill or consumable!). In `StoryCampaign`, `feature_scan_codex` unlocks at **Stage 1 (`beat_01_recruit_torin`)**, coinciding with the very first Azure Rune encounter (`pack_valley_boars`), and is active from **Frame 1** in `VerticalSliceSandbox`.
   - Displays exact HP, Honest Phase Pips, Elemental Weak/Resist/Immune/Absorb icons, Flat Barrier threshold, Boss Disrupt Meter, and Azure Rune Insight Pips (`Curr / Required`); marks the target scanned and updates `bestiary_entries_scanned`.
8. **Progressive `AspectLoomModalController`:**
   - Filters `chassis_bond` Hybrid partners **strictly** to currently recruited, living, unmerged Front-Row companions (`LivingFront >= 2` required).
   - Clearly distinguishes unlocked slots/aspects from discovery-gated aspects (`shrine_stone_bastion` / later story beats) without dumping locked clutter onto early players.

---

## 4. Deterministic Semantic Control `Name`s, Telemetry API & Headless CLI Contract

To guarantee deterministic automated verification across M3, M4, and E2E tests (`PROJECT.md` § Interface Contracts #3), every identifier below is **binding verbatim**:

### 4.1 All 21 Deterministic Semantic `Control.Name`s (`CombatHudController`)

| Zone | Exact Required `Control.Name`s (21 Total) |
| :--- | :--- |
| **Top Strip (5)** | `CombatTopStrip`, `CombatInitiativeRibbon`, `CombatStrainPill`, `CombatActionBanner`, `CombatComboCounter` |
| **Bottom Chrome & Root Commands (9)** | `CombatBottomChrome`, `CombatRootDeck`, `BtnCmdAttack`, `BtnCmdSkills`, `BtnCmdGuard`, `BtnCmdItem`, `BtnCmdDragon`, `BtnCmdTactics`, `BtnReserveVentPill` |
| **Drawers, Stage, Party & Footer (7)** | `CombatSubDrawer`, `CombatTacticsDrawer`, `CombatQuickInspectPopover`, `CombatHelpFooter`, `CombatPartyStrip`, `TargetReticleOverlay`, `EnemyTargetNameplate` |

### 4.2 All 13 Read-Only Telemetry & Test Hooks (`CombatHudController`)

```csharp
public enum CombatUiState
{
    CommandRoot,
    CommandSubDrawer,
    TargetSelect,
    QuickInspect,
    Executing,
    BattleSummary
}

// Required public read-only telemetry surface on CombatHudController:
public CombatUiState CurrentUiState { get; }
public int CountVisiblePrimaryCommandButtons();   // MUST be <= 5 in CommandRoot
public int CountVisibleInteractiveButtons();      // Visible BaseButton count across entire HUD in CommandRoot; MUST be <= 10 (worst-case 3+3 Kael + Vent = 9 <= 10; party plates/chips/swap cues are non-BaseButton PanelContainer _GuiInput hit-regions)
public double ComputeOccludedScreenRatio();       // MUST be <= 0.28 in CommandRoot, <= 0.12 in Executing
public double GetTopChromeHeight();               // MUST be <= 54.0
public double GetBottomChromeHeight();            // MUST be <= 160.0
public bool HasPermanentSidebars();               // MUST be false
public bool IsBackRowVisible();
public bool IsReserveVentPillVisible();
public bool IsStrainPillVisible();
public bool IsDragonCommandVisible();
public string ActiveTargetName { get; }
public int ActiveHeroPartySlot { get; }
```

### 4.3 Headless Godot 4.8 CLI & `--e2e-probe` Contract (`HeadlessSmokeTest.cs` & `MainController.cs`, M4 & E2E)
Implemented via `godot/scripts/Debug/HeadlessSmokeTest.cs` and `godot/scripts/App/MainController.cs` (`PROJECT.md` §3):
- **Full Smoke Suite:** `/home/antigravity/.local/bin/godot4 --headless --path godot -- --smoke-test` *(all suites; exit code `0`)*
- **Targeted Smoke Suites:** `/home/antigravity/.local/bin/godot4 --headless --path godot -- --smoke-test=combat-ux|campaign|sandbox` *(exit code `0`)*
- **Structured E2E Probe:** `/home/antigravity/.local/bin/godot4 --headless --path godot -- --e2e-probe=<scenario> --e2e-out=<json_path>`

| # | `<scenario>` | Required Behavioral & Telemetry Assertions |
| :-: | :--- | :--- |
| **1** | `combat_stage0_solo` | Stage 0 Solo Kael battle (`pack_valley_scout`); measures HUD metrics in `CommandRoot` & `Executing`, drives `Attack → TargetSelect → Confirm` & `Cancel`, verifies 1-hero battle resolution with zero Back Row / Strain / Dragon / Formation noise. |
| **2** | `combat_stage1_duo` | Stage 1 Kael + Torin battle (`pack_valley_boars`); verifies 2-hero plates, Back Row hidden, Combo chain preview & Free `Scan` (`QuickInspect`) popover, and `Cancel` step-back from Hero 2 to Hero 1. |
| **3** | `combat_stage2_trio_loom` | Stage 2 Kael + Torin + Lyra battle (`pack_valley_kites`); verifies Strain pill + `Dragon` button + `Kith` tab + `Formations` inside `Tactics`, with Back Row still hidden. |
| **4** | `combat_stage3_reserve` | Stage 3 4-hero (`3+1`, +Brenna) battle; verifies Back-Row mini-chips appear, inline Row Swap executes at 0 cost, and `BtnReserveVentPill` stays hidden at `0%` Strain and surfaces once `AvailableStrain >= minVentCost` (`25` for solo Back-Row Brenna; `20` if Kael/Torin rotated back). |
| **5** | `combat_full_6_sandbox` | Full 6-hero (`3+3`) boss/golem battle; verifies `<= 5` primary root buttons, `<= 10` total interactive root controls, `>= 72%` open stage in `CommandRoot`, `>= 88%` open stage in `Executing`, `0px` permanent sidebars, Golem drill controls tucked in `Tactics`, and `L` log drawer toggle. |
| **6** | `campaign_full_arc` | Starts `StoryCampaign` at Stage 0 (`Party == 1`), triggers all 6 beats (`beat_00_valley_arrival`..`beat_05_recruit_nyssa_bond`) via real `GameSession`/`ZoneBase3D`/recruitment flow, verifies party grows `1 → 2 → 3 → 4 → 5 → 6`, campfire billboards & vignettes filter strictly to recruited heroes, World Map zones unlock progressively, out-of-combat Party Formation swap works, and save/reload round-trips cleanly. |
| **7** | `sandbox_and_f1_jump` | Starts `StoryCampaign` at Stage 0, triggers `F1` stage jumps (`AdvanceToStoryStage`) & `Unlock Full 6-Hero Sandbox` (`UnlockAllCampaignProgression`) idempotently, verifies zero duplicate heroes/items and full 3-zone traversal. |

- **All 21 Mandatory Deterministic JSON Output Fields (`--e2e-out=<json_path>`):**
  `scenario`, `passed`, `errors`, `party_count`, `stage_index`, `ui_state_root`, `primary_root_buttons`, `total_root_buttons`, `open_stage_ratio_root`, `open_stage_ratio_executing`, `top_chrome_px`, `bottom_chrome_px`, `has_permanent_sidebars`, `back_row_visible`, `reserve_vent_pill_visible`, `strain_pill_visible`, `dragon_cmd_visible`, `completed_beats`, `unlocked_features`, `unlocked_zones`, `details`.

---

## 5. Input Ergonomics Matrix, `project.godot` Conflict Resolution & Focus Hygiene

### 5.1 Complete `godot/project.godot:69–127` Input Audit & Exploration-vs-Combat Isolation
Auditing the entire `godot/project.godot:69–127` `[input]` map uncovered **4 direct input collisions** plus **4 shared Exploration-vs-Combat physical bindings** that M3 MUST cleanly resolve and isolate:

#### Direct Legacy `project.godot` Collisions (Must Modify `project.godot` & `IsometricCombatArenaController.cs`)

| # | Legacy `project.godot` Binding | Exact Conflict | Binding M3 Resolution (Zero Collisions) |
| :-: | :--- | :--- | :--- |
| **1** | `cycle_leader_next` (`L99`): `Tab` (`4194306`) | Collides directly with Godot's built-in GUI focus traversal (`ui_focus_next`), snapping focus out of active modals/drawers. | **Remove `Tab` from `cycle_leader_next`** and suppress/override `ui_focus_next` in Combat so `Tab` never leaks focus across off-layer controls. |
| **2** | `interact` (`L71`): `E` (`69`) | Collides if `Q`/`E` were used for inline Row Swap — pressing `E` would accidentally trigger Confirm instead of Swap! | Keep **`E` / `Enter` / `Space` strictly as Confirm (`interact`)**. Bind inline Row Swap cleanly to **`Left`/`Right` (`Arrows`/`A`/`D` and Gamepad `D-Pad`/`L-Stick`) directly in `CommandRoot`** (collision-free thanks to the *BoF IV* vertical command stack!) plus Keyboard **`[` / `]`** (`combat_swap_prev` / `combat_swap_next`) and `_GuiInput` click on `◄`/`►` cues or Back-Row mini-chips. |
| **3** | `cycle_leader_next` (`L100`): `R` (`82`) | Collides with quick **`Reserve Vent [R]`** (`combat_vent`); rebinding it to `]` would collide with `combat_swap_next` (`]`). | **Remove both `Tab` and `R` from `cycle_leader_next`** and rebind overworld keyboard `cycle_leader_next` strictly to **`X`** (NOT `]` — zero overlap with `combat_swap_next`!), while **`IsometricCombatArenaController.cs:140` MUST stop listening to `cycle_leader_next` during Combat**. **`R`** belongs exclusively to **`combat_vent`** in Combat. |
| **4** | `cycle_leader_next` (`L101`): `R1/RB` (`btn 10`) | Collides with **`Tactics [R1]`** (*BoF IV* `menu-R1`) if `IsometricCombatArenaController.cs:140` handles `cycle_leader_next` in Combat. | Define explicit combat action **`combat_tactics`** (`T` + `R1/RB`). In Exploration, `L1`/`R1` cycles field leaders (`Q`/`X` on keyboard); in Combat, `IsometricCombatArenaController.cs:140` stops listening to `cycle_leader_next`, routing `R1/RB` exclusively to `combat_tactics` and `L1/LB` (`cycle_leader_prev`) to cycling active Front hero (zero overlap!). |

#### Exploration-vs-Combat Context Isolation (`godot/project.godot:77–127`)
The following **4 physical bindings** are owned by Exploration actions in `project.godot:77–127` and MUST be **suspended while Combat is active** so their Combat counterparts operate with zero cross-mode overlap:

| # | Overworld Action (`project.godot`) | Shared Physical Input(s) | Suspended in Combat → Exclusive Combat Owner |
| :-: | :--- | :--- | :--- |
| **1** | `field_action` (`L77–82`) | `Mouse Left-Click`, Gamepad `X / Square` (`btn 2`) | Suspended in Combat → `Mouse Left-Click` drives UI/3D raycast picking; `X / Square` owns **`combat_inspect`** (`QuickInspect`) |
| **2** | `sprint` (`L104–108`) | Gamepad `L2 / LT` (`axis 4`) | Suspended in Combat → `L2 / LT` owns **`combat_vent`** (`Reserve Vent`) |
| **3** | `open_camp_menu` (`L110–114`) | Keyboard `C` (`67`), Gamepad `Y / Triangle` (`btn 3`) | Suspended in Combat → `C` & `Y / Triangle` own **`combat_charge`** (`Charge` Auto-Attack) |
| **4** | `open_codex_menu` (`L116–120`) | Gamepad `Back / Select` (`btn 4`) | Suspended in Combat → `Back / Select` owns **`combat_log`** (on-demand Combat Log) |

### 5.2 Conflict-Free Combat Input Ergonomics Matrix (M3 `project.godot` Actions)

| Combat Action (`project.godot` Action Name) | Keyboard | Mouse | Gamepad | Notes |
| :--- | :--- | :--- | :--- | :--- |
| **Navigate Vertical Commands / Cycle Targets & Tabs** (`move_*` / `ui_*`) | `W/S` or `Up/Down` (vertical `CommandRoot` & drawers); `A/D` or `Left/Right` (tabs/targets inside drawers, `TargetSelect`, `QuickInspect`) | Hover / Left-Click | `D-Pad` / `L-Stick` (`Up/Down` in `CommandRoot`; `Left/Right` in `TargetSelect`, drawers, `QuickInspect`) | Scoped strictly to active `CombatUiState` focus owner; zero overlap with `CommandRoot` inline Row Swap |
| **Confirm Action / Target** (`interact`) | `Enter`, `Space`, `E` | Left-Click | `A / Cross` | Never overloaded with Row Swap (`field_action` suspended in Combat) |
| **Cancel / Pop Layer / Step-Back Hero** (`cancel`) | `Esc`, `Backspace` | **Right-Click** *(always cancels in drawers / `TargetSelect` / `QuickInspect`; in `CommandRoot` off-enemy only — see §3.2 disambiguation rule)* | `B / Circle` | Pops 1 FSM layer; on `CommandRoot` Hero `N` steps back to Hero `N-1` |
| **Inline Row Swap (Front ↔ Back)** (`combat_swap_prev`, `combat_swap_next`) | **`Left`/`Right` (`A`/`D`/`Arrows`) directly in `CommandRoot`**, OR `[` / `]` | `_GuiInput` Click on `◄`/`►` cue or recessed Back-Row mini-chip (`PanelContainer`) | **`D-Pad Left/Right` / `L-Stick Left/Right` directly in `CommandRoot`** | Active ONLY when `PartySize >= 4` & `feature_reserve_lanes`; 100% collision-free with vertical `CombatRootDeck` |
| **Cycle Active Front Hero** (`cycle_leader_prev`) | `Q` | `_GuiInput` Click on Front Hero plate (`PanelContainer`, non-`BaseButton`) | `L1 / LB` | Jumps cleanly between Front heroes (`cycle_leader_next` ignored in Combat) |
| **Open `Tactics` Drawer** (`combat_tactics`) | `T` | Click `BtnCmdTactics` (`BaseButton`) | `R1 / RB` | Mirrors *BoF IV* `menu-R1`; holds Formations, Charge, Flee, Log, Golem Modes |
| **Quick Reserve Vent** (`combat_vent`) | `R` | Click `BtnReserveVentPill` (`BaseButton`) | `L2 / LT` (`sprint` suspended) | Active ONLY when `BtnReserveVentPill` is eligible |
| **Free Scan / `QuickInspect`** (`combat_inspect`) | `I` *(in `CommandRoot` & `TargetSelect`)* | **Right-Click 3D enemy billboard in `CommandRoot` ONLY** *(see §3.2 priority rule)* | `X / Square` *(in `CommandRoot` & `TargetSelect`; `field_action` suspended)* | Mirrors *BoF IV* `Square`; 0-AP, 0-turn free (`feature_scan_codex`) |
| **Toggle / Cancel Auto-Attack (`Charge`)** (`combat_charge`) | `C` (`open_camp_menu` suspended) | Click inside `Tactics` | `Y / Triangle` (`open_camp_menu` suspended) | Mirrors *BoF IV* `Triangle` cancel; cancels cleanly at round end |
| **Toggle On-Demand Combat Log** (`combat_log`) | `L` | Click Top Strip `☰` Log Pill (`BaseButton`) | `Back / Select` (`open_codex_menu` suspended) | Slides compact log drawer in/out; never permanently pinned |
| **Cycle Battle Speed (`1x / 2x / 4x`)** (`toggle_speed`) | `V` | Click Top Strip Speed Pill (`BaseButton`) | `R2 / RT` | Active in both `CommandRoot` and `Executing` |

### 5.3 Focus Hygiene & Sequential Auto-Advance / Smart Auto-Execute
1. **Zero Destructive Rebuilds on Click:** `CombatHudController` MUST update pre-allocated/pooled `Control` nodes in place rather than calling `ClearContainer()` → `QueueFree()` across 8 containers on click. Preserves keyboard/gamepad focus stability across refreshes.
2. **State-Scoped Focus Isolation:** Only controls belonging to the active `CombatUiState` accept keyboard/gamepad focus (`FocusModeEnum.All`); inactive background controls drop to `FocusModeEnum.None`. Mouse hover MUST NOT steal active keyboard/gamepad focus until genuine `InputEventMouseMotion` occurs.
3. **Sequential Auto-Advance & Smart Auto-Execute:** Confirming an order for Front Hero `0` automatically advances focus to Hero `1` → Hero `2` (skipping KO'd/Merged slots). Confirming the final living Front hero automatically executes the round — eliminating the mandatory `EXECUTE ROUND` button click — **WITH a Reserve Vent Safeguard:** whenever `BackRowLivingCount >= 1 && HasFeature(feature_reserve_lanes) && AvailableStrain >= minVentCost && QueuedReserveVent == null`, the HUD pauses briefly with a lightweight 1-line confirmation prompt (`[Space/A] Fight!   [R/L2] Add Reserve Vent`, configurable via a `Tactics` toggle `Auto-Execute Round`) so players never accidentally waste an unspent high-Strain Reserve Vent window.
4. **Single `22px` Contextual Help Footer (`CombatHelpFooter`):** Renders one crisp, device-adaptive line of control prompts (auto-switching Keyboard/Mouse vs. Gamepad glyphs on last input device) with ellipsis truncation and zero multi-line wrapping.

---

## 6. 6-Stage `Travel → Story Beat → Recruit` & Mechanic Onboarding Matrix

### 6.1 Master Stage `0..5` + `VerticalSliceSandbox` UI Visibility Matrix

All **13** `CanonicalFeatureFlags` (`Dracokith.Core.Models.CanonicalFeatureFlags`) govern both Core simulation guardrails (`03` §2.2.1) and progressive HUD disclosure:
`feature_basic_combat`, `feature_hero_skills`, `feature_scan_codex`, `feature_elemental_combos`, `feature_dragon_loom`, `feature_formations`, `feature_kith_resonance`, `feature_reserve_lanes`, `feature_campfire_loops`, `feature_mentors_codex`, `feature_haven_hub`, `feature_fast_travel`, `feature_cozy_loops`.

| Stage / Mode | Beat ID & Recruited Layout | Newly Unlocked Flags (`Cumulative Count`) | Combat HUD Elements Visible | Overworld, Camp & Hub UI Visible |
| :--- | :--- | :--- | :--- | :--- |
| **Stage 0** *(Solo Start)* | `beat_00_valley_arrival`<br>`[Kael]` (`1` Front) | `feature_basic_combat`, `feature_hero_skills` (`2/13`) | 4 base cmds (`Attack`, `Skill`, `Guard`, `Item`), `Tactics` (`Charge`/`Flee`/`Log` only), 1 Hero plate. **Hidden:** `Scan`, Chain Brackets, `Dragon`, `Strain`, `Kith`, `Formations`, Back Row, Swap, `Vent`. | `zone_pastoral_valley`, 1-line Objective Banner, `verb_blade_slash`, `pack_valley_scout`. **Hidden:** Strain/Haven/Meal badges on Exploration HUD. |
| **Stage 1** *(Duo)* | `beat_01_recruit_torin`<br>`[Kael, Torin]` (`2` Front) | `feature_elemental_combos`, `feature_scan_codex` (`4/13`) | **+ Live Chain Brackets** (`Gale Fang` → `Azure Crescent` = **`Zephyr Edge`** [`finisher_zephyr_edge`]), **+ Free `QuickInspect` (`Scan [I]`)**, 2 Hero plates. **Still Hidden:** `Dragon`, `Strain`, `Kith`, `Formations`, Back Row, Swap, `Vent`. | **+ Leader Swap (`L1`/`R1`)**, `verb_pick_lock`, `pack_valley_boars` Azure Rune learning. |
| **Stage 2** *(Full Front Trio)* | `beat_02_recruit_lyra_loom`<br>`[Kael, Torin, Lyra]` (`3` Front) | `feature_dragon_loom`, `feature_kith_resonance`, `feature_formations`, `feature_campfire_loops` (`8/13`) | **+ `BtnCmdDragon` (Kael)**, **+ `CombatStrainPill`**, **+ `Kith Art` tab**, **+ 5 `Formations` in `Tactics`**, 3 Front plates (`Quickstep` → `Windchime Rally` Buff Broadcast & `Gale Fang` → `Sunburst` Radiant Amp — native `formation_standard` vs slower `pack_valley_boars` Init `20`, or vs `pack_valley_kites` [Harpies Init `40`] on EX Ambush / `formation_relay` w/ Torin S0 `42` & Kael guarding; `Ember Cut` → `Gale Needle` = **`Thermal Gale`** [`combo_fire_wind`] via `acc_gale_feather` or `formation_relay` w/ Torin S0 guarding/buffing, escalating to **`Cinder Cyclone`** [`combo_fire_wind_t3`] if Torin acts offensively `42→42→42`). **Still Hidden:** Back Row, Inline Swap, `Vent`. | **+ `camp_alder_hearth`** (dynamic 3 heroes, Vignettes/Banter for recruited heroes, Strain Grounding, Aspect Loom Codex, Out-of-Combat Formation Editor), `verb_updraft_glide`; Aspects `chassis_whelp`, `affinity_ember`, `affinity_gale`. |
| **Stage 3** *(4th-Hero *BoF IV* Milestone!)* | `beat_03_recruit_brenna_reserve`<br>`[Kael, Torin, Lyra \| Brenna]` (`3+1`) | `feature_reserve_lanes`, `feature_haven_hub`, `feature_mentors_codex`, `feature_fast_travel` (`12/13`) | **+ Recessed Back-Row mini-chips**, **+ Inline 0-cost Row Swap**, **+ Contextual `BtnReserveVentPill`** (`minVentCost == 25` for solo Back-Row Brenna, `20` if Kael/Torin rotated back), **+ `chassis_bond` Hybrids**. | **+ `zone_frontier_haven`**, **+ Camp Haven Fast-Beacon & World Map Fast-Travel**, **+ Mentor & Skill Codex Desk** (`mentor_halda`), `verb_heavy_push` → `shrine_stone_bastion` (`affinity_stone`, `catalyst_anchor`); Aspects `chassis_vanguard`, `chassis_bond`. |
| **Stage 4** *(3+2 Cozy Expansion)* | `beat_04_recruit_juno`<br>`[Kael, Torin, Lyra \| Brenna, Juno]` (`3+2`) | `feature_cozy_loops` (`13/13` — All flags!) | Full Combat HUD + Juno's **`Thermal Heat-Sink`** (`vent_juno_heat_sink`, `35` Strain) & `formation_relay` Earth→Fire combos anchored by `hero_torin` (`EffAGL 42`) at Slot 0 (Torin-safe: `Tectonic Rend` [S1 `42`] → `Flare Buckshot` [S2 `42`] = **`Magma Salvo`** [`finisher_magma_salvo`], `Taunt Slam` [S1 `47`] → `Spark Shot` [S2 `47`] = **`Magma Eruption`** [`combo_earth_fire`] / `combo_earth_fire_t3` on fast Torin opener; `Taunt Slam` [`47`] → `Flare Buckshot` [`42`] = **`Magma Salvo`** when Torin S0 `Guard`s or uses a fast skill `Gale Fang`/`Quickstep`/`Gale Rend`). | **+ Rhythm Fishing (`fish_hole_alder_bend`)**, **+ Hunting/Foraging (`grove_alder_glade`)**, **+ Campfire Cooking** & Meal badge on Exploration HUD, `mentor_osric`, `catalyst_invert`, `catalyst_ascend`, `verb_trick_shot`. |
| **Stage 5** *(Full 3+3 Ensemble)* | `beat_05_recruit_nyssa_bond`<br>`[Kael, Torin, Lyra \| Brenna, Juno, Nyssa]` (`3+3`) | *(All 13 flags active)* | Full 3+3 Slick Rotation, Emergency Back-Row Vault, `Brook Lash` → `Cragbreaker` = **`Mudslide Crush`** (`finisher_mudslide_crush` — clean in `formation_standard` [Init `23`→`1`] vs fast bosses like `boss_hollow_arbiter` [`46`] or on EX Ambush, and across standard Ruins packs [`enemy_copper_drone` `22`, `boss_aegis_warden` `15`] via `formation_relay` `hero_torin` S0 `42` → `hero_nyssa` S1 `42` → `hero_brenna` S2 `32`), 3-Boss Disrupt & Lingering Delve Strain mastery. | **+ `zone_ancient_ruins`**, `mentor_vess`, `affinity_tide`, `verb_aquatic_dive`, `choice_reliquary_seal`, `vault_solvayne_echo_01`. |
| **`VerticalSliceSandbox`** *(QA Preset)* | `GameState.CreateVerticalSliceDefault`<br>`[Kael, Brenna, Lyra \| Torin, Juno, Nyssa]` (`3+3`) | All `13/13` flags return `true` unconditionally | Full 6-hero HUD immediately from Frame 1 (including `Scan`, `Dragon`, `Strain`, `Formations`, Back Row, Swap, contextual `Vent`), obeying identical `<= 5` / `<= 10` / `>= 72%` budgets. | All 3 zones, all 6 heroes, all `unlocked_by_default` Aspects & `mentor_osric` open immediately; `affinity_stone` & `catalyst_anchor` remain `shrine_stone_bastion` discoveries. |

### 6.2 Dual Start Modes & `F1` Stage Jumper
- **`TitleScreenController.cs`:** Primary CTA **"Start New Adventure"** (`GameStartMode.StoryCampaign` → `GameState.CreateStoryCampaignStart`) sits above Secondary CTA **"Full-Roster Sandbox (Lv 10)"** (`GameStartMode.VerticalSliceSandbox` → `GameState.CreateVerticalSliceDefault`).
- **`PlaytestDebugOverlayController.cs` (`F1` / `` ` `` / `L3+R3` / `Select+R3`):** Provides 1-click **Jump to Stage `0..5`** (`StoryProgressionEngine.AdvanceToStoryStage`), idempotent **Unlock Full 6-Hero Sandbox** (`StoryProgressionEngine.UnlockAllCampaignProgression`), and the relocated 10-item **Vertical Slice QA Completion Checklist** (zero duplicate heroes/items on repeated presses).

### 6.3 Overworld Story Triggers, Live-World Dialogue & Recruitment Presentation
1. **Spatial Triggers & Pre-Recruitment NPCs:** `ZoneBase3D` + zone controllers spawn `StoryTriggerArea3D` volumes and visible pre-recruitment companion billboards (`npc_recruit_torin`, `npc_recruit_lyra`, `npc_recruit_brenna`, `npc_recruit_juno`, `npc_recruit_nyssa`) until their corresponding beat completes; `MainController.OnBattleEnded` evaluates post-battle beats (`OnPackDefeated`, e.g., `pack_valley_scout` → `beat_01_recruit_torin`).
2. **Non-Blocking Bottom-Third Live-World Dialogue:** Story beats render inside a clean BoF-style bottom-third dialogue frame keeping the upper 2/3 of the live 2.5D world unobstructed, displaying each speaker's Yoshikawa-inspired portrait driven by `DialogueLine.Expression` (`neutral`, `happy`, `determined`, `surprised`, `damaged`).
3. **Celebratory `CompanionRecruitedBanner` + 1-Card Mechanic Spotlight:** Recruiting a companion triggers a crisp banner showcasing their portrait, Fixed Element, and Field Verb, followed by **at most 1 concise Mechanic Spotlight card** (`MechanicSpotlightTitle` + `MechanicSpotlightBody`) — strictly forbidding multi-page tutorial modal chains.
4. **Warm Diegetic Obstacle Hints:** Interacting with an obstacle requiring an unrecruited companion (e.g., `obs_valley_cracked_boulder` before Stage 3 Brenna) displays an in-world party remark pointing toward that companion's direction rather than a raw system error.

### 6.4 Dynamic `1..6` Hero Scaling Across Camp, Exploration HUD, World Map & Party Editor
- **Dynamic Campfire (`PastoralValleyController` & `CampfireOverlayController`):** Campfire billboards dynamically spawn/position strictly for `game.Party.Heroes` (`1..6`); Vignettes and Banter filter strictly to recruited heroes (`BondEngine` isolation).
- **Progressive `ExplorationHud`:** Adds a clean 1-line **Current Objective Banner** powered by `StoryProgressionEngine.GetCurrentObjective(...)`, and reveals Delve Strain, Haven Tick, and Active Meal badges progressively only once their respective feature flags unlock.
- **Immersive `WorldMapOverlayController`:** Replaces the legacy developer QA checklist with BoF-style pulsing **`!` Story Beat pins**, progressive zone unlocking (`zone_pastoral_valley` Stage 0 → `zone_frontier_haven` Stage 3 → `zone_ancient_ruins` Stage 5), and an in-world **Adventure Chronicle** summarizing completed beats.
- **Out-of-Combat Party Lineup & Formation Editor:** Opens at **Stage 2+** via `CampfireOverlayController` (`feature_campfire_loops`) and is mirrored in `CodexMentorOverlayController` at **Stage 3+** (`feature_mentors_codex`) — with Front-Row ordering available whenever `PartySize >= 2` (Stage 2+ Campfire), 5-Formation selection strictly gated on `HasFeature(feature_formations)` (Stage 2+), and Back-Row slots visible strictly when `PartySize >= 4 && HasFeature(feature_reserve_lanes)` (Stage 3+; enforcing the Empty Front-Row guard).

---

## 7. Edge Cases & Binding Verification Acceptance Criteria

### 7.1 Mandatory Edge-Case Matrix (16 Scenarios)

| # | Edge Case Scenario | Required Deterministic Behavior |
| :-: | :--- | :--- |
| **1** | **Solo Kael (`PartySize == 1`, Stage 0)** | Only 1 hero plate and 4 root commands (`Attack`, `Skill`, `Guard`, `Item`) + `Tactics` (`Charge`/`Flee`/`Log`) render; `Dragon`, `Strain`, `Formations`, `Scan`, Back Row, Swap, and `Vent` are completely hidden. |
| **2** | **Front-Row Collapse with `0` Living Back Reserves** | `ShouldTriggerEmergencyVault` returns `false`; battle transitions cleanly into `BattleSummary` (`CombatOutcome.Defeat`) with zero OOB/null crash or soft-lock. |
| **3** | **Partial Back-Row Emergency Vault (`PartySize == 4` or `5`)** | Vault swaps `(3<->0, 4<->1, 5<->2)` cleanly; `1` or `2` living Back heroes vault forward with `status_rattled`, vacant slots stay `-1`, and UI redraws occupied Front plates only. |
| **4** | **Reserve Vent Eligibility at `0%` Strain (Stage 3+)** | `BtnReserveVentPill` remains **hidden** (`IsReserveVentPillVisible() == false`) whenever `AvailableStrain < minVentCost` and no Vent is queued. |
| **5** | **Strain Double-Spend Reservation (Front Kith + Back Vent)** | Queuing a Front Kith Art immediately decrements `AvailableStrain = BattleStrain - ReservedStrain`; `BtnReserveVentPill` dynamically re-checks `AvailableStrain >= minVentCost` and hides/updates if insufficient. |
| **6** | **`chassis_bond` with `LivingFront < 2`** | `AspectLoomModalController` disables `chassis_bond` with a concise 1-line tooltip; partner list never shows unrecruited, KO'd, or Back-Row heroes. |
| **7** | **Stage-2 Overburn (`100%` Strain) with No Back Row** | Overburn Shockwave fires, Kael reverts with `status_drained` and `30%` Lingering Strain, `BtnCmdDragon` shows `Drained`, and `BtnReserveVentPill` stays hidden (no Back Row). |
| **8** | **Inline Swap on a Hero With Queued Strain-Reserving Order** | Swapping clears any queued order on the swapped slots, immediately refunds `ReservedStrainCost`, updates `CombatInitiativeRibbon` Chain Brackets, and preserves focus cleanly. |
| **9** | **`Esc` / `B` Step-Back Across Front Heroes** | Pressing Cancel in `CommandRoot` on Hero `2` clears Hero `1`'s queued order (refunding Strain) and focuses Hero `1`; pressing Cancel on Hero `0` stays safely on Hero `0`. |
| **10** | **Smart Auto-Execute Reserve Vent Safeguard** | When final Front hero confirms while `BackRow >= 1 && AvailableStrain >= minVentCost && QueuedReserveVent == null`, HUD surfaces the 1-line `[Space/A] Fight!  [R/L2] Add Reserve Vent` prompt instead of silently skipping Vent. |
| **11** | **Single Surviving Enemy Target Auto-Snap** | Entering `TargetSelect` with 1 living enemy snaps `TargetReticleOverlay` directly onto that foe so a single Confirm immediately locks the action. |
| **12** | **Mouse Hover vs. Gamepad/Keyboard Focus Isolation** | Moving focus with `D-Pad`/`Arrows` ignores stationary mouse cursors; mouse hover only claims focus on genuine `InputEventMouseMotion`, and `Tab` never leaks focus off-layer. |
| **13** | **Early Unrecruited Field Obstacle Interaction** | Interacting with e.g. `obs_valley_cracked_boulder` before recruiting Brenna displays a warm diegetic companion hint (never a raw `"Party does not have a hero..."` exception/error). |
| **14** | **Practice Golem Drill Modes (`pack_haven_golem`)** | The 4 drill buttons (`neutral`, `counter_tester`, `flat_barrier_100`, `disrupt_test`) + `Retreat` appear strictly inside `CombatTacticsDrawer` during Golem fights — never inflating `CommandRoot` button counts. |
| **15** | **`F1` Stage Jump & Sandbox Unlock Idempotency** | Repeatedly pressing `AdvanceToStoryStage(0..5)` or `UnlockAllCampaignProgression` never duplicates heroes, aspects, mentors, or inventory gear, and updates campfire/HUD immediately. |
| **16** | **v1-to-v2 Save JSON Round-Trip Compatibility** | Loading a v1 JSON save lacking `"progression"` defaults `GameState.Progression.StartMode` to `VerticalSliceSandbox`; saving/reloading a `StoryCampaign` mid-arc save restores exact `StartMode` (`"story_campaign"`), `CurrentStoryStage`, `CompletedStoryBeatIds`, `UnlockedFeatureFlags`, `UnlockedZoneIds`, `ActiveObjectiveBeatId`, `CurrentObjectiveText`, and `EmptySlot = -1` arrays. |

### 7.2 Binding Binary Verification Gates
1. **Pure Core Build Gate:** `dotnet build Dracokith.sln --no-incremental -warnaserror` exits `0` with `0` warnings and `0` errors.
2. **Core Unit Test Gate:** `dotnet test Dracokith.sln --no-build` passes 100% of all 38 legacy tests PLUS all variable-party (`1..6`), slot-normalization, unrecruited-hero isolation, and `StoryProgressionEngine` tests.
3. **Combat UX Headless Suite Gate:** `godot4 --headless --path godot -- --smoke-test=combat-ux` exits `0`, proving all 21 `Control.Name`s, all 13 telemetry hooks, `<= 5` primary root buttons, `<= 10` visible `BaseButton`s across the entire HUD (`<= 9` worst-case `3+3` Kael + Vent), `<= 0.28` root occlusion (`>= 72%` open), `<= 0.12` executing occlusion (`>= 88%` open), `<= 54px` top, `<= 160px` bottom, and `HasPermanentSidebars() == false`.
4. **Campaign & Sandbox Headless Suite Gate:** `godot4 --headless --path godot -- --smoke-test=campaign` and `--smoke-test=sandbox` exit `0`.
5. **Structured E2E Probe Gate:** All 7 `--e2e-probe=<scenario> --e2e-out=<json_path>` scenarios exit `0` and emit valid JSON with `passed == true`, empty `errors`, and all 21 required fields within budget.
6. **Zero Charter Drift Gate:** `git diff -- docs/design/01-decision-charter.md` remains empty (100% locked charter preservation).
