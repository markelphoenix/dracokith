using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.MetaLoops;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.Rng;
using Dracokith.Core.World;

namespace Dracokith.Core.Tests;

public sealed class ProgressionAndMetaLoopsTests
{
    // =========================================================================
    // 1. FREE SCAN, GUARD-TO-LEARN, WEAKNESS-BREAK & OPEN PARTY SKILL CODEX
    // =========================================================================

    [Fact]
    public void FreeScan_GuardToLearn_WithOsricAndTart_WeaknessBreak_AndOpenCodexZeroSingletonCaps()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = CoreTestFixtures.CreateDefaultGame();

        // 1) Free Scan (0 AP, 0 turn cost) reveals exact Boss stats & registers Bestiary entry
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_boss_warden");
        ScanActionResult scan = engine.ExecuteFreeScan(game, state, enemyIndex: 0);

        Assert.True(scan.Success);
        Assert.True(scan.WasNewlyScanned);
        Assert.Equal("boss_aegis_warden", scan.EnemyDefinitionId);
        Assert.Equal(2100, scan.MaxHp);
        Assert.Equal(95, scan.FlatBarrierValue);
        Assert.Equal(100, scan.DisruptThreshold);
        Assert.Equal([0.50], scan.PhasePips);
        Assert.Equal(ElementAffinity.Weak, scan.ElementAffinities[ElementType.Earth]);
        SkillInsightStatus aegisPulseStatus = Assert.Single(scan.AzureRuneSkills);
        Assert.Equal("skill_codex_aegis_pulse", aegisPulseStatus.SkillId);
        Assert.Equal(2, aegisPulseStatus.RequiredPips);
        Assert.Equal(0, aegisPulseStatus.CurrentPips);
        Assert.False(aegisPulseStatus.IsLearned);

        // 2) Guard-to-Learn Insight Pips: base 1 + Osric Creed (+1) + Sweet Orchard Tart (+1) = 3 pips from 1 hero!
        Assert.Equal(1, SkillCodexEngine.GetGuardInsightPipsForHero(game, db, "hero_kael"));

        // Osric is unlocked by default; assign to Kael -> +1 (total 2)
        Assert.True(MentorEngine.AssignMentor(game, db, "hero_kael", "mentor_osric").Success);
        Assert.Equal(2, SkillCodexEngine.GetGuardInsightPipsForHero(game, db, "hero_kael"));

        // Cook meal_sweet_orchard_tart -> +1 (total 3!)
        game.Party.AddItem("reagent_orchard_berry", 1);
        game.Party.AddItem("reagent_sunleaf_herb", 1);
        Assert.True(CookingEngine.CookMeal(game, db, "meal_sweet_orchard_tart").Success);
        Assert.Equal(3, SkillCodexEngine.GetGuardInsightPipsForHero(game, db, "hero_kael"));

        // Guard-Observe learns 2-pip skill_codex_aegis_pulse immediately with 1 guarding hero (3 >= 2)
        SkillInsightResult guardLearn = SkillCodexEngine.RecordGuardObserve(game, db, "skill_codex_aegis_pulse", "hero_kael");
        Assert.True(guardLearn.Success);
        Assert.True(guardLearn.NewlyLearned);
        Assert.Equal(2, guardLearn.CurrentPips);
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_aegis_pulse"));

        // 3) Weakness-Break instant skill learn in live combat against enemy_thorn_boar (Weak to Fire, 1-pip skill_codex_gore_rush)
        CombatState boarBattle = engine.StartBattle(game, "pack_valley_boars");
        Assert.False(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_gore_rush"));

        Assert.True(engine.QueueFrontOrder(game, boarBattle, 0, CoreTestFixtures.SkillOrder("skill_kael_ember_cut", 0)).Success);
        Assert.True(engine.QueueFrontOrder(game, boarBattle, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, boarBattle, 2, CoreTestFixtures.GuardOrder()).Success);
        engine.ExecuteRound(game, boarBattle);

        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_gore_rush"));

        // 4) Open Party Skill Codex: 0 Zenny cost, ZERO singleton caps (ALL 6 heroes simultaneously equip the SAME skill!), max 8 slots
        int zennyBeforeEquip = game.Zenny;
        foreach (HeroRuntimeState hero in game.Party.Heroes)
        {
            CodexEquipResult eq = SkillCodexEngine.EquipSkill(game, db, hero.HeroId, "skill_codex_gore_rush");
            Assert.True(eq.Success, eq.Error);
            Assert.Contains("skill_codex_gore_rush", SkillCodexEngine.GetHeroAvailableCombatSkills(game, db, hero.HeroId));
        }

        Assert.Equal(zennyBeforeEquip, game.Zenny); // Zero cost, zero Skill Ink

        // Verify 8-slot limit per hero (9th slot fails cleanly)
        PlaytestDebugService.UnlockAllCodexSkills(game, db);
        List<string> codexSkills = SkillCodexEngine.GetAllUnlockedCodexSkills(game)
            .Where(id => id != "skill_codex_gore_rush")
            .ToList();
        Assert.True(codexSkills.Count >= 8);

        for (int i = 0; i < 7; i++)
        {
            Assert.True(SkillCodexEngine.EquipSkill(game, db, "hero_kael", codexSkills[i]).Success);
        }

        Assert.Equal(HeroRuntimeState.MaxEquippedCodexSkills, game.Party.GetHero("hero_kael")!.EquippedCodexSkillIds.Count);
        CodexEquipResult ninth = SkillCodexEngine.EquipSkill(game, db, "hero_kael", codexSkills[7]);
        Assert.False(ninth.Success);
    }

    // =========================================================================
    // 2. 3 TASK-BASED MENTORS, ALL 9 FEAT METRICS, RESPEC & EFFECTIVE MAX AP
    // =========================================================================

    [Fact]
    public void TaskBasedMentors_All9CanonicalFeatMetricsUnlockPartyWideCodexSkills()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = CoreTestFixtures.CreateDefaultGame();

        // Trigger all 9 canonical feat metrics and verify exact skill unlock for each
        // Vessira (mentor_vess): 3 combos, 2 unique fusions, >= 600 single combo dmg
        MentorEngine.RecordFeatProgress(game, db, CanonicalFeatMetrics.ElementalCombosLanded, 3);
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_hearth_chorus"));

        MentorEngine.RecordUniqueFusion(game, db, "combo_fire_wind");
        MentorEngine.RecordUniqueFusion(game, db, "combo_earth_fire");
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_prism_spark"));

        MentorEngine.RecordComboDamage(game, db, 625);
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_gale_tempo"));

        // Osric (mentor_osric): 4 scanned entries, 3 unique fish, 3 enemy codex skills
        MentorEngine.SetFeatMetricValue(game, db, CanonicalFeatMetrics.BestiaryEntriesScanned, 4);
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_tranquil_calm"));

        MentorEngine.SetFeatMetricValue(game, db, CanonicalFeatMetrics.UniqueFishCaught, 3);
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_tide_tonic"));

        MentorEngine.SetFeatMetricValue(game, db, CanonicalFeatMetrics.EnemyCodexSkillsLearned, 3);
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_siphon_lure"));

        // Halda (mentor_halda): 3 Haven ticks, 2 Tier-2 plots, 2 unique meals
        MentorEngine.SetFeatMetricValue(game, db, CanonicalFeatMetrics.HavenTicksEarned, 3);
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_armor_crack"));

        MentorEngine.SetFeatMetricValue(game, db, CanonicalFeatMetrics.HavenPlotsTier2, 2);
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_iron_rally"));

        MentorEngine.SetFeatMetricValue(game, db, CanonicalFeatMetrics.UniqueMealsCooked, 2);
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_bastion_counter"));

        Assert.Equal(9, game.Mentors.CompletedFeatIds.Count);
        Assert.Equal(9, game.Mentors.UnlockedMentorSkillIds.Count);
    }

    [Fact]
    public void MentorGrowthPreview_CampSwitching_ApplyLevelUp_Respec150Vs112_AndGildedBrothEffectiveMaxApParity()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = CoreTestFixtures.CreateDefaultGame();
        game.Zenny = 1000;

        // Locked mentor cannot be assigned until unlocked
        Assert.False(MentorEngine.AssignMentor(game, db, "hero_kael", "mentor_vess").Success);
        Assert.True(MentorEngine.UnlockMentor(game, db, "mentor_vess"));
        Assert.True(MentorEngine.UnlockMentor(game, db, "mentor_halda"));

        // Transparent 10-level growth preview for Kael (Lv 10 -> Lv 20) under mentor_halda (+8 HP, +2 PWR, +2 DEF, -1 AGL)
        HeroRuntimeState kael = game.Party.GetHero("hero_kael")!;
        HeroDefinition kaelDef = db.Heroes["hero_kael"];
        MentorDefinition halda = db.Mentors["mentor_halda"];

        GrowthPreviewResult preview = MentorEngine.ProjectGrowthPreview(game, db, "hero_kael", "mentor_halda", levels: 10);
        Assert.Equal(10, preview.CurrentLevel);
        Assert.Equal(20, preview.ProjectedLevel);
        Assert.Equal(kaelDef.SliceLv10Stats, preview.CurrentBaseStats);
        StatBlock expectedLv20 = (kaelDef.SliceLv10Stats + (kaelDef.GrowthPerLevel + halda.GrowthDeltas).Scale(10)).WithHeroFloors();
        Assert.Equal(expectedLv20, preview.ProjectedBaseStats);

        // Assign mentor_vess at Camp (0 Zenny cost) and level up 2 times (Lv10 -> Lv12)
        int zennyBeforeAssign = game.Zenny;
        Assert.True(MentorEngine.AssignMentor(game, db, "hero_kael", "mentor_vess").Success);
        Assert.Equal(zennyBeforeAssign, game.Zenny);

        MentorEngine.ApplyLevelUp(kael, db, game); // Lv 11 under Vess
        MentorEngine.ApplyLevelUp(kael, db, game); // Lv 12 under Vess
        Assert.Equal(12, kael.Level);
        Assert.Equal(db.Mentors["mentor_vess"].GrowthDeltas.Scale(2), MentorEngine.ComputeAccumulatedMentorDelta(kael, db));

        // Switch mentor to mentor_halda at Camp and level up once more (Lv 13) -> mixed MentorHistory: 9 null + 2 vess + 1 halda
        Assert.True(MentorEngine.AssignMentor(game, db, "hero_kael", "mentor_halda").Success);
        MentorEngine.ApplyLevelUp(kael, db, game);
        Assert.Equal(13, kael.Level);
        Assert.Equal(3, kael.MentorHistory.Count);
        Assert.Equal(12, kael.MentorHistory.Sum(s => s.Levels));

        // Respec requires plot_respec_shrine Tier 2
        Assert.False(MentorEngine.RespecHeroGrowth(game, db, "hero_kael", "mentor_halda", requireShrineTier2: true).Success);
        game.Haven.PlotLevels["plot_respec_shrine"] = 2;

        // With resident_sable assigned to plot_respec_shrine (default) -> 25% discount: Floor(150 * 0.75) = 112 Zenny!
        Assert.Equal(112, MentorEngine.GetRespecCost(game, db));
        RespecResult respecWithSable = MentorEngine.RespecHeroGrowth(game, db, "hero_kael", "mentor_halda");
        Assert.True(respecWithSable.Success);
        Assert.Equal(112, respecWithSable.GoldCostPaid);
        Assert.Single(kael.MentorHistory);
        Assert.Equal("mentor_halda", kael.MentorHistory[0].MentorId);
        Assert.Equal(12, kael.MentorHistory[0].Levels);
        Assert.Equal(halda.GrowthDeltas.Scale(12), respecWithSable.NewCumulativeMentorDelta);
        StatBlock expectedRespecStats = (kaelDef.BaseStatsLv1 + kaelDef.GrowthPerLevel.Scale(12) + halda.GrowthDeltas.Scale(12)).WithHeroFloors();
        Assert.Equal(expectedRespecStats, respecWithSable.StatsAfter);

        // Move resident_sable off plot_respec_shrine -> full base cost 150 Zenny!
        Assert.True(HavenEngine.AssignResident(game, db, "resident_sable", "plot_forge").Success);
        Assert.Equal(150, MentorEngine.GetRespecCost(game, db));
        RespecResult respecBaseCost = MentorEngine.RespecHeroGrowth(game, db, "hero_kael", "mentor_vess");
        Assert.True(respecBaseCost.Success);
        Assert.Equal(150, respecBaseCost.GoldCostPaid);

        // EffectiveMaxAp parity with meal_gilded_broth (+10% All Stats) across MentorEngine, HeroStatCalculator, Rest & Debug (#65/#66 regression check)
        game.Party.AddItem("fish_gilded_koi", 1);
        game.Party.AddItem("reagent_sunleaf_herb", 1);
        game.Party.AddItem("reagent_ember_pepper", 1);
        Assert.True(CookingEngine.CookMeal(game, db, "meal_gilded_broth").Success);

        int mentorEffAp = MentorEngine.ComputeEffectiveMaxAp(game, db, kael);
        int calcEffAp = HeroStatCalculator.ComputeEffectiveMaxAp(db, game, kael);
        int rawBaseAp = MentorEngine.ComputeHeroBaseStats(kael, db).Ap;
        Assert.Equal(calcEffAp, mentorEffAp);
        Assert.Equal((int)Math.Floor(rawBaseAp * 1.10), mentorEffAp);
        Assert.True(mentorEffAp > rawBaseAp);

        // FullRestoreParty, ApplyLevelUp, RespecHeroGrowth, and SetPartyLevel must preserve boosted EffectiveMaxAp!
        PlaytestDebugService.FullRestoreParty(game, db);
        Assert.Equal(mentorEffAp, kael.CurrentAp);

        MentorEngine.ApplyLevelUp(kael, db, game);
        int expectedLv14EffAp = HeroStatCalculator.ComputeEffectiveMaxAp(db, game, kael);
        Assert.Equal(expectedLv14EffAp, kael.CurrentAp);

        RespecResult respecWithMeal = MentorEngine.RespecHeroGrowth(game, db, "hero_kael", "mentor_osric");
        Assert.True(respecWithMeal.Success);
        Assert.Equal(HeroStatCalculator.ComputeEffectiveMaxAp(db, game, kael), kael.CurrentAp);

        PlaytestDebugService.SetPartyLevel(game, db, 15);
        Assert.Equal(HeroStatCalculator.ComputeEffectiveMaxAp(db, game, kael), kael.CurrentAp);
    }

    // =========================================================================
    // 3. HARMONIOUS PRO-HAREM BONDING + TORIN BRO-BOND (MINA AT AMBERHEARTH)
    // =========================================================================

    [Fact]
    public void Bonding_HarmoniousProHaremAllFourSimultaneously_AndTorinBroBondPreservingMina()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = CoreTestFixtures.CreateDefaultGame();

        // Combat synergy bond XP caps cleanly at +15 per companion per battle
        BondEngine.ResetBattleBondXpCaps(game);
        Assert.Equal(5, BondEngine.RecordCombatSynergy(game, db, "hero_lyra", 5).XpApplied);
        Assert.Equal(5, BondEngine.RecordCombatSynergy(game, db, "hero_lyra", 5).XpApplied);
        Assert.Equal(5, BondEngine.RecordCombatSynergy(game, db, "hero_lyra", 5).XpApplied);
        Assert.Equal(0, BondEngine.RecordCombatSynergy(game, db, "hero_lyra", 5).XpApplied); // 15/battle cap reached!

        // All 4 female companions reach Bond Rank 2+ and complete their vignettes simultaneously with ZERO exclusivity conflict!
        string[] romanceVignettes = ["vignette_lyra_01", "vignette_brenna_01", "vignette_juno_01", "vignette_nyssa_01"];
        string[] romanceHeroes = ["hero_lyra", "hero_brenna", "hero_juno", "hero_nyssa"];

        foreach (string vId in romanceVignettes)
        {
            VignetteResult v = BondEngine.CompleteVignette(game, db, vId);
            Assert.True(v.Success);
            Assert.False(v.AlreadySeen);
            Assert.Equal("romance_harmonious", v.BondType);
        }

        // Add additional affinity so all 4 are >= 25 XP (Rank 2+) simultaneously
        foreach (string heroId in romanceHeroes)
        {
            BondEngine.AddAffinity(game, db, heroId, 15);
        }

        Assert.Equal(4, BondEngine.CountRomanceCompanionsAtRank(game, db, 2));
        Assert.True(BondEngine.IsHarmoniousMultiRomanceActive(game, db));
        Assert.Contains("romance_harmonious_multi", game.Bonds.RomanceMilestoneFlags);
        Assert.Contains("romance_harmonious_all_four", game.Bonds.RomanceMilestoneFlags);
        Assert.Contains("ending_flag_harmonious_hearth", game.WorldSlice.EndingFlags);

        // Verify zero affinity decay on earlier partners & mechanical Rank-2 bonuses (+0.05 Kith & +0.05 Hybrid)
        foreach (string heroId in romanceHeroes)
        {
            Assert.True(game.Bonds.GetBondRank(heroId) >= 2);
            Assert.Equal(0.05, BondEngine.GetKithArtPotencyBonus(game, heroId), precision: 6);
            Assert.Equal(0.05, BondEngine.GetAllyHybridStatBonus(game, db, heroId), precision: 6);
        }

        // Harmonious multi-romance banter unlocks cleanly
        CampfireBanterResult banter = BondEngine.TriggerCampfireBanter(game, db, "banter_harmonious_hearth");
        Assert.True(banter.Success);
        Assert.False(banter.AlreadyTriggered);

        // Torin Bro-Bond vignette preserves hometown partner Mina at Amberhearth and never enters romance flags
        VignetteResult torinVig = BondEngine.CompleteVignette(game, db, "vignette_torin_01");
        Assert.True(torinVig.Success);
        Assert.Equal("bro_bond", torinVig.BondType);
        Assert.Contains(torinVig.Lines, l => l.Text.Contains("Mina", StringComparison.Ordinal));
        Assert.Contains("bro_bond_torin_mina_amberhearth", game.Bonds.BroBondMilestoneFlags);
        Assert.DoesNotContain(game.Bonds.RomanceMilestoneFlags, f => f.Contains("hero_torin", StringComparison.Ordinal));

        BondEngine.AddAffinity(game, db, "hero_torin", 15);
        Assert.True(game.Bonds.GetBondRank("hero_torin") >= 2);
        Assert.Contains("ending_bond_hero_torin_rank2", game.WorldSlice.EndingFlags);
    }

    // =========================================================================
    // 4. RHYTHM FISHING, COOKING, HUNTING/FORAGING & BATTLE-TICKED HAVEN
    // =========================================================================

    [Fact]
    public void RhythmFishing_100BpmTech1To4_WeightedBite_ReelingCatchAndBreak_StampCardAndKippBarter()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = CoreTestFixtures.CreateDefaultGame();

        // 1) Cast distances by stratum (8.0m / 9.5m / 11.0m)
        Assert.Equal(8.0, FishingEngine.GetInitialCastDistance(FishingStratum.Shallow));
        Assert.Equal(9.5, FishingEngine.GetInitialCastDistance(FishingStratum.Mid));
        Assert.Equal(11.0, FishingEngine.GetInitialCastDistance(FishingStratum.Deep));

        // 2) 100 BPM (0.60s) TECH 1-4 beat-luring progression & off-beat decrement
        FishingSession session = FishingEngine.StartSession(game, db, "rod_willow_caster", "lure_topwater_popper");
        Assert.Equal(FishingSessionPhase.Luring, session.Phase);
        Assert.Equal(1, session.TechLevel);

        // 2 on-beat twitches -> TECH 2; 4 -> TECH 3; 7 -> TECH 4
        for (int i = 0; i < 7; i++)
        {
            FishingTwitchResult tw = session.TwitchOnBeat(i * 0.60 + 0.05); // 0.05s <= 0.12s window
            Assert.True(tw.WasOnBeat);
        }

        Assert.Equal(7, session.BeatChain);
        Assert.Equal(4, session.TechLevel);
        Assert.Equal(3.00, FishingEngine.GetTechRareMultiplier(session.TechLevel), precision: 6);

        // Off-beat twitch (0.30s = mid-beat > 0.12s) decrements chain 7 -> 6 (TECH 3)
        FishingTwitchResult miss = session.TwitchOnBeat(0.30);
        Assert.False(miss.WasOnBeat);
        Assert.Equal(6, session.BeatChain);
        Assert.Equal(3, session.TechLevel);

        // 3) Deterministic IDeterministicRng weighted bite with Osric Creed (+15% rare) & Brass Coin (2x Gilded Koi)
        Assert.True(MentorEngine.AssignMentor(game, db, "hero_kael", "mentor_osric").Success);
        game.Party.AddItem("lure_brass_coin", 1);
        FishingSession deepSession = FishingEngine.StartSession(game, db, "rod_willow_caster", "lure_brass_coin");
        for (int i = 0; i < 7; i++) deepSession.TwitchOnBeat(i * 0.60);

        IReadOnlyList<FishingSpeciesWeight> deepWeights = FishingEngine.ComputeSpeciesWeights(deepSession, game, db);
        FishingSpeciesWeight catfishW = deepWeights.Single(w => w.SpeciesId == "fish_crag_catfish");
        FishingSpeciesWeight koiW = deepWeights.Single(w => w.SpeciesId == "fish_gilded_koi");
        Assert.Equal(3.0, catfishW.Weight, precision: 6);
        Assert.Equal(1.0 * 3.00 * 1.15 * 2.00, koiW.Weight, precision: 6); // 6.90

        // High roll picks fish_gilded_koi deterministically
        FishingBiteResult bite = FishingEngine.RollBite(deepSession, game, db, new NeutralDeterministicRng(0.90));
        Assert.True(bite.Success);
        Assert.Equal("fish_gilded_koi", bite.HookedFish!.Id);

        // 4) Tension & Reeling: reeling continuously through Thrash snaps Willow Caster line WITHOUT destroying lure!
        while (deepSession.Phase == FishingSessionPhase.Hooked)
        {
            FishingEngine.ReelStep(deepSession, game, db, reeling: true, dt: 0.20);
        }

        Assert.Equal(FishingSessionPhase.LineBroken, deepSession.Phase);
        Assert.Equal(1, game.Party.GetItemCount("lure_brass_coin")); // Lure preserved!

        // 5) Skillful reeling (reel during Calm, slack during Thrash) catches fish cleanly!
        FishingSession shallowSession = FishingEngine.StartSession(game, db, "rod_willow_caster", "lure_topwater_popper");
        FishingBiteResult shallowBite = FishingEngine.RollBite(shallowSession, game, db, new NeutralDeterministicRng(0.10));
        Assert.True(shallowBite.Success);

        int guardSteps = 0;
        while (shallowSession.Phase == FishingSessionPhase.Hooked && guardSteps < 200)
        {
            bool shouldReel = shallowSession.CurrentFishBehavior == FishingFishBehavior.Calm;
            FishingEngine.ReelStep(shallowSession, game, db, reeling: shouldReel, dt: 0.25);
            guardSteps++;
        }

        Assert.Equal(FishingSessionPhase.Caught, shallowSession.Phase);
        Assert.NotNull(shallowSession.LastCatchResult);
        Assert.True(shallowSession.LastCatchResult!.IsNewSpecies);
        Assert.Equal(1, game.Fishing.StampCardBoxes);

        // 6) Record 5 more unique species -> fills 6-box Stamp Card (unlocks Osric fish feat + 3-stamp & 6-stamp rewards!)
        string[] allSpecies = ["fish_sun_dace", "fish_brook_trout", "fish_amber_perch", "fish_river_bass", "fish_crag_catfish", "fish_gilded_koi"];
        foreach (string sp in allSpecies)
        {
            FishingEngine.RecordCatch(game, db, sp);
        }

        Assert.Equal(6, game.Fishing.CaughtSpeciesIds.Count);
        Assert.Equal(6, game.Fishing.StampCardBoxes);
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_tide_tonic"));

        StampRewardResult stamp3 = FishingEngine.ClaimStampReward(game, db, 3);
        Assert.True(stamp3.Success);
        Assert.Contains("acc_angler_cork_ring", stamp3.GrantedItemIds);

        StampRewardResult stamp6 = FishingEngine.ClaimStampReward(game, db, 6);
        Assert.True(stamp6.Success);
        Assert.Contains("rod_river_carbon", stamp6.GrantedItemIds);
        Assert.Contains("acc_tide_metronome", stamp6.GrantedItemIds);
        Assert.Equal(0.16, FishingEngine.GetEffectiveBeatWindowSeconds(game, db), precision: 6);

        // 7) Kipp Barter (trade Gilded Koi for 220 points + purchase secret stock acc_combo_band for 160 points!)
        BarterDepositResult deposit = FishingEngine.TradeFishForBarterPoints(game, db, "fish_gilded_koi", 1);
        Assert.True(deposit.Success);
        Assert.Equal(220, deposit.PointsEarned);

        BarterPurchaseResult purchase = FishingEngine.BarterFish(game, db, "barter_combo_band");
        Assert.True(purchase.Success);
        Assert.Equal("acc_combo_band", purchase.ItemId);
        Assert.Equal(60, game.Fishing.BarterPointsBalance);
        Assert.Equal(1, game.Party.GetItemCount("acc_combo_band"));
    }

    [Fact]
    public void CampCooking_SingleActiveMealZeroPermanentStatExploit_AndHuntingForagingGrove()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = CoreTestFixtures.CreateDefaultGame();

        // 1) Gather all 4 hunting/foraging nodes in grove_alder_glade via companion field verbs
        IReadOnlyList<ForageNodeStatus> groveNodes = HuntingForagingEngine.GetGroveNodes(game, db);
        Assert.Equal(4, groveNodes.Count);

        foreach (ForageNodeStatus status in groveNodes)
        {
            Assert.True(status.IsAvailable);
            ForageGatherResult gather = HuntingForagingEngine.GatherNode(game, db, status.Node.Id);
            Assert.True(gather.Success, gather.Error);
            Assert.Equal(2, gather.QuantityGained);
        }

        // Re-gathering before Camp/Zone respawn fails cleanly
        Assert.False(HuntingForagingEngine.GatherNode(game, db, "forage_sun_hare").Success);

        // Respawn restores all 4 nodes cleanly
        Assert.Equal(4, HuntingForagingEngine.RespawnForageNodes(game, db));
        Assert.All(HuntingForagingEngine.GetGroveNodes(game, db), n => Assert.True(n.IsAvailable));

        // 2) Campfire Cooking: 1 active meal at a time, replacing prior meal, zero permanent stat exploit!
        HeroRuntimeState kael = game.Party.GetHero("hero_kael")!;
        int baseMaxHp = HeroStatCalculator.ComputeHumanEffectiveMaxHp(db, game, kael);

        CookMealResult stew = CookingEngine.CookMeal(game, db, "meal_spiced_steppe_stew");
        Assert.True(stew.Success);
        Assert.Equal("meal_spiced_steppe_stew", game.Party.ActiveMealId);
        Assert.Equal((int)Math.Floor(baseMaxHp * 1.15), HeroStatCalculator.ComputeHumanEffectiveMaxHp(db, game, kael));
        Assert.Contains(stew.FavoriteBondAwards, a => a.HeroId == "hero_juno" && a.XpApplied == 10);
        Assert.Contains(stew.FavoriteBondAwards, a => a.HeroId == "hero_brenna" && a.XpApplied == 10);

        // Cooking a second meal REPLACES the first (does NOT stack +15% MaxHP permanently!)
        CookMealResult tart = CookingEngine.CookMeal(game, db, "meal_sweet_orchard_tart");
        Assert.True(tart.Success);
        Assert.Equal("meal_spiced_steppe_stew", tart.ReplacedMealId);
        Assert.Equal("meal_sweet_orchard_tart", game.Party.ActiveMealId);
        Assert.Equal(baseMaxHp, HeroStatCalculator.ComputeHumanEffectiveMaxHp(db, game, kael));
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_bastion_counter")); // 2 unique meals cooked!

        // Clearing active meal leaves zero permanent stat residue
        CookingEngine.ClearActiveMeal(game);
        Assert.Null(game.Party.ActiveMealId);
        Assert.Equal(baseMaxHp, HeroStatCalculator.ComputeHumanEffectiveMaxHp(db, game, kael));
    }

    [Fact]
    public void BattleTickedStarterHaven_PlotUpgrades_FreeResidentReassignment_ForgeCraftingAndArena()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = CoreTestFixtures.CreateDefaultGame();
        game.Zenny = 1000;

        // Verify specialty resident reduces Tier-2 build ticks by -1 (plot_forge: 3 -> 2 ticks w/ Bram; plot_arena: 4 -> 3 ticks w/ Corvo)
        Assert.Equal(2, HavenEngine.GetEffectiveUpgradeTicks(game, db, "plot_forge"));
        Assert.Equal(3, HavenEngine.GetEffectiveUpgradeTicks(game, db, "plot_arena"));

        // Free resident reassignment (0 Zenny cost, zero lockouts!)
        int zennyBeforeReassign = game.Zenny;
        ResidentAssignResult moveBram = HavenEngine.AssignResident(game, db, "resident_bram", "plot_fieldcraft");
        Assert.True(moveBram.Success);
        Assert.False(moveBram.IsSpecialtyMatch);
        Assert.Equal(zennyBeforeReassign, game.Zenny);
        Assert.Equal(3, HavenEngine.GetEffectiveUpgradeTicks(game, db, "plot_forge")); // Back to 3 without Bram

        // Reassign Bram back to plot_forge -> specialty bonus active again
        Assert.True(HavenEngine.AssignResident(game, db, "resident_bram", "plot_forge").IsSpecialtyMatch);

        // Start upgrades on plot_forge (2 ticks) and plot_fieldcraft (2 ticks w/ Tilli) and plot_arena (3 ticks w/ Corvo)
        PlotUpgradeStartResult forgeStart = HavenEngine.StartPlotUpgrade(game, db, "plot_forge");
        PlotUpgradeStartResult fieldStart = HavenEngine.StartPlotUpgrade(game, db, "plot_fieldcraft");
        PlotUpgradeStartResult arenaStart = HavenEngine.StartPlotUpgrade(game, db, "plot_arena");
        Assert.True(forgeStart.Success && forgeStart.RequiredTicks == 2);
        Assert.True(fieldStart.Success && fieldStart.RequiredTicks == 2);
        Assert.True(arenaStart.Success && arenaStart.RequiredTicks == 3);

        // Advance 2 deterministic Battle Ticks -> Forge & Fieldcraft complete Tier 2!
        HavenTickResult tick2 = HavenEngine.AdvanceBattleTicks(game, db, 2);
        Assert.Contains("plot_forge", tick2.CompletedPlotIds);
        Assert.Contains("plot_fieldcraft", tick2.CompletedPlotIds);
        Assert.Equal(2, game.Haven.GetPlotLevel("plot_forge"));
        Assert.Equal(2, game.Haven.GetPlotLevel("plot_fieldcraft"));
        Assert.Equal(1, game.Haven.GetPlotLevel("plot_arena")); // Still 1 tick left
        Assert.True(HavenEngine.IsAspectLoreTabletDecoded(game));
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_iron_rally")); // 2 plots Tier 2!

        // Advance 1 more tick (total 3) -> Arena reaches Tier 2 & Halda's 3-tick feat unlocks skill_codex_armor_crack!
        HavenTickResult tick3 = HavenEngine.AdvanceBattleTicks(game, db, 1);
        Assert.Contains("plot_arena", tick3.CompletedPlotIds);
        Assert.Equal(2, game.Haven.GetPlotLevel("plot_arena"));
        Assert.True(SkillCodexEngine.IsSkillUnlockedInCodex(game, "skill_codex_armor_crack"));

        // Artisan Forge Tier-2 crafting with Bram's 15% discount (110 * 0.85 = 93 Zenny)
        game.Party.AddItem("reagent_ember_pepper", 1);
        game.Party.AddItem("reagent_sunleaf_herb", 1);
        ForgeCraftResult craft = HavenEngine.CraftForgeRecipe(game, db, "recipe_combo_band");
        Assert.True(craft.Success, craft.Error);
        Assert.True(craft.DiscountApplied);
        Assert.Equal((int)Math.Floor(110 * 0.85), craft.GoldPaid);
        Assert.Equal("acc_combo_band", craft.OutputItemId);
        Assert.Equal(1, game.Party.GetItemCount("acc_combo_band"));

        // Arena Tier-2 Boss Rush clear grants acc_arena_crest + Corvo +15% Gold & PartyXpBank bonus!
        IReadOnlyList<ArenaChallengeDefinition> challenges = HavenEngine.GetAvailableArenaChallenges(game, db);
        Assert.Contains(challenges, c => c.Id == "arena_boss_rush");
        ArenaClearResult rushClear = HavenEngine.RecordArenaClear(game, db, "arena_boss_rush", baseGoldReward: 400, basePartyXpBankReward: 200);
        Assert.True(rushClear.Success);
        Assert.True(rushClear.IsFirstClear);
        Assert.Contains("acc_arena_crest", rushClear.RewardItemIds);
        Assert.Equal((int)Math.Round(400 * 1.15, MidpointRounding.AwayFromZero), rushClear.GoldAwarded);
        Assert.Equal((int)Math.Round(200 * 1.15, MidpointRounding.AwayFromZero), rushClear.PartyXpBankAwarded);
    }
}
