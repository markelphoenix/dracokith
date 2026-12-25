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
    private bool _smokeTestRunning;

    public ZoneBase3D? ActiveZone => _activeZone;

    public IsometricCombatArenaController? ActiveCombatArena => _activeCombatArena;

    public TitleScreenController TitleScreen => _titleScreen;

    public PlaytestDebugOverlayController DebugOverlay => _debugOverlay;

    public OverlayBase? ActiveOverlay => _activeOverlay;

    public IReadOnlyDictionary<string, OverlayBase> Overlays => _overlays;

    public bool IsInCombat => _activeCombatArena is not null && GodotObject.IsInstanceValid(_activeCombatArena) && _activeCombatArena.IsEncounterActive;

    public bool IsTitleScreenOpen => _titleScreen is not null && GodotObject.IsInstanceValid(_titleScreen) && _titleScreen.Visible;

    public override void _Ready()
    {
        EnsureCoreContainers();
        BuildToastBanner();
        InstantiatePersistentUi();
        ConnectSessionSignals();

        if (HasSmokeTestFlag())
        {
            _smokeTestRunning = true;
            CallDeferred(MethodName.BeginHeadlessSmokeTest);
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
        if (_smokeTestRunning)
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
        CloseActiveOverlaySilently();
        CleanUpCombatArenaNode();
        CleanUpActiveZoneNode();
        _titleScreen.OpenTitleScreen();
    }

    public void TransitionToZone(string zoneId, string spawnPoint = "")
    {
        ClearBossRushState();
        LoadZoneInternal(zoneId, spawnPoint);
    }

    private void LoadZoneInternal(string zoneId, string spawnPoint = "")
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

        _titleScreen.CloseTitleScreen();

        if (_activeOverlay is not null && !ReferenceEquals(_activeOverlay, target))
        {
            CloseActiveOverlaySilently();
        }

        if (_activeZone is not null && GodotObject.IsInstanceValid(_activeZone))
        {
            _activeZone.SetInputActive(false);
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
        CleanUpCombatArenaNode();

        if (GameSession.Instance is not null)
        {
            GameSession.Instance.ActiveCombat = null;
        }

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
            OffsetTop = 14f,
            OffsetBottom = 58f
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
        _sessionSignalsConnected = false;
    }

    private void DisconnectUiSignals()
    {
        if (_titleScreen is not null && GodotObject.IsInstanceValid(_titleScreen))
        {
            _titleScreen.StartNewGameRequested -= OnTitleStartNewGame;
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
        _titleScreen.CloseTitleScreen();
        CloseActiveOverlaySilently();

        // Ensure a backing 3D world zone exists so returning from sandbox/F1 combat lands safely in-world.
        if (_activeZone is null || !GodotObject.IsInstanceValid(_activeZone))
        {
            string fallbackZoneId = GameSession.Instance?.State.ActiveZoneId ?? "zone_pastoral_valley";
            if (string.Equals(encounterPackId, "pack_haven_golem", StringComparison.Ordinal))
            {
                fallbackZoneId = "zone_frontier_haven";
            }

            LoadZoneInternal(fallbackZoneId, "default");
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
        if (_activeCombatArena is null)
        {
            return;
        }

        IsometricCombatArenaController arena = _activeCombatArena;
        _activeCombatArena = null;

        if (GodotObject.IsInstanceValid(arena))
        {
            arena.CleanUpEncounter();
            arena.GetParent()?.RemoveChild(arena);
            arena.QueueFree();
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
        GameSession.Instance.StartNewGame((DifficultyPreset)difficultyPreset, isNgPlus);
        TransitionToZone("zone_pastoral_valley", "default");
    }

    private void OnTitleLoadSnapshot(string slotName)
    {
        GameSession.Instance.LoadSnapshotFromDisk(slotName);
    }

    private void OnTitleQuickPracticeArena(int difficultyPreset, bool isNgPlus)
    {
        GameSession.Instance.StartNewGame((DifficultyPreset)difficultyPreset, isNgPlus);
        GameSession.Instance.DebugWarpToPoint("plot_arena");
        StartBattleEncounter("pack_haven_golem", isAmbushEx: false, practiceGolemMode: "neutral");
    }

    private void OnTitleQuickBossRush(int difficultyPreset, bool isNgPlus)
    {
        GameSession.Instance.StartNewGame((DifficultyPreset)difficultyPreset, isNgPlus);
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
            _activeZone.RefreshWorldState();
            _activeZone.SetInputActive(!_debugOverlay.IsOpen && _activeOverlay is null && !IsTitleScreenOpen);
        }
    }

    private void OnOverlayRequested(string overlayId, string contextId)
    {
        OpenOverlayById(overlayId, contextId);
    }

    private void OnActiveOverlayClosed()
    {
        _activeOverlay = null;
        if (_suppressWorldResumeOnOverlayClose)
        {
            return;
        }

        if (_activeZone is not null && GodotObject.IsInstanceValid(_activeZone))
        {
            _activeZone.RefreshWorldState();
            if (!IsInCombat && !IsTitleScreenOpen && !_debugOverlay.IsOpen)
            {
                _activeZone.SetInputActive(true);
            }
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

    private void OnDebugOverlayToggled(bool isOpen)
    {
        if (_activeZone is not null && GodotObject.IsInstanceValid(_activeZone))
        {
            if (isOpen)
            {
                _activeZone.SetInputActive(false);
            }
            else if (!IsInCombat && _activeOverlay is null && !IsTitleScreenOpen)
            {
                _activeZone.RefreshWorldState();
                _activeZone.SetInputActive(true);
            }
        }
    }

    private void OnDebugStateMutated()
    {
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
    // Headless --smoke-test Entry Point
    // =========================================================================

    private static bool HasSmokeTestFlag()
    {
        string[] userArgs = OS.GetCmdlineUserArgs();
        for (int i = 0; i < userArgs.Length; i++)
        {
            if (string.Equals(userArgs[i], "--smoke-test", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        string[] allArgs = OS.GetCmdlineArgs();
        for (int i = 0; i < allArgs.Length; i++)
        {
            if (string.Equals(allArgs[i], "--smoke-test", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private void BeginHeadlessSmokeTest()
    {
        var runner = new HeadlessSmokeTest
        {
            Name = "HeadlessSmokeTest"
        };
        AddChild(runner);
        runner.StartSmokeTest(this);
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
