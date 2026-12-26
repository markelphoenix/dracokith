using Dracokith.App;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// Clickable non-<see cref="BaseButton"/> <see cref="PanelContainer"/> header displaying the active Front
/// hero name and inline BoF IV <c>◄ / ►</c> Row Swap cues (visible only when <c>Heroes.Count &gt;= 4 &amp;&amp; IsReserveLanesAllowed</c>).
/// Clicking the left half swaps previous Back hero (<c>-1</c>); clicking the right half swaps next (<c>+1</c>).
/// </summary>
internal sealed partial class ActiveHeroSwapHeader : PanelContainer
{
    public event Action<int>? InlineSwapClicked;

    private Label _heroLabel = null!;
    private Label _swapCueLabel = null!;
    private bool _swapEnabled;
    private bool _built;

    public override void _Ready()
    {
        EnsureBuilt();
    }

    public void EnsureBuilt()
    {
        if (_built)
        {
            return;
        }

        Name = "ActiveHeroSwapHeader";
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(118.0f, 44.0f);
        AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(UiThemeFactory.AntiqueGold, bgAlpha: 0.90f, padH: 6, padV: 3));

        var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 1);
        AddChild(vbox);

        _heroLabel = new Label
        {
            Text = "1st Kael",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = UiThemeFactory.AntiqueGoldBright,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _heroLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        vbox.AddChild(_heroLabel);

        _swapCueLabel = new Label
        {
            Text = "◄ Swap ►",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = UiThemeFactory.DraconicAzure,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _swapCueLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        vbox.AddChild(_swapCueLabel);

        _built = true;
    }

    public void Refresh(CombatantState? hero, int frontSlot, bool canShowSwap)
    {
        EnsureBuilt();
        _swapEnabled = canShowSwap;
        MouseDefaultCursorShape = canShowSwap ? CursorShape.PointingHand : CursorShape.Arrow;

        if (hero is null)
        {
            _heroLabel.Text = "Ready";
            _swapCueLabel.Visible = false;
            TooltipText = string.Empty;
            return;
        }

        string ord = CombatHudFormatters.FormatOrdinalSlot(frontSlot);
        string shortName = hero.IsDragon
            ? CombatHudFormatters.Truncate(hero.DisplayName, 9)
            : CombatHudFormatters.FormatFirstName(hero.DisplayName, 9);
        _heroLabel.Text = string.IsNullOrEmpty(ord)
            ? shortName
            : $"{ord} {shortName}";
        _heroLabel.Modulate = hero.IsDragon ? UiThemeFactory.DraconicAzure : UiThemeFactory.AntiqueGoldBright;

        _swapCueLabel.Visible = canShowSwap;
        TooltipText = canShowSwap
            ? "Click left/right (or press Left/Right, [ / ]) to swap with Back Row (0 AP)"
            : $"Issuing orders for {hero.DisplayName}";
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (!_swapEnabled)
        {
            return;
        }

        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mb)
        {
            int dir = mb.Position.X < (Size.X * 0.5f) ? -1 : 1;
            InlineSwapClicked?.Invoke(dir);
            AcceptEvent();
        }
    }
}

/// <summary>
/// Compact bottom-left BoF IV Command Deck (<c>CombatRootDeck</c>, <c>338 × 130 px</c>):
/// Left column houses strictly 4–5 pre-allocated vertical primary <see cref="Button"/>s
/// (<c>BtnCmdAttack</c>, <c>BtnCmdSkills</c>, <c>BtnCmdGuard</c>, <c>BtnCmdItem</c>, contextual <c>BtnCmdDragon</c>)
/// with <c>FocusNeighborLeft/Right</c> locked to self so <c>Left/Right</c> performs inline Row Swap cleanly;
/// Right column houses <see cref="ActiveHeroSwapHeader"/>, compact queued/formation status, and <c>BtnCmdTactics</c>.
/// </summary>
internal sealed partial class CombatCommandDeckWidget : PanelContainer
{
    public event Action? AttackClicked;
    public event Action? SkillsClicked;
    public event Action? GuardClicked;
    public event Action? ItemClicked;
    public event Action? DragonClicked;
    public event Action? TacticsClicked;
    public event Action<int>? InlineSwapClicked;
    public event Action<string>? CommandHelpChanged;
    public event Action? SafeguardFightClicked;
    public event Action? SafeguardAddVentClicked;

    private VBoxContainer _primaryColumn = null!;
    private VBoxContainer _safeguardColumn = null!;
    private Label _safeguardTitleLabel = null!;
    private Button _fightNowButton = null!;
    private Button _addVentButton = null!;

    private Button _attackBtn = null!;
    private Button _skillsBtn = null!;
    private Button _guardBtn = null!;
    private Button _itemBtn = null!;
    private Button _dragonBtn = null!;
    private Button[] _primaryButtons = [];

    private ActiveHeroSwapHeader _heroHeader = null!;
    private Label _metaStatusLabel = null!;
    private Button _tacticsBtn = null!;

    private bool _built;
    private bool _isSafeguardActive;

    public IReadOnlyList<Button> PrimaryCommandButtons => _primaryButtons;
    public Button AttackButton => _attackBtn;
    public Button SkillsButton => _skillsBtn;
    public Button GuardButton => _guardBtn;
    public Button ItemButton => _itemBtn;
    public Button DragonButton => _dragonBtn;
    public Button TacticsButton => _tacticsBtn;
    public bool IsSafeguardActive => _isSafeguardActive;

    public override void _Ready()
    {
        EnsureBuilt();
    }

    public void EnsureBuilt()
    {
        if (_built)
        {
            return;
        }

        Name = "CombatRootDeck";
        MouseFilter = MouseFilterEnum.Stop;
        AnchorLeft = 0.0f;
        AnchorRight = 0.0f;
        AnchorTop = 0.0f;
        AnchorBottom = 1.0f;
        OffsetLeft = 12.0f;
        OffsetRight = 350.0f;
        OffsetTop = 0.0f;
        OffsetBottom = -24.0f;
        CustomMinimumSize = new Vector2(338.0f, 130.0f);
        AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatGlassPanelStyle(alpha: 0.90f, border: UiThemeFactory.AntiqueGold, padH: 8, padV: 4));

        var split = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        split.AddThemeConstantOverride("separation", 8);
        AddChild(split);

        // Left Column: strictly 1-column vertical stack of 4-5 primary command BaseButtons (5 * 23 + 4 = 119px <= 120px)
        var leftStack = new Control
        {
            CustomMinimumSize = new Vector2(196.0f, 118.0f),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        split.AddChild(leftStack);

        _primaryColumn = new VBoxContainer
        {
            Name = "PrimaryCommandColumn",
            MouseFilter = MouseFilterEnum.Ignore
        };
        _primaryColumn.SetAnchorsPreset(LayoutPreset.FullRect);
        _primaryColumn.AddThemeConstantOverride("separation", 1);
        leftStack.AddChild(_primaryColumn);

        _attackBtn = CreatePrimaryRowButton("BtnCmdAttack", "Attack", UiThemeFactory.ParchmentLight,
            "Strike a single enemy with your equipped weapon.", () => AttackClicked?.Invoke());
        _skillsBtn = CreatePrimaryRowButton("BtnCmdSkills", "Skills", UiThemeFactory.ApBlue,
            "Use innate Arts, Codex skills, or companion Kith Arts.", () => SkillsClicked?.Invoke());
        _guardBtn = CreatePrimaryRowButton("BtnCmdGuard", "Guard", UiThemeFactory.AntiqueGoldBright,
            "Halve incoming damage this round and observe enemy arts.", () => GuardClicked?.Invoke());
        _itemBtn = CreatePrimaryRowButton("BtnCmdItem", "Item", UiThemeFactory.HpGreen,
            "Use a restorative consumable or caught fish.", () => ItemClicked?.Invoke());
        _dragonBtn = CreatePrimaryRowButton("BtnCmdDragon", "Dragon", UiThemeFactory.DraconicAzure,
            "Open the 3-Slot Dragon Aspect Loom to splice and transform.", () => DragonClicked?.Invoke());
        _dragonBtn.Visible = false;

        _primaryButtons = [_attackBtn, _skillsBtn, _guardBtn, _itemBtn, _dragonBtn];
        for (int i = 0; i < _primaryButtons.Length; i++)
        {
            _primaryColumn.AddChild(_primaryButtons[i]);
        }

        // In-place Reserve Vent Safeguard Panel (replaces primary rows when all Front heroes are queued & Vent is ready)
        _safeguardColumn = new VBoxContainer
        {
            Name = "VentSafeguardPanel",
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _safeguardColumn.SetAnchorsPreset(LayoutPreset.FullRect);
        _safeguardColumn.AddThemeConstantOverride("separation", 6);
        leftStack.AddChild(_safeguardColumn);

        _safeguardTitleLabel = new Label
        {
            Text = "Orders Ready — Vent Available!",
            Modulate = UiThemeFactory.AntiqueGoldBright,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _safeguardTitleLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        _safeguardColumn.AddChild(_safeguardTitleLabel);

        _fightNowButton = new Button
        {
            Name = "BtnFightNow",
            Text = "Fight! [Space]",
            CustomMinimumSize = new Vector2(196.0f, 30.0f),
            FocusMode = FocusModeEnum.All
        };
        _fightNowButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        _fightNowButton.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatCommandRowStyle(true, UiThemeFactory.AntiqueGoldBright));
        _fightNowButton.AddThemeColorOverride("font_color", UiThemeFactory.ParchmentLight);
        _fightNowButton.Pressed += () => SafeguardFightClicked?.Invoke();
        _safeguardColumn.AddChild(_fightNowButton);

        _addVentButton = new Button
        {
            Name = "BtnAddReserveVent",
            Text = "✦ Add Vent [R]",
            CustomMinimumSize = new Vector2(196.0f, 30.0f),
            FocusMode = FocusModeEnum.All
        };
        _addVentButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        _addVentButton.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatCommandRowStyle(true, UiThemeFactory.DraconicAzure));
        _addVentButton.AddThemeColorOverride("font_color", UiThemeFactory.DraconicAzure);
        _addVentButton.Pressed += () => SafeguardAddVentClicked?.Invoke();
        _safeguardColumn.AddChild(_addVentButton);

        // Right Column: Active Hero Swap Header + Compact Tag + BtnCmdTactics
        var rightCol = new VBoxContainer
        {
            Name = "DeckMetaColumn",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        rightCol.AddThemeConstantOverride("separation", 4);
        split.AddChild(rightCol);

        _heroHeader = new ActiveHeroSwapHeader();
        _heroHeader.InlineSwapClicked += dir => InlineSwapClicked?.Invoke(dir);
        rightCol.AddChild(_heroHeader);

        _metaStatusLabel = new Label
        {
            Text = "Ready",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = UiThemeFactory.TextMuted,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _metaStatusLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        rightCol.AddChild(_metaStatusLabel);

        var spacer = new Control
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        rightCol.AddChild(spacer);

        _tacticsBtn = new Button
        {
            Name = "BtnCmdTactics",
            Text = "Tactics [T]",
            TooltipText = "Formation, Charge Auto-Attack, Flee, and Combat Log [T / R1]",
            CustomMinimumSize = new Vector2(116.0f, 28.0f),
            FocusMode = FocusModeEnum.None
        };
        _tacticsBtn.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        _tacticsBtn.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatCommandRowStyle(false, UiThemeFactory.AntiqueGold));
        _tacticsBtn.AddThemeStyleboxOverride("hover", UiThemeFactory.CreateCombatCommandRowStyle(true, UiThemeFactory.AntiqueGoldBright));
        _tacticsBtn.Pressed += () => TacticsClicked?.Invoke();
        rightCol.AddChild(_tacticsBtn);

        _built = true;
    }

    public void Refresh(
        CombatState combat,
        BalanceDatabase db,
        CombatHudViewModel vm,
        CombatUiState uiState,
        bool isSafeguardActive,
        bool isManualReadyPrompt)
    {
        EnsureBuilt();

        _isSafeguardActive = isSafeguardActive || isManualReadyPrompt;

        bool deckVisible = uiState is CombatUiState.CommandRoot or CombatUiState.CommandSubDrawer or CombatUiState.QuickInspect;
        Visible = deckVisible;
        if (!deckVisible)
        {
            SetFocusActive(false);
            return;
        }

        bool isRoot = uiState == CombatUiState.CommandRoot;
        Modulate = isRoot
            ? Colors.White
            : new Color(0.76f, 0.78f, 0.84f, 0.88f);

        MouseFilterEnum rootMouseFilter = isRoot ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        for (int i = 0; i < _primaryButtons.Length; i++)
        {
            _primaryButtons[i].MouseFilter = rootMouseFilter;
        }
        _fightNowButton.MouseFilter = rootMouseFilter;
        _addVentButton.MouseFilter = rootMouseFilter;
        _heroHeader.MouseFilter = rootMouseFilter;
        _tacticsBtn.MouseFilter = uiState is CombatUiState.CommandRoot or CombatUiState.CommandSubDrawer
            ? MouseFilterEnum.Stop
            : MouseFilterEnum.Ignore;

        CombatantState? active = vm.ActiveHero;
        bool canAct = active is not null && active.IsAlive && !active.IsMerged && combat.Phase == CombatPhase.CommandInput;

        // Primary rows vs Safeguard prompt swap
        _primaryColumn.Visible = !_isSafeguardActive;
        _safeguardColumn.Visible = _isSafeguardActive;

        if (_isSafeguardActive)
        {
            string confirmGlyph = vm.DeviceMode == InputDeviceMode.Gamepad ? "A" : "Space";
            string ventGlyph = vm.DeviceMode == InputDeviceMode.Gamepad ? "L2" : "R";
            _safeguardTitleLabel.Text = isSafeguardActive
                ? "Vent Window Open!"
                : "All Front Orders Set";
            _fightNowButton.Text = $"Fight! [{confirmGlyph}]";
            _addVentButton.Text = $"✦ Add Vent [{ventGlyph}]";
            _addVentButton.Visible = isSafeguardActive;
        }
        else
        {
            _attackBtn.Disabled = !canAct;
            _skillsBtn.Visible = vm.ShowHeroSkills;
            _skillsBtn.Text = active is { IsDragon: true } ? "Dragon Arts" : "Skills";
            _skillsBtn.Disabled = !canAct;
            _guardBtn.Disabled = !canAct;
            _itemBtn.Disabled = !canAct;

            _dragonBtn.Visible = vm.ShowDragonCommand;
            if (vm.ShowDragonCommand && active is not null)
            {
                if (active.IsDragon)
                {
                    _dragonBtn.Text = "Revert";
                    _dragonBtn.Disabled = !canAct;
                    _dragonBtn.TooltipText = "Revert to Human Form (+25% DEF this round).";
                }
                else if (combat.Dragon.IsDrained)
                {
                    _dragonBtn.Text = "Drained";
                    _dragonBtn.Disabled = true;
                    _dragonBtn.TooltipText = "Dragon Loom is drained for the rest of this battle.";
                }
                else
                {
                    _dragonBtn.Text = "Dragon";
                    _dragonBtn.Disabled = !canAct;
                    _dragonBtn.TooltipText = "Open the 3-Slot Aspect Loom to transform.";
                }
            }
        }

        // Right column metadata
        _heroHeader.Refresh(active, vm.ActiveFrontSlot, canShowSwap: vm.ShowBackRow && isRoot);

        CombatOrder? queued = vm.ActiveFrontSlot >= 0 && vm.ActiveFrontSlot < 3
            ? combat.QueuedFrontOrders[vm.ActiveFrontSlot]
            : null;
        if (queued is not null)
        {
            _metaStatusLabel.Text = $"✓ {CombatHudFormatters.FormatShortOrder(queued, db)}";
            _metaStatusLabel.Modulate = UiThemeFactory.HpGreen;
        }
        else if (vm.ShowFormations && combat.ActiveFormation != FormationType.Standard)
        {
            _metaStatusLabel.Text = FormationRules.GetDisplayName(combat.ActiveFormation);
            _metaStatusLabel.Modulate = UiThemeFactory.AntiqueGold;
        }
        else
        {
            _metaStatusLabel.Text = "Ready";
            _metaStatusLabel.Modulate = UiThemeFactory.TextMuted;
        }

        string tacticsGlyph = vm.DeviceMode == InputDeviceMode.Gamepad ? "R1" : "T";
        _tacticsBtn.Text = $"Tactics [{tacticsGlyph}]";
        _tacticsBtn.TooltipText = vm.ShowFormations
            ? (vm.ShowBackRow
                ? $"Formation, Reserve Vent, Charge Auto-Attack, Flee, and Combat Log [{tacticsGlyph}]"
                : $"Formation, Charge Auto-Attack, Flee, and Combat Log [{tacticsGlyph}]")
            : $"Charge Auto-Attack, Flee, and Combat Log [{tacticsGlyph}]";

        SetFocusActive(isRoot);
        ConfigureVerticalFocusNeighbors();
    }

    public void SetFocusActive(bool active)
    {
        if (!_built)
        {
            return;
        }

        FocusModeEnum mode = active ? FocusModeEnum.All : FocusModeEnum.None;
        for (int i = 0; i < _primaryButtons.Length; i++)
        {
            _primaryButtons[i].FocusMode = active && _primaryButtons[i].Visible && !_primaryButtons[i].Disabled
                ? FocusModeEnum.All
                : FocusModeEnum.None;
        }

        _fightNowButton.FocusMode = active && _isSafeguardActive ? mode : FocusModeEnum.None;
        _addVentButton.FocusMode = active && _isSafeguardActive && _addVentButton.Visible ? mode : FocusModeEnum.None;
        _tacticsBtn.FocusMode = FocusModeEnum.None;
    }

    public void GrabPrimaryFocus(bool preserveCurrentIfValid = true)
    {
        if (!_built || !Visible || !IsVisibleInTree())
        {
            return;
        }

        if (_isSafeguardActive)
        {
            if (preserveCurrentIfValid && GetViewport()?.GuiGetFocusOwner() is Button cur &&
                (cur == _fightNowButton || (cur == _addVentButton && _addVentButton.Visible)) &&
                cur.Visible && !cur.Disabled && cur.FocusMode != FocusModeEnum.None)
            {
                return;
            }

            if (_fightNowButton.Visible && !_fightNowButton.Disabled && _fightNowButton.FocusMode != FocusModeEnum.None)
            {
                _fightNowButton.GrabFocus();
            }
            else if (_addVentButton.Visible && !_addVentButton.Disabled && _addVentButton.FocusMode != FocusModeEnum.None)
            {
                _addVentButton.GrabFocus();
            }
            return;
        }

        if (preserveCurrentIfValid && GetViewport()?.GuiGetFocusOwner() is Button currentBtn)
        {
            for (int i = 0; i < _primaryButtons.Length; i++)
            {
                if (ReferenceEquals(_primaryButtons[i], currentBtn) &&
                    currentBtn.Visible && !currentBtn.Disabled &&
                    currentBtn.FocusMode != FocusModeEnum.None)
                {
                    return;
                }
            }
        }

        for (int i = 0; i < _primaryButtons.Length; i++)
        {
            if (_primaryButtons[i].Visible && !_primaryButtons[i].Disabled &&
                _primaryButtons[i].FocusMode != FocusModeEnum.None)
            {
                _primaryButtons[i].GrabFocus();
                return;
            }
        }
    }

    public void MoveVerticalFocus(int delta)
    {
        if (!_built || !Visible)
        {
            return;
        }

        var focusables = new List<Button>(5);
        if (_isSafeguardActive)
        {
            if (_fightNowButton.Visible && !_fightNowButton.Disabled) focusables.Add(_fightNowButton);
            if (_addVentButton.Visible && !_addVentButton.Disabled) focusables.Add(_addVentButton);
        }
        else
        {
            for (int i = 0; i < _primaryButtons.Length; i++)
            {
                if (_primaryButtons[i].Visible && !_primaryButtons[i].Disabled)
                {
                    focusables.Add(_primaryButtons[i]);
                }
            }
        }

        if (focusables.Count == 0)
        {
            return;
        }

        Control? owner = GetViewport()?.GuiGetFocusOwner();
        int idx = -1;
        for (int i = 0; i < focusables.Count; i++)
        {
            if (ReferenceEquals(focusables[i], owner))
            {
                idx = i;
                break;
            }
        }

        int nextIdx = idx < 0
            ? 0
            : ((idx + delta) % focusables.Count + focusables.Count) % focusables.Count;
        focusables[nextIdx].GrabFocus();
    }

    private void ConfigureVerticalFocusNeighbors()
    {
        if (!IsInsideTree())
        {
            return;
        }

        var visibleRows = new List<Button>(5);
        for (int i = 0; i < _primaryButtons.Length; i++)
        {
            Button btn = _primaryButtons[i];
            NodePath selfPath = btn.GetPath();
            btn.FocusNeighborLeft = selfPath;
            btn.FocusNeighborRight = selfPath;
            if (btn.Visible && !btn.Disabled)
            {
                visibleRows.Add(btn);
            }
        }

        for (int i = 0; i < visibleRows.Count; i++)
        {
            Button cur = visibleRows[i];
            Button prev = visibleRows[(i - 1 + visibleRows.Count) % visibleRows.Count];
            Button next = visibleRows[(i + 1) % visibleRows.Count];
            cur.FocusNeighborTop = prev.GetPath();
            cur.FocusNeighborBottom = next.GetPath();
        }

        NodePath fightPath = _fightNowButton.GetPath();
        _fightNowButton.FocusNeighborLeft = fightPath;
        _fightNowButton.FocusNeighborRight = fightPath;
        NodePath addVentPath = _addVentButton.GetPath();
        _addVentButton.FocusNeighborLeft = addVentPath;
        _addVentButton.FocusNeighborRight = addVentPath;
    }

    private Button CreatePrimaryRowButton(string name, string text, Color accent, string helpText, Action onPressed)
    {
        var btn = new Button
        {
            Name = name,
            Text = text,
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(196.0f, 23.0f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.All
        };
        btn.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        btn.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatCommandRowStyle(false, accent));
        btn.AddThemeStyleboxOverride("hover", UiThemeFactory.CreateCombatCommandRowStyle(true, accent));
        btn.AddThemeStyleboxOverride("focus", UiThemeFactory.CreateCombatCommandRowStyle(true, UiThemeFactory.AntiqueGoldBright));
        btn.AddThemeStyleboxOverride("pressed", UiThemeFactory.CreateCombatCommandRowStyle(true, UiThemeFactory.AntiqueGoldBright));
        btn.AddThemeColorOverride("font_color", accent);
        btn.AddThemeColorOverride("font_focus_color", UiThemeFactory.AntiqueGoldBright);
        btn.AddThemeColorOverride("font_hover_color", UiThemeFactory.AntiqueGoldBright);
        btn.Pressed += onPressed;
        btn.FocusEntered += () => CommandHelpChanged?.Invoke(helpText);
        return btn;
    }
}
