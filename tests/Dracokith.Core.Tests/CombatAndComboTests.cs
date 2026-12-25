using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.Rng;
using Dracokith.Core.World;

namespace Dracokith.Core.Tests;

internal static class CoreTestFixtures
{
    private static readonly Lazy<string> DataDirLazy = new(LocateDataDirectory);
    private static readonly Lazy<BalanceDatabase> DatabaseLazy = new(() => BalanceDataLoader.LoadFromDirectory(DataDir));

    public static string DataDir => DataDirLazy.Value;

    public static BalanceDatabase Database => DatabaseLazy.Value;

    public static GameState CreateDefaultGame(
        DifficultyPreset difficulty = DifficultyPreset.Normal,
        ulong seed = 0xD4AC0174UL,
        bool isNgPlus = false)
    {
        return GameState.CreateVerticalSliceDefault(Database, difficulty, seed, isNgPlus);
    }

    public static CombatEngine CreateNeutralEngine(double fixedRngValue = 0.5) =>
        new(Database, new NeutralDeterministicRng(fixedRngValue));

    public static CombatEngine CreateSeededEngine(ulong seed = 0x123456789ABCDEF0UL) =>
        new(Database, new SplitMix64Rng(seed));

    public static CombatOrder AttackOrder(int targetIndex = 0) => new()
    {
        ActionType = CombatActionType.Attack,
        TargetIndex = targetIndex
    };

    public static CombatOrder GuardOrder() => new()
    {
        ActionType = CombatActionType.Guard
    };

    public static CombatOrder SkillOrder(string skillId, int targetIndex = 0) => new()
    {
        ActionType = CombatActionType.Skill,
        SkillId = skillId,
        TargetIndex = targetIndex
    };

    public static CombatOrder KithArtOrder(string kithSkillId, int targetIndex = 0) => new()
    {
        ActionType = CombatActionType.KithArt,
        SkillId = kithSkillId,
        TargetIndex = targetIndex
    };

    public static CombatOrder TransformOrder(
        string chassisId,
        string? affinityId = null,
        string? catalystId = null,
        string? bondPartnerHeroId = null) => new()
        {
            ActionType = CombatActionType.Transform,
            ChassisId = chassisId,
            AffinityId = affinityId,
            CatalystId = catalystId,
            BondPartnerHeroId = bondPartnerHeroId
        };

    public static CombatOrder RevertOrder() => new()
    {
        ActionType = CombatActionType.Revert
    };

    public static void QueueAllLivingFrontGuard(CombatEngine engine, GameState game, CombatState state)
    {
        for (int slot = 0; slot < 3; slot++)
        {
            CombatantState? hero = FormationRules.GetHeroAtSlot(state, slot);
            if (hero is not null && hero.IsAlive && !hero.IsMerged && state.QueuedFrontOrders[slot] is null)
            {
                OrderQueueResult q = engine.QueueFrontOrder(game, state, slot, GuardOrder());
                Assert.True(q.Success, string.Join("; ", q.Errors));
            }
        }
    }

    public static CombatantState RequireHero(CombatState state, string heroId)
    {
        CombatantState? hero = HeroStatCalculator.FindHeroCombatant(state, heroId);
        Assert.NotNull(hero);
        return hero!;
    }

    private static string LocateDataDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "data");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, BalanceDataLoader.HeroesFileName)))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        string fallback = Path.GetFullPath("/home/antigravity/markelphoenix/dracokith/data");
        if (Directory.Exists(fallback))
        {
            return fallback;
        }

        throw new DirectoryNotFoundException("Could not locate dracokith data/ directory containing heroes.json.");
    }
}

public sealed class CombatAndComboTests
{
    // =========================================================================
    // 1. BALANCE DATA LOADER & HOT-RELOAD (ALL 8 JSON FILES)
    // =========================================================================

    [Fact]
    public void BalanceDataLoader_LoadsAndValidatesAll8JsonFiles_ZeroErrors()
    {
        BalanceDatabase db = BalanceDataLoader.LoadFromDirectory(CoreTestFixtures.DataDir);
        BalanceValidationResult validation = BalanceDataLoader.Validate(db);

        Assert.True(validation.IsValid, string.Join(Environment.NewLine, validation.Errors));
        Assert.Empty(validation.Errors);

        // Canonical entity counts across all 8 JSON tables
        Assert.Equal(6, db.Heroes.Count);
        Assert.Equal(3, db.Chassis.Count);
        Assert.Equal(5, db.AllyHybrids.Count);
        Assert.Equal(4, db.Affinities.Count);
        Assert.Equal(3, db.Catalysts.Count);
        Assert.Equal(3, db.Mentors.Count);
        Assert.Equal(9, db.MentorFeats.Count);
        Assert.Equal(4, db.DifficultyPresets.Count);
        Assert.Equal(4, db.Meals.Count);
        Assert.Equal(6, db.FishSpecies.Count);
        Assert.Equal(4, db.HavenPlots.Count);
        Assert.Equal(4, db.HavenResidents.Count);
        Assert.Equal(3, db.Zones.Count);
        Assert.Equal(4, db.ComboRecipes.Count);
        Assert.Equal(4, db.FinisherRecipes.Count);

        // Verify Lv1 + 9 * Growth == SliceLv10 invariant and BackRowCpRate bounds [0.12, 0.20]
        foreach (HeroDefinition hero in db.Heroes.Values)
        {
            StatBlock expectedLv10 = hero.BaseStatsLv1 + hero.GrowthPerLevel.Scale(9);
            Assert.Equal(expectedLv10, hero.SliceLv10Stats);
            Assert.InRange(hero.BackRowCpRate, 0.12, 0.20);
        }

        // Verify zero charter-forbidden items
        foreach (string itemId in db.AllItemIds)
        {
            Assert.DoesNotContain("field_trap", itemId, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("stealth_bait", itemId, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("smoke_bomb", itemId, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("skill_ink", itemId, StringComparison.OrdinalIgnoreCase);
        }

        // Verify all 19 canonical StatusIds round-trip cleanly via System.Text.Json
        var jsonOpts = BalanceDataLoader.CreateJsonOptions(writeIndented: false);
        Assert.Equal(19, CanonicalStatusIds.All.Count);
        foreach (StatusId status in Enum.GetValues<StatusId>())
        {
            string serialized = System.Text.Json.JsonSerializer.Serialize(status, jsonOpts);
            StatusId roundTripped = System.Text.Json.JsonSerializer.Deserialize<StatusId>(serialized, jsonOpts);
            Assert.Equal(status, roundTripped);
        }
    }

    [Fact]
    public void BalanceDataLoader_ReloadFromDirectory_SupportsValidHotReloadAndGracefulFailure()
    {
        BalanceReloadResult ok = BalanceDataLoader.ReloadFromDirectory(CoreTestFixtures.DataDir);
        Assert.True(ok.Success);
        Assert.NotNull(ok.Database);
        Assert.Empty(ok.Errors);

        // Missing directory fails gracefully without throwing
        string missingDir = Path.Combine(Path.GetTempPath(), $"dracokith_missing_{Guid.NewGuid():N}");
        BalanceReloadResult missing = BalanceDataLoader.ReloadFromDirectory(missingDir);
        Assert.False(missing.Success);
        Assert.Null(missing.Database);
        Assert.NotEmpty(missing.Errors);

        // Malformed JSON copy fails gracefully while PlaytestDebugService retains previous valid DB
        string tempDir = Path.Combine(Path.GetTempPath(), $"dracokith_hotreload_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            foreach (string file in Directory.GetFiles(CoreTestFixtures.DataDir, "*.json"))
            {
                File.Copy(file, Path.Combine(tempDir, Path.GetFileName(file)), overwrite: true);
            }

            var debugService = new PlaytestDebugService(ok.Database);
            BalanceReloadResult validCopy = debugService.HotReloadCurrentDatabase(tempDir);
            Assert.True(validCopy.Success);
            Assert.NotNull(validCopy.Database);

            BalanceDatabase retainedBeforeError = debugService.CurrentDatabase!;

            // Corrupt mentors.json and verify graceful non-throwing rejection
            File.WriteAllText(Path.Combine(tempDir, BalanceDataLoader.MentorsFileName), "{ invalid json ");
            BalanceReloadResult badReload = debugService.HotReloadCurrentDatabase(tempDir);
            Assert.False(badReload.Success);
            Assert.Null(badReload.Database);
            Assert.NotEmpty(badReload.Errors);
            Assert.Same(retainedBeforeError, debugService.CurrentDatabase);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    // =========================================================================
    // 2. PURE 3+3 LANES: ZERO-COST SWAP, BACK-ROW CP REGEN, ASSISTS, VAULT
    // =========================================================================

    [Fact]
    public void Pure3x3Lanes_ZeroCostSwapAndBackRowCpRegen_ExactFormulasAndUntargetability()
    {
        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");

        CombatantState front0Before = FormationRules.GetHeroAtSlot(state, 0)!; // hero_kael
        CombatantState back3Before = FormationRules.GetHeroAtSlot(state, 3)!;  // hero_torin
        int kaelApBeforeSwap = front0Before.CurrentAp;
        int torinApBeforeSwap = back3Before.CurrentAp;

        // Zero-cost round-start swap (0 AP, 0 turn cost)
        Assert.True(engine.SwapSlots(state, 0, 3));
        Assert.Equal(back3Before.Id, FormationRules.GetHeroAtSlot(state, 0)!.Id);
        Assert.Equal(front0Before.Id, FormationRules.GetHeroAtSlot(state, 3)!.Id);
        Assert.Equal(0, back3Before.SlotIndex);
        Assert.Equal(3, front0Before.SlotIndex);
        Assert.Equal(kaelApBeforeSwap, front0Before.CurrentAp);
        Assert.Equal(torinApBeforeSwap, back3Before.CurrentAp);

        // Verify Back-Row heroes are strictly excluded from enemy targeting while Front Row lives
        IReadOnlyList<AggroTargetWeight> aggro = FormationRules.GetAggroProbabilities(state.ActiveFormation, state.Heroes);
        Assert.Equal(3, aggro.Count);
        Assert.All(aggro, w => Assert.True(w.Target.IsFrontRow));

        // Reduce Back-Row HP/AP and verify Phase-3 CP Regen:
        // Kael (Back Slot 3): CP = 0.15 -> ApRec = ceil(75 * 0.15) = 12, HpRec = ceil(290 * 0.05) = 15
        // Juno (Back Slot 4): CP = 0.15 -> ApRec = ceil(88 * 0.15) = 14, HpRec = ceil(267 * 0.05) = 14
        // Nyssa (Back Slot 5): CP = 0.20 -> ApRec = ceil(103 * 0.20) = 21, HpRec = ceil(253 * 0.05) = 13
        CombatantState kael = CoreTestFixtures.RequireHero(state, "hero_kael");
        CombatantState juno = CoreTestFixtures.RequireHero(state, "hero_juno");
        CombatantState nyssa = CoreTestFixtures.RequireHero(state, "hero_nyssa");

        kael.CurrentAp = 10;
        kael.CurrentHp = 100;
        juno.CurrentAp = 10;
        juno.CurrentHp = 100;
        nyssa.CurrentAp = 10;
        nyssa.CurrentHp = 100;

        CoreTestFixtures.QueueAllLivingFrontGuard(engine, game, state);
        engine.ExecuteRound(game, state);

        Assert.Equal(10 + (int)Math.Ceiling(kael.MaxAp * 0.15), kael.CurrentAp);
        Assert.Equal(100 + (int)Math.Ceiling(kael.EffectiveMaxHp * 0.05), kael.CurrentHp);
        Assert.Equal(10 + (int)Math.Ceiling(juno.MaxAp * 0.15), juno.CurrentAp);
        Assert.Equal(100 + (int)Math.Ceiling(juno.EffectiveMaxHp * 0.05), juno.CurrentHp);
        Assert.Equal(10 + (int)Math.Ceiling(nyssa.MaxAp * 0.20), nyssa.CurrentAp);
        Assert.Equal(100 + (int)Math.Ceiling(nyssa.EffectiveMaxHp * 0.05), nyssa.CurrentHp);
    }

    [Fact]
    public void PassiveReserveAssists_TriggerAutomaticallyForBackRowAllies()
    {
        // 1) Torin Shadow Snap (on Weak hit) + Juno Covering Salvo (on >=2-step Elemental Combo) + Nyssa Spore Mend (Phase 3)
        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_boss_swarm");

        // Starting Front: Kael (S0), Brenna (S1), Lyra (S2); Starting Back: Torin (S3), Juno (S4), Nyssa (S5)
        // Inflict a cleansable debuff on Kael (Front) and wound him so Nyssa's Spore Mend triggers in Phase 3
        CombatantState kael = CoreTestFixtures.RequireHero(state, "hero_kael");
        kael.CurrentHp = kael.EffectiveMaxHp - 80;
        StatusEngine.ApplyStatus(kael, StatusId.DebuffWeaken, duration: 3, sourceActorId: "test");

        // Fire (Kael Ember Cut) -> Wind (Lyra Gale Needle) = combo_fire_wind (Weak vs Swarmqueen!)
        // Ensure Kael acts before Lyra by giving Kael Haste or higher priority via RoundPriorityBonus
        kael.RoundPriorityBonus = 20;
        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.SkillOrder("skill_kael_ember_cut", 0)).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.SkillOrder("skill_lyra_gale_needle", 0)).Success);

        engine.ExecuteRound(game, state);

        Assert.Contains(game.Telemetry.Entries, e => e.EventType == TelemetryEventType.ReserveAssist && e.SkillId == "assist_torin_shadow_snap");
        Assert.Contains(game.Telemetry.Entries, e => e.EventType == TelemetryEventType.ReserveAssist && e.SkillId == "assist_juno_covering_salvo");
        Assert.Contains(game.Telemetry.Entries, e => e.EventType == TelemetryEventType.ReserveAssist && e.SkillId == "assist_nyssa_spore_mend");
        // Weaken started at 3t -> Spore Mend (-1t) -> Phase 3.6 decrement (-1t) => 1t remaining
        ActiveStatusInstance? weakenAfter = kael.Statuses.FirstOrDefault(s => s.StatusId == StatusId.DebuffWeaken);
        Assert.NotNull(weakenAfter);
        Assert.Equal(1, weakenAfter!.RemainingTurns);

        // 2) Brenna Iron Intercept (lethal Front-Row hit intercepted at 50% dmg) + Lyra Aerie Cheer (<25% HP heal)
        GameState game2 = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine2 = CoreTestFixtures.CreateNeutralEngine();
        CombatState state2 = engine2.StartBattle(game2, "pack_boss_warden");

        // Swap Brenna (S1) and Lyra (S2) to Back Row; Torin (S3) and Juno (S4) to Front Row
        Assert.True(engine2.SwapSlots(state2, 1, 3)); // Torin -> S1, Brenna -> S3
        Assert.True(engine2.SwapSlots(state2, 2, 4)); // Juno -> S2, Lyra -> S4

        // Make Kael sole target via taunt at 1 HP so Warden's slam is lethal -> Brenna intercepts!
        CombatantState kael2 = CoreTestFixtures.RequireHero(state2, "hero_kael");
        CombatantState brenna2 = CoreTestFixtures.RequireHero(state2, "hero_brenna");
        CombatantState torin2 = CoreTestFixtures.RequireHero(state2, "hero_torin");
        CombatantState juno2 = CoreTestFixtures.RequireHero(state2, "hero_juno");
        torin2.CurrentHp = 0;
        juno2.CurrentHp = 0;
        kael2.CurrentHp = 1;
        int brennaHpBefore = brenna2.CurrentHp;

        Assert.True(engine2.QueueFrontOrder(game2, state2, 0, CoreTestFixtures.AttackOrder(0)).Success);
        engine2.ExecuteRound(game2, state2);

        Assert.Contains(game2.Telemetry.Entries, e => e.EventType == TelemetryEventType.ReserveAssist && e.SkillId == "assist_brenna_iron_intercept");
        Assert.True(kael2.IsAlive, "Brenna Iron Intercept must save Kael from lethal damage.");
        Assert.True(brenna2.CurrentHp < brennaHpBefore, "Brenna must absorb 50% of the intercepted lethal hit.");
        // Because Kael survived at <25% MaxHP, Lyra's Aerie Cheer also fires!
        Assert.Contains(game2.Telemetry.Entries, e => e.EventType == TelemetryEventType.ReserveAssist && e.SkillId == "assist_lyra_aerie_cheer");
        Assert.True(kael2.CurrentHp > 1);
    }

    [Fact]
    public void EmergencyBackRowVault_Swaps3to0_PreventsStolenOrder_AndRattledPersistsOneFullFrontRowRound()
    {
        // Regression test verifying BOTH #65/#67 critical fixes live in CombatEngine:
        // 1) Vaulted Back-Row hero NEVER executes dead Front-Row hero's queued skill or loses AP.
        // 2) status_rattled persists through the vaulted heroes' full first Front-Row round, then expires cleanly.
        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_boss_duelist");

        CombatantState kael = CoreTestFixtures.RequireHero(state, "hero_kael");     // S0
        CombatantState brenna = CoreTestFixtures.RequireHero(state, "hero_brenna"); // S1
        CombatantState lyra = CoreTestFixtures.RequireHero(state, "hero_lyra");     // S2
        CombatantState torin = CoreTestFixtures.RequireHero(state, "hero_torin");   // S3
        CombatantState juno = CoreTestFixtures.RequireHero(state, "hero_juno");     // S4
        CombatantState nyssa = CoreTestFixtures.RequireHero(state, "hero_nyssa");   // S5

        // Set Kael & Brenna already KO'd, Lyra at 1 HP slower than Arbiter (AGL 36) so Arbiter kills Lyra BEFORE Lyra acts
        kael.CurrentHp = 0;
        brenna.CurrentHp = 0;
        lyra.CurrentHp = 1;
        // Lyra EffAGL = 32 < Arbiter EffAGL = 36, so Arbiter acts before Lyra in Round 1!
        int nyssaApBefore = nyssa.CurrentAp;

        // Lyra queues skill_lyra_windchime_rally (9 AP) in Slot 2
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.SkillOrder("skill_lyra_windchime_rally", 0)).Success);

        RoundExecutionResult round1 = engine.ExecuteRound(game, state);

        Assert.True(round1.EmergencyVaultTriggered);
        Assert.Equal(CombatOutcome.Ongoing, round1.Outcome);

        // Exact slot swap: 3<->0 (Torin->0), 4<->1 (Juno->1), 5<->2 (Nyssa->2)
        Assert.Equal("hero_torin", FormationRules.GetHeroAtSlot(state, 0)!.Id);
        Assert.Equal("hero_juno", FormationRules.GetHeroAtSlot(state, 1)!.Id);
        Assert.Equal("hero_nyssa", FormationRules.GetHeroAtSlot(state, 2)!.Id);
        Assert.Equal("hero_kael", FormationRules.GetHeroAtSlot(state, 3)!.Id);
        Assert.Equal("hero_brenna", FormationRules.GetHeroAtSlot(state, 4)!.Id);
        Assert.Equal("hero_lyra", FormationRules.GetHeroAtSlot(state, 5)!.Id);

        // Critical check 1: Nyssa did NOT steal dead Lyra's Windchime Rally or lose 9 AP!
        Assert.Equal(nyssaApBefore, nyssa.CurrentAp);
        Assert.DoesNotContain(state.RoundLog, entry =>
            entry.RoundNumber == 1 && entry.ActorId == "hero_nyssa" && entry.ActionName.Contains("Windchime", StringComparison.OrdinalIgnoreCase));

        // Critical check 2: status_rattled survived Phase 3.6 of Round 1 so vaulted heroes start Round 2 Rattled!
        Assert.True(torin.HasStatus(StatusId.StatusRattled));
        Assert.True(juno.HasStatus(StatusId.StatusRattled));
        Assert.True(nyssa.HasStatus(StatusId.StatusRattled));

        // Verify Rattled penalizes DEF * 0.75 and AGL * 0.75 during Round 2
        StatusStatMultipliers rattledMults = StatusEngine.GetStatMultipliers(torin);
        Assert.Equal(0.75, rattledMults.RattledDefMult, precision: 6);
        Assert.Equal(0.75, rattledMults.StatusAglMult, precision: 6);

        // Execute Round 2 (vaulted heroes' first full Front-Row round) -> Rattled expires at end of Round 2!
        CoreTestFixtures.QueueAllLivingFrontGuard(engine, game, state);
        RoundExecutionResult round2 = engine.ExecuteRound(game, state);

        Assert.Equal(CombatOutcome.Ongoing, round2.Outcome);
        Assert.False(torin.HasStatus(StatusId.StatusRattled));
        Assert.False(juno.HasStatus(StatusId.StatusRattled));
        Assert.False(nyssa.HasStatus(StatusId.StatusRattled));
    }

    // =========================================================================
    // 3. ALL 5 FORMATIONS, PROPORTIONAL AGGRO, SAFE TAUNT, COUNTER & WEIGHT
    // =========================================================================

    [Fact]
    public void All5Formations_Modifiers_RelayDeadAndMergedS0Guard_SanctumHealAndVentCap()
    {
        // Standard, Vanguard, Bulwark, Relay, Sanctum modifiers
        Assert.Equal((33, 33, 33), FormationRules.GetAggroWeights(FormationType.Standard));
        Assert.Equal((55, 25, 20), FormationRules.GetAggroWeights(FormationType.Vanguard));
        Assert.Equal((33, 33, 33), FormationRules.GetAggroWeights(FormationType.Bulwark));
        Assert.Equal((33, 33, 33), FormationRules.GetAggroWeights(FormationType.Relay));
        Assert.Equal((45, 40, 15), FormationRules.GetAggroWeights(FormationType.Sanctum));

        FormationSlotModifiers vanguard0 = FormationRules.GetSlotModifiers(FormationType.Vanguard, 0, isFrontRow: true);
        Assert.Equal(1.40, vanguard0.PwrMult);
        Assert.Equal(2.00, vanguard0.CounterRateMult);
        Assert.Equal(0.85, vanguard0.DefMult);

        FormationSlotModifiers bulwark1 = FormationRules.GetSlotModifiers(FormationType.Bulwark, 1, isFrontRow: true);
        Assert.Equal(1.25, bulwark1.DefMult);
        Assert.Equal(1.25, bulwark1.MdefMult);
        Assert.Equal(0.80, bulwark1.AglMult);

        FormationSlotModifiers relay2 = FormationRules.GetSlotModifiers(FormationType.Relay, 2, isFrontRow: true);
        Assert.Equal(0.60, relay2.DefMult);
        Assert.Equal(0.60, relay2.MdefMult);

        FormationSlotModifiers sanctum2 = FormationRules.GetSlotModifiers(FormationType.Sanctum, 2, isFrontRow: true);
        Assert.Equal(1.35, sanctum2.IntMult);
        Assert.Equal(1.35, sanctum2.HealPowerMult);

        // Relay S0 AGL inheritance + Dead S0 & Merged S0 guards
        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");

        // Move Torin (EffAGL 42) into Slot 0, Brenna (EffAGL 11) stays in Slot 1, Lyra (EffAGL 32) in Slot 2
        Assert.True(engine.SwapSlots(state, 0, 3));
        Assert.True(engine.SwitchFormation(game, state, FormationType.Relay));

        CombatantState torin = FormationRules.GetHeroAtSlot(state, 0)!;
        CombatantState brenna = FormationRules.GetHeroAtSlot(state, 1)!;
        CombatantState lyra = FormationRules.GetHeroAtSlot(state, 2)!;

        Assert.Equal(42, ExTurnCalculator.ComputeCombatEffectiveAgl(torin, state));
        Assert.Equal(42, ExTurnCalculator.ComputeCombatEffectiveAgl(brenna, state));
        Assert.Equal(42, ExTurnCalculator.ComputeCombatEffectiveAgl(lyra, state));

        // Dead S0 guard -> S1 & S2 revert immediately to OwnEffAGL (11 and 32)
        torin.CurrentHp = 0;
        Assert.Equal(11, ExTurnCalculator.ComputeCombatEffectiveAgl(brenna, state));
        Assert.Equal(32, ExTurnCalculator.ComputeCombatEffectiveAgl(lyra, state));

        // Merged S0 guard -> S1 & S2 ALSO revert immediately to OwnEffAGL!
        torin.CurrentHp = torin.EffectiveMaxHp;
        torin.IsMerged = true;
        Assert.Equal(11, ExTurnCalculator.ComputeCombatEffectiveAgl(brenna, state));
        Assert.Equal(32, ExTurnCalculator.ComputeCombatEffectiveAgl(lyra, state));
        torin.IsMerged = false;

        // Sanctum S2 1.35x heal on % MaxHP skill vs 1.00x on Back-Row Reserve Vent
        GameState gameSanctum = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engineSanctum = CoreTestFixtures.CreateNeutralEngine();
        CombatState stateSanctum = engineSanctum.StartBattle(gameSanctum, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");
        Assert.True(engineSanctum.SwitchFormation(gameSanctum, stateSanctum, FormationType.Sanctum));

        // Lyra is in Front Slot 2: skill_lyra_windchime_rally heals 22% MaxHP * 1.35 in Sanctum S2
        CombatantState kaelS = CoreTestFixtures.RequireHero(stateSanctum, "hero_kael");
        kaelS.CurrentHp = 100;
        int expectedSanctumHeal = (int)Math.Round(kaelS.EffectiveMaxHp * 0.22 * 1.35, MidpointRounding.AwayFromZero);

        Assert.True(engineSanctum.QueueFrontOrder(gameSanctum, stateSanctum, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engineSanctum.QueueFrontOrder(gameSanctum, stateSanctum, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engineSanctum.QueueFrontOrder(gameSanctum, stateSanctum, 2, CoreTestFixtures.SkillOrder("skill_lyra_windchime_rally", 0)).Success);
        engineSanctum.ExecuteRound(gameSanctum, stateSanctum);

        Assert.Equal(100 + expectedSanctumHeal, kaelS.CurrentHp);

        // Now verify Back-Row Reserve Vent (vent_nyssa_root_grounding, 18% MaxHP) uses 1.00x (NOT 1.35x!) even in Sanctum
        stateSanctum.ActiveStrain = 40;
        kaelS.CurrentHp = 100;
        int expectedVentHeal = (int)Math.Round(kaelS.EffectiveMaxHp * 0.18 * 1.00, MidpointRounding.AwayFromZero);

        Assert.True(engineSanctum.QueueReserveVent(gameSanctum, stateSanctum, "hero_nyssa", "vent_nyssa_root_grounding").Success);
        CoreTestFixtures.QueueAllLivingFrontGuard(engineSanctum, gameSanctum, stateSanctum);
        engineSanctum.ExecuteRound(gameSanctum, stateSanctum);

        Assert.Equal(100 + expectedVentHeal, kaelS.CurrentHp);
        Assert.Equal(1.00, FormationRules.GetHealPowerMultiplier(FormationType.Sanctum, CoreTestFixtures.RequireHero(stateSanctum, "hero_lyra"), isReserveVentOrAssist: true));
    }

    [Fact]
    public void Formations_VanguardCounterAndBastionCounter_ProportionalAggro_SafeTaunt_AndWeightMath()
    {
        // 1) Equipment Weight & EffAGL worked examples (§2.1)
        GameState game = CoreTestFixtures.CreateDefaultGame();
        HeroRuntimeState brennaRt = game.Party.GetHero("hero_brenna")!;
        HeroRuntimeState torinRt = game.Party.GetHero("hero_torin")!;

        Assert.Equal(11, HeroStatCalculator.ComputeEffectiveAgl(CoreTestFixtures.Database, game, brennaRt));
        game.Party.EquippedAccessories["hero_brenna"] = "acc_featherweight_harness";
        Assert.Equal(19, HeroStatCalculator.ComputeEffectiveAgl(CoreTestFixtures.Database, game, brennaRt));
        Assert.Equal(42, HeroStatCalculator.ComputeEffectiveAgl(CoreTestFixtures.Database, game, torinRt));

        // 2) Proportional KO Aggro Retargeting + Safe buff_taunt (75%/25%, sole survivor, all-taunt)
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "counter_tester");
        Assert.True(engine.SwitchFormation(game, state, FormationType.Vanguard)); // [55, 25, 20]

        CombatantState s0 = FormationRules.GetHeroAtSlot(state, 0)!;
        CombatantState s1 = FormationRules.GetHeroAtSlot(state, 1)!;
        CombatantState s2 = FormationRules.GetHeroAtSlot(state, 2)!;

        // Kill S0 -> remaining [25, 20] redistribute proportionally: 25/45 and 20/45 (never hitting Back Row!)
        s0.CurrentHp = 0;
        IReadOnlyList<AggroTargetWeight> afterS0Ko = FormationRules.GetAggroProbabilities(FormationType.Vanguard, state.Heroes);
        Assert.Equal(2, afterS0Ko.Count);
        Assert.Equal(25.0 / 45.0, afterS0Ko[0].Probability, precision: 6);
        Assert.Equal(20.0 / 45.0, afterS0Ko[1].Probability, precision: 6);

        // Revive S0 and apply buff_taunt to S1 -> S1 gets 0.75, S0 gets 0.25*(55/75), S2 gets 0.25*(20/75)
        s0.CurrentHp = s0.EffectiveMaxHp;
        StatusEngine.ApplyStatus(s1, StatusId.BuffTaunt, duration: 2);
        IReadOnlyList<AggroTargetWeight> tauntProbs = FormationRules.GetAggroProbabilities(FormationType.Vanguard, state.Heroes);
        Assert.Equal(0.25 * (55.0 / 75.0), tauntProbs[0].Probability, precision: 6);
        Assert.Equal(0.75, tauntProbs[1].Probability, precision: 6);
        Assert.Equal(0.25 * (20.0 / 75.0), tauntProbs[2].Probability, precision: 6);

        // All 3 Front taunt -> safe fallback to proportional weights [0.55, 0.25, 0.20]
        StatusEngine.ApplyStatus(s0, StatusId.BuffTaunt, duration: 2);
        StatusEngine.ApplyStatus(s2, StatusId.BuffTaunt, duration: 2);
        IReadOnlyList<AggroTargetWeight> allTauntProbs = FormationRules.GetAggroProbabilities(FormationType.Vanguard, state.Heroes);
        Assert.Equal(0.55, allTauntProbs[0].Probability, precision: 6);
        Assert.Equal(0.25, allTauntProbs[1].Probability, precision: 6);
        Assert.Equal(0.20, allTauntProbs[2].Probability, precision: 6);

        // Sole survivor with taunt -> 100% probability (no divide-by-zero!)
        s1.CurrentHp = 0;
        s2.CurrentHp = 0;
        IReadOnlyList<AggroTargetWeight> soleProbs = FormationRules.GetAggroProbabilities(FormationType.Vanguard, state.Heroes);
        Assert.Single(soleProbs);
        Assert.Equal(1.0, soleProbs[0].Probability, precision: 6);

        // 3) Vanguard S0 doubled Counter Rate (Brenna 0.25 * 2.0 = 0.50) & buff_bastion_counter (1.00 auto-Crit)
        GameState gCounter = CoreTestFixtures.CreateDefaultGame();
        CombatEngine lowRngEngine = CoreTestFixtures.CreateNeutralEngine(fixedRngValue: 0.10);
        CombatState sCounter = lowRngEngine.StartBattle(gCounter, "pack_haven_golem", practiceGolemModeOverride: "counter_tester");
        Assert.True(lowRngEngine.SwapSlots(sCounter, 0, 1)); // Brenna into Vanguard S0
        Assert.True(lowRngEngine.SwitchFormation(gCounter, sCounter, FormationType.Vanguard));

        CombatantState brennaS0 = FormationRules.GetHeroAtSlot(sCounter, 0)!;
        Assert.Equal(0.50, FormationRules.ComputeEffectiveCounterRate(brennaS0, FormationType.Vanguard), precision: 6);

        StatusEngine.ApplyStatus(brennaS0, StatusId.BuffBastionCounter, duration: 2);
        Assert.Equal(1.00, FormationRules.ComputeEffectiveCounterRate(brennaS0, FormationType.Vanguard), precision: 6);

        CoreTestFixtures.QueueAllLivingFrontGuard(lowRngEngine, gCounter, sCounter);
        lowRngEngine.ExecuteRound(gCounter, sCounter);

        Assert.Contains(gCounter.Telemetry.Entries, e => e.EventType == TelemetryEventType.Counter && e.ActorId == "hero_brenna");
        Assert.Contains(sCounter.RoundLog, l => l.ActorId == "hero_brenna" && l.ActionName == "Counter Attack" && l.IsCrit);
    }

    // =========================================================================
    // 4. INITIATIVE RIBBON, CHAIN PREVIEW, 6-TIER COMBO PRECEDENCE & CAP 2.00
    // =========================================================================

    [Fact]
    public void ComboResolver_6TierPrecedence_ChainPreview_AndComboMultCap200()
    {
        BalanceDatabase db = CoreTestFixtures.Database;

        // ComboMult exact formula & strict cap 2.00
        Assert.Equal(1.00, ComboResolver.ComputeComboMultiplier(0, 0.10, 0.10, 0.10, 0.10), precision: 6);
        Assert.Equal(1.10, ComboResolver.ComputeComboMultiplier(1), precision: 6);
        Assert.Equal(1.50, ComboResolver.ComputeComboMultiplier(1, 0.10, 0.10, 0.10, 0.10), precision: 6);
        Assert.Equal(1.50, ComboResolver.ComputeComboMultiplier(10), precision: 6);
        Assert.Equal(1.90, ComboResolver.ComputeComboMultiplier(5, 0.10, 0.10, 0.10, 0.10), precision: 6);
        Assert.Equal(2.00, ComboResolver.ComputeComboMultiplier(5, 0.30, 0.30, 0.30, 0.30), precision: 6);

        // Multi-hit remainder split preserves exact sum
        int[] split = ComboResolver.SplitDamageAcrossHits(103, 4);
        Assert.Equal([25, 25, 25, 28], split);
        Assert.Equal(103, split.Sum());

        // Clockwise wheel check: Fire -> Wind -> Water -> Earth -> Fire
        Assert.Equal(ElementType.Wind, ComboResolver.GetNextClockwiseElement(ElementType.Fire));
        Assert.Equal(ElementType.Water, ComboResolver.GetNextClockwiseElement(ElementType.Wind));
        Assert.Equal(ElementType.Earth, ComboResolver.GetNextClockwiseElement(ElementType.Water));
        Assert.Equal(ElementType.Fire, ComboResolver.GetNextClockwiseElement(ElementType.Earth));

        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");

        CombatantState kael = CoreTestFixtures.RequireHero(state, "hero_kael");
        CombatantState brenna = CoreTestFixtures.RequireHero(state, "hero_brenna");
        CombatantState lyra = CoreTestFixtures.RequireHero(state, "hero_lyra");
        CombatantState juno = CoreTestFixtures.RequireHero(state, "hero_juno");
        CombatantState torin = CoreTestFixtures.RequireHero(state, "hero_torin");
        CombatantState nyssa = CoreTestFixtures.RequireHero(state, "hero_nyssa");

        // --- TIER 1: Catastrophe (3-step Fire -> Wind -> Tide Dragon Water => catastrophe_skybreak) ---
        var catChain = new ComboChainContext();
        DragonTransformState tideDragon = new() { IsActive = true, ResolvedElement = ElementType.Water };
        kael.IsDragon = true;
        ComboResolver.ResolveAndAdvanceChain(catChain, juno, CoreTestFixtures.SkillOrder("skill_juno_spark_shot"), db.Skills["skill_juno_spark_shot"], tideDragon, db);
        ComboStepResolution fwStep = ComboResolver.ResolveAndAdvanceChain(catChain, lyra, CoreTestFixtures.SkillOrder("skill_lyra_gale_needle"), db.Skills["skill_lyra_gale_needle"], tideDragon, db);
        Assert.Equal(ComboResolutionType.DirectionalFusion, fwStep.ResolutionType);
        Assert.Equal("combo_fire_wind", fwStep.ComboId);
        Assert.True(fwStep.UseMaxAtkOrInt);

        ComboStepResolution catStep = ComboResolver.ResolveAndAdvanceChain(catChain, kael, CoreTestFixtures.SkillOrder("skill_drg_breath"), db.Skills["skill_drg_breath"], tideDragon, db);
        Assert.Equal(ComboResolutionType.Catastrophe, catStep.ResolutionType);
        Assert.Equal("catastrophe_skybreak", catStep.ComboId);
        Assert.True(catStep.ReplacesClosingSkill);
        kael.IsDragon = false;

        // Verify all 4 Catastrophe nodes map cleanly
        Assert.Equal("catastrophe_skybreak", ComboResolver.GetCatastropheSkillIdForClosingElement(ElementType.Water, db));
        Assert.Equal("catastrophe_tectonic", ComboResolver.GetCatastropheSkillIdForClosingElement(ElementType.Earth, db));
        Assert.Equal("catastrophe_volcanic", ComboResolver.GetCatastropheSkillIdForClosingElement(ElementType.Fire, db));
        Assert.Equal("catastrophe_supernova", ComboResolver.GetCatastropheSkillIdForClosingElement(ElementType.Wind, db));

        // --- TIER 2: Signature Martial Finisher beats Directional Fusion ---
        // Explicitly verify earth -> skill_juno_flare_buckshot => finisher_magma_salvo (NOT combo_earth_fire!)
        var finChain1 = new ComboChainContext();
        ComboResolver.ResolveAndAdvanceChain(finChain1, brenna, CoreTestFixtures.SkillOrder("skill_brenna_cragbreaker"), db.Skills["skill_brenna_cragbreaker"], null, db);
        ComboStepResolution magmaSalvo = ComboResolver.ResolveAndAdvanceChain(finChain1, juno, CoreTestFixtures.SkillOrder("skill_juno_flare_buckshot"), db.Skills["skill_juno_flare_buckshot"], null, db);
        Assert.Equal(ComboResolutionType.SignatureFinisher, magmaSalvo.ResolutionType);
        Assert.Equal("finisher_magma_salvo", magmaSalvo.ComboId);
        Assert.True(magmaSalvo.ReplacesClosingSkill);

        // Verify other 3 Signature Finishers too
        var finChain2 = new ComboChainContext();
        ComboResolver.ResolveAndAdvanceChain(finChain2, juno, CoreTestFixtures.SkillOrder("skill_juno_spark_shot"), db.Skills["skill_juno_spark_shot"], null, db);
        Assert.Equal("finisher_phoenix_volley", ComboResolver.ResolveAndAdvanceChain(finChain2, torin, CoreTestFixtures.SkillOrder("skill_torin_gale_fang"), db.Skills["skill_torin_gale_fang"], null, db).ComboId);

        var finChain3 = new ComboChainContext();
        ComboResolver.ResolveAndAdvanceChain(finChain3, nyssa, CoreTestFixtures.SkillOrder("skill_nyssa_brook_lash"), db.Skills["skill_nyssa_brook_lash"], null, db);
        Assert.Equal("finisher_mudslide_crush", ComboResolver.ResolveAndAdvanceChain(finChain3, brenna, CoreTestFixtures.SkillOrder("skill_brenna_cragbreaker"), db.Skills["skill_brenna_cragbreaker"], null, db).ComboId);

        var finChain4 = new ComboChainContext();
        ComboResolver.ResolveAndAdvanceChain(finChain4, lyra, CoreTestFixtures.SkillOrder("skill_lyra_gale_needle"), db.Skills["skill_lyra_gale_needle"], null, db);
        Assert.Equal("finisher_zephyr_edge", ComboResolver.ResolveAndAdvanceChain(finChain4, kael, CoreTestFixtures.SkillOrder("skill_kael_azure_crescent"), db.Skills["skill_kael_azure_crescent"], null, db).ComboId);

        // --- TIER 3: Remaining 3 Directional Fusions (Wind->Water, Water->Earth, Earth->Fire) ---
        var wwChain = new ComboChainContext();
        ComboResolver.ResolveAndAdvanceChain(wwChain, lyra, CoreTestFixtures.SkillOrder("skill_lyra_gale_needle"), db.Skills["skill_lyra_gale_needle"], null, db);
        Assert.Equal("combo_wind_water", ComboResolver.ResolveAndAdvanceChain(wwChain, nyssa, CoreTestFixtures.SkillOrder("skill_nyssa_brook_lash"), db.Skills["skill_nyssa_brook_lash"], null, db).ComboId);

        var weChain = new ComboChainContext();
        ComboResolver.ResolveAndAdvanceChain(weChain, nyssa, CoreTestFixtures.SkillOrder("skill_nyssa_brook_lash"), db.Skills["skill_nyssa_brook_lash"], null, db);
        // Use a non-finisher Earth skill (skill_brenna_taunt_slam) so Directional Fusion triggers instead of Finisher
        Assert.Equal("combo_water_earth", ComboResolver.ResolveAndAdvanceChain(weChain, brenna, CoreTestFixtures.SkillOrder("skill_brenna_taunt_slam"), db.Skills["skill_brenna_taunt_slam"], null, db).ComboId);

        var efChain = new ComboChainContext();
        ComboResolver.ResolveAndAdvanceChain(efChain, brenna, CoreTestFixtures.SkillOrder("skill_brenna_taunt_slam"), db.Skills["skill_brenna_taunt_slam"], null, db);
        Assert.Equal("combo_earth_fire", ComboResolver.ResolveAndAdvanceChain(efChain, juno, CoreTestFixtures.SkillOrder("skill_juno_spark_shot"), db.Skills["skill_juno_spark_shot"], null, db).ComboId);

        // --- TIER 4: Radiant & Umbral Resonance Amp ---
        var radChain = new ComboChainContext();
        ComboResolver.ResolveAndAdvanceChain(radChain, kael, CoreTestFixtures.SkillOrder("skill_kael_ember_cut"), db.Skills["skill_kael_ember_cut"], null, db);
        ComboStepResolution radAmp = ComboResolver.ResolveAndAdvanceChain(radChain, lyra, CoreTestFixtures.SkillOrder("skill_lyra_sunburst"), db.Skills["skill_lyra_sunburst"], null, db);
        Assert.Equal(ComboResolutionType.ResonanceAmp, radAmp.ResolutionType);
        Assert.Equal("amp_radiant", radAmp.ComboId);
        Assert.Equal(1.25, radAmp.AmpPowerMult);
        Assert.Equal(1, radAmp.BonusSelfCleanseCount);

        var umbChain = new ComboChainContext();
        ComboResolver.ResolveAndAdvanceChain(umbChain, kael, CoreTestFixtures.SkillOrder("skill_kael_ember_cut"), db.Skills["skill_kael_ember_cut"], null, db);
        ComboStepResolution umbAmp = ComboResolver.ResolveAndAdvanceChain(umbChain, nyssa, CoreTestFixtures.SkillOrder("skill_nyssa_nightshade_spore"), db.Skills["skill_nyssa_nightshade_spore"], null, db);
        Assert.Equal(ComboResolutionType.ResonanceAmp, umbAmp.ResolutionType);
        Assert.Equal("amp_umbral", umbAmp.ComboId);
        Assert.Equal(1.25, umbAmp.AmpPowerMult);
        Assert.Equal(35, umbAmp.BonusDisruptBuildup);

        // --- TIER 5: Buff Broadcast (buff_ward_100 explicitly capped to buff_barrier_50 for 1t!) ---
        var wardBroadcastChain = new ComboChainContext();
        ComboResolver.ResolveAndAdvanceChain(wardBroadcastChain, lyra, CoreTestFixtures.SkillOrder("skill_lyra_aegis_ward"), db.Skills["skill_lyra_aegis_ward"], null, db);
        ComboStepResolution wardBroadcast = ComboResolver.ResolveAndAdvanceChain(wardBroadcastChain, kael, CoreTestFixtures.SkillOrder("skill_codex_hearth_chorus"), db.Skills["skill_codex_hearth_chorus"], null, db);
        Assert.Equal(ComboResolutionType.BuffBroadcast, wardBroadcast.ResolutionType);
        BroadcastBuffOutput wardOut = Assert.Single(wardBroadcast.BroadcastBuffs);
        Assert.Equal(StatusId.BuffWard100, wardOut.SourceStatusId);
        Assert.Equal(StatusId.BuffBarrier50, wardOut.BroadcastStatusId);
        Assert.Equal(1, wardOut.Duration);
        Assert.Equal(TargetScope.FrontAllies, wardOut.TargetScope);

        // --- TIER 6: Multi-Hit Physical Chain ---
        var physChain = new ComboChainContext();
        ComboResolver.ResolveAndAdvanceChain(physChain, kael, CoreTestFixtures.AttackOrder(), null, null, db);
        ComboStepResolution physStep = ComboResolver.ResolveAndAdvanceChain(physChain, brenna, CoreTestFixtures.AttackOrder(), null, null, db);
        Assert.Equal(ComboResolutionType.PhysicalChain, physStep.ResolutionType);
        Assert.Equal("combo_physical_chain", physStep.ComboId);

        // --- Live Phase-0 Initiative Ribbon & Chain Bracket Preview ---
        // Put Kael (EffAGL 26) and Lyra (EffAGL 32) ahead of Golem (EffAGL 18); make Kael faster via RoundPriorityBonus
        kael.RoundPriorityBonus = 20;
        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.SkillOrder("skill_kael_ember_cut", 0)).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.SkillOrder("skill_lyra_gale_needle", 0)).Success);

        RoundInitiativePreview preview = engine.PreviewRound(game, state);
        Assert.Equal(4, preview.Ribbon.Count);
        Assert.Single(preview.ChainBrackets);
        Assert.Equal(ComboResolutionType.DirectionalFusion, preview.ChainBrackets[0].HighestResolutionType);
        Assert.Equal("combo_fire_wind", preview.ChainBrackets[0].OutputComboId);
    }

    // =========================================================================
    // 5. WARD 100 EXACT 0 DMG, BOSS DISRUPT (INCL. WITHER DEW), SPEED EX + CD
    // =========================================================================

    [Fact]
    public void BuffWard100_DealsExactZeroDamage_NeverOne()
    {
        // Unit verification on StatusEngine.ResolvePostBarrierDamage
        var dummy = new CombatantState { Id = "hero_kael", IsPlayer = true, CurrentHp = 290, EffectiveMaxHp = 290 };
        StatusEngine.ApplyStatus(dummy, StatusId.BuffWard100, duration: 1);
        Assert.Equal(1.0, dummy.ActiveBarrierPct);

        (int dmg, int absorb, bool wardBlocked, bool barrierBlocked) =
            StatusEngine.ResolvePostBarrierDamage(dummy, elemMult: 1.50, preBarrierDamage: 9999.0, piercesFlatBarrier: true);
        Assert.Equal(0, dmg);
        Assert.Equal(0, absorb);
        Assert.True(wardBlocked);
        Assert.False(barrierBlocked);

        // Live CombatEngine verification against Boss 2 Aegis-Warden
        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_boss_warden");

        CombatantState kael = CoreTestFixtures.RequireHero(state, "hero_kael");
        CombatantState brenna = CoreTestFixtures.RequireHero(state, "hero_brenna");
        CombatantState lyra = CoreTestFixtures.RequireHero(state, "hero_lyra");
        brenna.CurrentHp = 0;
        // Make Lyra cast Aegis Ward (PriorityOffset +15) onto Kael (sole living target besides Lyra; set Lyra warded too)
        StatusEngine.ApplyStatus(kael, StatusId.BuffTaunt, duration: 2);
        // Set Warden's sole attack to target Kael via sole-target setup: apply Ward to both Kael and Lyra
        StatusEngine.ApplyStatus(lyra, StatusId.BuffWard100, duration: 1);

        int kaelHpBefore = kael.CurrentHp;
        int lyraHpBefore = lyra.CurrentHp;

        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.SkillOrder("skill_lyra_aegis_ward", 0)).Success);
        engine.ExecuteRound(game, state);

        Assert.Equal(kaelHpBefore, kael.CurrentHp);
        Assert.Equal(lyraHpBefore, lyra.CurrentHp);
        Assert.Contains(state.RoundLog, e => e.IsWardBlocked && e.DamageOrHeal == 0);
    }

    [Fact]
    public void BossDisruptMeter_CancelsChargeAndGrantsStaggerExTurn_IncludingSupportWitherDew()
    {
        // Regression test verifying #65/#67: support skill skill_nyssa_wither_dew (+30 Disrupt)
        // triggers Disrupt break, cancels Boss Judgment Charge, logs TelemetryEventType.DisruptBreak,
        // and grants Nyssa an immediate Stagger-Break EX Turn!
        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_boss_duelist");

        // Swap Nyssa (S5) into Front Slot 2
        Assert.True(engine.SwapSlots(state, 2, 5));
        CombatantState nyssa = CoreTestFixtures.RequireHero(state, "hero_nyssa");
        CombatantState arbiter = state.Enemies[0];

        // Put Arbiter into telegraphed Judgment Charge at 75/100 Disrupt so Wither Dew (+30 -> 105 >= 100) breaks it!
        arbiter.IsChargingUltimate = true;
        arbiter.TelegraphedSkillId = "skill_enemy_arbiter_judgment";
        arbiter.DisruptMeter = 75;
        arbiter.DisruptThreshold = 100;
        // Make Nyssa act before Arbiter
        nyssa.RoundPriorityBonus = 30;

        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.SkillOrder("skill_nyssa_wither_dew", 0)).Success);

        RoundExecutionResult round = engine.ExecuteRound(game, state);

        Assert.False(arbiter.IsChargingUltimate, "Disrupt break must cancel Judgment Charge.");
        Assert.Null(arbiter.TelegraphedSkillId);
        Assert.Equal(0, arbiter.DisruptMeter);
        Assert.Equal(125, arbiter.DisruptThreshold); // Raised 100 -> 125 (max 150)
        Assert.Contains("hero_nyssa", round.ExTurnActors);
        Assert.Equal(1, nyssa.ExCooldownRounds); // 1-round cooldown applied & preserved past Round 1 Phase 3.6
        Assert.Contains(game.Telemetry.Entries, e => e.EventType == TelemetryEventType.DisruptBreak && e.ActorId == "hero_nyssa");
        Assert.Contains(game.Telemetry.Entries, e => e.EventType == TelemetryEventType.ExTurn && e.ActorId == "hero_nyssa");
    }

    [Fact]
    public void SpeedExTurn_ThresholdAndOneRoundCooldown_PreventsConsecutiveRoundLoops()
    {
        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        // Practice Golem AGL = 18 -> 1.75 * 18 = 31.5. Torin EffAGL = 42 >= 31.5 && 42 >= 18!
        CombatState state = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");

        // Swap Torin (S3) to Front Slot 0
        Assert.True(engine.SwapSlots(state, 0, 3));
        CombatantState torin = CoreTestFixtures.RequireHero(state, "hero_torin");

        // Round 1: Torin earns Speed EX Turn and goes on 1-round cooldown
        CoreTestFixtures.QueueAllLivingFrontGuard(engine, game, state);
        RoundExecutionResult r1 = engine.ExecuteRound(game, state);
        Assert.Contains("hero_torin", r1.ExTurnActors);
        Assert.Equal(1, torin.ExCooldownRounds);

        // Round 2: Torin is on cooldown -> CANNOT earn Speed EX Turn; cooldown decrements to 0 at end of Round 2
        CoreTestFixtures.QueueAllLivingFrontGuard(engine, game, state);
        RoundExecutionResult r2 = engine.ExecuteRound(game, state);
        Assert.DoesNotContain("hero_torin", r2.ExTurnActors);
        Assert.Equal(0, torin.ExCooldownRounds);

        // Round 3: Cooldown cleared -> Torin earns Speed EX Turn again!
        CoreTestFixtures.QueueAllLivingFrontGuard(engine, game, state);
        RoundExecutionResult r3 = engine.ExecuteRound(game, state);
        Assert.Contains("hero_torin", r3.ExTurnActors);
        Assert.Equal(1, torin.ExCooldownRounds);
    }

    // =========================================================================
    // 6. ALL 3 CONTRASTING BOSS ARCHETYPES & PRACTICE GOLEM MODES
    // =========================================================================

    [Fact]
    public void Boss1_MireBroodmother_WaterHealsMitesAndFireWindComboDetonatesSporeCloud()
    {
        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_boss_swarm");

        Assert.Equal(3, state.Enemies.Count); // Broodmother + 2 spore mites
        CombatantState broodmother = state.Enemies[0];
        CombatantState mite1 = state.Enemies[1];
        CombatantState mite2 = state.Enemies[2];

        // Wound both mites and hit with Water (Nyssa Brook Lash) -> heals mites by +120 HP
        Assert.True(engine.SwapSlots(state, 1, 5)); // Nyssa -> S1
        mite1.CurrentHp = 100;
        mite2.CurrentHp = 100;

        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.SkillOrder("skill_nyssa_brook_lash", 0)).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.GuardOrder()).Success);
        engine.ExecuteRound(game, state);

        Assert.Equal(220, mite1.CurrentHp);
        Assert.Equal(220, mite2.CurrentHp);

        // Now trigger Fire->Wind combo (combo_fire_wind) -> detonates Spore Cloud for +250 bonus AoE dmg & strips shield!
        StatusEngine.ApplyStatus(broodmother, StatusId.BuffAegis, duration: 2);
        broodmother.FlatBarrierValue = 50;
        CombatantState kael = CoreTestFixtures.RequireHero(state, "hero_kael");
        kael.RoundPriorityBonus = 25;

        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.SkillOrder("skill_kael_ember_cut", 0)).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.SkillOrder("skill_lyra_gale_needle", 0)).Success);

        int hpBeforeCombo = broodmother.CurrentHp;
        RoundExecutionResult r2 = engine.ExecuteRound(game, state);

        Assert.Contains(r2.CombosTriggered, c => c.ComboId == "combo_fire_wind");
        Assert.Contains(state.RoundLog, l => l.ActionName == "Spore Cloud Detonation" && l.DamageOrHeal == 250);
        Assert.Equal(0, broodmother.FlatBarrierValue);
        Assert.False(broodmother.HasStatus(StatusId.BuffAegis));
        Assert.True(broodmother.CurrentHp < hpBeforeCombo - 250);
    }

    [Fact]
    public void Boss2_AegisWarden_FlatBarrier95To130_BlocksLightHitsAndYieldsToPierce()
    {
        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_boss_warden");

        CombatantState warden = state.Enemies[0];
        Assert.Equal(95, warden.FlatBarrierValue);

        // Light non-piercing resisted attack (Lyra basic attack against DEF 46) is blocked (<95 -> 0 dmg)
        int hpBeforeLight = warden.CurrentHp;
        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.AttackOrder(0)).Success);
        engine.ExecuteRound(game, state);

        Assert.Equal(hpBeforeLight, warden.CurrentHp);
        Assert.Contains(state.RoundLog, l => l.ActorId == "hero_lyra" && l.IsBarrierBlocked && l.DamageOrHeal == 0);

        // Brenna's Tectonic Rend (pierces_flat_barrier = true, Earth Weak 1.5x) pierces cleanly!
        state.ActiveStrain = 40;
        int hpBeforeRend = warden.CurrentHp;
        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.KithArtOrder("kith_brenna_tectonic_rend", 0)).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.GuardOrder()).Success);
        engine.ExecuteRound(game, state);
        Assert.True(warden.CurrentHp < hpBeforeRend);

        // Dropping Warden <= 50% HP transitions to Phase 2 and escalates Flat Barrier 95 -> 130!
        warden.CurrentHp = warden.EffectiveMaxHp / 2;
        BossPhaseTransition phase2 = EnemyAi.EvaluateBossPhaseTransition(warden, CoreTestFixtures.Database.Enemies["boss_aegis_warden"]);
        Assert.True(phase2.Transitioned);
        Assert.Equal(1, phase2.NewPhaseIndex);
        Assert.Equal(130, phase2.NewFlatBarrierValue);
        Assert.Equal(130, warden.FlatBarrierValue);
    }

    [Fact]
    public void Boss3_HollowArbiter_3rdTurnJudgmentCharge_Boss2TurnDebuffsAndCappedDot()
    {
        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_boss_duelist");

        CombatantState arbiter = state.Enemies[0];
        EnemyDefinition arbiterDef = CoreTestFixtures.Database.Enemies["boss_hollow_arbiter"];
        Assert.Equal([0.66, 0.33], arbiterDef.PhasePips);

        // Stat debuffs on bosses last strictly 2 turns (vs 3 turns on normal enemies)
        StatusApplicationResult bossSlow = StatusEngine.ApplyStatus(arbiter, StatusId.DebuffSlow, duration: 3);
        Assert.Equal(2, bossSlow.ResultingDuration);

        // Boss DoTs deal 3% MaxHP capped at 120 dmg (2650 * 0.03 = 79.5 -> 80 <= 120; verify cap on high-HP boss too)
        StatusEngine.ApplyStatus(arbiter, StatusId.DotBurn, duration: 3);
        IReadOnlyList<DotTickResult> ticks = StatusEngine.TickDoTs(arbiter);
        Assert.Single(ticks);
        Assert.Equal((int)Math.Round(arbiter.EffectiveMaxHp * 0.03, MidpointRounding.AwayFromZero), ticks[0].DamageDealt);

        var megaBoss = new CombatantState { Id = "mega", IsBoss = true, EffectiveMaxHp = 10000, MaxHp = 10000, CurrentHp = 10000 };
        StatusEngine.ApplyStatus(megaBoss, StatusId.DotPoison, duration: 3);
        Assert.Equal(120, StatusEngine.TickDoTs(megaBoss)[0].DamageDealt);

        // Remove temporary statuses before testing 3rd-turn Judgment Charge AI
        StatusEngine.RemoveStatus(arbiter, StatusId.DebuffSlow);
        StatusEngine.RemoveStatus(arbiter, StatusId.DotBurn);
        arbiter.CurrentHp = arbiter.EffectiveMaxHp;

        var rng = new NeutralDeterministicRng();
        EnemyAiDecision t1 = EnemyAi.DecideAction(arbiter, state, CoreTestFixtures.Database, rng);
        EnemyAiDecision t2 = EnemyAi.DecideAction(arbiter, state, CoreTestFixtures.Database, rng);
        EnemyAiDecision t3 = EnemyAi.DecideAction(arbiter, state, CoreTestFixtures.Database, rng);

        Assert.False(t1.StartsTelegraphCharge);
        Assert.False(t2.StartsTelegraphCharge);
        Assert.True(t3.StartsTelegraphCharge);
        Assert.Equal("skill_enemy_arbiter_charge", t3.SkillId);
        Assert.Equal("skill_enemy_arbiter_judgment", t3.TelegraphedReleaseSkillId);
    }

    [Fact]
    public void PracticeGolem_AllModes_AutoHealsAndCapsDamageAtOneHp()
    {
        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();

        // 1) flat_barrier_100 mode
        CombatState barrierState = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "flat_barrier_100");
        CombatantState golem = barrierState.Enemies[0];
        Assert.Equal(100, golem.FlatBarrierValue);

        // Make Kael have 2 HP so Golem tap deals max 1 HP and never kills party
        CombatantState kael = CoreTestFixtures.RequireHero(barrierState, "hero_kael");
        kael.CurrentHp = 2;
        Assert.True(engine.QueueFrontOrder(game, barrierState, 0, CoreTestFixtures.SkillOrder("skill_kael_azure_crescent", 0)).Success);
        Assert.True(engine.QueueFrontOrder(game, barrierState, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, barrierState, 2, CoreTestFixtures.GuardOrder()).Success);
        engine.ExecuteRound(game, barrierState);

        Assert.Equal(9999, golem.CurrentHp); // Auto-healed at end of round
        Assert.True(kael.CurrentHp >= 1);    // Never kills party

        // 2) disrupt_test mode charges every 2nd turn
        CombatState disruptState = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "disrupt_test");
        CombatantState dGolem = disruptState.Enemies[0];
        var rng = new NeutralDeterministicRng();
        EnemyAiDecision dt1 = EnemyAi.DecideAction(dGolem, disruptState, CoreTestFixtures.Database, rng, "disrupt_test");
        EnemyAiDecision dt2 = EnemyAi.DecideAction(dGolem, disruptState, CoreTestFixtures.Database, rng, "disrupt_test");
        Assert.False(dt1.StartsTelegraphCharge);
        Assert.True(dt2.StartsTelegraphCharge);

        // 3) passive_dummy mode passes turn
        CombatState passiveState = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");
        EnemyAiDecision pt1 = EnemyAi.DecideAction(passiveState.Enemies[0], passiveState, CoreTestFixtures.Database, rng, "passive_dummy");
        Assert.True(pt1.IsPassTurn);
    }

    [Fact]
    public void DeterministicRng_SplitMix64ReplayAndStateRestore_AndNeutralStub()
    {
        var rngA = new SplitMix64Rng(0xCAFEBABE12345678UL);
        var rngB = new SplitMix64Rng(0xCAFEBABE12345678UL);

        for (int i = 0; i < 16; i++)
        {
            Assert.Equal(rngA.NextDouble(), rngB.NextDouble());
            Assert.Equal(rngA.NextInt(10, 50), rngB.NextInt(10, 50));
        }

        ulong savedState = rngA.State;
        double expectedNext = rngA.NextDouble();
        int expectedInt = rngA.NextInt(0, 100);

        rngB.RestoreState(savedState);
        Assert.Equal(expectedNext, rngB.NextDouble());
        Assert.Equal(expectedInt, rngB.NextInt(0, 100));

        var neutral = new NeutralDeterministicRng(0.5);
        Assert.Equal(0.5, neutral.NextDouble());
        Assert.Equal(1.00, 0.95 + 0.10 * neutral.NextDouble(), precision: 12);
    }

    [Fact]
    public void KaelBackRowPassiveAssist_EmberGuard_BoostsFrontKithArtAndGrantsBonusApRegen()
    {
        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");

        // Swap Kael (S0) into Back Slot 3; Torin moves to Front Slot 0
        Assert.True(engine.SwapSlots(state, 0, 3));
        CombatantState kael = CoreTestFixtures.RequireHero(state, "hero_kael");
        kael.CurrentAp = 10;
        state.ActiveStrain = 30;

        // Torin fires Front-Row Kith Art -> triggers Kael's Back-Row assist_kael_ember_guard (+10% Kith dmg + +5% AP!)
        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.KithArtOrder("kith_torin_gale_rend", 0)).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.GuardOrder()).Success);
        engine.ExecuteRound(game, state);

        Assert.Contains(game.Telemetry.Entries, e =>
            e.EventType == TelemetryEventType.ReserveAssist && e.SkillId == "assist_kael_ember_guard");
        // Kael gets +ceil(75 * 0.05) = +4 from Ember Guard PLUS +ceil(75 * 0.15) = +12 from Phase 3 Back-Row CP regen = 26 AP!
        Assert.Equal(10 + (int)Math.Ceiling(kael.MaxAp * 0.05) + (int)Math.Ceiling(kael.MaxAp * 0.15), kael.CurrentAp);
    }

    [Fact]
    public void BattleVictory_GrantsUniversal6WayExp_EfficiencyPartyXpBank_AndKoExhaustionOnZeroHp()
    {
        // 1) Efficiency Victory: <= ParRounds (2), 0 active KOs, >= 1 Combo Chain -> +25% BaseExp into PartyXpBank!
        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_valley_weak"); // BaseExp = 80, ParRounds = 2
        state.Enemies[0].CurrentHp = 1;
        state.Enemies[1].CurrentHp = 1;

        CombatantState kael = CoreTestFixtures.RequireHero(state, "hero_kael");
        kael.RoundPriorityBonus = 25;
        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.SkillOrder("skill_kael_ember_cut", 0)).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.SkillOrder("skill_lyra_gale_needle", 1)).Success);

        RoundExecutionResult win = engine.ExecuteRound(game, state);
        Assert.Equal(CombatOutcome.Victory, win.Outcome);
        Assert.NotNull(win.BattleEnd);
        Assert.True(win.BattleEnd!.EarnedEfficiencyBonus);
        Assert.Equal(80, win.BattleEnd.BaseExpPerHero);
        Assert.Equal((int)Math.Ceiling(80 * 0.25), win.BattleEnd.PartyXpBankAdded);
        Assert.Equal(20, game.PartyXpBank);
        Assert.All(game.Party.Heroes, h => Assert.Equal(80, h.Exp));

        // 2) Ending battle with a hero at 0 HP adds +1 KO Exhaustion stack and disqualifies Efficiency Bonus
        GameState gameKo = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engineKo = CoreTestFixtures.CreateNeutralEngine();
        CombatState stateKo = engineKo.StartBattle(gameKo, "pack_valley_weak");
        CoreTestFixtures.RequireHero(stateKo, "hero_brenna").CurrentHp = 0;
        stateKo.Enemies[0].CurrentHp = 1;
        stateKo.Enemies[1].CurrentHp = 1;

        CombatantState kaelKo = CoreTestFixtures.RequireHero(stateKo, "hero_kael");
        kaelKo.RoundPriorityBonus = 25;
        Assert.True(engineKo.QueueFrontOrder(gameKo, stateKo, 0, CoreTestFixtures.SkillOrder("skill_kael_ember_cut", 0)).Success);
        Assert.True(engineKo.QueueFrontOrder(gameKo, stateKo, 2, CoreTestFixtures.SkillOrder("skill_lyra_gale_needle", 1)).Success);

        RoundExecutionResult koWin = engineKo.ExecuteRound(gameKo, stateKo);
        Assert.Equal(CombatOutcome.Victory, koWin.Outcome);
        Assert.False(koWin.BattleEnd!.EarnedEfficiencyBonus);
        Assert.Equal(0, gameKo.PartyXpBank);
        Assert.Contains("hero_brenna", koWin.BattleEnd.ExhaustedHeroIds);
        Assert.Equal(1, gameKo.Party.GetHero("hero_brenna")!.ExhaustionStacks);
    }

    [Fact]
    public void MealGildedBroth_EffectiveLckCritConsistency_TriggersCritAtBoundaryRoll()
    {
        // Regression test verifying #65/#67 fix #4: EffectiveLck (boosted 1.10x by meal_gilded_broth) drives Crit chance!
        // Kael Lv10 LCK = 24 -> Base Crit = 0.05 + 24 * 0.004 = 0.146.
        // With meal_gilded_broth: EffectiveLck = floor(24 * 1.10) = 26 -> Crit = 0.05 + 26 * 0.004 = 0.154.
        // At fixed RNG roll = 0.150: non-meal misses crit (0.150 >= 0.146), while meal_gilded_broth lands crit (0.150 < 0.154)!
        GameState noMealGame = CoreTestFixtures.CreateDefaultGame();
        CombatEngine noMealEngine = CoreTestFixtures.CreateNeutralEngine(fixedRngValue: 0.150);
        CombatState noMealState = noMealEngine.StartBattle(noMealGame, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");
        Assert.True(noMealEngine.QueueFrontOrder(noMealGame, noMealState, 0, CoreTestFixtures.AttackOrder(0)).Success);
        Assert.True(noMealEngine.QueueFrontOrder(noMealGame, noMealState, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(noMealEngine.QueueFrontOrder(noMealGame, noMealState, 2, CoreTestFixtures.GuardOrder()).Success);
        noMealEngine.ExecuteRound(noMealGame, noMealState);
        Assert.DoesNotContain(noMealState.RoundLog, l => l.ActorId == "hero_kael" && l.IsCrit);

        GameState mealGame = CoreTestFixtures.CreateDefaultGame();
        mealGame.Party.ActiveMealId = "meal_gilded_broth";
        CombatEngine mealEngine = CoreTestFixtures.CreateNeutralEngine(fixedRngValue: 0.150);
        CombatState mealState = mealEngine.StartBattle(mealGame, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");
        Assert.True(mealEngine.QueueFrontOrder(mealGame, mealState, 0, CoreTestFixtures.AttackOrder(0)).Success);
        Assert.True(mealEngine.QueueFrontOrder(mealGame, mealState, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(mealEngine.QueueFrontOrder(mealGame, mealState, 2, CoreTestFixtures.GuardOrder()).Success);
        mealEngine.ExecuteRound(mealGame, mealState);
        Assert.Contains(mealState.RoundLog, l => l.ActorId == "hero_kael" && l.IsCrit);
    }
}

