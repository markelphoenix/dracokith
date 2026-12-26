using System.Text.Json;
using System.Text.Json.Nodes;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.MetaLoops;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.World;

namespace Dracokith.Core.Tests;

public sealed class StoryProgressionAndPartySizeTests
{
    private static readonly string[] CanonicalRecruitOrder =
    [
        "hero_torin",
        "hero_lyra",
        "hero_brenna",
        "hero_juno",
        "hero_nyssa"
    ];

    // =========================================================================
    // 1. STAGE 0 SOLO KAEL — PACK_VALLEY_SCOUT VICTORY, NO STRAIN/INSIGHT LEAK,
    //    DYNAMIC "(1 hero)" LOG & 0-RESERVE DEFEAT WITHOUT CRASH
    // =========================================================================

    [Fact]
    public void SoloKael_Stage0_PackValleyScoutVictory_Dynamic1HeroLog_AndZeroReserveDefeatWithoutCrash()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = GameState.CreateStoryCampaignStart(db);

        Assert.Equal(GameStartMode.StoryCampaign, game.Progression.StartMode);
        Assert.Equal(0, game.Progression.CurrentStoryStage);
        Assert.Empty(game.Progression.CompletedStoryBeatIds);
        Assert.Equal("beat_00_valley_arrival", game.Progression.ActiveObjectiveBeatId);
        Assert.True(game.Progression.HasFeature(CanonicalFeatureFlags.BasicCombat));
        Assert.True(game.Progression.HasFeature(CanonicalFeatureFlags.HeroSkills));
        Assert.False(game.Progression.HasFeature(CanonicalFeatureFlags.ScanCodex));
        Assert.False(game.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom));
        Assert.Single(game.Party.Heroes);
        Assert.True(game.Party.HasHero("hero_kael"));
        Assert.False(game.Party.HasHero("hero_torin"));
        Assert.Equal([0, -1, -1], game.Party.FrontIndices);
        Assert.Equal([-1, -1, -1], game.Party.BackIndices);
        Assert.Empty(game.Party.UnlockedAspectIds);
        Assert.Empty(game.Mentors.UnlockedMentorIds);
        Assert.Empty(game.Bonds.AffinityScores);

        // Verify Stage 0 Resonance Spark deals damage without leaking Strain before DragonLoom/KithResonance unlock.
        CombatEngine sparkEngine = CoreTestFixtures.CreateNeutralEngine();
        CombatState sparkBattle = sparkEngine.StartBattle(game, "pack_valley_scout");
        int boarHpBefore = sparkBattle.Enemies[0].CurrentHp;
        OrderQueueResult sparkQueue = sparkEngine.QueueFrontOrder(game, sparkBattle, 0, CoreTestFixtures.SkillOrder("skill_kael_resonance_spark", 0));
        Assert.True(sparkQueue.Success, string.Join("; ", sparkQueue.Errors));
        sparkEngine.ExecuteRound(game, sparkBattle);
        Assert.True(sparkBattle.Enemies[0].CurrentHp < boarHpBefore);
        Assert.Equal(0, sparkBattle.ActiveStrain);
        Assert.Equal(0, game.Party.DelveLingeringStrain);

        // Clean Stage 0 victory against pack_valley_scout using Ember Cut (Fire weakness, <= 3 rounds).
        GameState victoryGame = GameState.CreateStoryCampaignStart(db);
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState battle = engine.StartBattle(victoryGame, "pack_valley_scout");
        Assert.Single(battle.Heroes);
        Assert.Equal([0, -1, -1], battle.FrontIndices);
        Assert.Equal([-1, -1, -1], battle.BackIndices);

        int rounds = 0;
        while (battle.Outcome == CombatOutcome.Ongoing && rounds < 10)
        {
            rounds++;
            CombatOrder order = battle.Heroes[0].CurrentAp >= 4
                ? CoreTestFixtures.SkillOrder("skill_kael_ember_cut", 0)
                : CoreTestFixtures.AttackOrder(0);
            OrderQueueResult q = engine.QueueFrontOrder(victoryGame, battle, 0, order);
            Assert.True(q.Success, string.Join("; ", q.Errors));
            engine.ExecuteRound(victoryGame, battle);
        }

        Assert.Equal(CombatOutcome.Victory, battle.Outcome);
        Assert.InRange(rounds, 1, 3);
        Assert.Contains("pack_valley_scout", victoryGame.WorldSlice.DefeatedPackIds);
        Assert.True(victoryGame.Party.GetHero("hero_kael")!.Exp > 0);
        // Weakness-Break must NOT leak Azure Rune Insight Pips while ScanCodex is locked at Stage 0.
        Assert.Empty(victoryGame.Party.SkillInsightPips);

        TelemetryEvent summary = Assert.Single(victoryGame.Telemetry.Entries, e => e.EventType == TelemetryEventType.CombatSummary);
        Assert.Contains("(1 hero)", summary.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("(all 6)", summary.Summary, StringComparison.Ordinal);

        // 0-reserve defeat must resolve cleanly to CombatOutcome.Defeat without Emergency Vault crash.
        GameState defeatGame = GameState.CreateStoryCampaignStart(db);
        CombatState defeatBattle = engine.StartBattle(defeatGame, "pack_boss_warden");
        defeatBattle.Heroes[0].CurrentHp = 1;
        Assert.False(FormationRules.ShouldTriggerEmergencyVault(defeatBattle));
        Assert.Empty(FormationRules.ExecuteEmergencyVault(defeatBattle));

        Assert.True(engine.QueueFrontOrder(defeatGame, defeatBattle, 0, CoreTestFixtures.AttackOrder(0)).Success);
        RoundExecutionResult defeatRound = engine.ExecuteRound(defeatGame, defeatBattle);

        Assert.False(FormationRules.ShouldTriggerEmergencyVault(defeatBattle));
        Assert.False(defeatRound.EmergencyVaultTriggered);
        Assert.Equal(CombatOutcome.Defeat, defeatRound.Outcome);
        Assert.Equal(CombatPhase.BattleEnded, defeatBattle.Phase);
        Assert.Equal([0, -1, -1], defeatGame.Party.FrontIndices);
        Assert.Equal([-1, -1, -1], defeatGame.Party.BackIndices);
    }

    // =========================================================================
    // 2. VARIABLE PARTY SIZE 1..6 NORMALIZATION & CLEAN COMBAT RESOLUTION
    // =========================================================================

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void VariablePartySize_1Through6_NormalizedLength3SlotArrays_AndCleanCombatResolution(int partySize)
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = GameState.CreateStoryCampaignStart(db);

        for (int i = 0; i < partySize - 1; i++)
        {
            HeroRecruitResult rec = StoryProgressionEngine.RecruitHero(game, db, CanonicalRecruitOrder[i]);
            Assert.True(rec.Success, rec.Error);
            Assert.False(rec.AlreadyRecruited);
            Assert.Equal(i + 1, rec.AssignedSlotIndex);
        }

        Assert.Equal(partySize, game.Party.Heroes.Count);
        Assert.Equal(PartyState.SlotsPerRow, game.Party.FrontIndices.Length);
        Assert.Equal(PartyState.SlotsPerRow, game.Party.BackIndices.Length);

        int[] allSlots = [.. game.Party.FrontIndices, .. game.Party.BackIndices];
        int emptyCount = allSlots.Count(s => s == PartyState.EmptySlot);
        Assert.Equal(6 - partySize, emptyCount);

        var occupied = allSlots.Where(s => s != PartyState.EmptySlot).ToList();
        Assert.Equal(partySize, occupied.Count);
        Assert.Equal(partySize, occupied.Distinct().Count());
        Assert.Equal(Enumerable.Range(0, partySize), occupied.OrderBy(x => x));

        Assert.Equal(0, game.Party.GetHeroSlotIndex("hero_kael"));
        for (int i = 0; i < CanonicalRecruitOrder.Length; i++)
        {
            int expectedSlot = i < partySize - 1 ? i + 1 : PartyState.EmptySlot;
            Assert.Equal(expectedSlot, game.Party.GetHeroSlotIndex(CanonicalRecruitOrder[i]));
        }

        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState battle = engine.StartBattle(game, "pack_valley_weak");
        Assert.Equal(partySize, battle.Heroes.Count);
        Assert.Equal(3, battle.FrontIndices.Length);
        Assert.Equal(3, battle.BackIndices.Length);

        for (int e = 0; e < battle.Enemies.Count; e++)
        {
            battle.Enemies[e].CurrentHp = 1;
        }

        for (int s = 0; s < Math.Min(3, partySize); s++)
        {
            int targetIdx = Math.Min(s, battle.Enemies.Count - 1);
            OrderQueueResult q = engine.QueueFrontOrder(game, battle, s, CoreTestFixtures.AttackOrder(targetIdx));
            Assert.True(q.Success, string.Join("; ", q.Errors));
        }

        RoundInitiativePreview preview = engine.PreviewRound(game, battle);
        Assert.Equal(Math.Min(3, partySize) + battle.Enemies.Count, preview.Ribbon.Count);

        RoundExecutionResult round = engine.ExecuteRound(game, battle);
        int safety = 0;
        while (battle.Outcome == CombatOutcome.Ongoing && safety++ < 4)
        {
            int aliveEnemy = battle.Enemies.FindIndex(e => e.IsAlive);
            for (int s = 0; s < Math.Min(3, partySize); s++)
            {
                engine.QueueFrontOrder(game, battle, s, CoreTestFixtures.AttackOrder(Math.Max(0, aliveEnemy)));
            }

            round = engine.ExecuteRound(game, battle);
        }

        Assert.Equal(CombatOutcome.Victory, battle.Outcome);
        Assert.NotNull(round.BattleEnd);
        int expectedExp = round.BattleEnd!.BaseExpPerHero;
        Assert.True(expectedExp > 0);
        foreach (HeroRuntimeState hero in game.Party.Heroes)
        {
            Assert.Equal(expectedExp, hero.Exp);
        }

        string expectedLabel = partySize == 1 ? "(1 hero)" : $"(all {partySize} heroes)";
        TelemetryEvent summary = game.Telemetry.Entries.Last(e => e.EventType == TelemetryEventType.CombatSummary);
        Assert.Contains(expectedLabel, summary.Summary, StringComparison.Ordinal);
        if (partySize < 6)
        {
            Assert.DoesNotContain("(all 6)", summary.Summary, StringComparison.Ordinal);
        }
    }

    // =========================================================================
    // 3. PARTYSTATE.ENSURESLOTARRAYSNORMALIZED REPAIR & SPARSE PRESERVATION
    // =========================================================================

    [Fact]
    public void PartyState_EnsureSlotArraysNormalized_RepairsCorruptArrays_AndPreservesValidSparseFront()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.RecruitHero(game, db, "hero_torin");

        // Corrupt lengths, out-of-range values, and duplicates.
        game.Party.FrontIndices = [0, 99];
        game.Party.BackIndices = [0, 1, 5, -9];
        game.Party.EnsureSlotArraysNormalized();

        Assert.Equal(3, game.Party.FrontIndices.Length);
        Assert.Equal(3, game.Party.BackIndices.Length);
        int[] combined = [.. game.Party.FrontIndices, .. game.Party.BackIndices];
        Assert.Equal(4, combined.Count(i => i == PartyState.EmptySlot));
        Assert.Equal(1, combined.Count(i => i == 0));
        Assert.Equal(1, combined.Count(i => i == 1));

        // All-empty Front Row with occupied Back Row promotes first Back hero into Front Slot 0.
        game.Party.FrontIndices = [-1, -1, -1];
        game.Party.BackIndices = [-1, 0, 1];
        game.Party.EnsureSlotArraysNormalized();
        Assert.Equal([0, -1, -1], game.Party.FrontIndices);
        Assert.Equal([-1, -1, 1], game.Party.BackIndices);

        // Valid sparse Front layout [-1, 0, 1] must be preserved across normalization AND JSON round-trip.
        game.Party.FrontIndices = [-1, 0, 1];
        game.Party.BackIndices = [-1, -1, -1];
        game.Party.EnsureSlotArraysNormalized();
        Assert.Equal([-1, 0, 1], game.Party.FrontIndices);
        Assert.Equal([-1, -1, -1], game.Party.BackIndices);

        string json = game.ToJson(indented: false);
        GameState restored = GameState.FromJson(json);
        Assert.Equal([-1, 0, 1], restored.Party.FrontIndices);
        Assert.Equal([-1, -1, -1], restored.Party.BackIndices);
        Assert.Equal(json, restored.ToJson(indented: false));
    }

    // =========================================================================
    // 4. FORMATIONRULES SLOT SWAPS — HERO↔EMPTY & LIVING-UNMERGED FRONT INVARIANT
    // =========================================================================

    [Fact]
    public void FormationRules_SlotSwaps_HeroToEmpty_BackToEmptyFront_AndNeverZeroLivingUnmergedFront()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();

        // 1-hero party with ReserveLanes unlocked to isolate structural Front-Row invariant.
        GameState soloGame = GameState.CreateStoryCampaignStart(db);
        PlaytestDebugService.UnlockAllFeatures(soloGame, db);
        CombatState solo = engine.StartBattle(soloGame, "pack_valley_scout");

        // Hero <-> Empty Front allowed (0 <-> 1)
        Assert.True(FormationRules.CanSwapSlots(solo, 0, 1));
        Assert.True(FormationRules.TrySwapSlots(solo, 0, 1));
        Assert.Equal([-1, 0, -1], solo.FrontIndices);
        Assert.Equal(1, solo.Heroes[0].SlotIndex);
        Assert.Null(FormationRules.GetHeroAtSlot(solo, 0));

        // Empty <-> Empty forbidden
        Assert.False(FormationRules.CanSwapSlots(solo, 0, 2));
        Assert.False(FormationRules.CanSwapSlots(solo, 0, 3));

        // Sole living Front -> Empty Back forbidden
        Assert.False(FormationRules.CanSwapSlots(solo, 1, 3));
        Assert.False(FormationRules.TrySwapSlots(solo, 1, 3));

        // 4-hero party (Stage 3): Front <-> Empty Back and Back <-> Empty Front permitted
        GameState quadGame = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(quadGame, db, 3);
        CombatState quad = engine.StartBattle(quadGame, "pack_haven_golem");
        Assert.Equal([0, 1, 2], quad.FrontIndices);
        Assert.Equal([3, -1, -1], quad.BackIndices);

        Assert.True(FormationRules.CanSwapSlots(quad, 2, 4));
        Assert.True(FormationRules.TrySwapSlots(quad, 2, 4));
        Assert.Equal([0, 1, -1], quad.FrontIndices);
        Assert.Equal([3, 2, -1], quad.BackIndices);
        Assert.Equal(4, quad.Heroes[2].SlotIndex);

        Assert.True(FormationRules.CanSwapSlots(quad, 3, 2));
        Assert.True(FormationRules.TrySwapSlots(quad, 3, 2));
        Assert.Equal([0, 1, 3], quad.FrontIndices);
        Assert.Equal([-1, 2, -1], quad.BackIndices);
        Assert.Equal(2, quad.Heroes[3].SlotIndex);

        // KO'd Front allies guard: sole living Front hero cannot move to Empty Back or swap with KO'd Back hero.
        GameState trioGame = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(trioGame, db, 2);
        PlaytestDebugService.UnlockAllFeatures(trioGame, db);
        CombatState trio = engine.StartBattle(trioGame, "pack_haven_golem");
        trio.Heroes[1].CurrentHp = 0;
        trio.Heroes[2].CurrentHp = 0;

        Assert.False(FormationRules.CanSwapSlots(trio, 0, 3));
        Assert.True(FormationRules.CanSwapSlots(trio, 1, 3));
        Assert.True(FormationRules.TrySwapSlots(trio, 1, 3)); // Move KO'd hero to Back Slot 3
        Assert.False(FormationRules.CanSwapSlots(trio, 0, 3)); // Sole living Front <-> KO'd Back forbidden!

        // Merged Bond-Hybrid partner guard: Kael + Lyra (Front), Lyra merged -> neither can move to Back Row!
        GameState bondGame = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.RecruitHero(bondGame, db, "hero_lyra");
        PlaytestDebugService.UnlockAllFeatures(bondGame, db);
        bondGame.Party.UnlockedAspectIds.Add("chassis_bond");
        CombatState bondBattle = engine.StartBattle(bondGame, "pack_haven_golem");
        TransformResult xform = AspectLoomEngine.Transform(
            db,
            bondGame,
            bondBattle,
            "chassis_bond",
            affinityId: null,
            catalystId: null,
            bondPartnerHeroId: "hero_lyra",
            rng: engine.Rng);
        Assert.True(xform.Success, string.Join("; ", xform.ValidationErrors));
        Assert.True(CoreTestFixtures.RequireHero(bondBattle, "hero_lyra").IsMerged);

        Assert.False(FormationRules.CanSwapSlots(bondBattle, 1, 3)); // Merged partner locked
        Assert.False(FormationRules.CanSwapSlots(bondBattle, 0, 3)); // Leaving only merged partner in Front forbidden!
    }

    // =========================================================================
    // 5. SWAP WITH EMPTY SLOT CLEARS ORDERS, STALE BOND TRANSFORM & REFUNDS STRAIN
    // =========================================================================

    [Fact]
    public void FormationRules_SwapWithEmptySlot_ClearsQueuedOrders_StaleBondTransform_AndRefundsStrain()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(game, db, 3);

        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_haven_golem");
        state.ActiveStrain = 60;

        // Queue Kael Bond-Hybrid Transform referencing Lyra (Slot 2), Lyra Kith Art (20 Strain), and Brenna Reserve Vent (25 Strain).
        OrderQueueResult qKael = engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.TransformOrder("chassis_bond", bondPartnerHeroId: "hero_lyra"));
        OrderQueueResult qLyra = engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.KithArtOrder("kith_lyra_radiant_squall", 0));
        OrderQueueResult qBrenna = engine.QueueReserveVent(game, state, "hero_brenna", "vent_brenna_stonewall_vent");
        Assert.True(qKael.Success, string.Join("; ", qKael.Errors));
        Assert.True(qLyra.Success, string.Join("; ", qLyra.Errors));
        Assert.True(qBrenna.Success, string.Join("; ", qBrenna.Errors));
        Assert.Equal(45, state.ReservedStrain);
        Assert.Equal(15, state.AvailableStrain);

        // Swap Front Slot 2 (Lyra) into Empty Back Slot 4 -> clears Lyra's Kith Art (refunds 20 Strain)
        // AND clears Kael's stale Bond-Hybrid Transform at Slot 0!
        Assert.True(engine.SwapSlots(game, state, 2, 4));
        Assert.Null(state.QueuedFrontOrders[2]);
        Assert.Null(state.QueuedFrontOrders[0]);
        Assert.Equal(25, state.ReservedStrain);
        Assert.Equal(35, state.AvailableStrain);

        // Swap Back Slot 3 (Brenna) into Empty Front Slot 2 -> clears Brenna's Reserve Vent (refunds 25 Strain).
        Assert.True(engine.SwapSlots(game, state, 3, 2));
        Assert.Null(state.QueuedReserveVent);
        Assert.Equal(0, state.ReservedStrain);
        Assert.Equal(60, state.AvailableStrain);
    }

    // =========================================================================
    // 6. EMERGENCY BACK-ROW VAULT FOR 0, 1, AND 2 LIVING BACK RESERVES
    // =========================================================================

    [Fact]
    public void EmergencyVault_0_1_And_2_LivingBackReserves_HandlesVacantSlotsAndRattledCleanly()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();

        // Subcase A: 0 living Back reserves (3-hero party) -> Defeat without crash
        GameState trioGame = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(trioGame, db, 2);
        CombatState trioBattle = engine.StartBattle(trioGame, "pack_boss_duelist");
        trioBattle.Heroes[0].CurrentHp = 0;
        trioBattle.Heroes[1].CurrentHp = 0;
        trioBattle.Heroes[2].CurrentHp = 1;
        Assert.True(engine.QueueFrontOrder(trioGame, trioBattle, 2, CoreTestFixtures.AttackOrder(0)).Success);
        RoundExecutionResult trioRound = engine.ExecuteRound(trioGame, trioBattle);
        Assert.False(FormationRules.ShouldTriggerEmergencyVault(trioBattle));
        Assert.False(trioRound.EmergencyVaultTriggered);
        Assert.Equal(CombatOutcome.Defeat, trioRound.Outcome);

        // Subcase B: 1 living Back reserve (4-hero party: Brenna in Slot 3)
        GameState quadGame = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(quadGame, db, 3);
        CombatState quadBattle = engine.StartBattle(quadGame, "pack_boss_duelist");
        quadBattle.Heroes[0].CurrentHp = 0;
        quadBattle.Heroes[1].CurrentHp = 0;
        quadBattle.Heroes[2].CurrentHp = 1;
        quadBattle.Heroes[2].Agl = 5; // Ensure Boss acts ahead of Lyra
        CombatantState brennaQuad = CoreTestFixtures.RequireHero(quadBattle, "hero_brenna");
        brennaQuad.ReserveAssistUsedThisRound = true; // Prevent Iron Intercept from saving Lyra
        int brennaApBefore = brennaQuad.CurrentAp;

        Assert.True(engine.QueueFrontOrder(quadGame, quadBattle, 2, CoreTestFixtures.SkillOrder("skill_lyra_windchime_rally", 0)).Success);
        RoundExecutionResult quadRound = engine.ExecuteRound(quadGame, quadBattle);
        Assert.True(quadRound.EmergencyVaultTriggered);
        Assert.Equal(CombatOutcome.Ongoing, quadRound.Outcome);
        Assert.Equal([3, -1, -1], quadBattle.FrontIndices);
        Assert.Equal([0, 1, 2], quadBattle.BackIndices);
        Assert.Equal(0, brennaQuad.SlotIndex);
        Assert.True(brennaQuad.HasStatus(StatusId.StatusRattled));
        Assert.Equal(brennaApBefore, brennaQuad.CurrentAp);

        // Subcase C: 2 living Back reserves (5-hero party: Brenna in Slot 3, Juno in Slot 4)
        GameState fiveGame = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(fiveGame, db, 4);
        CombatState fiveBattle = engine.StartBattle(fiveGame, "pack_boss_duelist");
        fiveBattle.Heroes[0].CurrentHp = 0;
        fiveBattle.Heroes[1].CurrentHp = 0;
        fiveBattle.Heroes[2].CurrentHp = 1;
        fiveBattle.Heroes[2].Agl = 5;
        CombatantState brennaFive = CoreTestFixtures.RequireHero(fiveBattle, "hero_brenna");
        CombatantState junoFive = CoreTestFixtures.RequireHero(fiveBattle, "hero_juno");
        brennaFive.ReserveAssistUsedThisRound = true;

        Assert.True(engine.QueueFrontOrder(fiveGame, fiveBattle, 2, CoreTestFixtures.AttackOrder(0)).Success);
        RoundExecutionResult fiveRound1 = engine.ExecuteRound(fiveGame, fiveBattle);
        Assert.True(fiveRound1.EmergencyVaultTriggered);
        Assert.Equal(CombatOutcome.Ongoing, fiveRound1.Outcome);
        Assert.Equal([3, 4, -1], fiveBattle.FrontIndices);
        Assert.Equal([0, 1, 2], fiveBattle.BackIndices);
        Assert.Equal(0, brennaFive.SlotIndex);
        Assert.Equal(1, junoFive.SlotIndex);
        Assert.True(brennaFive.HasStatus(StatusId.StatusRattled));
        Assert.True(junoFive.HasStatus(StatusId.StatusRattled));

        // After executing Round 2, StatusRattled expires on both vaulted heroes.
        brennaFive.CurrentHp = brennaFive.EffectiveMaxHp;
        junoFive.CurrentHp = junoFive.EffectiveMaxHp;
        CoreTestFixtures.QueueAllLivingFrontGuard(engine, fiveGame, fiveBattle);
        engine.ExecuteRound(fiveGame, fiveBattle);
        Assert.False(brennaFive.HasStatus(StatusId.StatusRattled));
        Assert.False(junoFive.HasStatus(StatusId.StatusRattled));
    }

    // =========================================================================
    // 7. F05 UNRECRUITED-HERO ISOLATION (BONDS, MEALS, VIGNETTES, BANTER, MORAL)
    // =========================================================================

    [Fact]
    public void UnrecruitedHeroIsolation_MealsVignettesBanterAndMoralChoice_NeverAffectUnrecruited()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = GameState.CreateStoryCampaignStart(db);

        // Stage 0 (Solo Kael): zero companion XP, vignettes, banter, or romance counts
        Assert.Empty(BondEngine.RecordFavoriteMealBond(game, db, "meal_spiced_steppe_stew"));
        Assert.Equal(0, game.Bonds.GetAffinityScore("hero_juno"));
        Assert.Equal(0, game.Bonds.GetAffinityScore("hero_brenna"));
        Assert.Empty(BondEngine.GetAvailableVignettes(game, db));
        Assert.False(BondEngine.CompleteVignette(game, db, "vignette_nyssa_01").Success);
        Assert.Empty(game.Bonds.SeenVignetteIds);
        Assert.Equal(0, game.Bonds.GetAffinityScore("hero_nyssa"));
        Assert.Empty(BondEngine.GetAvailableCampfireBanter(game, db));
        Assert.False(BondEngine.AddAffinity(game, db, "hero_lyra", 10).Success);
        Assert.False(BondEngine.RecordCombatSynergy(game, db, "hero_torin").Success);
        Assert.Equal(0, BondEngine.CountRomanceCompanionsAtRank(game, db, 1));

        // Stage 1 (Kael + Torin): meal_gilded_broth awards ONLY Torin; only Torin's vignette is visible
        StoryProgressionEngine.AdvanceToStoryStage(game, db, 1);
        IReadOnlyList<BondAwardResult> stage1Meal = BondEngine.RecordFavoriteMealBond(game, db, "meal_gilded_broth");
        Assert.Single(stage1Meal);
        Assert.Equal("hero_torin", stage1Meal[0].HeroId);
        Assert.Equal(10, game.Bonds.GetAffinityScore("hero_torin"));
        Assert.Equal(0, game.Bonds.GetAffinityScore("hero_lyra"));

        IReadOnlyList<BondVignetteDefinition> stage1Vignettes = BondEngine.GetAvailableVignettes(game, db);
        Assert.Equal(["vignette_torin_01"], stage1Vignettes.Select(v => v.Id).ToList());
        Assert.False(BondEngine.CompleteVignette(game, db, "vignette_lyra_01").Success);
        Assert.Empty(BondEngine.GetAvailableCampfireBanter(game, db));

        // Stage 2 (Kael + Torin + Lyra): Brenna/Juno/Nyssa still isolated
        StoryProgressionEngine.AdvanceToStoryStage(game, db, 2);
        IReadOnlyList<BondAwardResult> stage2Meal = BondEngine.RecordFavoriteMealBond(game, db, "meal_sweet_orchard_tart");
        Assert.Single(stage2Meal);
        Assert.Equal("hero_lyra", stage2Meal[0].HeroId);
        Assert.Equal(10, game.Bonds.GetAffinityScore("hero_lyra"));
        Assert.Equal(0, game.Bonds.GetAffinityScore("hero_brenna"));

        List<string> stage2VignetteIds = BondEngine.GetAvailableVignettes(game, db).Select(v => v.Id).ToList();
        Assert.Equal(["vignette_lyra_01", "vignette_torin_01"], stage2VignetteIds);

        game.Party.DelveLingeringStrain = 60;
        List<string> stage2BanterIds = BondEngine.GetAvailableCampfireBanter(game, db).Select(b => b.Id).ToList();
        Assert.Contains("banter_valley_arrival", stage2BanterIds);
        Assert.DoesNotContain("banter_ruins_strain", stage2BanterIds);
        Assert.DoesNotContain("banter_harmonious_hearth", stage2BanterIds);
        Assert.False(BondEngine.TriggerCampfireBanter(game, db, "banter_ruins_strain").Success);

        MoralChoiceResult moral = MicroContinentEngine.SelectMoralChoice(game, db, "choice_reliquary_seal", "moral_release_remnants");
        Assert.True(moral.Success);
        Assert.Single(moral.AffirmingBondAwards);
        Assert.Equal("hero_lyra", moral.AffirmingBondAwards[0].HeroId);
        Assert.Equal(0, game.Bonds.GetAffinityScore("hero_brenna"));
        Assert.DoesNotContain(moral.ReactionLines, l => string.Equals(l.Speaker, "hero_brenna", StringComparison.Ordinal));
    }

    // =========================================================================
    // 8. FULL 6-STAGE ORGANIC ARC — TRIGGERS, PREREQS, STAGE 1 ZEPHYR EDGE,
    //    LEADER-LEVEL PARITY & OBJECTIVES
    // =========================================================================

    [Fact]
    public void StoryBeats_Full6StageOrganicArc_TriggersPrerequisitesIdempotencyRecruitmentAndObjectives()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        Assert.Equal(6, db.StoryBeats.Count);
        Assert.Equal([0, 1, 2, 3, 4, 5], db.OrderedStoryBeats.Select(b => b.StageIndex).ToList());

        GameState game = GameState.CreateStoryCampaignStart(db);

        // Prerequisite gating rejects skipping ahead
        StoryBeatCompletionResult skipFail = StoryProgressionEngine.CompleteStoryBeat(game, db, "beat_02_recruit_lyra_loom");
        Assert.False(skipFail.Success);
        Assert.Empty(StoryProgressionEngine.EvaluatePendingStoryBeats(game, db, StoryBeatTriggerType.OnInteractLandmark, "npc_recruit_lyra"));

        // Beat 0: OnZoneEnter -> zone_pastoral_valley
        IReadOnlyList<StoryBeatDefinition> pending0 = StoryProgressionEngine.EvaluatePendingStoryBeats(
            game, db, StoryBeatTriggerType.OnZoneEnter, "zone_pastoral_valley");
        Assert.Equal(["beat_00_valley_arrival"], pending0.Select(b => b.Id).ToList());

        StoryBeatCompletionResult c0 = StoryProgressionEngine.CompleteStoryBeat(game, db, "beat_00_valley_arrival");
        Assert.True(c0.Success);
        Assert.False(c0.AlreadyCompleted);
        StoryBeatCompletionResult c0Dup = StoryProgressionEngine.CompleteStoryBeat(game, db, "beat_00_valley_arrival");
        Assert.True(c0Dup.Success);
        Assert.True(c0Dup.AlreadyCompleted);
        Assert.Empty(c0Dup.NewlyUnlockedFeatureFlags);

        StoryObjectiveSummary? obj0 = StoryProgressionEngine.GetCurrentObjective(game, db);
        Assert.NotNull(obj0);
        Assert.Equal("beat_01_recruit_torin", obj0!.NextBeatId);
        Assert.False(obj0.IsCampaignArcComplete);

        // Beat 1 dual triggers: BOTH OnPackDefeated("pack_valley_scout") AND OnInteractLandmark("npc_recruit_torin") match!
        Assert.Equal(
            ["beat_01_recruit_torin"],
            StoryProgressionEngine.EvaluatePendingStoryBeats(game, db, StoryBeatTriggerType.OnPackDefeated, "pack_valley_scout").Select(b => b.Id).ToList());
        Assert.Equal(
            ["beat_01_recruit_torin"],
            StoryProgressionEngine.EvaluatePendingStoryBeats(game, db, StoryBeatTriggerType.OnInteractLandmark, "npc_recruit_torin").Select(b => b.Id).ToList());

        StoryBeatCompletionResult c1 = StoryProgressionEngine.CompleteStoryBeat(game, db, "beat_01_recruit_torin");
        Assert.True(c1.Success);
        Assert.NotNull(c1.RecruitedHero);
        Assert.Equal("hero_torin", c1.RecruitedHero!.HeroId);
        Assert.Equal(1, c1.RecruitedHero.AssignedSlotIndex);
        Assert.Equal([0, 1, -1], game.Party.FrontIndices);
        Assert.Equal(1, game.Bonds.GetBondRank("hero_torin"));
        Assert.True(game.Progression.HasFeature(CanonicalFeatureFlags.ElementalCombos));
        Assert.True(game.Progression.HasFeature(CanonicalFeatureFlags.ScanCodex));
        Assert.False(game.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom));
        Assert.True(StoryProgressionEngine.CompleteStoryBeat(game, db, "beat_01_recruit_torin").AlreadyCompleted);

        // Stage 1 Duo Verification: Torin Gale Fang -> Kael Azure Crescent deterministically triggers Zephyr Edge!
        CombatEngine duoEngine = CoreTestFixtures.CreateNeutralEngine();
        CombatState duoBattle = duoEngine.StartBattle(game, "pack_valley_boars");
        Assert.True(duoEngine.QueueFrontOrder(game, duoBattle, 1, CoreTestFixtures.SkillOrder("skill_torin_gale_fang", 0)).Success);
        Assert.True(duoEngine.QueueFrontOrder(game, duoBattle, 0, CoreTestFixtures.SkillOrder("skill_kael_azure_crescent", 0)).Success);
        RoundInitiativePreview duoPreview = duoEngine.PreviewRound(game, duoBattle);
        Assert.NotEmpty(duoPreview.ChainBrackets);
        Assert.Equal("finisher_zephyr_edge", duoPreview.ChainBrackets[0].OutputComboId);
        RoundExecutionResult duoRound = duoEngine.ExecuteRound(game, duoBattle);
        Assert.Contains(duoRound.CombosTriggered, c => string.Equals(c.ComboId, "finisher_zephyr_edge", StringComparison.Ordinal));

        // Beat 2: Lyra (Slot 2) + Dragon Loom / Kith Resonance / Formations / Campfire Loops + 3 Stage-1 Aspects
        Assert.Equal(
            ["beat_02_recruit_lyra_loom"],
            StoryProgressionEngine.EvaluatePendingStoryBeats(game, db, StoryBeatTriggerType.OnInteractLandmark, "npc_recruit_lyra").Select(b => b.Id).ToList());
        StoryBeatCompletionResult c2 = StoryProgressionEngine.CompleteStoryBeat(game, db, "beat_02_recruit_lyra_loom");
        Assert.True(c2.Success);
        Assert.Equal("hero_lyra", c2.RecruitedHero!.HeroId);
        Assert.Equal(2, c2.RecruitedHero.AssignedSlotIndex);
        Assert.Equal([0, 1, 2], game.Party.FrontIndices);
        Assert.Equal([-1, -1, -1], game.Party.BackIndices);
        Assert.True(game.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom));
        Assert.True(game.Progression.HasFeature(CanonicalFeatureFlags.KithResonance));
        Assert.True(game.Progression.HasFeature(CanonicalFeatureFlags.Formations));
        Assert.True(game.Progression.HasFeature(CanonicalFeatureFlags.CampfireLoops));
        Assert.Contains("chassis_whelp", game.Party.UnlockedAspectIds);
        Assert.Contains("affinity_ember", game.Party.UnlockedAspectIds);
        Assert.Contains("affinity_gale", game.Party.UnlockedAspectIds);
        Assert.False(game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes));
        Assert.False(StoryProgressionEngine.IsZoneAccessible(game, db, "zone_frontier_haven"));

        // Beat 3: Brenna (Back Slot 3) + Reserve Lanes / Haven / Mentors / Fast Travel + Haven Zone + Halda + Vanguard/Bond
        StoryBeatCompletionResult c3 = StoryProgressionEngine.CompleteStoryBeat(game, db, "beat_03_recruit_brenna_reserve");
        Assert.True(c3.Success);
        Assert.Equal("hero_brenna", c3.RecruitedHero!.HeroId);
        Assert.Equal(3, c3.RecruitedHero.AssignedSlotIndex);
        Assert.True(c3.RecruitedHero.AssignedToBackRow);
        Assert.Equal([3, -1, -1], game.Party.BackIndices);
        Assert.True(game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes));
        Assert.True(game.Progression.HasFeature(CanonicalFeatureFlags.HavenHub));
        Assert.True(game.Progression.HasFeature(CanonicalFeatureFlags.MentorsCodex));
        Assert.True(game.Progression.HasFeature(CanonicalFeatureFlags.FastTravel));
        Assert.True(StoryProgressionEngine.IsZoneAccessible(game, db, "zone_frontier_haven"));
        Assert.False(StoryProgressionEngine.IsZoneAccessible(game, db, "zone_ancient_ruins"));
        Assert.Contains("mentor_halda", game.Mentors.UnlockedMentorIds);
        Assert.Contains("chassis_vanguard", game.Party.UnlockedAspectIds);
        Assert.Contains("chassis_bond", game.Party.UnlockedAspectIds);

        // Level Kael to Lv 12 BEFORE Beat 4 to prove leader-level recruitment parity (zero bench rot!).
        HeroRuntimeState kael = game.Party.GetHero("hero_kael")!;
        MentorEngine.ApplyLevelUp(kael, db, game);
        MentorEngine.ApplyLevelUp(kael, db, game);
        Assert.Equal(12, kael.Level);

        // Beat 4: Juno joins at Lv 12 in Back Slot 4 + Cozy Loops + Osric + Invert/Ascend Catalysts
        StoryBeatCompletionResult c4 = StoryProgressionEngine.CompleteStoryBeat(game, db, "beat_04_recruit_juno");
        Assert.True(c4.Success);
        Assert.Equal("hero_juno", c4.RecruitedHero!.HeroId);
        Assert.Equal(12, c4.RecruitedHero.Level);
        Assert.Equal(4, c4.RecruitedHero.AssignedSlotIndex);
        HeroRuntimeState juno = game.Party.GetHero("hero_juno")!;
        Assert.Equal(11, juno.MentorHistory.Sum(s => s.Levels));
        Assert.Equal(db.Heroes["hero_juno"].BaseStatsLv1 + db.Heroes["hero_juno"].GrowthPerLevel.Scale(11), MentorEngine.ComputeHeroBaseStats(juno, db));
        Assert.Equal("wpn_juno_carbine", game.Party.GetWeaponId("hero_juno"));
        Assert.Equal("arm_gearwright_coat", game.Party.GetArmorId("hero_juno"));
        Assert.True(game.Progression.HasFeature(CanonicalFeatureFlags.CozyLoops));
        Assert.Contains("mentor_osric", game.Mentors.UnlockedMentorIds);
        Assert.Contains("catalyst_invert", game.Party.UnlockedAspectIds);
        Assert.Contains("catalyst_ascend", game.Party.UnlockedAspectIds);

        // Beat 5: Nyssa joins at Lv 12 in Back Slot 5 -> Full 6-hero 3+3 roster + Ruins + Tide + Vess
        StoryBeatCompletionResult c5 = StoryProgressionEngine.CompleteStoryBeat(game, db, "beat_05_recruit_nyssa_bond");
        Assert.True(c5.Success);
        Assert.Equal("hero_nyssa", c5.RecruitedHero!.HeroId);
        Assert.Equal(12, c5.RecruitedHero.Level);
        Assert.Equal(5, c5.RecruitedHero.AssignedSlotIndex);
        Assert.Equal(6, game.Party.Heroes.Count);
        Assert.Equal([0, 1, 2], game.Party.FrontIndices);
        Assert.Equal([3, 4, 5], game.Party.BackIndices);
        Assert.True(StoryProgressionEngine.IsZoneAccessible(game, db, "zone_ancient_ruins"));
        Assert.Contains("affinity_tide", game.Party.UnlockedAspectIds);
        Assert.Contains("mentor_vess", game.Mentors.UnlockedMentorIds);
        Assert.Equal(6, game.Progression.CompletedStoryBeatIds.Count);
        Assert.Null(game.Progression.ActiveObjectiveBeatId);
        foreach (string flag in CanonicalFeatureFlags.AllList)
        {
            Assert.True(game.Progression.HasFeature(flag), $"Expected flag '{flag}' unlocked by Stage 5.");
        }

        StoryObjectiveSummary? finalObj = StoryProgressionEngine.GetCurrentObjective(game, db);
        Assert.NotNull(finalObj);
        Assert.True(finalObj!.IsCampaignArcComplete);
        Assert.Null(finalObj.NextBeatId);
    }

    // =========================================================================
    // 9. RECRUITHERO EXACT LV-10 STAT PARITY, GEAR & DUPLICATE PROTECTION
    // =========================================================================

    [Fact]
    public void RecruitHero_Lv10ExactStatParity_StarterEquipment_AndDuplicateProtection()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = GameState.CreateStoryCampaignStart(db);

        foreach (string heroId in CanonicalRecruitOrder)
        {
            HeroRecruitResult rec = StoryProgressionEngine.RecruitHero(game, db, heroId);
            Assert.True(rec.Success);
            Assert.False(rec.AlreadyRecruited);

            HeroRuntimeState runtime = game.Party.GetHero(heroId)!;
            HeroDefinition def = db.Heroes[heroId];

            Assert.Equal(10, runtime.Level);
            Assert.Equal(def.SliceLv10Stats, MentorEngine.ComputeHeroBaseStats(runtime, db));
            Assert.Equal(def.DefaultEquipment.WeaponId, game.Party.GetWeaponId(heroId));
            Assert.Equal(def.DefaultEquipment.ArmorId, game.Party.GetArmorId(heroId));
            Assert.Equal(def.DefaultEquipment.AccessoryId, game.Party.GetAccessoryId(heroId));
            Assert.Equal(MentorEngine.ComputeEffectiveMaxHp(game, db, runtime), runtime.CurrentHp);
            Assert.Equal(MentorEngine.ComputeEffectiveMaxAp(game, db, runtime), runtime.CurrentAp);
        }

        int countBefore = game.Party.Heroes.Count;
        HeroRecruitResult dup = StoryProgressionEngine.RecruitHero(game, db, "hero_torin");
        Assert.True(dup.Success);
        Assert.True(dup.AlreadyRecruited);
        Assert.Equal(1, dup.AssignedSlotIndex);
        Assert.Equal(countBefore, game.Party.Heroes.Count);
    }

    // =========================================================================
    // 10. F08 COMBAT ENGINE FEATURE GATES + MID-BATTLE LIVE UNLOCK
    // =========================================================================

    [Fact]
    public void FeatureGates_CombatEngine_RejectsLockedMechanics_AndRespectsMidBattleLiveUnlock()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();

        // Stage 0 checks: Scan, Formations, DragonLoom, KithResonance, ReserveLanes, Guard-Observe blocked
        GameState game = GameState.CreateStoryCampaignStart(db);
        game.Party.UnlockedAspectIds.Add("chassis_whelp"); // Manually unlocked aspect still gated by DragonLoom flag!
        CombatState stage0 = engine.StartBattle(game, "pack_valley_scout");

        Assert.False(engine.ExecuteFreeScan(game, stage0, 0).Success);
        Assert.False(engine.QueueFrontOrder(game, stage0, 0, new CombatOrder { ActionType = CombatActionType.Scan, TargetIndex = 0 }).Success);
        Assert.False(engine.SwitchFormation(game, stage0, FormationType.Vanguard));
        Assert.False(engine.QueueFrontOrder(game, stage0, 0, CoreTestFixtures.TransformOrder("chassis_whelp")).Success);
        Assert.False(AspectLoomEngine.PreviewSplice(db, game, stage0, "chassis_whelp").IsValid);
        Assert.False(engine.SwapSlots(stage0, 0, 3));
        Assert.False(engine.SwapSlots(game, stage0, 0, 3));

        // Guard-Observe at Stage 0 must NOT award Azure Rune Insight Pips while ScanCodex is locked.
        Assert.True(engine.QueueFrontOrder(game, stage0, 0, CoreTestFixtures.GuardOrder()).Success);
        engine.ExecuteRound(game, stage0);
        Assert.Empty(game.Party.SkillInsightPips);

        // HeroSkills lock test: stripping HeroSkills rejects Skill orders while Attack/Guard still succeed.
        GameState noSkillsGame = GameState.CreateStoryCampaignStart(db);
        noSkillsGame.Progression.UnlockedFeatureFlags.Clear();
        noSkillsGame.Progression.UnlockedFeatureFlags.Add(CanonicalFeatureFlags.BasicCombat);
        CombatState noSkillsBattle = engine.StartBattle(noSkillsGame, "pack_valley_scout");
        Assert.False(engine.QueueFrontOrder(noSkillsGame, noSkillsBattle, 0, CoreTestFixtures.SkillOrder("skill_kael_ember_cut", 0)).Success);
        Assert.True(engine.QueueFrontOrder(noSkillsGame, noSkillsBattle, 0, CoreTestFixtures.AttackOrder(0)).Success);
        Assert.True(engine.QueueFrontOrder(noSkillsGame, noSkillsBattle, 0, CoreTestFixtures.GuardOrder()).Success);

        // ElementalCombos lock test with 2 heroes: PreviewRound has empty ChainBrackets & ExecuteRound triggers 0 combos.
        GameState noComboGame = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.RecruitHero(noComboGame, db, "hero_torin");
        CombatState noComboBattle = engine.StartBattle(noComboGame, "pack_valley_boars");
        Assert.True(engine.QueueFrontOrder(noComboGame, noComboBattle, 1, CoreTestFixtures.SkillOrder("skill_torin_gale_fang", 0)).Success);
        Assert.True(engine.QueueFrontOrder(noComboGame, noComboBattle, 0, CoreTestFixtures.SkillOrder("skill_kael_azure_crescent", 0)).Success);
        Assert.Empty(engine.PreviewRound(noComboGame, noComboBattle).ChainBrackets);
        RoundExecutionResult noComboRound = engine.ExecuteRound(noComboGame, noComboBattle);
        Assert.Empty(noComboRound.CombosTriggered);

        // Stage 1: Scan & ElementalCombos unlock; DragonLoom, KithResonance, Formations, ReserveLanes still locked
        GameState stageGame = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(stageGame, db, 1);
        CombatState stage1 = engine.StartBattle(stageGame, "pack_valley_boars");
        stage1.ActiveStrain = 40;
        Assert.True(engine.ExecuteFreeScan(stageGame, stage1, 0).Success);
        Assert.True(engine.SwapSlots(stage1, 0, 1)); // Front <-> Front permitted
        Assert.False(engine.SwapSlots(stage1, 1, 3)); // Back Row still gated by ReserveLanes
        Assert.False(engine.SwitchFormation(stageGame, stage1, FormationType.Vanguard));
        Assert.False(engine.QueueFrontOrder(stageGame, stage1, 1, CoreTestFixtures.KithArtOrder("kith_torin_gale_rend", 0)).Success);

        // Stage 2: DragonLoom, KithResonance, Formations unlock; ReserveLanes still locked
        StoryProgressionEngine.AdvanceToStoryStage(stageGame, db, 2);
        // Recruit Brenna manually into Back Slot 3 WITHOUT unlocking ReserveLanes to verify ReserveVent gate!
        StoryProgressionEngine.RecruitHero(stageGame, db, "hero_brenna");
        CombatState stage2 = engine.StartBattle(stageGame, "pack_haven_golem");
        stage2.ActiveStrain = 60;
        Assert.True(engine.SwitchFormation(stageGame, stage2, FormationType.Vanguard));
        Assert.True(engine.QueueFrontOrder(stageGame, stage2, 0, CoreTestFixtures.TransformOrder("chassis_whelp")).Success);
        Assert.True(engine.QueueFrontOrder(stageGame, stage2, 1, CoreTestFixtures.KithArtOrder("kith_torin_gale_rend", 0)).Success);
        Assert.False(engine.SwapSlots(stage2, 2, 3)); // Back-Row swap still locked!
        Assert.False(engine.QueueReserveVent(stageGame, stage2, "hero_brenna", "vent_brenna_stonewall_vent").Success);

        // Mid-battle live F1 unlock via BoundProgression immediately enables 3-arg SwapSlots & QueueReserveVent!
        PlaytestDebugService.UnlockAllFeatures(stageGame, db);
        Assert.True(engine.SwapSlots(stage2, 2, 4)); // Live BoundProgression check without restarting battle!
        Assert.True(engine.QueueReserveVent(stageGame, stage2, "hero_brenna", "vent_brenna_stonewall_vent").Success);
    }

    // =========================================================================
    // 11. F08 ZONE TRAVEL & FAST-TRAVEL GATING + DEBUG BYPASS
    // =========================================================================

    [Fact]
    public void FeatureGates_TravelToZone_EnforcesIsZoneAccessible_UnlessBypassedOrDebugWarped()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = GameState.CreateStoryCampaignStart(db);

        Assert.True(StoryProgressionEngine.IsZoneAccessible(game, db, "zone_pastoral_valley"));
        Assert.False(StoryProgressionEngine.IsZoneAccessible(game, db, "zone_frontier_haven"));
        Assert.False(StoryProgressionEngine.IsZoneAccessible(game, db, "zone_ancient_ruins"));
        Assert.Equal(["zone_pastoral_valley"], MicroContinentEngine.GetFastTravelDestinations(game, db).Select(z => z.Id).ToList());

        Assert.False(MicroContinentEngine.TravelToZone(game, db, "zone_frontier_haven", viaFastTravelMap: false).Success);
        Assert.False(MicroContinentEngine.TravelToZone(game, db, "zone_ancient_ruins", viaFastTravelMap: true).Success);
        Assert.False(MicroContinentEngine.UseCampFastBeacon(game, db).Success);
        Assert.Equal("zone_pastoral_valley", game.ActiveZoneId);

        // Explicit bypassProgressionGate: true and PlaytestDebugService warps succeed at Stage 0.
        Assert.True(MicroContinentEngine.TravelToZone(game, db, "zone_ancient_ruins", viaFastTravelMap: true, bypassProgressionGate: true).Success);
        Assert.Equal("zone_ancient_ruins", game.ActiveZoneId);
        Assert.True(PlaytestDebugService.WarpToZone(game, db, "zone_pastoral_valley").Success);
        Assert.True(PlaytestDebugService.WarpToPoint(game, db, "plot_forge").Success);
        Assert.Equal("zone_frontier_haven", game.ActiveZoneId);
        Assert.True(PlaytestDebugService.WarpToZone(game, db, "zone_pastoral_valley").Success);

        // Stage 3 unlocks Haven & FastTravel/Camp Beacon; Ruins still locked.
        StoryProgressionEngine.AdvanceToStoryStage(game, db, 3);
        Assert.True(MicroContinentEngine.UseCampFastBeacon(game, db).Success);
        Assert.Equal("zone_frontier_haven", game.ActiveZoneId);
        Assert.False(MicroContinentEngine.TravelToZone(game, db, "zone_ancient_ruins", viaFastTravelMap: true).Success);

        // Stage 5 unlocks Ancient Ruins.
        StoryProgressionEngine.AdvanceToStoryStage(game, db, 5);
        Assert.True(MicroContinentEngine.TravelToZone(game, db, "zone_ancient_ruins", viaFastTravelMap: true).Success);
        Assert.Equal("zone_ancient_ruins", game.ActiveZoneId);
        Assert.Equal(3, MicroContinentEngine.GetFastTravelDestinations(game, db).Count);
    }

    // =========================================================================
    // 12. F07 BALANCE DATA VALIDATION — INVALID REFS & PREREQUISITE CYCLES
    // =========================================================================

    [Fact]
    public void BalanceDataLoader_Validate_RejectsInvalidStoryBeatReferencesAndPrerequisiteCycles()
    {
        BalanceDatabase baseDb = CoreTestFixtures.Database;
        Assert.True(BalanceDataLoader.Validate(baseDb).IsValid);

        static BalanceDatabase CloneWithBeats(BalanceDatabase src, IReadOnlyList<StoryBeatDefinition> beats) =>
            new(
                src.SourceDirectory,
                src.LoadedAtUtc,
                src.HeroesFile,
                src.SkillsFile,
                src.AspectsFile,
                src.EnemiesFile,
                src.MentorsFile,
                src.ItemsAndCraftingFile,
                src.HavenFile,
                src.WorldSliceFile with { StoryBeats = beats });

        // Case 1: Invalid zone, hero, feature flag, aspect, mentor, unlock zone, trigger target, empty dialogue, missing prereq
        var brokenBeat = new StoryBeatDefinition
        {
            Id = "beat_broken",
            StageIndex = 0,
            Title = "Broken Beat",
            ZoneId = "zone_bogus",
            TriggerType = StoryBeatTriggerType.OnPackDefeated,
            TriggerTargetId = "pack_bogus",
            PrerequisiteBeatIds = ["beat_does_not_exist"],
            RecruitHeroId = "hero_bogus",
            UnlocksFeatureFlags = ["feature_unknown_xyz"],
            UnlocksZoneIds = ["zone_bogus_unlock"],
            UnlocksAspectIds = ["aspect_bogus"],
            UnlocksMentorIds = ["mentor_bogus"],
            DialogueLines = []
        };

        BalanceValidationResult brokenResult = BalanceDataLoader.Validate(CloneWithBeats(baseDb, [brokenBeat]));
        Assert.False(brokenResult.IsValid);
        string joinedBroken = string.Join("\n", brokenResult.Errors);
        Assert.Contains("zone_bogus", joinedBroken);
        Assert.Contains("hero_bogus", joinedBroken);
        Assert.Contains("feature_unknown_xyz", joinedBroken);
        Assert.Contains("aspect_bogus", joinedBroken);
        Assert.Contains("mentor_bogus", joinedBroken);
        Assert.Contains("zone_bogus_unlock", joinedBroken);
        Assert.Contains("pack_bogus", joinedBroken);
        Assert.Contains("beat_does_not_exist", joinedBroken);
        Assert.Contains("dialogue_lines", joinedBroken);

        // Case 2: Self-cycle and 2-node prerequisite cycle caught by 3-color DFS
        var beatA = new StoryBeatDefinition
        {
            Id = "beat_cycle_a",
            StageIndex = 0,
            Title = "Cycle A",
            ZoneId = "zone_pastoral_valley",
            TriggerType = StoryBeatTriggerType.Manual,
            PrerequisiteBeatIds = ["beat_cycle_b"],
            DialogueLines = [new DialogueLine { Speaker = "hero_kael", Text = "A" }]
        };
        var beatB = new StoryBeatDefinition
        {
            Id = "beat_cycle_b",
            StageIndex = 1,
            Title = "Cycle B",
            ZoneId = "zone_pastoral_valley",
            TriggerType = StoryBeatTriggerType.Manual,
            PrerequisiteBeatIds = ["beat_cycle_a"],
            DialogueLines = [new DialogueLine { Speaker = "hero_kael", Text = "B" }]
        };
        var beatSelf = new StoryBeatDefinition
        {
            Id = "beat_cycle_self",
            StageIndex = 2,
            Title = "Self Cycle",
            ZoneId = "zone_pastoral_valley",
            TriggerType = StoryBeatTriggerType.Manual,
            PrerequisiteBeatIds = ["beat_cycle_self"],
            DialogueLines = [new DialogueLine { Speaker = "hero_kael", Text = "Self" }]
        };

        BalanceValidationResult cycleResult = BalanceDataLoader.Validate(CloneWithBeats(baseDb, [beatA, beatB, beatSelf]));
        Assert.False(cycleResult.IsValid);
        string joinedCycle = string.Join("\n", cycleResult.Errors);
        Assert.Contains("cycle", joinedCycle, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("beat_cycle_a", joinedCycle);
        Assert.Contains("beat_cycle_self", joinedCycle);
    }

    // =========================================================================
    // 13. BYTE-EXACT JSON ROUND-TRIP FOR STORY CAMPAIGN STAGES 0, 3, 5
    // =========================================================================

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(5)]
    public void JsonSnapshot_StoryCampaignStages0_3_5_ByteExactRoundTrip(int stageIndex)
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = GameState.CreateStoryCampaignStart(db);
        if (stageIndex > 0)
        {
            StoryProgressionEngine.AdvanceToStoryStage(game, db, stageIndex);
        }

        string snap1 = PlaytestDebugService.SaveSnapshot(game);
        GameState restored = PlaytestDebugService.LoadSnapshot(snap1);
        string snap2 = PlaytestDebugService.SaveSnapshot(restored);

        Assert.Equal(snap1, snap2);
        Assert.Equal(GameStartMode.StoryCampaign, restored.Progression.StartMode);
        Assert.Equal(game.Progression.CurrentStoryStage, restored.Progression.CurrentStoryStage);
        Assert.Equal(game.Progression.CompletedStoryBeatIds, restored.Progression.CompletedStoryBeatIds);
        Assert.Equal(game.Progression.UnlockedFeatureFlags, restored.Progression.UnlockedFeatureFlags);
        Assert.Equal(game.Progression.UnlockedZoneIds, restored.Progression.UnlockedZoneIds);
        Assert.Equal(game.Progression.ActiveObjectiveBeatId, restored.Progression.ActiveObjectiveBeatId);
        Assert.Equal(game.Party.Heroes.Count, restored.Party.Heroes.Count);
        Assert.Equal(game.Party.FrontIndices, restored.Party.FrontIndices);
        Assert.Equal(game.Party.BackIndices, restored.Party.BackIndices);
    }

    // =========================================================================
    // 14. LEGACY V1 SAVE COMPATIBILITY & DIALOGUELINE.EXPRESSION ROUND-TRIP
    // =========================================================================

    [Fact]
    public void JsonSnapshot_LegacyV1SaveWithoutProgressionProperty_DeserializesAsSandbox_AndDialogueExpressionRoundTrips()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState sandbox = GameState.CreateVerticalSliceDefault(db);
        string json = sandbox.ToJson(indented: false);

        JsonObject root = JsonNode.Parse(json)!.AsObject();
        Assert.True(root.Remove("progression"));
        string v1Json = root.ToJsonString();

        GameState restored = GameState.FromJson(v1Json);
        Assert.Equal(GameStartMode.VerticalSliceSandbox, restored.Progression.StartMode);
        foreach (string flag in CanonicalFeatureFlags.AllList)
        {
            Assert.True(restored.Progression.HasFeature(flag));
        }

        foreach (string zoneId in db.Zones.Keys)
        {
            Assert.True(StoryProgressionEngine.IsZoneAccessible(restored, db, zoneId));
        }

        Assert.True(MicroContinentEngine.TravelToZone(restored, db, "zone_ancient_ruins", viaFastTravelMap: true).Success);
        Assert.Equal([0, 1, 2], restored.Party.FrontIndices);
        Assert.Equal([3, 4, 5], restored.Party.BackIndices);

        // DialogueLine.Expression defaults to "neutral" when omitted and preserves non-neutral expressions.
        JsonSerializerOptions opts = BalanceDataLoader.CreateJsonOptions(writeIndented: false);
        DialogueLine legacyLine = JsonSerializer.Deserialize<DialogueLine>("{\"speaker\":\"hero_kael\",\"text\":\"Hello\"}", opts)!;
        Assert.Equal("neutral", legacyLine.Expression);
        string legacySerialized = JsonSerializer.Serialize(legacyLine, opts);
        Assert.DoesNotContain("expression", legacySerialized, StringComparison.Ordinal);

        DialogueLine happyLine = JsonSerializer.Deserialize<DialogueLine>("{\"speaker\":\"hero_torin\",\"text\":\"Hah!\",\"expression\":\"happy\"}", opts)!;
        Assert.Equal("happy", happyLine.Expression);
        string happySerialized = JsonSerializer.Serialize(happyLine, opts);
        Assert.Contains("\"expression\":\"happy\"", happySerialized, StringComparison.Ordinal);
        DialogueLine happyRoundTrip = JsonSerializer.Deserialize<DialogueLine>(happySerialized, opts)!;
        Assert.Equal("happy", happyRoundTrip.Expression);
    }

    // =========================================================================
    // 15. F08 PLAYTEST DEBUG SERVICE CAMPAIGN HELPERS STRICT IDEMPOTENCY
    // =========================================================================

    [Fact]
    public void PlaytestDebugService_CampaignHelpers_RecruitAll_UnlockFeatures_AdvanceStage_UnlockAll_AreStrictlyIdempotent()
    {
        BalanceDatabase db = CoreTestFixtures.Database;

        // Subcase A: RecruitAllHeroes
        GameState gRecruit = GameState.CreateStoryCampaignStart(db);
        Assert.Equal(5, PlaytestDebugService.RecruitAllHeroes(gRecruit, db));
        Assert.Equal(6, gRecruit.Party.Heroes.Count);
        Assert.Equal([0, 1, 2], gRecruit.Party.FrontIndices);
        Assert.Equal([3, 4, 5], gRecruit.Party.BackIndices);
        Assert.Equal(0, PlaytestDebugService.RecruitAllHeroes(gRecruit, db));
        Assert.Equal(6, gRecruit.Party.Heroes.Count);

        // Subcase B: UnlockAllFeatures
        GameState gFeat = GameState.CreateStoryCampaignStart(db);
        int newlyUnlocked = PlaytestDebugService.UnlockAllFeatures(gFeat, db);
        Assert.Equal(CanonicalFeatureFlags.All.Count - 2, newlyUnlocked);
        Assert.Equal(0, PlaytestDebugService.UnlockAllFeatures(gFeat, db));
        Assert.Equal(CanonicalFeatureFlags.All.Count, gFeat.Progression.UnlockedFeatureFlags.Count);
        Assert.Equal(3, gFeat.Progression.UnlockedZoneIds.Count);

        // Subcase C: AdvanceToStoryStage
        GameState gStage = GameState.CreateStoryCampaignStart(db);
        Assert.Equal(3, PlaytestDebugService.AdvanceToStoryStage(gStage, db, 3));
        Assert.Equal(4, gStage.Party.Heroes.Count);
        Assert.True(StoryProgressionEngine.IsZoneAccessible(gStage, db, "zone_frontier_haven"));
        Assert.False(StoryProgressionEngine.IsZoneAccessible(gStage, db, "zone_ancient_ruins"));
        string stage3Snap1 = PlaytestDebugService.SaveSnapshot(gStage);
        Assert.Equal(3, PlaytestDebugService.AdvanceToStoryStage(gStage, db, 3));
        Assert.Equal(stage3Snap1, PlaytestDebugService.SaveSnapshot(gStage));

        Assert.Equal(5, PlaytestDebugService.AdvanceToStoryStage(gStage, db, 5));
        Assert.Equal(6, gStage.Party.Heroes.Count);
        Assert.Equal(6, gStage.Progression.CompletedStoryBeatIds.Count);
        Assert.True(StoryProgressionEngine.IsZoneAccessible(gStage, db, "zone_ancient_ruins"));

        // Subcase D: UnlockAllVerticalSliceContent idempotency + Zenny/TotalBattleTicks preservation
        GameState gAll = GameState.CreateStoryCampaignStart(db);
        PlaytestDebugService.UnlockAllVerticalSliceContent(gAll, db);
        string snapAfterFirst = PlaytestDebugService.SaveSnapshot(gAll);
        PlaytestDebugService.UnlockAllVerticalSliceContent(gAll, db);
        string snapAfterSecond = PlaytestDebugService.SaveSnapshot(gAll);

        Assert.Equal(snapAfterFirst, snapAfterSecond);
        Assert.Equal(6, gAll.Party.Heroes.Count);
        Assert.Equal(CanonicalFeatureFlags.All.Count, gAll.Progression.UnlockedFeatureFlags.Count);
        Assert.Equal(3, gAll.Progression.UnlockedZoneIds.Count);
        Assert.Equal(db.AllAspectIds.Count, gAll.Party.UnlockedAspectIds.Count);
        Assert.Equal(db.Mentors.Count, gAll.Mentors.UnlockedMentorIds.Count);
        Assert.Equal(250, gAll.Zenny);
        Assert.Equal(0, gAll.Haven.TotalBattleTicks);
    }

    // =========================================================================
    // 16. REGRESSION TESTS FOR ITERATION 1 ADVERSARIAL DEFECTS (C1-D1..D6, C2-D1..D4)
    // =========================================================================

    [Fact]
    public void Regression_C1_D1_KithAndReserveVentValidation_RespectsBoundAndSerializedFlagsWhenGameIsNull()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        JsonSerializerOptions opts = BalanceDataLoader.CreateJsonOptions(writeIndented: false);

        // Stage 1: feature_kith_resonance is LOCKED; 4-arg ValidateKithArtOrder (game = null) MUST reject.
        GameState stage1Game = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(stage1Game, db, 1);
        CombatState stage1Combat = engine.StartBattle(stage1Game, "pack_valley_boars");
        stage1Combat.ActiveStrain = 60;
        Assert.False(stage1Combat.AllowKithResonance);
        Assert.False(stage1Combat.IsKithResonanceAllowed);

        KithArtValidationResult kithLocked = KithResonanceEngine.ValidateKithArtOrder(
            db, stage1Combat, "hero_torin", "kith_torin_gale_rend");
        Assert.False(kithLocked.IsValid);
        Assert.Contains(kithLocked.Errors, e => e.Contains("feature_kith_resonance", StringComparison.Ordinal));

        // After CombatState JSON round-trip (BoundProgression == null), AllowKithResonance == false still blocks!
        CombatState stage1RoundTrip = JsonSerializer.Deserialize<CombatState>(
            JsonSerializer.Serialize(stage1Combat, opts), opts)!;
        Assert.False(stage1RoundTrip.AllowKithResonance);
        Assert.False(stage1RoundTrip.IsKithResonanceAllowed);
        Assert.False(KithResonanceEngine.ValidateKithArtOrder(
            db, stage1RoundTrip, "hero_torin", "kith_torin_gale_rend").IsValid);

        // Stage 2 + manual Brenna: feature_reserve_lanes is LOCKED; 4-arg ValidateReserveVentOrder MUST reject.
        GameState stage2Game = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(stage2Game, db, 2);
        StoryProgressionEngine.RecruitHero(stage2Game, db, "hero_brenna");
        CombatState stage2Combat = engine.StartBattle(stage2Game, "pack_haven_golem");
        stage2Combat.ActiveStrain = 60;
        Assert.False(stage2Combat.AllowReserveLanes);
        Assert.True(stage2Combat.AllowKithResonance);

        ReserveVentValidationResult ventLocked = KithResonanceEngine.ValidateReserveVentOrder(
            db, stage2Combat, "hero_brenna", "vent_brenna_stonewall_vent");
        Assert.False(ventLocked.IsValid);
        Assert.Contains(ventLocked.Errors, e => e.Contains("feature_reserve_lanes", StringComparison.Ordinal));

        CombatState stage2RoundTrip = JsonSerializer.Deserialize<CombatState>(
            JsonSerializer.Serialize(stage2Combat, opts), opts)!;
        Assert.False(stage2RoundTrip.AllowReserveLanes);
        Assert.True(stage2RoundTrip.AllowKithResonance);
        Assert.False(KithResonanceEngine.ValidateReserveVentOrder(
            db, stage2RoundTrip, "hero_brenna", "vent_brenna_stonewall_vent").IsValid);

        // Live mid-battle unlock via BoundProgression immediately permits 4-arg validation; standalone defaults true.
        PlaytestDebugService.UnlockAllFeatures(stage2Game, db);
        Assert.True(stage2Combat.IsReserveLanesAllowed);
        Assert.True(KithResonanceEngine.ValidateReserveVentOrder(
            db, stage2Combat, "hero_brenna", "vent_brenna_stonewall_vent").IsValid);

        var standalone = new CombatState();
        Assert.True(standalone.AllowKithResonance);
        Assert.True(standalone.IsKithResonanceAllowed);
    }

    [Fact]
    public void Regression_C1_D2_SpeedExTurnOrderSelector_BlocksLockedKithArtSkillDragonAndTransformOrders()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();

        // Subcase A: Stage 1 (Kael + Torin, KithResonance & DragonLoom locked) — locked KithArt on Speed EX falls back to basic Attack.
        GameState stage1 = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(stage1, db, 1);
        CombatState battleA = engine.StartBattle(stage1, "pack_valley_weak");
        foreach (CombatantState e in battleA.Enemies)
        {
            e.MaxHp = 5000;
            e.EffectiveMaxHp = 5000;
            e.CurrentHp = 5000;
        }
        battleA.ActiveStrain = 50;
        int torinApBefore = battleA.Heroes[1].CurrentAp;

        Assert.True(engine.QueueFrontOrder(stage1, battleA, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(stage1, battleA, 1, CoreTestFixtures.GuardOrder()).Success);
        RoundExecutionResult roundA = engine.ExecuteRound(
            stage1,
            battleA,
            exTurnOrderSelector: (h, _) => h.DefinitionId == "hero_torin"
                ? new CombatOrder
                {
                    ActorId = h.Id,
                    ActorSlotIndex = h.SlotIndex,
                    IsPlayer = true,
                    ActionType = CombatActionType.KithArt,
                    SkillId = "kith_torin_gale_rend",
                    TargetIndex = 0
                }
                : null);

        Assert.Contains("hero_torin", roundA.ExTurnActors);
        Assert.Equal(50, battleA.ActiveStrain); // 0 Strain siphoned!
        Assert.Equal(torinApBefore, battleA.Heroes[1].CurrentAp);
        Assert.False(battleA.Heroes[1].SkillCooldowns.ContainsKey("kith_torin_gale_rend"));
        Assert.True(battleA.Enemies[0].CurrentHp < 5000); // Executed basic Attack fallback

        // Subcase B: Stage 1 — locked Dragon skill ("skill_drg_breath"), Strain Codex skill ("skill_codex_siphon_lure"),
        // and Transform ("chassis_whelp") via Speed EX selector all fall back cleanly without spending Strain/AP or transforming.
        static void AssertExOrderBlockedFallback(
            BalanceDatabase db,
            CombatEngine engine,
            bool unlockHeroSkills,
            Func<CombatantState, CombatOrder> orderFactory)
        {
            GameState g = GameState.CreateStoryCampaignStart(db);
            StoryProgressionEngine.AdvanceToStoryStage(g, db, 1);
            if (!unlockHeroSkills)
            {
                g.Progression.UnlockedFeatureFlags.Remove(CanonicalFeatureFlags.HeroSkills);
            }

            CombatState st = engine.StartBattle(g, "pack_valley_weak");
            foreach (CombatantState e in st.Enemies)
            {
                e.MaxHp = 5000;
                e.EffectiveMaxHp = 5000;
                e.CurrentHp = 5000;
            }
            st.ActiveStrain = 50;
            int apBefore = st.Heroes[1].CurrentAp;

            Assert.True(engine.QueueFrontOrder(g, st, 0, CoreTestFixtures.GuardOrder()).Success);
            Assert.True(engine.QueueFrontOrder(g, st, 1, CoreTestFixtures.GuardOrder()).Success);
            RoundExecutionResult res = engine.ExecuteRound(
                g,
                st,
                exTurnOrderSelector: (h, _) => h.DefinitionId == "hero_torin" ? orderFactory(h) : null);

            Assert.Contains("hero_torin", res.ExTurnActors);
            Assert.Equal(50, st.ActiveStrain);
            Assert.Equal(apBefore, st.Heroes[1].CurrentAp);
            Assert.False(st.Dragon.IsActive);
            Assert.False(st.Heroes[0].IsDragon);
            Assert.False(st.Heroes[1].IsDragon);
            Assert.True(st.Enemies[0].CurrentHp < 5000);
        }

        AssertExOrderBlockedFallback(db, engine, unlockHeroSkills: true, h => new CombatOrder
        {
            ActorId = h.Id,
            ActorSlotIndex = h.SlotIndex,
            IsPlayer = true,
            ActionType = CombatActionType.Skill,
            SkillId = "skill_drg_breath",
            TargetIndex = 0
        });
        AssertExOrderBlockedFallback(db, engine, unlockHeroSkills: true, h => new CombatOrder
        {
            ActorId = h.Id,
            ActorSlotIndex = h.SlotIndex,
            IsPlayer = true,
            ActionType = CombatActionType.Skill,
            SkillId = "skill_codex_siphon_lure",
            TargetIndex = 0
        });
        AssertExOrderBlockedFallback(db, engine, unlockHeroSkills: false, h => new CombatOrder
        {
            ActorId = h.Id,
            ActorSlotIndex = h.SlotIndex,
            IsPlayer = true,
            ActionType = CombatActionType.Skill,
            SkillId = "skill_torin_gale_fang",
            TargetIndex = 0
        });
        AssertExOrderBlockedFallback(db, engine, unlockHeroSkills: true, h => new CombatOrder
        {
            ActorId = h.Id,
            ActorSlotIndex = h.SlotIndex,
            IsPlayer = true,
            ActionType = CombatActionType.Transform,
            ChassisId = "chassis_whelp"
        });
    }

    [Fact]
    public void Regression_C1_D3_ActiveDragon_CannotSwapToBackRow_CannotUseReserveVent_CanSwapFrontToFront()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();

        GameState game = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(game, db, 3); // [Kael, Torin, Lyra] / [Brenna, -1, -1]
        CombatState state = engine.StartBattle(game, "pack_haven_golem");
        state.ActiveStrain = 60;

        TransformResult bondTx = AspectLoomEngine.Transform(
            db, game, state, "chassis_bond", affinityId: null, catalystId: null, bondPartnerHeroId: "hero_lyra", engine.Rng);
        Assert.True(bondTx.Success, string.Join("; ", bondTx.ValidationErrors));
        Assert.True(state.Heroes[0].IsDragon);
        Assert.True(state.Heroes[2].IsMerged);

        // Moving active Dragon Kael into any Back-Row slot (occupied or empty, either argument order) MUST fail.
        Assert.False(FormationRules.CanSwapSlots(state, 0, 3));
        Assert.False(FormationRules.CanSwapSlots(state, 3, 0));
        Assert.False(FormationRules.CanSwapSlots(state, 0, 4));
        Assert.False(FormationRules.CanSwapSlots(state, 4, 0));
        Assert.False(engine.SwapSlots(game, state, 0, 4));
        Assert.Equal(0, state.Heroes[0].SlotIndex);

        // Front <-> Front repositioning of active Dragon Kael remains allowed!
        Assert.True(FormationRules.CanSwapSlots(state, 0, 1));
        Assert.True(engine.SwapSlots(game, state, 0, 1));
        Assert.Equal(1, state.Heroes[0].SlotIndex);
        Assert.Equal(0, state.Heroes[1].SlotIndex);
        Assert.Equal(2, state.Heroes[2].SlotIndex);

        // Defensive check: even in a synthetic state where Dragon Kael is placed in Back Row, ValidateReserveVentOrder rejects IsDragon.
        state.FrontIndices = [1, -1, 2];
        state.BackIndices = [3, 0, -1];
        state.Heroes[0].SlotIndex = 4;
        ReserveVentValidationResult dragonVent = KithResonanceEngine.ValidateReserveVentOrder(
            db, state, "hero_kael", "vent_kael_steady_hearth", game);
        Assert.False(dragonVent.IsValid);
        Assert.Contains(dragonVent.Errors, e => e.Contains("Dragon", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Regression_C1_D4_IronboundCollapse_NeverTriggersEmergencyVault_OnEnemyKoOrPhase3DoTKo()
    {
        BalanceDatabase db = CoreTestFixtures.Database;

        // Subcase A: Enemy lethal hit kills Bond-merged Dragon Kael at Strain 100 on Ironbound difficulty.
        CombatEngine engineA = CoreTestFixtures.CreateNeutralEngine();
        GameState gameA = GameState.CreateStoryCampaignStart(db, DifficultyPreset.Ironbound);
        StoryProgressionEngine.AdvanceToStoryStage(gameA, db, 3); // 4 heroes: [Kael, Torin, Lyra] / [Brenna, -1, -1]
        CombatState stateA = engineA.StartBattle(gameA, "pack_boss_duelist");

        TransformResult txA = AspectLoomEngine.Transform(
            db, gameA, stateA, "chassis_bond", affinityId: null, catalystId: null, bondPartnerHeroId: "hero_lyra", engineA.Rng);
        Assert.True(txA.Success, string.Join("; ", txA.ValidationErrors));

        stateA.ActiveStrain = 100;
        stateA.Heroes[0].CurrentHp = 1; // Dragon Kael at 1 HP
        stateA.Heroes[1].CurrentHp = 0; // Torin KO'd
        stateA.Heroes[3].ReserveAssistUsedThisRound = true; // Prevent Brenna Stonewall intercept
        stateA.Enemies[0].Agl = 500; // Boss acts before Kael

        Assert.True(engineA.QueueFrontOrder(gameA, stateA, 0, CoreTestFixtures.AttackOrder(0)).Success);
        RoundExecutionResult roundA = engineA.ExecuteRound(gameA, stateA);

        Assert.Equal(CombatOutcome.IronboundCollapse, roundA.Outcome);
        Assert.Equal(CombatOutcome.IronboundCollapse, stateA.Outcome);
        Assert.False(roundA.EmergencyVaultTriggered);
        Assert.False(stateA.IsFrontCollapsed);
        Assert.Equal(3, stateA.Heroes[3].SlotIndex); // Brenna stayed in Back Slot 3
        Assert.False(stateA.Heroes[3].HasStatus(StatusId.StatusRattled));
        Assert.DoesNotContain(stateA.RoundLog, e => e.ActionName == "Emergency Back-Row Vault");

        // Subcase B: Phase-3 Burn DoT kills guarding Bond-merged Dragon Kael at Strain 100 on Ironbound difficulty.
        CombatEngine engineB = CoreTestFixtures.CreateNeutralEngine();
        GameState gameB = GameState.CreateStoryCampaignStart(db, DifficultyPreset.Ironbound);
        StoryProgressionEngine.AdvanceToStoryStage(gameB, db, 3);
        CombatState stateB = engineB.StartBattle(gameB, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");

        TransformResult txB = AspectLoomEngine.Transform(
            db, gameB, stateB, "chassis_bond", affinityId: null, catalystId: null, bondPartnerHeroId: "hero_lyra", engineB.Rng);
        Assert.True(txB.Success, string.Join("; ", txB.ValidationErrors));

        stateB.ActiveStrain = 100;
        stateB.Heroes[0].CurrentHp = 1;
        stateB.Heroes[1].CurrentHp = 0;
        StatusEngine.ApplyStatus(stateB.Heroes[0], StatusId.DotBurn, duration: 2, sourceActorId: "test_dot");

        Assert.True(engineB.QueueFrontOrder(gameB, stateB, 0, CoreTestFixtures.GuardOrder()).Success);
        RoundExecutionResult roundB = engineB.ExecuteRound(gameB, stateB);

        Assert.Equal(CombatOutcome.IronboundCollapse, roundB.Outcome);
        Assert.Equal(CombatOutcome.IronboundCollapse, stateB.Outcome);
        Assert.False(roundB.EmergencyVaultTriggered);
        Assert.False(stateB.IsFrontCollapsed);
        Assert.Equal(3, stateB.Heroes[3].SlotIndex);
        Assert.False(stateB.Heroes[3].HasStatus(StatusId.StatusRattled));

        // Subcase C: Direct ShouldTriggerEmergencyVault guard on all non-Ongoing outcomes.
        foreach (CombatOutcome nonOngoing in new[]
        {
            CombatOutcome.IronboundCollapse,
            CombatOutcome.Defeat,
            CombatOutcome.Victory,
            CombatOutcome.Fled
        })
        {
            stateB.Outcome = nonOngoing;
            Assert.False(FormationRules.ShouldTriggerEmergencyVault(stateB));
        }
    }

    [Fact]
    public void Regression_C1_D5_SwitchFormation_RejectsNonStandardForSoloPartyEvenWhenFormationsUnlocked()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();

        GameState soloGame = GameState.CreateStoryCampaignStart(db);
        PlaytestDebugService.UnlockAllFeatures(soloGame, db);
        Assert.Single(soloGame.Party.Heroes);
        Assert.True(soloGame.Progression.HasFeature(CanonicalFeatureFlags.Formations));

        CombatState soloBattle = engine.StartBattle(soloGame, "pack_valley_scout");
        Assert.False(engine.SwitchFormation(soloGame, soloBattle, FormationType.Vanguard));
        Assert.False(engine.SwitchFormation(soloGame, soloBattle, FormationType.Bulwark));
        Assert.False(engine.SwitchFormation(soloGame, soloBattle, FormationType.Relay));
        Assert.False(engine.SwitchFormation(soloGame, soloBattle, FormationType.Sanctum));
        Assert.Equal(FormationType.Standard, soloBattle.ActiveFormation);
        Assert.True(engine.SwitchFormation(soloGame, soloBattle, FormationType.Standard));

        // Once a second hero joins (PartySize == 2), non-Standard formations succeed.
        StoryProgressionEngine.RecruitHero(soloGame, db, "hero_torin");
        CombatState duoBattle = engine.StartBattle(soloGame, "pack_valley_boars");
        Assert.True(engine.SwitchFormation(soloGame, duoBattle, FormationType.Vanguard));
        Assert.Equal(FormationType.Vanguard, duoBattle.ActiveFormation);
    }

    [Fact]
    public void Regression_C1_D6_FormationRules_HandlesNullSlotArraysWithoutThrowing()
    {
        var nullSlotState = new CombatState
        {
            FrontIndices = null!,
            BackIndices = null!,
            Phase = CombatPhase.CommandInput,
            Outcome = CombatOutcome.Ongoing
        };

        Assert.Equal(PartyState.EmptySlot, FormationRules.GetHeroListIndexAtSlot(nullSlotState, 0));
        Assert.Equal(PartyState.EmptySlot, FormationRules.GetHeroListIndexAtSlot(nullSlotState, 4));
        Assert.Null(FormationRules.GetHeroAtSlot(nullSlotState, 0));
        Assert.Null(FormationRules.GetHeroAtSlot(nullSlotState, 4));
        Assert.False(FormationRules.CanSwapSlots(nullSlotState, 0, 1));
    }

    [Fact]
    public void Regression_C2_D1_AdvanceAndUnlockAll_CompleteValidSameStageDagPrerequisitesIdempotently()
    {
        BalanceDatabase baseDb = CoreTestFixtures.Database;

        // Diamond + reverse-lexicographical DAG all at stage_index = 1:
        // beat_a_tip -> [beat_b_left, beat_c_right] -> beat_d_root (all valid, acyclic!)
        var beatRoot = new StoryBeatDefinition
        {
            Id = "beat_d_root",
            StageIndex = 1,
            Title = "Root Beat",
            ZoneId = "zone_pastoral_valley",
            TriggerType = StoryBeatTriggerType.Manual,
            PrerequisiteBeatIds = [],
            UnlocksFeatureFlags = [CanonicalFeatureFlags.BasicCombat],
            DialogueLines = [new DialogueLine { Speaker = "hero_kael", Text = "Root" }]
        };
        var beatLeft = new StoryBeatDefinition
        {
            Id = "beat_b_left",
            StageIndex = 1,
            Title = "Left Branch",
            ZoneId = "zone_pastoral_valley",
            TriggerType = StoryBeatTriggerType.Manual,
            PrerequisiteBeatIds = ["beat_d_root"],
            UnlocksFeatureFlags = [CanonicalFeatureFlags.HeroSkills],
            DialogueLines = [new DialogueLine { Speaker = "hero_kael", Text = "Left" }]
        };
        var beatRight = new StoryBeatDefinition
        {
            Id = "beat_c_right",
            StageIndex = 1,
            Title = "Right Branch",
            ZoneId = "zone_pastoral_valley",
            TriggerType = StoryBeatTriggerType.Manual,
            PrerequisiteBeatIds = ["beat_d_root"],
            UnlocksFeatureFlags = [CanonicalFeatureFlags.ScanCodex],
            DialogueLines = [new DialogueLine { Speaker = "hero_kael", Text = "Right" }]
        };
        var beatTip = new StoryBeatDefinition
        {
            Id = "beat_a_tip",
            StageIndex = 1,
            Title = "Tip Dependent Beat",
            ZoneId = "zone_pastoral_valley",
            TriggerType = StoryBeatTriggerType.Manual,
            PrerequisiteBeatIds = ["beat_b_left", "beat_c_right"],
            UnlocksFeatureFlags = [CanonicalFeatureFlags.ElementalCombos],
            DialogueLines = [new DialogueLine { Speaker = "hero_kael", Text = "Tip" }]
        };

        var dagDb = new BalanceDatabase(
            baseDb.SourceDirectory,
            baseDb.LoadedAtUtc,
            baseDb.HeroesFile,
            baseDb.SkillsFile,
            baseDb.AspectsFile,
            baseDb.EnemiesFile,
            baseDb.MentorsFile,
            baseDb.ItemsAndCraftingFile,
            baseDb.HavenFile,
            baseDb.WorldSliceFile with { StoryBeats = [beatTip, beatLeft, beatRight, beatRoot] });

        Assert.True(BalanceDataLoader.Validate(dagDb).IsValid);

        // AdvanceToStoryStage(1) completes ALL 4 beats in one call and is strictly idempotent on pass 2.
        GameState gAdvance = GameState.CreateStoryCampaignStart(dagDb);
        StoryProgressionEngine.AdvanceToStoryStage(gAdvance, dagDb, 1);
        Assert.True(gAdvance.Progression.IsBeatCompleted("beat_d_root"));
        Assert.True(gAdvance.Progression.IsBeatCompleted("beat_b_left"));
        Assert.True(gAdvance.Progression.IsBeatCompleted("beat_c_right"));
        Assert.True(gAdvance.Progression.IsBeatCompleted("beat_a_tip"));
        string snapAdvance1 = gAdvance.ToJson(indented: false);
        StoryProgressionEngine.AdvanceToStoryStage(gAdvance, dagDb, 1);
        Assert.Equal(snapAdvance1, gAdvance.ToJson(indented: false));

        // UnlockAllCampaignProgression also completes ALL 4 beats in one call and is strictly idempotent on pass 2.
        GameState gUnlock = GameState.CreateStoryCampaignStart(dagDb);
        StoryProgressionEngine.UnlockAllCampaignProgression(gUnlock, dagDb);
        Assert.True(gUnlock.Progression.IsBeatCompleted("beat_d_root"));
        Assert.True(gUnlock.Progression.IsBeatCompleted("beat_b_left"));
        Assert.True(gUnlock.Progression.IsBeatCompleted("beat_c_right"));
        Assert.True(gUnlock.Progression.IsBeatCompleted("beat_a_tip"));
        string snapUnlock1 = gUnlock.ToJson(indented: false);
        StoryProgressionEngine.UnlockAllCampaignProgression(gUnlock, dagDb);
        Assert.Equal(snapUnlock1, gUnlock.ToJson(indented: false));
    }

    [Fact]
    public void Regression_C2_D2_BalanceDataLoader_ReloadFromDirectory_NeverThrowsOnNullStoryBeatFields()
    {
        string sourceDataDir = CoreTestFixtures.Database.SourceDirectory;
        string tempDir = Path.Combine(Path.GetTempPath(), $"dracokith_c2d2_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            foreach (string filePath in Directory.GetFiles(sourceDataDir, "*.json"))
            {
                File.Copy(filePath, Path.Combine(tempDir, Path.GetFileName(filePath)), overwrite: true);
            }

            string worldSlicePath = Path.Combine(tempDir, BalanceDataLoader.WorldSliceFileName);
            string originalWorldJson = File.ReadAllText(worldSlicePath);

            Action<JsonObject>[] mutations =
            [
                root => root["story_beats"]!.AsArray()[0]!.AsObject()["zone_id"] = null,
                root => root["story_beats"]!.AsArray()[0]!.AsObject()["unlocks_feature_flags"] = new JsonArray((JsonNode?)null),
                root => root["story_beats"]!.AsArray()[0]!.AsObject()["unlocks_zone_ids"] = new JsonArray((JsonNode?)null),
                root => root["story_beats"]!.AsArray()[0]!.AsObject()["unlocks_aspect_ids"] = null,
                root => root["story_beats"]!.AsArray()[0]!.AsObject()["unlocks_mentor_ids"] = new JsonArray((JsonNode?)null),
                root => root["story_beats"]!.AsArray()[0]!.AsObject()["prerequisite_beat_ids"] = new JsonArray((JsonNode?)null),
                root => root["story_beats"]!.AsArray()[0]!.AsObject()["dialogue_lines"] = new JsonArray((JsonNode?)null),
                root => root["story_beats"] = null,
                root => root["story_beats"] = new JsonArray((JsonNode?)null)
            ];

            for (int i = 0; i < mutations.Length; i++)
            {
                JsonObject parsed = JsonNode.Parse(originalWorldJson)!.AsObject();
                mutations[i](parsed);
                File.WriteAllText(worldSlicePath, parsed.ToJsonString());

                BalanceReloadResult reload = BalanceDataLoader.ReloadFromDirectory(tempDir);
                Assert.False(reload.Success, $"Mutation index {i} should fail validation cleanly.");
                Assert.Null(reload.Database);
                Assert.NotEmpty(reload.Errors);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void Regression_C2_D3_DialogueLineJsonConverter_TrimsBeforeNeutralCheckForSymmetricRoundTrip()
    {
        JsonSerializerOptions opts = BalanceDataLoader.CreateJsonOptions(writeIndented: false);

        var untrimmedNeutral = new DialogueLine
        {
            Speaker = "hero_kael",
            Text = "Calm",
            Expression = "  NEUTRAL  "
        };
        string j1 = JsonSerializer.Serialize(untrimmedNeutral, opts);
        Assert.DoesNotContain("expression", j1, StringComparison.Ordinal);
        DialogueLine roundTripped = JsonSerializer.Deserialize<DialogueLine>(j1, opts)!;
        Assert.Equal("neutral", roundTripped.Expression);
        string j2 = JsonSerializer.Serialize(roundTripped, opts);
        Assert.Equal(j1, j2);

        var untrimmedHappy = new DialogueLine
        {
            Speaker = "hero_torin",
            Text = "Ready!",
            Expression = "  HAPPY  "
        };
        string h1 = JsonSerializer.Serialize(untrimmedHappy, opts);
        Assert.Contains("\"expression\":\"happy\"", h1, StringComparison.Ordinal);
        string h2 = JsonSerializer.Serialize(JsonSerializer.Deserialize<DialogueLine>(h1, opts)!, opts);
        Assert.Equal(h1, h2);
    }

    [Fact]
    public void Regression_C2_D4_GameStateFromJson_CoalescesNullProgressionSubCollectionsSafely()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState campaign = GameState.CreateStoryCampaignStart(db);
        JsonObject root = JsonNode.Parse(campaign.ToJson(indented: false))!.AsObject();

        JsonObject prog = root["progression"]!.AsObject();
        prog["completed_story_beat_ids"] = null;
        prog["unlocked_feature_flags"] = null;
        prog["unlocked_zone_ids"] = null;

        GameState restored = GameState.FromJson(root.ToJsonString());
        Assert.NotNull(restored.Progression.CompletedStoryBeatIds);
        Assert.NotNull(restored.Progression.UnlockedFeatureFlags);
        Assert.NotNull(restored.Progression.UnlockedZoneIds);
        Assert.False(restored.Progression.HasFeature(CanonicalFeatureFlags.BasicCombat));
        Assert.False(restored.Progression.IsZoneUnlocked("zone_pastoral_valley"));
        Assert.False(restored.Progression.IsBeatCompleted("beat_00_valley_arrival"));

        // Verify byte-exact round-trip once normalized.
        string clean1 = restored.ToJson(indented: false);
        string clean2 = GameState.FromJson(clean1).ToJson(indented: false);
        Assert.Equal(clean1, clean2);
    }

    // =========================================================================
    // 17. REGRESSION TESTS FOR ITERATION 2 ADVERSARIAL DEFECTS (C1-R2-D1..D3)
    // =========================================================================

    [Fact]
    public void Regression_C1_R2_D1_SpoofedKithArtActionType_CannotBypassDragonLoomOrHeroSkills()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();

        static void AssertSpoofedKithArtFallsBack(
            BalanceDatabase db,
            CombatEngine engine,
            string spoofedSkillId,
            bool removeHeroSkills)
        {
            GameState g = GameState.CreateStoryCampaignStart(db);
            StoryProgressionEngine.AdvanceToStoryStage(g, db, 1); // Kael + Torin; DragonLoom LOCKED
            g.Progression.UnlockedFeatureFlags.Add(CanonicalFeatureFlags.KithResonance);
            if (removeHeroSkills)
            {
                g.Progression.UnlockedFeatureFlags.Remove(CanonicalFeatureFlags.HeroSkills);
            }

            CombatState st = engine.StartBattle(g, "pack_valley_weak");
            foreach (CombatantState e in st.Enemies)
            {
                e.MaxHp = 5000;
                e.EffectiveMaxHp = 5000;
                e.CurrentHp = 5000;
            }
            st.ActiveStrain = 20;
            int torinApBefore = st.Heroes[1].CurrentAp;
            string blockedSkillName = db.Skills[spoofedSkillId].Name;

            Assert.True(engine.QueueFrontOrder(g, st, 0, CoreTestFixtures.GuardOrder()).Success);
            Assert.True(engine.QueueFrontOrder(g, st, 1, CoreTestFixtures.GuardOrder()).Success);

            RoundExecutionResult round = engine.ExecuteRound(
                g,
                st,
                exTurnOrderSelector: (h, _) => h.DefinitionId == "hero_torin"
                    ? new CombatOrder
                    {
                        ActorId = h.Id,
                        ActorSlotIndex = h.SlotIndex,
                        IsPlayer = true,
                        ActionType = CombatActionType.KithArt,
                        SkillId = spoofedSkillId,
                        TargetIndex = 0
                    }
                    : null);

            Assert.Contains("hero_torin", round.ExTurnActors);
            Assert.Equal(20, st.ActiveStrain);
            Assert.Equal(torinApBefore, st.Heroes[1].CurrentAp);
            Assert.True(st.Enemies[0].CurrentHp < 5000); // Executed basic Attack fallback
            Assert.Contains(st.RoundLog, entry =>
                entry.Phase == CombatPhase.EndOfRound &&
                string.Equals(entry.ActorId, "hero_torin", StringComparison.Ordinal) &&
                string.Equals(entry.ActionName, "Attack", StringComparison.Ordinal));
            Assert.DoesNotContain(st.RoundLog, entry =>
                string.Equals(entry.ActorId, "hero_torin", StringComparison.Ordinal) &&
                string.Equals(entry.ActionName, blockedSkillName, StringComparison.Ordinal));
        }

        // Spoofed ActionType = KithArt with Dragon, Hybrid, ReserveVent, Catastrophe, and EnemyOnly skills MUST fall back.
        AssertSpoofedKithArtFallsBack(db, engine, "skill_drg_breath", removeHeroSkills: false);
        AssertSpoofedKithArtFallsBack(db, engine, "skill_hyb_tempest_twinfang", removeHeroSkills: false);
        AssertSpoofedKithArtFallsBack(db, engine, "vent_brenna_stonewall_vent", removeHeroSkills: false);
        AssertSpoofedKithArtFallsBack(db, engine, "catastrophe_volcanic", removeHeroSkills: false);
        AssertSpoofedKithArtFallsBack(db, engine, "skill_enemy_dew_hop", removeHeroSkills: false);

        // Spoofed ActionType = KithArt with a 0-Strain Base Hero skill when HeroSkills is locked MUST fall back (0 AP spent).
        AssertSpoofedKithArtFallsBack(db, engine, "skill_torin_gale_fang", removeHeroSkills: true);

        // Exact ReservedStrain single-release (40 -> 20, zero double-release) & zero-underflow (20 - 99 -> 0) on fallback.
        GameState gStrain = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(gStrain, db, 1);
        gStrain.Progression.UnlockedFeatureFlags.Add(CanonicalFeatureFlags.KithResonance);
        CombatState stStrain = engine.StartBattle(gStrain, "pack_valley_weak");
        foreach (CombatantState e in stStrain.Enemies)
        {
            e.MaxHp = 5000;
            e.EffectiveMaxHp = 5000;
            e.CurrentHp = 5000;
        }
        stStrain.ActiveStrain = 60;
        Assert.True(engine.QueueFrontOrder(gStrain, stStrain, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(gStrain, stStrain, 1, CoreTestFixtures.GuardOrder()).Success);

        int observedAfterFirstFallback = -1;
        RoundExecutionResult roundStrain = engine.ExecuteRound(
            gStrain,
            stStrain,
            exTurnOrderSelector: (h, cur) =>
            {
                if (h.DefinitionId == HeroStatCalculator.KaelHeroId)
                {
                    cur.ReservedStrain = 40;
                    return new CombatOrder
                    {
                        ActorId = h.Id,
                        ActorSlotIndex = h.SlotIndex,
                        IsPlayer = true,
                        ActionType = CombatActionType.KithArt,
                        SkillId = "skill_drg_breath",
                        TargetIndex = 0,
                        ReservedStrainCost = 20
                    };
                }

                if (h.DefinitionId == "hero_torin")
                {
                    observedAfterFirstFallback = cur.ReservedStrain;
                    return new CombatOrder
                    {
                        ActorId = h.Id,
                        ActorSlotIndex = h.SlotIndex,
                        IsPlayer = true,
                        ActionType = CombatActionType.KithArt,
                        SkillId = "skill_hyb_tempest_twinfang",
                        TargetIndex = 0,
                        ReservedStrainCost = 99
                    };
                }

                return null;
            });

        Assert.Contains(HeroStatCalculator.KaelHeroId, roundStrain.ExTurnActors);
        Assert.Contains("hero_torin", roundStrain.ExTurnActors);
        Assert.Equal(20, observedAfterFirstFallback); // 40 - 20 == 20 (exact single release, zero double-release)
        Assert.Equal(0, stStrain.ReservedStrain); // Zero underflow on 20 - 99
        Assert.Equal(60, stStrain.ActiveStrain);

        // Positive control: legitimate KithArt (kith_torin_gale_rend) and Strain-cost Codex skill (skill_codex_siphon_lure)
        // still execute when KithResonance is unlocked on non-Dragon Torin.
        foreach (string validKithId in new[] { "kith_torin_gale_rend", "skill_codex_siphon_lure" })
        {
            GameState gOk = GameState.CreateStoryCampaignStart(db);
            StoryProgressionEngine.AdvanceToStoryStage(gOk, db, 1);
            gOk.Progression.UnlockedFeatureFlags.Add(CanonicalFeatureFlags.KithResonance);
            if (validKithId == "skill_codex_siphon_lure")
            {
                Assert.True(SkillCodexEngine.UnlockCodexSkill(gOk, db, validKithId).Success);
                Assert.True(SkillCodexEngine.EquipSkill(gOk, db, "hero_torin", validKithId).Success);
            }
            CombatState stOk = engine.StartBattle(gOk, "pack_valley_weak");
            foreach (CombatantState e in stOk.Enemies)
            {
                e.MaxHp = 5000;
                e.EffectiveMaxHp = 5000;
                e.CurrentHp = 5000;
            }
            stOk.ActiveStrain = 50;

            Assert.True(engine.QueueFrontOrder(gOk, stOk, 0, CoreTestFixtures.GuardOrder()).Success);
            Assert.True(engine.QueueFrontOrder(gOk, stOk, 1, CoreTestFixtures.GuardOrder()).Success);
            RoundExecutionResult roundOk = engine.ExecuteRound(
                gOk,
                stOk,
                exTurnOrderSelector: (h, _) => h.DefinitionId == "hero_torin"
                    ? new CombatOrder
                    {
                        ActorId = h.Id,
                        ActorSlotIndex = h.SlotIndex,
                        IsPlayer = true,
                        ActionType = CombatActionType.KithArt,
                        SkillId = validKithId,
                        TargetIndex = 0
                    }
                    : null);

            Assert.Contains("hero_torin", roundOk.ExTurnActors);
            Assert.Equal(35, stOk.ActiveStrain); // 50 - 15 Strain siphoned!
            Assert.Contains(stOk.RoundLog, entry =>
                string.Equals(entry.ActorId, "hero_torin", StringComparison.Ordinal) &&
                string.Equals(entry.ActionName, db.Skills[validKithId].Name, StringComparison.Ordinal));
        }

        // Active Dragon Form cannot use KithArt via QueueFrontOrder or Speed EX selector.
        GameState gDrag = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(gDrag, db, 2);
        CombatState stDrag = engine.StartBattle(gDrag, "pack_valley_weak");
        foreach (CombatantState e in stDrag.Enemies)
        {
            e.MaxHp = 5000;
            e.EffectiveMaxHp = 5000;
            e.CurrentHp = 5000;
        }
        Assert.True(AspectLoomEngine.Transform(db, gDrag, stDrag, "chassis_whelp", null, null, null, engine.Rng).Success);
        stDrag.ActiveStrain = 40;
        stDrag.Heroes[0].Agl = 200; // Guarantee Dragon Kael earns Speed EX Turn

        Assert.False(engine.QueueFrontOrder(gDrag, stDrag, 0, CoreTestFixtures.KithArtOrder("skill_codex_siphon_lure", 0)).Success);
        Assert.True(engine.QueueFrontOrder(gDrag, stDrag, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(gDrag, stDrag, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(gDrag, stDrag, 2, CoreTestFixtures.GuardOrder()).Success);

        RoundExecutionResult roundDrag = engine.ExecuteRound(
            gDrag,
            stDrag,
            exTurnOrderSelector: (h, _) => h.DefinitionId == HeroStatCalculator.KaelHeroId
                ? new CombatOrder
                {
                    ActorId = h.Id,
                    ActorSlotIndex = h.SlotIndex,
                    IsPlayer = true,
                    ActionType = CombatActionType.KithArt,
                    SkillId = "skill_codex_siphon_lure",
                    TargetIndex = 0
                }
                : null);

        Assert.Contains(HeroStatCalculator.KaelHeroId, roundDrag.ExTurnActors);
        Assert.DoesNotContain(stDrag.RoundLog, entry =>
            string.Equals(entry.ActorId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal) &&
            string.Equals(entry.ActionName, db.Skills["skill_codex_siphon_lure"].Name, StringComparison.Ordinal));
    }

    [Fact]
    public void Regression_C1_R2_D2_SkillSanitizer_BlocksNonCastableCategoriesAndNonDragonDragonSkills()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();

        // Subcase A: Stage 0 Solo Kael — ALL non-direct-castable categories are rejected by QueueFrontOrder
        // AND fall back to basic Attack in ExecuteRound/exTurnOrderSelector.
        string[] nonCastableSkillIds =
        [
            "catastrophe_volcanic",       // Catastrophe
            "finisher_phoenix_volley",    // Finisher
            "combo_fire_wind",            // ComboFusion
            "assist_torin_shadow_snap",   // ReserveAssist
            "vent_kael_steady_hearth",    // ReserveVent
            "skill_enemy_dew_hop"         // EnemyOnly
        ];

        foreach (string skillId in nonCastableSkillIds)
        {
            GameState g0 = GameState.CreateStoryCampaignStart(db);
            CombatState st0 = engine.StartBattle(g0, "pack_valley_weak");
            foreach (CombatantState e in st0.Enemies)
            {
                e.MaxHp = 5000;
                e.EffectiveMaxHp = 5000;
                e.CurrentHp = 5000;
            }
            st0.ActiveStrain = 30;
            string blockedName = db.Skills[skillId].Name;

            Assert.False(engine.QueueFrontOrder(g0, st0, 0, CoreTestFixtures.SkillOrder(skillId, 0)).Success);
            Assert.True(engine.QueueFrontOrder(g0, st0, 0, CoreTestFixtures.GuardOrder()).Success);

            RoundExecutionResult res0 = engine.ExecuteRound(
                g0,
                st0,
                exTurnOrderSelector: (h, _) => new CombatOrder
                {
                    ActorId = h.Id,
                    ActorSlotIndex = h.SlotIndex,
                    IsPlayer = true,
                    ActionType = CombatActionType.Skill,
                    SkillId = skillId,
                    TargetIndex = 0
                });

            Assert.Contains(HeroStatCalculator.KaelHeroId, res0.ExTurnActors);
            Assert.Equal(30, st0.ActiveStrain);
            Assert.True(st0.Enemies[0].CurrentHp < 5000);
            Assert.Contains(st0.RoundLog, entry =>
                entry.Phase == CombatPhase.EndOfRound &&
                string.Equals(entry.ActorId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal) &&
                string.Equals(entry.ActionName, "Attack", StringComparison.Ordinal));
            Assert.DoesNotContain(st0.RoundLog, entry =>
                string.Equals(entry.ActorId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal) &&
                string.Equals(entry.ActionName, blockedName, StringComparison.Ordinal));
        }

        // Subcase B: Stage 2 (DragonLoom unlocked, Kael NOT transformed) — non-Dragon Torin and human Kael
        // cannot queue or EX-cast Dragon or Hybrid skills.
        foreach (string dragonSkillId in new[] { "skill_drg_breath", "skill_hyb_tempest_twinfang" })
        {
            GameState g2 = GameState.CreateStoryCampaignStart(db);
            StoryProgressionEngine.AdvanceToStoryStage(g2, db, 2);
            CombatState st2 = engine.StartBattle(g2, "pack_valley_weak");
            foreach (CombatantState e in st2.Enemies)
            {
                e.MaxHp = 5000;
                e.EffectiveMaxHp = 5000;
                e.CurrentHp = 5000;
            }
            st2.ActiveStrain = 0;

            Assert.False(engine.QueueFrontOrder(g2, st2, 0, CoreTestFixtures.SkillOrder(dragonSkillId, 0)).Success);
            Assert.False(engine.QueueFrontOrder(g2, st2, 1, CoreTestFixtures.SkillOrder(dragonSkillId, 0)).Success);

            Assert.True(engine.QueueFrontOrder(g2, st2, 0, CoreTestFixtures.GuardOrder()).Success);
            Assert.True(engine.QueueFrontOrder(g2, st2, 1, CoreTestFixtures.GuardOrder()).Success);
            Assert.True(engine.QueueFrontOrder(g2, st2, 2, CoreTestFixtures.GuardOrder()).Success);

            RoundExecutionResult res2 = engine.ExecuteRound(
                g2,
                st2,
                exTurnOrderSelector: (h, _) => h.DefinitionId == "hero_torin"
                    ? new CombatOrder
                    {
                        ActorId = h.Id,
                        ActorSlotIndex = h.SlotIndex,
                        IsPlayer = true,
                        ActionType = CombatActionType.Skill,
                        SkillId = dragonSkillId,
                        TargetIndex = 0
                    }
                    : null);

            Assert.Contains("hero_torin", res2.ExTurnActors);
            Assert.Equal(0, st2.ActiveStrain); // Must NOT generate Dragon/Hybrid Strain!
            Assert.DoesNotContain(st2.RoundLog, entry =>
                string.Equals(entry.ActorId, "hero_torin", StringComparison.Ordinal) &&
                string.Equals(entry.ActionName, db.Skills[dragonSkillId].Name, StringComparison.Ordinal));
        }

        // Subcase C: Active Dragon Kael (chassis_whelp) CAN cast active Dragon skill (skill_drg_breath),
        // and CANNOT cast inactive Dragon, Overburn Shockwave, or human skills.
        GameState gActive = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(gActive, db, 2);
        CombatState stActive = engine.StartBattle(gActive, "pack_valley_weak");
        foreach (CombatantState e in stActive.Enemies)
        {
            e.MaxHp = 5000;
            e.EffectiveMaxHp = 5000;
            e.CurrentHp = 5000;
        }
        Assert.True(AspectLoomEngine.Transform(db, gActive, stActive, "chassis_whelp", null, null, null, engine.Rng).Success);
        stActive.Heroes[0].Agl = 200;

        Assert.True(engine.QueueFrontOrder(gActive, stActive, 0, CoreTestFixtures.SkillOrder("skill_drg_breath", 0)).Success);
        Assert.False(engine.QueueFrontOrder(gActive, stActive, 0, CoreTestFixtures.SkillOrder("skill_drg_ember_flare", 0)).Success);
        Assert.False(engine.QueueFrontOrder(gActive, stActive, 0, CoreTestFixtures.SkillOrder("skill_drg_overburn_shockwave", 0)).Success);
        Assert.False(engine.QueueFrontOrder(gActive, stActive, 0, CoreTestFixtures.SkillOrder("skill_kael_ember_cut", 0)).Success);

        // Inactive Dragon skill (skill_drg_overburn_shockwave) via Speed EX selector falls back cleanly to Attack.
        Assert.True(engine.QueueFrontOrder(gActive, stActive, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(gActive, stActive, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(gActive, stActive, 2, CoreTestFixtures.GuardOrder()).Success);

        RoundExecutionResult resInactive = engine.ExecuteRound(
            gActive,
            stActive,
            exTurnOrderSelector: (h, _) => h.DefinitionId == HeroStatCalculator.KaelHeroId
                ? new CombatOrder
                {
                    ActorId = h.Id,
                    ActorSlotIndex = h.SlotIndex,
                    IsPlayer = true,
                    ActionType = CombatActionType.Skill,
                    SkillId = "skill_drg_overburn_shockwave",
                    TargetIndex = 0
                }
                : null);

        Assert.Contains(HeroStatCalculator.KaelHeroId, resInactive.ExTurnActors);
        Assert.Contains(stActive.RoundLog, entry =>
            entry.Phase == CombatPhase.EndOfRound &&
            string.Equals(entry.ActorId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal) &&
            string.Equals(entry.ActionName, "Attack", StringComparison.Ordinal));
        Assert.DoesNotContain(stActive.RoundLog, entry =>
            string.Equals(entry.ActorId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal) &&
            string.Equals(entry.ActionName, db.Skills["skill_drg_overburn_shockwave"].Name, StringComparison.Ordinal));

        // Positive control: active Dragon skill (skill_drg_breath) succeeds via Speed EX selector on a fresh battle.
        CombatState stBreath = engine.StartBattle(gActive, "pack_valley_weak");
        foreach (CombatantState e in stBreath.Enemies)
        {
            e.MaxHp = 5000;
            e.EffectiveMaxHp = 5000;
            e.CurrentHp = 5000;
        }
        Assert.True(AspectLoomEngine.Transform(db, gActive, stBreath, "chassis_whelp", null, null, null, engine.Rng).Success);
        stBreath.Heroes[0].Agl = 200;
        Assert.True(engine.QueueFrontOrder(gActive, stBreath, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(gActive, stBreath, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(gActive, stBreath, 2, CoreTestFixtures.GuardOrder()).Success);

        RoundExecutionResult resBreath = engine.ExecuteRound(
            gActive,
            stBreath,
            exTurnOrderSelector: (h, _) => h.DefinitionId == HeroStatCalculator.KaelHeroId
                ? new CombatOrder
                {
                    ActorId = h.Id,
                    ActorSlotIndex = h.SlotIndex,
                    IsPlayer = true,
                    ActionType = CombatActionType.Skill,
                    SkillId = "skill_drg_breath",
                    TargetIndex = 0
                }
                : null);

        Assert.Contains(HeroStatCalculator.KaelHeroId, resBreath.ExTurnActors);
        Assert.Contains(stBreath.RoundLog, entry =>
            string.Equals(entry.ActorId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal) &&
            string.Equals(entry.ActionName, db.Skills["skill_drg_breath"].Name, StringComparison.Ordinal));
    }

    [Fact]
    public void Regression_C1_R2_D3_FormationRules_NullHeroesAndNullQueuedFrontOrders_NeverThrow()
    {
        // Subcase A: Null Heroes with short/null FrontIndices and BackIndices never throws in EnsureCombatSlotArraysLength3 / Vault.
        var shortFrontNullHeroes = new CombatState
        {
            FrontIndices = [0],
            BackIndices = null!,
            Heroes = null!,
            Phase = CombatPhase.CommandInput,
            Outcome = CombatOutcome.Ongoing
        };
        Assert.False(FormationRules.ShouldTriggerEmergencyVault(shortFrontNullHeroes));
        Assert.Empty(FormationRules.ExecuteEmergencyVault(shortFrontNullHeroes));
        Assert.Equal([-1, -1, -1], shortFrontNullHeroes.FrontIndices);
        Assert.Equal([-1, -1, -1], shortFrontNullHeroes.BackIndices);

        var shortBackNullHeroes = new CombatState
        {
            FrontIndices = [0, 1, 2],
            BackIndices = [1],
            Heroes = null!,
            Phase = CombatPhase.CommandInput,
            Outcome = CombatOutcome.Ongoing
        };
        Assert.False(FormationRules.ShouldTriggerEmergencyVault(shortBackNullHeroes));
        Assert.Empty(FormationRules.ExecuteEmergencyVault(shortBackNullHeroes));
        Assert.Equal([-1, -1, -1], shortBackNullHeroes.BackIndices);

        // Subcase B: Live CombatState with QueuedFrontOrders = null never throws in TrySwapSlots
        // (including Front <-> Front and Front <-> Back Bond-Transform cleanup paths).
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        GameState game = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(game, db, 3); // [Kael, Torin, Lyra] / [Brenna, -1, -1]
        CombatState state = engine.StartBattle(game, "pack_haven_golem");

        state.QueuedFrontOrders = null!;
        Assert.True(FormationRules.TrySwapSlots(state, 0, 1));
        Assert.Equal(1, state.Heroes[0].SlotIndex);
        Assert.Equal(0, state.Heroes[1].SlotIndex);

        Assert.True(FormationRules.TrySwapSlots(state, 2, 3)); // Triggers Bond-Transform cleanup loop with null QueuedFrontOrders
        Assert.Equal(3, state.Heroes[2].SlotIndex);
        Assert.Equal(2, state.Heroes[3].SlotIndex);

        // Subcase C: Short QueuedFrontOrders (length 1) safely bounds-checks and still clears a stale slot-0 Bond Transform.
        CombatState stateShort = engine.StartBattle(game, "pack_haven_golem");
        stateShort.QueuedFrontOrders =
        [
            CoreTestFixtures.TransformOrder("chassis_bond", bondPartnerHeroId: "hero_lyra")
        ];
        Assert.True(FormationRules.TrySwapSlots(stateShort, 2, 3)); // Moves Lyra to Back Row; clears slot-0 Bond Transform without OOB
        Assert.Null(stateShort.QueuedFrontOrders[0]);
        Assert.Equal(3, stateShort.Heroes[2].SlotIndex);
        Assert.Equal(2, stateShort.Heroes[3].SlotIndex);
    }
}
