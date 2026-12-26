using Dracokith.App;
using Dracokith.Combat;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.Models;
using Dracokith.Core.World;
using Dracokith.Systems;
using Dracokith.World;
using Godot;

namespace Dracokith.Debug;

/// <summary>
/// Automated Godot 4.8 headless runtime integration smoke test launched via
/// <c>godot4 --headless --path godot -- --smoke-test</c>.
/// Exercises autoload DB loading, all 3 2.5D zones, 6-hero leader cycling, obstacles/shrine/field-clear,
/// live IsometricCombatArena vs Aegis-Warden (Aspect Loom transform + visual swap, Kith Art Siphon,
/// Phase-1 Reserve Vent, Combo Preview, ApplyDebugRefresh), all 6 Overlays (including moral choice &amp;
/// NG+ Solvayne Vault), F1 Playtest Overlay, live JSON hot-reload, and disk snapshot round-trip,
/// exiting cleanly with code <c>0</c> on PASS or <c>1</c> on FAIL with zero ObjectDB leaks.
/// </summary>
public partial class HeadlessSmokeTest : Node
{
    private const string SmokeSnapshotSlot = "smoke_test_slot";

    private MainController _main = null!;
    private string _suite = "all";
    private bool _started;

    public void StartSmokeTest(MainController main, string suite = "all")
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _main = main;
        _suite = string.IsNullOrWhiteSpace(suite) ? "all" : suite.Trim().ToLowerInvariant();
        _ = RunAllChecksAsync();
    }

    private async Task RunAllChecksAsync()
    {
        var passedSteps = new List<string>();
        int exitCode = 1;

        try
        {
            GD.Print($"[SMOKE TEST] Starting Dracokith Godot 4.8 headless runtime integration verification (suite='{_suite}')...");

            // Wait 1 frame for SceneTree readiness
            await NextFrameAsync();

            bool runSandbox = _suite is "all" or "sandbox";
            bool runCombatUx = _suite is "all" or "combat-ux";
            bool runCampaign = _suite is "all" or "campaign";

            if (runSandbox)
            {
                await VerifyAutoloadsAndDatabaseAsync();
                passedSteps.Add("[sandbox] 1. Autoloads, 8 data/*.json tables (6 story beats) & Audio 100 BPM clock");

                await VerifyAllThreeZonesAsync();
                passedSteps.Add("[sandbox] 2. TitleScreen + 3 2.5D Zones (PastoralValley, AncientMiniRuins, StarterHaven)");

                await VerifyExplorationVerbsShrineAndFieldClearAsync();
                passedSteps.Add("[sandbox] 3. 6-Hero Leader Cycle, Field Obstacles, Hidden Shrine & Instant Field-Clear");

                await VerifyCombatArenaAndKithLoomAsync();
                passedSteps.Add("[sandbox] 4. IsometricCombatArena (boss_aegis_warden: 3+3, Aspect Loom swap, Kith Siphon, Reserve Vent, Combo Preview, DebugRefresh)");

                await VerifyAllOverlaysAsync();
                passedSteps.Add("[sandbox] 5. All 6 Overlays (campfire, fishing, barter, haven, codex_mentor, world_map, dialogue[moral_choice + ng_plus_vault])");

                await VerifyDebugOverlayHotReloadAndSnapshotAsync();
                passedSteps.Add("[sandbox] 6. F1 PlaytestDebugOverlay, Live JSON Hot-Reload & Snapshot Round-Trip");
            }

            if (runCombatUx)
            {
                string[] combatScenarios =
                [
                    "combat_stage0_solo",
                    "combat_stage1_duo",
                    "combat_stage2_trio_loom",
                    "combat_stage3_reserve",
                    "combat_full_6_sandbox"
                ];
                await RunProbeScenarioGroupAsync("combat-ux", combatScenarios, passedSteps);
            }

            if (runCampaign)
            {
                string[] campaignScenarios =
                [
                    "campaign_full_arc",
                    "sandbox_and_f1_jump"
                ];
                await RunProbeScenarioGroupAsync("campaign", campaignScenarios, passedSteps);
                await VerifyInstantFieldClearStoryBeatTriggerAsync();
            }

            // Tear down temporary combat/zone/snapshot cleanly and flush deferred frees before quit
            GameSession.Instance?.DeleteSnapshotOnDisk(SmokeSnapshotSlot);
            GameSession.Instance?.DeleteSnapshotOnDisk(HeadlessE2eProbeRunner.CampaignSnapshotSlot);
            _main.CloseActiveOverlay();
            _main.DebugOverlay?.CloseDrawer();
            _main.ExitCombatCleanly();
            await NextFrameAsync();
            await NextFrameAsync();

            GD.Print($"[SMOKE TEST PASS] Suite '{_suite}' — all {passedSteps.Count} runtime verification stages passed cleanly:");
            for (int i = 0; i < passedSteps.Count; i++)
            {
                GD.Print($"  [OK] {passedSteps[i]}");
            }

            exitCode = 0;
        }
        catch (Exception ex)
        {
            GD.PushError($"[SMOKE TEST FAIL] {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
            GD.PrintErr($"[SMOKE TEST FAIL] {ex.Message}");
            try
            {
                GameSession.Instance?.DeleteSnapshotOnDisk(SmokeSnapshotSlot);
                GameSession.Instance?.DeleteSnapshotOnDisk(HeadlessE2eProbeRunner.CampaignSnapshotSlot);
            }
            catch
            {
                // Best-effort cleanup on failure
            }

            exitCode = 1;
        }
        finally
        {
            try
            {
                _main.CloseActiveOverlay();
                _main.DebugOverlay?.CloseDrawer();
                _main.ExitCombatCleanly();
            }
            catch
            {
                // Best-effort cleanup
            }

            // Flush queued frees and managed RefCounted wrappers before terminating SceneTree so ObjectDB reports 0 leaks.
            await NextFrameAsync();
            await NextFrameAsync();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            await NextFrameAsync();
            GetTree().Quit(exitCode);
        }
    }

    private async Task RunProbeScenarioGroupAsync(string suiteTag, string[] scenarios, List<string> passedSteps)
    {
        var probeRunner = new HeadlessE2eProbeRunner { Name = $"SmokeProbeRunner_{suiteTag}" };
        AddChild(probeRunner);
        try
        {
            for (int i = 0; i < scenarios.Length; i++)
            {
                string scenario = scenarios[i];
                HeadlessE2eProbeReport report = await probeRunner.ExecuteScenarioAsync(_main, scenario);
                if (!report.Passed || report.Errors.Count > 0)
                {
                    throw new InvalidOperationException(
                        $"[{suiteTag}] Scenario '{scenario}' failed: {string.Join(" | ", report.Errors)}");
                }

                string metricsNote = report.OpenStageRatioRoot.HasValue
                    ? $" (party={report.PartyCount}, btns={report.PrimaryRootButtons}/{report.TotalRootButtons}, open={report.OpenStageRatioRoot:0.000}/{report.OpenStageRatioExecuting:0.000})"
                    : $" (party={report.PartyCount}, stage={report.StageIndex}, beats={report.CompletedBeats.Count})";
                passedSteps.Add($"[{suiteTag}] {scenario}{metricsNote}");
            }
        }
        finally
        {
            RemoveChild(probeRunner);
            probeRunner.QueueFree();
            await NextFrameAsync();
        }
    }

    private async Task VerifyAutoloadsAndDatabaseAsync()
    {
        GameSession? session = GameSession.Instance;
        Assert(session is not null, "GameSession autoload instance is null.");
        Assert(session!.IsInitialized, $"GameSession failed to initialize: {session.LastLoadError}");
        Assert(string.IsNullOrEmpty(session.LastLoadError), $"Unexpected GameSession load error: {session.LastLoadError}");

        BalanceDatabase db = session.Db;
        Assert(db.Heroes.Count == 6, $"Expected 6 heroes, got {db.Heroes.Count}.");
        Assert(db.Skills.Count >= 80, $"Expected >= 80 skills, got {db.Skills.Count}.");
        Assert(db.Chassis.Count == 3, $"Expected 3 chassis, got {db.Chassis.Count}.");
        Assert(db.Affinities.Count == 4, $"Expected 4 affinities, got {db.Affinities.Count}.");
        Assert(db.Catalysts.Count == 3, $"Expected 3 catalysts, got {db.Catalysts.Count}.");
        Assert(db.Enemies.Count >= 9, $"Expected >= 9 enemies, got {db.Enemies.Count}.");
        Assert(db.EncounterPacks.Count >= 10, $"Expected >= 10 encounter packs, got {db.EncounterPacks.Count}.");
        Assert(db.Mentors.Count == 3, $"Expected 3 mentors, got {db.Mentors.Count}.");
        Assert(db.HavenPlots.Count == 4, $"Expected 4 haven plots, got {db.HavenPlots.Count}.");
        Assert(db.FishSpecies.Count == 6, $"Expected 6 fish species, got {db.FishSpecies.Count}.");
        Assert(db.Zones.Count == 3, $"Expected 3 zones, got {db.Zones.Count}.");
        Assert(db.FieldObstacles.Count == 9, $"Expected 9 field obstacles, got {db.FieldObstacles.Count}.");
        Assert(db.ForageNodes.Count == 4, $"Expected 4 forage nodes, got {db.ForageNodes.Count}.");
        Assert(db.AspectShrines.Count == 1, $"Expected 1 aspect shrine, got {db.AspectShrines.Count}.");
        Assert(db.StoryBeats.Count == 6, $"Expected 6 story beats, got {db.StoryBeats.Count}.");

        ProceduralAudioEngine audio = ProceduralAudioEngine.Instance
            ?? throw new InvalidOperationException("ProceduralAudioEngine autoload instance is null.");
        audio.PlayUiConfirm();
        audio.StartFishingBeat();
        await NextFrameAsync();
        double beatOffset = audio.GetBeatTimingOffsetSeconds();
        Assert(beatOffset is >= -0.35 and <= 0.35, $"Unexpected fishing beat offset {beatOffset}.");
        audio.StopFishingBeat();

        TitleScreenController titleScreen = _main.TitleScreen
            ?? throw new InvalidOperationException("TitleScreen failed to instantiate.");
        Assert(GodotObject.IsInstanceValid(titleScreen), "TitleScreen instance is invalid.");
        titleScreen.OpenTitleScreen();
        await NextFrameAsync();
        Assert(titleScreen.Visible, "TitleScreen failed to become visible.");

        // Regression check: opening & closing an F1 Direct Overlay from TitleScreen restores TitleScreen (no blank-screen soft-lock)
        _main.OpenOverlayById("codex_mentor", "codex");
        await NextFrameAsync();
        Assert(_main.ActiveOverlay is not null && !titleScreen.Visible, "Direct overlay from TitleScreen did not hide TitleScreen.");
        _main.CloseActiveOverlay();
        await NextFrameAsync();
        Assert(_main.ActiveOverlay is null && titleScreen.Visible, "Closing direct overlay from TitleScreen did not restore TitleScreen.");
    }

    private async Task VerifyAllThreeZonesAsync()
    {
        _main.ClearPendingStoryBeats();
        GameSession.Instance.StartNewGame(
            DifficultyPreset.Normal,
            ngPlus: false,
            startMode: GameStartMode.VerticalSliceSandbox);

        // Zone 1: Pastoral Valley
        _main.TransitionToZone("zone_pastoral_valley", "default");
        await NextFrameAsync();
        ZoneBase3D? valley = _main.ActiveZone;
        Assert(valley is not null, "PastoralValley zone did not load.");
        Assert(valley!.ZoneId == "zone_pastoral_valley", $"Expected zone_pastoral_valley, got {valley.ZoneId}.");
        Assert(valley.Camera is not null && valley.Player is not null && valley.Hud is not null, "PastoralValley missing Camera/Player/Hud.");
        Assert(valley.RoamingEnemies.Count >= 3, $"PastoralValley expected >= 3 roaming packs, got {valley.RoamingEnemies.Count}.");
        Assert(valley.Interactables.Count >= 10, $"PastoralValley expected >= 10 interactables, got {valley.Interactables.Count}.");

        // Zone 2: Ancient Mini-Ruins
        _main.TransitionToZone("zone_ancient_ruins", "default");
        await NextFrameAsync();
        ZoneBase3D? ruins = _main.ActiveZone;
        Assert(ruins is not null, "AncientMiniRuins zone did not load.");
        Assert(ruins!.ZoneId == "zone_ancient_ruins", $"Expected zone_ancient_ruins, got {ruins.ZoneId}.");
        Assert(ruins.Camera is not null && ruins.Player is not null && ruins.Hud is not null, "AncientMiniRuins missing Camera/Player/Hud.");
        Assert(ruins.RoamingEnemies.Count >= 5, $"AncientMiniRuins expected >= 5 packs/bosses, got {ruins.RoamingEnemies.Count}.");
        Assert(ruins.Interactables.Count >= 5, $"AncientMiniRuins expected >= 5 interactables, got {ruins.Interactables.Count}.");

        // Zone 3: Starter Haven
        _main.TransitionToZone("zone_frontier_haven", "default");
        await NextFrameAsync();
        ZoneBase3D? haven = _main.ActiveZone;
        Assert(haven is not null, "StarterHaven zone did not load.");
        Assert(haven!.ZoneId == "zone_frontier_haven", $"Expected zone_frontier_haven, got {haven.ZoneId}.");
        Assert(haven.Camera is not null && haven.Player is not null && haven.Hud is not null, "StarterHaven missing Camera/Player/Hud.");
        Assert(haven.Interactables.Count >= 6, $"StarterHaven expected >= 6 interactables, got {haven.Interactables.Count}.");

        // Return to Pastoral Valley for Field-Verb, Shrine & Instant Field-Clear checks
        _main.TransitionToZone("zone_pastoral_valley", "default");
        await NextFrameAsync();
    }

    private async Task VerifyExplorationVerbsShrineAndFieldClearAsync()
    {
        GameSession session = GameSession.Instance;
        ZoneBase3D valley = _main.ActiveZone ?? throw new InvalidOperationException("PastoralValley not active.");

        // Hot-cycle through all 6 heroes
        var seenLeaders = new HashSet<string>(StringComparer.Ordinal)
        {
            session.ActiveFieldLeader.HeroId
        };
        for (int i = 0; i < 6; i++)
        {
            HeroRuntimeState? next = session.CycleFieldLeader(1);
            Assert(next is not null, "CycleFieldLeader returned null.");
            seenLeaders.Add(next!.HeroId);
            valley.Player.SyncActiveLeaderVisual(showBadge: true);
        }

        Assert(seenLeaders.Count == 6, $"Expected to cycle through all 6 heroes, only visited {seenLeaders.Count}.");

        // Resolve Valley field-verb obstacles (bramble gate + cracked boulder -> shrine path)
        ObstacleResolutionResult obs1 = session.TryResolveObstacle("obs_valley_bramble_gate");
        Assert(obs1.Success, $"Failed to resolve obs_valley_bramble_gate: {obs1.Error}");

        ObstacleResolutionResult obs2 = session.TryResolveObstacle("obs_valley_cracked_boulder");
        Assert(obs2.Success, $"Failed to resolve obs_valley_cracked_boulder: {obs2.Error}");

        // Unlock Hidden Aspect Shrine (shrine_stone_bastion -> affinity_stone + catalyst_anchor)
        AspectShrineResult shrineRes = session.TryUnlockAspectShrine("shrine_stone_bastion");
        Assert(shrineRes.Success, $"Failed to unlock shrine_stone_bastion: {shrineRes.Error}");
        Assert(session.State.Party.UnlockedAspectIds.Contains("affinity_stone"), "shrine_stone_bastion did not unlock affinity_stone.");
        Assert(session.State.Party.UnlockedAspectIds.Contains("catalyst_anchor"), "shrine_stone_bastion did not unlock catalyst_anchor.");

        // Instant Field-Clear weak pack (Lv 2 vs Lv 10 party >= +8 delta)
        Assert(session.CanInstantFieldClear("pack_valley_weak"), "Expected pack_valley_weak to be eligible for Instant Field-Clear.");
        InstantFieldClearResult clearRes = session.TryInstantFieldClear("pack_valley_weak");
        Assert(clearRes.Cleared, $"Instant Field-Clear failed on pack_valley_weak: {clearRes.Reason}");
        Assert(clearRes.ExpAwardedPerHero > 0, "Instant Field-Clear awarded 0 EXP.");

        valley.RefreshWorldState();
        await NextFrameAsync();
    }

    private async Task VerifyCombatArenaAndKithLoomAsync()
    {
        GameSession session = GameSession.Instance;

        // Pre-load Lingering Delve Strain so Front Kith Art + Phase-1 Reserve Vent are immediately testable.
        session.DebugSetStrain(75);
        session.DebugSetNeutralRng(true);

        _main.StartBattleEncounter("pack_boss_warden", isAmbushEx: false);
        await NextFrameAsync();

        IsometricCombatArenaController? arena = _main.ActiveCombatArena;
        Assert(arena is not null && arena.IsEncounterActive, "IsometricCombatArena failed to activate for pack_boss_warden.");
        Assert(arena!.HeroActors.Count == 6, $"Expected 6 hero billboards (3+3), got {arena.HeroActors.Count}.");
        Assert(arena.EnemyActors.Count == 1, $"Expected 1 boss billboard (boss_aegis_warden), got {arena.EnemyActors.Count}.");
        Assert(arena.EnemyActors[0].HasFlatBarrierVisual, "boss_aegis_warden missing Flat Barrier visual ring.");
        Assert(_main.ActiveZone is not null && !_main.ActiveZone.Visible, "Active world zone was not hidden during combat.");

        CombatState combat = session.ActiveCombat ?? throw new InvalidOperationException("ActiveCombat is null.");
        Assert(combat.ActiveStrain == 75, $"Expected ActiveStrain=75 carryover, got {combat.ActiveStrain}.");

        // Verify Aspect Loom Modal + Splice Previews (Vanguard/Ember/Anchor AND Bond/Lyra Hybrid)
        arena.OpenAspectLoomModal();
        await NextFrameAsync();
        Assert(arena.AspectLoomModal.IsOpen, "AspectLoomModal failed to open.");
        arena.AspectLoomModal.SelectSplice("chassis_vanguard", "affinity_ember", "catalyst_anchor", string.Empty);
        Assert(
            arena.AspectLoomModal.CurrentPreview is not null && arena.AspectLoomModal.CurrentPreview.IsValid,
            "AspectLoomModal failed to produce valid Vanguard/Ember/Anchor splice preview.");
        arena.CloseAspectLoomModal();

        AspectSplicePreview bondPreview = session.PreviewAspectSplice("chassis_bond", "affinity_gale", null, "hero_lyra");
        Assert(bondPreview.IsValid, "Failed to preview chassis_bond + hero_lyra Ally-Resonance Hybrid.");

        // Queue Front Slot 0 (Kael): Aspect Loom Transform -> Vanguard + Ember + Anchor
        CombatantState front0 = FormationRules.GetHeroAtSlot(combat, 0) ?? throw new InvalidOperationException("Missing front slot 0.");
        Assert(front0.DefinitionId == "hero_kael", $"Expected hero_kael in front slot 0, got {front0.DefinitionId}.");
        OrderQueueResult transformQueue = arena.QueueFrontOrder(0, new CombatOrder
        {
            ActorId = front0.Id,
            ActorSlotIndex = 0,
            IsPlayer = true,
            ActionType = CombatActionType.Transform,
            ChassisId = "chassis_vanguard",
            AffinityId = "affinity_ember",
            CatalystId = "catalyst_anchor"
        });
        Assert(transformQueue.Success, $"Failed to queue Kael Transform: {string.Join("; ", transformQueue.Errors)}");

        // Queue Front Slot 1: Fixed-Element Kith Art Siphon
        CombatantState front1 = FormationRules.GetHeroAtSlot(combat, 1) ?? throw new InvalidOperationException("Missing front slot 1.");
        HeroDefinition front1Def = session.Db.Heroes[front1.DefinitionId];
        Assert(!string.IsNullOrWhiteSpace(front1Def.KithArtId), $"Hero {front1Def.Id} missing KithArtId.");
        OrderQueueResult kithQueue = arena.QueueFrontOrder(1, new CombatOrder
        {
            ActorId = front1.Id,
            ActorSlotIndex = 1,
            IsPlayer = true,
            ActionType = CombatActionType.KithArt,
            SkillId = front1Def.KithArtId,
            TargetIndex = 0
        });
        Assert(kithQueue.Success, $"Failed to queue Front Kith Art ({front1Def.KithArtId}): {string.Join("; ", kithQueue.Errors)}");

        // Queue Front Slot 2: Base elemental skill or Attack to form a previewable initiative ribbon
        CombatantState front2 = FormationRules.GetHeroAtSlot(combat, 2) ?? throw new InvalidOperationException("Missing front slot 2.");
        HeroDefinition front2Def = session.Db.Heroes[front2.DefinitionId];
        string? front2OffensiveSkill = front2Def.BaseSkillIds
            .FirstOrDefault(sid =>
                session.Db.Skills.TryGetValue(sid, out SkillDefinition? sdef) &&
                sdef.TargetScope is TargetScope.SingleEnemy or TargetScope.AllEnemies &&
                sdef.ApCost <= front2.CurrentAp);

        OrderQueueResult front2Queue = arena.QueueFrontOrder(2, new CombatOrder
        {
            ActorId = front2.Id,
            ActorSlotIndex = 2,
            IsPlayer = true,
            ActionType = front2OffensiveSkill is not null ? CombatActionType.Skill : CombatActionType.Attack,
            SkillId = front2OffensiveSkill,
            TargetIndex = 0
        });
        Assert(front2Queue.Success, $"Failed to queue Front Slot 2 order: {string.Join("; ", front2Queue.Errors)}");

        // Queue Phase-1 Back-Row Dedicated Reserve Vent
        string? ventHeroId = null;
        string? ventSkillId = null;
        for (int backSlot = 3; backSlot <= 5; backSlot++)
        {
            CombatantState? backHero = FormationRules.GetHeroAtSlot(combat, backSlot);
            if (backHero is null || !backHero.IsAlive)
            {
                continue;
            }

            HeroDefinition bDef = session.Db.Heroes[backHero.DefinitionId];
            if (!string.IsNullOrWhiteSpace(bDef.ReserveVentId) &&
                session.Db.Skills.TryGetValue(bDef.ReserveVentId, out SkillDefinition? vSkill) &&
                vSkill.StrainCost <= combat.AvailableStrain)
            {
                ventHeroId = backHero.Id;
                ventSkillId = vSkill.Id;
                break;
            }
        }

        Assert(ventHeroId is not null && ventSkillId is not null, "No eligible Back-Row Reserve Vent hero found.");
        OrderQueueResult ventQueue = arena.QueueReserveVent(ventHeroId!, ventSkillId!);
        Assert(ventQueue.Success, $"Failed to queue Phase-1 Reserve Vent ({ventHeroId}/{ventSkillId}): {string.Join("; ", ventQueue.Errors)}");
        Assert(combat.QueuedReserveVent is not null, "QueuedReserveVent remained null after QueueReserveVent.");

        // Verify Initiative & Combo Preview
        RoundInitiativePreview preview = session.Combat.PreviewRound(session.State, combat);
        Assert(preview.Ribbon.Count >= 4, $"Expected >= 4 entries in RoundInitiativePreview ribbon, got {preview.Ribbon.Count}.");

        // Execute Round 1 synchronously (skipAnimations: true)
        RoundExecutionResult? roundRes = arena.ExecuteCurrentRound(skipAnimations: true);
        Assert(roundRes is not null, "ExecuteCurrentRound returned null.");
        Assert(roundRes!.ReserveVentExecuted, "Phase-1 Reserve Vent did not execute during Round 1.");
        Assert(combat.Dragon.IsActive, "Kael Dragon transformation did not activate during Round 1.");

        CombatBillboardActor3D? kaelActor = arena.GetHeroActorById("hero_kael");
        Assert(kaelActor is not null && kaelActor.IsDragonVisual, "Kael's 3D billboard did not swap to Dragon visual after transform.");
        Assert(session.State.Telemetry.Entries.Count > 0, "No telemetry events recorded after combat round.");

        // Verify F1 ApplyDebugRefresh mid-combat
        session.DebugSetStrain(85);
        arena.ApplyDebugRefresh();
        await NextFrameAsync();
        Assert(combat.ActiveStrain == 85, $"ApplyDebugRefresh did not keep ActiveStrain at 85 (got {combat.ActiveStrain}).");

        // Clean battle exit back to Pastoral Valley
        session.NotifyBattleEnded(CombatOutcome.Victory);
        await NextFrameAsync();
        Assert(!_main.IsInCombat, "MainController still reports IsInCombat after NotifyBattleEnded.");
        Assert(_main.ActiveCombatArena is null, "ActiveCombatArena was not cleaned up after NotifyBattleEnded.");
        Assert(_main.ActiveZone is not null && _main.ActiveZone.Visible, "Active world zone was not restored after combat.");

        // Verify Arena Boss Rush orchestration + Opening EX Ambush (Stage 1: pack_boss_swarm -> Stage 2: pack_boss_warden)
        _main.StartBattleEncounter("arena_boss_rush", isAmbushEx: true);
        await NextFrameAsync();
        Assert(
            session.ActiveCombat is not null && session.ActiveCombat.EncounterPackId == "pack_boss_swarm" && session.ActiveCombat.IsAmbushEx,
            $"Boss Rush Stage 1 expected pack_boss_swarm (EX Ambush), got {session.ActiveCombat?.EncounterPackId ?? "null"} (EX={session.ActiveCombat?.IsAmbushEx}).");
        session.NotifyBattleEnded(CombatOutcome.Victory);
        await NextFrameAsync();
        await NextFrameAsync();
        Assert(
            session.ActiveCombat is not null && session.ActiveCombat.EncounterPackId == "pack_boss_warden" && session.ActiveCombat.IsAmbushEx,
            $"Boss Rush Stage 2 expected pack_boss_warden (EX Ambush), got {session.ActiveCombat?.EncounterPackId ?? "null"} (EX={session.ActiveCombat?.IsAmbushEx}).");
        _main.ExitCombatCleanly();
        await NextFrameAsync();
        Assert(!_main.IsInCombat && _main.ActiveZone is not null && _main.ActiveZone.Visible, "Boss Rush cleanup did not restore world zone.");
    }

    private async Task VerifyAllOverlaysAsync()
    {
        (string OverlayId, string ContextId)[] checks =
        [
            ("campfire", "camp_alder_hearth"),
            ("fishing", "fish_hole_alder_bend"),
            ("barter", "npc_kipp_barter"),
            ("haven", "plot_forge"),
            ("codex_mentor", "codex"),
            ("world_map", ""),
            ("dialogue", "moral_choice"),
            ("dialogue", "ng_plus_vault")
        ];

        for (int i = 0; i < checks.Length; i++)
        {
            (string overlayId, string ctx) = checks[i];
            await VerifySingleOverlayOpenAndCloseAsync(overlayId, ctx);
        }

        // Also test NG+ unsealed Vault path
        GameSession.Instance.DebugSetNgPlus(true);
        await VerifySingleOverlayOpenAndCloseAsync("dialogue", "ng_plus_vault");
        GameSession.Instance.DebugSetNgPlus(false);
    }

    private async Task VerifySingleOverlayOpenAndCloseAsync(string overlayId, string contextId)
    {
        _main.OpenOverlayById(overlayId, contextId);
        await NextFrameAsync();

        OverlayBase? active = _main.ActiveOverlay;
        Assert(active is not null, $"Overlay '{overlayId}' (context '{contextId}') did not become active.");
        Assert(active!.Visible && active.IsOverlayOpen, $"Overlay '{overlayId}' is not visible/open.");
        Assert(active.GetChildCount() > 0, $"Overlay '{overlayId}' has empty UI child hierarchy.");

        _main.CloseActiveOverlay();
        await NextFrameAsync();
        Assert(_main.ActiveOverlay is null, $"Overlay '{overlayId}' did not clear ActiveOverlay on close.");
        Assert(!active.Visible && !active.IsOverlayOpen, $"Overlay '{overlayId}' remained visible after CloseActiveOverlay.");
    }

    private async Task VerifyDebugOverlayHotReloadAndSnapshotAsync()
    {
        GameSession session = GameSession.Instance;
        PlaytestDebugOverlayController debug = _main.DebugOverlay;

        debug.OpenDrawer();
        await NextFrameAsync();
        Assert(debug.IsOpen, "PlaytestDebugOverlay failed to open.");

        // Live external JSON hot-reload
        BalanceReloadResult reload = debug.TriggerHotReload();
        Assert(reload.Success, $"Live JSON hot-reload failed: {string.Join(" | ", reload.Errors)}");

        // Snapshot Save -> Mutate -> Load Round-Trip Verification
        session.DebugAddZenny(777);
        int expectedZenny = session.State.Zenny;
        session.DebugSetStrain(42);

        (bool saveOk, string saveMsg) = debug.TriggerSaveSnapshot(SmokeSnapshotSlot);
        Assert(saveOk, $"Failed to save smoke test snapshot: {saveMsg}");
        Assert(
            session.ListSnapshotSlots().Contains(SmokeSnapshotSlot, StringComparer.Ordinal),
            $"Saved slot '{SmokeSnapshotSlot}' not listed by GameSession.ListSnapshotSlots().");

        session.DebugAddZenny(1234);
        session.DebugSetStrain(11);
        Assert(session.State.Zenny != expectedZenny, "Zenny mutation failed prior to snapshot restore.");

        (bool loadOk, string loadMsg) = debug.TriggerLoadSnapshot(SmokeSnapshotSlot);
        Assert(loadOk, $"Failed to load smoke test snapshot: {loadMsg}");
        await NextFrameAsync();

        Assert(
            session.State.Zenny == expectedZenny,
            $"Snapshot restore mismatch: expected Zenny={expectedZenny}, got {session.State.Zenny}.");
        Assert(
            session.State.Party.DelveLingeringStrain == 42,
            $"Snapshot restore mismatch: expected DelveLingeringStrain=42, got {session.State.Party.DelveLingeringStrain}.");

        bool deleted = session.DeleteSnapshotOnDisk(SmokeSnapshotSlot);
        Assert(deleted, $"Failed to delete temporary snapshot '{SmokeSnapshotSlot}'.");

        VerifyCanvasLayerVisibilitySemantics();

        debug.CloseDrawer();
        await NextFrameAsync();
        Assert(!debug.IsOpen, "PlaytestDebugOverlay failed to close.");
    }

    private void VerifyCanvasLayerVisibilitySemantics()
    {
        var hiddenRoot3D = new Node3D { Name = "SmokeHiddenNode3D", Visible = false };
        var outerHiddenLayer = new CanvasLayer { Name = "SmokeOuterHiddenLayer", Visible = false };
        var owningLayer = new CanvasLayer { Name = "SmokeOwningLayer", Visible = true };
        var testControl = new Control { Name = "SmokeCanvasLayerTestControl", Visible = true };

        try
        {
            _main.AddChild(hiddenRoot3D);
            hiddenRoot3D.AddChild(outerHiddenLayer);
            outerHiddenLayer.AddChild(owningLayer);
            owningLayer.AddChild(testControl);

            Assert(
                HeadlessE2eProbeRunner.IsControlEffectivelyVisibleInTree(testControl),
                "B-H02 regression: Control inside visible CanvasLayer under hidden Node3D/outer CanvasLayer must evaluate as effectively visible.");

            owningLayer.Visible = false;
            Assert(
                !HeadlessE2eProbeRunner.IsControlEffectivelyVisibleInTree(testControl),
                "B-H02 regression: Control must evaluate as hidden once its owning CanvasLayer is hidden.");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(hiddenRoot3D))
            {
                hiddenRoot3D.GetParent()?.RemoveChild(hiddenRoot3D);
                hiddenRoot3D.Free();
            }
        }
    }

    private async Task VerifyInstantFieldClearStoryBeatTriggerAsync()
    {
        GameSession session = GameSession.Instance;
        try
        {
            _main.CloseActiveOverlay();
            _main.DebugOverlay?.CloseDrawer();
            _main.ExitCombatCleanly();
            _main.ClearPendingStoryBeats();
            await NextFrameAsync();

            session.StartNewGame(DifficultyPreset.Normal, ngPlus: false, startMode: GameStartMode.StoryCampaign);
            _main.TransitionToZone(MicroContinentEngine.ValleyZoneId, "default");
            await NextFrameAsync();
            await NextFrameAsync();

            Assert(
                _main.ActiveOverlay is DialogueBondOverlayController beat0Dlg &&
                beat0Dlg.IsOverlayOpen &&
                string.Equals(beat0Dlg.ActiveStoryBeatId, "beat_00_valley_arrival", StringComparison.Ordinal),
                "C2-M01 regression check: beat_00_valley_arrival did not open on Stage-0 Valley arrival.");

            await CompleteActiveStoryDialogueAsync("beat_00_valley_arrival");
            Assert(
                session.State.Progression.IsBeatCompleted("beat_00_valley_arrival"),
                "C2-M01 regression check: beat_00_valley_arrival did not complete.");
            Assert(
                session.State.Party.Heroes.Count == 1 && !session.State.Party.HasHero("hero_torin"),
                $"C2-M01 regression check: expected solo Kael before Instant Field-Clear, got {session.State.Party.Heroes.Count} heroes.");

            PastoralValleyController valley = _main.ActiveZone as PastoralValleyController
                ?? throw new InvalidOperationException("C2-M01 regression check: PastoralValleyController is not active.");

            // Boost Stage-0 Kael to Lv 20 so pack_valley_scout (Lv 8) qualifies for Instant Field-Clear (+12 delta >= +8).
            session.DebugSetPartyLevel(20);
            valley.RefreshWorldState();
            await NextFrameAsync();

            RoamingEnemy3D scout = valley.FindRoamingPack("pack_valley_scout")
                ?? throw new InvalidOperationException("C2-M01 regression check: pack_valley_scout RoamingEnemy3D missing.");
            Assert(scout.CanBeFieldStruck, "C2-M01 regression check: pack_valley_scout must be strikeable at Stage 0.");
            Assert(
                session.CanInstantFieldClear("pack_valley_scout"),
                "C2-M01 regression check: Lv 20 Kael must qualify for Instant Field-Clear on pack_valley_scout.");

            // Position Kael within close-range Field-Strike sweep (1.65 <= 2.1) outside body contact radius (1.35) and strike.
            valley.Player.GlobalPosition = scout.GlobalPosition + new Vector3(-1.65f, 0.0f, 0.0f);
            valley.Player.TriggerFieldStrike();
            await NextFrameAsync();
            await NextFrameAsync();

            Assert(
                session.State.WorldSlice.DefeatedPackIds.Contains("pack_valley_scout"),
                "C2-M01 regression check: pack_valley_scout was not marked defeated after Instant Field-Clear.");
            Assert(
                !_main.IsInCombat,
                "C2-M01 regression check: Instant Field-Clear of pack_valley_scout must not launch combat.");
            Assert(
                _main.ActiveOverlay is DialogueBondOverlayController beat1Dlg &&
                beat1Dlg.IsOverlayOpen &&
                string.Equals(beat1Dlg.ActiveStoryBeatId, "beat_01_recruit_torin", StringComparison.Ordinal),
                $"C2-M01 regression: Instant Field-Clear of pack_valley_scout failed to trigger beat_01_recruit_torin (overlay={_main.ActiveOverlay?.OverlayId ?? "null"}, beat={(_main.ActiveOverlay as DialogueBondOverlayController)?.ActiveStoryBeatId ?? "none"}).");

            await CompleteActiveStoryDialogueAsync("beat_01_recruit_torin");
            Assert(
                session.State.Progression.IsBeatCompleted("beat_01_recruit_torin"),
                "C2-M01 regression check: beat_01_recruit_torin did not complete.");
            Assert(
                session.State.Party.HasHero("hero_torin") && session.State.Party.Heroes.Count == 2,
                $"C2-M01 regression check: completing beat_01_recruit_torin did not recruit hero_torin (party={session.State.Party.Heroes.Count}).");
        }
        finally
        {
            _main.CloseActiveOverlay();
            _main.DebugOverlay?.CloseDrawer();
            _main.ExitCombatCleanly();
            _main.ClearPendingStoryBeats();
            await NextFrameAsync();
        }
    }

    private async Task CompleteActiveStoryDialogueAsync(string expectedBeatId)
    {
        int safety = 0;
        while (_main.ActiveOverlay is DialogueBondOverlayController activeDlg &&
               activeDlg.IsOverlayOpen &&
               safety < 32)
        {
            Assert(
                string.Equals(activeDlg.ActiveStoryBeatId, expectedBeatId, StringComparison.Ordinal),
                $"Expected active story beat '{expectedBeatId}', got '{activeDlg.ActiveStoryBeatId}'.");
            Input.ParseInputEvent(new InputEventAction
            {
                Action = GameSession.InputActions.Interact,
                Pressed = true,
                Strength = 1.0f
            });
            await NextFrameAsync();
            Input.ParseInputEvent(new InputEventAction
            {
                Action = GameSession.InputActions.Interact,
                Pressed = false,
                Strength = 0.0f
            });
            await NextFrameAsync();
            safety++;
        }

        Assert(_main.ActiveOverlay is null, $"Story beat '{expectedBeatId}' overlay did not close cleanly after input.");
    }

    private async Task NextFrameAsync()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
