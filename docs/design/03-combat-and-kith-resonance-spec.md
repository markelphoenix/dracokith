# `dracokith` — Combat, Aspect Loom, Kith Resonance & Data Schema Specification

> **Status:** **CANONICAL SPECIFICATION** (Direct C# Implementation Blueprint for `Dracokith.Core` on `.NET 10` & `data/*.json`; Updated for Variable Party Size `1..6` & Story Progression)  
> **Governing Charter:** [`01-decision-charter.md`](./01-decision-charter.md) (100% Locked — Zero Drift)  
> **Companion Cast & Slice Spec:** [`02-working-cast-and-slice-spec.md`](./02-working-cast-and-slice-spec.md)  
> **Companion UI & Onboarding Spec:** [`04-combat-ui-and-onboarding-spec.md`](./04-combat-ui-and-onboarding-spec.md)  
> **Determinism Mandate:** Every simulation module in `Dracokith.Core` (`CombatEngine`, `AspectLoom`, `StrainEngine`, `ComboResolver`, `MentorProgression`, `StoryProgressionEngine`, `FishingEngine`, `HavenEngine`, `SaveState`) is pure C# with zero Godot runtime dependency and injected `IDeterministicRng` so `dotnet test` reproduces every formula to the exact integer.

---

## 1. Global Math Conventions, Rounding & Determinism

1. **Injected RNG Interface:**
   ```csharp
   public interface IDeterministicRng
   {
       double NextDouble();             // Uniform [0.0, 1.0)
       int NextInt(int minInclusive, int maxExclusive);
   }
   ```
   - All deterministic unit tests may inject a fixed-seed PRNG or a neutral stub (`NextDouble() => 0.5`) so variance (`0.95 + 0.10 * 0.5 == 1.00`) yields exact baseline expectations.
2. **Arithmetic Precision & Rounding:**
   - Compute intermediate products in `double`.
   - Convert to `int` only at explicitly stated boundaries using `Math.Floor`, `Math.Ceiling`, or `Math.Round(..., MidpointRounding.AwayFromZero)`.
   - Never divide by a variable without an explicit floor (`>= 1` or `>= 1.0`).
3. **Stat Floors (Protected Minimums):**
   - `MaxHP >= 30`, `MaxAP >= 15`, `PWR >= 5`, `DEF >= 5`, `INT >= 5`, `MDEF >= 5`, `AGL >= 5`, `LCK >= 5`, `EffAGL >= 1`.
4. **Difficulty Preset Multipliers (`data/world_slice.json`):**

| Preset ID | Enemy HP | Enemy ATK/INT | Player Dmg | Strain Gain | `100%` Overburn Behavior |
| :--- | :---: | :---: | :---: | :---: | :--- |
| `difficulty_story` | `0.75` | `0.75` | `1.15` | `0.80` | Recoverable Overburn (`Drained` + `30%` Lingering Strain) |
| `difficulty_normal` *(Default)* | `1.00` | `1.00` | `1.00` | `1.00` | Recoverable Overburn (`Drained` + `30%` Lingering Strain) |
| `difficulty_hard` | `1.25` | `1.20` | `0.95` | `1.10` | Recoverable Overburn (`Drained` + `30%` Lingering Strain) |
| `difficulty_ironbound` | `1.25` | `1.20` | `1.00` | `1.15` | **Ironbound Collapse** (Immediate defeat & Sanctuary reload prompt; Ironbound Grade tracked) |

---

## 2. Hero Stats, Weight, Formations, EX Turns & 3+3 Lane Rules

### 2.1 Level-Up Growth, Mentor Respec, KO Exhaustion & Equipment Weight
- **Base Stat at Level `L` (`1 <= L <= 99`):**
  ```csharp
  int baseStat = Math.Max(StatFloor, BaseLv1 + (L - 1) * BaseGrowth + AccumulatedMentorDelta);
  ```
  - All `BaseLv1` and `BaseGrowth` values are exact integers (`int`), ensuring zero floating-point drift from Level 1 to Level 99 (`BaseLv1 + 9 * BaseGrowth == SliceLv10` exactly for every hero).
- **10-Level Growth Preview & Safe Mentor Respec:**
  - Remaining projected levels `projLevels = Math.Min(10, 99 - L)`.
  - `ProjectedStat = Math.Max(StatFloor, CurrentStat + projLevels * (BaseGrowth + ActiveMentor.GrowthDelta))`.
  - Each hero tracks `MentorHistory` (`(MentorId?, int Levels)` summing to `L - 1`; Lv 10 slice heroes start at `[(null, 9)]`). Performing **Growth Recalibration (Respec)** at `plot_respec_shrine` Tier 2 (`150` Gold) replaces `MentorHistory` with `[(ChosenMentorId, L - 1)]`, recomputing `AccumulatedMentorDelta = (L - 1) * ChosenMentor.GrowthDelta` cleanly with protected stat floors!
- **Effective MaxHP, Meal/Equip Bonuses & KO Exhaustion (Inn/Haven Sanctuary Rest Trauma):**
  - Ending a battle at `0 HP` adds `+1` Exhaustion stack (`0 <= ExhaustionStacks <= 3`).
  - `EquipStatBonus(stat)` sums `Weapon + Armor + Accessory` `stat_bonuses[stat]` (`0` when absent).
  - `MealMaxHpMult` defaults to `1.00` (`1.15` under `meal_spiced_steppe_stew`); `MealAllStatsMult` defaults to `1.00` (`1.10` under `meal_gilded_broth`).
  - ```csharp
    int effectiveMaxHp = Math.Max(1, (int)Math.Floor(
        (MaxHP + EquipHpBonus) * MealMaxHpMult * MealAllStatsMult
        * (1.0 - 0.10 * ExhaustionStacks) * (HasDrained ? 0.85 : 1.00)));
    ```
  - Campfire Rest restores HP to `effectiveMaxHp` and clears `status_drained` and `DelveStrain`; Town Inn or Haven `plot_respec_shrine` Sanctuary Rest additionally resets `ExhaustionStacks = 0`.
- **Equipment Weight & Effective Agility (`EffAGL`):**
  ```csharp
  int totalWeight = Math.Max(0, Weapon.Weight + Armor.Weight + Accessory.Weight + CreedWeightDelta);
  int weightPenalty = (int)Math.Floor(totalWeight * 0.50);
  double rawAgl = (BaseAGL + EquipAglBonus - weightPenalty)
                  * DragonAglMult * MealAllStatsMult * FormationAglMult * BuffAglMult * StatusAglMult;
  int effAgl = Math.Max(1, (int)Math.Floor(rawAgl));
  ```
  - *(When in human form, `DragonAglMult = 1.00`; `CreedWeightDelta = -4` under `mentor_halda`'s `creed_sure_eye_forge`.)*
  - **Worked Check:** Brenna (`BaseAGL 18`, heavy armor `Weight 14`, `weightPenalty = 7`) -> `EffAGL = 11`. Equipping `acc_featherweight_harness` (`Weight -8`, `stat_bonuses.agl = +4` -> `totalWeight = 6`, `weightPenalty = 3`, `18 + 4 - 3`) raises `EffAGL` to `19`. Torin (`BaseAGL 44`, light gear `Weight 4`, `weightPenalty = 2`) -> `EffAGL = 42` (`52` under `buff_haste`).

### 2.2 Pure 3 Front / 3 Back Isometric Lanes (Zero Spatial Hazards or Knockback)
- **Slots:** Front Row = indices `0, 1, 2`; Back Row = indices `3, 4, 5`. Both `FrontIndices` and `BackIndices` are always length `3`; vacant slots use sentinel `PartyState.EmptySlot = -1` (§2.2.1).
- **Zero-Cost Round-Start Swaps:** Before locking orders each round, the player may swap slots freely (`0 AP`, `0` turn cost; cannot swap a `Merged` Bond-Hybrid partner while transformed, cannot move an active transformed Dragon [`IsDragon == true`] into Back-Row slots `3..5` without `Revert`ing first [Front↔Front `0..2` remains legal], and cannot leave the Front Row with `0` living targetable heroes — see §2.2.1).
- **Back-Row Concentration (`CP`) Regen (End of Round, for every living Back-Row hero):**
  - Hero base `BackRowCpRate` sits strictly in `[0.12, 0.20]`: `hero_brenna`/`hero_torin` = `0.12`, `hero_kael`/`hero_juno` = `0.15`, `hero_lyra`/`hero_nyssa` = `0.20`.
  - Meal/Mentor/Accessory bonuses add flat rate capped at `0.35` (`Math.Min(0.35, BaseCpRate + BonusCpRate)`).
  - `ApRecovered = Math.Max(1, (int)Math.Ceiling(MaxAP * EffectiveCpRate))`
  - `HpRecovered = Math.Max(1, (int)Math.Ceiling(EffectiveMaxHP * 0.05))`
  - Back-Row units are **strictly untargetable** by enemy attacks while at least 1 Front-Row unit is alive.
- **Emergency Back-Row Vault on Front-Row Collapse:**
  - Triggered immediately whenever all occupied Front-Row slots (`0..2`) have `HP == 0` (or are vacant `-1`) and at least 1 occupied Back-Row slot (`3..5`) has `HP > 0`.
  - Swaps `(3<->0, 4<->1, 5<->2)` across the length-3 arrays (leaving vacant slots as `-1` cleanly when `PartySize < 6`). Every living vaulted hero receives `status_rattled` (`1` round: `DEF * 0.75`, `AGL * 0.75`).
  - Battle ends in Defeat **only** when all recruited heroes (`Party.Heroes.Count`, `1..6`) reach `0 HP` simultaneously (including Front-Row collapse with `0` living Back-Row reserves) or when `difficulty_ironbound` Overburn triggers.

### 2.2.1 Variable Party Size (`1..6` Heroes) & Progressive Onboarding Rules
Because default `StoryCampaign` organically grows the party from `1 → 6` heroes (`beat_00_valley_arrival`..`beat_05_recruit_nyssa_bond`), every simulation rule in `Dracokith.Core` enforces eight deterministic variable-party invariants (while `VerticalSliceSandbox` runs the exact same rules at `PartySize == 6` with all flags active):

1. **Vacant Slot Sentinel Invariant (`PartyState.EmptySlot = -1`):**
   - `PartyState.FrontIndices` and `PartyState.BackIndices` (and `CombatState.FrontIndices`/`BackIndices`) are **ALWAYS length `3`**.
   - Every unoccupied slot MUST store `PartyState.EmptySlot` (`-1`), never stale out-of-range indices (`>= Party.Heroes.Count`).
   - `PartyState` exposes `HasHero(string heroId)`, `GetHeroSlotIndex(string heroId)`, `EnsureSlotArraysNormalized()` (clamps invalid or duplicate indices to `-1` and guarantees at least one valid Front occupant whenever `Heroes.Count > 0`), and `AssignHeroToFirstOpenSlot(int partyListIndex)` (fills Front `0 → 1 → 2` first, then Back `3 → 4 → 5`).
   - `CombatEngine.StartBattle` skips `-1` entries when constructing `slotByPartyIdx` and builds combatants strictly for currently recruited `game.Party.Heroes` (`1..6`).
2. **Hero↔Empty Slot Swaps, Active-Dragon & Empty Front-Row Guards (`FormationRules.CanSwapSlots` / `TrySwapSlots`):**
   - For parties of `1..5` heroes (including Front↔Empty-Front repositioning at `PartySize == 1` or placing a caster into Front Slot `2` for `formation_sanctum` / reorganizing after a partial-Back-Row Vault), swapping an occupied slot with a vacant `-1` slot IS allowed, subject to five strict guards (`FormationRules.cs:389–441`):
     1. **No Vacant-to-Vacant Swaps:** At least one of `slotA`, `slotB` must hold a hero (`heroIdx >= 0`).
     2. **Empty Front-Row Guard:** A swap MUST be rejected if it would leave `0` living, unmerged heroes in Front-Row slots `0..2` (for example, swapping the sole living Front hero into an empty Back slot is strictly forbidden).
     3. **Merged Guard:** Neither slot may hold an `IsMerged` (`chassis_bond`) partner (`heroA?.IsMerged == true || heroB?.IsMerged == true`).
     4. **Active-Dragon Back-Row Swap Guard (`FormationRules.cs:420–423`):** An active transformed Dragon (`hero.IsDragon == true`) may legally swap Front↔Front (`0..2`), but **cannot swap into Back-Row slots `3..5`** (`(heroA?.IsDragon == true && slotB >= 3) || (heroB?.IsDragon == true && slotA >= 3)`) without using `Revert` first.
     5. **Reserve-Lane Gate (Core vs. Combat HUD):** Core `FormationRules.CanSwapSlots` (`FormationRules.cs:403–406`) gates Back-Row swaps (`slotA >= 3 || slotB >= 3`) strictly on `state.IsReserveLanesAllowed` (`game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes)` — permitting Back-Row swaps in unlocked-feature states even at `PartySize == 3`, e.g., moving a KO'd ally to an open Back slot), whereas **Combat HUD** hides Back-Row UI and inline Row Swap controls whenever `PartySize < 4 || !game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes)`. Swapping clears any queued order on the swapped Front/Back slots (plus stale `chassis_bond` transforms if the targeted partner leaves Front) and refunds its `ReservedStrainCost` immediately.
3. **Partial Back-Row Emergency Vault (`0..2` Living Back Reserves):**
   - When all occupied Front-Row slots hit `0 HP`:
     - **If `0` living Back-Row heroes exist** (`PartySize <= 3` or all Back heroes are KO'd): `ShouldTriggerEmergencyVault` returns `false`; battle terminates immediately in `CombatOutcome.Defeat` (zero out-of-bounds or empty-front soft-lock).
     - **If `1` or `2` living Back-Row heroes exist** (`PartySize == 4` or `5`, or partial KOs): `ExecuteEmergencyVault` swaps `(3<->0, 4<->1, 5<->2)` across the length-3 arrays; each living vaulted hero moves cleanly into its corresponding Front slot (`0..2`) with `status_rattled` (`1` round), vacant slots remain `-1`, and `FormationRules.GetAggroProbabilities` dynamically normalizes targeting across remaining living Front heroes (`100%` if only 1 survives).
4. **Formation Gating (`PartySize == 1` & `feature_formations`):**
   - Combat HUD hides non-Standard formations whenever `PartySize == 1` OR `!game.Progression.HasFeature(CanonicalFeatureFlags.Formations)`. `CombatEngine.SwitchFormation` (`CombatEngine.cs:308–316`) enforces both `!game.Progression.HasFeature(CanonicalFeatureFlags.Formations)` and the `PartySize <= 1` non-Standard formation guard (`(state.Heroes.Count <= 1 || game.Party.Heroes.Count <= 1) && formation != FormationType.Standard`), locking Stage 0 Solo Kael (and any single-hero state) cleanly to `formation_standard`.
   - Once `PartySize >= 2` and `feature_formations` unlocks (Stage 2 in `StoryCampaign`, Frame 1 in `VerticalSliceSandbox`), all 5 free-swap formations are active (`FormationRules.ResolveRelayEffectiveAgl` null-checks Front Slot `0` cleanly when unoccupied).
5. **Reserve Vent Gating (`PartySize < 4`, `feature_reserve_lanes`, & Dynamic `minVentCost`):**
   - Queuing a Back-Row Reserve Vent requires: (a) at least 1 living, non-merged, non-Dragon, off-cooldown Back-Row hero (unlocked organically at Stage 3 when `PartySize >= 4`), (b) `game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes)` and `HasFeature(CanonicalFeatureFlags.KithResonance)`, and (c) `AvailableStrain >= ventSkill.StrainCost` (plus `!HasQueuedReserveVent`).
   - Define `minVentCost` dynamically as **`min(vent.StrainCost)` across currently living, non-merged, off-cooldown Back-Row heroes** (never hardcoded to `20` — at Stage 3 when `hero_brenna` is solo in Back Slot `3`, `minVentCost == 25` for `vent_brenna_stonewall_vent`; swapping `hero_kael` or `hero_torin` into Back Row lowers `minVentCost` to `20`).
   - Combat HUD surfaces the contextual `✦ Vent [R]` pill ONLY when `BackRow >= 1 && HasFeature(feature_reserve_lanes) && (AvailableStrain >= minVentCost || QueuedReserveVent != null)` (see [`04-combat-ui-and-onboarding-spec.md`](./04-combat-ui-and-onboarding-spec.md) §3).
6. **`chassis_bond` Ally-Resonance Hybrid Partner Gating:**
   - Selecting `chassis_bond` requires `game.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom)`, `chassis_bond` in `UnlockedAspectIds`, AND **`LivingFront >= 2`** (Kael plus `>= 1` currently recruited, living, unmerged Front-Row companion).
   - Both `AspectLoomEngine.PreviewSplice` and `AspectLoomModalController` restrict selectable partners exclusively to currently recruited living Front-Row heroes (never unrecruited, KO'd, or Back-Row companions).
7. **Dynamic Victory / EXP Scaling & Unrecruited-Hero Isolation (Zero Bench Rot):**
   - `MentorEngine.AwardPartyExp` and `MicroContinentEngine.TryInstantFieldClear` award `100%` (or `50%` Field-Clear) EXP strictly to recruited heroes in `game.Party.Heroes` (`1..6`).
   - `CombatEngine.FinalizeBattle` emits dynamic singular/plural party-count victory telemetry: `"+{baseExp} EXP (1 hero)"` when `partyCount == 1` and `"+{baseExp} EXP (all {count} heroes)"` when `partyCount >= 2` (instead of hardcoded `"all 6"`).
   - Efficiency Bonus (`<= ParRounds`, `0` active KOs, `>= 1` Combo Chain) naturally activates once `PartySize >= 2` and `feature_elemental_combos` unlocks.
   - `StoryProgressionEngine.RecruitHero` initializes each new companion at **`PartyLeaderLevel`** (matching Kael's current level, `MentorHistory = [(null, L - 1)]`, default equipment equipped, Bond Rank 1, assigned via `AssignHeroToFirstOpenSlot`) — preserving **zero bench rot** and **zero catch-up grind**.
   - Unrecruited heroes are strictly isolated in `BondEngine` (`RecordFavoriteMealBond`, `GetAvailableVignettes`, `GetAvailableCampfireBanter` requiring all `participant_hero_ids` recruited) and `MicroContinentEngine.SelectMoralChoice`.
8. **Core Progression Feature-Gate Enforcement (`GameStartMode`):**
   - `GameState.Progression.HasFeature(flag)` returns `true` unconditionally in `GameStartMode.VerticalSliceSandbox` (preserving 100% backward compatibility for all 38 existing tests and legacy v1 saves) and checks `UnlockedFeatureFlags.Contains(flag)` in `GameStartMode.StoryCampaign`.
   - Enforced in `CombatEngine` (`feature_hero_skills`, `feature_scan_codex`, `feature_elemental_combos`, `feature_dragon_loom`, `feature_formations`, `feature_kith_resonance`, `feature_reserve_lanes`) and `MicroContinentEngine.TravelToZone` (`StoryProgressionEngine.IsZoneAccessible`, with `bypassProgressionGate: true` for F1 Playtest warps).
   - UI disclosure per stage `0..5` is specified in [`04-combat-ui-and-onboarding-spec.md`](./04-combat-ui-and-onboarding-spec.md) §6.

### 2.3 The 5 Free-Swap Formations, Counter Attacks & Proportional Aggro Retargeting
Switching formations is a free round-start action (`0 AP`, `0` turn cost). Hidden in Combat HUD when `PartySize == 1` or `!Progression.HasFeature(CanonicalFeatureFlags.Formations)`; enforced in `CombatEngine.SwitchFormation` via `HasFeature(CanonicalFeatureFlags.Formations)` and the `PartySize <= 1` non-Standard formation guard (§2.2.1).

| Formation ID | Display Name | Aggro Weights `[S0, S1, S2]` | Slot Modifiers |
| :--- | :--- | :---: | :--- |
| `formation_standard` | **Standard** | `[33, 33, 33]` | All slots `1.00x` all stats |
| `formation_vanguard` | **Vanguard** | `[55, 25, 20]` | **S0:** `PWR * 1.40`, `CounterRate * 2.00`, `DEF * 0.85`; S1–S2 neutral |
| `formation_bulwark` | **Bulwark** | `[33, 33, 33]` | **All Front:** `DEF * 1.25`, `MDEF * 1.25`, `AGL * 0.80` |
| `formation_relay` | **Relay** | `[33, 33, 33]` | **S1 & S2:** `EffAGL = (S0.HP > 0 && !S0.IsMerged) ? Math.Max(OwnEffAGL, S0.EffAGL) : OwnEffAGL`; **All Front:** `DEF * 0.60`, `MDEF * 0.60` |
| `formation_sanctum` | **Sanctum** | `[45, 40, 15]` | **S2:** `INT * 1.35`, `HealPower * 1.35`; S0–S1 neutral |

- **Proportional Aggro Retargeting & `buff_taunt` Override (Anti-Slot-4 Bug Guard):**
  - Filter `LivingFront = FrontSlots.Where(s => s.HP > 0 && !s.IsMerged)`.
  - If `LivingFront.Count == 1`: sole living slot gets `100%` target probability.
  - Else let `Taunters = LivingFront.Where(s => s.Has(buff_taunt))` and `Others = LivingFront.Except(Taunters)`.
    - If `Taunters.Count == 0` OR `Others.Count == 0`: each slot `i` in `LivingFront` gets `Formation.Weight[i] / (double)LivingFront.Sum(s => Formation.Weight[s])`.
    - Else (`Taunters.Count >= 1 && Others.Count >= 1`): each taunting slot gets `0.75 / Taunters.Count`, and each non-taunting slot `j` gets `0.25 * (Formation.Weight[j] / (double)Others.Sum(s => Formation.Weight[s]))`.
  - If a queued target dies before execution, re-select deterministically across remaining `LivingFront` via the identical rule.
- **Counter Attack Rule:**
  - `EffCounterRate = Math.Clamp(hero.BaseCounterRate * formCounterMult * hybridCounterMult + (hero.Has(buff_bastion_counter) ? 1.0 : 0.0), 0.0, 1.0)` (`formCounterMult = 2.0` for `formation_vanguard` Slot `0`; `hybridCounterMult = 2.0` for `hybrid_brenna`).
  - When a living, non-incapacitated Front-Row hero survives a direct `physical` enemy attack, roll `rng.NextDouble() < EffCounterRate`. On success, the hero immediately counter-attacks that enemy for a `1.00x` physical strike (`0 AP`, `BaseAccuracy = 1.00`, guaranteed Crit if `buff_bastion_counter` is active).

### 2.4 EX Turn Formula & 1-Round Cooldown
- Evaluated in **Phase 3 (End of Round)** for each living, non-incapacitated Front-Row hero:
  ```csharp
  double avgEnemyAgl = aliveEnemies.Average(e => (double)e.EffAGL); // >= 1.0
  int maxEnemyAgl = aliveEnemies.Max(e => e.EffAGL);                // >= 1
  bool earnsSpeedEx = hero.EffAGL >= (1.75 * avgEnemyAgl)
                      && hero.EffAGL >= maxEnemyAgl
                      && hero.ExCooldownRounds == 0;
  ```
- **Stagger-Break EX Turn:** Breaking a boss's Stagger Shield / triggering `status_disrupted` grants the acting hero 1 immediate EX Turn if `hero.ExCooldownRounds == 0`.
- **Cooldown Rule:** Executing any earned EX Turn sets `hero.ExCooldownRounds = 1` (preventing consecutive-round infinite EX loops; decrements by `1` at the end of the next round).
- **Field-Strike Opening EX Ambush:** Striking a roaming pack (`PartyAvgLevel - Pack.Level < 8`) starts Round 1 with a **Non-Bankable Opening EX Turn** for all living occupied Front-Row heroes (`1..3`) before enemy actions (`ExCooldownRounds` is NOT set).
- **Instant Field-Clear:** If `PartyAvgLevel - Pack.Level >= 8`, striking the pack defeats it immediately on the field (`0` battle transition, `(int)Math.Ceiling(BaseExp * 0.50)` to all currently recruited heroes (`1..6`), `100%` drops, `+1` Haven Tick).

---

## 3. Core Combat Damage, Healing, Status & Disrupt Formulas

### 3.1 Elemental Multiplier Table (`ElemMult`)
| Affinity State | `ElemMult` | Special Effect |
| :--- | :---: | :--- |
| `weak` | `1.50` | Triggers **Weakness-Break** (+1 Insight Pip on target's Azure Rune skills; +15 Boss Disrupt buildup) |
| `neutral` | `1.00` | Standard |
| `resist` | `0.50` | Halved |
| `immune` | `0.00` | Zero damage (cannot trigger flat-barrier pierce popups) |
| `absorb` | `-0.50` | Heals target for `Math.Max(1, (int)Math.Round(Math.Abs(PreBarrierDmg), MidpointRounding.AwayFromZero))` (computed with `BarrierPctMult = 1.0`) |

*(For dual-element skills/combos, take the **most favorable** `ElemMult` to the attacker across the skill's elements: `Math.Max(multA, multB)` — rewarding multi-elemental fusions cleanly!)*

### 3.2 Exact Damage Pipeline (Strict Order of Operations)
1. **Raw Core by Attack Category:**
   - **Physical (`physical`, weapon/martial skills & Signature Finishers):**
     ```csharp
     double effAtk = Math.Max(1.0, (attacker.PWR + EquipPwrBonus) * dragonPwr * MealAllStatsMult * formPwr * buffPwr);
     double effDef = Math.Max(1.0, (target.DEF + EquipDefBonus) * dragonDef * targetMealAllStats * formDef * buffDef * rattledDef * (1.0 - skill.ArmorPiercePct));
     double rawCore = Math.Max(effAtk * 0.20, effAtk * 1.85 - effDef * 0.85) * skill.PowerMult;
     ```
   - **Magical (`magic`, elemental spells, arcane Kith Arts & Directional Fusions):**
     - *(For Directional Fusions `combo_*`, use `offense = Math.Max(effAtk, effInt)` so physical closers still deal strong fusion damage!)*
     ```csharp
     double effInt = Math.Max(1.0, (attacker.INT + EquipIntBonus) * dragonInt * MealAllStatsMult * formInt * buffInt);
     double effMdef = Math.Max(1.0, (target.MDEF + EquipMdefBonus) * dragonMdef * targetMealAllStats * formMdef * buffMdef * (1.0 - skill.ArmorPiercePct));
     double rawCore = Math.Max(effInt * 0.25, effInt * 1.90 - effMdef * 0.80) * skill.PowerMult;
     ```
   - **Blended Dragon Breath (`breath` — Locked Charter Formula):**
     ```csharp
     double breathFactor = 0.60 * dragon.EffectiveMaxHP + 0.40 * dragon.CurrentHP;
     double effBreathCoeff = skill.BreathCoeff + (skill.IsOverburnShockwave ? 0.0 : Catalyst.BreathCoeffBonus);
     double effMdef = Math.Max(1.0, (target.MDEF + EquipMdefBonus) * dragonMdef * targetMealAllStats * formMdef * buffMdef);
     double rawCore = Math.Max(breathFactor * effBreathCoeff * 0.40,
                               breathFactor * effBreathCoeff - effMdef * 0.45);
     ```
2. **Multipliers:**
   - **Combo Multiplier (`ComboMult`):**
     ```csharp
     double baseChain = Math.Min(1.50, 1.00 + 0.10 * comboStepIndex); // step 0 = 1.00, step 1 = 1.10...
     double externalComboBonus = (comboStepIndex >= 1)
         ? (CreedComboBonus + MealComboBonus + AccComboBonus + VentComboBonus) // each +0.10 if active
         : 0.0;
     double comboMult = Math.Min(2.00, baseChain + externalComboBonus);
     ```
   - **Crit Multiplier:** `CritChance = skill.CanCrit ? Math.Clamp(0.05 + (attacker.LCK + EquipLckBonus) * 0.004 + skill.BonusCrit + gearCrit + catalystCrit, 0.0, 0.85) : 0.0` (Guaranteed-crit skills/counters set `CritChance = 1.0`). `CritMult = isCrit ? 1.50 : 1.00`.
   - **Strain Offense (`StrainOffenseMult`):** Dragon actions only: `0–49 -> 1.00`, `50–79 -> 1.20`, `80–99 -> 1.35`. (Kith Arts use `1.00 + (BondRank >= 2 ? 0.05 : 0.00) + (KaelAssistBonus ? 0.10 : 0.00)`).
   - **Strain Incoming (`StrainIncomingMult`):** When target is in Dragon Form: `0–49 -> 1.00`, `50–99 -> 1.15`.
   - **Disrupted / Guard / Barrier / Difficulty / Variance:**
     - `DisruptedMult = target.Has(status_disrupted) ? 1.25 : 1.00`
     - `GuardMult = target.IsGuarding ? 0.50 : 1.00`
     - `BarrierPctMult = (elemMult < 0.0) ? 1.00 : (1.00 - target.ActiveBarrierPct)`
     - `DifficultyMult = attacker.IsPlayer ? Preset.PlayerDmgMult : Preset.EnemyAtkMult`
     - `Variance = 0.95 + 0.10 * rng.NextDouble()` (`1.00` at neutral `0.5`).
   - `PreBarrierDmg = rawCore * comboMult * critMult * elemMult * strainOffense * strainIncoming * disruptedMult * guardMult * barrierPctMult * diffMult * variance`.
3. **Final Damage, Ward Immunity, Flat Barrier & Multi-Hit Split (`hit_count >= 1`):**
   - `bool piercesFlatBarrier = skill.PiercesFlatBarrier || (attacker.IsDragon && battleStrain >= 80);`
   - Exact branch order:
     1. `if (elemMult == 0.0)`: `FinalDmg = 0` (`Immune`).
     2. `else if (elemMult < 0.0)`: heal target `Math.Max(1, (int)Math.Round(Math.Abs(PreBarrierDmg), MidpointRounding.AwayFromZero))` (`Absorb`).
     3. `else if (target.ActiveBarrierPct >= 1.0)`: `FinalDmg = 0` (`WardBlocked = true` — guarantees `buff_ward_100` deals exact `0`!).
     4. `else if (target.FlatBarrierValue > 0 && !piercesFlatBarrier && PreBarrierDmg < target.FlatBarrierValue)`: `FinalDmg = 0` (`BarrierBlocked = true`).
     5. `else`: `FinalDmg = Math.Max(1, (int)Math.Round(PreBarrierDmg, MidpointRounding.AwayFromZero))`.
   - **Multi-Hit Resolution (`skill.HitCount > 1`):** `skill.PowerMult` is the **total skill multiplier** across all hits; `FlatBarrier` is checked **once** against total `PreBarrierDmg`. If `FinalDmg > 0`, split into `HitCount` visual hits (`perHit = FinalDmg / HitCount`, adding `FinalDmg % HitCount` to the final hit so `sum(hits) == FinalDmg` identically, and incrementing `ComboHitCounter += HitCount`).
4. **Accuracy Check:**
   - `HitChance = Math.Clamp(skill.BaseAccuracy + attacker.AccBonus - (attacker.Has(debuff_blind) ? 0.25 : 0.0), 0.15, 1.00)`.
   - Roll `rng.NextDouble() < HitChance` (standard spells, Breath, Kith Arts, Reserve Vents, and Counters have `BaseAccuracy = 1.00`).
5. **Healing Formula & Dragon `65%` Healing Cap:**
   - `formHealMult = (caster.IsFrontRow && formation == formation_sanctum && caster.Slot == 2) ? 1.35 : 1.00` (Back-Row Reserve Vents & Reserve Assists always use `formHealMult = 1.00`).
   - ```csharp
     double baseHeal = (skill.HealPctMaxHp > 0.0)
         ? (target.EffectiveMaxHP * skill.HealPctMaxHp)
         : ((caster.INT + EquipIntBonus) * MealAllStatsMult * skill.HealIntScale + skill.FlatHeal);
     double rawHeal = baseHeal * formHealMult;
     int finalHeal = target.IsDragon
         ? Math.Max(1, (int)Math.Floor(rawHeal * 0.65))
         : Math.Max(1, (int)Math.Round(rawHeal, MidpointRounding.AwayFromZero));
     ```

### 3.3 Boss Status Effects & Visible Disrupt Meter (Zero Blanket Immunity)
- **Stat Debuffs (`debuff_weaken`, `debuff_sunder`, `debuff_slow`, `debuff_blind`):** Always viable on bosses (`2` turns on bosses, `3` turns on normal enemies).
- **DoTs (`dot_burn`, `dot_poison`):** Applied via buildup gauge (`0..100`; procs at `>= 100` and resets buildup to `0`). Deals `5%` MaxHP/turn on normal foes, **`3%` MaxHP/turn capped at `120` dmg** on bosses for `3` turns.
- **Hard Control -> Visible Boss `Disrupt Meter`:**
  - Skills tagged `disrupt_buildup > 0` (Stun, Sleep, Silence, Nyssa's Umbral/Alchemy skills) and `Weak` elemental hits (`+15`) add directly to `boss.DisruptMeter`.
  - Initial `boss.DisruptThreshold = 100`.
  - When `boss.DisruptMeter >= boss.DisruptThreshold`:
    1. Immediately cancels any active telegraphed Charge / Ultimate.
    2. Applies `status_disrupted` (`+25%` incoming damage for `1` round) and breaks Stagger Shield (granting acting hero 1 EX Turn if `ExCooldownRounds == 0`).
    3. Resets `boss.DisruptMeter = 0` and raises `boss.DisruptThreshold = Math.Min(150, boss.DisruptThreshold + 25)`.

### 3.4 Canonical Buff, Debuff & Status Registry
- **Stacking & Refresh Rules:** Identical status IDs never stack multiplicatively—re-applying sets `remainingTurns = Math.Max(existingTurns, newTurns)`. Opposing buffs and debuffs multiply cleanly (e.g., `buff_might 1.25 * debuff_weaken 0.80 = 1.00`). Overlapping damage barriers resolve non-additively as `ActiveBarrierPct = Math.Clamp(activeBarriers.Max(b => b.Pct), 0.0, 1.0)`.

| Canonical Status ID | Type | Exact Mechanical Modifier | Default Duration | Notes |
| :--- | :--- | :--- | :---: | :--- |
| `buff_might` | Buff | `PWR * 1.25` | `3t` (`2t` Vent/Rally; `+1t` Vess) | Broadcastable |
| `buff_aegis` | Buff | `DEF * 1.25`, `MDEF * 1.25` | `3t` (`2t` Vent/Rally) | Broadcastable |
| `buff_haste` | Buff | `AGL * 1.25` | `3t` (`2t` Torin Kith/Vent) | Broadcastable |
| `buff_focus` | Buff | `INT * 1.25` | `3t` (`+1t` Vess) | Broadcastable |
| `buff_ward_100` | Barrier | `ActiveBarrierPct = 1.00` (exact `0` dmg) | `1t` (`2t` skill CD) | Broadcasts capped to `buff_barrier_50` |
| `buff_barrier_50` | Barrier | `ActiveBarrierPct = 0.50` | `1t` | Broadcast Ward output |
| `buff_barrier_35` | Barrier | `ActiveBarrierPct = 0.35` | `1t` | Brenna Vent / `skill_codex_aegis_pulse` |
| `buff_taunt` | Buff | `75%` aggro weight override (§2.3) | `2t` | Safe on sole survivor / all-taunt |
| `buff_bastion_counter` | Stance | `CounterRate = 1.00`, Counters auto-Crit | `2t` | From `skill_codex_bastion_counter` |
| `status_tethered` | Status | Suppresses Dragon Feral Check (`80–99%`) | `1` round | **Not consumed on check**; expires end of round |
| `status_rattled` | Penalty | `DEF * 0.75`, `AGL * 0.75` | `1` round | Emergency Back-Row Vault |
| `status_drained` | Penalty | Blocks `Transform` this battle; `EffectiveMaxHP * 0.85` | Battle / until Rest | Cleared at Campfire / Inn |
| `status_disrupted` | Status | Incoming damage `* 1.25`; cancels Charge | `1` round | Boss Disrupt Meter trigger |
| `debuff_weaken` | Debuff | `PWR * 0.80`, `INT * 0.80` | `3t` (`2t` boss) | Cleansable |
| `debuff_sunder` | Debuff | `DEF * 0.80`, `MDEF * 0.80` | `3t` (`2t` boss) | Cleansable |
| `debuff_slow` | Debuff | `AGL * 0.75` | `3t` (`2t` boss) | Cleansable |
| `debuff_blind` | Debuff | Accuracy `-0.25` | `3t` (`2t` boss) | Cleansable |
| `dot_burn` | DoT | `5%` MaxHP (`3%` cap `120` boss) Fire/turn | `3t` (at `100` buildup) | Ticks in Phase 3 |
| `dot_poison` | DoT | `5%` MaxHP (`3%` cap `120` boss) Water/turn | `3t` (at `100` buildup) | Ticks in Phase 3 |

---

## 4. Round Lifecycle, Initiative Ribbon, Directional Combos & Buff Broadcasting

### 4.1 Exact 4-Phase Round Execution & Deterministic Linking Rule
To guarantee Back-Row Reserve Vents always affect initiative (`vent_torin_slipstream_vent`) and stabilize Kael *before* fast Dragon turns (`hybrid_torin`), every combat round resolves in **4 strict deterministic phases**:
- **Phase 0 (Round Start & Command Input):** Free Front/Back swaps, free Formation switch (when unlocked and `PartySize >= 2`), and player order selection (`1..3` living occupied Front-Row orders + optional `1` Back-Row Reserve Vent order only when `PartySize >= 4` and `feature_reserve_lanes` is unlocked; Strain-Reservation validated here).
- **Phase 1 (Dedicated Pre-Action Reserve Vent Step):** If a Back-Row Reserve Vent was queued, it executes **first—strictly before Phase 2 Initiative Ribbon sorting and before any Dragon turn start**. This guarantees `vent_torin_slipstream_vent` (`buff_haste` + `+10` round Priority bonus) reshapes Phase 2 turn order, and `vent_lyra_serene_draft` / `vent_nyssa_root_grounding` / `vent_juno_heat_sink` always vent Strain or apply `status_tethered` before Kael's Dragon turn start!
- **Phase 2 (Main Initiative Ribbon Execution):**
  - Sort all queued Front-Row hero actions + living enemy actions descending by `InitiativeScore = actor.EffAGL + skill.PriorityOffset + roundPriorityBonus` (`fast: +15`, `standard: 0`, `heavy: -15`).
  - Deterministic tie-break: `IsPlayer > LowerSlotIndex (0 < 1 < 2) > LowerEnemyIndex`.
  - **Dragon Turn-Start Lifecycle Hook:** Runs immediately at the start of **Kael's individual Phase 2 turn** (strictly after Phase 1): (1) AP upkeep / Starved Upkeep / `0 AP` auto-Revert -> (2) Turn Strain gain -> (3) Immediate Overburn check (`>= 100`) -> (4) Feral Check (`80–99` unless `catalyst_anchor` or `status_tethered`).
  - **100% Deterministic Link Rule:** Consecutive Front-Row ally actions `A` and `B` link **if and only if**: (1) zero living, non-incapacitated enemy actions sit between `A` and `B` on the Phase 2 Initiative Ribbon; (2) both `A` and `B` remain executable; and (3) `(A, B)` satisfies a combo rule below. The UI previews glowing **Chain Brackets** and exact output fusion name before round confirmation.
- **Phase 3 (End of Round):** Speed EX Turn evaluation & execution -> DoT ticks (`dot_burn`, `dot_poison`) -> Back-Row `CP` AP/HP regen -> End-of-round Passive Assists (`assist_nyssa_spore_mend`) -> decrement status durations & `ExCooldownRounds`.

### 4.2 Directional 4-Element Wheel, Replacement Semantics & Precedence
- **Replacement Semantics:** Step 1 executes its base skill normally (`comboStepIndex = 0`). When a closing step (`Step 2` or `Step 3`) triggers a **Directional Fusion**, **Signature Martial Finisher**, or **Tier-4 Catastrophe**, the fused output **replaces** the closing actor's base attack damage/effect (the closing actor still pays their base AP/Strain cost), using the driving stat defined in §3.2 (`combo_*` = `magic` w/ `Max(EffATK, EffINT)`; `finisher_*` = `physical` w/ `EffATK`; `catastrophe_*` = `breath` w/ Dragon `breathFactor`). Multi-Hit Physical Chains with no elemental/buff rule execute each actor's base skill normally with `ComboMult`.
- **Deterministic Resolution Precedence (Highest Wins):**
  `1. Tier-4 Dragon Catastrophe > 2. Signature Martial Finisher > 3. Directional Elemental Fusion > 4. Radiant/Umbral Resonance Amp > 5. Buff Broadcast > 6. Multi-Hit Physical Chain`.

| Step 1 Element | Step 2 Element | Tier-2 Output (`step2.ComboTier == 1`) | Tier-3 Output (`step2.ComboTier >= 2` or 3-Step Chain) | Dual Elements & Bonus |
| :---: | :---: | :--- | :--- | :--- |
| `fire` | `wind` | `combo_fire_wind` (*Thermal Gale*, `1.65x` AoE) | `combo_fire_wind_t3` (*Cinder Cyclone*, `2.15x` AoE) | `fire` + `wind` (Ignites Swarmqueen spores!) |
| `wind` | `water` | `combo_wind_water` (*Storm Surge*, `1.65x` AoE) | `combo_wind_water_t3` (*Tempest Deluge*, `2.15x` AoE) | `wind` + `water` (`debuff_blind` + Shock) |
| `water` | `earth` | `combo_water_earth` (*Rime Mire*, `1.65x` AoE) | `combo_water_earth_t3` (*Glacial Landslide*, `2.15x` AoE) | `water` + `earth` (`debuff_slow`) |
| `earth` | `fire` | `combo_earth_fire` (*Magma Eruption*, `1.65x` AoE) | `combo_earth_fire_t3` (*Caldera Cataclysm*, `2.15x` AoE) | `earth` + `fire` (`0.25` Armor Pierce + `+40` Burn) |

- **Radiant & Umbral Amplifiers:** Chaining a `radiant` skill onto any elemental step multiplies fusion `PowerMult` by `1.25`, appends `radiant`, and cleanses 1 debuff on the caster (`amp_radiant`). Chaining an `umbral` skill multiplies fusion `PowerMult` by `1.25`, appends `umbral`, and adds `+35` Boss Disrupt buildup (`amp_umbral`).
- **Companion Signature Martial Finishers (All 4 Clockwise Nodes Covered!):**
  - `fire` -> `skill_torin_gale_fang` (`wind`) => `finisher_phoenix_volley` (*Phoenix Volley*, `2.25x` `fire+wind` 4-hit AoE).
  - `earth` -> `skill_juno_flare_buckshot` (`fire`) => `finisher_magma_salvo` (*Magma Salvo*, `2.25x` `earth+fire` 4-hit AoE + `+45` Burn).
  - `water` -> `skill_brenna_cragbreaker` (`earth`) => `finisher_mudslide_crush` (*Mudslide Crush*, `2.30x` `water+earth` AoE + `debuff_sunder`).
  - `wind` -> `skill_kael_azure_crescent` (`physical`) => `finisher_zephyr_edge` (*Zephyr Edge*, `2.20x` `wind+physical`, `+30%` Crit).
- **Tier-4 Dragon Catastrophes (All 4 Wheel Nodes Reachable!):**
  - **Primary 3-Step Rule:** Triggered when a 2-step clockwise Elemental Combo (`E1 -> E2`) is closed on Step 3 by Kael in Dragon Form using any Dragon Breath/Art whose effective Dragon element equals the next clockwise element `E3`:
    - `fire -> wind -> water` (Tide Dragon) => `catastrophe_skybreak` (*Skybreak Tsunami*, `0.78` Breath-blended AoE, `pierces_flat_barrier = true`)
    - `wind -> water -> earth` (Stone Dragon) => `catastrophe_tectonic` (*Tectonic Monsoon*, `0.78` Breath-blended AoE, `pierces_flat_barrier = true`)
    - `water -> earth -> fire` (Ember Dragon) => `catastrophe_volcanic` (*Volcanic Rift*, `0.78` Breath-blended AoE, `pierces_flat_barrier = true`)
    - `earth -> fire -> wind` (Gale Dragon) => `catastrophe_supernova` (*Supernova Tempest*, `0.78` Breath-blended AoE, `pierces_flat_barrier = true`)
  - **`catalyst_ascend` 2-Step Escalation Rule:** When `catalyst_ascend` is slotted (`enables_two_step_catastrophe = true`, ideal for 2-actor `chassis_bond` Hybrid formations!), a 2-step clockwise chain `Ally(E2) -> Ascended Dragon(E3)` escalates directly into the Tier-4 Catastrophe for `E3`!
- **Buff Broadcasting (Locked Cap):**
  - Chaining a single-target buff (`buff_might`, `buff_aegis`, `buff_haste`, `buff_focus`) into a party heal/rally (`skill_lyra_windchime_rally`, `skill_codex_hearth_chorus`) applies that buff to **all living occupied Front-Row allies (`1..3`)** for `3` turns.
  - Chaining `buff_ward_100` (100% single-target invulnerability, `2-turn` personal cooldown) into a party heal/rally **explicitly caps the broadcast to `buff_barrier_50`** (`50%` Damage Barrier, `1` turn) across the Front Row.

---

## 5. 3-Slot Aspect Loom & Per-Delve Recoverable Strain Engine

### 5.1 Bounded AP Upkeep, Transform Entry & Strain Accumulation Rules
- **Slot Constraints & Stat Scaling:** Slot 1 (`Chassis`) is required; Slot 2 (`Affinity`, max 1) and Slot 3 (`Catalyst`, max 1) are optional. When no Catalyst is slotted (or when Kael is in human form), `Catalyst.EntryStrainMult = 1.0`, `Catalyst.TurnStrainMult = 1.0`, `Catalyst.SkillStrainMult = 1.0`, `Catalyst.TurnStrainDelta = 0`, `Catalyst.BreathCoeffBonus = 0.0`.
- **Transform Entry Stat & HP Scaling:**
  - All Chassis forms—including `chassis_bond`—scale **Kael's effective human stats** by the resolved multipliers (`M_HP, M_PWR, M_DEF, M_INT, M_MDEF, M_AGL`, computed in order: `Chassis/Hybrid (+0.05 if partner BondRank >= 2) -> +Affinity -> ApplyCatalyst -> Clamp(>=0.70)`):
    ```csharp
    int dragonMaxHp = Math.Max(1, (int)Math.Round(kael.EffectiveMaxHP * M_HP, MidpointRounding.AwayFromZero));
    int dragonCurrHp = Math.Clamp((int)Math.Round(kael.CurrentHP * M_HP, MidpointRounding.AwayFromZero), 1, dragonMaxHp);
    ```
- **AP Costs (Strict Charter Bounds):**
  - `1-Slot Splice` (Chassis only): Entry = `(int)Math.Ceiling(MaxAP * 0.12)`, Turn Upkeep = `(int)Math.Ceiling(MaxAP * 0.05)`.
  - `2-Slot Splice` (Chassis + Affinity OR Catalyst): Entry = `(int)Math.Ceiling(MaxAP * 0.18)`, Turn Upkeep = `(int)Math.Ceiling(MaxAP * 0.08)`.
  - `3-Slot Splice` (Chassis + Affinity + Catalyst): Entry = `(int)Math.Ceiling(MaxAP * 0.25)`, Turn Upkeep = `(int)Math.Ceiling(MaxAP * 0.10)`.
  - **Low-AP Safety Rule:** At Kael's Phase 2 Dragon turn start, if `CurrAP >= Upkeep`, subtract `Upkeep`. If `0 < CurrAP < Upkeep`, set `CurrAP = 0` and add `+10` `StarvedUpkeep` Strain. If `CurrAP == 0` at turn start, execute free voluntary `Revert`.
- **Strain Accumulation (`int BattleStrain`, clamped `[0, 100]`):**
  - Initialized at battle start from `GameState.DelveStrain` (persists across sequential dungeon fights until Campfire Grounding Ritual / Inn Rest!).
  - Transform Entry: `+(int)Math.Round(10 * Catalyst.EntryStrainMult * MealStrainMult * DiffStrainMult, MidpointRounding.AwayFromZero)` (`+5` base with `catalyst_anchor`).
  - Subsequent Dragon Turn Start (Phase 2, after Phase 1 Reserve Vent): `+(int)Math.Round((8 + Catalyst.TurnStrainDelta) * Catalyst.TurnStrainMult * MealStrainMult * DiffStrainMult, MidpointRounding.AwayFromZero)` (`+4` Anchor, `+8` default, `+12` Ascend/Invert).
  - Overclock Dragon Arts: `+(int)Math.Round(Skill.StrainGain * Catalyst.SkillStrainMult * MealStrainMult * DiffStrainMult, MidpointRounding.AwayFromZero)` (`+8` to `+18` base).
  - **Four Explicit Strain & KO Edge-Case Rules:**
    1. **Human Cap (`skill_kael_resonance_spark`):** In human form, `BattleStrain = Math.Min(95, BattleStrain + gain)`—human skills **never** trigger `100%` Overburn.
    2. **Immediate Dragon Overburn:** Whenever Kael is in Dragon Form and `BattleStrain` reaches `100` (whether on Transform Entry, Dragon Turn Start, Starved Upkeep, or firing a Dragon Art), **Overburn Backlash triggers immediately** before any subsequent action executes.
    3. **Dragon KO (While `BattleStrain < 100`):** If enemy damage reduces Dragon Kael to `0 HP` while `BattleStrain < 100`, Kael immediately reverts to human form at `0 HP`, any `Merged` `chassis_bond` partner safely un-merges at their saved HP% (min `1 HP`), and `BattleStrain` is preserved as-is (no Overburn Shockwave since Strain did not hit `100`).
    4. **Round Strain-Reservation (Anti-Double-Spend):** During Phase 0 input, queuing any Kith Art or Reserve Vent reserves `Skill.StrainCost` against `AvailableStrain = BattleStrain - ReservedStrain` (`AvailableStrain >= Skill.StrainCost`). At execution time, if `BattleStrain >= Skill.StrainCost`, subtract `Skill.StrainCost`; if an unexpected Feral/interrupt reduced `BattleStrain` below cost beforehand, Front-Row Kith Arts fall back cleanly to a basic Attack and Back-Row Vents cancel gracefully so `BattleStrain` never goes negative.
- **The 4 Strain Bands (Exact Charter Thresholds):**

| Strain Range | Band Name | Mechanical Effects |
| :---: | :--- | :--- |
| **`0–49`** | **Harmonic** | Full control; ally healing works at `65%` efficacy; `1.00x` Dragon offense / `1.00x` incoming. |
| **`50–79`** | **Resonant Overdrive** | `+20%` Dragon Breath & Skill potency (`1.20x`); `+15%` incoming damage (`1.15x`); `65%` ally healing. |
| **`80–99`** | **Feral Brink** | `+35%` potency (`1.35x`); `+15%` incoming (`1.15x`); **automatically pierces Flat Boss Barriers**; triggers **Feral Check** at Dragon turn start unless `catalyst_anchor` is slotted OR Kael has `status_tethered`. |
| **`100`** | **Overburn Backlash** | Fires automatic **Overburn Shockwave**: fixed `BreathCoeff = 0.55` (unmodified by Ascend/Overdrive/Feral), `neutral`, `pierces_flat_barrier = true`, hits all living enemies (`Max(breathFactor * 0.22, breathFactor * 0.55 - effMdef * 0.45) * DiffMult * Variance`). In Story/Normal/Hard: forced `Revert`, applies `status_drained` (no re-transform this battle, `-15%` EffectiveMaxHP until rest), sets `BattleStrain = 30` & `DelveStrain = 30`. In `difficulty_ironbound`: triggers **Ironbound Collapse** defeat. |

- **Feral Check Formula (`80 <= BattleStrain <= 99`):**
  - Bypassed (`false`) if `catalyst_anchor` slotted OR `kael.Has(status_tethered)`.
  - Otherwise: `FeralProb = 0.35 + (BattleStrain - 80) * 0.02` (`0.35` at 80 up to `0.73` at 99). If `rng.NextDouble() < FeralProb`, Kael automatically fires his highest-power Dragon attack at a random living enemy (never allies!).
- **Voluntary `Revert` (`0 AP`, Free Defensive Stance), Bond Un-Merge & Delve Carryover:**
  - Kael returns to human form preserving HP%: `KaelCurrHP = Math.Clamp((int)Math.Round(KaelEffectiveMaxHP * ((double)DragonCurrHP / Math.Max(1, DragonMaxHP)), MidpointRounding.AwayFromZero), 1, KaelEffectiveMaxHP)` and gains `+25% DEF/MDEF` for the current round.
  - If `chassis_bond` was active, on Revert, Overburn, or Hybrid KO, the `Merged` partner safely un-merges back into their Front-Row slot at `Math.Clamp((int)Math.Round(PartnerEffectiveMaxHP * PartnerSavedHpPct, MidpointRounding.AwayFromZero), 1, PartnerEffectiveMaxHP)` (preventing surprise double-KO traps).
  - On battle end, `GameState.DelveStrain = Math.Min(95, BattleStrain)` (auto-reverting Kael out of combat). In subsequent encounters, allies can siphon `BattleStrain` via Front-Row Kith Arts and Back-Row Reserve Vents **even while Kael remains in human form**!

### 5.2 Complete 3-Slot Aspect Loom Matrix (Slice: 3 Chassis × 4 Affinities × 3 Catalysts + 5 Ally Hybrids)

#### Slot 1 — Chassis (Required)
| Chassis ID | HP | PWR | DEF | INT | MDEF | AGL | Base Dragon Arts |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :--- |
| `chassis_whelp` | `1.35` | `1.25` | `1.20` | `1.25` | `1.20` | `1.05` | `skill_drg_breath` (`0.38` Breath AoE, `+10` Strain), `skill_drg_scale_fang` (`1.35x` Phys + 20% drain, `+8` Strain) |
| `chassis_vanguard` | `1.25` | `1.45` | `1.15` | `1.10` | `1.05` | `1.25` | `skill_drg_rending_dive` (`1.60x` Phys `+25%` Crit, `+12` Strain), `skill_drg_overclock_cleave` (`2.10x` Phys, `0.35` Armor Pierce, `+18` Strain) |
| `chassis_bond` | *(See Hybrid)* | *(See Hybrid)* | *(See Hybrid)* | *(See Hybrid)* | *(See Hybrid)* | *(See Hybrid)* | Requires **`LivingFront >= 2`** (Kael + `>= 1` currently recruited living unmerged Front-Row companion; unrecruited, KO'd, and Back-Row heroes excluded — §2.2.1). Scales Kael's effective human stats × chosen `hybrid_*` multipliers. If no Affinity is slotted, `skill_drg_breath` inherits partner's primary fixed element; if an Affinity IS slotted, `skill_drg_breath` uses the Affinity element while the Hybrid Art retains its signature element. |

#### 5 Ally-Resonance Hybrids (`chassis_bond` + Partner; `+0.05` all stats if Partner `BondRank >= 2`)
| Hybrid ID | Partner | HP | PWR | DEF | INT | MDEF | AGL | Signature Hybrid Art & Passive |
| :--- | :--- | :---: | :---: | :---: | :---: | :---: | :---: | :--- |
| `hybrid_lyra` | `hero_lyra` | `1.40` | `1.20` | `1.15` | `1.55` | `1.45` | `1.25` | `skill_hyb_aureole_gale` (`0.46` Wind+Radiant Breath AoE + `20%` Front heal, `+15` Strain) |
| `hybrid_torin` | `hero_torin` | `1.30` | `1.45` | `1.05` | `1.15` | `1.05` | `1.50` | `skill_hyb_tempest_twinfang` (`2.00x` 4-hit Wind, guaranteed crit on Disrupted/Weak foe, `+16` Strain) |
| `hybrid_brenna` | `hero_brenna` | `1.65` | `1.50` | `1.55` | `1.00` | `1.25` | `0.85` | `skill_hyb_aegis_quake` (`2.05x` Earth slam, `pierces_flat_barrier`, applies Front `buff_aegis`, `+18` Strain); `2x` Counter Rate |
| `hybrid_juno` | `hero_juno` | `1.35` | `1.40` | `1.15` | `1.40` | `1.15` | `1.15` | `skill_hyb_salvo_ignition` (`1.95x` Fire 4-hit AoE, `+60` Burn buildup, primes Fire combos, `+16` Strain) |
| `hybrid_nyssa` | `hero_nyssa` | `1.45` | `1.15` | `1.25` | `1.50` | `1.50` | `1.00` | `skill_hyb_mire_bloom` (`0.44` Water+Umbral Breath AoE, `+45` Disrupt buildup + `debuff_weaken`, `+15` Strain) |

#### Slot 2 — Affinity (Optional; unlocks Elemental Breath & Wheel Alignment)
| Affinity ID | Element | Additive Stat Bonus | Resist (`0.5x`) | Weak (`1.5x`) | Unlocked Overclock Breath (`+16` Strain) |
| :--- | :---: | :---: | :---: | :---: | :--- |
| `affinity_ember` | `fire` | `+0.10 PWR` | `fire` | `water` | `skill_drg_ember_flare` (`0.52` Fire Breath AoE, `+35` Burn) |
| `affinity_gale` | `wind` | `+0.10 AGL` | `wind` | `earth` | `skill_drg_gale_cyclone` (`0.50` Wind Breath AoE, `+10` Priority) |
| `affinity_tide` | `water` | `+0.10 INT` | `water` | `fire` | `skill_drg_tide_surge` (`0.50` Water Breath AoE, `+25` Disrupt) |
| `affinity_stone` | `earth` | `+0.10 DEF` | `earth` | `wind` | `skill_drg_stone_bastion` (`0.52` Earth Breath AoE, `0.25` Armor Pierce) |

#### Slot 3 — Catalyst (Optional; Deterministic Transformation Modifiers)
| Catalyst ID | Stat & Element Mutation | Strain & Special Rule |
| :--- | :--- | :--- |
| `catalyst_invert` | Swaps `M_PWR <-> M_DEF` and `M_INT <-> M_MDEF`; flips Affinity element (`fire <-> water`, `wind <-> earth`) + swaps Resist/Weak accordingly (`physical` unchanged) | `+15%` Crit Chance; `turn_strain_delta = +4` (`+12`/turn base). Transforms defensive builds into inverted glass-cannons & flips boss matchups! |
| `catalyst_ascend` | Adds `+0.15` to ALL 6 stat multipliers (`HP, PWR, DEF, INT, MDEF, AGL`) | `turn_strain_delta = +4` (`+12`/turn base); `enables_two_step_catastrophe = true` & `breath_coeff_bonus = 0.08`. |
| `catalyst_anchor` | `+0.15 M_MDEF`, `-0.10 M_PWR`, `-0.10 M_INT` (each clamped `>= 0.70`) | Halves Entry (`+5`) & Turn (`+4`) Strain, `0.75x` skill Strain, and **auto-passes all Feral Checks in `80%–99%` Feral Brink!** |

#### Complete 3×4×3 = 36 Three-Slot Splice Combinatorial Verification
Every `(Chassis, Affinity, Catalyst)` tuple (`3 × 4 × 3 = 36` full recipes, plus `3` 1-slot + `12` Chassis+Affinity + `9` Chassis+Catalyst = **`60` total valid recipes** in slice, expanding to **`156`** counting all 5 Ally Hybrids separately!) resolves purely via the deterministic 4-step pipeline: `Chassis/Hybrid (+0.05 if Bond>=2) -> +Affinity -> ApplyCatalyst -> Clamp(>=0.70)`. Zero lookup-table gaps, zero impossible recipes, 100% logged automatically into the **Living Aspect Codex**.

---

## 6. Complete 6-Hero Combat Kits & Any-Row Kith Resonance

### 6.1 Exact Integer Level-1 Stats, Per-Level Growth, Counter Rates & Lv10 Slice Baselines (`data/heroes.json`)
*(Exact invariant for every stat: `Lv1 + 9 * Growth == Lv10`)*

| Hero ID | Lv1 `HP / AP / PWR / DEF / INT / MDEF / AGL / LCK` | Int Growth/Lv | Lv10 `HP / AP / PWR / DEF / INT / MDEF / AGL / LCK` | Weight (`EffAGL`) | Base `CP` / Counter |
| :--- | :---: | :---: | :---: | :---: | :---: |
| `hero_kael` | `110 / 30 / 11 / 12 / 10 / 8 / 12 / 15` | `20 / 5 / 3 / 2 / 2 / 2 / 2 / 1` | `290 / 75 / 38 / 30 / 28 / 26 / 30 / 24` | `8` (`26`) | `0.15` / `0.12` |
| `hero_lyra` | `96 / 42 / 13 / 15 / 17 / 15 / 16 / 10` | `16 / 8 / 1 / 1 / 3 / 3 / 2 / 2` | `240 / 114 / 22 / 24 / 44 / 42 / 34 / 28` | `4` (`32`) | `0.20` / `0.05` |
| `hero_torin` | `102 / 28 / 18 / 15 / 11 / 13 / 17 / 18` | `18 / 4 / 2 / 1 / 1 / 1 / 3 / 2` | `264 / 64 / 36 / 24 / 20 / 22 / 44 / 36` | `4` (`42`) | `0.12` / `0.12` |
| `hero_brenna` | `144 / 24 / 19 / 21 / 9 / 10 / 9 / 11` | `26 / 4 / 3 / 3 / 1 / 2 / 1 / 1` | `378 / 60 / 46 / 48 / 18 / 28 / 18 / 20` | `14` (`11`) | `0.12` / `0.25` |
| `hero_juno` | `105 / 34 / 13 / 17 / 16 / 17 / 10 / 12` | `18 / 6 / 3 / 1 / 2 / 1 / 2 / 2` | `267 / 88 / 40 / 26 / 34 / 26 / 28 / 30` | `8` (`24`) | `0.15` / `0.08` |
| `hero_nyssa` | `100 / 40 / 11 / 17 / 19 / 17 / 8 / 10` | `17 / 7 / 1 / 1 / 3 / 3 / 2 / 2` | `253 / 103 / 20 / 26 / 46 / 44 / 26 / 28` | `6` (`23`) | `0.20` / `0.05` |

### 6.2 Per-Hero Base Skills, Front-Row Kith Arts, Back-Row Reserve Vents & Passive Reserve Assists
- **Round Action Economy:** `1..3` Front-Row Orders (Phase 2, matching living occupied Front slots) + **`1` Optional Back-Row Reserve Vent Order/Round** (gated by `PartySize >= 4` and `feature_reserve_lanes`; executes in **Phase 1** before Initiative sorting & Dragon turn start, consumes `BattleStrain`, `0 AP`, subject to §5.1 Strain-Reservation) + automatic **Passive Reserve Assists** (at most once per round per living Back-Row hero when its trigger fires).
- **Fixed Character Elements:** Every companion's Kith Art and Reserve Vent ALWAYS retains their fixed element regardless of Kael's active Dragon Affinity!

| Hero (Fixed Elem) | Base Active Skills (`AP` Cost) | Front-Row Kith Art (`0 AP`, Consumes Strain) | Back-Row Reserve Vent (`0 AP`, Phase 1 Order) | Automatic Passive Reserve Assist |
| :--- | :--- | :--- | :--- | :--- |
| **`hero_kael`** *(Physical / All Loom)* | `skill_kael_azure_crescent` (`6 AP`, `1.35x` Phys, Finisher); `skill_kael_ember_cut` (`4 AP`, `1.10x` Fire Tier-1 primer); `skill_kael_focus_stance` (`5 AP`, self `buff_might` + `buff_focus`); `skill_kael_resonance_spark` (`5 AP`, `1.30x` Phys + **`+15` Strain**, capped at `95` in human form!) | *(Generates Strain via `Kindle` Aspect Loom and `skill_kael_resonance_spark`)* | `vent_kael_steady_hearth` (`20` Strain, reduces Strain, grants Front Row `+10%` Kith/Combo dmg & `10%` AP restore when Kael rests in Back Row) | **`assist_kael_ember_guard`:** When a Front-Row ally fires a Kith Art, boosts that Kith Art by `+10%` damage and gives Kael `+5%` bonus AP regen. |
| **`hero_lyra`** *(Wind / Radiant)* | `skill_lyra_gale_needle` (`3 AP`, `1.05x` Wind Tier-1 primer); `skill_lyra_sunburst` (`8 AP`, `1.35x` Radiant amp); `skill_lyra_windchime_rally` (`9 AP`, Party Heal `22%` MaxHP — **Buff Broadcaster!**); `skill_lyra_aegis_ward` (`10 AP`, `buff_ward_100` 1t, 2t CD — broadcasts as `50%` Barrier!) | **`kith_lyra_radiant_squall`** (`20` Strain, `Wind+Radiant` AoE magic `1.65x`, links after Fire or amps any elemental step!) | **`vent_lyra_serene_draft`** (`25` Strain, heals Front Row `30%` MaxHP, cleanses `1` debuff each, applies `status_tethered` to Kael!) | **`assist_lyra_aerie_cheer`:** When any Front-Row hero drops `< 25%` HP, restores `15%` MaxHP + cleanses 1 ailment. |
| **`hero_torin`** *(Wind)* | `skill_torin_gale_fang` (`4 AP`, `1.20x` Wind 2-hit, Finisher); `skill_torin_quickstep` (`5 AP`, single `buff_haste` — Broadcastable!); `skill_torin_hamstring` (`6 AP`, `1.15x` Phys + `debuff_slow`) | **`kith_torin_gale_rend`** (`15` Strain, `Wind` 3-hit Phys `1.75x`, grants self `buff_haste` 2t for EX Turns!) | **`vent_torin_slipstream_vent`** (`20` Strain, grants Front Row `buff_haste` 2t and `+10` Phase-2 Priority this round!) | **`assist_torin_shadow_snap`:** When an enemy suffers Weakness-Break or `status_disrupted`, fires a free `0.85x` Wind strike. |
| **`hero_brenna`** *(Earth)* | `skill_brenna_cragbreaker` (`6 AP`, `1.45x` Earth heavy smash, Finisher); `skill_brenna_stone_guard` (`5 AP`, single `buff_aegis` — Broadcastable!); `skill_brenna_taunt_slam` (`6 AP`, `1.20x` Earth + `buff_taunt` 2t) | **`kith_brenna_tectonic_rend`** (`30` Strain, `Earth` `2.10x` Phys, **`pierces_flat_barrier = true`**, applies `debuff_sunder`!) | **`vent_brenna_stonewall_vent`** (`25` Strain, grants Front Row `buff_barrier_35` 1t + `buff_aegis` 2t!) | **`assist_brenna_iron_intercept`:** When a Front-Row ally would take lethal damage, intercepts hit with `50%` reduction onto Brenna (1-rd CD). |
| **`hero_juno`** *(Fire)* | `skill_juno_spark_shot` (`2 AP`, `1.00x` Fire Tier-1 cheap primer); `skill_juno_flare_buckshot` (`7 AP`, `1.40x` Fire AoE 3-hit, Finisher); `skill_juno_overclock_oil` (`5 AP`, single `buff_might` — Broadcastable!) | **`kith_juno_slag_barrage`** (`25` Strain, `Fire` 4-hit AoE `1.85x`, `+50` Burn buildup, primes Fire->Wind!) | **`vent_juno_heat_sink`** (`35` Strain — maximum Strain dump! Deals `1.10x` Fire AoE splash & grants Front Row `buff_might` 2t!) | **`assist_juno_covering_salvo`:** Whenever Front Row executes a `>= 2`-step Elemental Combo, fires a free `0.90x` Fire volley extending combo hits! |
| **`hero_nyssa`** *(Water / Umbral)* | `skill_nyssa_brook_lash` (`3 AP`, `1.05x` Water Tier-1 primer); `skill_nyssa_nightshade_spore` (`7 AP`, `1.25x` Umbral + `+50` Poison + `+40` Disrupt); `skill_nyssa_wither_dew` (`6 AP`, `debuff_weaken` + `debuff_blind` + `+30` Disrupt) | **`kith_nyssa_abyssal_bloom`** (`25` Strain, `Water+Umbral` AoE `1.70x`, `+60` Disrupt buildup + `+50` Poison + `debuff_weaken`!) | **`vent_nyssa_root_grounding`** (`30` Strain, restores `15%` MaxAP & `18%` MaxHP to Front Row, applies `status_tethered` to Kael!) | **`assist_nyssa_spore_mend`:** At Phase 3 end of round, if any Front-Row ally has a debuff/DoT, reduces its duration by `1` turn and heals lowest-HP Front ally `8%` MaxHP. |

---

## 7. Guard-OR-Weakness-Break Codex & 3 Task-Based Mentors

### 7.1 Deterministic Skill Learning & Open Party Skill Codex (Zero Singleton Caps)
- **Free `Scan` (`0 AP`, Free Action):** Reveals exact HP, honest Phase Pips, Elemental table, Flat Barrier value, Disrupt Meter, and **Azure Rune** learnable skills (`CurrPips / RequiredPips`).
- **Dual Zero-RNG Acquisition Paths:**
  1. **Guard-Observe:** When an enemy uses a skill with `azure_rune: true`, every living Front-Row hero currently `Guarding` adds `+1` Insight Pip (`+2` with `mentor_osric`'s *Field Scholar* Creed OR active `meal_sweet_orchard_tart`, stacking up to `+3`) to the party-wide tracker.
  2. **Weakness-Break:** Triggering a `Weak` (`1.50x`) elemental hit, breaking a Stagger Shield, or defeating that enemy with a `Weak` hit grants `+1` Insight Pip to every Azure Rune skill carried by that enemy (completing `1`-pip skills instantaneously and `2`-pip skills in 2 breaks or 1 Guard + 1 Break!).
- **6 Slice Enemy Codex Skills:**
  - `skill_codex_gore_rush` (`enemy_thorn_boar`, `1` pip): `1.55x` Phys + `0.20` Armor Pierce (`6 AP`).
  - `skill_codex_tailwind_step` (`enemy_gale_harpy`, `1` pip): Self `buff_haste` + `1.15x` Wind hit (`6 AP`).
  - `skill_codex_arc_jolt` (`enemy_copper_drone`, `1` pip): `1.30x` Wind+Fire magic + `+35` Disrupt (`7 AP`).
  - `skill_codex_venom_mist` (`boss_mire_broodmother`, `1` pip): Water AoE `1.25x` + `+65` Poison buildup (`8 AP`).
  - `skill_codex_aegis_pulse` (`boss_aegis_warden`, `2` pips): `1.40x` Earth AoE + self `buff_barrier_35` (`9 AP`).
  - `skill_codex_severing_gale` (`boss_hollow_arbiter`, `2` pips): `1.85x` Wind 3-hit, `+15` Priority, `+25%` Crit (`10 AP`).
- **Open Slotting Rule:** Every unlocked Codex & Mentor skill enters the shared `PartySkillCodex`. Any recruited hero equips up to **`8` Active Skills** freely at Camp/Haven (`0` Skill Ink cost, **ZERO singleton caps** — all recruited heroes, up to all 6, may simultaneously equip the same skill!).

### 7.2 The 3 Vertical-Slice Task-Based Mentors (`data/mentors.json`)
All stat modifiers are strictly bounded, 100% visible with live 10-level previews, freely switchable at Camp once recruited, and safely reversible via Haven's Growth Respec Shrine (`150` Gold, re-applies `Level - 1` growth slots cleanly under any unlocked Mentor).

| Mentor ID | Bounded Growth Delta/Lv | Active Passive `Creed` | Tracked Party Feats -> Unlocked Codex Skills (Zero Singleton Caps) |
| :--- | :--- | :--- | :--- |
| **`mentor_vess`** *(Vessira — Combo Tactician)* | `INT +2`, `AGL +2`, `DEF -1` | **Chain Conductor:** `+10%` Combo damage; `Focus` & `Might` durations `+1` turn | 1. `feat_vess_combos_3` (Land `3` Elemental Combos) -> `skill_codex_hearth_chorus` (Party Heal `28%` MaxHP, Buff Broadcaster, `10 AP`)<br>2. `feat_vess_fusions_2` (Trigger `2` unique Directional Fusions) -> `skill_codex_prism_spark` (`1.35x` Radiant+Umbral amp, `8 AP`)<br>3. `feat_vess_burst_600` (Deal `>= 600` dmg in 1 combo chain) -> `skill_codex_gale_tempo` (Party `+15` Priority + self `buff_haste`, `9 AP`) |
| **`mentor_osric`** *(Old Osric — Naturalist / Angler)* | `HP +6`, `MDEF +2`, `LCK +2`, `PWR -1` | **Field Scholar:** `+1` bonus Insight Pip on Guard-Observe; `+15%` Fishing `TECH` attraction | 1. `feat_osric_scans_4` (Scan `4` unique Bestiary entries) -> `skill_codex_tranquil_calm` (Applies `status_tethered` + cleanses 2 debuffs, `5 AP`)<br>2. `feat_osric_fish_3` (Catch `3` unique Fish species) -> `skill_codex_tide_tonic` (Restores `25%` MaxAP to target ally, `0 AP`, `2t` CD)<br>3. `feat_osric_codex_3` (Learn `3` Enemy Codex skills) -> `skill_codex_siphon_lure` (`0 AP`, consumes `15` Strain: `1.30x` Water hit + heals caster `30%` MaxHP) |
| **`mentor_halda`** *(Halda — Haven Architect)* | `HP +8`, `PWR +2`, `DEF +2`, `AGL -1` | **Sure-Eye Forge:** `+15%` Accuracy (removes heavy-weapon miss risk) & `-4` Equipment Weight | 1. `feat_halda_ticks_3` (Earn `3` Haven Battle/Discovery Ticks) -> `skill_codex_armor_crack` (`1.40x` Earth + `debuff_sunder`, `6 AP`)<br>2. `feat_halda_plots_2` (Upgrade `2` Haven Plots to Tier 2) -> `skill_codex_iron_rally` (Front-Row `buff_might` + `buff_aegis` 2t, `12 AP`)<br>3. `feat_halda_meals_2` (Cook `2` unique Camp Meals) -> `skill_codex_bastion_counter` (Stance: `100%` Counter Rate & Counters always Crit for 2t, `8 AP`) |

---

## 8. The 3 Contrasting Boss Archetypes & Practice Golem (`data/enemies.json`)

| Boss ID | Lv / HP / Phase Pips | `PWR / DEF / INT / MDEF / AGL` | Weak / Resist | Signature Mechanics & Counterplay |
| :--- | :---: | :---: | :---: | :--- |
| **`boss_mire_broodmother`** *(Elemental-Reactive Swarm)* | Lv 11 · `1,750 HP` · `2` Pips (`50%`) | `36 / 28 / 38 / 32 / 24` | Weak: `fire`, `wind` · Resist: `water` | Spawns 2× `enemy_spore_mite` (`260 HP` each) on start & Phase 2. **Reactive Rule:** `water` hits heal mites `120 HP`; landing `combo_fire_wind` / `combo_earth_fire` detonates Spore Cloud (`+250` bonus AoE damage & strips swarm shield). Azure Rune: `skill_codex_venom_mist` (`1` pip). |
| **`boss_aegis_warden`** *(Flat-Barrier Guardian)* | Lv 12 · `2,100 HP` · `2` Pips (`50%`) | `44 / 46 / 34 / 40 / 20` | Weak: `earth` · Resist: `fire`, `wind` | Projects **Flat Barrier (`95` dmg P1, `130` dmg P2)** reducing any non-piercing hit below threshold to `0`! Countered by **Feral Brink Dragon (`>= 80%` Strain)**, `kith_brenna_tectonic_rend`, Tier-4 Catastrophes, and combos breaking `>= 130`. Azure Rune: `skill_codex_aegis_pulse` (`2` pips). |
| **`boss_hollow_arbiter`** *(Status-Vulnerable Multi-Phase Duelist)* | Lv 13 · `2,650 HP` · `3` Pips (`66%`, `33%`) | `48 / 34 / 44 / 36 / 36` | Weak: `water`, `umbral` · Resist: `radiant` | High `AGL 36` contests EX Turns (rewards `formation_relay` & `debuff_slow`). Every 3rd turn telegraphs **Judgment Charge** (`2.20x` AoE next turn): filling his `100`-pt **Disrupt Meter** cancels the charge, applies `status_disrupted` (`+25%` dmg taken), and awards a Stagger EX Turn! Azure Rune: `skill_codex_severing_gale` (`2` pips). |
| **`enemy_practice_golem`** *(Tactics Practice Golem)* | Lv 10 · `9,999 HP` (auto-heals end of round) · `0` Pips | `10 / 28 / 10 / 28 / 18` | Configurable via Haven menu (`Neutral`, `Flat Barrier 100`, `Disrupt Test`) | Never kills party (damage capped at `1` HP). Displays live per-round Hit Count, Combo Chain output, EX Turn checks, and Strain Siphon delta. |

---

## 9. Rhythm Fishing, Cooking & Haven Battle-Tick Math

### 9.1 Rhythm-Tactile Fishing (`FishingEngine.cs`)
- **Depth Strata & Initial Cast Distances (`MaxCastDist = 12.0m`, Starting `Tension = 0.0`):**
  - `shallow` (`0.0m–2.5m` depth, initial hook `CastDistance = 8.0m`)
  - `mid` (`2.5m–6.0m` depth, initial hook `CastDistance = 9.5m`)
  - `deep` (`6.0m–10.0m` depth, initial hook `CastDistance = 11.0m`)
- **2 Rods:** `rod_willow_caster` (`MaxTension = 100.0`, `ReelPower = 1.00`), `rod_river_carbon` (`MaxTension = 135.0`, `ReelPower = 1.25`).
- **4 Lures & Target Strata:** `lure_topwater_popper` (`shallow`), `lure_minnow_spinner` (`mid`), `lure_iron_jig` (`deep`), `lure_brass_coin` (`deep`, `barter_summon = true`, `2.0x` bite weight for `fish_gilded_koi`).
- **6 Species (`data/items_and_crafting.json`):**
  1. `fish_sun_dace` (`shallow`, Common, Pull `14`, Escape `0.6`, Barter `20`, Combat Heal `60 HP`)
  2. `fish_brook_trout` (`shallow`, Rare, Pull `20`, Escape `0.8`, Barter `35`, Combat Heal `100 HP`)
  3. `fish_amber_perch` (`mid`, Common, Pull `26`, Escape `1.0`, Barter `55`, Combat Restore `25 AP`)
  4. `fish_river_bass` (`mid`, Rare, Pull `32`, Escape `1.1`, Barter `80`, Key Meal Ingredient + Heal `160 HP`)
  5. `fish_crag_catfish` (`deep`, Common, Pull `42`, Escape `1.3`, Barter `120`, Combat `-25` Strain Tonic!)
  6. `fish_gilded_koi` (`deep`, Rare, Pull `50`, Escape `1.5`, Barter `220`, Trophy + Key Ingredient for `meal_gilded_broth`)
- **Beat-Luring `TECH` (`100 BPM` -> `0.60s` Beat Period) & Deterministic Bite Selection:**
  - Twitch timing delta `d = Math.Abs(elapsed % 0.60)` folded to `Math.Min(d, 0.60 - d)`.
  - On-beat threshold: `0.12s` (`0.16s` with `acc_tide_metronome`). If `d <= window`: `BeatChain++`; else `BeatChain = Math.Max(0, BeatChain - 1)`.
  - `TECH 1` (`0–1` chain): `techRareMult = 1.00`; `TECH 2` (`2–3`): `1.25`; `TECH 3` (`4–6`): `1.75`; `TECH 4` (`>= 7`): `3.00`.
  - **Weighted Species Selection (via `IDeterministicRng`):** Filter `fish_species` where `stratum == Lure.Stratum`. For each candidate `f`:
    ```csharp
    double baseW = f.IsRareInStratum ? 1.0 : 3.0;
    double osricMult = hasOsricCreed ? 1.15 : 1.00;
    double coinMult = (lure.Id == "lure_brass_coin" && f.Id == "fish_gilded_koi") ? 2.00 : 1.00;
    double weight = baseW * (f.IsRareInStratum ? techRareMult * osricMult : 1.0) * coinMult;
    ```
    Draw `roll = rng.NextDouble() * candidates.Sum(c => c.weight)` to pick the hooked species deterministically.
- **Tension & Reeling Step (`dt` seconds, starting from `Distance = CastDistance`, `Tension = 0.0`):**
  - Fish alternates deterministic `Calm` (`2.2s`) and `Thrash` (`1.6s`) phases.
  - While Reeling in `Calm`: `Distance = Math.Max(0.0, Distance - Rod.ReelPower * 1.40 * dt)`, `Tension += 8.0 * dt`.
  - While Reeling in `Thrash`: `Distance = Math.Max(0.0, Distance - Rod.ReelPower * 0.25 * dt)`, `Tension += Fish.Pull * 1.60 * dt`.
  - While Slack (not reeling): `Tension = Math.Max(0.0, Tension - 28.0 * dt)`; if `Thrash`, `Distance = Math.Min(12.0, Distance + Fish.Escape * dt)`.
  - **Outcome:** `Distance <= 0.50` -> **Caught!** `Tension >= Rod.MaxTension` -> Line breaks (fish escapes; starter lures are never destroyed).
- **6-Box Angler Stamp Card (`npc_kipp_barter`):** +1 Stamp per newly caught unique species OR per `100` Barter Points spent. `3` Stamps -> `acc_angler_cork_ring` (`+10%` Back-Row CP Regen); `6` Stamps -> `rod_river_carbon` + `acc_tide_metronome` (`+10%` Combo & Fishing TECH window `±0.16s`).

### 9.2 Campfire Cooking (1 Active Per-Delve Meal — Zero Permanent Stat Exploits)
| Meal ID | Recipe | Active Party Buff (Lasts Until Next Camp/Inn) | Favorite Of |
| :--- | :--- | :--- | :--- |
| `meal_river_charred_bass` | `fish_river_bass` + `reagent_sunleaf_herb` | `+0.10` Back-Row CP Regen & `Water` Resist (`0.5x`) | Torin, Nyssa |
| `meal_spiced_steppe_stew` | `reagent_venison_cut` + `reagent_ember_pepper` | `StrainGainMult = 0.75` (`-25%` Strain gain) & `+15%` MaxHP | Juno, Brenna |
| `meal_sweet_orchard_tart` | `reagent_orchard_berry` + `reagent_sunleaf_herb` | `+1` Insight Pip on Guard-Observe & `+10%` Combo dmg | Brenna, Lyra |
| `meal_gilded_broth` | `fish_gilded_koi` + `reagent_sunleaf_herb` + `reagent_ember_pepper` | `+10%` All Stats & `-15%` Strain Gain | All 5 Companions |

### 9.3 Haven Battle-Tick Rules & EXP Curves
- **Haven Tick Grant:** `+1` tick on every combat victory (including Instant Field-Clear) and every first-time Field-Verb Secret / Shrine discovery.
- **Construction Queue:** Each active upgrade decrements `TicksRemaining = Math.Max(0, TicksRemaining - 1)` per tick. Assigning the matching specialty resident (`resident_bram -> plot_forge`, `resident_tilli -> plot_fieldcraft`, `resident_corvo -> plot_arena`, `resident_sable -> plot_respec_shrine`) reduces Tier-2 build requirement by `-1` tick (min `1`) and activates specialty stock/perks. Free resident reassignment at any time (`0` cost, zero permadeath, zero lockouts).
- **Universal Recruited-Party EXP (Zero Bench Rot) & Party XP Efficiency Bank:**
  - All currently recruited heroes (`1..6`) receive `100%` of `Encounter.BaseExp` (new recruits join at `PartyLeaderLevel` with zero bench rot; unrecruited heroes receive zero EXP/Bond leakage; victory logs report dynamic recruited count `all {N} heroes`).
  - Level threshold: `ExpToNext(L) = 100 * L + 25 * L * L`.
  - **Efficiency Bonus:** Victory in `<= Encounter.ParRounds` (`2` standard roaming packs / `3` scripted Stage-0 `pack_valley_scout` / `8` boss) with `0` active KOs and `>= 1` Combo Chain adds `(int)Math.Ceiling(BaseExp * 0.25)` to `GameState.PartyXpBank` *(naturally activates at Stage 1+ once `PartySize >= 2` and `feature_elemental_combos` unlocks)*.

---

## 10. Canonical JSON Schema Contract (`data/*.json` — 8 Files)

All 8 data files reside under `/home/antigravity/markelphoenix/dracokith/data/` and deserialize cleanly via `System.Text.Json` with `snake_case` keys (`JsonNamingPolicy.SnakeCaseLower`). Every cross-file reference **MUST** validate against Section 2 of [`02-working-cast-and-slice-spec.md`](./02-working-cast-and-slice-spec.md).

### 10.1 `data/heroes.json`
```json
{
  "schema_version": 1,
  "heroes": [
    {
      "id": "hero_kael",
      "name": "Kael Vyrn",
      "gender": "male",
      "archetype": "dragon_kin_lead",
      "romanceable": false,
      "bro_bond": false,
      "fixed_elements": ["physical"],
      "field_verb_id": "verb_blade_slash",
      "field_verb_name": "Blade Slash / Resonance Cut",
      "starting_row": "front",
      "starting_slot": 0,
      "palette": { "primary": "#3B5B8A", "secondary": "#D99B52", "accent": "#38D4E8" },
      "base_stats_lv1": { "hp": 110, "ap": 30, "pwr": 11, "def": 12, "int": 10, "mdef": 8, "agl": 12, "lck": 15 },
      "growth_per_level": { "hp": 20, "ap": 5, "pwr": 3, "def": 2, "int": 2, "mdef": 2, "agl": 2, "lck": 1 },
      "slice_lv10_stats": { "hp": 290, "ap": 75, "pwr": 38, "def": 30, "int": 28, "mdef": 26, "agl": 30, "lck": 24 },
      "back_row_cp_rate": 0.15,
      "base_counter_rate": 0.12,
      "default_equipment": { "weapon_id": "wpn_kael_saber", "armor_id": "arm_traveler_cloak", "accessory_id": null },
      "base_skill_ids": ["skill_kael_azure_crescent", "skill_kael_ember_cut", "skill_kael_focus_stance", "skill_kael_resonance_spark"],
      "kith_art_id": null,
      "reserve_vent_id": "vent_kael_steady_hearth",
      "reserve_assist_id": "assist_kael_ember_guard",
      "bond_vignette_id": null,
      "favorite_meal_ids": ["meal_gilded_broth"]
    }
  ]
}
```
*(Note: All `base_stats_lv1` and `growth_per_level` fields are exact `int` values satisfying `base_stats_lv1 + 9 * growth_per_level == slice_lv10_stats`. `romanceable: true` on `hero_lyra`, `hero_brenna`, `hero_juno`, `hero_nyssa`; `bro_bond: true` on `hero_torin`. `starting_row` and `starting_slot` configure `VerticalSliceSandbox` [`CreateVerticalSliceDefault`: Front `0=Kael, 1=Brenna, 2=Lyra` / Back `3=Torin, 4=Juno, 5=Nyssa`], whereas default `StoryCampaign` [`CreateStoryCampaignStart`] populates slots dynamically in recruitment order via `AssignHeroToFirstOpenSlot` [Front `0=Kael, 1=Torin, 2=Lyra` / Back `3=Brenna, 4=Juno, 5=Nyssa`] with unoccupied slots set to `PartyState.EmptySlot = -1`.)*

### 10.2 `data/skills.json`
```json
{
  "schema_version": 1,
  "skills": [
    {
      "id": "kith_brenna_tectonic_rend",
      "name": "Tectonic Rend",
      "category": "kith_art",
      "target_scope": "single_enemy",
      "damage_type": "physical",
      "elements": ["earth"],
      "combo_tier": 2,
      "ap_cost": 0,
      "strain_cost": 30,
      "strain_gain": 0,
      "power_mult": 2.10,
      "breath_coeff": 0.0,
      "hit_count": 1,
      "base_accuracy": 1.0,
      "bonus_crit": 0.05,
      "can_crit": true,
      "armor_pierce_pct": 0.25,
      "pierces_flat_barrier": true,
      "priority_offset": 0,
      "cooldown_turns": 0,
      "is_buff_broadcaster": false,
      "heal_pct_max_hp": 0.0,
      "heal_int_scale": 0.0,
      "flat_heal": 0,
      "lifesteal_pct": 0.0,
      "ap_restore_pct": 0.0,
      "cleanse_count": 0,
      "status_effects": [{ "status_id": "debuff_sunder", "duration": 2, "buildup": 100 }],
      "disrupt_buildup": 20,
      "azure_rune": false,
      "insight_pips_required": 0
    }
  ],
  "combo_recipes": [
    {
      "id": "combo_fire_wind",
      "step1_element": "fire",
      "step2_element": "wind",
      "tier2_skill_id": "combo_fire_wind",
      "tier3_skill_id": "combo_fire_wind_t3",
      "catastrophe_affinity": "affinity_tide",
      "catastrophe_skill_id": "catastrophe_skybreak"
    }
  ]
}
```
- Allowed `category` enum: `base`, `kith_art`, `reserve_vent`, `reserve_assist`, `dragon`, `hybrid`, `codex_enemy`, `codex_mentor`, `combo_fusion`, `finisher`, `catastrophe`, `enemy_only`.
- Allowed `target_scope` enum: `single_enemy`, `all_enemies`, `single_ally`, `front_allies`, `all_allies`, `self`.
- Allowed `damage_type` enum: `physical`, `magic`, `breath`, `heal`, `support`.

### 10.3 `data/aspects.json`
```json
{
  "schema_version": 1,
  "ap_cost_by_slots": {
    "1": { "entry_pct": 0.12, "upkeep_pct": 0.05 },
    "2": { "entry_pct": 0.18, "upkeep_pct": 0.08 },
    "3": { "entry_pct": 0.25, "upkeep_pct": 0.10 }
  },
  "strain_rules": {
    "entry_gain": 10,
    "turn_gain": 8,
    "starved_upkeep_gain": 10,
    "overburn_lingering": 30,
    "max_carryover": 95,
    "dragon_heal_efficacy": 0.65,
    "overdrive_min": 50,
    "overdrive_dmg_mult": 1.20,
    "overdrive_incoming_mult": 1.15,
    "feral_min": 80,
    "feral_dmg_mult": 1.35,
    "feral_base_chance": 0.35,
    "feral_per_point_chance": 0.02
  },
  "chassis": [
    {
      "id": "chassis_whelp",
      "name": "Whelp",
      "unlocked_by_default": true,
      "is_bond_hybrid": false,
      "stat_mults": { "hp": 1.35, "pwr": 1.25, "def": 1.20, "int": 1.25, "mdef": 1.20, "agl": 1.05 },
      "skill_ids": ["skill_drg_breath", "skill_drg_scale_fang"]
    }
  ],
  "ally_hybrids": [
    {
      "id": "hybrid_lyra",
      "partner_hero_id": "hero_lyra",
      "name": "Sky-Seraph Wyrm",
      "stat_mults": { "hp": 1.40, "pwr": 1.20, "def": 1.15, "int": 1.55, "mdef": 1.45, "agl": 1.25 },
      "bond_rank2_bonus": 0.05,
      "bonus_elements": ["wind", "radiant"],
      "skill_ids": ["skill_hyb_aureole_gale", "skill_drg_breath"]
    }
  ],
  "affinities": [
    {
      "id": "affinity_ember",
      "name": "Ember",
      "element": "fire",
      "unlocked_by_default": true,
      "stat_bonus": { "pwr": 0.10 },
      "resist_element": "fire",
      "weak_element": "water",
      "skill_id": "skill_drg_ember_flare"
    }
  ],
  "catalysts": [
    {
      "id": "catalyst_anchor",
      "name": "Anchor",
      "unlocked_by_default": false,
      "inverts_element_and_stats": false,
      "auto_pass_feral": true,
      "enables_two_step_catastrophe": false,
      "breath_coeff_bonus": 0.0,
      "entry_strain_mult": 0.50,
      "turn_strain_mult": 0.50,
      "skill_strain_mult": 0.75,
      "turn_strain_delta": 0,
      "bonus_crit": 0.0,
      "stat_bonus": { "pwr": -0.10, "int": -0.10, "mdef": 0.15 }
    }
  ]
}
```
*(Note: `catalyst_ascend` sets `"enables_two_step_catastrophe": true` and `"breath_coeff_bonus": 0.08`; standard 3-step Catastrophes are always enabled for any Dragon Affinity regardless of Catalyst!)*

### 10.4 `data/enemies.json`
```json
{
  "schema_version": 1,
  "enemies": [
    {
      "id": "boss_aegis_warden",
      "name": "Reliquary Aegis-Warden",
      "level": 12,
      "is_boss": true,
      "boss_archetype": "flat_barrier_guardian",
      "stats": { "hp": 2100, "pwr": 44, "def": 46, "int": 34, "mdef": 40, "agl": 20, "lck": 18 },
      "phase_pips": [0.50],
      "flat_barrier_by_phase": [95, 130],
      "disrupt_threshold": 100,
      "element_affinities": { "fire": "resist", "wind": "resist", "water": "neutral", "earth": "weak", "radiant": "neutral", "umbral": "neutral" },
      "skill_ids": ["skill_enemy_warden_slam", "skill_codex_aegis_pulse"],
      "azure_rune_skill_ids": ["skill_codex_aegis_pulse"],
      "exp_reward": 650,
      "gold_reward": 240,
      "drop_table": [{ "item_id": "consumable_ether_tonic", "chance": 1.0 }]
    }
  ],
  "encounter_packs": [
    {
      "id": "pack_boss_warden",
      "zone_id": "zone_ancient_ruins",
      "pack_level": 12,
      "par_rounds": 8,
      "is_boss_encounter": true,
      "enemy_ids": ["boss_aegis_warden"]
    }
  ]
}
```
- Allowed `boss_archetype` enum (`null` on regular non-boss enemies): `elemental_reactive_swarm`, `flat_barrier_guardian`, `status_vulnerable_duelist`, `practice_golem`.
- **Additive Stage-0 Solo Intro Pack (`pack_valley_scout`):** `encounter_packs` includes `pack_valley_scout` (`name: "Alderbrook Ridge Scout"`, `zone_id: "zone_pastoral_valley"`, `pack_level: 8`, `par_rounds: 3`, `is_boss_encounter: false`, `is_roaming: false`, `base_exp: 130`, `enemy_ids: ["enemy_thorn_boar"]`) so Stage 0 Solo Kael plays a scripted, crisp 2–3 round Battle 1 (3 rounds baseline with `Ember Cut` at neutral RNG against `310 HP`) without triggering Instant Field-Clear (`10 - 8 = 2 < 8`).

### 10.5 `data/mentors.json`
```json
{
  "schema_version": 1,
  "respec_gold_cost": 150,
  "mentors": [
    {
      "id": "mentor_vess",
      "name": "Vessira the Coiled",
      "role_title": "Combo Tactician",
      "location_zone_id": "zone_ancient_ruins",
      "growth_deltas": { "hp": 0, "ap": 0, "pwr": 0, "def": -1, "int": 2, "mdef": 0, "agl": 2, "lck": 0 },
      "creed_id": "creed_chain_conductor",
      "creed_description": "+10% Combo damage; Might/Focus buff durations +1 turn.",
      "feats": [
        { "feat_id": "feat_vess_combos_3", "metric": "elemental_combos_landed", "threshold": 3, "unlock_skill_id": "skill_codex_hearth_chorus" }
      ]
    }
  ]
}
```
- **Canonical `creed_id`s (3):** `creed_chain_conductor` (`mentor_vess`), `creed_field_scholar` (`mentor_osric`), `creed_sure_eye_forge` (`mentor_halda`).
- **Canonical `feats[].metric` Keys (9):** `elemental_combos_landed`, `unique_fusions_triggered`, `max_single_combo_damage`, `bestiary_entries_scanned`, `unique_fish_caught`, `enemy_codex_skills_learned`, `haven_ticks_earned`, `haven_plots_tier2`, `unique_meals_cooked`.

### 10.6 `data/items_and_crafting.json`
```json
{
  "schema_version": 1,
  "equipment": [
    {
      "id": "acc_featherweight_harness",
      "name": "Featherweight Harness",
      "slot": "accessory",
      "weight": -8,
      "stat_bonuses": { "agl": 4 },
      "price_gold": 180,
      "special_tag": "weight_reduction"
    }
  ],
  "consumables": [
    {
      "id": "consumable_ether_tonic",
      "name": "Ether Tonic",
      "effect": "restore_ap",
      "amount": 35,
      "price_gold": 45
    }
  ],
  "reagents": [
    { "id": "reagent_venison_cut", "name": "Sun-Hare Venison", "source": "grove_alder_glade" }
  ],
  "meals": [
    {
      "id": "meal_spiced_steppe_stew",
      "name": "Spiced Steppe Stew",
      "ingredient_ids": ["reagent_venison_cut", "reagent_ember_pepper"],
      "buffs": { "strain_gain_mult": 0.75, "max_hp_mult": 1.15 },
      "favorite_hero_ids": ["hero_juno", "hero_brenna"]
    }
  ],
  "fishing_rods": [
    { "id": "rod_willow_caster", "name": "Willow Caster", "max_tension": 100.0, "reel_power": 1.00, "unlocked_by_default": true }
  ],
  "fishing_lures": [
    { "id": "lure_topwater_popper", "name": "Topwater Popper", "stratum": "shallow", "barter_summon": false, "price_gold": 25 }
  ],
  "fish_species": [
    {
      "id": "fish_river_bass",
      "name": "Alder River Bass",
      "stratum": "mid",
      "is_rare_in_stratum": true,
      "pull_strength": 32.0,
      "escape_speed": 1.1,
      "barter_points": 80,
      "combat_effect": { "type": "heal_hp", "amount": 160 }
    }
  ],
  "barter_offers": [
    { "id": "barter_lure_coin", "item_id": "lure_brass_coin", "barter_points_cost": 90 }
  ],
  "stamp_card_rewards": [
    { "stamps_required": 3, "reward_item_ids": ["acc_angler_cork_ring"] },
    { "stamps_required": 6, "reward_item_ids": ["rod_river_carbon", "acc_tide_metronome"] }
  ]
}
```
- **Canonical `meals[].buffs` Keys (7):** `all_stats_mult` (`double`, default `1.0`), `back_row_cp_bonus` (`double`, default `0.0`), `resist_element` (`string?`), `guard_insight_bonus` (`int`, default `0`), `combo_dmg_bonus` (`double`, default `0.0`), `strain_gain_mult` (`double`, default `1.0`), `max_hp_mult` (`double`, default `1.0`).
- *(Strict Charter Rule: `items_and_crafting.json` contains **ZERO** field traps, stealth bait, smoke bombs, or Skill Ink items!)*

### 10.7 `data/haven.json`
```json
{
  "schema_version": 1,
  "plots": [
    {
      "id": "plot_forge",
      "name": "Artisan Forge & Curio Shop",
      "starting_tier": 1,
      "max_tier": 2,
      "base_upgrade_ticks": 3,
      "specialty_resident_id": "resident_bram",
      "tier1_stock_ids": ["wpn_iron_saber", "arm_frontier_brigandine", "consumable_herb_salve", "consumable_ether_tonic"],
      "tier2_stock_ids": ["acc_combo_band", "acc_strain_stabilizer", "acc_featherweight_harness"]
    }
  ],
  "residents": [
    {
      "id": "resident_bram",
      "name": "Bram the Ember-Smith",
      "clan": "ironhorn_clan",
      "specialty_plot_id": "plot_forge",
      "default_plot_id": "plot_forge",
      "perk_description": "-1 Forge build tick; 15% discount on Forge accessories."
    }
  ],
  "arena_challenges": [
    {
      "id": "arena_boss_rush",
      "name": "Sunspire 3-Boss Rush",
      "requires_plot_tier": 2,
      "encounter_pack_ids": ["pack_boss_swarm", "pack_boss_warden", "pack_boss_duelist"],
      "reward_item_ids": ["acc_arena_crest"]
    }
  ]
}
```
*(Note: `data/haven.json` also defines `practice_golem_config` with `enemy_id: "enemy_practice_golem"`, `encounter_pack_id: "pack_haven_golem"`, and `modes: ["neutral", "flat_barrier_100", "disrupt_test"]`; top-level enum `PracticeGolemMode` [`Dracokith.Core.Combat.PracticeGolemMode` in `EnemyAi.cs`] additionally supports `PassiveDummy` and `CounterTester`, and Combat HUD exposes the 4 drill modes `neutral`, `counter_tester`, `flat_barrier_100`, `disrupt_test` + `Retreat` strictly inside the Golem `Tactics` drawer — see `04` §3.4.)*

### 10.8 `data/world_slice.json`
```json
{
  "schema_version": 1,
  "region_id": "region_sunspire_reach",
  "difficulty_presets": [
    {
      "id": "difficulty_normal",
      "name": "Normal",
      "enemy_hp_mult": 1.0,
      "enemy_atk_mult": 1.0,
      "player_dmg_mult": 1.0,
      "strain_gain_mult": 1.0,
      "ironbound_overburn_defeat": false
    }
  ],
  "zones": [
    {
      "id": "zone_pastoral_valley",
      "name": "Alderbrook Vale",
      "visual_register": 1,
      "connected_zone_ids": ["zone_frontier_haven", "zone_ancient_ruins"],
      "roaming_pack_ids": ["pack_valley_weak", "pack_valley_boars", "pack_valley_kites"],
      "hub_ids": ["camp_alder_hearth", "grove_alder_glade", "fish_hole_alder_bend", "shrine_stone_bastion"]
    }
  ],
  "field_obstacles": [
    {
      "id": "obs_valley_cracked_boulder",
      "zone_id": "zone_pastoral_valley",
      "required_verb_ids": ["verb_heavy_push"],
      "grants_haven_tick": true,
      "unlocks_target_id": "shrine_stone_bastion",
      "reward_item_ids": []
    }
  ],
  "forage_nodes": [
    {
      "id": "forage_sun_hare",
      "hub_id": "grove_alder_glade",
      "zone_id": "zone_pastoral_valley",
      "required_verb_id": "verb_trick_shot",
      "reagent_id": "reagent_venison_cut",
      "quantity": 2
    }
  ],
  "aspect_shrines": [
    {
      "id": "shrine_stone_bastion",
      "zone_id": "zone_pastoral_valley",
      "required_verb_id": "verb_blade_slash",
      "grants_haven_tick": true,
      "unlock_aspect_ids": ["affinity_stone", "catalyst_anchor"]
    }
  ],
  "bond_vignettes": [
    {
      "id": "vignette_lyra_01",
      "hero_id": "hero_lyra",
      "hub_id": "camp_alder_hearth",
      "title": "Feathers Above the Smog",
      "bond_type": "romance_harmonious",
      "bond_xp_reward": 15
    }
  ],
  "moral_choices": [
    {
      "id": "choice_reliquary_seal",
      "zone_id": "zone_ancient_ruins",
      "options": [
        {
          "id": "moral_release_remnants",
          "label": "Shatter the Cradle — Mortal Freedom",
          "ending_flag": "ending_flag_defiance",
          "affirming_hero_ids": ["hero_lyra", "hero_brenna"],
          "reward_item_id": "acc_unbound_crest"
        },
        {
          "id": "moral_preserve_archive",
          "label": "Tap the Cradle — Measured Stewardship",
          "ending_flag": "ending_flag_stewardship",
          "affirming_hero_ids": ["hero_juno", "hero_nyssa"],
          "reward_item_id": "acc_archive_lens"
        }
      ]
    }
  ],
  "ng_plus_vaults": [
    {
      "id": "vault_solvayne_echo_01",
      "zone_id": "zone_ancient_ruins",
      "requires_flag": "ng_plus_unlocked",
      "title": "Archon Solvayne's Log 01: The Mercy of Glass",
      "reward_item_id": "acc_solvayne_prism"
    }
  ],
  "story_beats": [
    {
      "id": "beat_01_recruit_torin",
      "stage_index": 1,
      "title": "Ridge Blades & Wind-Cut Rhythm",
      "zone_id": "zone_pastoral_valley",
      "trigger_type": "on_pack_defeated",
      "trigger_target_id": "pack_valley_scout",
      "alternate_trigger_type": "on_interact_landmark",
      "alternate_trigger_target_id": "npc_recruit_torin",
      "prerequisite_beat_ids": ["beat_00_valley_arrival"],
      "recruit_hero_id": "hero_torin",
      "unlocks_feature_flags": ["feature_elemental_combos", "feature_scan_codex"],
      "unlocks_zone_ids": [],
      "unlocks_aspect_ids": [],
      "unlocks_mentor_ids": [],
      "next_objective_text": "Look for Lyra near the broken stone overlook and Alderbrook Sanctuary Hearth.",
      "mechanic_spotlight_title": "Combos, EX Turns & Free Scan",
      "mechanic_spotlight_body": "Lead with Torin's Gale Fang (Init 52) into Kael's Azure Crescent (Init 26) for Zephyr Edge, and press [I] anytime for a free Scan!",
      "dialogue_lines": [
        { "speaker": "hero_torin", "text": "Hah! Clean cut, Kael! Told Mina back in Amberhearth I'd keep you out of trouble.", "expression": "happy" }
      ]
    }
  ]
}
```
- **Allowed `story_beats[].trigger_type` / optional `alternate_trigger_type` values (7):** `manual`, `on_zone_enter`, `on_pack_defeated`, `on_obstacle_cleared`, `on_interact_landmark`, `on_camp_rest`, `on_shrine_looted` (paired with `trigger_target_id` and optional `alternate_trigger_target_id` on `StoryBeatDefinition` in `WorldSliceSchemas.cs`).
- **Allowed `dialogue_lines[].expression` values:** `"neutral"` *(default when omitted)*, `"happy"`, `"determined"`, `"surprised"`, `"damaged"`.
- **v1-Save-Compatible `GameState.progression` (`ProgressionState`):** Serialized on `GameState` (`src/Dracokith.Core/Models/MetaStates.cs`) with `start_mode` (`StartMode`, serialized via `JsonNamingPolicy.SnakeCaseLower` as `"story_campaign"` / `"vertical_slice_sandbox"`), `current_story_stage` (`CurrentStoryStage`), `completed_story_beat_ids` (`CompletedStoryBeatIds`), `unlocked_feature_flags` (`UnlockedFeatureFlags`), `unlocked_zone_ids` (`UnlockedZoneIds`), `active_objective_beat_id` (`ActiveObjectiveBeatId`), and `current_objective_text` (`CurrentObjectiveText`). When deserializing legacy v1 saves that omit `"progression"`, `ProgressionState` defaults cleanly to `GameStartMode.VerticalSliceSandbox` so existing saves and all 38 baseline tests remain 100% compatible.

---

## 11. Combat HUD Ergonomics & Progressive Onboarding Reference

All Combat HUD spatial budgets (`>= 72%` unobstructed stage in `CommandRoot`, `>= 88%` in `Executing`, `<= 5` primary root actions, `<= 10` total interactive root controls, `0px` permanent sidebars), the 6-State Progressive Disclosure FSM (`CombatUiState`), deterministic semantic `Control.Name`s, read-only HUD telemetry hooks, zero-collision Input Ergonomics Matrix, Stage `0..5` UI visibility rules, and `--e2e-probe=<scenario>` headless CLI contracts are specified canonically in **[`04-combat-ui-and-onboarding-spec.md`](./04-combat-ui-and-onboarding-spec.md)**.

