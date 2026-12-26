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
/// Implements classic <em>Breath of Fire III &amp; IV</em> diagonal staging (variable 1..6 Hero billboards
/// opposing Enemies/Bosses), analytic 3D Y-billboard raycast picking &amp; 2D reticle projection,
/// conflict-free Keyboard/Mouse + Gamepad input ergonomics, sequential auto-advance &amp; smart auto-execute
/// with dynamic-cost Reserve Vent Safeguard, true cyclic inline Row Swap, cancelable Charge auto-attack,
/// live Aspect Loom Dragon sprite swaps, kinetic lunge/recoil/floating-popup choreography at 1x/2x/4x speed,
/// and F1 Playtest Overlay <see cref="ApplyDebugRefresh"/> integration.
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
    private const float StickRepeatCooldownSeconds = 0.18f;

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
    private readonly List<int> _orderHistoryStack = new(4);

    private Camera3D _camera = null!;
    private DirectionalLight3D _sunLight = null!;
    private OmniLight3D _accentLight = null!;
    private WorldEnvironment _worldEnv = null!;
    private Godot.Environment _envResource = null!;
    private Node3D _stageRoot = null!;
    private MeshInstance3D _backRowPad = null!;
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

    // Input Ergonomics, Inline Swap & Charge Loop state
    private Vector2 _lastMousePos = Vector2.Zero;
    private bool _hasLastMousePos;
    private float _stickNavCooldown;
    private int _inlineSwapHomeBackSlot = -1;
    private int _inlineSwapFrontSlot = -1;
    private bool _joyBackHeld;
    private bool _joyRightStickPressedWhileBackHeld;
    private int _hoveredEnemyIndex = -1;
    private int _hoveredHeroSlot = -1;
    private bool _cancelChargeRequested;
    private float _chargeNextRoundDelay;

    public CombatHudController Hud { get; private set; } = null!;
    public AspectLoomModalController AspectLoomModal { get; private set; } = null!;
    public CombatState? CurrentCombat => GameSession.Instance?.ActiveCombat;
    public IReadOnlyList<CombatBillboardActor3D> HeroActors => _heroActors;
    public IReadOnlyList<CombatBillboardActor3D> EnemyActors => _enemyActors;
    public bool IsEncounterActive { get; private set; }
    public bool IsResolvingRound { get; private set; }
    public bool IsChargeActive { get; private set; }
    private bool IsRoundOrChargeExecuting => IsResolvingRound || (IsChargeActive && _chargeNextRoundDelay > 0.0f);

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

    // =========================================================================
    // Conflict-Free Input Ergonomics Pipeline (_Input & _UnhandledInput)
    // =========================================================================

    public override void _Input(InputEvent @event)
    {
        if (!IsEncounterActive || !Visible)
        {
            return;
        }

        // Track bidirectional Select+R3 chord state even when GameSession opens F1 debug overlay first
        if (_joyBackHeld)
        {
            if (@event is InputEventJoypadButton { ButtonIndex: JoyButton.RightStick, Pressed: true } || IsBlockedByExternalModal())
            {
                _joyRightStickPressedWhileBackHeld = true;
            }

            if (@event is InputEventJoypadButton { ButtonIndex: JoyButton.Back, Pressed: false } && IsBlockedByExternalModal())
            {
                _joyBackHeld = false;
                _joyRightStickPressedWhileBackHeld = false;
                return;
            }
        }

        if (IsBlockedByExternalModal())
        {
            return;
        }

        // 1. Track device mode & genuine pointer movement (>= 3px) with cold-start isolation
        if (@event is InputEventMouseMotion mm)
        {
            if (!_hasLastMousePos)
            {
                _lastMousePos = mm.Position;
                _hasLastMousePos = true;
                if (mm.Relative.LengthSquared() >= 9.0f)
                {
                    Hud.SetPointerHoverActive(true, InputDeviceMode.KeyboardMouse);
                }
                return;
            }

            if ((mm.Position - _lastMousePos).LengthSquared() >= 9.0f || mm.Relative.LengthSquared() >= 9.0f)
            {
                _lastMousePos = mm.Position;
                Hud.SetPointerHoverActive(true, InputDeviceMode.KeyboardMouse);
            }
            return;
        }

        if (@event is InputEventMouseButton mbDevice && mbDevice.Pressed)
        {
            _lastMousePos = mbDevice.Position;
            _hasLastMousePos = true;
            Hud.SetPointerHoverActive(true, InputDeviceMode.KeyboardMouse);
        }
        else if (@event is InputEventKey { Pressed: true } or InputEventAction { Pressed: true })
        {
            Hud.SetPointerHoverActive(false, InputDeviceMode.KeyboardMouse);
        }
        else if (@event is InputEventJoypadButton { Pressed: true })
        {
            Hud.SetPointerHoverActive(false, InputDeviceMode.Gamepad);
        }
        else if (@event is InputEventJoypadMotion jm && MathF.Abs(jm.AxisValue) > 0.35f)
        {
            Hud.SetPointerHoverActive(false, InputDeviceMode.Gamepad);
        }

        Viewport? vp = GetViewport();

        // 2. Always suppress Tab / Shift+Tab focus escape during active combat
        if (@event.IsActionPressed("ui_focus_next") ||
            @event.IsActionPressed("ui_focus_prev") ||
            (@event is InputEventKey { Pressed: true, PhysicalKeycode: Key.Tab }))
        {
            vp?.SetInputAsHandled();
            return;
        }

        // Ignore key echoes on combat actions
        if (@event.IsEcho())
        {
            return;
        }

        // 3. Always-active Combat Speed toggle (V / R2)
        if (@event.IsActionPressed(GameSession.InputActions.ToggleSpeed))
        {
            CycleCombatSpeed();
            vp?.SetInputAsHandled();
            return;
        }

        // 4. Opt-in Combat Log toggle (L / Select) with bidirectional Select+R3 debug chord guard (M1 Advisory #3)
        if (@event is InputEventJoypadButton { ButtonIndex: JoyButton.Back } backJoy)
        {
            if (backJoy.Pressed)
            {
                _joyBackHeld = true;
                _joyRightStickPressedWhileBackHeld = Input.IsJoyButtonPressed(backJoy.Device, JoyButton.RightStick);
            }
            else
            {
                bool shouldToggleLog = _joyBackHeld &&
                                       !_joyRightStickPressedWhileBackHeld &&
                                       !Input.IsJoyButtonPressed(backJoy.Device, JoyButton.RightStick);
                _joyBackHeld = false;
                _joyRightStickPressedWhileBackHeld = false;
                if (shouldToggleLog)
                {
                    Hud.ToggleLogDrawer();
                    vp?.SetInputAsHandled();
                }
            }
            return;
        }

        if (@event.IsActionPressed(CombatInputActions.Log))
        {
            Hud.ToggleLogDrawer();
            vp?.SetInputAsHandled();
            return;
        }

        // 5. Executing State (including Charge 0.16s inter-round delay): ignore everything except Charge cancellation (Esc / B / C / Y)
        if (IsResolvingRound || IsChargeActive || Hud.CurrentUiState == CombatUiState.Executing)
        {
            if (IsChargeActive &&
                (@event.IsActionPressed(GameSession.InputActions.Cancel) ||
                 @event.IsActionPressed("ui_cancel") ||
                 @event.IsActionPressed(CombatInputActions.Charge)))
            {
                _cancelChargeRequested = true;
                ProceduralAudioEngine.Instance?.PlayUiCancel();
                Hud.ShowActionBanner("Charge stopping after this round...", UiThemeFactory.AntiqueGoldBright);
                vp?.SetInputAsHandled();
            }
            return;
        }

        // 6. BattleSummary State: Confirm or Cancel dismisses summary cleanly
        if (Hud.CurrentUiState == CombatUiState.BattleSummary || Hud.IsSummaryVisible)
        {
            if (@event.IsActionPressed(GameSession.InputActions.Interact) ||
                @event.IsActionPressed("ui_accept") ||
                @event.IsActionPressed(GameSession.InputActions.Cancel) ||
                @event.IsActionPressed("ui_cancel"))
            {
                vp?.SetInputAsHandled();
                ConfirmBattleEndAndExit();
            }
            return;
        }

        // 7. Mouse Right-Click Disambiguation Rule (04-combat-ui-and-onboarding-spec.md §3.2)
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } rmb)
        {
            HandleRightClick(rmb.Position);
            vp?.SetInputAsHandled();
            return;
        }

        // 8. Debounce continuous analog stick motion for discrete directional steps
        bool isStickMotion = @event is InputEventJoypadMotion;
        bool upPressed = IsDirectionalActionPressed(@event, GameSession.InputActions.MoveUp, "ui_up");
        bool downPressed = IsDirectionalActionPressed(@event, GameSession.InputActions.MoveDown, "ui_down");
        bool leftPressed = IsDirectionalActionPressed(@event, GameSession.InputActions.MoveLeft, "ui_left");
        bool rightPressed = IsDirectionalActionPressed(@event, GameSession.InputActions.MoveRight, "ui_right");

        if (isStickMotion && (upPressed || downPressed || leftPressed || rightPressed))
        {
            if (_stickNavCooldown > 0.0f)
            {
                vp?.SetInputAsHandled();
                return;
            }

            _stickNavCooldown = StickRepeatCooldownSeconds;
        }

        // 9. State-Scoped Input Handling
        switch (Hud.CurrentUiState)
        {
            case CombatUiState.CommandRoot:
                HandleCommandRootInput(@event, upPressed, downPressed, leftPressed, rightPressed);
                break;

            case CombatUiState.CommandSubDrawer:
                HandleSubDrawerInput(@event, upPressed, downPressed, leftPressed, rightPressed);
                break;

            case CombatUiState.TargetSelect:
                HandleTargetSelectInput(@event, upPressed, downPressed, leftPressed, rightPressed);
                break;

            case CombatUiState.QuickInspect:
                HandleQuickInspectInput(@event, leftPressed, rightPressed);
                break;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!IsEncounterActive || !Visible || IsRoundOrChargeExecuting ||
            Hud.CurrentUiState == CombatUiState.Executing || IsBlockedByExternalModal())
        {
            return;
        }

        if (Hud.CurrentUiState == CombatUiState.BattleSummary || Hud.IsSummaryVisible)
        {
            return;
        }

        // Confirm bridge for E and headless InputEventAction("interact") (zero double-fire with GUI ui_accept)
        if (Hud.CurrentUiState is CombatUiState.CommandRoot or CombatUiState.CommandSubDrawer &&
            @event.IsActionPressed(GameSession.InputActions.Interact) &&
            !@event.IsEcho())
        {
            Viewport? vp = GetViewport();
            if (vp?.GuiGetFocusOwner() is BaseButton focusedBtn &&
                GodotObject.IsInstanceValid(focusedBtn) &&
                !focusedBtn.Disabled &&
                focusedBtn.IsVisibleInTree())
            {
                vp.SetInputAsHandled();
                focusedBtn.EmitSignal(BaseButton.SignalName.Pressed);
                return;
            }

            if (Hud.CurrentUiState == CombatUiState.CommandRoot &&
                (Hud.IsVentSafeguardActive || Hud.IsManualReadyPromptActive))
            {
                vp?.SetInputAsHandled();
                Hud.SetReserveVentSafeguardPrompt(false);
                ExecuteCurrentRound(skipAnimations: false);
                return;
            }
        }

        // 3D Stage Mouse Hover Raycasting (only reached when pointer is NOT over a Stop HUD panel!)
        if (@event is InputEventMouseMotion mm && Hud.IsPointerHoverActive)
        {
            HandleStageMouseHover(mm.Position);
            return;
        }

        // 3D Stage Mouse Left-Click Raycasting
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } lmb)
        {
            HandleStageLeftClick(lmb.Position);
        }
    }

    public override void _Process(double delta)
    {
        if (!IsEncounterActive)
        {
            return;
        }

        float dt = (float)delta;
        if (_stickNavCooldown > 0.0f)
        {
            _stickNavCooldown = Math.Max(0.0f, _stickNavCooldown - dt);
        }

        if (_sceneBuilt && GodotObject.IsInstanceValid(_hudLayer))
        {
            bool shouldShowHud = Visible && IsEncounterActive;
            if (_hudLayer.Visible != shouldShowHud)
            {
                _hudLayer.Visible = shouldShowHud;
            }
        }

        // Keep 2D target reticle / nameplate / QuickInspect popover smoothly glued to 3D billboards
        if (_sceneBuilt && !IsResolvingRound &&
            Hud.CurrentUiState is CombatUiState.TargetSelect or CombatUiState.QuickInspect)
        {
            SyncHudTargetOverlayProjections();
        }

        // Deferred next-round trigger for Charge (Auto-Attack) loop (gives brief cancellation window)
        if (!IsResolvingRound && IsChargeActive && _chargeNextRoundDelay > 0.0f)
        {
            _chargeNextRoundDelay -= dt;
            if (_chargeNextRoundDelay <= 0.0f)
            {
                _chargeNextRoundDelay = 0.0f;
                if (_cancelChargeRequested)
                {
                    IsChargeActive = false;
                    _cancelChargeRequested = false;
                    Hud.SetChargeActive(false);
                    if (GameSession.Instance is { IsInitialized: true } sess && sess.ActiveCombat is CombatState combat)
                    {
                        ReturnToCommandRootAfterRound(combat, sess);
                    }
                    else
                    {
                        Hud.EnterCommandRootState(preserveFocusButton: false);
                    }
                }
                else
                {
                    ExecuteCurrentRound(skipAnimations: false);
                }
            }
            return;
        }

        if (!IsResolvingRound)
        {
            return;
        }

        float speedMult = Math.Max(1.0f, GameSession.Instance?.CombatSpeedMultiplier ?? 1);
        _currentBeatRemaining -= dt * speedMult;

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
    // LOCKED PUBLIC INTEGRATION CONTRACT (for MainController, HeadlessSmokeTest & E2E)
    // =========================================================================

    /// <summary>
    /// Starts a live isometric combat encounter for <paramref name="encounterPackId"/>,
    /// constructing all recruited Hero billboards (1..6) and Enemy/Boss billboards, styling the zone diorama,
    /// activating the combat camera, and initializing the 6-state BoF III/IV Combat HUD.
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
        UpdateBackRowPadVisibility(combat);
        SpawnAllCombatActors(combat, session.Db);

        IsEncounterActive = true;
        IsResolvingRound = false;
        IsChargeActive = false;
        _cancelChargeRequested = false;
        _chargeNextRoundDelay = 0.0f;
        _orderHistoryStack.Clear();
        _inlineSwapHomeBackSlot = -1;
        _inlineSwapFrontSlot = -1;
        _lastMousePos = Vector2.Zero;
        _hasLastMousePos = false;
        _joyBackHeld = false;
        _joyRightStickPressedWhileBackHeld = false;
        _hoveredEnemyIndex = -1;
        _hoveredHeroSlot = -1;
        _pendingRoundResult = null;
        _pendingOutcome = CombatOutcome.Ongoing;
        Visible = true;
        _hudLayer.Visible = true;
        _camera.Current = true;

        Hud.ResetForNewEncounter();
        AspectLoomModal.CloseModal();

        string packName = session.Db.EncounterPacks.TryGetValue(encounterPackId, out EncounterPackDefinition? pack) && !string.IsNullOrWhiteSpace(pack.Name)
            ? pack.Name
            : encounterPackId;
        Hud.AppendEventMessage($"Encounter started: {packName} (Par {combat.ParRounds} rd).", UiThemeFactory.AntiqueGoldBright);
        if (isAmbushEx)
        {
            Hud.AppendEventMessage("Field-Strike Ambush EX! Front-Row heroes act before enemies in Round 1!", UiThemeFactory.RimAmbushGreen);
            Hud.ShowFooterToast("Opening Ambush EX! Party acts first this round!", UiThemeFactory.RimAmbushGreen);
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
    /// Bond merge stepping, Flat Barrier rings, newly spawned foes or recruited heroes), Combat HUD,
    /// and open Aspect Loom modal whenever the F1 Playtest Overlay mutates state.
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

        UpdateBackRowPadVisibility(combat);
        EnsureHeroActorsMatchState(combat, session.Db);
        EnsureEnemyActorsMatchState(combat, session.Db);
        SyncAllActorsFromState(combat, session.Db, immediatePositions: false);
        Hud.SetExternalModalOpen(AspectLoomModal.IsOpen);
        Hud.RefreshAll(combat, session.State, session.Db, IsRoundOrChargeExecuting);
        UpdateActorHighlights();

        if (Hud.CurrentUiState is CombatUiState.TargetSelect or CombatUiState.QuickInspect)
        {
            SyncHudTargetOverlayProjections();
        }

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
        IsChargeActive = false;
        _cancelChargeRequested = false;
        _chargeNextRoundDelay = 0.0f;
        _playbackQueue.Clear();
        _orderHistoryStack.Clear();
        _inlineSwapHomeBackSlot = -1;
        _inlineSwapFrontSlot = -1;
        _lastMousePos = Vector2.Zero;
        _hasLastMousePos = false;
        _joyBackHeld = false;
        _joyRightStickPressedWhileBackHeld = false;
        _hoveredEnemyIndex = -1;
        _hoveredHeroSlot = -1;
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
                Hud.SetExternalModalOpen(false);
                Hud.HideBattleSummary();
                Hud.HideComboBanner();
                Hud.CloseLogDrawer();
            }

            if (GodotObject.IsInstanceValid(_hudLayer))
            {
                _hudLayer.Visible = false;
            }
        }
    }

    // =========================================================================
    // Analytic 3D Billboard Raycast Picking & 2D Viewport Projection (F11)
    // =========================================================================

    public CombatBillboardActor3D? PickEnemyAtScreenPosition(Vector2 screenPos, bool aliveOnly = true)
    {
        int idx = PickEnemyIndexAtScreenPosition(screenPos, aliveOnly);
        return idx >= 0 ? _enemyActors[idx] : null;
    }

    public int PickEnemyIndexAtScreenPosition(Vector2 screenPos, bool aliveOnly = true)
    {
        if (!_sceneBuilt || !GodotObject.IsInstanceValid(_camera) || _enemyActors.Count == 0)
        {
            return -1;
        }

        Vector3 rayOrigin = _camera.ProjectRayOrigin(screenPos);
        Vector3 rayDir = _camera.ProjectRayNormal(screenPos);
        (Vector3 planeNormal, Vector3 rightAxis) = GetCameraBillboardAxes();

        int bestIdx = -1;
        float bestNormDistSq = float.MaxValue;
        float bestDist = float.MaxValue;
        for (int i = 0; i < _enemyActors.Count; i++)
        {
            CombatBillboardActor3D actor = _enemyActors[i];
            if (aliveOnly && !actor.IsAliveVisual)
            {
                continue;
            }

            if (TryIntersectBillboardRay(rayOrigin, rayDir, planeNormal, rightAxis, actor, out float dist, out float normCenterDistSq) &&
                (bestIdx < 0 || IsBetterBillboardHit(normCenterDistSq, dist, bestNormDistSq, bestDist)))
            {
                bestNormDistSq = normCenterDistSq;
                bestDist = dist;
                bestIdx = i;
            }
        }

        return bestIdx;
    }

    public CombatBillboardActor3D? PickHeroAtScreenPosition(Vector2 screenPos, bool aliveOnly = true, bool frontOnly = false)
    {
        if (!_sceneBuilt || !GodotObject.IsInstanceValid(_camera) || _heroActors.Count == 0)
        {
            return null;
        }

        Vector3 rayOrigin = _camera.ProjectRayOrigin(screenPos);
        Vector3 rayDir = _camera.ProjectRayNormal(screenPos);
        (Vector3 planeNormal, Vector3 rightAxis) = GetCameraBillboardAxes();

        CombatBillboardActor3D? best = null;
        float bestNormDistSq = float.MaxValue;
        float bestDist = float.MaxValue;
        for (int i = 0; i < _heroActors.Count; i++)
        {
            CombatBillboardActor3D actor = _heroActors[i];
            if (aliveOnly && (!actor.IsAliveVisual || actor.IsMergedVisual))
            {
                continue;
            }

            if (frontOnly && actor.SlotOrEnemyIndex >= 3)
            {
                continue;
            }

            if (TryIntersectBillboardRay(rayOrigin, rayDir, planeNormal, rightAxis, actor, out float dist, out float normCenterDistSq) &&
                (best is null || IsBetterBillboardHit(normCenterDistSq, dist, bestNormDistSq, bestDist)))
            {
                bestNormDistSq = normCenterDistSq;
                bestDist = dist;
                best = actor;
            }
        }

        return best;
    }

    public bool TryProjectActor(CombatBillboardActor3D? actor, out ActorScreenProjection projection)
    {
        projection = default;
        if (!_sceneBuilt || !GodotObject.IsInstanceValid(_camera) || actor is null || !GodotObject.IsInstanceValid(actor))
        {
            return false;
        }

        Vector3 feetW = actor.WorldFeetPosition;
        Vector3 centerW = actor.WorldCenterPosition;
        Vector3 headW = actor.WorldHeadPosition;
        if (_camera.IsPositionBehind(centerW))
        {
            return false;
        }

        (_, Vector3 rightAxis) = GetCameraBillboardAxes();
        float halfW = actor.WorldWidth * 0.5f;
        float halfH = actor.WorldHeight * 0.5f;

        Vector2 center2D = _camera.UnprojectPosition(centerW);
        Vector2 head2D = _camera.UnprojectPosition(headW);
        Vector2 feet2D = _camera.UnprojectPosition(feetW);
        Vector2 left2D = _camera.UnprojectPosition(centerW - (rightAxis * halfW));
        Vector2 right2D = _camera.UnprojectPosition(centerW + (rightAxis * halfW));
        Vector2 top2D = _camera.UnprojectPosition(centerW + (Vector3.Up * halfH));
        Vector2 bot2D = _camera.UnprojectPosition(centerW - (Vector3.Up * halfH));

        float minX = Math.Min(left2D.X, right2D.X);
        float maxX = Math.Max(left2D.X, right2D.X);
        float minY = Math.Min(top2D.Y, bot2D.Y);
        float maxY = Math.Max(top2D.Y, bot2D.Y);
        float w = Math.Max(24.0f, maxX - minX);
        float h = Math.Max(32.0f, maxY - minY);

        var bounds = new Rect2(minX, minY, w, h);
        projection = new ActorScreenProjection(true, center2D, head2D, feet2D, bounds);
        return true;
    }

    public bool TryProjectEnemyActor(int enemyIndex, out ActorScreenProjection projection) =>
        TryProjectActor(GetEnemyActor(enemyIndex), out projection);

    public bool TryProjectHeroSlot(int slotIndex, out ActorScreenProjection projection) =>
        TryProjectActor(GetHeroActorBySlot(slotIndex), out projection);

    public Vector2 ClampPopoverToSafeStage(
        Vector2 desiredTopLeft,
        Vector2 popoverSize,
        float topInset = 58.0f,
        float bottomInset = 166.0f)
    {
        Vector2 vpSize = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1280.0f, 720.0f);
        if (vpSize.X <= 1.0f || vpSize.Y <= 1.0f)
        {
            vpSize = new Vector2(1280.0f, 720.0f);
        }

        float maxX = Math.Max(12.0f, vpSize.X - popoverSize.X - 12.0f);
        float maxY = Math.Max(topInset, vpSize.Y - bottomInset - popoverSize.Y);
        float x = Math.Clamp(desiredTopLeft.X, 12.0f, maxX);
        float y = Math.Clamp(desiredTopLeft.Y, topInset, maxY);
        return new Vector2(x, y);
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

        Hud.SetExternalModalOpen(true);
        AspectLoomModal.OpenModal();
    }

    public void CloseAspectLoomModal()
    {
        Hud.SetExternalModalOpen(false);
        AspectLoomModal.CloseModal();
    }

    /// <summary>
    /// Validates and queues a Front-Row combat order. Programmatic callers (e.g. <c>HeadlessSmokeTest</c>)
    /// leave <paramref name="allowAutoExecute"/> at its default <c>false</c> so multi-slot scripting
    /// never prematurely executes before <see cref="QueueReserveVent"/>; interactive HUD confirmations
    /// pass <c>allowAutoExecute: true</c> for BoF-style sequential auto-advance &amp; smart auto-execute.
    /// </summary>
    public OrderQueueResult QueueFrontOrder(int frontSlot, CombatOrder order, bool allowAutoExecute = false)
    {
        GameSession session = GameSession.Instance;
        CombatState combat = session.ActiveCombat ?? throw new InvalidOperationException("No active combat.");
        OrderQueueResult res = session.Combat.QueueFrontOrder(session.State, combat, frontSlot, order);

        if (res.Success)
        {
            _inlineSwapHomeBackSlot = -1;
            _inlineSwapFrontSlot = -1;
            _orderHistoryStack.Remove(frontSlot);
            _orderHistoryStack.Add(frontSlot);

            if (allowAutoExecute)
            {
                if (order.ActionType == CombatActionType.Flee)
                {
                    ExecuteCurrentRound(skipAnimations: false);
                    return res;
                }

                bool hasUnqueuedFront = HasAnyUnqueuedLivingFrontHero(combat);
                if (hasUnqueuedFront)
                {
                    Hud.AdvanceToNextUnqueuedFrontSlot(combat);
                    Hud.EnterCommandRootState(preserveFocusButton: false);
                    Hud.RefreshAll(combat, session.State, session.Db, IsResolvingRound);
                    UpdateActorHighlights();
                    Hud.GrabDefaultCommandFocus();
                }
                else
                {
                    if (Hud.AutoExecuteRound)
                    {
                        if (HasEligibleUnqueuedReserveVent(combat, session.State, session.Db))
                        {
                            Hud.SetReserveVentSafeguardPrompt(active: true);
                            Hud.RefreshAll(combat, session.State, session.Db, IsResolvingRound);
                            UpdateActorHighlights();
                        }
                        else
                        {
                            ExecuteCurrentRound(skipAnimations: false);
                        }
                    }
                    else
                    {
                        Hud.SetReserveVentSafeguardPrompt(active: false, manualReadyOnly: true);
                        Hud.RefreshAll(combat, session.State, session.Db, IsResolvingRound);
                        UpdateActorHighlights();
                    }
                }
            }
            else
            {
                Hud.AdvanceToNextUnqueuedFrontSlot(combat);
                Hud.RefreshAll(combat, session.State, session.Db, IsResolvingRound);
                UpdateActorHighlights();
                Hud.GrabDefaultCommandFocus();
            }
        }
        else
        {
            if (Hud.CurrentUiState is CombatUiState.TargetSelect or CombatUiState.CommandSubDrawer)
            {
                Hud.EnterCommandRootState(preserveFocusButton: false);
                UpdateActorHighlights();
                SyncHudTargetOverlayProjections();
            }
            else
            {
                Hud.GrabDefaultCommandFocus();
            }

            if (res.Errors.Count > 0)
            {
                Hud.ShowFooterToast(res.Errors[0], UiThemeFactory.StrainFeral);
                Hud.AppendEventMessage($"Order rejected: {res.Errors[0]}", UiThemeFactory.StrainFeral);
            }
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

            // If all Front heroes are already queued (regardless of AutoExecuteRound),
            // restore the clean 1-press Fight! CTA so the player is never stranded.
            if (!HasAnyUnqueuedLivingFrontHero(combat) &&
                combat.Outcome == CombatOutcome.Ongoing &&
                !IsResolvingRound &&
                Hud.CurrentUiState == CombatUiState.CommandRoot)
            {
                Hud.SetReserveVentSafeguardPrompt(active: false, manualReadyOnly: true);
            }
            else
            {
                Hud.GrabDefaultCommandFocus();
            }
        }
        else if (res.Errors.Count > 0)
        {
            Hud.ShowFooterToast(res.Errors[0], UiThemeFactory.StrainFeral);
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

        _orderHistoryStack.Clear();
        _inlineSwapHomeBackSlot = -1;
        _inlineSwapFrontSlot = -1;
        _hoveredEnemyIndex = -1;
        _hoveredHeroSlot = -1;
        Hud.SetReserveVentSafeguardPrompt(false);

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
        Hud.EnterExecutingState(combat, session.State, session.Db);
        UpdateActorHighlights();

        EnqueueRoundPlaybackBeats(combat, session.Db, result, newLogs, newTelemetry, wasDragonBefore);

        if (_playbackQueue.Count == 0)
        {
            FinishRoundPlayback();
        }
        else
        {
            _currentBeatRemaining = 0.0f;
        }

        return result;
    }

    public void ConfirmBattleEndAndExit()
    {
        CombatOutcome outcome = _pendingOutcome != CombatOutcome.Ongoing
            ? _pendingOutcome
            : (CurrentCombat?.Outcome ?? CombatOutcome.Victory);

        CleanUpEncounter();
        GameSession.Instance?.NotifyBattleEnded(outcome);
    }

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
    // State-Scoped Input Handlers, Inline Swap, Free Scan & Charge
    // =========================================================================

    private bool IsBlockedByExternalModal()
    {
        if (AspectLoomModal is not null && GodotObject.IsInstanceValid(AspectLoomModal) && AspectLoomModal.IsOpen)
        {
            return true;
        }

        if (GetViewport()?.GuiGetFocusOwner() is LineEdit or TextEdit)
        {
            return true;
        }

        if (GetTree()?.CurrentScene is MainController main)
        {
            if (main.DebugOverlay is not null && GodotObject.IsInstanceValid(main.DebugOverlay) && main.DebugOverlay.IsOpen)
            {
                return true;
            }

            if (main.ActiveOverlay is not null && GodotObject.IsInstanceValid(main.ActiveOverlay) && main.ActiveOverlay.IsOverlayOpen)
            {
                return true;
            }
        }

        return false;
    }

    private void HandleRightClick(Vector2 screenPos)
    {
        if (Hud.IsLogDrawerOpen)
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            Hud.CloseLogDrawer();
            return;
        }

        if (Hud.CurrentUiState is CombatUiState.CommandSubDrawer or CombatUiState.TargetSelect or CombatUiState.QuickInspect)
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            Hud.TryCancelSubMode();
            UpdateActorHighlights();
            SyncHudTargetOverlayProjections();
            return;
        }

        if (Hud.CurrentUiState == CombatUiState.CommandRoot)
        {
            GameSession? sess = GameSession.Instance;
            if (sess is { IsInitialized: true } && sess.State.Progression.HasFeature(CanonicalFeatureFlags.ScanCodex))
            {
                int hitEnemy = PickEnemyIndexAtScreenPosition(screenPos, aliveOnly: true);
                if (hitEnemy >= 0)
                {
                    TriggerQuickInspect(hitEnemy);
                    return;
                }
            }

            HandleCommandRootCancel();
        }
    }

    private void HandleCommandRootInput(InputEvent @event, bool up, bool down, bool left, bool right)
    {
        Viewport? vp = GetViewport();

        if (up)
        {
            Hud.MoveCommandRootFocus(-1);
            ProceduralAudioEngine.Instance?.PlayUiMove();
            vp?.SetInputAsHandled();
            return;
        }

        if (down)
        {
            Hud.MoveCommandRootFocus(1);
            ProceduralAudioEngine.Instance?.PlayUiMove();
            vp?.SetInputAsHandled();
            return;
        }

        if (left || @event.IsActionPressed(CombatInputActions.SwapPrev))
        {
            HandleInlineRowSwap(-1);
            vp?.SetInputAsHandled();
            return;
        }

        if (right || @event.IsActionPressed(CombatInputActions.SwapNext))
        {
            HandleInlineRowSwap(1);
            vp?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.CycleLeaderPrev))
        {
            CycleSelectedFrontHero(-1);
            vp?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(CombatInputActions.Tactics))
        {
            Hud.ToggleTacticsDrawer();
            UpdateActorHighlights();
            vp?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(CombatInputActions.Vent))
        {
            if (Hud.IsReserveVentPillVisible())
            {
                ProceduralAudioEngine.Instance?.PlayUiMove();
                Hud.OpenSubDrawer(CombatSubDrawerMode.ReserveVent);
                UpdateActorHighlights();
            }
            vp?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(CombatInputActions.Inspect))
        {
            TriggerQuickInspect(Hud.SelectedEnemyIndex);
            vp?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(CombatInputActions.Charge))
        {
            vp?.SetInputAsHandled();
            ToggleChargeAutoAttack();
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.Cancel) || @event.IsActionPressed("ui_cancel"))
        {
            HandleCommandRootCancel();
            vp?.SetInputAsHandled();
        }
    }

    private void HandleSubDrawerInput(InputEvent @event, bool up, bool down, bool left, bool right)
    {
        Viewport? vp = GetViewport();

        if (up)
        {
            Hud.MoveActiveDrawerFocus(-1);
            ProceduralAudioEngine.Instance?.PlayUiMove();
            vp?.SetInputAsHandled();
            return;
        }

        if (down)
        {
            Hud.MoveActiveDrawerFocus(1);
            ProceduralAudioEngine.Instance?.PlayUiMove();
            vp?.SetInputAsHandled();
            return;
        }

        if (left)
        {
            if (Hud.ActiveSubDrawerMode == CombatSubDrawerMode.Skills)
            {
                Hud.TrySwitchSkillDrawerTab(-1);
            }
            else if (Hud.ActiveSubDrawerMode == CombatSubDrawerMode.Tactics)
            {
                Hud.MoveActiveDrawerFocus(-1);
                ProceduralAudioEngine.Instance?.PlayUiMove();
            }
            vp?.SetInputAsHandled();
            return;
        }

        if (right)
        {
            if (Hud.ActiveSubDrawerMode == CombatSubDrawerMode.Skills)
            {
                Hud.TrySwitchSkillDrawerTab(1);
            }
            else if (Hud.ActiveSubDrawerMode == CombatSubDrawerMode.Tactics)
            {
                Hud.MoveActiveDrawerFocus(1);
                ProceduralAudioEngine.Instance?.PlayUiMove();
            }
            vp?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(CombatInputActions.Tactics))
        {
            Hud.ToggleTacticsDrawer();
            UpdateActorHighlights();
            vp?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(CombatInputActions.Vent))
        {
            if (Hud.IsReserveVentPillVisible())
            {
                ProceduralAudioEngine.Instance?.PlayUiMove();
                Hud.OpenSubDrawer(CombatSubDrawerMode.ReserveVent);
            }
            vp?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.Cancel) || @event.IsActionPressed("ui_cancel"))
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            Hud.TryCancelSubMode();
            UpdateActorHighlights();
            vp?.SetInputAsHandled();
        }
    }

    private void HandleTargetSelectInput(InputEvent @event, bool up, bool down, bool left, bool right)
    {
        Viewport? vp = GetViewport();

        if (left || up)
        {
            Hud.CycleTargetSelection(-1);
            UpdateActorHighlights();
            SyncHudTargetOverlayProjections();
            vp?.SetInputAsHandled();
            return;
        }

        if (right || down)
        {
            Hud.CycleTargetSelection(1);
            UpdateActorHighlights();
            SyncHudTargetOverlayProjections();
            vp?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.Interact) || @event.IsActionPressed("ui_accept"))
        {
            vp?.SetInputAsHandled();
            Hud.ConfirmActiveTarget();
            return;
        }

        if (@event.IsActionPressed(CombatInputActions.Inspect))
        {
            TriggerQuickInspect(Hud.SelectedEnemyIndex);
            vp?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.Cancel) || @event.IsActionPressed("ui_cancel"))
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            Hud.TryCancelSubMode();
            UpdateActorHighlights();
            vp?.SetInputAsHandled();
        }
    }

    private void HandleQuickInspectInput(InputEvent @event, bool left, bool right)
    {
        Viewport? vp = GetViewport();

        if (left)
        {
            CycleQuickInspectEnemy(-1);
            vp?.SetInputAsHandled();
            return;
        }

        if (right)
        {
            CycleQuickInspectEnemy(1);
            vp?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.Cancel) ||
            @event.IsActionPressed("ui_cancel"))
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            Hud.TryCancelSubMode();
            UpdateActorHighlights();
            SyncHudTargetOverlayProjections();
            vp?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(CombatInputActions.Inspect))
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            Hud.CloseQuickInspect();
            UpdateActorHighlights();
            SyncHudTargetOverlayProjections();
            vp?.SetInputAsHandled();
        }
    }

    private void HandleStageMouseHover(Vector2 screenPos)
    {
        CombatState? combat = CurrentCombat;
        if (combat is null)
        {
            return;
        }

        if (Hud.CurrentUiState == CombatUiState.TargetSelect)
        {
            if (Hud.PendingTargetGroup == TargetSelectionGroup.SingleEnemy)
            {
                int hitEnemy = PickEnemyIndexAtScreenPosition(screenPos, aliveOnly: true);
                if (hitEnemy >= 0 && hitEnemy != Hud.SelectedEnemyIndex)
                {
                    ProceduralAudioEngine.Instance?.PlayUiMove();
                    Hud.SelectEnemyTarget(hitEnemy);
                    UpdateActorHighlights();
                    SyncHudTargetOverlayProjections();
                }
            }
            else if (Hud.PendingTargetGroup == TargetSelectionGroup.SingleAlly)
            {
                CombatBillboardActor3D? hitHero = PickHeroAtScreenPosition(screenPos, aliveOnly: true, frontOnly: false);
                if (hitHero is not null && hitHero.SlotOrEnemyIndex != Hud.SelectedAllySlot)
                {
                    ProceduralAudioEngine.Instance?.PlayUiMove();
                    Hud.SelectAllyTarget(hitHero.SlotOrEnemyIndex);
                    UpdateActorHighlights();
                    SyncHudTargetOverlayProjections();
                }
            }
            return;
        }

        if (Hud.CurrentUiState == CombatUiState.CommandRoot)
        {
            int newHoverEnemy = PickEnemyIndexAtScreenPosition(screenPos, aliveOnly: true);
            int newHoverHero = newHoverEnemy < 0
                ? (PickHeroAtScreenPosition(screenPos, aliveOnly: true, frontOnly: false)?.SlotOrEnemyIndex ?? -1)
                : -1;
            if (newHoverEnemy != _hoveredEnemyIndex || newHoverHero != _hoveredHeroSlot)
            {
                _hoveredEnemyIndex = newHoverEnemy;
                _hoveredHeroSlot = newHoverHero;
                UpdateActorHighlights();
            }
        }
    }

    private void HandleStageLeftClick(Vector2 screenPos)
    {
        CombatState? combat = CurrentCombat;
        if (combat is null)
        {
            return;
        }

        Viewport? vp = GetViewport();

        if (Hud.CurrentUiState == CombatUiState.TargetSelect)
        {
            if (Hud.PendingTargetGroup is TargetSelectionGroup.SingleEnemy or TargetSelectionGroup.AllEnemies)
            {
                int hitEnemy = PickEnemyIndexAtScreenPosition(screenPos, aliveOnly: true);
                if (hitEnemy >= 0)
                {
                    vp?.SetInputAsHandled();
                    Hud.ConfirmPickedEnemyTarget(hitEnemy);
                }
            }
            else if (Hud.PendingTargetGroup is TargetSelectionGroup.SingleAlly or TargetSelectionGroup.FrontAllies or TargetSelectionGroup.AllAllies or TargetSelectionGroup.Self)
            {
                CombatBillboardActor3D? hitHero = PickHeroAtScreenPosition(screenPos, aliveOnly: true, frontOnly: false);
                if (hitHero is not null)
                {
                    vp?.SetInputAsHandled();
                    Hud.ConfirmPickedAllyTarget(hitHero.SlotOrEnemyIndex);
                }
            }
            return;
        }

        if (Hud.CurrentUiState == CombatUiState.QuickInspect)
        {
            int hitEnemy = PickEnemyIndexAtScreenPosition(screenPos, aliveOnly: true);
            if (hitEnemy >= 0)
            {
                TriggerQuickInspect(hitEnemy);
            }
            else
            {
                ProceduralAudioEngine.Instance?.PlayUiCancel();
                Hud.CloseQuickInspect();
                UpdateActorHighlights();
            }
            vp?.SetInputAsHandled();
            return;
        }

        if (Hud.CurrentUiState == CombatUiState.CommandRoot)
        {
            int hitEnemy = PickEnemyIndexAtScreenPosition(screenPos, aliveOnly: true);
            if (hitEnemy >= 0)
            {
                ProceduralAudioEngine.Instance?.PlayUiMove();
                Hud.SelectEnemyTarget(hitEnemy);
                UpdateActorHighlights();
                vp?.SetInputAsHandled();
                return;
            }

            CombatBillboardActor3D? hitHero = PickHeroAtScreenPosition(screenPos, aliveOnly: true, frontOnly: false);
            if (hitHero is not null)
            {
                if (hitHero.SlotOrEnemyIndex < 3)
                {
                    if (hitHero.SlotOrEnemyIndex != Hud.SelectedFrontSlot)
                    {
                        _inlineSwapHomeBackSlot = -1;
                        _inlineSwapFrontSlot = -1;
                        ProceduralAudioEngine.Instance?.PlayUiMove();
                        Hud.SelectFrontSlot(hitHero.SlotOrEnemyIndex);
                        UpdateActorHighlights();
                    }
                }
                else if (combat.IsReserveLanesAllowed && combat.Heroes.Count >= 4)
                {
                    ExecuteDirectSlotSwap(Hud.SelectedFrontSlot, hitHero.SlotOrEnemyIndex);
                }

                vp?.SetInputAsHandled();
            }
        }
    }

    private void HandleCommandRootCancel()
    {
        if (Hud.IsLogDrawerOpen)
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            Hud.CloseLogDrawer();
            return;
        }

        GameSession? sess = GameSession.Instance;
        CombatState? combat = sess?.ActiveCombat;
        if (sess is null || combat is null)
        {
            return;
        }

        if (Hud.IsVentSafeguardActive || Hud.IsManualReadyPromptActive)
        {
            Hud.SetReserveVentSafeguardPrompt(false);
            int targetSlot = _orderHistoryStack.Count > 0 ? _orderHistoryStack[^1] : Hud.SelectedFrontSlot;
            if (_orderHistoryStack.Count > 0)
            {
                _orderHistoryStack.RemoveAt(_orderHistoryStack.Count - 1);
            }

            ProceduralAudioEngine.Instance?.PlayUiCancel();
            Hud.RequestClearFrontOrder(targetSlot);
            Hud.SelectFrontSlot(targetSlot);
            UpdateActorHighlights();
            return;
        }

        if (combat.QueuedFrontOrders[Hud.SelectedFrontSlot] is not null)
        {
            _orderHistoryStack.Remove(Hud.SelectedFrontSlot);
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            Hud.RequestClearFrontOrder(Hud.SelectedFrontSlot);
            UpdateActorHighlights();
            return;
        }

        // Step back to previous living unmerged Front hero & clear its queued order (refunding ReservedStrain!)
        int prevSlot = -1;
        while (_orderHistoryStack.Count > 0)
        {
            int cand = _orderHistoryStack[^1];
            _orderHistoryStack.RemoveAt(_orderHistoryStack.Count - 1);
            CombatantState? ch = FormationRules.GetHeroAtSlot(combat, cand);
            if (cand != Hud.SelectedFrontSlot && ch is not null && ch.IsAlive && !ch.IsMerged)
            {
                prevSlot = cand;
                break;
            }
        }

        if (prevSlot < 0)
        {
            for (int s = Hud.SelectedFrontSlot - 1; s >= 0; s--)
            {
                CombatantState? ch = FormationRules.GetHeroAtSlot(combat, s);
                if (ch is not null && ch.IsAlive && !ch.IsMerged)
                {
                    prevSlot = s;
                    break;
                }
            }
        }

        if (prevSlot >= 0)
        {
            _inlineSwapHomeBackSlot = -1;
            _inlineSwapFrontSlot = -1;
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            Hud.RequestClearFrontOrder(prevSlot);
            Hud.SelectFrontSlot(prevSlot);
            UpdateActorHighlights();
        }
        else
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
        }
    }

    private void HandleInlineRowSwap(int delta)
    {
        if (Hud.CurrentUiState != CombatUiState.CommandRoot)
        {
            return;
        }

        GameSession? sess = GameSession.Instance;
        CombatState? combat = sess?.ActiveCombat;
        if (sess is null || combat is null || IsResolvingRound ||
            !combat.IsReserveLanesAllowed || combat.Heroes.Count < 4)
        {
            return;
        }

        int frontSlot = Hud.SelectedFrontSlot;
        if (frontSlot != _inlineSwapFrontSlot)
        {
            _inlineSwapHomeBackSlot = -1;
            _inlineSwapFrontSlot = frontSlot;
        }

        CombatantState? currentFront = FormationRules.GetHeroAtSlot(combat, frontSlot);
        if (currentFront is not null)
        {
            if (currentFront.IsDragon)
            {
                ProceduralAudioEngine.Instance?.PlayUiCancel();
                Hud.ShowFooterToast("Revert from Dragon Form before moving Kael to the Back Row.", UiThemeFactory.StrainOverdrive);
                return;
            }

            if (currentFront.IsMerged)
            {
                ProceduralAudioEngine.Instance?.PlayUiCancel();
                Hud.ShowFooterToast("Cannot swap a Bond-merged partner while Dragon Form is active.", UiThemeFactory.StrainOverdrive);
                return;
            }
        }

        // Gather all occupied Back-Row slots (3..5) holding living, unmerged heroes
        var backSlots = new List<int>(3);
        for (int s = 3; s <= 5; s++)
        {
            CombatantState? bh = FormationRules.GetHeroAtSlot(combat, s);
            if (bh is not null && bh.IsAlive && !bh.IsMerged)
            {
                backSlots.Add(s);
            }
        }

        if (backSlots.Count == 0)
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            return;
        }

        // True cyclic BoF IV rotation across [original (-1), back0, back1, ...]
        var cycle = new List<int>(4) { -1 };
        cycle.AddRange(backSlots);

        int curCycleIdx = cycle.IndexOf(_inlineSwapHomeBackSlot);
        if (curCycleIdx < 0) curCycleIdx = 0;

        int nextCycleIdx = ((curCycleIdx + delta) % cycle.Count + cycle.Count) % cycle.Count;
        int nextBackSlot = cycle[nextCycleIdx];

        // First restore the previous hero back to its original back slot if already rotated
        if (_inlineSwapHomeBackSlot >= 3)
        {
            if (!sess.Combat.SwapSlots(sess.State, combat, frontSlot, _inlineSwapHomeBackSlot))
            {
                ShowSwapBlockedReason(combat, frontSlot, _inlineSwapHomeBackSlot);
                return;
            }
            _orderHistoryStack.Remove(frontSlot);
            _inlineSwapHomeBackSlot = -1;
        }

        if (nextBackSlot >= 3)
        {
            if (!sess.Combat.SwapSlots(sess.State, combat, frontSlot, nextBackSlot))
            {
                ShowSwapBlockedReason(combat, frontSlot, nextBackSlot);
                Hud.SetReserveVentSafeguardPrompt(false);
                SyncAllActorsFromState(combat, sess.Db, immediatePositions: false);
                Hud.RefreshAll(combat, sess.State, sess.Db, IsResolvingRound);
                return;
            }
            _orderHistoryStack.Remove(frontSlot);
            _inlineSwapHomeBackSlot = nextBackSlot;
            _inlineSwapFrontSlot = frontSlot;
        }

        Hud.SetReserveVentSafeguardPrompt(false);
        ProceduralAudioEngine.Instance?.PlayUiMove();
        SyncAllActorsFromState(combat, sess.Db, immediatePositions: false);
        CombatantState? swappedIn = FormationRules.GetHeroAtSlot(combat, frontSlot);
        Hud.AppendEventMessage($"Row Swap (0 AP): {swappedIn?.DisplayName ?? "Hero"} stepped into Front Row.", UiThemeFactory.DraconicAzure);
        Hud.RefreshAll(combat, sess.State, sess.Db, IsResolvingRound);
        UpdateActorHighlights();
        Hud.GrabDefaultCommandFocus();
    }

    private void ExecuteDirectSlotSwap(int slotA, int slotB)
    {
        GameSession? sess = GameSession.Instance;
        CombatState? combat = sess?.ActiveCombat;
        if (sess is null || combat is null || IsResolvingRound)
        {
            return;
        }

        if (sess.Combat.SwapSlots(sess.State, combat, slotA, slotB))
        {
            _inlineSwapHomeBackSlot = -1;
            _inlineSwapFrontSlot = -1;
            _orderHistoryStack.Remove(slotA);
            _orderHistoryStack.Remove(slotB);
            Hud.SetReserveVentSafeguardPrompt(false);
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            SyncAllActorsFromState(combat, sess.Db, immediatePositions: false);
            CombatantState? nowFront = FormationRules.GetHeroAtSlot(combat, slotA < 3 ? slotA : slotB);
            Hud.AppendEventMessage($"Row Swap (0 AP): {nowFront?.DisplayName ?? "Hero"} swapped rows.", UiThemeFactory.DraconicAzure);
            Hud.RefreshAll(combat, sess.State, sess.Db, IsResolvingRound);
            UpdateActorHighlights();
            if (!HasAnyUnqueuedLivingFrontHero(combat) &&
                combat.Outcome == CombatOutcome.Ongoing &&
                Hud.CurrentUiState == CombatUiState.CommandRoot)
            {
                bool canSafeguard = Hud.AutoExecuteRound &&
                                    HasEligibleUnqueuedReserveVent(combat, sess.State, sess.Db);
                Hud.SetReserveVentSafeguardPrompt(active: canSafeguard, manualReadyOnly: !canSafeguard);
            }
            else
            {
                Hud.GrabDefaultCommandFocus();
            }
        }
        else
        {
            ShowSwapBlockedReason(combat, slotA, slotB);
        }
    }

    private void ShowSwapBlockedReason(CombatState combat, int slotA, int slotB)
    {
        ProceduralAudioEngine.Instance?.PlayUiCancel();
        CombatantState? a = FormationRules.GetHeroAtSlot(combat, slotA);
        CombatantState? b = FormationRules.GetHeroAtSlot(combat, slotB);

        if ((a is { IsMerged: true }) || (b is { IsMerged: true }))
        {
            Hud.ShowFooterToast("Cannot swap a Bond-merged partner while Dragon Form is active.", UiThemeFactory.StrainOverdrive);
        }
        else if ((a is { IsDragon: true } && slotB >= 3) || (b is { IsDragon: true } && slotA >= 3))
        {
            Hud.ShowFooterToast("Revert from Dragon Form before moving Kael to the Back Row.", UiThemeFactory.StrainOverdrive);
        }
        else
        {
            Hud.ShowFooterToast("At least one living hero must remain in the Front Row.", UiThemeFactory.StrainOverdrive);
        }
    }

    private void TriggerQuickInspect(int enemyIdx)
    {
        GameSession? sess = GameSession.Instance;
        CombatState? combat = sess?.ActiveCombat;
        if (sess is null || combat is null || IsResolvingRound)
        {
            return;
        }

        if (!sess.State.Progression.HasFeature(CanonicalFeatureFlags.ScanCodex))
        {
            return;
        }

        int resolvedIdx = FindFirstAliveEnemyIndex(combat, enemyIdx);
        ScanActionResult scan = sess.Combat.ExecuteFreeScan(sess.State, combat, resolvedIdx);
        if (!scan.Success)
        {
            return;
        }

        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        if (scan.WasNewlyScanned)
        {
            GetEnemyActor(resolvedIdx)?.SpawnFloatingText("SCANNED!", UiThemeFactory.DraconicAzure, isLarge: false);
        }

        SyncAllActorsFromState(combat, sess.Db, immediatePositions: false);
        if (scan.UnlockedMentorFeats.Count > 0)
        {
            Hud.ShowFooterToast("Mentor Feat Unlocked (Scan Milestone)!", UiThemeFactory.AntiqueGoldBright);
        }

        TryProjectEnemyActor(resolvedIdx, out ActorScreenProjection proj);
        Vector2 popSize = Hud.GetInspectPopoverSize();
        Vector2 desired = proj.IsValid
            ? new Vector2(proj.ScreenBounds.End.X + 18.0f, proj.Center.Y - (popSize.Y * 0.5f))
            : new Vector2(420.0f, 120.0f);
        Vector2 clamped = ClampPopoverToSafeStage(desired, popSize);

        Hud.ShowQuickInspectResult(scan, resolvedIdx, proj, clamped);
        UpdateActorHighlights();
    }

    private void CycleQuickInspectEnemy(int delta)
    {
        CombatState? combat = CurrentCombat;
        if (combat is null)
        {
            return;
        }

        var alive = new List<int>(combat.Enemies.Count);
        for (int i = 0; i < combat.Enemies.Count; i++)
        {
            if (combat.Enemies[i].IsAlive) alive.Add(i);
        }

        if (alive.Count <= 1)
        {
            return;
        }

        int curPos = alive.IndexOf(Hud.SelectedEnemyIndex);
        int nextPos = curPos < 0 ? 0 : ((curPos + delta) % alive.Count + alive.Count) % alive.Count;
        TriggerQuickInspect(alive[nextPos]);
    }

    private void ToggleChargeAutoAttack()
    {
        if (IsResolvingRound)
        {
            _cancelChargeRequested = true;
            return;
        }

        if (IsChargeActive)
        {
            IsChargeActive = false;
            _cancelChargeRequested = false;
            _chargeNextRoundDelay = 0.0f;
            Hud.SetChargeActive(false);
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            return;
        }

        IsChargeActive = true;
        _cancelChargeRequested = false;
        Hud.SetChargeActive(true);
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        ExecuteCurrentRound(skipAnimations: false);
    }

    private void SyncHudTargetOverlayProjections()
    {
        if (!_sceneBuilt || Hud.CurrentUiState is not (CombatUiState.TargetSelect or CombatUiState.QuickInspect))
        {
            return;
        }

        Hud.UpdateTargetOverlayProjections(
            enemyIdx => TryProjectEnemyActor(enemyIdx, out ActorScreenProjection p) ? p : default,
            heroSlot => TryProjectHeroSlot(heroSlot, out ActorScreenProjection p) ? p : default,
            (desired, size) => ClampPopoverToSafeStage(desired, size));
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

        BuildArenaStageGeometry();

        _actorsRoot = new Node3D { Name = "CombatActors" };
        AddChild(_actorsRoot);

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

        var floorMesh = new MeshInstance3D
        {
            Name = "ArenaFloor",
            Mesh = new BoxMesh { Size = new Vector3(17.5f, 0.5f, 11.5f) },
            MaterialOverride = _floorMaterial,
            Position = new Vector3(0.0f, -0.25f, 0.0f)
        };
        _stageRoot.AddChild(floorMesh);

        var backWallTrim = new MeshInstance3D
        {
            Name = "BackTerraceRim",
            Mesh = new BoxMesh { Size = new Vector3(18.0f, 0.65f, 0.7f) },
            MaterialOverride = _trimMaterial,
            Position = new Vector3(0.0f, 0.12f, -5.4f)
        };
        _stageRoot.AddChild(backWallTrim);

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
        _backRowPad = new MeshInstance3D
        {
            Name = "BackRowDiagonalPad",
            Mesh = new BoxMesh { Size = new Vector3(1.50f, 0.03f, 4.9f) },
            MaterialOverride = backLaneMat,
            Position = new Vector3(4.05f, 0.015f, -0.35f),
            RotationDegrees = new Vector3(0.0f, -21.8f, 0.0f)
        };
        _stageRoot.AddChild(_backRowPad);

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

    private void UpdateBackRowPadVisibility(CombatState combat)
    {
        if (_sceneBuilt && GodotObject.IsInstanceValid(_backRowPad))
        {
            _backRowPad.Visible = combat.IsReserveLanesAllowed && combat.Heroes.Count >= 4;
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

            default:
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
        EnsureHeroActorsMatchState(combat, db);
        EnsureEnemyActorsMatchState(combat, db);
        SyncAllActorsFromState(combat, db, immediatePositions: true);
    }

    private void EnsureHeroActorsMatchState(CombatState combat, BalanceDatabase db)
    {
        for (int i = 0; i < combat.Heroes.Count; i++)
        {
            CombatantState hero = combat.Heroes[i];
            if (GetHeroActorById(hero.Id) is not null)
            {
                continue;
            }

            Vector3 pos = GetHeroSlotPosition(hero.SlotIndex);
            var actor = new CombatBillboardActor3D
            {
                Name = $"HeroActor_{hero.DefinitionId}"
            };
            _actorsRoot.AddChild(actor);
            actor.Initialize(hero, pos, isBossOrGolem: false, db, combat);
            _heroActors.Add(actor);
        }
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

        CombatUiState state = Hud.CurrentUiState;
        bool inTargetSelect = !IsResolvingRound && state == CombatUiState.TargetSelect;
        bool inInspect = !IsResolvingRound && state == CombatUiState.QuickInspect;
        CombatantState? selectedFront = FormationRules.GetHeroAtSlot(combat, Hud.SelectedFrontSlot);

        for (int i = 0; i < _heroActors.Count; i++)
        {
            CombatBillboardActor3D actor = _heroActors[i];
            if (!GodotObject.IsInstanceValid(actor)) continue;

            bool isCmd = !IsResolvingRound &&
                         state is CombatUiState.CommandRoot or CombatUiState.CommandSubDrawer &&
                         selectedFront is not null &&
                         string.Equals(actor.ActorId, selectedFront.Id, StringComparison.Ordinal);

            bool isAllyTarget = inTargetSelect && (
                (Hud.PendingTargetGroup == TargetSelectionGroup.SingleAlly && actor.SlotOrEnemyIndex == Hud.SelectedAllySlot) ||
                (Hud.PendingTargetGroup == TargetSelectionGroup.FrontAllies && actor.SlotOrEnemyIndex < 3 && actor.IsAliveVisual && !actor.IsMergedVisual) ||
                (Hud.PendingTargetGroup == TargetSelectionGroup.AllAllies && actor.IsAliveVisual && !actor.IsMergedVisual) ||
                (Hud.PendingTargetGroup == TargetSelectionGroup.Self && actor.SlotOrEnemyIndex == Hud.SelectedFrontSlot));

            bool isHovered = !IsResolvingRound && state == CombatUiState.CommandRoot && actor.SlotOrEnemyIndex == _hoveredHeroSlot;
            actor.SetHighlights(isCmd, isTargetSelected: isAllyTarget, isSwapSource: false, isHovered: isHovered, isAllyTarget: isAllyTarget);
        }

        for (int i = 0; i < _enemyActors.Count; i++)
        {
            CombatBillboardActor3D actor = _enemyActors[i];
            if (!GodotObject.IsInstanceValid(actor)) continue;

            bool isEnemyTarget = (inTargetSelect &&
                                  ((Hud.PendingTargetGroup == TargetSelectionGroup.SingleEnemy && i == Hud.SelectedEnemyIndex) ||
                                   (Hud.PendingTargetGroup == TargetSelectionGroup.AllEnemies && actor.IsAliveVisual))) ||
                                 (inInspect && i == Hud.SelectedEnemyIndex);

            bool isHovered = !IsResolvingRound && state == CombatUiState.CommandRoot && i == _hoveredEnemyIndex;
            actor.SetHighlights(isActiveCommand: false, isTargetSelected: isEnemyTarget, isSwapSource: false, isHovered: isHovered, isAllyTarget: false);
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

            int flankSlot = ((enemyIndex - 1) % 6) + 1;
            return flankSlot switch
            {
                1 => new Vector3(-1.75f, 0.0f, -1.55f),
                2 => new Vector3(-2.05f, 0.0f, 1.55f),
                3 => new Vector3(-5.25f, 0.0f, -0.95f),
                4 => new Vector3(-4.05f, 0.0f, 1.65f),
                5 => new Vector3(-1.00f, 0.0f, 0.25f),
                _ => new Vector3(-5.55f, 0.0f, 1.05f)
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
        Hud.FrontSlotSelected += _ =>
        {
            _inlineSwapHomeBackSlot = -1;
            _inlineSwapFrontSlot = -1;
            UpdateActorHighlights();
        };
        Hud.EnemyTargetSelected += _ =>
        {
            UpdateActorHighlights();
            SyncHudTargetOverlayProjections();
        };
        Hud.UiStateChanged += () =>
        {
            UpdateActorHighlights();
            SyncHudTargetOverlayProjections();
        };

        Hud.SlotSwapRequested += ExecuteDirectSlotSwap;
        Hud.InlineSwapDirectionRequested += HandleInlineRowSwap;

        Hud.FormationSwitchRequested += formation =>
        {
            GameSession? sess = GameSession.Instance;
            CombatState? combat = sess?.ActiveCombat;
            if (sess is null || combat is null || IsResolvingRound) return;

            if (sess.Combat.SwitchFormation(sess.State, combat, formation))
            {
                Hud.AppendEventMessage($"Formation → {FormationRules.GetDisplayName(formation)} (Free).", UiThemeFactory.AntiqueGoldBright);
                Hud.RefreshAll(combat, sess.State, sess.Db, IsResolvingRound);
            }
        };

        Hud.FreeScanRequested += TriggerQuickInspect;

        // Interactive HUD order confirmations pass allowAutoExecute: true!
        Hud.FrontOrderQueued += (slot, order) => QueueFrontOrder(slot, order, allowAutoExecute: true);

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
            if (!HasAnyUnqueuedLivingFrontHero(combat) &&
                combat.Outcome == CombatOutcome.Ongoing &&
                Hud.CurrentUiState == CombatUiState.CommandRoot)
            {
                bool canSafeguard = Hud.AutoExecuteRound &&
                                    HasEligibleUnqueuedReserveVent(combat, sess.State, sess.Db);
                Hud.SetReserveVentSafeguardPrompt(active: canSafeguard, manualReadyOnly: !canSafeguard);
            }
            else
            {
                Hud.GrabDefaultCommandFocus();
            }
        };

        Hud.OpenAspectLoomRequested += OpenAspectLoomModal;
        Hud.ExecuteRoundRequested += () => ExecuteCurrentRound(skipAnimations: false);
        Hud.ToggleSpeedRequested += CycleCombatSpeed;
        Hud.ChargeToggleRequested += ToggleChargeAutoAttack;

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
            Hud.AppendEventMessage($"Practice Golem Mode → {EnemyAi.ParsePracticeGolemMode(modeId)}.", UiThemeFactory.DraconicAzure);
            Hud.RefreshAll(combat, sess.State, sess.Db, IsResolvingRound);
        };

        Hud.PracticeRetreatRequested += RetreatPracticeDrill;
        Hud.BattleEndConfirmed += ConfirmBattleEndAndExit;

        AspectLoomModal.ModalOpened += () =>
        {
            Hud.SetExternalModalOpen(true);
        };

        AspectLoomModal.SpliceConfirmed += (chassisId, affinityId, catalystId, partnerHeroId) =>
        {
            Hud.SetExternalModalOpen(false);

            GameSession? sess = GameSession.Instance;
            CombatState? combat = sess?.ActiveCombat;
            if (sess is null || combat is null)
            {
                Hud.GrabDefaultCommandFocus();
                return;
            }

            CombatantState? kael = HeroStatCalculator.FindHeroCombatant(combat, HeroStatCalculator.KaelHeroId);
            if (kael is null || !kael.IsFrontRow)
            {
                Hud.GrabDefaultCommandFocus();
                return;
            }

            QueueFrontOrder(kael.SlotIndex, new CombatOrder
            {
                ActionType = CombatActionType.Transform,
                ChassisId = chassisId,
                AffinityId = string.IsNullOrWhiteSpace(affinityId) ? null : affinityId,
                CatalystId = string.IsNullOrWhiteSpace(catalystId) ? null : catalystId,
                BondPartnerHeroId = string.IsNullOrWhiteSpace(partnerHeroId) ? null : partnerHeroId
            }, allowAutoExecute: true);
        };

        AspectLoomModal.ModalClosed += () =>
        {
            Hud.SetExternalModalOpen(false);
            Hud.GrabDefaultCommandFocus();
        };
    }

    // =========================================================================
    // Kinetic Round Playback Choreography (1x / 2x / 4x Speed, Dynamic Combos)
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
        int liveChainHits = 0;
        int liveChainDamage = 0;
        bool dragonSwappedDuringPlayback = false;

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
                    string cleanBanner = CombatHudFormatters.FormatExecutionBanner(capturedLog, combat, db);

                    if (capturedLog.Phase == CombatPhase.ReserveVent)
                    {
                        liveChainHits = 0;
                        liveChainDamage = 0;
                        Hud.HideComboBanner();
                        ProceduralAudioEngine.Instance?.PlayReserveVent();
                        actor?.PlayTransformBurst(UiThemeFactory.DraconicAzure, speedMult);
                        actor?.SpawnFloatingText($"✦ {capturedLog.ActionName}", UiThemeFactory.DraconicAzure, isLarge: true);
                        Hud.ShowActionBanner(cleanBanner, UiThemeFactory.DraconicAzure);
                        Hud.AppendEventMessage(capturedLog.Message, UiThemeFactory.DraconicAzure);
                        return;
                    }

                    if (capturedLog.ActionName.StartsWith("Transform:", StringComparison.Ordinal))
                    {
                        dragonSwappedDuringPlayback = true;
                        ProceduralAudioEngine.Instance?.PlayDragonTransform();
                        SyncAllActorsFromState(combat, db, immediatePositions: false);
                        actor?.PlayTransformBurst(UiThemeFactory.GetStrainBandColor(combat.CurrentStrainBand), speedMult);
                        actor?.SpawnFloatingText(capturedLog.ActionName, UiThemeFactory.AntiqueGoldBright, isLarge: true);
                        Hud.ShowActionBanner(cleanBanner, UiThemeFactory.DraconicAzure);
                        Hud.AppendEventMessage(capturedLog.Message, UiThemeFactory.DraconicAzure);
                        return;
                    }

                    if (string.Equals(capturedLog.ActionName, "Revert", StringComparison.Ordinal))
                    {
                        dragonSwappedDuringPlayback = true;
                        ProceduralAudioEngine.Instance?.PlayUiCancel();
                        SyncAllActorsFromState(combat, db, immediatePositions: false);
                        actor?.SpawnFloatingText("REVERT (+25% DEF)", UiThemeFactory.DraconicAzure, isLarge: false);
                        Hud.ShowActionBanner(cleanBanner, UiThemeFactory.DraconicAzure);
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

                        actor?.SpawnFloatingText("100% OVERBURN!", UiThemeFactory.StrainOverburn, isLarge: true);
                        Hud.ShowActionBanner("100% Overburn Backlash Shockwave!", UiThemeFactory.StrainOverburn);
                        Hud.AppendEventMessage(capturedLog.Message, UiThemeFactory.StrainOverburn);
                        return;
                    }

                    bool isFriendlyAllyAction = actor is { IsPlayer: true } && target is { IsPlayer: true };
                    bool isItemAction = capturedLog.Message.Contains(" used ", StringComparison.OrdinalIgnoreCase);
                    bool isHealOrAbsorbText = capturedLog.Message.Contains("healed", StringComparison.OrdinalIgnoreCase) ||
                                              capturedLog.Message.Contains("restored", StringComparison.OrdinalIgnoreCase) ||
                                              capturedLog.Message.Contains("absorbed", StringComparison.OrdinalIgnoreCase);
                    bool isFriendlySupportOrHeal = isFriendlyAllyAction || isItemAction || isHealOrAbsorbText;

                    if (!isFriendlySupportOrHeal && actor is not null && target is not null && !ReferenceEquals(actor, target))
                    {
                        actor.PlayLunge(target.Position, speedMult);
                    }

                    string? itemEffectType = isItemAction ? ResolveItemEffectTypeByName(db, capturedLog.ActionName) : null;

                    // Dynamic beat-by-beat arcade combo increment (never flashes end-of-round totals on Hit 1!)
                    if (chimeIdx > 0)
                    {
                        liveChainHits = liveChainHits == 0 ? 2 : liveChainHits + 1;
                        liveChainDamage += Math.Max(0, capturedLog.DamageOrHeal);
                        ProceduralAudioEngine.Instance?.PlayComboChime(chimeIdx);
                        Hud.ShowComboBanner(liveChainHits, liveChainDamage, capturedLog.ComboName ?? "Chain");
                    }
                    else
                    {
                        if (actor is { IsPlayer: false })
                        {
                            liveChainHits = 0;
                            liveChainDamage = 0;
                            Hud.HideComboBanner();
                        }

                        if (string.Equals(itemEffectType, "reduce_strain", StringComparison.Ordinal))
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
                    }

                    Color bannerCol = chimeIdx > 0
                        ? UiThemeFactory.AntiqueGoldBright
                        : (isFriendlySupportOrHeal
                            ? UiThemeFactory.HpGreen
                            : (actor is { IsPlayer: false } ? UiThemeFactory.StrainFeral : UiThemeFactory.ParchmentLight));
                    Hud.ShowActionBanner(cleanBanner, bannerCol);

                    if (target is not null)
                    {
                        if (capturedLog.IsWardBlocked)
                        {
                            target.SpawnFloatingText("WARD 0!", UiThemeFactory.DraconicAzure, isLarge: false);
                        }
                        else if (capturedLog.IsBarrierBlocked)
                        {
                            target.PlayRecoilAndFlash(new Color("#6EEBFF"), speedMult);
                            target.SpawnFloatingText("BARRIER (0)", new Color("#6EEBFF"), isLarge: false);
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

        // 2. Special telemetry highlights (Azure Rune Insight/Learned, Disrupt Break EX, Reserve Assists, Counters, Feral)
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
                            Hud.ShowActionBanner($"✦ Azure Rune Learned: {skName}!", UiThemeFactory.DraconicAzure);
                            target?.SpawnFloatingText($"LEARNED: {skName}!", UiThemeFactory.DraconicAzure, isLarge: true, verticalOffset: 0.35f);
                            Hud.AppendEventMessage(capturedEv.Summary, UiThemeFactory.DraconicAzure);
                            break;

                        case TelemetryEventType.InsightGain:
                            target?.SpawnFloatingText($"✦ INSIGHT +{capturedEv.Value}", new Color("#7EF0FF"), isLarge: false, verticalOffset: 0.25f);
                            Hud.AppendEventMessage(capturedEv.Summary, new Color("#7EF0FF"));
                            break;

                        case TelemetryEventType.DisruptBreak:
                            ProceduralAudioEngine.Instance?.PlayComboChime(5);
                            Hud.ShowActionBanner("Disrupt Break! (+25% Damage & Stagger EX Turn!)", UiThemeFactory.AntiqueGoldBright);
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
                                wentFeral ? "FERAL SURGE!" : "FERAL RESISTED!",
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
                    Hud.ShowActionBanner("Emergency Back-Row Vault! Reserve allies stepped forward!", UiThemeFactory.StrainOverdrive);
                    Hud.AppendEventMessage("Front Row collapsed! Back Row vaulted forward (Rattled -25% DEF/AGL for 1 round).", UiThemeFactory.StrainOverdrive);
                }
            });
        }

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
        Hud.HideComboBanner();

        RoundExecutionResult? roundRes = _pendingRoundResult;
        if (combat.Outcome != CombatOutcome.Ongoing)
        {
            IsChargeActive = false;
            _cancelChargeRequested = false;
            _chargeNextRoundDelay = 0.0f;
            Hud.SetChargeActive(false);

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
            UpdateActorHighlights();
            return;
        }

        // Stop Charge cleanly on Emergency Vault or cancellation request
        if (IsChargeActive)
        {
            if (_cancelChargeRequested || (roundRes?.EmergencyVaultTriggered ?? false))
            {
                IsChargeActive = false;
                _cancelChargeRequested = false;
                _chargeNextRoundDelay = 0.0f;
                Hud.SetChargeActive(false);
            }
            else
            {
                _chargeNextRoundDelay = 0.16f;
                Hud.RefreshAll(combat, session.State, session.Db, isResolvingRound: true);
                UpdateActorHighlights();
                return;
            }
        }

        ReturnToCommandRootAfterRound(combat, session);
    }

    private void ReturnToCommandRootAfterRound(CombatState combat, GameSession session)
    {
        // Pick the first living unmerged Front hero cleanly (safe after Emergency Vault!)
        for (int s = 0; s < 3; s++)
        {
            CombatantState? fh = FormationRules.GetHeroAtSlot(combat, s);
            if (fh is not null && fh.IsAlive && !fh.IsMerged)
            {
                Hud.SelectFrontSlot(s, resetToRoot: false);
                break;
            }
        }

        Hud.RefreshAll(combat, session.State, session.Db, isResolvingRound: false);
        Hud.EnterCommandRootState(preserveFocusButton: false);
        UpdateActorHighlights();
        Hud.GrabDefaultCommandFocus();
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
                Hud.AppendEventMessage($"✦ Azure Rune Learned: {skName}", UiThemeFactory.DraconicAzure);
            }
        }
    }

    // =========================================================================
    // Analytic Geometry & Helper Methods
    // =========================================================================

    private (Vector3 PlaneNormal, Vector3 RightAxis) GetCameraBillboardAxes()
    {
        Vector3 camZ = _camera.GlobalBasis.Z;
        Vector3 flatFwd = new(camZ.X, 0.0f, camZ.Z);
        Vector3 planeNormal = flatFwd.LengthSquared() > 0.0001f ? flatFwd.Normalized() : Vector3.Back;
        Vector3 rightAxis = Vector3.Up.Cross(planeNormal).Normalized();
        return (planeNormal, rightAxis);
    }

    private bool TryIntersectBillboardRay(
        Vector3 rayOrigin,
        Vector3 rayDir,
        Vector3 planeNormal,
        Vector3 rightAxis,
        CombatBillboardActor3D actor,
        out float rayDistance,
        out float normCenterDistSq)
    {
        rayDistance = float.MaxValue;
        normCenterDistSq = float.MaxValue;
        if (!GodotObject.IsInstanceValid(actor) || !actor.Visible)
        {
            return false;
        }

        float denom = rayDir.Dot(planeNormal);
        if (MathF.Abs(denom) < 0.0001f)
        {
            return false;
        }

        Vector3 center = actor.WorldCenterPosition;
        float t = (center - rayOrigin).Dot(planeNormal) / denom;
        if (t <= _camera.Near || t >= _camera.Far)
        {
            return false;
        }

        Vector3 hitWorld = rayOrigin + (rayDir * t);
        Vector3 delta = hitWorld - center;
        float localX = delta.Dot(rightAxis);
        float localY = delta.Dot(Vector3.Up);

        float coreHalfW = MathF.Max(0.05f, actor.WorldWidth * 0.5f);
        float coreHalfH = MathF.Max(0.05f, actor.WorldHeight * 0.5f);
        float halfW = coreHalfW + 0.12f;
        float halfH = coreHalfH + 0.08f;
        if (MathF.Abs(localX) <= halfW && MathF.Abs(localY) <= halfH)
        {
            float nx = localX / coreHalfW;
            float ny = localY / coreHalfH;
            normCenterDistSq = (nx * nx) + (ny * ny);
            rayDistance = t;
            return true;
        }

        return false;
    }

    private static bool IsBetterBillboardHit(
        float normCenterDistSq,
        float rayDistance,
        float bestNormCenterDistSq,
        float bestRayDistance)
    {
        const float TieEpsilon = 0.05f;
        if (normCenterDistSq < bestNormCenterDistSq - TieEpsilon)
        {
            return true;
        }

        return MathF.Abs(normCenterDistSq - bestNormCenterDistSq) <= TieEpsilon && rayDistance < bestRayDistance;
    }

    private static bool IsDirectionalActionPressed(InputEvent @event, string customAction, string uiAction) =>
        @event.IsActionPressed(customAction) || @event.IsActionPressed(uiAction);

    private static bool HasAnyUnqueuedLivingFrontHero(CombatState combat)
    {
        for (int s = 0; s < 3; s++)
        {
            CombatantState? fh = FormationRules.GetHeroAtSlot(combat, s);
            if (fh is not null && fh.IsAlive && !fh.IsMerged && combat.QueuedFrontOrders[s] is null)
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasEligibleUnqueuedReserveVent(CombatState combat, GameState game, BalanceDatabase db)
    {
        if (combat.QueuedReserveVent is not null ||
            !game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes) ||
            !game.Progression.HasFeature(CanonicalFeatureFlags.KithResonance))
        {
            return false;
        }

        int minCost = CombatHudViewModel.ComputeDynamicMinVentCost(combat, db);
        return minCost < int.MaxValue && combat.AvailableStrain >= minCost;
    }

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
        Hud.ShowFooterToast($"Combat Speed: {speed}x", UiThemeFactory.AntiqueGoldBright, 1.8f);
        if (sess.ActiveCombat is not null)
        {
            Hud.RefreshAll(sess.ActiveCombat, sess.State, sess.Db, IsRoundOrChargeExecuting);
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
                _inlineSwapHomeBackSlot = -1;
                _inlineSwapFrontSlot = -1;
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

    private static T InstantiateOrFallback<T>(string scenePath, string fallbackName) where T : Node, new()
    {
        if (ResourceLoader.Exists(scenePath))
        {
            PackedScene? packed = GD.Load<PackedScene>(scenePath);
            if (packed is not null && packed.Instantiate() is T typed)
            {
                return typed;
            }
        }

        return new T { Name = fallbackName };
    }
}
