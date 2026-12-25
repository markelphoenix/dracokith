using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.MetaLoops;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.Rng;
using Dracokith.Core.World;

namespace Dracokith.Core.Tests;

public sealed class MicroContinentEndToEndTests
{
    [Fact]
    public void FullMicroContinentVerticalSlicePlaythrough_DeterministicEndToEnd()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        var rng = new SplitMix64Rng(0x20261225A1B2C3D4UL);
        GameState game = GameState.CreateVerticalSliceDefault(db, DifficultyPreset.Normal, rng.State, isNgPlus: false);
        var combat = new CombatEngine(db, rng);

        // =====================================================================
        // STEP 1: PASTORAL VALLEY — INSTANT FIELD-CLEAR (>= +8 LV) & FIELD-STRIKE AMBUSH
        // =====================================================================
        Assert.Equal("zone_pastoral_valley", game.ActiveZoneId);
        Assert.True(MicroContinentEngine.CanInstantFieldClear(game, db, "pack_valley_weak")); // Lv 10 vs Lv 2 (+8)
        Assert.False(MicroContinentEngine.CanInstantFieldClear(game, db, "pack_valley_boars")); // Lv 10 vs Lv 9 (+1)
        Assert.False(MicroContinentEngine.CanInstantFieldClear(game, db, "pack_boss_swarm")); // Bosses never instant-clear

        int ticksBeforeClear = game.Haven.TotalBattleTicks;
        InstantFieldClearResult clear = MicroContinentEngine.TryInstantFieldClear(game, db, "pack_valley_weak", rng);
        Assert.True(clear.Cleared);
        Assert.Equal((int)Math.Ceiling(80 * 0.50), clear.ExpAwardedPerHero); // 40 EXP to all 6 heroes
        Assert.Equal(ticksBeforeClear + 1, game.Haven.TotalBattleTicks);
        Assert.All(game.Party.Heroes, h => Assert.True(h.Exp >= 40 || h.Level > 10));

        // Field-Strike Opening EX Ambush on pack_valley_boars (Lv 10 vs Lv 9)
        FieldStrikeEvaluation strikeEval = ExTurnCalculator.EvaluateFieldStrike(10, 9);
        Assert.False(strikeEval.IsInstantFieldClear);
        Assert.True(strikeEval.GrantsOpeningAmbushEx);

        CombatState ambushState = combat.StartBattle(game, "pack_valley_boars", isAmbushEx: true);
        Assert.Equal(3, ExTurnCalculator.GetOpeningAmbushExActors(ambushState).Count);
        Assert.True(combat.QueueFrontOrder(game, ambushState, 0, CoreTestFixtures.SkillOrder("skill_kael_ember_cut", 0)).Success);
        Assert.True(combat.QueueFrontOrder(game, ambushState, 1, CoreTestFixtures.SkillOrder("skill_brenna_cragbreaker", 0)).Success);
        Assert.True(combat.QueueFrontOrder(game, ambushState, 2, CoreTestFixtures.SkillOrder("skill_lyra_gale_needle", 0)).Success);

        RoundExecutionResult ambushRound1 = combat.ExecuteRound(game, ambushState);
        // Opening EX Ambush: ONLY the 3 Front-Row heroes act in Round 1 (no enemy actions), and ExCooldownRounds is NOT set!
        Assert.All(ambushRound1.ExecutedRibbon, entry => Assert.True(entry.IsPlayer));
        Assert.All(ambushState.Heroes, h => Assert.Equal(0, h.ExCooldownRounds));
        Assert.False(ambushState.IsAmbushEx); // Non-bankable: cleared after Round 1

        // Finish ambush battle cleanly
        FinishStandardPackDeterministically(combat, game, ambushState);
        Assert.Equal(CombatOutcome.Victory, ambushState.Outcome);
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_gore_rush")); // Weakness-Break learned!

        // =====================================================================
        // STEP 2: ALL 6 ZERO-BACKTRACK FIELD VERBS + HIDDEN ASPECT SHRINE
        // =====================================================================
        // Cycle through all 6 field leaders cleanly
        var leaderIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < 6; i++)
        {
            HeroRuntimeState? leader = MicroContinentEngine.CycleFieldLeader(game);
            Assert.NotNull(leader);
            leaderIds.Add(leader!.HeroId);
        }
        Assert.Equal(6, leaderIds.Count);

        string[] valleyObstacles =
        [
            "obs_valley_bramble_gate",   // verb_blade_slash (Kael)
            "obs_valley_cliff_chasm",    // verb_updraft_glide (Lyra)
            "obs_valley_locked_cache",   // verb_pick_lock (Torin)
            "obs_valley_cracked_boulder",// verb_heavy_push (Brenna)
            "obs_valley_distant_winch",  // verb_trick_shot (Juno)
            "obs_valley_sunken_pool"     // verb_aquatic_dive (Nyssa)
        ];

        var verbsExercised = new HashSet<string>(StringComparer.Ordinal);
        foreach (string obsId in valleyObstacles)
        {
            ObstacleResolutionResult obsRes = MicroContinentEngine.TryResolveObstacle(game, db, obsId);
            Assert.True(obsRes.Success, obsRes.Error);
            Assert.False(obsRes.AlreadyCleared);
            foreach (string verb in db.FieldObstacles[obsId].RequiredVerbIds)
            {
                verbsExercised.Add(verb);
            }
        }

        Assert.Equal(CanonicalFieldVerbIds.All.Count, verbsExercised.Count);
        Assert.Equal(1, game.Party.GetItemCount("acc_gale_feather"));
        Assert.Equal(1, game.Party.GetItemCount("lure_iron_jig"));

        // Hidden Aspect Shrine unlock (shrine_stone_bastion -> affinity_stone + catalyst_anchor + 1 Haven tick)
        int ticksBeforeShrine = game.Haven.TotalBattleTicks;
        AspectShrineResult shrine = MicroContinentEngine.TryUnlockAspectShrine(game, db, "shrine_stone_bastion");
        Assert.True(shrine.Success);
        Assert.Contains("affinity_stone", shrine.NewlyUnlockedAspectIds);
        Assert.Contains("catalyst_anchor", shrine.NewlyUnlockedAspectIds);
        Assert.Contains("affinity_stone", game.Party.UnlockedAspectIds);
        Assert.Contains("catalyst_anchor", game.Party.UnlockedAspectIds);
        Assert.Equal(ticksBeforeShrine + 1, game.Haven.TotalBattleTicks);

        // =====================================================================
        // STEP 3: FISHING + BARTER + FORAGING + COOKING + CAMP GROUNDING VS INN
        // =====================================================================
        // Gather all 4 grove nodes
        foreach (ForageNodeStatus node in HuntingForagingEngine.GetGroveNodes(game, db))
        {
            Assert.True(HuntingForagingEngine.GatherNode(game, db, node.Node.Id).Success);
        }

        // Fish at Alder Bend Pier (mid stratum for River Bass + barter with Kipp)
        FishingSession fishSession = FishingEngine.StartSession(game, db, "rod_willow_caster", "lure_minnow_spinner");
        for (int i = 0; i < 4; i++) fishSession.TwitchOnBeat(i * 0.60);
        Assert.Equal(3, fishSession.TechLevel);
        FishingBiteResult bite = FishingEngine.RollBite(fishSession, game, db, rng);
        Assert.True(bite.Success);

        int reelLoops = 0;
        while (fishSession.Phase == FishingSessionPhase.Hooked && reelLoops < 300)
        {
            bool reel = fishSession.CurrentFishBehavior == FishingFishBehavior.Calm;
            FishingEngine.ReelStep(fishSession, game, db, reel, 0.25);
            reelLoops++;
        }
        Assert.Equal(FishingSessionPhase.Caught, fishSession.Phase);
        string caughtId = fishSession.HookedFish!.Id;

        // Barter caught fish for herb salve with Kipp
        BarterDepositResult dep = FishingEngine.TradeFishForBarterPoints(game, db, caughtId, 1);
        Assert.True(dep.Success);
        BarterPurchaseResult buySalve = FishingEngine.BarterFish(game, db, "barter_herb_salve");
        Assert.True(buySalve.Success);

        // Cook Spiced Steppe Stew (uses hunted venison + tracked ember pepper)
        CookMealResult mealRes = CookingEngine.CookMeal(game, db, "meal_spiced_steppe_stew");
        Assert.True(mealRes.Success);
        Assert.Equal("meal_spiced_steppe_stew", game.Party.ActiveMealId);

        // Campfire Grounding Ritual vs Town Inn / Haven Sanctuary Rest:
        // Simulate lingering Strain + status_drained + 1 KO Exhaustion stack on Kael
        game.Party.DelveLingeringStrain = 62;
        HeroRuntimeState kaelRt = game.Party.GetHero("hero_kael")!;
        kaelRt.HasDrained = true;
        kaelRt.ExhaustionStacks = 1;
        kaelRt.CurrentHp = 50;

        RestResult campRest = MicroContinentEngine.RestAtCamp(game, db);
        Assert.False(campRest.IsInnSanctuaryRest);
        Assert.Equal(62, campRest.PreviousDelveStrain);
        Assert.Equal(0, game.Party.DelveLingeringStrain);  // Grounding Ritual clears Delve Strain!
        Assert.False(kaelRt.HasDrained);                   // Clears status_drained!
        Assert.Equal(0, campRest.TotalExhaustionStacksCleared);
        Assert.Equal(1, kaelRt.ExhaustionStacks);          // PRESERVES KO Exhaustion until Inn!
        int exhaustedMaxHp = MentorEngine.ComputeEffectiveMaxHp(game, db, kaelRt);
        Assert.Equal(exhaustedMaxHp, kaelRt.CurrentHp);    // Restored up to exhausted cap (-10%)

        // Now travel to Haven via Camp Fast-Beacon and take Inn / Sanctuary Rest -> cures Exhaustion!
        ZoneTravelResult toHaven = MicroContinentEngine.UseCampFastBeacon(game, db);
        Assert.True(toHaven.Success);
        Assert.Equal("zone_frontier_haven", game.ActiveZoneId);

        RestResult innRest = MicroContinentEngine.RestAtInn(game, db);
        Assert.True(innRest.IsInnSanctuaryRest);
        Assert.Equal(1, innRest.TotalExhaustionStacksCleared);
        Assert.Equal(0, kaelRt.ExhaustionStacks);
        int fullUnexhaustedMaxHp = MentorEngine.ComputeEffectiveMaxHp(game, db, kaelRt);
        Assert.True(fullUnexhaustedMaxHp > exhaustedMaxHp);
        Assert.Equal(fullUnexhaustedMaxHp, kaelRt.CurrentHp);

        // =====================================================================
        // STEP 4: MINI-RUINS DELVE — SEQUENTIAL STRAIN CARRYOVER & ALL 3 BOSSES
        // =====================================================================
        ZoneTravelResult toRuins = MicroContinentEngine.TravelToZone(game, db, "zone_ancient_ruins", viaFastTravelMap: true);
        Assert.True(toRuins.Success);

        // Unlock all 3 Ruins field-verb puzzles (including 2-verb obs_ruins_flooded_sluice)
        Assert.True(MicroContinentEngine.TryResolveObstacle(game, db, "obs_ruins_conduit_relay").Success);
        Assert.True(MicroContinentEngine.TryResolveObstacle(game, db, "obs_ruins_obelisk_seal").Success);
        ObstacleResolutionResult sluice = MicroContinentEngine.TryResolveObstacle(game, db, "obs_ruins_flooded_sluice");
        Assert.True(sluice.Success);
        Assert.Equal(2, sluice.ParticipatingHeroIds.Count); // Nyssa + Brenna

        // Re-cook Spiced Steppe Stew for the Mini-Ruins Delve (-25% Strain gain & +15% MaxHP!)
        foreach (ForageNodeStatus node in HuntingForagingEngine.GetGroveNodes(game, db))
        {
            HuntingForagingEngine.GatherNode(game, db, node.Node.Id);
        }
        Assert.True(CookingEngine.CookMeal(game, db, "meal_spiced_steppe_stew").Success);

        // Encounter A: pack_ruins_sentinels — transform to build Delve Strain and carry it forward!
        CombatState sentinels = combat.StartBattle(game, "pack_ruins_sentinels");
        Assert.True(combat.QueueFrontOrder(game, sentinels, 0, CoreTestFixtures.TransformOrder("chassis_whelp", "affinity_tide")).Success);
        Assert.True(combat.QueueFrontOrder(game, sentinels, 1, CoreTestFixtures.SkillOrder("skill_brenna_cragbreaker", 0)).Success);
        Assert.True(combat.QueueFrontOrder(game, sentinels, 2, CoreTestFixtures.SkillOrder("skill_lyra_gale_needle", 0)).Success);
        combat.ExecuteRound(game, sentinels);
        FinishBossOrPackWithDragonTactics(combat, game, sentinels, affinityId: "affinity_tide", catalystId: "catalyst_anchor", preferSiphonFirst: false);
        Assert.Equal(CombatOutcome.Victory, sentinels.Outcome);
        Assert.True(game.Party.DelveLingeringStrain > 0, "Mini-Ruins delve must carry Strain into the next encounter.");
        int carriedIntoBoss1 = game.Party.DelveLingeringStrain;

        // Top off HP/AP with consumables (no Camp rest so Delve Strain carries straight into Boss 1!)
        foreach (HeroRuntimeState h in game.Party.Heroes)
        {
            h.CurrentHp = MentorEngine.ComputeEffectiveMaxHp(game, db, h);
            h.CurrentAp = MentorEngine.ComputeEffectiveMaxAp(game, db, h);
        }

        // Boss 1: boss_mire_broodmother (pack_boss_swarm) — starts with carried Delve Strain!
        CombatState boss1 = combat.StartBattle(game, "pack_boss_swarm");
        Assert.Equal(carriedIntoBoss1, boss1.ActiveStrain);
        FinishBossOrPackWithDragonTactics(combat, game, boss1, affinityId: "affinity_ember", catalystId: "catalyst_anchor", preferSiphonFirst: true);
        Assert.Equal(CombatOutcome.Victory, boss1.Outcome);
        Assert.Contains("boss_mire_broodmother", game.Party.BestiaryKilledEnemyIds);

        // Top off HP/AP and fight Boss 2: boss_aegis_warden (pack_boss_warden) using Stone + Anchor + Brenna Tectonic Rend
        foreach (HeroRuntimeState h in game.Party.Heroes)
        {
            h.CurrentHp = MentorEngine.ComputeEffectiveMaxHp(game, db, h);
            h.CurrentAp = MentorEngine.ComputeEffectiveMaxAp(game, db, h);
        }
        CombatState boss2 = combat.StartBattle(game, "pack_boss_warden");
        FinishBossOrPackWithDragonTactics(combat, game, boss2, affinityId: "affinity_stone", catalystId: "catalyst_anchor", preferSiphonFirst: true);
        Assert.Equal(CombatOutcome.Victory, boss2.Outcome);
        Assert.Contains("boss_aegis_warden", game.Party.BestiaryKilledEnemyIds);

        // Top off HP/AP and fight Boss 3: boss_hollow_arbiter (pack_boss_duelist) using Tide + Anchor + Nyssa Disrupt
        foreach (HeroRuntimeState h in game.Party.Heroes)
        {
            h.CurrentHp = MentorEngine.ComputeEffectiveMaxHp(game, db, h);
            h.CurrentAp = MentorEngine.ComputeEffectiveMaxAp(game, db, h);
        }
        CombatState boss3 = combat.StartBattle(game, "pack_boss_duelist");
        // Bring Nyssa (Water/Umbral + Disrupt) to Front Slot 1 for Boss 3!
        Assert.True(combat.SwapSlots(boss3, 1, 5));
        FinishBossOrPackWithDragonTactics(combat, game, boss3, affinityId: "affinity_tide", catalystId: "catalyst_anchor", preferSiphonFirst: true);
        Assert.Equal(CombatOutcome.Victory, boss3.Outcome);
        Assert.Contains("boss_hollow_arbiter", game.Party.BestiaryKilledEnemyIds);

        // =====================================================================
        // STEP 5: HAVEN UPGRADES + BOSS RUSH CLEAR
        // =====================================================================
        Assert.True(MicroContinentEngine.TravelToZone(game, db, "zone_frontier_haven", viaFastTravelMap: true).Success);
        // Ensure sufficient Zenny and upgrade plot_forge, plot_arena, plot_respec_shrine to Tier 2 via Battle Ticks
        game.Zenny += 500;
        Assert.True(HavenEngine.StartPlotUpgrade(game, db, "plot_forge").Success);
        Assert.True(HavenEngine.StartPlotUpgrade(game, db, "plot_arena").Success);
        Assert.True(HavenEngine.StartPlotUpgrade(game, db, "plot_respec_shrine").Success);

        HavenTickResult buildTicks = HavenEngine.AdvanceBattleTicks(game, db, 3);
        Assert.Contains("plot_forge", buildTicks.CompletedPlotIds);
        Assert.Contains("plot_arena", buildTicks.CompletedPlotIds);
        Assert.Contains("plot_respec_shrine", buildTicks.CompletedPlotIds);

        ArenaClearResult bossRush = HavenEngine.RecordArenaClear(game, db, "arena_boss_rush", baseGoldReward: 500, basePartyXpBankReward: 250);
        Assert.True(bossRush.Success);
        Assert.Contains("acc_arena_crest", bossRush.RewardItemIds);
        Assert.Contains("arena_boss_rush", game.Haven.ClearedArenaChallengeIds);

        // =====================================================================
        // STEP 6: HARMONIOUS BONDS + TELEGRAPHED MORAL CHOICE & MULTIPLE ENDINGS
        // =====================================================================
        PlaytestDebugService.MaxSliceBonds(game, db);

        // Branch A: Shatter the Cradle (ending_flag_defiance -> ending_unbound_dawn)
        MoralChoiceResult defiance = MicroContinentEngine.SelectMoralChoice(game, db, "choice_reliquary_seal", "moral_release_remnants");
        Assert.True(defiance.Success);
        Assert.Equal("ending_flag_defiance", defiance.EndingFlag);
        Assert.Equal("ending_unbound_dawn", defiance.EndingSummary.PrimaryEndingId);
        Assert.True(defiance.EndingSummary.IsHarmoniousMultiRomanceEnding);
        Assert.Equal(4, defiance.EndingSummary.HarmoniousRomanceRank2HeroIds.Count);
        Assert.True(defiance.EndingSummary.IsTorinSwornBrotherEnding);
        Assert.Equal(1, game.Party.GetItemCount("acc_unbound_crest"));

        // Branch B: Reset & test Measured Stewardship (ending_flag_stewardship -> ending_living_archive)
        Assert.True(PlaytestDebugService.ResetMoralChoice(game, db, "choice_reliquary_seal"));
        MoralChoiceResult stewardship = MicroContinentEngine.SelectMoralChoice(game, db, "choice_reliquary_seal", "moral_preserve_archive");
        Assert.True(stewardship.Success);
        Assert.Equal("ending_flag_stewardship", stewardship.EndingFlag);
        Assert.Equal("ending_living_archive", stewardship.EndingSummary.PrimaryEndingId);
        Assert.Equal(1, game.Party.GetItemCount("acc_archive_lens"));

        // =====================================================================
        // STEP 7: NG+ VAULT LOCKED ON P1 -> UNLOCKED ON NG+ (vault_solvayne_echo_01)
        // =====================================================================
        NgPlusVaultResult lockedVault = MicroContinentEngine.TryAccessNgPlusVault(game, db, "vault_solvayne_echo_01");
        Assert.False(lockedVault.Success);
        Assert.True(lockedVault.IsLocked);
        Assert.NotNull(lockedVault.LockedHint);

        // Transition into New Game+: carries Aspects, Codex, Levels, Bonds, Inventory; resets obstacles & unlocks Vault!
        int aspectsBeforeNg = game.Party.UnlockedAspectIds.Count;
        int codexBeforeNg = game.Party.LearnedCodexSkillIds.Count;
        MicroContinentEngine.StartNewGamePlus(game, db);

        Assert.True(game.IsNgPlus);
        Assert.True(game.WorldSlice.NgPlusVaultUnlocked);
        Assert.Empty(game.WorldSlice.ClearedObstacleIds);
        Assert.Equal(aspectsBeforeNg, game.Party.UnlockedAspectIds.Count);
        Assert.Equal(codexBeforeNg, game.Party.LearnedCodexSkillIds.Count);
        Assert.True(BondEngine.IsHarmoniousMultiRomanceActive(game, db));

        NgPlusVaultResult unlockedVault = MicroContinentEngine.TryAccessNgPlusVault(game, db, "vault_solvayne_echo_01");
        Assert.True(unlockedVault.Success);
        Assert.False(unlockedVault.IsLocked);
        Assert.True(unlockedVault.IsFirstView);
        Assert.Equal("acc_solvayne_prism", unlockedVault.RewardItemId);
        Assert.Equal("banner_solvayne_echo_01", unlockedVault.RewardBannerId);
        Assert.Equal(1, game.Party.GetItemCount("acc_solvayne_prism"));
        Assert.Contains("banner_solvayne_echo_01", game.WorldSlice.EndingFlags);

        // =====================================================================
        // STEP 8: PLAYTEST DEBUG SERVICE F1 COMMANDS & BYTE-EXACT JSON SNAPSHOT
        // =====================================================================
        var debug = new PlaytestDebugService(db);
        Assert.True(PlaytestDebugService.WarpToPoint(game, db, "choice_reliquary_seal").Success);
        Assert.Equal("zone_ancient_ruins", game.ActiveZoneId);
        Assert.Equal(45, PlaytestDebugService.SetLingeringStrain(game, 45));
        Assert.Equal(DifficultyPreset.Hard, PlaytestDebugService.CycleDifficulty(game));
        Assert.Equal(2, PlaytestDebugService.CycleCombatSpeed(game));
        Assert.Equal(4, PlaytestDebugService.CycleCombatSpeed(game));
        PlaytestDebugService.SetNeutralRng(game, true);
        PlaytestDebugService.SetShowExactMathLog(game, true);
        PlaytestDebugService.UnlockAllVerticalSliceContent(game, db);

        string namedJson = debug.SaveNamedSnapshot("slice_e2e_final", game);
        Assert.Contains("slice_e2e_final", debug.GetNamedSnapshotSlots());
        GameState? loadedNamed = debug.LoadNamedSnapshot("slice_e2e_final");
        Assert.NotNull(loadedNamed);

        // Byte-exact JSON SaveSnapshot -> LoadSnapshot -> SaveSnapshot round-trip!
        string snap1 = PlaytestDebugService.SaveSnapshot(game);
        GameState restored = PlaytestDebugService.LoadSnapshot(snap1);
        string snap2 = PlaytestDebugService.SaveSnapshot(restored);

        Assert.Equal(snap1, snap2);
        Assert.Equal(namedJson, snap2);
        Assert.Equal(game.ActiveZoneId, restored.ActiveZoneId);
        Assert.Equal(game.Party.DelveLingeringStrain, restored.Party.DelveLingeringStrain);
        Assert.Equal(game.DifficultyPreset, restored.DifficultyPreset);
        Assert.Equal(game.WorldSlice.CombatSpeedMultiplier, restored.WorldSlice.CombatSpeedMultiplier);
        Assert.Equal(game.IsNgPlus, restored.IsNgPlus);
        Assert.Equal(game.UseNeutralRng, restored.UseNeutralRng);
        Assert.Equal(game.ShowExactMathLog, restored.ShowExactMathLog);
        Assert.Equal(game.Haven.TotalBattleTicks, restored.Haven.TotalBattleTicks);
        Assert.Equal(game.Party.UnlockedAspectIds.Count, restored.Party.UnlockedAspectIds.Count);
        Assert.Equal(game.Party.LearnedCodexSkillIds.Count, restored.Party.LearnedCodexSkillIds.Count);
    }

    private static void FinishStandardPackDeterministically(CombatEngine combat, GameState game, CombatState state)
    {
        for (int safety = 0; safety < 20 && state.Outcome == CombatOutcome.Ongoing; safety++)
        {
            int targetIdx = state.Enemies.FindIndex(e => e.IsAlive);
            if (targetIdx < 0)
            {
                break;
            }

            for (int slot = 0; slot < 3; slot++)
            {
                CombatantState? hero = FormationRules.GetHeroAtSlot(state, slot);
                if (hero is null || !hero.IsAlive || hero.IsMerged)
                {
                    continue;
                }

                CombatOrder order = hero.DefinitionId switch
                {
                    "hero_kael" when hero.CurrentAp >= 6 => CoreTestFixtures.SkillOrder("skill_kael_azure_crescent", targetIdx),
                    "hero_brenna" when hero.CurrentAp >= 6 => CoreTestFixtures.SkillOrder("skill_brenna_cragbreaker", targetIdx),
                    "hero_lyra" when hero.CurrentAp >= 3 => CoreTestFixtures.SkillOrder("skill_lyra_gale_needle", targetIdx),
                    _ => CoreTestFixtures.AttackOrder(targetIdx)
                };
                Assert.True(combat.QueueFrontOrder(game, state, slot, order).Success);
            }

            combat.ExecuteRound(game, state);
        }
    }

    private static void FinishBossOrPackWithDragonTactics(
        CombatEngine combat,
        GameState game,
        CombatState state,
        string affinityId,
        string catalystId,
        bool preferSiphonFirst)
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        string affinityBreathSkill = db.Affinities[affinityId].SkillId;

        for (int round = 0; round < 35 && state.Outcome == CombatOutcome.Ongoing; round++)
        {
            int targetIdx = state.Enemies.FindIndex(e => e.IsAlive);
            if (targetIdx < 0)
            {
                break;
            }

            // Use a Back-Row Reserve Vent when Strain is high (>= 55) or when testing siphon-first carryover
            bool shouldVent = state.ActiveStrain >= 55 || (preferSiphonFirst && round == 0 && state.ActiveStrain >= 25);
            if (shouldVent)
            {
                TryQueueBestAvailableReserveVent(combat, game, state);
            }

            bool anyFrontHurt = false;
            for (int s = 0; s < 3; s++)
            {
                CombatantState? f = FormationRules.GetHeroAtSlot(state, s);
                if (f is not null && f.IsAlive && !f.IsMerged && f.CurrentHp < f.EffectiveMaxHp * 0.65)
                {
                    anyFrontHurt = true;
                    break;
                }
            }

            for (int slot = 0; slot < 3; slot++)
            {
                CombatantState? hero = FormationRules.GetHeroAtSlot(state, slot);
                if (hero is null || !hero.IsAlive || hero.IsMerged)
                {
                    continue;
                }

                CombatOrder order;
                if (hero.DefinitionId == "hero_kael")
                {
                    if (!hero.IsDragon && !state.Dragon.IsDrained &&
                        AspectLoomEngine.PreviewSplice(db, game, state, "chassis_whelp", affinityId, catalystId).IsValid)
                    {
                        order = CoreTestFixtures.TransformOrder("chassis_whelp", affinityId, catalystId);
                    }
                    else if (hero.IsDragon)
                    {
                        // Pick affinity overclock breath if safe from Overburn, else basic dragon breath or revert
                        order = state.ActiveStrain <= 72
                            ? CoreTestFixtures.SkillOrder(affinityBreathSkill, targetIdx)
                            : state.ActiveStrain <= 82
                                ? CoreTestFixtures.SkillOrder("skill_drg_breath", targetIdx)
                                : CoreTestFixtures.RevertOrder();
                    }
                    else
                    {
                        order = hero.CurrentAp >= 6
                            ? CoreTestFixtures.SkillOrder("skill_kael_azure_crescent", targetIdx)
                            : CoreTestFixtures.AttackOrder(targetIdx);
                    }
                }
                else if (hero.DefinitionId == "hero_lyra")
                {
                    if (anyFrontHurt && hero.CurrentAp >= 9)
                    {
                        order = CoreTestFixtures.SkillOrder("skill_lyra_windchime_rally", 0);
                    }
                    else if (state.AvailableStrain >= 20)
                    {
                        order = CoreTestFixtures.KithArtOrder("kith_lyra_radiant_squall", targetIdx);
                    }
                    else if (hero.CurrentAp >= 8)
                    {
                        order = CoreTestFixtures.SkillOrder("skill_lyra_sunburst", targetIdx);
                    }
                    else
                    {
                        order = CoreTestFixtures.AttackOrder(targetIdx);
                    }
                }
                else if (hero.DefinitionId == "hero_brenna")
                {
                    if (state.AvailableStrain >= 30)
                    {
                        order = CoreTestFixtures.KithArtOrder("kith_brenna_tectonic_rend", targetIdx);
                    }
                    else if (hero.CurrentAp >= 6)
                    {
                        order = CoreTestFixtures.SkillOrder("skill_brenna_cragbreaker", targetIdx);
                    }
                    else
                    {
                        order = CoreTestFixtures.AttackOrder(targetIdx);
                    }
                }
                else if (hero.DefinitionId == "hero_nyssa")
                {
                    if (state.AvailableStrain >= 25)
                    {
                        order = CoreTestFixtures.KithArtOrder("kith_nyssa_abyssal_bloom", targetIdx);
                    }
                    else if (hero.CurrentAp >= 7)
                    {
                        order = CoreTestFixtures.SkillOrder("skill_nyssa_nightshade_spore", targetIdx);
                    }
                    else if (hero.CurrentAp >= 3)
                    {
                        order = CoreTestFixtures.SkillOrder("skill_nyssa_brook_lash", targetIdx);
                    }
                    else
                    {
                        order = CoreTestFixtures.AttackOrder(targetIdx);
                    }
                }
                else
                {
                    order = CoreTestFixtures.AttackOrder(targetIdx);
                }

                OrderQueueResult q = combat.QueueFrontOrder(game, state, slot, order);
                if (!q.Success)
                {
                    Assert.True(combat.QueueFrontOrder(game, state, slot, CoreTestFixtures.AttackOrder(targetIdx)).Success);
                }
            }

            combat.ExecuteRound(game, state);
        }
    }

    private static void TryQueueBestAvailableReserveVent(CombatEngine combat, GameState game, CombatState state)
    {
        (string HeroId, string VentId)[] preferredVents =
        [
            ("hero_juno", "vent_juno_heat_sink"),
            ("hero_nyssa", "vent_nyssa_root_grounding"),
            ("hero_lyra", "vent_lyra_serene_draft"),
            ("hero_brenna", "vent_brenna_stonewall_vent"),
            ("hero_torin", "vent_torin_slipstream_vent")
        ];

        foreach ((string heroId, string ventId) in preferredVents)
        {
            if (combat.QueueReserveVent(game, state, heroId, ventId).Success)
            {
                return;
            }
        }
    }

    [Fact]
    public void PlaytestDebugService_AllF1Commands_AndByteExactSnapshotRoundTrip()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = CoreTestFixtures.CreateDefaultGame();
        var debug = new PlaytestDebugService(db);

        // Warps
        Assert.True(PlaytestDebugService.WarpToZone(game, db, "zone_ancient_ruins", new Vec3(1f, 2f, 3f)).Success);
        Assert.Equal("zone_ancient_ruins", game.ActiveZoneId);
        Assert.Equal(new Vec3(1f, 2f, 3f), game.PlayerPosition);
        Assert.True(PlaytestDebugService.WarpToPoint(game, db, "plot_arena").Success);
        Assert.Equal("zone_frontier_haven", game.ActiveZoneId);
        Assert.False(PlaytestDebugService.WarpToPoint(game, db, "nonexistent_landmark").Success);

        // Strain controls (clamped [0..100])
        Assert.Equal(100, PlaytestDebugService.SetLingeringStrain(game, 150));
        Assert.Equal(0, PlaytestDebugService.SetLingeringStrain(game, -10));
        Assert.Equal(77, PlaytestDebugService.SetLingeringStrain(game, 77));

        CombatState battle = CoreTestFixtures.CreateNeutralEngine().StartBattle(game, "pack_haven_golem");
        Assert.Equal(88, PlaytestDebugService.SetActiveStrain(battle, 88));
        Assert.Equal(88, battle.ActiveStrain);

        // Unlocks, Zenny, Haven ticks, Party Level, Bonds
        PlaytestDebugService.UnlockAllVerticalSliceContent(game, db);
        Assert.Equal(db.AllAspectIds.Count, game.Party.UnlockedAspectIds.Count);
        Assert.Equal(db.Mentors.Count, game.Mentors.UnlockedMentorIds.Count);
        Assert.All(db.HavenPlots.Values, p => Assert.Equal(p.MaxTier, game.Haven.GetPlotLevel(p.Id)));

        Assert.Equal(750, PlaytestDebugService.AddZenny(game, 500));
        Assert.Equal(0, PlaytestDebugService.AddZenny(game, -9999));

        PlaytestDebugService.AddHavenTicks(game, db, 5);
        Assert.Equal(5, game.Haven.TotalBattleTicks);

        PlaytestDebugService.SetPartyLevel(game, db, 14);
        Assert.All(game.Party.Heroes, h => Assert.Equal(14, h.Level));

        PlaytestDebugService.MaxSliceBonds(game, db);
        Assert.True(BondEngine.IsHarmoniousMultiRomanceActive(game, db));

        // Difficulty, Combat Speed, NG+, Neutral RNG, Exact Math Log
        Assert.Equal(DifficultyPreset.Ironbound, PlaytestDebugService.SetDifficulty(game, DifficultyPreset.Ironbound));
        Assert.Equal(DifficultyPreset.Story, PlaytestDebugService.CycleDifficulty(game));
        Assert.Equal(4, PlaytestDebugService.SetCombatSpeed(game, 4));
        Assert.Equal(1, PlaytestDebugService.CycleCombatSpeed(game));
        Assert.True(PlaytestDebugService.ToggleNgPlus(game));
        Assert.True(game.WorldSlice.NgPlusVaultUnlocked);
        Assert.True(PlaytestDebugService.SetNeutralRng(game, true));
        Assert.True(PlaytestDebugService.SetShowExactMathLog(game, true));

        // Named snapshot CRUD & byte-exact JSON round-trip
        string slotJson = debug.SaveNamedSnapshot("qa_slot_1", game);
        GameState? loadedFromSlot = debug.LoadNamedSnapshot("qa_slot_1");
        Assert.NotNull(loadedFromSlot);
        Assert.Equal(slotJson, PlaytestDebugService.SaveSnapshot(loadedFromSlot!));
        Assert.True(debug.DeleteNamedSnapshot("qa_slot_1"));
        Assert.Null(debug.LoadNamedSnapshot("qa_slot_1"));

        // Hot-reload database
        BalanceReloadResult reloaded = debug.HotReloadCurrentDatabase();
        Assert.True(reloaded.Success);
        Assert.NotNull(reloaded.Database);
    }
}

