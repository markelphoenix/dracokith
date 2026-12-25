using Dracokith.App;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// Godot 4.8 3D Diagonal Isometric 3+3 Combat Arena Orchestrator (<see cref="Node3D"/>).
/// Implements classic <em>Breath of Fire</em> 3/4 diagonal staging (3 Front + 3 Back Hero billboards
/// opposing Enemies/Bosses), live Aspect Loom Dragon sprite swaps with <c>StrainBand</c> shader aura pulses,
/// Bond-partner merge animation, Flat Barrier rings, kinetic lunge/recoil/floating-popup playback at
/// 1x/2x/4x speed, full 4-Phase HUD, and F1 Playtest Overlay <see cref="ApplyDebugRefresh"/> integration.
/// </summary>
public partial class IsometricCombatArenaController : Node3D
{
    private sealed class PlaybackBeat
    {
        public float Duration { get; init; } = 0.42f;
        public Action Execute { get; init; } = static () => { };
    }

    private const string CombatHudScenePath = "res://scenes/ui/CombatHud.tscn";
    private const string AspectLoomModalScenePath = "res://scenes/ui/AspectLoomModal.tscn";

    // Classic BoF 3/4 diagonal isometric hero lane coordinates:
    // Front Row (Slots 0..2) forward on right diagonal; Back Row (Slots 3..5) recessed behind them.
    private static readonly Vector3[] HeroSlotPositions =
    [
        new Vector3(1.65f, 0.0f, -1.25f), // F0
        new Vector3(2.25f, 0.0f, 0.25f),  // F1
        new Vector3(2.85f, 0.0f, 1.75f),  // F2
        new Vector3(3.45f, 0.0f, -1.85f), // B3
        new Vector3(4.05f, 0.0f, -0.35f), // B4
        new Vector3(4.65f, 0.0f, 1.15f)   // B5
    ];

    private readonly List<CombatBillboardActor3D> _heroActors = [];
    private readonly List<CombatBillboardActor3D> _enemyActors = [];
    private readonly Queue<PlaybackBeat> _playbackQueue = new();

    private Camera3D _camera = null!;
    private DirectionalLight3D _sunLight = null!;
    private OmniLight3D _accentLight = null!;
    private WorldEnvironment _worldEnv = null!;
    private Godot.Environment _envResource = null!;
    private Node3D _stageRoot = null!;
    private StandardMaterial3D _floorMaterial = null!;
    private StandardMaterial3D _trimMaterial = null!;
    private StandardMaterial3D _propMaterial = null!;
    private Node3D _actorsRoot = null!;
    private CanvasLayer _hudLayer = null!;

    private bool _sceneBuilt;
    private bool _suppressStateChangedSignal;
    private float _currentBeatRemaining;
    private RoundExecutionResult? _pendingRoundResult;
    private CombatOutcome _pendingOutcome = CombatOutcome.Ongoing;

    public CombatHudController Hud { get; private set; } = null!;
    public AspectLoomModalController AspectLoomModal { get; private set; } = null!;
    public CombatState? CurrentCombat => GameSession.Instance?.ActiveCombat;
    public IReadOnlyList<CombatBillboardActor3D> HeroActors => _heroActors;
    public IReadOnlyList<CombatBillboardActor3D> EnemyActors => _enemyActors;
    public bool IsEncounterActive { get; private set; }
    public bool IsResolvingRound { get; private set; }

    public override void _Ready()
    {
        EnsureSceneBuilt();
        if (GameSession.Instance is not null)
        {
            GameSession.Instance.StateChanged += OnSessionStateChanged;
        }
    }

    public override void _ExitTree()
    {
        if (GameSession.Instance is not null)
        {
            GameSession.Instance.StateChanged -= OnSessionStateChanged;
        }

        CleanUpEncounter();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationVisibilityChanged && _sceneBuilt && GodotObject.IsInstanceValid(_hudLayer))
        {
            _hudLayer.Visible = Visible && IsEncounterActive;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!IsEncounterActive || !Visible)
        {
            return;
        }

        // Aspect Loom modal handles its own Cancel input when open
        if (AspectLoomModal.IsOpen)
        {
            return;
        }

        // Combat Speed 1x / 2x / 4x toggle (V / R2)
        if (@event.IsActionPressed(GameSession.InputActions.ToggleSpeed))
        {
            CycleCombatSpeed();
            GetViewport().SetInputAsHandled();
            return;
        }

        // Confirm Victory/Defeat summary banner via interact/enter
        if (Hud.IsSummaryVisible && (@event.IsActionPressed(GameSession.InputActions.Interact) || @event.IsActionPressed("ui_accept")))
        {
            ConfirmBattleEndAndExit();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (IsResolvingRound)
        {
            return;
        }

        // Cycle active Front-Row hero via Q / R / L1 / R1
        if (@event.IsActionPressed(GameSession.InputActions.CycleLeaderPrev))
        {
            CycleSelectedFrontHero(-1);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.CycleLeaderNext))
        {
            CycleSelectedFrontHero(1);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.Cancel) || @event.IsActionPressed("ui_cancel"))
        {
            if (Hud.TryCancelSubMode())
            {
                ProceduralAudioEngine.Instance?.PlayUiCancel();
                UpdateActorHighlights();
                GetViewport().SetInputAsHandled();
            }
        }
    }

    public override void _Process(double delta)
    {
        if (!IsEncounterActive)
        {
            return;
        }

        if (_sceneBuilt && GodotObject.IsInstanceValid(_hudLayer))
        {
            bool shouldShowHud = Visible && IsEncounterActive;
            if (_hudLayer.Visible != shouldShowHud)
            {
                _hudLayer.Visible = shouldShowHud;
            }
        }

        if (!IsResolvingRound)
        {
            return;
        }

        float speedMult = Math.Max(1.0f, GameSession.Instance?.CombatSpeedMultiplier ?? 1);
        _currentBeatRemaining -= (float)delta * speedMult;

        while (_currentBeatRemaining <= 0.0f && _playbackQueue.Count > 0)
        {
            PlaybackBeat next = _playbackQueue.Dequeue();
            next.Execute();
            _currentBeatRemaining = next.Duration;
        }

        if (_playbackQueue.Count == 0 && _currentBeatRemaining <= 0.0f)
        {
            FinishRoundPlayback();
        }
    }

    // =========================================================================
    // LOCKED PUBLIC INTEGRATION CONTRACT (for godot-main-debug-dev & tests)
    // =========================================================================

    /// <summary>
    /// Starts a live 3+3 isometric combat encounter for <paramref name="encounterPackId"/>,
    /// constructing all 6 Hero billboards and Enemy/Boss billboards, styling the zone diorama,
    /// activating the combat camera, and refreshing the 4-Phase Combat HUD.
    /// </summary>
    public void StartEncounter(
        string encounterPackId,
        bool isAmbushEx = false,
        string practiceGolemMode = "")
    {
        EnsureSceneBuilt();
        CleanUpEncounter();

        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            GD.PushError("[IsometricCombatArenaController] Cannot start encounter: GameSession is not initialized.");
            return;
        }

        _suppressStateChangedSignal = true;
        CombatState combat;
        try
        {
            string? golemOverride = string.IsNullOrWhiteSpace(practiceGolemMode) ? null : practiceGolemMode;
            combat = session.StartCombat(encounterPackId, isAmbushEx, golemOverride);
        }
        finally
        {
            _suppressStateChangedSignal = false;
        }

        ApplyZoneTheme(combat.ZoneId);
        SpawnAllCombatActors(combat, session.Db);

        IsEncounterActive = true;
        IsResolvingRound = false;
        _pendingRoundResult = null;
        _pendingOutcome = CombatOutcome.Ongoing;
        Visible = true;
        _hudLayer.Visible = true;
        _camera.Current = true;

        Hud.ClearEventTicker();
        Hud.HideComboBanner();
        Hud.HideBattleSummary();
        AspectLoomModal.CloseModal();

        string packName = session.Db.EncounterPacks.TryGetValue(encounterPackId, out EncounterPackDefinition? pack) && !string.IsNullOrWhiteSpace(pack.Name)
            ? pack.Name
            : encounterPackId;
        Hud.AppendEventMessage($"Encounter started: {packName} (Par {combat.ParRounds} rd).", UiThemeFactory.AntiqueGoldBright);
        if (isAmbushEx)
        {
            Hud.AppendEventMessage("FIELD-STRIKE AMBUSH EX! All 3 Front-Row heroes act before enemies in Round 1!", UiThemeFactory.DraconicAzure);
            Hud.ShowInlineBanner("OPENING AMBUSH EX TURN!", UiThemeFactory.DraconicAzure);
        }

        if (combat.ActiveStrain > 0)
        {
            Hud.AppendEventMessage($"Carried Delve Strain: {combat.ActiveStrain}% ({combat.CurrentStrainBand}).", UiThemeFactory.GetStrainBandColor(combat.CurrentStrainBand));
        }

        Hud.RefreshAll(combat, session.State, session.Db, isResolvingRound: false);
        UpdateActorHighlights();
        Hud.GrabDefaultCommandFocus();
    }

    /// <summary>
    /// Immediately refreshes all 3D billboards (Hero/Dragon sprites, StrainBand aura intensity,
    /// Bond merge stepping, Flat Barrier rings, newly spawned foes), Combat HUD, and open Aspect Loom modal
    /// whenever the F1 Playtest Overlay mutates <see cref="GameSession.State"/> or <see cref="GameSession.ActiveCombat"/>.
    /// </summary>
    public void ApplyDebugRefresh()
    {
        if (!IsEncounterActive || !_sceneBuilt)
        {
            return;
        }

        GameSession? session = GameSession.Instance;
        CombatState? combat = session?.ActiveCombat;
        if (session is null || !session.IsInitialized || combat is null)
        {
            return;
        }

        EnsureEnemyActorsMatchState(combat, session.Db);
        SyncAllActorsFromState(combat, session.Db, immediatePositions: false);
        Hud.RefreshAll(combat, session.State, session.Db, IsResolvingRound);
        UpdateActorHighlights();

        if (AspectLoomModal.IsOpen)
        {
            AspectLoomModal.RefreshPreview();
        }
    }

    /// <summary>
    /// Tears down all spawned combat billboards, stops playback queues, hides HUD/Loom overlays,
    /// and deactivates the combat camera with zero ObjectDB leaks.
    /// </summary>
    public void CleanUpEncounter()
    {
        IsEncounterActive = false;
        IsResolvingRound = false;
        _playbackQueue.Clear();
        _currentBeatRemaining = 0.0f;
        _pendingRoundResult = null;
        _pendingOutcome = CombatOutcome.Ongoing;

        for (int i = 0; i < _heroActors.Count; i++)
        {
            CombatBillboardActor3D actor = _heroActors[i];
            if (GodotObject.IsInstanceValid(actor) && !actor.IsQueuedForDeletion())
            {
                actor.ClearPopups();
                actor.GetParent()?.RemoveChild(actor);
                actor.Free();
            }
        }
        _heroActors.Clear();

        for (int i = 0; i < _enemyActors.Count; i++)
        {
            CombatBillboardActor3D actor = _enemyActors[i];
            if (GodotObject.IsInstanceValid(actor) && !actor.IsQueuedForDeletion())
            {
                actor.ClearPopups();
                actor.GetParent()?.RemoveChild(actor);
                actor.Free();
            }
        }
        _enemyActors.Clear();

        if (_sceneBuilt)
        {
            if (GodotObject.IsInstanceValid(_camera))
            {
                _camera.Current = false;
            }

            if (GodotObject.IsInstanceValid(AspectLoomModal))
            {
                AspectLoomModal.CloseModal();
            }

            if (GodotObject.IsInstanceValid(Hud))
            {
                Hud.HideBattleSummary();
                Hud.HideComboBanner();
            }

            if (GodotObject.IsInstanceValid(_hudLayer))
            {
                _hudLayer.Visible = false;
            }
        }
    }

    // =========================================================================
    // Public Query & Programmatic Driving Helpers (for Smoke Tests & Tools)
    // =========================================================================

    public CombatBillboardActor3D? GetHeroActorBySlot(int slotIndex)
    {
        CombatState? combat = CurrentCombat;
        if (combat is null)
        {
            return null;
        }

        CombatantState? hero = FormationRules.GetHeroAtSlot(combat, slotIndex);
        return hero is not null ? GetHeroActorById(hero.Id) : null;
    }

    public CombatBillboardActor3D? GetHeroActorById(string heroId)
    {
        for (int i = 0; i < _heroActors.Count; i++)
        {
            if (string.Equals(_heroActors[i].ActorId, heroId, StringComparison.Ordinal) ||
                string.Equals(_heroActors[i].DefinitionId, heroId, StringComparison.Ordinal))
            {
                return _heroActors[i];
            }
        }

        return null;
    }

    public CombatBillboardActor3D? GetEnemyActor(int enemyIndex) =>
        enemyIndex >= 0 && enemyIndex < _enemyActors.Count ? _enemyActors[enemyIndex] : null;

    public void OpenAspectLoomModal()
    {
        if (!IsEncounterActive || IsResolvingRound)
        {
            return;
        }

        AspectLoomModal.OpenModal();
    }

    public void CloseAspectLoomModal()
    {
        AspectLoomModal.CloseModal();
    }

    public OrderQueueResult QueueFrontOrder(int frontSlot, CombatOrder order)
    {
        GameSession session = GameSession.Instance;
        CombatState combat = session.ActiveCombat ?? throw new InvalidOperationException("No active combat.");
        OrderQueueResult res = session.Combat.QueueFrontOrder(session.State, combat, frontSlot, order);

        if (res.Success)
        {
            Hud.AdvanceToNextUnqueuedFrontSlot(combat);
            Hud.RefreshAll(combat, session.State, session.Db, IsResolvingRound);
            UpdateActorHighlights();
            Hud.GrabDefaultCommandFocus();
        }
        else if (res.Errors.Count > 0)
        {
            Hud.ShowInlineBanner(res.Errors[0], UiThemeFactory.StrainFeral);
            Hud.AppendEventMessage($"Order rejected: {res.Errors[0]}", UiThemeFactory.StrainFeral);
        }

        return res;
    }

    public OrderQueueResult QueueReserveVent(string heroId, string ventSkillId)
    {
        GameSession session = GameSession.Instance;
        CombatState combat = session.ActiveCombat ?? throw new InvalidOperationException("No active combat.");
        OrderQueueResult res = session.Combat.QueueReserveVent(session.State, combat, heroId, ventSkillId);

        if (res.Success)
        {
            Hud.RefreshAll(combat, session.State, session.Db, IsResolvingRound);
            UpdateActorHighlights();
            Hud.GrabDefaultCommandFocus();
        }
        else if (res.Errors.Count > 0)
        {
            Hud.ShowInlineBanner(res.Errors[0], UiThemeFactory.StrainFeral);
            Hud.AppendEventMessage($"Reserve Vent rejected: {res.Errors[0]}", UiThemeFactory.StrainFeral);
        }

        return res;
    }

    /// <summary>
    /// Locks Phase 0, runs the deterministic 4-Phase <see cref="CombatEngine.ExecuteRound"/>,
    /// and plays kinetic animations (or skips directly to final state when <paramref name="skipAnimations"/> is true).
    /// </summary>
    public RoundExecutionResult? ExecuteCurrentRound(bool skipAnimations = false)
    {
        if (!IsEncounterActive || IsResolvingRound)
        {
            return null;
        }

        GameSession? session = GameSession.Instance;
        CombatState? combat = session?.ActiveCombat;
        if (session is null || !session.IsInitialized || combat is null || combat.Outcome != CombatOutcome.Ongoing)
        {
            return null;
        }

        // Auto-assign basic Attack to any living unmerged Front hero without an explicit order
        int fallbackEnemyIdx = FindFirstAliveEnemyIndex(combat, Hud.SelectedEnemyIndex);
        for (int slot = 0; slot < 3; slot++)
        {
            CombatantState? fh = FormationRules.GetHeroAtSlot(combat, slot);
            if (fh is not null && fh.IsAlive && !fh.IsMerged && combat.QueuedFrontOrders[slot] is null)
            {
                session.Combat.QueueFrontOrder(session.State, combat, slot, new CombatOrder
                {
                    ActionType = CombatActionType.Attack,
                    TargetIndex = fallbackEnemyIdx
                });
            }
        }

        int logStartIndex = combat.RoundLog.Count;
        long telemetrySeqBefore = session.State.Telemetry.NextSequenceId;
        bool wasDragonBefore = combat.Dragon.IsActive;

        RoundExecutionResult result = session.Combat.ExecuteRound(session.State, combat);
        _pendingRoundResult = result;
        _pendingOutcome = result.Outcome;

        // Spawn billboards for any newly summoned adds (e.g. Boss 1 Swarmqueen Spore Mites)
        EnsureEnemyActorsMatchState(combat, session.Db);

        // Gather newly produced log & telemetry events for kinetic playback
        List<CombatLogEntry> newLogs = combat.RoundLog.Count > logStartIndex
            ? combat.RoundLog.GetRange(logStartIndex, combat.RoundLog.Count - logStartIndex)
            : [];
        List<TelemetryEvent> newTelemetry = session.State.Telemetry.Entries
            .Where(e => e.SequenceId >= telemetrySeqBefore)
            .ToList();

        if (skipAnimations)
        {
            SyncAllActorsFromState(combat, session.Db, immediatePositions: true);
            EmitCompactLogLinesToTicker(newLogs, newTelemetry, session.Db);
            FinishRoundPlayback();
            return result;
        }

        IsResolvingRound = true;
        Hud.HideComboBanner();
        Hud.RefreshAll(combat, session.State, session.Db, isResolvingRound: true);

        EnqueueRoundPlaybackBeats(combat, session.Db, result, newLogs, newTelemetry, wasDragonBefore);

        if (_playbackQueue.Count == 0)
        {
            FinishRoundPlayback();
        }
        else
        {
            _currentBeatRemaining = 0.0f; // Trigger first beat immediately on next _Process
        }

        return result;
    }

    /// <summary>
    /// Finalizes battle exit after the player confirms Victory/Defeat (or immediately retreats),
    /// calling <see cref="CleanUpEncounter"/> and emitting <see cref="GameSession.NotifyBattleEnded(CombatOutcome)"/>.
    /// </summary>
    public void ConfirmBattleEndAndExit()
    {
        CombatOutcome outcome = _pendingOutcome != CombatOutcome.Ongoing
            ? _pendingOutcome
            : (CurrentCombat?.Outcome ?? CombatOutcome.Victory);

        CleanUpEncounter();
        GameSession.Instance?.NotifyBattleEnded(outcome);
    }

    /// <summary>
    /// Safely retreats from the Hearthward Tactics Practice Golem drill immediately
    /// (reverting Dragon Form, un-merging any Bond partner, committing Strain, and emitting <c>BattleEnded</c>).
    /// </summary>
    public void RetreatPracticeDrill()
    {
        GameSession? session = GameSession.Instance;
        CombatState? combat = session?.ActiveCombat;
        if (session is not null && combat is not null)
        {
            if (combat.Dragon.IsActive)
            {
                AspectLoomEngine.Revert(session.Db, session.State, combat, applyDefensiveStance: false);
            }

            StrainEngine.CommitPostBattleDelveStrain(session.Db, session.State, combat);
            session.State.Party.ActiveFormation = combat.ActiveFormation;
            session.State.Party.FrontIndices = [.. combat.FrontIndices];
            session.State.Party.BackIndices = [.. combat.BackIndices];
            combat.Outcome = CombatOutcome.Fled;
            combat.Phase = CombatPhase.BattleEnded;
        }

        _pendingOutcome = CombatOutcome.Fled;
        CleanUpEncounter();
        GameSession.Instance?.NotifyBattleEnded(CombatOutcome.Fled);
    }

    // =========================================================================
    // Scene Construction (3D Diagonal Isometric Stage + CanvasLayer HUD/Loom)
    // =========================================================================

    private void EnsureSceneBuilt()
    {
        if (_sceneBuilt)
        {
            return;
        }

        // 1. Classic 3/4 Diagonal Isometric Camera (framed to leave Top Ribbon & Bottom Command Deck clear)
        _camera = new Camera3D
        {
            Name = "CombatIsometricCamera",
            Fov = 35.0f,
            Near = 0.1f,
            Far = 120.0f,
            Position = new Vector3(0.0f, 6.25f, 12.15f),
            Current = false
        };
        AddChild(_camera);
        _camera.LookAt(new Vector3(0.0f, -0.30f, 0.35f), Vector3.Up);

        // 2. Atmospheric Lighting & Environment
        _envResource = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color("#192336"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("#8DA2C4"),
            AmbientLightEnergy = 0.65f,
            FogEnabled = true,
            FogLightColor = new Color("#1F2C42"),
            FogDensity = 0.018f
        };
        _worldEnv = new WorldEnvironment
        {
            Name = "CombatEnvironment",
            Environment = _envResource
        };
        AddChild(_worldEnv);

        _sunLight = new DirectionalLight3D
        {
            Name = "ArenaKeyLight",
            LightColor = new Color("#FFF1D6"),
            LightEnergy = 1.35f,
            ShadowEnabled = true,
            RotationDegrees = new Vector3(-42.0f, -28.0f, 0.0f)
        };
        AddChild(_sunLight);

        _accentLight = new OmniLight3D
        {
            Name = "ArenaAccentLight",
            LightColor = UiThemeFactory.DraconicAzure,
            LightEnergy = 1.1f,
            OmniRange = 14.0f,
            Position = new Vector3(0.0f, 3.8f, -1.0f)
        };
        AddChild(_accentLight);

        // 3. Procedural 3D Isometric Arena Diorama Stage
        BuildArenaStageGeometry();

        // 4. Container for live 3D combat actor billboards
        _actorsRoot = new Node3D { Name = "CombatActors" };
        AddChild(_actorsRoot);

        // 5. CanvasLayer hosting CombatHud.tscn & AspectLoomModal.tscn
        _hudLayer = new CanvasLayer
        {
            Name = "CombatUiLayer",
            Layer = 10,
            Visible = false
        };
        AddChild(_hudLayer);

        Hud = InstantiateOrFallback<CombatHudController>(CombatHudScenePath, "CombatHud");
        _hudLayer.AddChild(Hud);

        AspectLoomModal = InstantiateOrFallback<AspectLoomModalController>(AspectLoomModalScenePath, "AspectLoomModal");
        _hudLayer.AddChild(AspectLoomModal);

        WireHudAndModalEvents();
        _sceneBuilt = true;
    }

    private void BuildArenaStageGeometry()
    {
        _stageRoot = new Node3D { Name = "ArenaStage" };
        AddChild(_stageRoot);

        _floorMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color("#2D3A4B"),
            Roughness = 0.88f
        };
        _trimMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color("#6D5B3B"),
            Roughness = 0.72f
        };
        _propMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color("#3A485C"),
            Roughness = 0.85f
        };

        // Main arena ground slab
        var floorMesh = new MeshInstance3D
        {
            Name = "ArenaFloor",
            Mesh = new BoxMesh { Size = new Vector3(17.5f, 0.5f, 11.5f) },
            MaterialOverride = _floorMaterial,
            Position = new Vector3(0.0f, -0.25f, 0.0f)
        };
        _stageRoot.AddChild(floorMesh);

        // Raised perimeter rim border
        var backWallTrim = new MeshInstance3D
        {
            Name = "BackTerraceRim",
            Mesh = new BoxMesh { Size = new Vector3(18.0f, 0.65f, 0.7f) },
            MaterialOverride = _trimMaterial,
            Position = new Vector3(0.0f, 0.12f, -5.4f)
        };
        _stageRoot.AddChild(backWallTrim);

        // Diagonal Hero Front-Row & Back-Row tactical lane mats
        var frontLaneMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(UiThemeFactory.AntiqueGold, 0.24f),
            EmissionEnabled = true,
            Emission = UiThemeFactory.AntiqueGold,
            EmissionEnergyMultiplier = 0.28f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.6f
        };
        var frontStrip = new MeshInstance3D
        {
            Name = "FrontRowDiagonalPad",
            Mesh = new BoxMesh { Size = new Vector3(1.55f, 0.03f, 4.9f) },
            MaterialOverride = frontLaneMat,
            Position = new Vector3(2.25f, 0.015f, 0.25f),
            RotationDegrees = new Vector3(0.0f, -21.8f, 0.0f)
        };
        _stageRoot.AddChild(frontStrip);

        var backLaneMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(UiThemeFactory.DraconicAzure, 0.20f),
            EmissionEnabled = true,
            Emission = UiThemeFactory.DraconicAzure,
            EmissionEnergyMultiplier = 0.25f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.6f
        };
        var backStrip = new MeshInstance3D
        {
            Name = "BackRowDiagonalPad",
            Mesh = new BoxMesh { Size = new Vector3(1.50f, 0.03f, 4.9f) },
            MaterialOverride = backLaneMat,
            Position = new Vector3(4.05f, 0.015f, -0.35f),
            RotationDegrees = new Vector3(0.0f, -21.8f, 0.0f)
        };
        _stageRoot.AddChild(backStrip);

        var enemyLaneMat = new StandardMaterial3D
        {
            AlbedoColor = new Color("#C84E4E", 0.20f),
            EmissionEnabled = true,
            Emission = new Color("#E05A5A"),
            EmissionEnergyMultiplier = 0.22f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.6f
        };
        var enemyStrip = new MeshInstance3D
        {
            Name = "EnemyDiagonalPad",
            Mesh = new BoxMesh { Size = new Vector3(3.1f, 0.03f, 5.2f) },
            MaterialOverride = enemyLaneMat,
            Position = new Vector3(-2.55f, 0.015f, -0.15f),
            RotationDegrees = new Vector3(0.0f, -21.8f, 0.0f)
        };
        _stageRoot.AddChild(enemyStrip);

        // Background atmospheric pillars / silhouettes for depth parallax
        Vector3[] pillarPositions =
        [
            new Vector3(-6.2f, 1.8f, -4.6f),
            new Vector3(-2.6f, 2.2f, -5.0f),
            new Vector3(2.2f, 2.0f, -5.0f),
            new Vector3(6.2f, 1.7f, -4.5f)
        ];

        for (int i = 0; i < pillarPositions.Length; i++)
        {
            var pillar = new MeshInstance3D
            {
                Name = $"BackdropPillar_{i}",
                Mesh = new CylinderMesh
                {
                    TopRadius = 0.42f,
                    BottomRadius = 0.56f,
                    Height = 3.6f,
                    RadialSegments = 8
                },
                MaterialOverride = _propMaterial,
                Position = pillarPositions[i]
            };
            _stageRoot.AddChild(pillar);
        }
    }

    private void ApplyZoneTheme(string zoneId)
    {
        switch (zoneId)
        {
            case "zone_pastoral_valley":
                _envResource.BackgroundColor = new Color("#5E8EC2");
                _envResource.FogLightColor = new Color("#7EA7CF");
                _envResource.AmbientLightColor = new Color("#CFE2F5");
                _sunLight.LightColor = new Color("#FFF4D4");
                _accentLight.LightColor = new Color("#FFE49C");
                _floorMaterial.AlbedoColor = new Color("#4F7B49");
                _trimMaterial.AlbedoColor = new Color("#8A7350");
                _propMaterial.AlbedoColor = new Color("#3A663B");
                break;

            case "zone_frontier_haven":
                _envResource.BackgroundColor = new Color("#2D3A4F");
                _envResource.FogLightColor = new Color("#3A475E");
                _envResource.AmbientLightColor = new Color("#D4C2A5");
                _sunLight.LightColor = new Color("#FFE6BD");
                _accentLight.LightColor = UiThemeFactory.AntiqueGoldBright;
                _floorMaterial.AlbedoColor = new Color("#6B5B4A");
                _trimMaterial.AlbedoColor = new Color("#9A7844");
                _propMaterial.AlbedoColor = new Color("#52453A");
                break;

            default: // zone_ancient_ruins
                _envResource.BackgroundColor = new Color("#162133");
                _envResource.FogLightColor = new Color("#1D2C44");
                _envResource.AmbientLightColor = new Color("#7DA6C8");
                _sunLight.LightColor = new Color("#D8ECFF");
                _accentLight.LightColor = UiThemeFactory.DraconicAzure;
                _floorMaterial.AlbedoColor = new Color("#2C394B");
                _trimMaterial.AlbedoColor = new Color("#4B6378");
                _propMaterial.AlbedoColor = new Color("#3B4B5F");
                break;
        }
    }

    // =========================================================================
    // Actor Spawning & Synchronization
    // =========================================================================

    private void SpawnAllCombatActors(CombatState combat, BalanceDatabase db)
    {
        // Spawn all 6 Heroes into their Front (0..2) and Back (3..5) diagonal slots
        for (int i = 0; i < combat.Heroes.Count; i++)
        {
            CombatantState hero = combat.Heroes[i];
            Vector3 pos = GetHeroSlotPosition(hero.SlotIndex);
            var actor = new CombatBillboardActor3D
            {
                Name = $"HeroActor_{hero.DefinitionId}"
            };
            _actorsRoot.AddChild(actor);
            actor.Initialize(hero, pos, isBossOrGolem: false, db, combat);
            _heroActors.Add(actor);
        }

        // Spawn all Enemies / Bosses opposing them diagonally
        EnsureEnemyActorsMatchState(combat, db);
        SyncAllActorsFromState(combat, db, immediatePositions: true);
    }

    private void EnsureEnemyActorsMatchState(CombatState combat, BalanceDatabase db)
    {
        bool leadIsBoss = combat.Enemies.Count > 0 &&
                          (combat.Enemies[0].IsBoss || combat.Enemies[0].BossArchetype == BossArchetype.PracticeGolem);
        for (int i = _enemyActors.Count; i < combat.Enemies.Count; i++)
        {
            CombatantState enemy = combat.Enemies[i];
            bool isBossOrGolem = enemy.IsBoss ||
                                 enemy.BossArchetype == BossArchetype.PracticeGolem ||
                                 string.Equals(enemy.DefinitionId, "enemy_practice_golem", StringComparison.Ordinal);
            Vector3 pos = GetEnemySlotPosition(i, combat.Enemies.Count, isBossOrGolem, leadIsBoss);

            var actor = new CombatBillboardActor3D
            {
                Name = $"EnemyActor_{enemy.Id}"
            };
            _actorsRoot.AddChild(actor);
            actor.Initialize(enemy, pos, isBossOrGolem, db, combat);
            _enemyActors.Add(actor);
        }
    }

    private void SyncAllActorsFromState(CombatState combat, BalanceDatabase db, bool immediatePositions)
    {
        CombatantState? kaelState = HeroStatCalculator.FindHeroCombatant(combat, HeroStatCalculator.KaelHeroId);
        Vector3? kaelAnchor = kaelState is not null ? GetHeroSlotPosition(kaelState.SlotIndex) : null;

        for (int i = 0; i < combat.Heroes.Count; i++)
        {
            CombatantState hero = combat.Heroes[i];
            CombatBillboardActor3D? actor = GetHeroActorById(hero.Id);
            if (actor is null || !GodotObject.IsInstanceValid(actor))
            {
                continue;
            }

            Vector3 targetHome = GetHeroSlotPosition(hero.SlotIndex);
            actor.SyncFromState(hero, combat, db, targetHome, kaelAnchor, immediatePositions);
        }

        for (int i = 0; i < combat.Enemies.Count && i < _enemyActors.Count; i++)
        {
            CombatantState enemy = combat.Enemies[i];
            CombatBillboardActor3D actor = _enemyActors[i];
            if (!GodotObject.IsInstanceValid(actor))
            {
                continue;
            }

            bool isBossOrGolem = enemy.IsBoss || enemy.BossArchetype == BossArchetype.PracticeGolem;
            bool leadIsBoss = combat.Enemies.Count > 0 &&
                              (combat.Enemies[0].IsBoss || combat.Enemies[0].BossArchetype == BossArchetype.PracticeGolem);
            Vector3 targetHome = GetEnemySlotPosition(i, combat.Enemies.Count, isBossOrGolem, leadIsBoss);
            actor.SyncFromState(enemy, combat, db, targetHome, null, immediatePositions);
        }
    }

    private void UpdateActorHighlights()
    {
        CombatState? combat = CurrentCombat;
        if (combat is null)
        {
            return;
        }

        CombatantState? selectedFront = FormationRules.GetHeroAtSlot(combat, Hud.SelectedFrontSlot);
        CombatantState? swapSource = Hud.SwapSourceSlot >= 0
            ? FormationRules.GetHeroAtSlot(combat, Hud.SwapSourceSlot)
            : null;

        for (int i = 0; i < _heroActors.Count; i++)
        {
            CombatBillboardActor3D actor = _heroActors[i];
            if (!GodotObject.IsInstanceValid(actor)) continue;
            bool isCmd = !IsResolvingRound && selectedFront is not null && string.Equals(actor.ActorId, selectedFront.Id, StringComparison.Ordinal);
            bool isSwap = !IsResolvingRound && swapSource is not null && string.Equals(actor.ActorId, swapSource.Id, StringComparison.Ordinal);
            actor.SetHighlights(isCmd, isTargetSelected: false, isSwapSource: isSwap);
        }

        for (int i = 0; i < _enemyActors.Count; i++)
        {
            CombatBillboardActor3D actor = _enemyActors[i];
            if (!GodotObject.IsInstanceValid(actor)) continue;
            bool isTarget = !IsResolvingRound && i == Hud.SelectedEnemyIndex;
            actor.SetHighlights(isActiveCommand: false, isTargetSelected: isTarget, isSwapSource: false);
        }
    }

    private static Vector3 GetHeroSlotPosition(int slotIndex) =>
        HeroSlotPositions[Math.Clamp(slotIndex, 0, HeroSlotPositions.Length - 1)];

    private static Vector3 GetEnemySlotPosition(int enemyIndex, int totalCount, bool isBossOrGolem, bool leadIsBoss)
    {
        if (totalCount <= 1)
        {
            return new Vector3(-2.45f, 0.0f, -0.10f);
        }

        if (totalCount == 2)
        {
            return enemyIndex == 0
                ? new Vector3(-2.10f, 0.0f, -1.15f)
                : new Vector3(-2.85f, 0.0f, 1.15f);
        }

        if (leadIsBoss)
        {
            if (enemyIndex == 0 || isBossOrGolem)
            {
                return new Vector3(-3.30f, 0.0f, -0.15f);
            }

            return enemyIndex switch
            {
                1 => new Vector3(-1.75f, 0.0f, -1.55f),
                2 => new Vector3(-2.05f, 0.0f, 1.55f),
                3 => new Vector3(-3.85f, 0.0f, -1.75f),
                _ => new Vector3(-4.05f, 0.0f, 1.65f)
            };
        }

        return enemyIndex switch
        {
            0 => new Vector3(-1.85f, 0.0f, -1.55f),
            1 => new Vector3(-2.50f, 0.0f, 0.05f),
            2 => new Vector3(-3.15f, 0.0f, 1.65f),
            3 => new Vector3(-3.85f, 0.0f, -1.35f),
            _ => new Vector3(-4.25f, 0.0f, 1.25f)
        };
    }

    // =========================================================================
    // HUD & Aspect Loom Event Wiring
    // =========================================================================

    private void WireHudAndModalEvents()
    {
        Hud.FrontSlotSelected += _ => UpdateActorHighlights();
        Hud.EnemyTargetSelected += _ => UpdateActorHighlights();

        Hud.SlotSwapRequested += (slotA, slotB) =>
        {
            GameSession? sess = GameSession.Instance;
            CombatState? combat = sess?.ActiveCombat;
            if (sess is null || combat is null || IsResolvingRound) return;

            if (sess.Combat.SwapSlots(combat, slotA, slotB))
            {
                SyncAllActorsFromState(combat, sess.Db, immediatePositions: false);
                Hud.AppendEventMessage($"Zero-cost Row Swap: Slot {slotA} <-> Slot {slotB}.", UiThemeFactory.DraconicAzure);
                Hud.RefreshAll(combat, sess.State, sess.Db, IsResolvingRound);
                UpdateActorHighlights();
                Hud.GrabDefaultCommandFocus();
            }
            else
            {
                Hud.ShowInlineBanner("Cannot swap that slot (Merged Bond partner locked).", UiThemeFactory.StrainOverdrive);
            }
        };

        Hud.FormationSwitchRequested += formation =>
        {
            GameSession? sess = GameSession.Instance;
            CombatState? combat = sess?.ActiveCombat;
            if (sess is null || combat is null || IsResolvingRound) return;

            if (sess.Combat.SwitchFormation(sess.State, combat, formation))
            {
                Hud.AppendEventMessage($"Formation -> {FormationRules.GetDisplayName(formation)} (Free).", UiThemeFactory.AntiqueGoldBright);
                Hud.RefreshAll(combat, sess.State, sess.Db, IsResolvingRound);
                Hud.GrabDefaultCommandFocus();
            }
        };

        Hud.FreeScanRequested += enemyIdx =>
        {
            GameSession? sess = GameSession.Instance;
            CombatState? combat = sess?.ActiveCombat;
            if (sess is null || combat is null || IsResolvingRound) return;

            ScanActionResult scan = sess.Combat.ExecuteFreeScan(sess.State, combat, enemyIdx);
            if (scan.Success)
            {
                CombatBillboardActor3D? foeActor = GetEnemyActor(enemyIdx);
                foeActor?.SpawnFloatingText("SCANNED!", UiThemeFactory.DraconicAzure, isLarge: false);
                SyncAllActorsFromState(combat, sess.Db, immediatePositions: false);

                string azureNote = scan.AzureRuneSkills.Count > 0
                    ? $" | Azure Rune: {string.Join(", ", scan.AzureRuneSkills.Select(a => $"{a.CurrentPips}/{a.RequiredPips}"))}"
                    : string.Empty;
                Hud.AppendEventMessage(
                    $"Scan: {scan.EnemyName} {scan.CurrentHp}/{scan.MaxHp} HP | Barrier {scan.FlatBarrierValue} | Disrupt {scan.DisruptMeter}/{scan.DisruptThreshold}{azureNote}",
                    UiThemeFactory.DraconicAzure);

                if (scan.UnlockedMentorFeats.Count > 0)
                {
                    Hud.ShowInlineBanner("MENTOR FEAT UNLOCKED (Scan Milestone)!", UiThemeFactory.AntiqueGoldBright);
                }

                Hud.RefreshAll(combat, sess.State, sess.Db, IsResolvingRound);
            }
        };

        Hud.FrontOrderQueued += (slot, order) => QueueFrontOrder(slot, order);

        Hud.FrontOrderCleared += slot =>
        {
            GameSession? sess = GameSession.Instance;
            CombatState? combat = sess?.ActiveCombat;
            if (sess is null || combat is null || IsResolvingRound) return;

            sess.Combat.ClearFrontOrder(combat, slot);
            Hud.RefreshAll(combat, sess.State, sess.Db, IsResolvingRound);
            UpdateActorHighlights();
            Hud.GrabDefaultCommandFocus();
        };

        Hud.ReserveVentQueued += (heroId, ventId) => QueueReserveVent(heroId, ventId);

        Hud.ReserveVentCleared += () =>
        {
            GameSession? sess = GameSession.Instance;
            CombatState? combat = sess?.ActiveCombat;
            if (sess is null || combat is null || IsResolvingRound) return;

            sess.Combat.ClearReserveVent(combat);
            Hud.RefreshAll(combat, sess.State, sess.Db, IsResolvingRound);
            Hud.GrabDefaultCommandFocus();
        };

        Hud.OpenAspectLoomRequested += OpenAspectLoomModal;
        Hud.ExecuteRoundRequested += () => ExecuteCurrentRound(skipAnimations: false);
        Hud.ToggleSpeedRequested += CycleCombatSpeed;

        Hud.PracticeGolemModeChanged += modeId =>
        {
            GameSession? sess = GameSession.Instance;
            CombatState? combat = sess?.ActiveCombat;
            if (sess is null || combat is null || IsResolvingRound) return;

            sess.State.Haven.PracticeGolemMode = modeId;
            for (int i = 0; i < combat.Enemies.Count; i++)
            {
                if (combat.Enemies[i].BossArchetype == BossArchetype.PracticeGolem)
                {
                    EnemyAi.ConfigurePracticeGolem(combat.Enemies[i], modeId);
                }
            }

            SyncAllActorsFromState(combat, sess.Db, immediatePositions: false);
            Hud.AppendEventMessage($"Practice Golem Mode -> {EnemyAi.ParsePracticeGolemMode(modeId)}.", UiThemeFactory.DraconicAzure);
            Hud.RefreshAll(combat, sess.State, sess.Db, IsResolvingRound);
        };

        Hud.PracticeRetreatRequested += RetreatPracticeDrill;
        Hud.BattleEndConfirmed += ConfirmBattleEndAndExit;

        AspectLoomModal.SpliceConfirmed += (chassisId, affinityId, catalystId, partnerHeroId) =>
        {
            GameSession? sess = GameSession.Instance;
            CombatState? combat = sess?.ActiveCombat;
            if (sess is null || combat is null) return;

            CombatantState? kael = HeroStatCalculator.FindHeroCombatant(combat, HeroStatCalculator.KaelHeroId);
            if (kael is null || !kael.IsFrontRow) return;

            QueueFrontOrder(kael.SlotIndex, new CombatOrder
            {
                ActionType = CombatActionType.Transform,
                ChassisId = chassisId,
                AffinityId = string.IsNullOrWhiteSpace(affinityId) ? null : affinityId,
                CatalystId = string.IsNullOrWhiteSpace(catalystId) ? null : catalystId,
                BondPartnerHeroId = string.IsNullOrWhiteSpace(partnerHeroId) ? null : partnerHeroId
            });
            Hud.GrabDefaultCommandFocus();
        };

        AspectLoomModal.ModalClosed += () => Hud.GrabDefaultCommandFocus();
    }

    // =========================================================================
    // Kinetic Round Playback Choreography (1x / 2x / 4x Speed)
    // =========================================================================

    private void EnqueueRoundPlaybackBeats(
        CombatState combat,
        BalanceDatabase db,
        RoundExecutionResult result,
        List<CombatLogEntry> newLogs,
        List<TelemetryEvent> newTelemetry,
        bool wasDragonBefore)
    {
        float speedMult = Math.Max(1.0f, GameSession.Instance?.CombatSpeedMultiplier ?? 1);
        int comboChimeStep = 0;
        bool dragonSwappedDuringPlayback = false;

        // 1. Play back each structured CombatLogEntry sequentially
        for (int i = 0; i < newLogs.Count; i++)
        {
            CombatLogEntry log = newLogs[i];
            CombatLogEntry capturedLog = log;
            bool isComboHit = !string.IsNullOrWhiteSpace(log.ComboName);
            int chimeIdx = isComboHit ? ++comboChimeStep : 0;

            float beatDuration = log.Phase == CombatPhase.ReserveVent
                ? 0.48f
                : (log.ActionName.StartsWith("Transform:", StringComparison.Ordinal) || log.ActionName.Contains("Overburn", StringComparison.OrdinalIgnoreCase)
                    ? 0.62f
                    : (isComboHit ? 0.44f : 0.34f));

            _playbackQueue.Enqueue(new PlaybackBeat
            {
                Duration = beatDuration,
                Execute = () =>
                {
                    CombatBillboardActor3D? actor = FindActorById(capturedLog.ActorId);
                    CombatBillboardActor3D? target = FindActorById(capturedLog.TargetId);

                    if (capturedLog.Phase == CombatPhase.ReserveVent)
                    {
                        ProceduralAudioEngine.Instance?.PlayReserveVent();
                        actor?.PlayTransformBurst(UiThemeFactory.DraconicAzure, speedMult);
                        actor?.SpawnFloatingText($"P1 VENT: {capturedLog.ActionName}", UiThemeFactory.DraconicAzure, isLarge: true);
                        Hud.ShowInlineBanner($"PHASE 1 RESERVE VENT: {capturedLog.ActionName} ({capturedLog.StrainDelta}% Strain)", UiThemeFactory.DraconicAzure);
                        Hud.AppendEventMessage($"[P1] {capturedLog.Message}", UiThemeFactory.DraconicAzure);
                        return;
                    }

                    if (capturedLog.ActionName.StartsWith("Transform:", StringComparison.Ordinal))
                    {
                        dragonSwappedDuringPlayback = true;
                        ProceduralAudioEngine.Instance?.PlayDragonTransform();
                        SyncAllActorsFromState(combat, db, immediatePositions: false);
                        actor?.PlayTransformBurst(UiThemeFactory.GetStrainBandColor(combat.CurrentStrainBand), speedMult);
                        actor?.SpawnFloatingText(capturedLog.ActionName, UiThemeFactory.AntiqueGoldBright, isLarge: true);
                        Hud.ShowInlineBanner(capturedLog.ActionName, UiThemeFactory.DraconicAzure);
                        Hud.AppendEventMessage(capturedLog.Message, UiThemeFactory.DraconicAzure);
                        return;
                    }

                    if (string.Equals(capturedLog.ActionName, "Revert", StringComparison.Ordinal))
                    {
                        dragonSwappedDuringPlayback = true;
                        ProceduralAudioEngine.Instance?.PlayUiCancel();
                        SyncAllActorsFromState(combat, db, immediatePositions: false);
                        actor?.SpawnFloatingText("REVERT (+25% DEF)", UiThemeFactory.DraconicAzure, isLarge: false);
                        Hud.AppendEventMessage(capturedLog.Message, UiThemeFactory.DraconicAzure);
                        return;
                    }

                    if (capturedLog.ActionName.Contains("Overburn", StringComparison.OrdinalIgnoreCase) ||
                        capturedLog.ActionName.Contains("Ironbound", StringComparison.OrdinalIgnoreCase))
                    {
                        dragonSwappedDuringPlayback = true;
                        ProceduralAudioEngine.Instance?.PlayOverburn();
                        SyncAllActorsFromState(combat, db, immediatePositions: false);
                        for (int e = 0; e < _enemyActors.Count; e++)
                        {
                            _enemyActors[e].PlayRecoilAndFlash(UiThemeFactory.StrainOverburn, speedMult);
                        }

                        actor?.SpawnFloatingText("100% OVERBURN SHOCKWAVE!", UiThemeFactory.StrainOverburn, isLarge: true);
                        Hud.ShowInlineBanner("100% OVERBURN BACKLASH SHOCKWAVE!", UiThemeFactory.StrainOverburn);
                        Hud.AppendEventMessage(capturedLog.Message, UiThemeFactory.StrainOverburn);
                        return;
                    }

                    // Classify friendly ally-targeted actions (items, heals, buffs) & elemental absorbs cleanly
                    bool isFriendlyAllyAction = actor is { IsPlayer: true } && target is { IsPlayer: true };
                    bool isItemAction = capturedLog.Message.Contains(" used ", StringComparison.OrdinalIgnoreCase);
                    bool isHealOrAbsorbText = capturedLog.Message.Contains("healed", StringComparison.OrdinalIgnoreCase) ||
                                              capturedLog.Message.Contains("restored", StringComparison.OrdinalIgnoreCase) ||
                                              capturedLog.Message.Contains("absorbed", StringComparison.OrdinalIgnoreCase);
                    bool isFriendlySupportOrHeal = isFriendlyAllyAction || isItemAction || isHealOrAbsorbText;

                    // Only lunge toward opposing targets (not friendly heals/items)
                    if (!isFriendlySupportOrHeal && actor is not null && target is not null && !ReferenceEquals(actor, target))
                    {
                        actor.PlayLunge(target.Position, speedMult);
                    }

                    // Resolve item effect type (if ActionName matches a Consumable or FishSpecies) for exact popup color/SFX
                    string? itemEffectType = isItemAction ? ResolveItemEffectTypeByName(db, capturedLog.ActionName) : null;

                    if (chimeIdx > 0)
                    {
                        ProceduralAudioEngine.Instance?.PlayComboChime(chimeIdx);
                        Hud.ShowComboBanner(Math.Max(chimeIdx, combat.RoundComboHitCounter), combat.RoundComboDamageTotal, capturedLog.ComboName ?? "CHAIN");
                    }
                    else if (string.Equals(itemEffectType, "reduce_strain", StringComparison.Ordinal))
                    {
                        ProceduralAudioEngine.Instance?.PlayReserveVent();
                    }
                    else if (capturedLog.StrainDelta < 0)
                    {
                        ProceduralAudioEngine.Instance?.PlayKithSiphon();
                    }
                    else if (isFriendlySupportOrHeal)
                    {
                        ProceduralAudioEngine.Instance?.PlayUiConfirm();
                    }
                    else if (capturedLog.DamageOrHeal > 0)
                    {
                        ProceduralAudioEngine.Instance?.PlayHit(capturedLog.IsCrit);
                    }

                    if (target is not null)
                    {
                        if (capturedLog.IsWardBlocked)
                        {
                            target.SpawnFloatingText("WARD 0!", UiThemeFactory.DraconicAzure, isLarge: false);
                        }
                        else if (capturedLog.IsBarrierBlocked)
                        {
                            target.PlayRecoilAndFlash(new Color("#6EEBFF"), speedMult);
                            target.SpawnFloatingText("BARRIER BLOCKED (0)", new Color("#6EEBFF"), isLarge: false);
                        }
                        else if (isFriendlySupportOrHeal)
                        {
                            if (string.Equals(itemEffectType, "restore_ap", StringComparison.Ordinal))
                            {
                                target.PlayTransformBurst(UiThemeFactory.ApBlue, speedMult);
                                target.SpawnFloatingText($"+{capturedLog.DamageOrHeal} AP", UiThemeFactory.ApBlue, isLarge: false);
                            }
                            else if (string.Equals(itemEffectType, "reduce_strain", StringComparison.Ordinal))
                            {
                                target.PlayTransformBurst(UiThemeFactory.DraconicAzure, speedMult);
                                target.SpawnFloatingText($"-{capturedLog.DamageOrHeal}% STRAIN", UiThemeFactory.DraconicAzure, isLarge: false);
                            }
                            else if (string.Equals(itemEffectType, "heal_hp_and_ap", StringComparison.Ordinal))
                            {
                                target.PlayTransformBurst(UiThemeFactory.HpGreen, speedMult);
                                target.SpawnFloatingText($"+{capturedLog.DamageOrHeal} HP/AP", UiThemeFactory.HpGreen, isLarge: false);
                            }
                            else if (capturedLog.DamageOrHeal > 0)
                            {
                                target.PlayTransformBurst(UiThemeFactory.HpGreen, speedMult);
                                target.SpawnFloatingText($"+{capturedLog.DamageOrHeal} HP", UiThemeFactory.HpGreen, isLarge: false);
                            }
                            else
                            {
                                target.PlayTransformBurst(UiThemeFactory.AntiqueGoldBright, speedMult);
                                target.SpawnFloatingText(capturedLog.ActionName, UiThemeFactory.AntiqueGoldBright, isLarge: false);
                            }
                        }
                        else if (capturedLog.DamageOrHeal > 0)
                        {
                            Color hitCol = capturedLog.IsCrit
                                ? UiThemeFactory.AntiqueGoldBright
                                : (capturedLog.IsWeak ? UiThemeFactory.StrainOverdrive : Colors.White);
                            target.PlayRecoilAndFlash(hitCol, speedMult);

                            string suffix = capturedLog.IsCrit ? " CRIT!" : (capturedLog.IsWeak ? " WEAK!" : string.Empty);
                            target.SpawnFloatingText($"{capturedLog.DamageOrHeal}{suffix}", hitCol, isLarge: capturedLog.IsCrit || chimeIdx > 0);
                        }
                    }

                    Color lineCol = chimeIdx > 0
                        ? UiThemeFactory.AntiqueGoldBright
                        : (isFriendlySupportOrHeal
                            ? UiThemeFactory.HpGreen
                            : (capturedLog.IsWeak ? UiThemeFactory.StrainOverdrive : UiThemeFactory.TextLight));
                    Hud.AppendEventMessage(capturedLog.Message, lineCol);
                }
            });
        }

        // 2. Highlight special telemetry events (Azure Rune Insight/Learned, Disrupt Break EX, Reserve Assists, Emergency Vault)
        for (int t = 0; t < newTelemetry.Count; t++)
        {
            TelemetryEvent ev = newTelemetry[t];
            if (ev.EventType is not (TelemetryEventType.SkillLearned or
                                     TelemetryEventType.InsightGain or
                                     TelemetryEventType.DisruptBreak or
                                     TelemetryEventType.ExTurn or
                                     TelemetryEventType.ReserveAssist or
                                     TelemetryEventType.Counter or
                                     TelemetryEventType.FeralCheck))
            {
                continue;
            }

            TelemetryEvent capturedEv = ev;
            _playbackQueue.Enqueue(new PlaybackBeat
            {
                Duration = 0.36f,
                Execute = () =>
                {
                    CombatBillboardActor3D? target = FindActorById(capturedEv.TargetId) ?? FindActorById(capturedEv.ActorId);
                    switch (capturedEv.EventType)
                    {
                        case TelemetryEventType.SkillLearned:
                            ProceduralAudioEngine.Instance?.PlayComboChime(6);
                            string skName = !string.IsNullOrWhiteSpace(capturedEv.SkillId) && db.Skills.TryGetValue(capturedEv.SkillId, out SkillDefinition? sk)
                                ? sk.Name
                                : (capturedEv.SkillId ?? "Codex Skill");
                            Hud.ShowInlineBanner($"✦ AZURE RUNE LEARNED: {skName} (Open Party Codex!)", UiThemeFactory.DraconicAzure);
                            target?.SpawnFloatingText($"LEARNED: {skName}!", UiThemeFactory.DraconicAzure, isLarge: true, verticalOffset: 0.35f);
                            Hud.AppendEventMessage(capturedEv.Summary, UiThemeFactory.DraconicAzure);
                            break;

                        case TelemetryEventType.InsightGain:
                            target?.SpawnFloatingText($"✦ INSIGHT +{capturedEv.Value}", new Color("#7EF0FF"), isLarge: false, verticalOffset: 0.25f);
                            Hud.AppendEventMessage(capturedEv.Summary, new Color("#7EF0FF"));
                            break;

                        case TelemetryEventType.DisruptBreak:
                            ProceduralAudioEngine.Instance?.PlayComboChime(5);
                            Hud.ShowInlineBanner("DISRUPT BREAK! (+25% DMG & STAGGER EX TURN!)", UiThemeFactory.AntiqueGoldBright);
                            target?.SpawnFloatingText("DISRUPT BREAK!", UiThemeFactory.AntiqueGoldBright, isLarge: true);
                            Hud.AppendEventMessage(capturedEv.Summary, UiThemeFactory.AntiqueGoldBright);
                            break;

                        case TelemetryEventType.ExTurn:
                            ProceduralAudioEngine.Instance?.PlayComboChime(4);
                            target?.SpawnFloatingText("EX TURN!", UiThemeFactory.AntiqueGoldBright, isLarge: true);
                            Hud.AppendEventMessage(capturedEv.Summary, UiThemeFactory.AntiqueGoldBright);
                            break;

                        case TelemetryEventType.ReserveAssist:
                            ProceduralAudioEngine.Instance?.PlayReserveVent();
                            target?.SpawnFloatingText("RESERVE ASSIST!", UiThemeFactory.DraconicAzure, isLarge: false);
                            Hud.AppendEventMessage(capturedEv.Summary, UiThemeFactory.DraconicAzure);
                            break;

                        case TelemetryEventType.Counter:
                            ProceduralAudioEngine.Instance?.PlayHit(crit: true);
                            FindActorById(capturedEv.ActorId)?.SpawnFloatingText("COUNTER!", UiThemeFactory.AntiqueGoldBright, isLarge: false);
                            Hud.AppendEventMessage(capturedEv.Summary, UiThemeFactory.AntiqueGoldBright);
                            break;

                        case TelemetryEventType.FeralCheck:
                            bool wentFeral = capturedEv.Summary.Contains("FERAL", StringComparison.OrdinalIgnoreCase) &&
                                             !capturedEv.Summary.Contains("auto-passed", StringComparison.OrdinalIgnoreCase) &&
                                             !capturedEv.Summary.Contains("passed", StringComparison.OrdinalIgnoreCase);
                            Color feralCol = wentFeral ? UiThemeFactory.StrainFeral : UiThemeFactory.DraconicAzure;
                            FindActorById(capturedEv.ActorId)?.SpawnFloatingText(
                                wentFeral ? "FERAL SURGE!" : "FERAL CHECK PASSED!",
                                feralCol,
                                isLarge: wentFeral);
                            Hud.AppendEventMessage(capturedEv.Summary, feralCol);
                            break;
                    }
                }
            });
        }

        if (result.EmergencyVaultTriggered)
        {
            _playbackQueue.Enqueue(new PlaybackBeat
            {
                Duration = 0.50f,
                Execute = () =>
                {
                    SyncAllActorsFromState(combat, db, immediatePositions: false);
                    Hud.ShowInlineBanner("EMERGENCY BACK-ROW VAULT! Vaulted heroes are RATTLED (1 rd)!", UiThemeFactory.StrainOverdrive);
                    Hud.AppendEventMessage("Front Row collapsed! Back Row vaulted forward (Rattled -25% DEF/AGL for 1 round).", UiThemeFactory.StrainOverdrive);
                }
            });
        }

        // Guarantee Dragon visual swap runs if state changed even without explicit log beat
        if (!dragonSwappedDuringPlayback && wasDragonBefore != combat.Dragon.IsActive)
        {
            _playbackQueue.Enqueue(new PlaybackBeat
            {
                Duration = 0.25f,
                Execute = () => SyncAllActorsFromState(combat, db, immediatePositions: false)
            });
        }
    }

    private void FinishRoundPlayback()
    {
        IsResolvingRound = false;
        _playbackQueue.Clear();
        _currentBeatRemaining = 0.0f;

        GameSession? session = GameSession.Instance;
        CombatState? combat = session?.ActiveCombat;
        if (session is null || combat is null)
        {
            return;
        }

        SyncAllActorsFromState(combat, session.Db, immediatePositions: false);
        Hud.RefreshAll(combat, session.State, session.Db, isResolvingRound: false);
        UpdateActorHighlights();

        RoundExecutionResult? roundRes = _pendingRoundResult;
        if (combat.Outcome != CombatOutcome.Ongoing)
        {
            if (combat.Outcome == CombatOutcome.Victory)
            {
                ProceduralAudioEngine.Instance?.PlayVictoryFanfare();
            }

            BattleEndSummary summary = roundRes?.BattleEnd ?? new BattleEndSummary
            {
                Outcome = combat.Outcome,
                RoundsElapsed = combat.RoundNumber,
                ParRounds = combat.ParRounds,
                CommittedDelveStrain = session.State.Party.DelveLingeringStrain
            };
            Hud.ShowBattleSummary(summary, combat, session.State, session.Db);
        }
        else
        {
            Hud.GrabDefaultCommandFocus();
        }
    }

    private void EmitCompactLogLinesToTicker(
        List<CombatLogEntry> newLogs,
        List<TelemetryEvent> newTelemetry,
        BalanceDatabase db)
    {
        for (int i = 0; i < newLogs.Count; i++)
        {
            Hud.AppendEventMessage(newLogs[i].Message, UiThemeFactory.TextLight);
        }

        for (int i = 0; i < newTelemetry.Count; i++)
        {
            TelemetryEvent ev = newTelemetry[i];
            if (ev.EventType == TelemetryEventType.SkillLearned)
            {
                string skName = !string.IsNullOrWhiteSpace(ev.SkillId) && db.Skills.TryGetValue(ev.SkillId, out SkillDefinition? sk)
                    ? sk.Name
                    : (ev.SkillId ?? "Codex Skill");
                Hud.ShowInlineBanner($"✦ AZURE RUNE LEARNED: {skName}", UiThemeFactory.DraconicAzure);
            }
        }
    }

    // =========================================================================
    // Helper Methods
    // =========================================================================

    private void OnSessionStateChanged()
    {
        if (_suppressStateChangedSignal || !IsEncounterActive)
        {
            return;
        }

        ApplyDebugRefresh();
    }

    private void CycleCombatSpeed()
    {
        if (GameSession.Instance is not { IsInitialized: true } sess)
        {
            return;
        }

        int speed = sess.DebugCycleCombatSpeed();
        Hud.ShowInlineBanner($"COMBAT SPEED: {speed}x", UiThemeFactory.AntiqueGoldBright);
        if (sess.ActiveCombat is not null)
        {
            Hud.RefreshAll(sess.ActiveCombat, sess.State, sess.Db, IsResolvingRound);
        }
    }

    private void CycleSelectedFrontHero(int delta)
    {
        CombatState? combat = CurrentCombat;
        if (combat is null)
        {
            return;
        }

        int cur = Hud.SelectedFrontSlot;
        for (int step = 1; step <= 3; step++)
        {
            int next = ((cur + (delta * step)) % 3 + 3) % 3;
            CombatantState? candidate = FormationRules.GetHeroAtSlot(combat, next);
            if (candidate is not null && candidate.IsAlive && !candidate.IsMerged)
            {
                ProceduralAudioEngine.Instance?.PlayUiMove();
                Hud.SelectFrontSlot(next);
                return;
            }
        }
    }

    private CombatBillboardActor3D? FindActorById(string? actorId)
    {
        if (string.IsNullOrWhiteSpace(actorId))
        {
            return null;
        }

        for (int i = 0; i < _heroActors.Count; i++)
        {
            if (string.Equals(_heroActors[i].ActorId, actorId, StringComparison.Ordinal) ||
                string.Equals(_heroActors[i].DefinitionId, actorId, StringComparison.Ordinal))
            {
                return _heroActors[i];
            }
        }

        for (int i = 0; i < _enemyActors.Count; i++)
        {
            if (string.Equals(_enemyActors[i].ActorId, actorId, StringComparison.Ordinal) ||
                string.Equals(_enemyActors[i].DefinitionId, actorId, StringComparison.Ordinal))
            {
                return _enemyActors[i];
            }
        }

        return null;
    }

    private static int FindFirstAliveEnemyIndex(CombatState combat, int preferredIndex)
    {
        if (preferredIndex >= 0 && preferredIndex < combat.Enemies.Count && combat.Enemies[preferredIndex].IsAlive)
        {
            return preferredIndex;
        }

        for (int i = 0; i < combat.Enemies.Count; i++)
        {
            if (combat.Enemies[i].IsAlive)
            {
                return i;
            }
        }

        return 0;
    }

    private static string? ResolveItemEffectTypeByName(BalanceDatabase db, string itemName)
    {
        if (string.IsNullOrWhiteSpace(itemName))
        {
            return null;
        }

        foreach (ConsumableDefinition con in db.Consumables.Values)
        {
            if (string.Equals(con.Name, itemName, StringComparison.OrdinalIgnoreCase))
            {
                return con.Effect;
            }
        }

        foreach (FishSpeciesDefinition fish in db.FishSpecies.Values)
        {
            if (string.Equals(fish.Name, itemName, StringComparison.OrdinalIgnoreCase))
            {
                return fish.CombatEffect.Type;
            }
        }

        return null;
    }

    private static T InstantiateOrFallback<T>(string resPath, string fallbackName) where T : Node, new()
    {
        if (ResourceLoader.Exists(resPath))
        {
            PackedScene? packed = ResourceLoader.Load<PackedScene>(resPath);
            if (packed is not null && packed.Instantiate() is T instance)
            {
                return instance;
            }
        }

        return new T { Name = fallbackName };
    }
}
