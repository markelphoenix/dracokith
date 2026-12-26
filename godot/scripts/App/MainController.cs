using Dracokith.Combat;
using Dracokith.Core.MetaLoops;
using Dracokith.Core.Models;
using Dracokith.Debug;
using Dracokith.Systems;
using Dracokith.World;
using Godot;

namespace Dracokith.App;

/// <summary>
/// Top-level Godot 4.8 application orchestrator for <c>dracokith</c> — Sunspire Reach Vertical Slice.
/// Connects the Title Screen, all 3 2.5D isometric world zones (<see cref="ZoneBase3D"/>), the
/// diagonal 3+3 <see cref="IsometricCombatArenaController"/> (including sequential Arena Boss Rush
/// gauntlets), all 6 cozy/system <see cref="OverlayBase"/> UIs, the global Toast Banner, the
/// <c>F1</c> <see cref="PlaytestDebugOverlayController"/>, and the <c>--smoke-test</c> headless runner.
/// </summary>
public partial class MainController : Node
{
    private const string TitleScreenScenePath = "res://scenes/ui/TitleScreen.tscn";
    private const string PlaytestDebugOverlayScenePath = "res://scenes/ui/PlaytestDebugOverlay.tscn";
    private const string CombatArenaScenePath = "res://scenes/combat/IsometricCombatArena.tscn";

    private static readonly Dictionary<string, string> ZoneScenePaths = new(StringComparer.Ordinal)
    {
        ["zone_pastoral_valley"] = "res://scenes/world/PastoralValley.tscn",
        ["zone_ancient_ruins"] = "res://scenes/world/AncientMiniRuins.tscn",
        ["zone_frontier_haven"] = "res://scenes/world/StarterHaven.tscn"
    };

    private static readonly Dictionary<string, string> OverlayScenePaths = new(StringComparer.Ordinal)
    {
        ["campfire"] = "res://scenes/ui/CampfireOverlay.tscn",
        ["fishing"] = "res://scenes/ui/FishingOverlay.tscn",
        ["haven"] = "res://scenes/ui/HavenOverlay.tscn",
        ["codex_mentor"] = "res://scenes/ui/CodexMentorOverlay.tscn",
        ["dialogue"] = "res://scenes/ui/DialogueBondOverlay.tscn",
        ["world_map"] = "res://scenes/ui/WorldMapOverlay.tscn"
    };

    private const float ToastHoldSeconds = 3.2f;
    private const float ToastFadeSeconds = 0.45f;

    private readonly Dictionary<string, OverlayBase> _overlays = new(StringComparer.Ordinal);
    private readonly Queue<string> _bossRushQueue = new();
    private readonly List<string> _pendingStoryBeatQueue = [];

    private Node3D _worldContainer = null!;
    private Node3D _combatContainer = null!;
    private CanvasLayer _titleLayer = null!;
    private CanvasLayer _overlayLayer = null!;
    private CanvasLayer _toastLayer = null!;
    private CanvasLayer _debugLayer = null!;

    private TitleScreenController _titleScreen = null!;
    private PlaytestDebugOverlayController _debugOverlay = null!;
    private ZoneBase3D? _activeZone;
    private IsometricCombatArenaController? _activeCombatArena;
    private OverlayBase? _activeOverlay;

    private PanelContainer _toastPanel = null!;
    private Label _toastLabel = null!;
    private float _toastTimeRemaining;

    private bool _sessionSignalsConnected;
    private bool _suppressWorldResumeOnOverlayClose;
    private string? _activeArenaChallengeId;
    private int _bossRushStageIndex;
    private int _bossRushTotalStages;
    private bool _bossRushAmbushEx;
    private string _activeStoryBeatId = string.Empty;
    private string _activeEncounterPackId = string.Empty;
    private HeadlessCliOptions _cliOptions = new(HeadlessCliMode.None);

    public ZoneBase3D? ActiveZone => _activeZone;

    public IsometricCombatArenaController? ActiveCombatArena => _activeCombatArena;

    public TitleScreenController TitleScreen => _titleScreen;

    public PlaytestDebugOverlayController DebugOverlay => _debugOverlay;

    public OverlayBase? ActiveOverlay => _activeOverlay;

    public IReadOnlyDictionary<string, OverlayBase> Overlays => _overlays;

    public bool IsInCombat => _activeCombatArena is not null && GodotObject.IsInstanceValid(_activeCombatArena) && _activeCombatArena.IsEncounterActive;

    public bool IsTitleScreenOpen => _titleScreen is not null && GodotObject.IsInstanceValid(_titleScreen) && _titleScreen.Visible;

    public bool IsHeadlessCliRunning => _cliOptions.Mode is HeadlessCliMode.SmokeTest or HeadlessCliMode.E2eProbe;

    public override void _Ready()
    {
        _cliOptions = HeadlessCliOptions.ParseFromProcess();
        if (_cliOptions.Mode == HeadlessCliMode.Error)
        {
            GD.PrintErr($"[HEADLESS CLI ERROR] {_cliOptions.ErrorMessage}");
            CallDeferred(MethodName.QuitWithHeadlessError, _cliOptions.ExitCode);
            return;
        }

        EnsureCoreContainers();
        BuildToastBanner();
        InstantiatePersistentUi();
        ConnectSessionSignals();

        if (_cliOptions.Mode == HeadlessCliMode.SmokeTest)
        {
            CallDeferred(MethodName.BeginHeadlessSmokeTest);
            return;
        }

        if (_cliOptions.Mode == HeadlessCliMode.E2eProbe)
        {
            CallDeferred(MethodName.BeginHeadlessE2eProbe);
            return;
        }

        _titleScreen.OpenTitleScreen();
    }

    public override void _ExitTree()
    {
        DisconnectSessionSignals();
        DisconnectUiSignals();
        CleanUpCombatArenaNode();
        CleanUpActiveZoneNode();
    }

    public override void _Input(InputEvent @event)
    {
        if (_cliOptions.Mode == HeadlessCliMode.Error)
        {
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.TogglePlaytestDebug))
        {
            if (_debugOverlay is not null && GodotObject.IsInstanceValid(_debugOverlay))
            {
                _debugOverlay.ToggleDrawer();
                GetViewport()?.SetInputAsHandled();
            }
        }
    }

    public override void _Process(double delta)
    {
        if (_toastTimeRemaining <= 0.0f || !GodotObject.IsInstanceValid(_toastPanel))
        {
            return;
        }

        _toastTimeRemaining -= (float)delta;
        if (_toastTimeRemaining <= 0.0f)
        {
            _toastTimeRemaining = 0.0f;
            _toastPanel.Visible = false;
            _toastPanel.Modulate = Colors.White;
            return;
        }

        if (_toastTimeRemaining < ToastFadeSeconds)
        {
            float alpha = Math.Clamp(_toastTimeRemaining / ToastFadeSeconds, 0.0f, 1.0f);
            _toastPanel.Modulate = new Color(1f, 1f, 1f, alpha);
        }
        else
        {
            _toastPanel.Modulate = Colors.White;
        }
    }

    // =========================================================================
    // Public Orchestration Surface (Used by Signals & HeadlessSmokeTest)
    // =========================================================================

    public void ReturnToTitleScreen()
    {
        ClearBossRushState();
        ClearPendingStoryBeats();
        _activeEncounterPackId = string.Empty;
        CloseActiveOverlaySilently();
        CleanUpCombatArenaNode();
        CleanUpActiveZoneNode();
        _titleScreen.OpenTitleScreen();
    }

    public void ClearPendingStoryBeats()
    {
        _pendingStoryBeatQueue.Clear();
        _activeStoryBeatId = string.Empty;
    }

    public void TransitionToZone(string zoneId, string spawnPoint = "")
    {
        ClearBossRushState();
        _activeEncounterPackId = string.Empty;
        LoadZoneInternal(zoneId, spawnPoint, evaluateZoneEnterBeats: true);
    }

    private void LoadZoneInternal(string zoneId, string spawnPoint = "", bool evaluateZoneEnterBeats = true)
    {
        if (string.IsNullOrWhiteSpace(zoneId))
        {
            GD.PushError("[MainController] TransitionToZone called with empty zoneId.");
            return;
        }

        if (!ZoneScenePaths.TryGetValue(zoneId, out string? scenePath))
        {
            GD.PushError($"[MainController] Unknown zone ID '{zoneId}'.");
            ShowToastBanner($"Unknown zone '{zoneId}'.");
            return;
        }

        _titleScreen.CloseTitleScreen();
        CloseActiveOverlaySilently();
        CleanUpCombatArenaNode();

        string resolvedSpawn = string.IsNullOrWhiteSpace(spawnPoint) ? "default" : spawnPoint;

        // Reuse the currently loaded zone if warping within the same zone
        if (_activeZone is not null &&
            GodotObject.IsInstanceValid(_activeZone) &&
            string.Equals(_activeZone.ZoneId, zoneId, StringComparison.Ordinal))
        {
            RestoreZonePresentation(_activeZone);
            _activeZone.SpawnAt(resolvedSpawn);
            _activeZone.RefreshWorldState();
            _activeZone.SetInputActive(!_debugOverlay.IsOpen);
            if (evaluateZoneEnterBeats)
            {
                CallDeferred(MethodName.EvaluateZoneEnterStoryBeats, zoneId);
            }

            return;
        }

        CleanUpActiveZoneNode();

        PackedScene? packed = ResourceLoader.Load<PackedScene>(scenePath);
        if (packed is null)
        {
            GD.PushError($"[MainController] Failed to load zone scene '{scenePath}'.");
            return;
        }

        Node instance = packed.Instantiate();
        if (instance is not ZoneBase3D zone)
        {
            instance.QueueFree();
            GD.PushError($"[MainController] Scene '{scenePath}' root is not ZoneBase3D.");
            return;
        }

        zone.SpawnAt(resolvedSpawn);
        _worldContainer.AddChild(zone);
        _activeZone = zone;

        RestoreZonePresentation(zone);
        zone.RefreshWorldState();
        zone.SetInputActive(!_debugOverlay.IsOpen);
        if (evaluateZoneEnterBeats)
        {
            CallDeferred(MethodName.EvaluateZoneEnterStoryBeats, zoneId);
        }
    }

    private void EvaluateZoneEnterStoryBeats(string zoneId)
    {
        if (IsInCombat || IsTitleScreenOpen)
        {
            return;
        }

        if (_activeZone is null ||
            !GodotObject.IsInstanceValid(_activeZone) ||
            !string.Equals(_activeZone.ZoneId, zoneId, StringComparison.Ordinal))
        {
            return;
        }

        if (GameSession.Instance is not { IsInitialized: true } session)
        {
            return;
        }

        session.EvaluateAndTriggerStoryBeats(StoryBeatTriggerType.OnZoneEnter, zoneId);

        if (_pendingStoryBeatQueue.Count > 0 &&
            !IsInCombat &&
            !IsTitleScreenOpen &&
            _activeOverlay is null &&
            (_debugOverlay is null || !_debugOverlay.IsOpen))
        {
            int countBefore = _pendingStoryBeatQueue.Count;
            bool triggeredBeat = TryDequeueAndTriggerPendingStoryBeat();
            if (triggeredBeat || _pendingStoryBeatQueue.Count != countBefore)
            {
                _activeZone.RefreshWorldState();
            }
        }
    }

    public void StartBattleEncounter(
        string encounterPackId,
        bool isAmbushEx = false,
        string practiceGolemMode = "")
    {
        if (string.IsNullOrWhiteSpace(encounterPackId))
        {
            GD.PushError("[MainController] StartBattleEncounter called with empty encounterPackId.");
            return;
        }

        GameSession session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            GD.PushError("[MainController] Cannot start battle: GameSession is not initialized.");
            return;
        }

        // Intercept Arena Gauntlet challenges (e.g. "arena_boss_rush") and orchestrate sequential fights.
        if (session.Db.ArenaChallenges.ContainsKey(encounterPackId))
        {
            StartBossRushChallenge(encounterPackId, isAmbushEx);
            return;
        }

        ClearBossRushState();
        LaunchSingleCombatStage(encounterPackId, isAmbushEx, practiceGolemMode);
    }

    public void StartBossRushChallenge(string challengeId = "arena_boss_rush", bool isAmbushEx = false)
    {
        GameSession session = GameSession.Instance;
        if (session is null || !session.IsInitialized ||
            !session.Db.ArenaChallenges.TryGetValue(challengeId, out ArenaChallengeDefinition? challenge) ||
            challenge.EncounterPackIds.Count == 0)
        {
            GD.PushError($"[MainController] Unknown or empty Arena challenge '{challengeId}'.");
            return;
        }

        _bossRushQueue.Clear();
        for (int i = 0; i < challenge.EncounterPackIds.Count; i++)
        {
            _bossRushQueue.Enqueue(challenge.EncounterPackIds[i]);
        }

        _activeArenaChallengeId = challenge.Id;
        _bossRushStageIndex = 0;
        _bossRushTotalStages = challenge.EncounterPackIds.Count;
        _bossRushAmbushEx = isAmbushEx;

        LaunchNextBossRushStage();
    }

    public void OpenOverlayById(string overlayId, string contextId = "")
    {
        if (string.IsNullOrWhiteSpace(overlayId))
        {
            return;
        }

        string normalizedKey = overlayId.Trim().ToLowerInvariant();
        string resolvedContext = contextId ?? string.Empty;

        // "barter" routes into FishingOverlay tab 2 (Kipp's Amphibious Barter & Stamp Card)
        if (string.Equals(normalizedKey, "barter", StringComparison.Ordinal))
        {
            normalizedKey = "fishing";
            if (!resolvedContext.Contains("barter", StringComparison.OrdinalIgnoreCase) &&
                !resolvedContext.Contains("kipp", StringComparison.OrdinalIgnoreCase))
            {
                resolvedContext = "barter";
            }
        }

        if (!_overlays.TryGetValue(normalizedKey, out OverlayBase? target) || !GodotObject.IsInstanceValid(target))
        {
            GD.PushError($"[MainController] Unknown overlay ID '{overlayId}'.");
            return;
        }

        RequeueActiveStoryBeatIfInterrupted(resolvedContext);

        _titleScreen.CloseTitleScreen();

        if (_activeOverlay is not null && !ReferenceEquals(_activeOverlay, target))
        {
            CloseActiveOverlaySilently();
        }

        if (_activeZone is not null && GodotObject.IsInstanceValid(_activeZone))
        {
            _activeZone.SetInputActive(false);
        }

        if (_activeCombatArena is not null &&
            GodotObject.IsInstanceValid(_activeCombatArena) &&
            _activeCombatArena.IsEncounterActive)
        {
            _activeCombatArena.Hud?.SetExternalModalOpen(true);
        }

        _activeOverlay = target;
        target.OpenOverlay(resolvedContext);
    }

    public void CloseActiveOverlay()
    {
        if (_activeOverlay is not null && GodotObject.IsInstanceValid(_activeOverlay))
        {
            _activeOverlay.CloseOverlay();
        }
    }

    public void ExitCombatCleanly()
    {
        ClearBossRushState();
        _activeEncounterPackId = string.Empty;
        CleanUpCombatArenaNode();

        if (_activeZone is not null && GodotObject.IsInstanceValid(_activeZone))
        {
            RestoreZonePresentation(_activeZone);
            _activeZone.RefreshWorldState();
            _activeZone.SetInputActive(!_debugOverlay.IsOpen && _activeOverlay is null && !IsTitleScreenOpen);
        }
    }

    public void ShowToastBanner(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || !GodotObject.IsInstanceValid(_toastPanel))
        {
            return;
        }

        _toastLabel.Text = text;
        _toastPanel.Modulate = Colors.White;
        _toastPanel.Visible = true;
        _toastTimeRemaining = ToastHoldSeconds;
    }

    // =========================================================================
    // Internal Scene Setup & Signal Wiring
    // =========================================================================

    private void EnsureCoreContainers()
    {
        _worldContainer = GetNodeOrNull<Node3D>("WorldContainer") ?? AddContainer(new Node3D { Name = "WorldContainer" });
        _combatContainer = GetNodeOrNull<Node3D>("CombatContainer") ?? AddContainer(new Node3D { Name = "CombatContainer" });
        _titleLayer = GetNodeOrNull<CanvasLayer>("TitleLayer") ?? AddContainer(new CanvasLayer { Name = "TitleLayer", Layer = 10 });
        _overlayLayer = GetNodeOrNull<CanvasLayer>("OverlayLayer") ?? AddContainer(new CanvasLayer { Name = "OverlayLayer", Layer = 20 });
        _toastLayer = GetNodeOrNull<CanvasLayer>("ToastLayer") ?? AddContainer(new CanvasLayer { Name = "ToastLayer", Layer = 40 });
        _debugLayer = GetNodeOrNull<CanvasLayer>("DebugLayer") ?? AddContainer(new CanvasLayer { Name = "DebugLayer", Layer = 100 });
    }

    private T AddContainer<T>(T node) where T : Node
    {
        AddChild(node);
        return node;
    }

    private void BuildToastBanner()
    {
        var toastHost = new Control
        {
            Name = "ToastHost",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        toastHost.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        toastHost.Theme = UiThemeFactory.GetSharedTheme();
        _toastLayer.AddChild(toastHost);

        _toastPanel = new PanelContainer
        {
            Name = "ToastBanner",
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0.18f,
            AnchorRight = 0.82f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            OffsetTop = 58f,
            OffsetBottom = 100f
        };
        _toastPanel.AddThemeStyleboxOverride("panel", CreateToastStyle());
        toastHost.AddChild(_toastPanel);

        _toastLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _toastLabel.AddThemeFontSizeOverride("font_size", 15);
        _toastLabel.AddThemeColorOverride("font_color", UiThemeFactory.ParchmentLight);
        _toastPanel.AddChild(_toastLabel);
    }

    private void InstantiatePersistentUi()
    {
        // Title Screen
        PackedScene? titlePacked = ResourceLoader.Load<PackedScene>(TitleScreenScenePath);
        if (titlePacked is not null && titlePacked.Instantiate() is TitleScreenController titleCtrl)
        {
            _titleScreen = titleCtrl;
        }
        else
        {
            _titleScreen = new TitleScreenController { Name = "TitleScreen" };
        }

        _titleScreen.Visible = false;
        _titleScreen.StartNewGameRequested += OnTitleStartNewGame;
        _titleScreen.StartSandboxRequested += OnTitleStartSandbox;
        _titleScreen.LoadSnapshotRequested += OnTitleLoadSnapshot;
        _titleScreen.QuickPracticeArenaRequested += OnTitleQuickPracticeArena;
        _titleScreen.QuickBossRushRequested += OnTitleQuickBossRush;
        _titleScreen.OpenDebugOverlayRequested += OnTitleOpenDebugOverlay;
        _titleLayer.AddChild(_titleScreen);

        // All 6 Cozy / System Overlays
        foreach (KeyValuePair<string, string> kvp in OverlayScenePaths)
        {
            PackedScene? packed = ResourceLoader.Load<PackedScene>(kvp.Value);
            if (packed is null)
            {
                GD.PushError($"[MainController] Failed to load overlay scene '{kvp.Value}'.");
                continue;
            }

            Node inst = packed.Instantiate();
            if (inst is not OverlayBase overlay)
            {
                inst.QueueFree();
                GD.PushError($"[MainController] Scene '{kvp.Value}' root is not OverlayBase.");
                continue;
            }

            overlay.Visible = false;
            overlay.OverlayClosed += OnActiveOverlayClosed;
            _overlayLayer.AddChild(overlay);
            _overlays[kvp.Key] = overlay;
        }

        // F1 Rapid-Playtest Debug Overlay (topmost CanvasLayer 100)
        PackedScene? debugPacked = ResourceLoader.Load<PackedScene>(PlaytestDebugOverlayScenePath);
        if (debugPacked is not null && debugPacked.Instantiate() is PlaytestDebugOverlayController debugCtrl)
        {
            _debugOverlay = debugCtrl;
        }
        else
        {
            _debugOverlay = new PlaytestDebugOverlayController { Name = "PlaytestDebugOverlay" };
        }

        _debugOverlay.Visible = false;
        _debugOverlay.DebugOverlayToggled += OnDebugOverlayToggled;
        _debugOverlay.DebugStateMutated += OnDebugStateMutated;
        _debugOverlay.DebugBossRushRequested += OnDebugBossRushRequested;
        _debugLayer.AddChild(_debugOverlay);
    }

    private void ConnectSessionSignals()
    {
        if (_sessionSignalsConnected || GameSession.Instance is null)
        {
            return;
        }

        GameSession session = GameSession.Instance;
        session.ZoneTransitionRequested += OnZoneTransitionRequested;
        session.BattleRequested += OnBattleRequested;
        session.BattleEnded += OnBattleEnded;
        session.OverlayRequested += OnOverlayRequested;
        session.ToastMessage += OnToastMessage;
        session.StoryBeatRequested += OnStoryBeatRequested;
        session.SessionReset += OnSessionReset;
        session.IsStoryBeatInFlightCheck = IsStoryBeatActiveOrQueued;
        _sessionSignalsConnected = true;
    }

    private void DisconnectSessionSignals()
    {
        if (!_sessionSignalsConnected || GameSession.Instance is null || !GodotObject.IsInstanceValid(GameSession.Instance))
        {
            return;
        }

        GameSession session = GameSession.Instance;
        session.ZoneTransitionRequested -= OnZoneTransitionRequested;
        session.BattleRequested -= OnBattleRequested;
        session.BattleEnded -= OnBattleEnded;
        session.OverlayRequested -= OnOverlayRequested;
        session.ToastMessage -= OnToastMessage;
        session.StoryBeatRequested -= OnStoryBeatRequested;
        session.SessionReset -= OnSessionReset;
        if (session.IsStoryBeatInFlightCheck == IsStoryBeatActiveOrQueued)
        {
            session.IsStoryBeatInFlightCheck = null;
        }

        _sessionSignalsConnected = false;
    }

    private void DisconnectUiSignals()
    {
        if (_titleScreen is not null && GodotObject.IsInstanceValid(_titleScreen))
        {
            _titleScreen.StartNewGameRequested -= OnTitleStartNewGame;
            _titleScreen.StartSandboxRequested -= OnTitleStartSandbox;
            _titleScreen.LoadSnapshotRequested -= OnTitleLoadSnapshot;
            _titleScreen.QuickPracticeArenaRequested -= OnTitleQuickPracticeArena;
            _titleScreen.QuickBossRushRequested -= OnTitleQuickBossRush;
            _titleScreen.OpenDebugOverlayRequested -= OnTitleOpenDebugOverlay;
        }

        if (_debugOverlay is not null && GodotObject.IsInstanceValid(_debugOverlay))
        {
            _debugOverlay.DebugOverlayToggled -= OnDebugOverlayToggled;
            _debugOverlay.DebugStateMutated -= OnDebugStateMutated;
            _debugOverlay.DebugBossRushRequested -= OnDebugBossRushRequested;
        }

        foreach (OverlayBase overlay in _overlays.Values)
        {
            if (GodotObject.IsInstanceValid(overlay))
            {
                overlay.OverlayClosed -= OnActiveOverlayClosed;
            }
        }
    }

    // =========================================================================
    // Combat Lifecycle & Boss Rush Helpers
    // =========================================================================

    private void LaunchSingleCombatStage(string encounterPackId, bool isAmbushEx, string practiceGolemMode)
    {
        RequeueActiveStoryBeatIfInterrupted();
        _titleScreen.CloseTitleScreen();
        CloseActiveOverlaySilently();
        _activeEncounterPackId = encounterPackId;

        string? newlyLoadedFallbackZoneId = null;

        // Ensure a backing 3D world zone exists so returning from sandbox/F1 combat lands safely in-world.
        if (_activeZone is null || !GodotObject.IsInstanceValid(_activeZone))
        {
            GameSession? session = GameSession.Instance;
            string fallbackZoneId = session?.State.ActiveZoneId ?? "zone_pastoral_valley";
            if (string.Equals(encounterPackId, "pack_haven_golem", StringComparison.Ordinal) &&
                (session is null || !session.IsInitialized || session.IsZoneAccessible("zone_frontier_haven")))
            {
                fallbackZoneId = "zone_frontier_haven";
            }

            LoadZoneInternal(fallbackZoneId, "default", evaluateZoneEnterBeats: false);
            if (_activeZone is not null && GodotObject.IsInstanceValid(_activeZone))
            {
                newlyLoadedFallbackZoneId = _activeZone.ZoneId;
            }
        }

        if (_activeZone is not null && GodotObject.IsInstanceValid(_activeZone))
        {
            SuspendZonePresentation(_activeZone);
        }

        CleanUpCombatArenaNode();

        PackedScene? packed = ResourceLoader.Load<PackedScene>(CombatArenaScenePath);
        if (packed is null)
        {
            GD.PushError($"[MainController] Failed to load combat scene '{CombatArenaScenePath}'.");
            return;
        }

        Node inst = packed.Instantiate();
        if (inst is not IsometricCombatArenaController arena)
        {
            inst.QueueFree();
            GD.PushError($"[MainController] Scene '{CombatArenaScenePath}' root is not IsometricCombatArenaController.");
            return;
        }

        _combatContainer.AddChild(arena);
        _activeCombatArena = arena;
        arena.StartEncounter(encounterPackId, isAmbushEx, practiceGolemMode ?? string.Empty);

        if (!string.IsNullOrEmpty(newlyLoadedFallbackZoneId) &&
            GameSession.Instance is { IsInitialized: true } fallbackSession)
        {
            fallbackSession.EvaluateAndTriggerStoryBeats(StoryBeatTriggerType.OnZoneEnter, newlyLoadedFallbackZoneId);
        }
    }

    private void LaunchNextBossRushStage()
    {
        if (_bossRushQueue.Count == 0)
        {
            return;
        }

        string nextPackId = _bossRushQueue.Dequeue();
        _bossRushStageIndex++;

        string packTitle = GameSession.Instance.Db.EncounterPacks.TryGetValue(nextPackId, out EncounterPackDefinition? pack) &&
                           !string.IsNullOrWhiteSpace(pack.Name)
            ? pack.Name
            : nextPackId;
        ShowToastBanner($"3-Boss Rush Stage {_bossRushStageIndex}/{_bossRushTotalStages}: {packTitle}");
        LaunchSingleCombatStage(nextPackId, _bossRushAmbushEx, string.Empty);
    }

    private void ClearBossRushState()
    {
        _bossRushQueue.Clear();
        _activeArenaChallengeId = null;
        _bossRushStageIndex = 0;
        _bossRushTotalStages = 0;
        _bossRushAmbushEx = false;
    }

    private void CleanUpCombatArenaNode()
    {
        bool clearedActiveCombat = false;
        if (GameSession.Instance is not null &&
            GodotObject.IsInstanceValid(GameSession.Instance) &&
            GameSession.Instance.ActiveCombat is not null)
        {
            GameSession.Instance.ActiveCombat = null;
            clearedActiveCombat = true;
        }

        if (_activeCombatArena is not null)
        {
            IsometricCombatArenaController arena = _activeCombatArena;
            _activeCombatArena = null;

            if (GodotObject.IsInstanceValid(arena))
            {
                arena.CleanUpEncounter();
                arena.GetParent()?.RemoveChild(arena);
                arena.QueueFree();
            }
        }

        if (clearedActiveCombat &&
            IsInsideTree() &&
            _debugOverlay is not null &&
            GodotObject.IsInstanceValid(_debugOverlay) &&
            _debugOverlay.IsInsideTree())
        {
            _debugOverlay.RefreshAll();
        }
    }

    private void CleanUpActiveZoneNode()
    {
        if (_activeZone is null)
        {
            return;
        }

        ZoneBase3D zone = _activeZone;
        _activeZone = null;

        if (GodotObject.IsInstanceValid(zone))
        {
            zone.SetInputActive(false);
            zone.GetParent()?.RemoveChild(zone);
            zone.QueueFree();
        }
    }

    private void CloseActiveOverlaySilently()
    {
        if (_activeOverlay is null || !GodotObject.IsInstanceValid(_activeOverlay))
        {
            _activeOverlay = null;
            return;
        }

        OverlayBase overlay = _activeOverlay;
        _activeOverlay = null;
        _suppressWorldResumeOnOverlayClose = true;
        try
        {
            if (overlay.IsOverlayOpen || overlay.Visible)
            {
                overlay.CloseOverlay();
            }
        }
        finally
        {
            _suppressWorldResumeOnOverlayClose = false;
        }
    }

    private static void SuspendZonePresentation(ZoneBase3D zone)
    {
        zone.SetInputActive(false);
        zone.Visible = false;
        zone.ProcessMode = ProcessModeEnum.Disabled;
        SetChildCanvasLayersVisible(zone, visible: false);
    }

    private static void RestoreZonePresentation(ZoneBase3D zone)
    {
        zone.ProcessMode = ProcessModeEnum.Inherit;
        zone.Visible = true;
        SetChildCanvasLayersVisible(zone, visible: true);
        if (zone.Camera is not null && GodotObject.IsInstanceValid(zone.Camera))
        {
            zone.Camera.Current = true;
        }
    }

    private static void SetChildCanvasLayersVisible(Node root, bool visible)
    {
        int count = root.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            Node child = root.GetChild(i);
            if (child is CanvasLayer layer)
            {
                layer.Visible = visible;
            }
            else if (child.GetChildCount() > 0)
            {
                SetChildCanvasLayersVisible(child, visible);
            }
        }
    }

    // =========================================================================
    // Signal Handlers
    // =========================================================================

    private void OnTitleStartNewGame(int difficultyPreset, bool isNgPlus)
    {
        ClearPendingStoryBeats();
        GameSession.Instance.StartNewGame(
            (DifficultyPreset)difficultyPreset,
            isNgPlus,
            startMode: GameStartMode.StoryCampaign);
        TransitionToZone("zone_pastoral_valley", "default");
    }

    private void OnTitleStartSandbox(int difficultyPreset, bool isNgPlus)
    {
        ClearPendingStoryBeats();
        GameSession.Instance.StartNewGame(
            (DifficultyPreset)difficultyPreset,
            isNgPlus,
            startMode: GameStartMode.VerticalSliceSandbox);
        TransitionToZone("zone_pastoral_valley", "default");
    }

    private void OnTitleLoadSnapshot(string slotName)
    {
        ClearPendingStoryBeats();
        GameSession.Instance.LoadSnapshotFromDisk(slotName);
    }

    private void OnTitleQuickPracticeArena(int difficultyPreset, bool isNgPlus)
    {
        ClearPendingStoryBeats();
        GameSession.Instance.StartNewGame(
            (DifficultyPreset)difficultyPreset,
            isNgPlus,
            startMode: GameStartMode.VerticalSliceSandbox);
        GameSession.Instance.DebugWarpToPoint("plot_arena");
        StartBattleEncounter("pack_haven_golem", isAmbushEx: false, practiceGolemMode: "neutral");
    }

    private void OnTitleQuickBossRush(int difficultyPreset, bool isNgPlus)
    {
        ClearPendingStoryBeats();
        GameSession.Instance.StartNewGame(
            (DifficultyPreset)difficultyPreset,
            isNgPlus,
            startMode: GameStartMode.VerticalSliceSandbox);
        GameSession.Instance.DebugUpgradeAllHavenPlotsToMax();
        GameSession.Instance.DebugWarpToPoint("plot_arena");
        StartBossRushChallenge("arena_boss_rush", isAmbushEx: false);
    }

    private void OnTitleOpenDebugOverlay()
    {
        _debugOverlay.OpenDrawer();
    }

    private void OnZoneTransitionRequested(string zoneId, string spawnPoint)
    {
        TransitionToZone(zoneId, spawnPoint);
    }

    private void OnBattleRequested(string encounterPackId, bool isAmbushEx, string practiceGolemMode)
    {
        StartBattleEncounter(encounterPackId, isAmbushEx, practiceGolemMode);
    }

    private void OnBattleEnded(string outcome)
    {
        bool isVictory = string.Equals(outcome, "victory", StringComparison.OrdinalIgnoreCase);
        bool isDefeat = string.Equals(outcome, "defeat", StringComparison.OrdinalIgnoreCase);
        bool isIronboundCollapse = string.Equals(outcome, "ironbound_collapse", StringComparison.OrdinalIgnoreCase);

        string endedPackId = !string.IsNullOrWhiteSpace(_activeEncounterPackId)
            ? _activeEncounterPackId
            : (GameSession.Instance?.LastBattleEncounterPackId ?? string.Empty);

        if (_activeArenaChallengeId is { Length: > 0 } completedChallengeId)
        {
            if (isVictory && _bossRushQueue.Count > 0)
            {
                CallDeferred(MethodName.LaunchNextBossRushStage);
                return;
            }

            ClearBossRushState();

            if (isVictory && GameSession.Instance is { IsInitialized: true } session)
            {
                ArenaClearResult clearRes = HavenEngine.RecordArenaClear(
                    session.State,
                    session.Db,
                    completedChallengeId,
                    baseGoldReward: 400,
                    basePartyXpBankReward: 300);

                session.NotifyStateChanged();
                if (clearRes.Success)
                {
                    string crestNote = clearRes.IsFirstClear ? " + Crest Reward Unlocked!" : string.Empty;
                    ShowToastBanner($"Sunspire 3-Boss Rush Cleared! +{clearRes.GoldAwarded}z, +{clearRes.PartyXpBankAwarded} Party XP Bank{crestNote}");
                }
                else
                {
                    ShowToastBanner("Sunspire 3-Boss Rush Cleared!");
                }
            }
        }

        CleanUpCombatArenaNode();
        _activeEncounterPackId = string.Empty;

        if (isIronboundCollapse || isDefeat)
        {
            if (GameSession.Instance is { IsInitialized: true } session)
            {
                session.RestAtCamp();
                TransitionToZone("zone_pastoral_valley", "camp_alder_hearth");
                ShowToastBanner(isIronboundCollapse
                    ? "IRONBOUND COLLAPSE — Overburn overwhelmed the party. Restored safely at Alderbrook Hearth."
                    : "Party fell in battle — retreated safely to Alderbrook Sanctuary Hearth.");
                return;
            }
        }

        if (_activeZone is not null && GodotObject.IsInstanceValid(_activeZone))
        {
            RestoreZonePresentation(_activeZone);
        }

        if (isVictory &&
            !string.IsNullOrWhiteSpace(endedPackId) &&
            !IsTitleScreenOpen &&
            GameSession.Instance is { IsInitialized: true } postSession)
        {
            postSession.EvaluateAndTriggerStoryBeats(StoryBeatTriggerType.OnPackDefeated, endedPackId);
        }

        if (!IsInCombat &&
            !IsTitleScreenOpen &&
            _activeOverlay is null &&
            (_debugOverlay is null || !_debugOverlay.IsOpen))
        {
            TryDequeueAndTriggerPendingStoryBeat();
        }

        if (_activeZone is not null && GodotObject.IsInstanceValid(_activeZone))
        {
            _activeZone.RefreshWorldState();
            _activeZone.SetInputActive(
                !IsInCombat &&
                !IsTitleScreenOpen &&
                _activeOverlay is null &&
                (_debugOverlay is null || !_debugOverlay.IsOpen));
        }
    }

    private void OnOverlayRequested(string overlayId, string contextId)
    {
        OpenOverlayById(overlayId, contextId);
    }

    private void OnSessionReset()
    {
        ClearPendingStoryBeats();
    }

    private bool ContainsPendingStoryBeat(string beatId)
    {
        for (int i = 0; i < _pendingStoryBeatQueue.Count; i++)
        {
            if (string.Equals(_pendingStoryBeatQueue[i], beatId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void RemovePendingStoryBeat(string beatId)
    {
        for (int i = _pendingStoryBeatQueue.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_pendingStoryBeatQueue[i], beatId, StringComparison.Ordinal))
            {
                _pendingStoryBeatQueue.RemoveAt(i);
            }
        }
    }

    private void RequeueActiveStoryBeatIfInterrupted(string incomingContext = "")
    {
        if (string.IsNullOrWhiteSpace(_activeStoryBeatId))
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(incomingContext))
        {
            string trimmedContext = incomingContext.Trim();
            if (string.Equals(trimmedContext, $"story_beat:{_activeStoryBeatId}", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmedContext, _activeStoryBeatId, StringComparison.Ordinal))
            {
                return;
            }
        }

        string interruptedBeatId = _activeStoryBeatId;
        _activeStoryBeatId = string.Empty;

        if (GameSession.Instance is { IsInitialized: true } session &&
            IsStoryBeatEligibleToFire(session, interruptedBeatId))
        {
            RemovePendingStoryBeat(interruptedBeatId);
            _pendingStoryBeatQueue.Insert(0, interruptedBeatId);
        }
    }

    private bool IsStoryBeatActiveOrQueued(string beatId)
    {
        if (string.IsNullOrWhiteSpace(beatId))
        {
            return false;
        }

        return string.Equals(_activeStoryBeatId, beatId, StringComparison.Ordinal) ||
               ContainsPendingStoryBeat(beatId);
    }

    private static bool IsStoryBeatEligibleToFire(GameSession session, string beatId)
    {
        if (string.IsNullOrWhiteSpace(beatId) ||
            session.State.Progression.StartMode == GameStartMode.VerticalSliceSandbox ||
            session.State.Progression.IsBeatCompleted(beatId) ||
            !session.Db.StoryBeats.TryGetValue(beatId, out StoryBeatDefinition? beat))
        {
            return false;
        }

        if (beat.TriggerType != StoryBeatTriggerType.Manual &&
            !string.IsNullOrWhiteSpace(beat.ZoneId) &&
            !string.Equals(beat.ZoneId, session.State.ActiveZoneId, StringComparison.Ordinal))
        {
            return false;
        }

        for (int i = 0; i < beat.PrerequisiteBeatIds.Count; i++)
        {
            if (!session.State.Progression.IsBeatCompleted(beat.PrerequisiteBeatIds[i]))
            {
                return false;
            }
        }

        return true;
    }

    private void OnStoryBeatRequested(string beatId)
    {
        if (string.IsNullOrWhiteSpace(beatId) || GameSession.Instance is not { IsInitialized: true } session)
        {
            return;
        }

        if (!IsStoryBeatEligibleToFire(session, beatId) ||
            string.Equals(_activeStoryBeatId, beatId, StringComparison.Ordinal))
        {
            return;
        }

        if (IsInCombat || IsTitleScreenOpen || _activeOverlay is not null || (_debugOverlay is not null && _debugOverlay.IsOpen))
        {
            if (!ContainsPendingStoryBeat(beatId))
            {
                _pendingStoryBeatQueue.Add(beatId);
            }

            return;
        }

        TriggerStoryBeatDialogue(beatId);
    }

    public void TriggerStoryBeatDialogue(string beatId)
    {
        if (string.IsNullOrWhiteSpace(beatId) || GameSession.Instance is not { IsInitialized: true } session)
        {
            return;
        }

        if (!IsStoryBeatEligibleToFire(session, beatId))
        {
            return;
        }

        RequeueActiveStoryBeatIfInterrupted($"story_beat:{beatId}");
        RemovePendingStoryBeat(beatId);

        if (_activeOverlay is not null &&
            (!_overlays.TryGetValue("dialogue", out OverlayBase? dialogueOverlay) ||
             !ReferenceEquals(_activeOverlay, dialogueOverlay)))
        {
            CloseActiveOverlaySilently();
        }

        _activeStoryBeatId = beatId;
        OpenOverlayById("dialogue", $"story_beat:{beatId}");
    }

    private bool TryDequeueAndTriggerPendingStoryBeat()
    {
        if (IsInCombat || IsTitleScreenOpen || _activeOverlay is not null || (_debugOverlay?.IsOpen == true))
        {
            return false;
        }

        if (GameSession.Instance is not { IsInitialized: true } session)
        {
            return false;
        }

        if (session.State.Progression.StartMode == GameStartMode.VerticalSliceSandbox)
        {
            _pendingStoryBeatQueue.Clear();
            return false;
        }

        while (_pendingStoryBeatQueue.Count > 0)
        {
            string nextBeatId = _pendingStoryBeatQueue[0];
            _pendingStoryBeatQueue.RemoveAt(0);
            if (IsStoryBeatEligibleToFire(session, nextBeatId))
            {
                TriggerStoryBeatDialogue(nextBeatId);
                return true;
            }
        }

        return false;
    }

    private void OnActiveOverlayClosed()
    {
        _activeOverlay = null;
        _activeStoryBeatId = string.Empty;
        if (_suppressWorldResumeOnOverlayClose)
        {
            return;
        }

        if (IsInCombat && _activeCombatArena is not null && GodotObject.IsInstanceValid(_activeCombatArena))
        {
            bool loomOpen = _activeCombatArena.AspectLoomModal is not null &&
                            GodotObject.IsInstanceValid(_activeCombatArena.AspectLoomModal) &&
                            _activeCombatArena.AspectLoomModal.IsOpen;
            bool debugOpen = _debugOverlay is not null && GodotObject.IsInstanceValid(_debugOverlay) && _debugOverlay.IsOpen;
            _activeCombatArena.Hud?.SetExternalModalOpen(debugOpen || loomOpen);
            if (!debugOpen)
            {
                if (loomOpen)
                {
                    _activeCombatArena.AspectLoomModal!.EnsureFocusInsideModal();
                }
                else
                {
                    _activeCombatArena.Hud?.GrabDefaultCommandFocus();
                }
            }

            return;
        }

        if (_activeZone is not null && GodotObject.IsInstanceValid(_activeZone))
        {
            if (!IsInCombat && !IsTitleScreenOpen && !_debugOverlay.IsOpen)
            {
                bool triggeredBeat = TryDequeueAndTriggerPendingStoryBeat();
                _activeZone.RefreshWorldState();
                if (!triggeredBeat)
                {
                    _activeZone.SetInputActive(true);
                }

                return;
            }

            _activeZone.RefreshWorldState();
        }
        else if (!IsInCombat && !IsTitleScreenOpen && _titleScreen is not null && GodotObject.IsInstanceValid(_titleScreen))
        {
            // Prevent blank-screen soft-lock when an F1 Direct Overlay Shortcut was opened from the Title Screen.
            _titleScreen.OpenTitleScreen();
        }
    }

    private void OnToastMessage(string text)
    {
        ShowToastBanner(text);
    }

    private bool PruneIneligiblePendingStoryBeats(GameSession session)
    {
        if (session.State.Progression.StartMode == GameStartMode.VerticalSliceSandbox)
        {
            if (_pendingStoryBeatQueue.Count == 0)
            {
                return false;
            }

            _pendingStoryBeatQueue.Clear();
            return true;
        }

        bool removedAny = false;
        for (int i = _pendingStoryBeatQueue.Count - 1; i >= 0; i--)
        {
            if (!IsStoryBeatEligibleToFire(session, _pendingStoryBeatQueue[i]))
            {
                _pendingStoryBeatQueue.RemoveAt(i);
                removedAny = true;
            }
        }

        return removedAny;
    }

    public bool DismissActiveStoryBeatOverlay() =>
        CloseActiveStoryBeatIfStale(forceDismissActiveStoryBeat: true);

    private bool CloseActiveStoryBeatIfStale(bool forceDismissActiveStoryBeat = false)
    {
        if (GameSession.Instance is not { IsInitialized: true } session)
        {
            return false;
        }

        bool prunedQueue = PruneIneligiblePendingStoryBeats(session);
        bool closedActive = false;

        if (_activeOverlay is DialogueBondOverlayController dlg &&
            GodotObject.IsInstanceValid(dlg) &&
            !string.IsNullOrWhiteSpace(_activeStoryBeatId) &&
            string.Equals(dlg.ActiveStoryBeatId, _activeStoryBeatId, StringComparison.Ordinal))
        {
            bool isSandbox = session.State.Progression.StartMode == GameStartMode.VerticalSliceSandbox;
            bool stageSuperseded = session.Db.StoryBeats.TryGetValue(_activeStoryBeatId, out StoryBeatDefinition? activeBeat) &&
                                   session.State.Progression.CurrentStoryStage > activeBeat.StageIndex;
            bool staleLines = !dlg.IsSpotlightBannerVisible && !IsStoryBeatEligibleToFire(session, _activeStoryBeatId);

            if (forceDismissActiveStoryBeat || isSandbox || stageSuperseded || staleLines)
            {
                _activeStoryBeatId = string.Empty;
                CloseActiveOverlaySilently();
                closedActive = true;
            }
        }

        if ((closedActive || prunedQueue) && _activeZone is not null && GodotObject.IsInstanceValid(_activeZone))
        {
            _activeZone.RefreshWorldState();
            if (closedActive && !_debugOverlay.IsOpen && !IsInCombat && !IsTitleScreenOpen && _activeOverlay is null)
            {
                _activeZone.SetInputActive(true);
            }
        }

        return closedActive || prunedQueue;
    }

    private void OnDebugOverlayToggled(bool isOpen)
    {
        if (!isOpen)
        {
            CloseActiveStoryBeatIfStale();
        }

        if (_activeZone is not null && GodotObject.IsInstanceValid(_activeZone))
        {
            if (isOpen)
            {
                _activeZone.SetInputActive(false);
            }
            else if (!IsInCombat && _activeOverlay is null && !IsTitleScreenOpen)
            {
                bool triggeredBeat = TryDequeueAndTriggerPendingStoryBeat();
                _activeZone.RefreshWorldState();
                if (!triggeredBeat)
                {
                    _activeZone.SetInputActive(true);
                }
            }
        }

        if (_activeCombatArena is not null &&
            GodotObject.IsInstanceValid(_activeCombatArena) &&
            _activeCombatArena.IsEncounterActive)
        {
            bool loomOpen = _activeCombatArena.AspectLoomModal is not null &&
                            GodotObject.IsInstanceValid(_activeCombatArena.AspectLoomModal) &&
                            _activeCombatArena.AspectLoomModal.IsOpen;
            bool overlayOpen = _activeOverlay is not null && GodotObject.IsInstanceValid(_activeOverlay);
            _activeCombatArena.Hud?.SetExternalModalOpen(isOpen || loomOpen || overlayOpen);
            if (!isOpen)
            {
                _activeCombatArena.ApplyDebugRefresh();
                if (overlayOpen)
                {
                    _activeCombatArena.Hud?.SetExternalModalOpen(true);
                }
                else if (loomOpen)
                {
                    _activeCombatArena.AspectLoomModal!.EnsureFocusInsideModal();
                }
                else
                {
                    _activeCombatArena.Hud?.GrabDefaultCommandFocus();
                }
            }
        }
    }

    private void OnDebugStateMutated()
    {
        CloseActiveStoryBeatIfStale();

        if (_activeCombatArena is not null && GodotObject.IsInstanceValid(_activeCombatArena) && _activeCombatArena.IsEncounterActive)
        {
            _activeCombatArena.ApplyDebugRefresh();
        }

        if (_activeZone is not null && GodotObject.IsInstanceValid(_activeZone))
        {
            _activeZone.RefreshWorldState();
        }
    }

    private void OnDebugBossRushRequested(bool isAmbushEx)
    {
        StartBossRushChallenge("arena_boss_rush", isAmbushEx);
    }

    // =========================================================================
    // Headless --smoke-test & --e2e-probe Entry Points
    // =========================================================================

    private void QuitWithHeadlessError(int exitCode)
    {
        GetTree().Quit(exitCode);
    }

    private void BeginHeadlessSmokeTest()
    {
        var runner = new HeadlessSmokeTest
        {
            Name = "HeadlessSmokeTest"
        };
        AddChild(runner);
        runner.StartSmokeTest(this, _cliOptions.SmokeSuite);
    }

    private void BeginHeadlessE2eProbe()
    {
        var runner = new HeadlessE2eProbeRunner
        {
            Name = "HeadlessE2eProbeRunner"
        };
        AddChild(runner);
        runner.StartProbe(this, _cliOptions.ProbeScenario, _cliOptions.ProbeOutPath);
    }

    private static StyleBoxFlat CreateToastStyle() => new()
    {
        BgColor = new Color("#151D2D", 0.95f),
        BorderColor = UiThemeFactory.AntiqueGoldBright,
        BorderWidthLeft = 2,
        BorderWidthRight = 2,
        BorderWidthTop = 2,
        BorderWidthBottom = 2,
        CornerRadiusTopLeft = 6,
        CornerRadiusTopRight = 6,
        CornerRadiusBottomLeft = 6,
        CornerRadiusBottomRight = 6,
        ContentMarginLeft = 16,
        ContentMarginRight = 16,
        ContentMarginTop = 8,
        ContentMarginBottom = 8,
        ShadowSize = 6,
        ShadowColor = new Color(0f, 0f, 0f, 0.45f)
    };
}
