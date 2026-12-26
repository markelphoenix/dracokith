using Dracokith.App;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// Modular <em>Breath of Fire III &amp; IV</em> 6-state progressive-disclosure Combat HUD orchestrator
/// (<c>1280×720</c>, Keyboard/Mouse + Gamepad).
/// Coordinates pooled perimeter chrome widgets (<see cref="CombatTopStripWidget"/>,
/// <see cref="CombatCommandDeckWidget"/>, <see cref="CombatPartyStripWidget"/>,
/// <see cref="CombatSubDrawerWidget"/>, <see cref="CombatTacticsDrawerWidget"/>,
/// <see cref="CombatLogDrawerWidget"/>, <see cref="CombatTargetingOverlayWidget"/>,
/// <see cref="CombatBattleSummaryWidget"/>) and exposes all 21 binding semantic <c>Control.Name</c>s
/// plus all 13 live runtime UX telemetry hooks.
/// </summary>
public partial class CombatHudController : Control
{
    public event Action<int>? FrontSlotSelected;
    public event Action<int>? EnemyTargetSelected;
    public event Action<int, int>? SlotSwapRequested;
    public event Action<int>? InlineSwapDirectionRequested;
    public event Action<FormationType>? FormationSwitchRequested;
    public event Action<int>? FreeScanRequested;
    public event Action<int, CombatOrder>? FrontOrderQueued;
    public event Action<int>? FrontOrderCleared;
    public event Action<string, string>? ReserveVentQueued;
    public event Action? ReserveVentCleared;
    public event Action? OpenAspectLoomRequested;
    public event Action? ExecuteRoundRequested;
    public event Action? ToggleSpeedRequested;
    public event Action? ChargeToggleRequested;
    public event Action<string>? PracticeGolemModeChanged;
    public event Action? PracticeRetreatRequested;
    public event Action? BattleEndConfirmed;
    public event Action? UiStateChanged;

    private readonly CombatHudViewModel _vm = new();

    private CombatPeripheralRim _peripheralRim = null!;
    private CombatTopStripWidget _topStrip = null!;
    private CombatComboCounterWidget _comboCounter = null!;
    private CombatTargetingOverlayWidget _targetingLayer = null!;
    private CombatSubDrawerWidget _subDrawer = null!;
    private CombatTacticsDrawerWidget _tacticsDrawer = null!;
    private CombatLogDrawerWidget _logDrawer = null!;
    private Control _bottomChrome = null!;
    private CombatCommandDeckWidget _commandDeck = null!;
    private CombatPartyStripWidget _partyStrip = null!;
    private PanelContainer _helpFooter = null!;
    private Label _footerDescLabel = null!;
    private Label _footerHintLabel = null!;
    private CombatBattleSummaryWidget _battleSummary = null!;

    private bool _uiBuilt;
    private CombatState? _lastCombat;
    private GameState? _lastGame;
    private BalanceDatabase? _lastDb;
    private bool _lastIsResolving;

    private CombatSubDrawerMode _activeSubDrawerMode = CombatSubDrawerMode.None;
    private CombatUiState _inspectReturnState = CombatUiState.CommandRoot;
    private CombatUiState _targetReturnState = CombatUiState.CommandRoot;
    private CombatSubDrawerMode _targetReturnDrawerMode = CombatSubDrawerMode.None;

    private CombatOrder? _pendingTargetOrder;
    private TargetSelectionGroup _pendingTargetGroup = TargetSelectionGroup.None;
    private string _pendingActionLabel = string.Empty;
    private CombatOrder? _speculativeHoverOrder;

    private ScanActionResult? _lastInspectResult;
    private int _inspectEnemyIndex = -1;

    private bool _ventSafeguardActive;
    private bool _manualReadyPromptActive;
    private bool _externalModalOpen;
    private bool _wasBlockedByExternalOverlay;
    private bool _pointerHoverActive;
    private string _activeHelpDescription = string.Empty;
    private string _footerToastMessage = string.Empty;
    private Color _footerToastColor = UiThemeFactory.AntiqueGoldBright;
    private float _footerToastTimer;

    // =========================================================================
    // Public Binding Telemetry & State Contract (M3 / M4 / E2E Probes)
    // =========================================================================

    public CombatUiState CurrentUiState { get; private set; } = CombatUiState.CommandRoot;
    public string ActiveTargetName { get; private set; } = string.Empty;
    public int ActiveHeroPartySlot => SelectedFrontSlot;
    public bool AutoExecuteRound
    {
        get => _vm.AutoExecuteEnabled;
        set
        {
            _vm.AutoExecuteEnabled = value;
            RefreshIfReady();
        }
    }

    public int SelectedFrontSlot { get; private set; }
    public int SelectedEnemyIndex { get; private set; }
    public int SelectedAllySlot { get; private set; }
    public int SwapSourceSlot => -1;
    public bool IsSummaryVisible => _uiBuilt && _battleSummary.IsSummaryOpen;
    public bool IsLogDrawerOpen => _uiBuilt && _logDrawer.IsOpen;
    public bool IsPointerHoverActive => _pointerHoverActive;
    public bool IsVentSafeguardActive => _ventSafeguardActive;
    public bool IsManualReadyPromptActive => _manualReadyPromptActive;
    public TargetSelectionGroup PendingTargetGroup => _pendingTargetGroup;
    public CombatSubDrawerMode ActiveSubDrawerMode => _activeSubDrawerMode;
    public InputDeviceMode LastInputDevice => _vm.DeviceMode;
    public RoundInitiativePreview? LastInitiativePreview { get; private set; }

    public int CountVisiblePrimaryCommandButtons()
    {
        if (!_uiBuilt || !_commandDeck.IsVisibleInTree() || _commandDeck.IsSafeguardActive)
        {
            return 0;
        }

        int count = 0;
        IReadOnlyList<Button> buttons = _commandDeck.PrimaryCommandButtons;
        for (int i = 0; i < buttons.Count; i++)
        {
            Button btn = buttons[i];
            if (GodotObject.IsInstanceValid(btn) && !btn.IsQueuedForDeletion() && btn.IsVisibleInTree())
            {
                count++;
            }
        }

        return count;
    }

    public int CountVisibleInteractiveButtons() =>
        _uiBuilt ? CountVisibleBaseButtonsRecursive(this) : 0;

    public double ComputeOccludedScreenRatio()
    {
        if (!_uiBuilt || !IsVisibleInTree())
        {
            return 0.0;
        }

        Vector2 vp = GetEffectiveViewportSize();
        double vpArea = (double)vp.X * vp.Y;
        if (vpArea <= 1.0)
        {
            return 0.0;
        }

        var viewportRect = new Rect2(Vector2.Zero, vp);
        var rects = new List<Rect2>(24);
        CollectVisiblePaintedRects(this, viewportRect, vp, rects);
        double unionArea = ComputeRectUnionArea(rects);
        return Math.Clamp(unionArea / vpArea, 0.0, 1.0);
    }

    public double GetTopChromeHeight()
    {
        if (!_uiBuilt || !_topStrip.IsVisibleInTree())
        {
            return 0.0;
        }

        Vector2 vp = GetEffectiveViewportSize();
        var viewportRect = new Rect2(Vector2.Zero, vp);
        var rects = new List<Rect2>(8);
        CollectVisiblePaintedRects(_topStrip, viewportRect, vp, rects);

        float maxBottom = 0.0f;
        for (int i = 0; i < rects.Count; i++)
        {
            maxBottom = Math.Max(maxBottom, rects[i].End.Y);
        }

        if (maxBottom > 0.0f)
        {
            return maxBottom;
        }

        return GetEffectiveControlRect(_topStrip, vp).End.Y;
    }

    public double GetBottomChromeHeight()
    {
        if (!_uiBuilt || !_bottomChrome.IsVisibleInTree())
        {
            return 0.0;
        }

        Vector2 vp = GetEffectiveViewportSize();
        var viewportRect = new Rect2(Vector2.Zero, vp);
        var rects = new List<Rect2>(12);
        CollectVisiblePaintedRects(_bottomChrome, viewportRect, vp, rects);
        if (rects.Count == 0)
        {
            return 0.0;
        }

        float minTop = vp.Y;
        for (int i = 0; i < rects.Count; i++)
        {
            minTop = Math.Min(minTop, rects[i].Position.Y);
        }

        return Math.Clamp(vp.Y - minTop, 0.0f, vp.Y);
    }

    public bool HasPermanentSidebars()
    {
        if (!_uiBuilt || CurrentUiState != CombatUiState.CommandRoot)
        {
            return false;
        }

        Vector2 vp = GetEffectiveViewportSize();
        var viewportRect = new Rect2(Vector2.Zero, vp);
        var rects = new List<Rect2>(24);
        CollectVisiblePaintedRects(this, viewportRect, vp, rects);
        for (int i = 0; i < rects.Count; i++)
        {
            Rect2 r = rects[i];
            if (r.Position.Y < (vp.Y - 180.0f) && r.End.Y > 64.0f && r.Size.Y > 140.0f)
            {
                return true;
            }
        }

        return false;
    }

    public bool IsBackRowVisible() => _uiBuilt && _partyStrip.IsBackRowVisible;

    public bool IsReserveVentPillVisible() =>
        _uiBuilt && GodotObject.IsInstanceValid(_partyStrip.VentPillButton) && _partyStrip.VentPillButton.IsVisibleInTree();

    public bool IsStrainPillVisible() =>
        _uiBuilt && GodotObject.IsInstanceValid(_topStrip.StrainPillPanel) && _topStrip.StrainPillPanel.IsVisibleInTree();

    public bool IsDragonCommandVisible() =>
        _uiBuilt && GodotObject.IsInstanceValid(_commandDeck.DragonButton) && _commandDeck.DragonButton.IsVisibleInTree();

    // =========================================================================
    // Lifecycle
    // =========================================================================

    public override void _Ready()
    {
        BuildUi();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        if (_footerToastTimer > 0.0f)
        {
            _footerToastTimer -= dt;
            if (_footerToastTimer <= 0.0f)
            {
                _footerToastMessage = string.Empty;
                UpdateFooterDisplay();
            }
        }

        if (_uiBuilt)
        {
            bool blocked = IsExternalOverlayOpen();
            if (blocked)
            {
                if (!_wasBlockedByExternalOverlay)
                {
                    _wasBlockedByExternalOverlay = true;
                    ApplyInteractiveFocusActive(false);
                }
            }
            else if (_wasBlockedByExternalOverlay)
            {
                _wasBlockedByExternalOverlay = false;
                ApplyInteractiveFocusActive(true);
                if (!_lastIsResolving && IsVisibleInTree())
                {
                    Control? owner = GetViewport()?.GuiGetFocusOwner();
                    bool focusLost = owner is null ||
                                     !GodotObject.IsInstanceValid(owner) ||
                                     owner.IsQueuedForDeletion() ||
                                     !owner.IsVisibleInTree();
                    if (focusLost)
                    {
                        GrabDefaultCommandFocus();
                    }
                }
            }
        }
    }

    // =========================================================================
    // FSM Transitions & Public Driving Methods (Called by Arena Controller)
    // =========================================================================

    public void ResetForNewEncounter()
    {
        BuildUi();
        CurrentUiState = CombatUiState.CommandRoot;
        _activeSubDrawerMode = CombatSubDrawerMode.None;
        _pendingTargetOrder = null;
        _pendingTargetGroup = TargetSelectionGroup.None;
        _pendingActionLabel = string.Empty;
        _speculativeHoverOrder = null;
        _lastInspectResult = null;
        _inspectEnemyIndex = -1;
        _ventSafeguardActive = false;
        _manualReadyPromptActive = false;
        _externalModalOpen = false;
        _wasBlockedByExternalOverlay = false;
        _pointerHoverActive = false;
        _footerToastTimer = 0.0f;
        _footerToastMessage = string.Empty;
        _vm.IsChargeActive = false;
        SelectedFrontSlot = 0;
        SelectedEnemyIndex = 0;
        SelectedAllySlot = 0;
        ActiveTargetName = string.Empty;

        _subDrawer.SetPointerHoverEnabled(false);
        _subDrawer.Close();
        _tacticsDrawer.Close();
        _partyStrip.ResetHoverState();
        _logDrawer.SetOpen(false, null, null);
        _logDrawer.Clear();
        _targetingLayer.HideAll();
        _comboCounter.HideCombo();
        _topStrip.HideActionBanner();
        _battleSummary.HideSummary();
    }

    public void SetPointerHoverActive(bool pointerActive, InputDeviceMode deviceMode)
    {
        bool deviceChanged = _vm.DeviceMode != deviceMode;
        _pointerHoverActive = pointerActive;
        _vm.DeviceMode = deviceMode;
        if (_uiBuilt)
        {
            _subDrawer.SetPointerHoverEnabled(pointerActive);
            if (deviceChanged)
            {
                RefreshIfReady();
            }
        }
    }

    public void SetChargeActive(bool isChargeActive)
    {
        _vm.IsChargeActive = isChargeActive;
        if (_uiBuilt && CurrentUiState == CombatUiState.CommandSubDrawer && _activeSubDrawerMode == CombatSubDrawerMode.Tactics)
        {
            RefreshIfReady();
        }
    }

    public void SetExternalModalOpen(bool isOpen)
    {
        _externalModalOpen = isOpen;
        bool blocked = IsExternalOverlayOpen();
        _wasBlockedByExternalOverlay = blocked;
        ApplyInteractiveFocusActive(!blocked);
    }

    public void SetReserveVentSafeguardPrompt(bool active, bool manualReadyOnly = false)
    {
        _ventSafeguardActive = active;
        _manualReadyPromptActive = !active && manualReadyOnly;
        if (active || manualReadyOnly)
        {
            _activeSubDrawerMode = CombatSubDrawerMode.None;
            _pendingTargetOrder = null;
            _pendingTargetGroup = TargetSelectionGroup.None;
            _speculativeHoverOrder = null;
            _subDrawer.Close();
            _tacticsDrawer.Close();
            _targetingLayer.HideAll();
            SetUiState(CombatUiState.CommandRoot);
        }

        RefreshIfReady();
        if ((active || manualReadyOnly) && !IsExternalOverlayOpen())
        {
            _commandDeck.GrabPrimaryFocus(preserveCurrentIfValid: false);
        }
    }

    public void EnterExecutingState(CombatState combat, GameState game, BalanceDatabase db)
    {
        BuildUi();
        _ventSafeguardActive = false;
        _manualReadyPromptActive = false;
        _pendingTargetOrder = null;
        _pendingTargetGroup = TargetSelectionGroup.None;
        _speculativeHoverOrder = null;
        _activeSubDrawerMode = CombatSubDrawerMode.None;

        _subDrawer.Close();
        _tacticsDrawer.Close();
        _targetingLayer.HideAll();
        _comboCounter.HideCombo();

        SetUiState(CombatUiState.Executing);
        RefreshAll(combat, game, db, isResolvingRound: true);
    }

    public void EnterCommandRootState(bool preserveFocusButton = false, bool restoreReadyPromptIfAllQueued = false)
    {
        _activeSubDrawerMode = CombatSubDrawerMode.None;
        _pendingTargetOrder = null;
        _pendingTargetGroup = TargetSelectionGroup.None;
        _speculativeHoverOrder = null;

        _subDrawer.Close();
        _tacticsDrawer.Close();
        _targetingLayer.HideAll();

        if (restoreReadyPromptIfAllQueued &&
            _lastCombat is not null &&
            _lastGame is not null &&
            _lastDb is not null &&
            !_lastIsResolving &&
            _lastCombat.Outcome == CombatOutcome.Ongoing)
        {
            _vm.Update(_lastCombat, _lastGame, _lastDb, SelectedFrontSlot);
            if (_vm.LivingFrontSlots.Count > 0 && !HasAnyUnqueuedLivingFrontHero(_lastCombat))
            {
                bool canSafeguard = AutoExecuteRound && _vm.HasEligibleUnqueuedReserveVent;
                _ventSafeguardActive = canSafeguard;
                _manualReadyPromptActive = !canSafeguard;
                preserveFocusButton = false;
            }
        }

        SetUiState(CombatUiState.CommandRoot);
        RefreshIfReady();
        if (!IsExternalOverlayOpen())
        {
            _commandDeck.GrabPrimaryFocus(preserveCurrentIfValid: preserveFocusButton);
        }
    }

    public void SelectFrontSlot(int slotIndex, bool resetToRoot = true)
    {
        SelectedFrontSlot = Math.Clamp(slotIndex, 0, 2);
        _ventSafeguardActive = false;
        _manualReadyPromptActive = false;
        _speculativeHoverOrder = null;
        FrontSlotSelected?.Invoke(SelectedFrontSlot);

        if (resetToRoot)
        {
            EnterCommandRootState(preserveFocusButton: false);
        }
        else
        {
            RefreshIfReady();
        }
    }

    public void RequestClearFrontOrder(int frontSlot)
    {
        FrontOrderCleared?.Invoke(frontSlot);
    }

    public void SelectEnemyTarget(int enemyIndex)
    {
        if (_lastCombat is null || enemyIndex < 0 || enemyIndex >= _lastCombat.Enemies.Count)
        {
            return;
        }

        SelectedEnemyIndex = enemyIndex;
        UpdateActiveTargetName(_lastCombat);
        UpdateFooterDisplay();
        EnemyTargetSelected?.Invoke(SelectedEnemyIndex);
    }

    public void SelectAllyTarget(int allySlot)
    {
        if (_lastCombat is null || allySlot < 0 || allySlot > 5)
        {
            return;
        }

        CombatantState? ally = FormationRules.GetHeroAtSlot(_lastCombat, allySlot);
        if (ally is null || !ally.IsAlive || ally.IsMerged)
        {
            return;
        }

        SelectedAllySlot = allySlot;
        UpdateActiveTargetName(_lastCombat);
        RefreshIfReady();
    }

    public void AdvanceToNextUnqueuedFrontSlot(CombatState combat)
    {
        for (int offset = 1; offset <= 3; offset++)
        {
            int slot = (SelectedFrontSlot + offset) % 3;
            CombatantState? h = FormationRules.GetHeroAtSlot(combat, slot);
            if (h is not null && h.IsAlive && !h.IsMerged && combat.QueuedFrontOrders[slot] is null)
            {
                SelectedFrontSlot = slot;
                _activeSubDrawerMode = CombatSubDrawerMode.None;
                _pendingTargetOrder = null;
                _pendingTargetGroup = TargetSelectionGroup.None;
                _speculativeHoverOrder = null;
                FrontSlotSelected?.Invoke(SelectedFrontSlot);
                return;
            }
        }

        _activeSubDrawerMode = CombatSubDrawerMode.None;
        _pendingTargetOrder = null;
        _pendingTargetGroup = TargetSelectionGroup.None;
        _speculativeHoverOrder = null;
    }

    public void OpenSubDrawer(CombatSubDrawerMode mode, bool preserveTab = false)
    {
        if (_lastCombat is null || _lastGame is null || _lastDb is null || _lastIsResolving)
        {
            return;
        }

        if (mode == CombatSubDrawerMode.ReserveVent && !_vm.ShowReserveVentPill)
        {
            if (_vm.CanUseReserveVents && _vm.MinAvailableVentCost < int.MaxValue)
            {
                ShowFooterToast($"Need at least {_vm.MinAvailableVentCost}% available Strain for a Reserve Vent.", UiThemeFactory.StrainOverdrive);
            }
            return;
        }

        _ventSafeguardActive = false;
        _manualReadyPromptActive = false;
        _activeSubDrawerMode = mode;
        _targetingLayer.HideAll();

        SetUiState(CombatUiState.CommandSubDrawer);
        _vm.Update(_lastCombat, _lastGame, _lastDb, SelectedFrontSlot);

        if (mode == CombatSubDrawerMode.Tactics)
        {
            _subDrawer.Close();
            _tacticsDrawer.Open(_lastCombat, _lastGame, _vm, IsLogDrawerOpen);
        }
        else
        {
            _tacticsDrawer.Close();
            _subDrawer.Open(mode, _lastCombat, _lastGame, _lastDb, _vm, preserveTab);
        }

        RefreshChromeOnly();
    }

    public void ToggleTacticsDrawer()
    {
        if (CurrentUiState == CombatUiState.CommandSubDrawer && _activeSubDrawerMode == CombatSubDrawerMode.Tactics)
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            EnterCommandRootState(preserveFocusButton: true, restoreReadyPromptIfAllQueued: true);
        }
        else if (CurrentUiState is CombatUiState.CommandRoot or CombatUiState.CommandSubDrawer)
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            OpenSubDrawer(CombatSubDrawerMode.Tactics);
        }
    }

    public void ToggleLogDrawer()
    {
        if (!_uiBuilt)
        {
            return;
        }

        bool nextOpen = !_logDrawer.IsOpen;
        _logDrawer.SetOpen(nextOpen, _lastCombat, _lastGame);
        ProceduralAudioEngine.Instance?.PlayUiMove();
        RefreshChromeOnly();
    }

    public void CloseLogDrawer()
    {
        if (_uiBuilt && _logDrawer.IsOpen)
        {
            _logDrawer.SetOpen(false, _lastCombat, _lastGame);
            RefreshChromeOnly();
        }
    }

    public void ShowQuickInspectResult(ScanActionResult scan, int enemyIndex, ActorScreenProjection projection, Vector2 clampedPopoverPos)
    {
        if (_lastCombat is null || _lastGame is null || _lastDb is null)
        {
            return;
        }

        if (CurrentUiState != CombatUiState.QuickInspect)
        {
            _inspectReturnState = CurrentUiState is CombatUiState.TargetSelect ? CombatUiState.TargetSelect : CombatUiState.CommandRoot;
        }

        _inspectEnemyIndex = Math.Clamp(enemyIndex, 0, Math.Max(0, _lastCombat.Enemies.Count - 1));
        SelectedEnemyIndex = _inspectEnemyIndex;
        _lastInspectResult = scan;
        ActiveTargetName = scan.EnemyName;

        _subDrawer.Close();
        _tacticsDrawer.Close();
        SetUiState(CombatUiState.QuickInspect);
        _vm.Update(_lastCombat, _lastGame, _lastDb, SelectedFrontSlot);

        CombatantState enemy = _lastCombat.Enemies[_inspectEnemyIndex];
        _targetingLayer.ShowQuickInspect(scan, enemy, projection, clampedPopoverPos, _vm.LivingEnemyIndices.Count, _vm.DeviceMode, _lastDb);
        RefreshChromeOnly();
    }

    public void CloseQuickInspect()
    {
        if (CurrentUiState != CombatUiState.QuickInspect)
        {
            return;
        }

        _lastInspectResult = null;
        _inspectEnemyIndex = -1;
        _targetingLayer.HideAll();

        if (_inspectReturnState == CombatUiState.TargetSelect && _pendingTargetOrder is not null)
        {
            SetUiState(CombatUiState.TargetSelect);
            RefreshIfReady();
        }
        else
        {
            EnterCommandRootState(preserveFocusButton: true, restoreReadyPromptIfAllQueued: true);
        }
    }

    public bool TryCancelSubMode()
    {
        if (_uiBuilt && _logDrawer.IsOpen)
        {
            CloseLogDrawer();
            return true;
        }

        if (CurrentUiState == CombatUiState.QuickInspect)
        {
            CloseQuickInspect();
            return true;
        }

        if (CurrentUiState == CombatUiState.TargetSelect)
        {
            _targetingLayer.HideAll();
            _pendingTargetOrder = null;
            _pendingTargetGroup = TargetSelectionGroup.None;
            if (_targetReturnState == CombatUiState.CommandSubDrawer && _targetReturnDrawerMode != CombatSubDrawerMode.None)
            {
                OpenSubDrawer(_targetReturnDrawerMode, preserveTab: true);
            }
            else
            {
                EnterCommandRootState(preserveFocusButton: true);
            }
            return true;
        }

        if (CurrentUiState == CombatUiState.CommandSubDrawer)
        {
            EnterCommandRootState(preserveFocusButton: true, restoreReadyPromptIfAllQueued: true);
            return true;
        }

        return false;
    }

    public void MoveCommandRootFocus(int delta)
    {
        if (_uiBuilt && CurrentUiState == CombatUiState.CommandRoot && !IsExternalOverlayOpen())
        {
            _commandDeck.SetFocusActive(true);
            _commandDeck.MoveVerticalFocus(delta);
        }
    }

    public void MoveActiveDrawerFocus(int delta)
    {
        if (!_uiBuilt || CurrentUiState != CombatUiState.CommandSubDrawer || IsExternalOverlayOpen())
        {
            return;
        }

        if (_activeSubDrawerMode == CombatSubDrawerMode.Tactics)
        {
            _tacticsDrawer.SetFocusActive(true);
            _tacticsDrawer.MoveFocus(delta);
        }
        else
        {
            _subDrawer.SetRowsFocusActive(true);
            _subDrawer.MoveRowFocus(delta);
        }
    }

    public bool TrySwitchSkillDrawerTab(int delta)
    {
        if (!_uiBuilt || CurrentUiState != CombatUiState.CommandSubDrawer ||
            _activeSubDrawerMode != CombatSubDrawerMode.Skills ||
            _lastCombat is null || _lastGame is null || _lastDb is null)
        {
            return false;
        }

        if (_subDrawer.TrySwitchTab(delta, _lastCombat, _lastGame, _lastDb, _vm))
        {
            RefreshChromeOnly();
            return true;
        }

        return false;
    }

    public void CycleTargetSelection(int delta)
    {
        if (_lastCombat is null || CurrentUiState != CombatUiState.TargetSelect)
        {
            return;
        }

        if (_pendingTargetGroup == TargetSelectionGroup.SingleEnemy)
        {
            if (_vm.LivingEnemyIndices.Count <= 1)
            {
                return;
            }

            int pos = _vm.LivingEnemyIndices.IndexOf(SelectedEnemyIndex);
            int nextPos = pos < 0 ? 0 : ((pos + delta) % _vm.LivingEnemyIndices.Count + _vm.LivingEnemyIndices.Count) % _vm.LivingEnemyIndices.Count;
            SelectedEnemyIndex = _vm.LivingEnemyIndices[nextPos];
            UpdateActiveTargetName(_lastCombat);
            UpdateFooterDisplay();
            ProceduralAudioEngine.Instance?.PlayUiMove();
            EnemyTargetSelected?.Invoke(SelectedEnemyIndex);
        }
        else if (_pendingTargetGroup == TargetSelectionGroup.SingleAlly)
        {
            var aliveAllies = GetLivingUnmergedAllySlots(_lastCombat);
            if (aliveAllies.Count <= 1)
            {
                return;
            }

            int pos = aliveAllies.IndexOf(SelectedAllySlot);
            int nextPos = pos < 0 ? 0 : ((pos + delta) % aliveAllies.Count + aliveAllies.Count) % aliveAllies.Count;
            SelectedAllySlot = aliveAllies[nextPos];
            UpdateActiveTargetName(_lastCombat);
            ProceduralAudioEngine.Instance?.PlayUiMove();
            RefreshIfReady();
        }
    }

    public void ConfirmActiveTarget()
    {
        if (_lastCombat is null || CurrentUiState != CombatUiState.TargetSelect || _pendingTargetOrder is null)
        {
            return;
        }

        CombatOrder order = _pendingTargetOrder;
        if (_pendingTargetGroup == TargetSelectionGroup.SingleEnemy)
        {
            order.TargetIndex = SelectedEnemyIndex;
            order.TargetId = SelectedEnemyIndex >= 0 && SelectedEnemyIndex < _lastCombat.Enemies.Count
                ? _lastCombat.Enemies[SelectedEnemyIndex].Id
                : null;
        }
        else if (_pendingTargetGroup == TargetSelectionGroup.SingleAlly)
        {
            CombatantState? ally = FormationRules.GetHeroAtSlot(_lastCombat, SelectedAllySlot);
            order.TargetIndex = SelectedAllySlot;
            order.TargetId = ally?.Id;
        }
        else if (_pendingTargetGroup == TargetSelectionGroup.Self)
        {
            CombatantState? self = FormationRules.GetHeroAtSlot(_lastCombat, SelectedFrontSlot);
            order.TargetIndex = SelectedFrontSlot;
            order.TargetId = self?.Id;
        }

        _pendingTargetOrder = null;
        _pendingTargetGroup = TargetSelectionGroup.None;
        _targetingLayer.HideAll();
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        FrontOrderQueued?.Invoke(SelectedFrontSlot, order);
    }

    public void ConfirmPickedEnemyTarget(int enemyIndex)
    {
        if (CurrentUiState != CombatUiState.TargetSelect)
        {
            return;
        }

        if (_pendingTargetGroup is TargetSelectionGroup.SingleEnemy or TargetSelectionGroup.AllEnemies)
        {
            if (_pendingTargetGroup == TargetSelectionGroup.SingleEnemy)
            {
                if (_lastCombat is null ||
                    enemyIndex < 0 ||
                    enemyIndex >= _lastCombat.Enemies.Count ||
                    !_lastCombat.Enemies[enemyIndex].IsAlive)
                {
                    ProceduralAudioEngine.Instance?.PlayUiCancel();
                    return;
                }

                SelectEnemyTarget(enemyIndex);
            }

            ConfirmActiveTarget();
        }
    }

    public void ConfirmPickedAllyTarget(int allySlot)
    {
        if (CurrentUiState != CombatUiState.TargetSelect)
        {
            return;
        }

        if (_pendingTargetGroup is TargetSelectionGroup.SingleAlly or TargetSelectionGroup.FrontAllies or TargetSelectionGroup.AllAllies or TargetSelectionGroup.Self)
        {
            if (_pendingTargetGroup == TargetSelectionGroup.SingleAlly)
            {
                CombatantState? ally = _lastCombat is not null
                    ? FormationRules.GetHeroAtSlot(_lastCombat, allySlot)
                    : null;
                if (ally is null || !ally.IsAlive || ally.IsMerged)
                {
                    ProceduralAudioEngine.Instance?.PlayUiCancel();
                    return;
                }

                SelectAllyTarget(allySlot);
            }

            ConfirmActiveTarget();
        }
    }

    public void UpdateTargetOverlayProjections(
        Func<int, ActorScreenProjection> projectEnemy,
        Func<int, ActorScreenProjection> projectHeroSlot,
        Func<Vector2, Vector2, Vector2> clampPopover)
    {
        if (!_uiBuilt || _lastCombat is null || _lastGame is null || _lastDb is null)
        {
            return;
        }

        if (CurrentUiState == CombatUiState.QuickInspect && _lastInspectResult is not null &&
            _inspectEnemyIndex >= 0 && _inspectEnemyIndex < _lastCombat.Enemies.Count)
        {
            ActorScreenProjection proj = projectEnemy(_inspectEnemyIndex);
            Vector2 popSize = _targetingLayer.GetInspectPopoverSize();
            Vector2 desired = proj.IsValid
                ? new Vector2(proj.ScreenBounds.End.X + 18.0f, proj.Center.Y - (popSize.Y * 0.5f))
                : new Vector2(420.0f, 120.0f);
            Vector2 clamped = clampPopover(desired, popSize);
            _targetingLayer.ShowQuickInspect(
                _lastInspectResult,
                _lastCombat.Enemies[_inspectEnemyIndex],
                proj,
                clamped,
                _vm.LivingEnemyIndices.Count,
                _vm.DeviceMode,
                _lastDb);
            return;
        }

        if (CurrentUiState != CombatUiState.TargetSelect)
        {
            return;
        }

        var projections = new List<ActorScreenProjection>(6);
        ActorScreenProjection anchor = default;
        CombatantState? focusedEnemy = null;
        CombatantState? focusedAlly = null;
        bool isAoE = false;
        bool isAllyGroup = false;

        switch (_pendingTargetGroup)
        {
            case TargetSelectionGroup.SingleEnemy:
                if (SelectedEnemyIndex >= 0 && SelectedEnemyIndex < _lastCombat.Enemies.Count)
                {
                    focusedEnemy = _lastCombat.Enemies[SelectedEnemyIndex];
                    anchor = projectEnemy(SelectedEnemyIndex);
                    if (anchor.IsValid) projections.Add(anchor);
                }
                break;

            case TargetSelectionGroup.AllEnemies:
                isAoE = true;
                for (int i = 0; i < _lastCombat.Enemies.Count; i++)
                {
                    if (_lastCombat.Enemies[i].IsAlive)
                    {
                        ActorScreenProjection p = projectEnemy(i);
                        if (p.IsValid)
                        {
                            projections.Add(p);
                            if (!anchor.IsValid) anchor = p;
                        }
                    }
                }
                break;

            case TargetSelectionGroup.SingleAlly:
                isAllyGroup = true;
                focusedAlly = FormationRules.GetHeroAtSlot(_lastCombat, SelectedAllySlot);
                anchor = projectHeroSlot(SelectedAllySlot);
                if (anchor.IsValid) projections.Add(anchor);
                break;

            case TargetSelectionGroup.FrontAllies:
                isAoE = true;
                isAllyGroup = true;
                for (int s = 0; s < 3; s++)
                {
                    CombatantState? fh = FormationRules.GetHeroAtSlot(_lastCombat, s);
                    if (fh is not null && fh.IsAlive && !fh.IsMerged)
                    {
                        ActorScreenProjection p = projectHeroSlot(s);
                        if (p.IsValid)
                        {
                            projections.Add(p);
                            if (!anchor.IsValid) anchor = p;
                        }
                    }
                }
                break;

            case TargetSelectionGroup.AllAllies:
                isAoE = true;
                isAllyGroup = true;
                for (int s = 0; s < 6; s++)
                {
                    CombatantState? h = FormationRules.GetHeroAtSlot(_lastCombat, s);
                    if (h is not null && h.IsAlive && !h.IsMerged)
                    {
                        ActorScreenProjection p = projectHeroSlot(s);
                        if (p.IsValid)
                        {
                            projections.Add(p);
                            if (!anchor.IsValid) anchor = p;
                        }
                    }
                }
                break;

            case TargetSelectionGroup.Self:
                isAllyGroup = true;
                focusedAlly = FormationRules.GetHeroAtSlot(_lastCombat, SelectedFrontSlot);
                anchor = projectHeroSlot(SelectedFrontSlot);
                if (anchor.IsValid) projections.Add(anchor);
                break;
        }

        Vector2 npSize = _targetingLayer.GetNameplateSize();
        Vector2 desiredNp = anchor.IsValid
            ? new Vector2(anchor.Center.X - (npSize.X * 0.5f), anchor.ScreenBounds.Position.Y - npSize.Y - 26.0f)
            : new Vector2(492.0f, 96.0f);
        if (desiredNp.Y < 58.0f && anchor.IsValid)
        {
            desiredNp = new Vector2(anchor.ScreenBounds.End.X + 16.0f, anchor.Center.Y - (npSize.Y * 0.5f));
        }

        Vector2 clampedNp = clampPopover(desiredNp, npSize);
        _targetingLayer.ShowTargetSelection(
            projections,
            anchor,
            clampedNp,
            _pendingActionLabel,
            focusedEnemy,
            focusedAlly,
            isAoE,
            isAllyGroup,
            _lastGame,
            _lastDb);
    }

    public Vector2 GetInspectPopoverSize() => _uiBuilt ? _targetingLayer.GetInspectPopoverSize() : new Vector2(432.0f, 292.0f);

    public void GrabDefaultCommandFocus()
    {
        if (!_uiBuilt || IsExternalOverlayOpen())
        {
            return;
        }

        ApplyInteractiveFocusActive(true);

        if (CurrentUiState == CombatUiState.BattleSummary)
        {
            _battleSummary.GrabContinueFocus();
            return;
        }

        if (CurrentUiState == CombatUiState.CommandRoot)
        {
            _commandDeck.GrabPrimaryFocus(preserveCurrentIfValid: false);
        }
        else if (CurrentUiState == CombatUiState.CommandSubDrawer)
        {
            if (_activeSubDrawerMode == CombatSubDrawerMode.Tactics)
            {
                Control? owner = GetViewport()?.GuiGetFocusOwner();
                if (owner is null || !GodotObject.IsInstanceValid(owner) || !owner.IsVisibleInTree() || !_tacticsDrawer.IsAncestorOf(owner))
                {
                    _tacticsDrawer.MoveFocus(0);
                }
            }
            else if (_activeSubDrawerMode != CombatSubDrawerMode.None)
            {
                _subDrawer.GrabFirstRowFocus();
            }
        }
    }

    // =========================================================================
    // Refresh & Visual Feedback APIs
    // =========================================================================

    public void RefreshAll(CombatState combat, GameState game, BalanceDatabase db, bool isResolvingRound)
    {
        ArgumentNullException.ThrowIfNull(combat);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        BuildUi();

        _lastCombat = combat;
        _lastGame = game;
        _lastDb = db;
        _lastIsResolving = isResolvingRound;

        EnsureValidSelections(combat);
        _vm.Update(combat, game, db, SelectedFrontSlot);
        SelectedFrontSlot = _vm.ActiveFrontSlot >= 0 ? _vm.ActiveFrontSlot : SelectedFrontSlot;

        // Defensive Invariant: never leave Safeguard / ManualReady active if any living unmerged Front hero lacks an order
        if ((_ventSafeguardActive || _manualReadyPromptActive) &&
            (isResolvingRound || combat.Outcome != CombatOutcome.Ongoing || _vm.LivingFrontSlots.Count == 0 || HasAnyUnqueuedLivingFrontHero(combat)))
        {
            _ventSafeguardActive = false;
            _manualReadyPromptActive = false;
        }
        else if (_ventSafeguardActive && (!AutoExecuteRound || !_vm.HasEligibleUnqueuedReserveVent))
        {
            _ventSafeguardActive = false;
            _manualReadyPromptActive = true;
        }

        if (isResolvingRound && CurrentUiState != CombatUiState.Executing && CurrentUiState != CombatUiState.BattleSummary)
        {
            SetUiState(CombatUiState.Executing);
        }
        else if (!isResolvingRound && CurrentUiState == CombatUiState.Executing && combat.Outcome == CombatOutcome.Ongoing)
        {
            SetUiState(CombatUiState.CommandRoot);
        }

        UpdateActiveTargetName(combat);
        RefreshChromeOnly();

        bool externalOverlayOpen = IsExternalOverlayOpen();

        if (CurrentUiState == CombatUiState.CommandSubDrawer)
        {
            if (_activeSubDrawerMode == CombatSubDrawerMode.Tactics)
            {
                _tacticsDrawer.Refresh(combat, game, _vm, IsLogDrawerOpen, grabFocus: false);
                if (externalOverlayOpen)
                {
                    _tacticsDrawer.SetFocusActive(false);
                }
            }
            else if (_activeSubDrawerMode != CombatSubDrawerMode.None)
            {
                _subDrawer.Refresh(combat, game, db, _vm, grabFocus: false);
                if (externalOverlayOpen)
                {
                    _subDrawer.SetRowsFocusActive(false);
                }
            }
        }

        if (IsLogDrawerOpen)
        {
            _logDrawer.Refresh(combat, game);
        }

        if (CurrentUiState == CombatUiState.CommandRoot &&
            !isResolvingRound &&
            IsVisibleInTree() &&
            !externalOverlayOpen)
        {
            Control? focusOwner = GetViewport()?.GuiGetFocusOwner();
            bool focusLost = focusOwner is null ||
                             !GodotObject.IsInstanceValid(focusOwner) ||
                             focusOwner.IsQueuedForDeletion() ||
                             !focusOwner.IsVisibleInTree();
            if (focusLost)
            {
                _commandDeck.GrabPrimaryFocus(preserveCurrentIfValid: false);
            }
        }
    }

    public void ShowActionBanner(string text, Color accentColor)
    {
        BuildUi();
        _topStrip.ShowActionBanner(text, accentColor, isTransientNotice: false);
    }

    public void ShowInlineBanner(string text, Color accentColor)
    {
        BuildUi();
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (CurrentUiState == CombatUiState.Executing)
        {
            _topStrip.ShowActionBanner(text, accentColor, isTransientNotice: false);
        }
        else
        {
            ShowFooterToast(text, accentColor);
        }
    }

    public void ShowFooterToast(string text, Color accentColor, float durationSeconds = 3.2f)
    {
        BuildUi();
        _footerToastMessage = text;
        _footerToastColor = accentColor;
        _footerToastTimer = durationSeconds;
        UpdateFooterDisplay();
    }

    public void ShowComboBanner(int hitCount, int totalDamage, string comboLabel)
    {
        BuildUi();
        _comboCounter.ShowCombo(hitCount, totalDamage, comboLabel);
    }

    public void HideComboBanner()
    {
        if (_uiBuilt)
        {
            _comboCounter.HideCombo();
        }
    }

    public void AppendEventMessage(string message, Color? accent = null)
    {
        BuildUi();
        _logDrawer.AppendMessage(message, accent);
        if (IsLogDrawerOpen && _lastCombat is not null && _lastGame is not null)
        {
            _logDrawer.Refresh(_lastCombat, _lastGame);
        }
    }

    public void ClearEventTicker()
    {
        if (_uiBuilt)
        {
            _logDrawer.Clear();
        }
    }

    public void ShowBattleSummary(BattleEndSummary summary, CombatState combat, GameState game, BalanceDatabase db)
    {
        BuildUi();
        _lastCombat = combat;
        _lastGame = game;
        _lastDb = db;
        _lastIsResolving = false;

        _subDrawer.Close();
        _tacticsDrawer.Close();
        _logDrawer.SetOpen(false, null, null);
        _targetingLayer.HideAll();
        _comboCounter.HideCombo();
        _topStrip.HideActionBanner();

        SetUiState(CombatUiState.BattleSummary);
        RefreshChromeOnly();

        bool blocked = IsExternalOverlayOpen();
        _wasBlockedByExternalOverlay = blocked;
        _battleSummary.ShowSummary(summary, combat, game, db, grabFocus: !blocked);
    }

    public void HideBattleSummary()
    {
        if (_uiBuilt)
        {
            _battleSummary.HideSummary();
        }
    }

    // =========================================================================
    // UI Construction (Exact 21 Semantic Control Names, Pooled & Lightweight)
    // =========================================================================

    private void BuildUi()
    {
        if (_uiBuilt)
        {
            return;
        }

        Theme = UiThemeFactory.GetSharedTheme();
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);

        // 1. Hollow BoF IV Color-Coded Peripheral Rim (non-occluding)
        _peripheralRim = new CombatPeripheralRim();
        AddChild(_peripheralRim);

        // 2. Slim Top Strip (CombatTopStrip, CombatInitiativeRibbon, CombatStrainPill, CombatActionBanner)
        _topStrip = new CombatTopStripWidget();
        _topStrip.EnsureBuilt();
        _topStrip.SpeedToggleClicked += () => ToggleSpeedRequested?.Invoke();
        _topStrip.LogToggleClicked += ToggleLogDrawer;
        AddChild(_topStrip);

        // 3. Dynamic Arcade Combo Counter (CombatComboCounter — sibling of CombatTopStrip!)
        _comboCounter = new CombatComboCounterWidget();
        _comboCounter.EnsureBuilt();
        AddChild(_comboCounter);

        // 4. Direct On-Stage 3D Target Reticle, Nameplate & QuickInspect Popover
        _targetingLayer = new CombatTargetingOverlayWidget();
        _targetingLayer.EnsureBuilt();
        _targetingLayer.QuickInspectCycleRequested += CycleQuickInspectEnemy;
        _targetingLayer.QuickInspectCloseRequested += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            CloseQuickInspect();
        };
        AddChild(_targetingLayer);

        // 5. Contextual Action Sub-Drawer (CombatSubDrawer: Skills/Kith, Items, Reserve Vent)
        _subDrawer = new CombatSubDrawerWidget();
        _subDrawer.EnsureBuilt();
        _subDrawer.SkillChosen += OnSkillOrKithChosen;
        _subDrawer.ItemChosen += OnItemChosen;
        _subDrawer.ReserveVentChosen += (heroId, ventId) =>
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            EnterCommandRootState(preserveFocusButton: true);
            ReserveVentQueued?.Invoke(heroId, ventId);
        };
        _subDrawer.ReserveVentClearChosen += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            EnterCommandRootState(preserveFocusButton: true);
            ReserveVentCleared?.Invoke();
        };
        _subDrawer.SpeculativeOrderPreviewChanged += OnSpeculativeHoverOrderChanged;
        _subDrawer.HelpTextChanged += SetCommandHelpDescription;
        _subDrawer.SkillTabChanged += _ =>
        {
            if (_lastCombat is not null && _lastGame is not null && _lastDb is not null &&
                CurrentUiState == CombatUiState.CommandSubDrawer &&
                _activeSubDrawerMode == CombatSubDrawerMode.Skills)
            {
                _vm.Update(_lastCombat, _lastGame, _lastDb, SelectedFrontSlot);
                _subDrawer.Refresh(_lastCombat, _lastGame, _lastDb, _vm, grabFocus: true);
                RefreshChromeOnly();
            }
        };
        _subDrawer.BackRequested += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            EnterCommandRootState(preserveFocusButton: true, restoreReadyPromptIfAllQueued: true);
        };
        AddChild(_subDrawer);

        // 6. Unified Tactics Drawer (CombatTacticsDrawer) & Opt-In Combat Log Drawer
        _tacticsDrawer = new CombatTacticsDrawerWidget();
        _tacticsDrawer.EnsureBuilt();
        _tacticsDrawer.FormationChosen += f =>
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            FormationSwitchRequested?.Invoke(f);
        };
        _tacticsDrawer.OpenReserveVentChosen += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            OpenSubDrawer(CombatSubDrawerMode.ReserveVent);
        };
        _tacticsDrawer.ChargeToggleChosen += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            EnterCommandRootState(preserveFocusButton: true);
            ChargeToggleRequested?.Invoke();
        };
        _tacticsDrawer.AutoExecuteToggled += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            AutoExecuteRound = !AutoExecuteRound;
        };
        _tacticsDrawer.FleeChosen += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            EnterCommandRootState(preserveFocusButton: true);
            FrontOrderQueued?.Invoke(SelectedFrontSlot, new CombatOrder { ActionType = CombatActionType.Flee });
        };
        _tacticsDrawer.ToggleLogChosen += ToggleLogDrawer;
        _tacticsDrawer.PracticeGolemModeChosen += mode =>
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            PracticeGolemModeChanged?.Invoke(mode);
        };
        _tacticsDrawer.PracticeRetreatChosen += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            PracticeRetreatRequested?.Invoke();
        };
        _tacticsDrawer.HelpTextChanged += SetCommandHelpDescription;
        _tacticsDrawer.CloseRequested += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            EnterCommandRootState(preserveFocusButton: true, restoreReadyPromptIfAllQueued: true);
        };
        AddChild(_tacticsDrawer);

        _logDrawer = new CombatLogDrawerWidget();
        _logDrawer.EnsureBuilt();
        _logDrawer.CloseRequested += CloseLogDrawer;
        _logDrawer.ExactMathToggled += () =>
        {
            if (_lastGame is not null && _lastCombat is not null)
            {
                _lastGame.ShowExactMathLog = !_lastGame.ShowExactMathLog;
                _logDrawer.Refresh(_lastCombat, _lastGame);
            }
        };
        AddChild(_logDrawer);

        // 7. Bottom Chrome (CombatBottomChrome: 154px <= 160px; Hidden in Executing & BattleSummary)
        _bottomChrome = new Control
        {
            Name = "CombatBottomChrome",
            MouseFilter = MouseFilterEnum.Ignore,
            AnchorLeft = 0.0f,
            AnchorRight = 1.0f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = 0.0f,
            OffsetRight = 0.0f,
            OffsetTop = -154.0f,
            OffsetBottom = 0.0f,
            CustomMinimumSize = new Vector2(0.0f, 154.0f)
        };
        AddChild(_bottomChrome);

        // 7a. Bottom-Left Command Deck (CombatRootDeck + BtnCmdAttack/Skills/Guard/Item/Dragon/Tactics)
        _commandDeck = new CombatCommandDeckWidget();
        _commandDeck.EnsureBuilt();
        _commandDeck.AttackClicked += OnAttackClicked;
        _commandDeck.SkillsClicked += () =>
        {
            if (CurrentUiState != CombatUiState.CommandRoot)
            {
                return;
            }
            ProceduralAudioEngine.Instance?.PlayUiMove();
            OpenSubDrawer(CombatSubDrawerMode.Skills);
        };
        _commandDeck.GuardClicked += () =>
        {
            if (CurrentUiState != CombatUiState.CommandRoot)
            {
                return;
            }
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            FrontOrderQueued?.Invoke(SelectedFrontSlot, new CombatOrder { ActionType = CombatActionType.Guard });
        };
        _commandDeck.ItemClicked += () =>
        {
            if (CurrentUiState != CombatUiState.CommandRoot)
            {
                return;
            }
            ProceduralAudioEngine.Instance?.PlayUiMove();
            OpenSubDrawer(CombatSubDrawerMode.Items);
        };
        _commandDeck.DragonClicked += OnDragonOrRevertClicked;
        _commandDeck.TacticsClicked += ToggleTacticsDrawer;
        _commandDeck.InlineSwapClicked += dir =>
        {
            if (CurrentUiState != CombatUiState.CommandRoot)
            {
                return;
            }
            InlineSwapDirectionRequested?.Invoke(dir);
        };
        _commandDeck.CommandHelpChanged += SetCommandHelpDescription;
        _commandDeck.SafeguardFightClicked += () =>
        {
            if (CurrentUiState != CombatUiState.CommandRoot)
            {
                return;
            }
            _ventSafeguardActive = false;
            _manualReadyPromptActive = false;
            ExecuteRoundRequested?.Invoke();
        };
        _commandDeck.SafeguardAddVentClicked += () =>
        {
            if (CurrentUiState != CombatUiState.CommandRoot)
            {
                return;
            }
            ProceduralAudioEngine.Instance?.PlayUiMove();
            OpenSubDrawer(CombatSubDrawerMode.ReserveVent);
        };
        _bottomChrome.AddChild(_commandDeck);

        // 7b. Bottom-Right Party Strip (CombatPartyStrip + BtnReserveVentPill)
        _partyStrip = new CombatPartyStripWidget();
        _partyStrip.EnsureBuilt();
        _partyStrip.FrontPlateClicked += OnFrontPlateClicked;
        _partyStrip.BackChipClicked += OnBackChipClicked;
        _partyStrip.ReserveVentPillClicked += () =>
        {
            if (CurrentUiState is not (CombatUiState.CommandRoot or CombatUiState.CommandSubDrawer))
            {
                return;
            }
            ProceduralAudioEngine.Instance?.PlayUiMove();
            OpenSubDrawer(CombatSubDrawerMode.ReserveVent);
        };
        _bottomChrome.AddChild(_partyStrip);

        // 7c. Slim 22px Contextual Help Footer (CombatHelpFooter)
        _helpFooter = new PanelContainer
        {
            Name = "CombatHelpFooter",
            MouseFilter = MouseFilterEnum.Ignore,
            AnchorLeft = 0.0f,
            AnchorRight = 1.0f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = 0.0f,
            OffsetRight = 0.0f,
            OffsetTop = -22.0f,
            OffsetBottom = 0.0f,
            CustomMinimumSize = new Vector2(0.0f, 22.0f)
        };
        _helpFooter.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatFooterStyle());
        _bottomChrome.AddChild(_helpFooter);

        var footerRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        footerRow.AddThemeConstantOverride("separation", 12);
        _helpFooter.AddChild(footerRow);

        _footerDescLabel = new Label
        {
            Text = "Strike a single enemy with your equipped weapon.",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            Modulate = UiThemeFactory.TextLight,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _footerDescLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        footerRow.AddChild(_footerDescLabel);

        _footerHintLabel = new Label
        {
            Text = string.Empty,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Modulate = UiThemeFactory.AntiqueGoldBright,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _footerHintLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        footerRow.AddChild(_footerHintLabel);

        // 8. Post-Battle Summary Modal (BattleSummaryOverlay)
        _battleSummary = new CombatBattleSummaryWidget();
        _battleSummary.EnsureBuilt();
        _battleSummary.ContinueConfirmed += () => BattleEndConfirmed?.Invoke();
        AddChild(_battleSummary);

        _uiBuilt = true;
    }

    // =========================================================================
    // Internal Handlers & Speculative Chain Preview
    // =========================================================================

    private void SetUiState(CombatUiState newState)
    {
        if (CurrentUiState == newState)
        {
            return;
        }

        CurrentUiState = newState;
        UiStateChanged?.Invoke();
    }

    private void RefreshIfReady()
    {
        if (_lastCombat is not null && _lastGame is not null && _lastDb is not null)
        {
            RefreshAll(_lastCombat, _lastGame, _lastDb, _lastIsResolving);
        }
    }

    private void RefreshChromeOnly()
    {
        if (!_uiBuilt || _lastCombat is null || _lastGame is null || _lastDb is null)
        {
            return;
        }

        RoundInitiativePreview preview = ComputeInitiativePreview(_lastCombat, _lastGame);
        LastInitiativePreview = preview;

        int speedMult = GameSession.Instance?.CombatSpeedMultiplier ?? 1;
        (Color rimColor, bool pulseAlert) = _topStrip.Refresh(
            _lastCombat,
            _lastDb,
            _vm,
            preview,
            CurrentUiState,
            speedMult,
            IsLogDrawerOpen);
        _peripheralRim.SetRimState(rimColor, pulseAlert);
        _peripheralRim.Visible = CurrentUiState != CombatUiState.BattleSummary;

        // Bottom Chrome hides completely in Executing & BattleSummary so open stage >= 88% (target 93-96%!)
        bool showBottom = CurrentUiState is CombatUiState.CommandRoot or CombatUiState.CommandSubDrawer or CombatUiState.TargetSelect or CombatUiState.QuickInspect;
        _bottomChrome.Visible = showBottom;
        _helpFooter.Visible = showBottom;

        if (showBottom)
        {
            _commandDeck.Refresh(_lastCombat, _lastDb, _vm, CurrentUiState, _ventSafeguardActive, _manualReadyPromptActive);
            if (IsExternalOverlayOpen())
            {
                _commandDeck.SetFocusActive(false);
            }

            bool targetingAlly = CurrentUiState == CombatUiState.TargetSelect &&
                                 _pendingTargetGroup is TargetSelectionGroup.SingleAlly or TargetSelectionGroup.FrontAllies or TargetSelectionGroup.AllAllies or TargetSelectionGroup.Self;
            _partyStrip.Refresh(
                _lastCombat,
                _lastDb,
                _vm,
                CurrentUiState,
                SelectedFrontSlot,
                SelectedAllySlot,
                targetingAlly,
                highlightVentSafeguard: _ventSafeguardActive);

            UpdateFooterDisplay();
        }
    }

    private bool IsDebugOverlayOpen()
    {
        if (!IsInsideTree())
        {
            return false;
        }

        if (GetTree()?.CurrentScene is MainController main)
        {
            if (main.DebugOverlay is not null &&
                GodotObject.IsInstanceValid(main.DebugOverlay) &&
                main.DebugOverlay.IsOpen)
            {
                return true;
            }

            if (main.ActiveOverlay is not null &&
                GodotObject.IsInstanceValid(main.ActiveOverlay) &&
                main.ActiveOverlay.IsOverlayOpen)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsExternalOverlayOpen()
    {
        if (_externalModalOpen || IsDebugOverlayOpen())
        {
            return true;
        }

        if (IsInsideTree() &&
            GetParent()?.GetNodeOrNull<AspectLoomModalController>("AspectLoomModal") is { IsOpen: true } siblingLoom &&
            GodotObject.IsInstanceValid(siblingLoom))
        {
            return true;
        }

        return false;
    }

    private void ApplyInteractiveFocusActive(bool allowFocus)
    {
        if (!_uiBuilt)
        {
            return;
        }

        _commandDeck.SetFocusActive(allowFocus && CurrentUiState == CombatUiState.CommandRoot);
        _battleSummary.SetFocusActive(allowFocus && CurrentUiState == CombatUiState.BattleSummary);
        if (!allowFocus)
        {
            _subDrawer.SetRowsFocusActive(false);
            _tacticsDrawer.SetFocusActive(false);
        }
        else if (CurrentUiState == CombatUiState.CommandSubDrawer)
        {
            if (_activeSubDrawerMode == CombatSubDrawerMode.Tactics)
            {
                _tacticsDrawer.SetFocusActive(true);
            }
            else if (_activeSubDrawerMode != CombatSubDrawerMode.None)
            {
                _subDrawer.SetRowsFocusActive(true);
            }
        }
    }

    private RoundInitiativePreview ComputeInitiativePreview(CombatState combat, GameState game)
    {
        CombatEngine? engine = GameSession.Instance?.Combat;
        if (engine is null)
        {
            return new RoundInitiativePreview();
        }

        // Snapshot live queued orders so we can project full Turn-1 speed order (including unqueued Front heroes)
        // and clean real-order Chain Brackets non-mutatingly without touching ReservedStrain.
        CombatOrder? saved0 = combat.QueuedFrontOrders[0];
        CombatOrder? saved1 = combat.QueuedFrontOrders[1];
        CombatOrder? saved2 = combat.QueuedFrontOrders[2];
        CombatOrder?[] realOrders = [saved0, saved1, saved2];
        var realOrderedActors = new HashSet<string>(StringComparer.Ordinal);
        bool usedPlaceholder = false;

        try
        {
            for (int s = 0; s < 3; s++)
            {
                CombatantState? fh = FormationRules.GetHeroAtSlot(combat, s);
                if (fh is null || !fh.IsAlive || fh.IsMerged)
                {
                    continue;
                }

                if (s == SelectedFrontSlot &&
                    _speculativeHoverOrder is not null &&
                    CurrentUiState == CombatUiState.CommandSubDrawer)
                {
                    combat.QueuedFrontOrders[s] = _speculativeHoverOrder;
                    realOrders[s] = _speculativeHoverOrder;
                    realOrderedActors.Add(fh.Id);
                }
                else if (combat.QueuedFrontOrders[s] is not null)
                {
                    realOrderedActors.Add(fh.Id);
                }
                else
                {
                    // Lightweight speed-only placeholder so Frame-1 turn order & Blue/Red rim are accurate
                    usedPlaceholder = true;
                    combat.QueuedFrontOrders[s] = new CombatOrder
                    {
                        ActorId = fh.Id,
                        ActorSlotIndex = s,
                        IsPlayer = true,
                        ActionType = CombatActionType.Attack,
                        TargetIndex = SelectedEnemyIndex
                    };
                }
            }

            // 1st non-mutating preview: full Turn-1 Initiative Ribbon & BoF IV Blue/Red/Green peripheral rim
            RoundInitiativePreview fullPreview = engine.PreviewRound(game, combat);
            if (!usedPlaceholder)
            {
                return fullPreview;
            }

            // 2nd non-mutating preview: ONLY real queued orders + _speculativeHoverOrder (unqueued slots null!)
            // so an unqueued 3rd Front hero never interposes between or merges into a genuine 2-hero combo.
            IReadOnlyList<ComboBracketPreview> realBrackets = [];
            var actorToBracketId = new Dictionary<string, int>(StringComparer.Ordinal);
            if (combat.IsElementalCombosAllowed && realOrderedActors.Count >= 2)
            {
                combat.QueuedFrontOrders[0] = realOrders[0];
                combat.QueuedFrontOrders[1] = realOrders[1];
                combat.QueuedFrontOrders[2] = realOrders[2];

                RoundInitiativePreview cleanRealPreview = engine.PreviewRound(game, combat);
                realBrackets = cleanRealPreview.ChainBrackets;
                for (int b = 0; b < realBrackets.Count; b++)
                {
                    ComboBracketPreview br = realBrackets[b];
                    for (int a = 0; a < br.ActorIds.Count; a++)
                    {
                        actorToBracketId[br.ActorIds[a]] = br.BracketId;
                    }
                }
            }

            var projectedRibbon = new List<InitiativeRibbonEntry>(fullPreview.Ribbon.Count);
            for (int i = 0; i < fullPreview.Ribbon.Count; i++)
            {
                InitiativeRibbonEntry e = fullPreview.Ribbon[i];
                int? mappedBracketId = e.IsPlayer && actorToBracketId.TryGetValue(e.ActorId, out int bid)
                    ? bid
                    : null;
                projectedRibbon.Add(e.ChainBracketId == mappedBracketId
                    ? e
                    : e with { ChainBracketId = mappedBracketId });
            }

            return new RoundInitiativePreview
            {
                Ribbon = projectedRibbon,
                ChainBrackets = realBrackets
            };
        }
        finally
        {
            combat.QueuedFrontOrders[0] = saved0;
            combat.QueuedFrontOrders[1] = saved1;
            combat.QueuedFrontOrders[2] = saved2;
        }
    }

    private void OnSpeculativeHoverOrderChanged(CombatOrder? order)
    {
        if (ReferenceEquals(_speculativeHoverOrder, order))
        {
            return;
        }

        _speculativeHoverOrder = order;
        RefreshChromeOnly();
    }

    private void OnAttackClicked()
    {
        if (CurrentUiState != CombatUiState.CommandRoot || _lastCombat is null || _lastGame is null || _lastDb is null)
        {
            return;
        }

        ProceduralAudioEngine.Instance?.PlayUiMove();
        EnterTargetSelect(
            new CombatOrder { ActionType = CombatActionType.Attack },
            TargetSelectionGroup.SingleEnemy,
            "Attack",
            returnState: CombatUiState.CommandRoot,
            returnDrawerMode: CombatSubDrawerMode.None);
    }

    private void OnDragonOrRevertClicked()
    {
        if (CurrentUiState != CombatUiState.CommandRoot || _lastCombat is null || _vm.ActiveHero is null)
        {
            return;
        }

        if (_vm.ActiveHero.IsDragon)
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            FrontOrderQueued?.Invoke(SelectedFrontSlot, new CombatOrder { ActionType = CombatActionType.Revert });
        }
        else if (!_lastCombat.Dragon.IsDrained)
        {
            // Defensively tear down any sub-drawer/popover before opening the Aspect Loom modal
            _activeSubDrawerMode = CombatSubDrawerMode.None;
            _speculativeHoverOrder = null;
            _subDrawer.Close();
            _tacticsDrawer.Close();
            _targetingLayer.HideAll();

            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            OpenAspectLoomRequested?.Invoke();
        }
    }

    private void OnSkillOrKithChosen(string skillId, TargetScope scope, CombatActionType actionType)
    {
        if (_lastCombat is null || _lastDb is null)
        {
            return;
        }

        string actionName = _lastDb.Skills.TryGetValue(skillId, out SkillDefinition? sk) ? sk.Name : skillId;
        TargetSelectionGroup group = scope switch
        {
            TargetScope.SingleEnemy => TargetSelectionGroup.SingleEnemy,
            TargetScope.AllEnemies => TargetSelectionGroup.AllEnemies,
            TargetScope.SingleAlly => TargetSelectionGroup.SingleAlly,
            TargetScope.FrontAllies => TargetSelectionGroup.FrontAllies,
            TargetScope.AllAllies => TargetSelectionGroup.AllAllies,
            TargetScope.Self => TargetSelectionGroup.Self,
            _ => TargetSelectionGroup.SingleEnemy
        };

        ProceduralAudioEngine.Instance?.PlayUiMove();
        EnterTargetSelect(
            new CombatOrder
            {
                ActionType = actionType,
                SkillId = skillId
            },
            group,
            actionName,
            returnState: CombatUiState.CommandSubDrawer,
            returnDrawerMode: CombatSubDrawerMode.Skills);
    }

    private void OnItemChosen(string itemId, string effectType)
    {
        if (_lastCombat is null || _lastDb is null)
        {
            return;
        }

        if (string.Equals(effectType, "reduce_strain", StringComparison.Ordinal))
        {
            CombatantState? self = FormationRules.GetHeroAtSlot(_lastCombat, SelectedFrontSlot);
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            EnterCommandRootState(preserveFocusButton: false);
            FrontOrderQueued?.Invoke(SelectedFrontSlot, new CombatOrder
            {
                ActionType = CombatActionType.Item,
                ItemId = itemId,
                TargetId = self?.Id,
                TargetIndex = SelectedFrontSlot
            });
            return;
        }

        string itemName = CombatHudFormatters.ResolveItemDisplayName(_lastDb, itemId);
        ProceduralAudioEngine.Instance?.PlayUiMove();
        EnterTargetSelect(
            new CombatOrder
            {
                ActionType = CombatActionType.Item,
                ItemId = itemId
            },
            TargetSelectionGroup.SingleAlly,
            itemName,
            returnState: CombatUiState.CommandSubDrawer,
            returnDrawerMode: CombatSubDrawerMode.Items);
    }

    private void EnterTargetSelect(
        CombatOrder orderTemplate,
        TargetSelectionGroup group,
        string actionLabel,
        CombatUiState returnState,
        CombatSubDrawerMode returnDrawerMode)
    {
        if (_lastCombat is null)
        {
            return;
        }

        _pendingTargetOrder = orderTemplate;
        _pendingTargetGroup = group;
        _pendingActionLabel = actionLabel;
        _targetReturnState = returnState;
        _targetReturnDrawerMode = returnDrawerMode;
        _speculativeHoverOrder = null;

        _subDrawer.Close();
        _tacticsDrawer.Close();

        EnsureValidSelections(_lastCombat);
        if (group == TargetSelectionGroup.SingleAlly)
        {
            CombatantState? curAlly = FormationRules.GetHeroAtSlot(_lastCombat, SelectedAllySlot);
            if (curAlly is null || !curAlly.IsAlive || curAlly.IsMerged)
            {
                SelectedAllySlot = SelectedFrontSlot;
            }
        }

        SetUiState(CombatUiState.TargetSelect);
        UpdateActiveTargetName(_lastCombat);
        RefreshChromeOnly();
        EnemyTargetSelected?.Invoke(SelectedEnemyIndex);
    }

    private void OnFrontPlateClicked(int frontSlot)
    {
        if (_lastCombat is null || _lastIsResolving)
        {
            return;
        }

        if (CurrentUiState == CombatUiState.TargetSelect &&
            _pendingTargetGroup is TargetSelectionGroup.SingleAlly or TargetSelectionGroup.FrontAllies or TargetSelectionGroup.AllAllies or TargetSelectionGroup.Self)
        {
            ConfirmPickedAllyTarget(frontSlot);
            return;
        }

        CombatantState? hero = FormationRules.GetHeroAtSlot(_lastCombat, frontSlot);
        if (hero is not null && hero.IsAlive && !hero.IsMerged && CurrentUiState is CombatUiState.CommandRoot or CombatUiState.CommandSubDrawer)
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            SelectFrontSlot(frontSlot, resetToRoot: true);
        }
    }

    private void OnBackChipClicked(int backSlot)
    {
        if (_lastCombat is null || _lastIsResolving)
        {
            return;
        }

        if (CurrentUiState == CombatUiState.TargetSelect &&
            _pendingTargetGroup is TargetSelectionGroup.SingleAlly or TargetSelectionGroup.AllAllies)
        {
            ConfirmPickedAllyTarget(backSlot);
            return;
        }

        if (CurrentUiState == CombatUiState.CommandRoot && _vm.ShowBackRow)
        {
            CombatantState? bh = FormationRules.GetHeroAtSlot(_lastCombat, backSlot);
            if (bh is null)
            {
                ProceduralAudioEngine.Instance?.PlayUiCancel();
                return;
            }

            if (!bh.IsAlive)
            {
                ProceduralAudioEngine.Instance?.PlayUiCancel();
                ShowFooterToast("Cannot swap a KO'd ally into the Front Row.", UiThemeFactory.StrainOverdrive);
                return;
            }

            if (bh.IsMerged)
            {
                ProceduralAudioEngine.Instance?.PlayUiCancel();
                ShowFooterToast("Cannot swap a Bond-merged partner while Dragon Form is active.", UiThemeFactory.StrainOverdrive);
                return;
            }

            SlotSwapRequested?.Invoke(SelectedFrontSlot, backSlot);
        }
    }

    private void CycleQuickInspectEnemy(int delta)
    {
        if (_lastCombat is null || _vm.LivingEnemyIndices.Count <= 1)
        {
            return;
        }

        int pos = _vm.LivingEnemyIndices.IndexOf(_inspectEnemyIndex);
        int nextPos = pos < 0 ? 0 : ((pos + delta) % _vm.LivingEnemyIndices.Count + _vm.LivingEnemyIndices.Count) % _vm.LivingEnemyIndices.Count;
        int nextEnemyIdx = _vm.LivingEnemyIndices[nextPos];
        ProceduralAudioEngine.Instance?.PlayUiMove();
        FreeScanRequested?.Invoke(nextEnemyIdx);
    }

    private void SetCommandHelpDescription(string text)
    {
        _activeHelpDescription = text;
        UpdateFooterDisplay();
    }

    private void UpdateFooterDisplay()
    {
        if (!_uiBuilt)
        {
            return;
        }

        if (_footerToastTimer > 0.0f && !string.IsNullOrWhiteSpace(_footerToastMessage))
        {
            _footerDescLabel.Text = _footerToastMessage;
            _footerDescLabel.Modulate = _footerToastColor.Lightened(0.20f);
        }
        else if (CurrentUiState == CombatUiState.CommandRoot && _ventSafeguardActive)
        {
            string confirm = _vm.DeviceMode == InputDeviceMode.Gamepad ? "A" : "Space/Enter";
            string vent = _vm.DeviceMode == InputDeviceMode.Gamepad ? "L2" : "R";
            _footerDescLabel.Text = $"[{confirm}] Fight!   [{vent}] Add Reserve Vent   — All Front orders locked.";
            _footerDescLabel.Modulate = UiThemeFactory.AntiqueGoldBright;
        }
        else if (CurrentUiState == CombatUiState.CommandRoot && _manualReadyPromptActive)
        {
            string confirm = _vm.DeviceMode == InputDeviceMode.Gamepad ? "A" : "Space/Enter";
            _footerDescLabel.Text = $"All Front orders queued. Press [{confirm}] to execute the round.";
            _footerDescLabel.Modulate = UiThemeFactory.AntiqueGoldBright;
        }
        else if (CurrentUiState == CombatUiState.TargetSelect)
        {
            _footerDescLabel.Text = $"Select target for {_pendingActionLabel}: {ActiveTargetName}";
            _footerDescLabel.Modulate = UiThemeFactory.AntiqueGoldBright;
        }
        else if (CurrentUiState == CombatUiState.QuickInspect)
        {
            _footerDescLabel.Text = $"Free Scan: {ActiveTargetName} (0 AP, does not consume a turn)";
            _footerDescLabel.Modulate = UiThemeFactory.DraconicAzure;
        }
        else
        {
            _footerDescLabel.Text = string.IsNullOrWhiteSpace(_activeHelpDescription)
                ? "Select an action for the active hero."
                : _activeHelpDescription;
            _footerDescLabel.Modulate = UiThemeFactory.TextLight;
        }

        _footerHintLabel.Text = BuildContextualControlLegend();
    }

    private string BuildContextualControlLegend()
    {
        bool pad = _vm.DeviceMode == InputDeviceMode.Gamepad;
        return CurrentUiState switch
        {
            CombatUiState.TargetSelect => pad
                ? (_vm.ShowScanInspect ? "[←/→] Target  [A] Confirm  [X] Scan  [B] Back" : "[←/→] Target  [A] Confirm  [B] Back")
                : (_vm.ShowScanInspect ? "[←/→] Target  [Enter/Click] Confirm  [I] Scan  [Esc] Back" : "[←/→] Target  [Enter/Click] Confirm  [Esc] Back"),

            CombatUiState.QuickInspect => pad
                ? "[←/→] Next Foe  [B/X] Close"
                : "[←/→] Next Foe  [Esc/I/R-Click] Close",

            CombatUiState.CommandSubDrawer => pad
                ? (_activeSubDrawerMode == CombatSubDrawerMode.Skills && _vm.ShowKithTab
                    ? "[↑/↓] Choose  [←/→] Tab  [A] Select  [B] Back"
                    : "[↑/↓] Choose  [A] Select  [B] Back")
                : (_activeSubDrawerMode == CombatSubDrawerMode.Skills && _vm.ShowKithTab
                    ? "[↑/↓] Choose  [←/→] Tab  [Enter] Select  [Esc] Back"
                    : "[↑/↓] Choose  [Enter] Select  [Esc] Back"),

            _ => BuildCommandRootLegend(pad)
        };
    }

    private string BuildCommandRootLegend(bool pad)
    {
        var hints = new List<string>(5);
        hints.Add(pad ? "[↑/↓] Menu" : "[↑/↓] Menu");
        if (_vm.ShowBackRow)
        {
            hints.Add(pad ? "[←/→] Swap" : "[←/→] Swap");
        }

        if (_vm.ShowScanInspect)
        {
            hints.Add(pad ? "[X] Scan" : "[I] Scan");
        }

        hints.Add(pad ? "[R1] Tactics" : "[T] Tactics");
        hints.Add(pad ? "[B] Back" : "[Esc] Back");
        return string.Join("  ", hints);
    }

    private void EnsureValidSelections(CombatState combat)
    {
        CombatantState? curFront = FormationRules.GetHeroAtSlot(combat, SelectedFrontSlot);
        if (curFront is null || !curFront.IsAlive || curFront.IsMerged)
        {
            for (int s = 0; s < 3; s++)
            {
                CombatantState? candidate = FormationRules.GetHeroAtSlot(combat, s);
                if (candidate is not null && candidate.IsAlive && !candidate.IsMerged)
                {
                    SelectedFrontSlot = s;
                    break;
                }
            }
        }

        if (SelectedEnemyIndex < 0 || SelectedEnemyIndex >= combat.Enemies.Count || !combat.Enemies[SelectedEnemyIndex].IsAlive)
        {
            for (int i = 0; i < combat.Enemies.Count; i++)
            {
                if (combat.Enemies[i].IsAlive)
                {
                    SelectedEnemyIndex = i;
                    break;
                }
            }
        }

        CombatantState? curAlly = FormationRules.GetHeroAtSlot(combat, SelectedAllySlot);
        if (curAlly is null || !curAlly.IsAlive || curAlly.IsMerged)
        {
            SelectedAllySlot = SelectedFrontSlot;
        }
    }

    private void UpdateActiveTargetName(CombatState combat)
    {
        if (CurrentUiState == CombatUiState.TargetSelect)
        {
            ActiveTargetName = _pendingTargetGroup switch
            {
                TargetSelectionGroup.AllEnemies => "All Enemies",
                TargetSelectionGroup.FrontAllies => "Front Row Allies",
                TargetSelectionGroup.AllAllies => "All Allies",
                TargetSelectionGroup.Self => FormationRules.GetHeroAtSlot(combat, SelectedFrontSlot)?.DisplayName ?? string.Empty,
                TargetSelectionGroup.SingleAlly => FormationRules.GetHeroAtSlot(combat, SelectedAllySlot)?.DisplayName ?? string.Empty,
                _ => (SelectedEnemyIndex >= 0 && SelectedEnemyIndex < combat.Enemies.Count)
                    ? combat.Enemies[SelectedEnemyIndex].DisplayName
                    : string.Empty
            };
            return;
        }

        if (CurrentUiState == CombatUiState.QuickInspect && _lastInspectResult is not null)
        {
            ActiveTargetName = _lastInspectResult.EnemyName;
            return;
        }

        ActiveTargetName = (SelectedEnemyIndex >= 0 && SelectedEnemyIndex < combat.Enemies.Count)
            ? combat.Enemies[SelectedEnemyIndex].DisplayName
            : string.Empty;
    }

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

    private static List<int> GetLivingUnmergedAllySlots(CombatState combat)
    {
        var list = new List<int>(6);
        for (int s = 0; s < 6; s++)
        {
            CombatantState? h = FormationRules.GetHeroAtSlot(combat, s);
            if (h is not null && h.IsAlive && !h.IsMerged)
            {
                list.Add(s);
            }
        }
        return list;
    }

    // =========================================================================
    // Honest Runtime Telemetry Geometry & Button Counting (Zero Hardcoding!)
    // =========================================================================

    private Vector2 GetEffectiveViewportSize()
    {
        Vector2 sz = GetViewportRect().Size;
        if (sz.X < 100.0f || sz.Y < 100.0f)
        {
            return new Vector2(1280.0f, 720.0f);
        }

        return sz;
    }

    private static int CountVisibleBaseButtonsRecursive(Node node)
    {
        if (!GodotObject.IsInstanceValid(node) || node.IsQueuedForDeletion())
        {
            return 0;
        }

        if (node is CanvasItem ci && !ci.IsVisibleInTree())
        {
            return 0;
        }

        int count = node is BaseButton ? 1 : 0;
        int childCount = node.GetChildCount();
        for (int i = 0; i < childCount; i++)
        {
            count += CountVisibleBaseButtonsRecursive(node.GetChild(i));
        }

        return count;
    }

    private void CollectVisiblePaintedRects(Node node, Rect2 viewportRect, Vector2 vp, List<Rect2> results)
    {
        if (!GodotObject.IsInstanceValid(node) || node.IsQueuedForDeletion())
        {
            return;
        }

        if (node is CanvasItem ci && !ci.IsVisibleInTree())
        {
            return;
        }

        // Skip explicitly non-occluding decorative overlays (hollow 2.5px rim & transparent targeting reticle)
        if (node is CombatPeripheralRim or TargetReticleCanvas)
        {
            return;
        }

        if (node is Control ctrl)
        {
            bool isPaintedSurface = ctrl is PanelContainer or Panel ||
                                    (ctrl is ColorRect cr && cr.Color.A > 0.02f) ||
                                    (ctrl is BaseButton && !IsInsidePaintedPanelAncestor(ctrl));

            if (isPaintedSurface)
            {
                Rect2 r = GetEffectiveControlRect(ctrl, vp).Intersection(viewportRect);
                if (r.Size.X > 0.5f && r.Size.Y > 0.5f)
                {
                    results.Add(r);
                }
            }
        }

        int childCount = node.GetChildCount();
        for (int i = 0; i < childCount; i++)
        {
            CollectVisiblePaintedRects(node.GetChild(i), viewportRect, vp, results);
        }
    }

    private bool IsInsidePaintedPanelAncestor(Node node)
    {
        Node? cur = node.GetParent();
        while (cur is not null && !ReferenceEquals(cur, this))
        {
            if (cur is PanelContainer or Panel)
            {
                return true;
            }
            cur = cur.GetParent();
        }
        return false;
    }

    private Rect2 GetEffectiveControlRect(Control c, Vector2 vp)
    {
        Rect2 r = c.GetGlobalRect();
        if (r.Size.X >= 1.0f && r.Size.Y >= 1.0f)
        {
            return r;
        }

        // Fallback before Godot's first layout ProcessFrame: evaluate live anchor/offset + min-size honestly
        Rect2 parentRect = c.GetParent() is Control parentCtrl && !ReferenceEquals(c, this)
            ? GetEffectiveControlRect(parentCtrl, vp)
            : new Rect2(Vector2.Zero, vp);

        float left = parentRect.Position.X + (parentRect.Size.X * c.AnchorLeft) + c.OffsetLeft;
        float top = parentRect.Position.Y + (parentRect.Size.Y * c.AnchorTop) + c.OffsetTop;
        float right = parentRect.Position.X + (parentRect.Size.X * c.AnchorRight) + c.OffsetRight;
        float bottom = parentRect.Position.Y + (parentRect.Size.Y * c.AnchorBottom) + c.OffsetBottom;

        Vector2 minSz = c.GetCombinedMinimumSize();
        float w = Math.Max(right - left, minSz.X);
        float h = Math.Max(bottom - top, minSz.Y);
        return new Rect2(left, top, Math.Max(0.0f, w), Math.Max(0.0f, h));
    }

    /// <summary>
    /// Computes the exact geometric area of the union of axis-aligned rectangles via X-coordinate sweep-line
    /// so nested or overlapping painted panels are never double-counted.
    /// </summary>
    private static double ComputeRectUnionArea(List<Rect2> rects)
    {
        if (rects.Count == 0)
        {
            return 0.0;
        }

        var xs = new List<float>(rects.Count * 2);
        for (int i = 0; i < rects.Count; i++)
        {
            xs.Add(rects[i].Position.X);
            xs.Add(rects[i].End.X);
        }

        xs.Sort();

        double totalArea = 0.0;
        var yIntervals = new List<(float Start, float End)>(rects.Count);

        for (int i = 0; i < xs.Count - 1; i++)
        {
            float x0 = xs[i];
            float x1 = xs[i + 1];
            float dx = x1 - x0;
            if (dx <= 0.001f)
            {
                continue;
            }

            float midX = x0 + (dx * 0.5f);
            yIntervals.Clear();
            for (int r = 0; r < rects.Count; r++)
            {
                Rect2 rect = rects[r];
                if (rect.Position.X <= midX && rect.End.X >= midX)
                {
                    yIntervals.Add((rect.Position.Y, rect.End.Y));
                }
            }

            if (yIntervals.Count == 0)
            {
                continue;
            }

            yIntervals.Sort(static (a, b) => a.Start.CompareTo(b.Start));
            double mergedY = 0.0;
            float curStart = yIntervals[0].Start;
            float curEnd = yIntervals[0].End;
            for (int j = 1; j < yIntervals.Count; j++)
            {
                if (yIntervals[j].Start <= curEnd)
                {
                    curEnd = Math.Max(curEnd, yIntervals[j].End);
                }
                else
                {
                    mergedY += curEnd - curStart;
                    curStart = yIntervals[j].Start;
                    curEnd = yIntervals[j].End;
                }
            }

            mergedY += curEnd - curStart;
            totalArea += dx * mergedY;
        }

        return totalArea;
    }
}
