using System.Text;
using Dracokith.App;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// Unified <c>CombatTacticsDrawer</c> (<c>[T / R1]</c>) consolidating secondary battle controls so
/// <c>CommandRoot</c> stays clean:
/// Formations (hidden when <c>Heroes.Count &lt;= 1 || !HasFeature(Formations)</c>),
/// Reserve Vent shortcut (hidden when unavailable),
/// Auto-Attack (<c>Charge [C]</c>),
/// <c>Auto-Execute Round</c> toggle,
/// <c>Flee</c> (Boss-locked badge when boss fight),
/// On-demand <c>Combat Log [L]</c> toggle,
/// and Practice Golem Drill Modes (4 modes + Retreat, visible strictly on <c>pack_haven_golem</c>).
/// Also owns the opt-in scrollable <c>CombatLogDrawer</c> (hidden by default).
/// All controls pre-allocated once (zero <c>QueueFree()</c> rebuilds!).
/// </summary>
internal sealed partial class CombatTacticsDrawerWidget : PanelContainer
{
    private static readonly FormationType[] CanonicalFormations =
    [
        FormationType.Standard,
        FormationType.Vanguard,
        FormationType.Bulwark,
        FormationType.Relay,
        FormationType.Sanctum
    ];

    private static readonly (string ModeId, string Label)[] PracticeGolemModes =
    [
        ("neutral", "Neutral"),
        ("counter_tester", "Counter"),
        ("flat_barrier_100", "Barrier 100"),
        ("disrupt_test", "Disrupt")
    ];

    public event Action<FormationType>? FormationChosen;
    public event Action? OpenReserveVentChosen;
    public event Action? ChargeToggleChosen;
    public event Action? AutoExecuteToggled;
    public event Action? FleeChosen;
    public event Action? ToggleLogChosen;
    public event Action<string>? PracticeGolemModeChosen;
    public event Action? PracticeRetreatChosen;
    public event Action<string>? HelpTextChanged;
    public event Action? CloseRequested;

    private readonly Button[] _formationButtons = new Button[5];
    private readonly Button[] _golemModeButtons = new Button[4];
    private readonly List<Button> _focusOrder = new(16);

    private VBoxContainer _formationSection = null!;
    private Label _formationDescLabel = null!;
    private Button _ventShortcutButton = null!;
    private Button _chargeButton = null!;
    private Button _autoExecuteButton = null!;
    private Button _fleeButton = null!;
    private Button _logToggleButton = null!;
    private VBoxContainer _golemSection = null!;
    private Button _golemRetreatButton = null!;
    private Button _closeButton = null!;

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

        Name = "CombatTacticsDrawer";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AnchorLeft = 0.0f;
        AnchorRight = 0.0f;
        AnchorTop = 1.0f;
        AnchorBottom = 1.0f;
        OffsetLeft = 12.0f;
        OffsetRight = 468.0f;
        OffsetTop = -448.0f;
        OffsetBottom = -160.0f;
        CustomMinimumSize = new Vector2(456.0f, 200.0f);
        AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatGlassPanelStyle(alpha: 0.94f, border: UiThemeFactory.AntiqueGoldBright, padH: 10, padV: 8));

        var rootVBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        rootVBox.AddThemeConstantOverride("separation", 6);
        AddChild(rootVBox);

        // Header
        var hdr = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        hdr.AddThemeConstantOverride("separation", 6);
        rootVBox.AddChild(hdr);

        var title = new Label
        {
            Text = "Tactics",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = UiThemeFactory.AntiqueGoldBright,
            MouseFilter = MouseFilterEnum.Ignore
        };
        title.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatHeaderFontSize);
        hdr.AddChild(title);

        _closeButton = new Button
        {
            Name = "BtnTacticsClose",
            Text = "Back [Esc]",
            CustomMinimumSize = new Vector2(96.0f, 28.0f),
            FocusMode = FocusModeEnum.None
        };
        _closeButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        _closeButton.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatCommandRowStyle(false, UiThemeFactory.TextMuted));
        _closeButton.Pressed += () => CloseRequested?.Invoke();
        hdr.AddChild(_closeButton);

        rootVBox.AddChild(new HSeparator());

        // 1. Formation Selector Section (gated on HasFeature(Formations) && Heroes.Count >= 2)
        _formationSection = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _formationSection.AddThemeConstantOverride("separation", 4);
        rootVBox.AddChild(_formationSection);

        var formHdr = new Label
        {
            Text = "Party Formation (Free)",
            Modulate = UiThemeFactory.ParchmentWarm,
            MouseFilter = MouseFilterEnum.Ignore
        };
        formHdr.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        _formationSection.AddChild(formHdr);

        var formRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        formRow.AddThemeConstantOverride("separation", 4);
        _formationSection.AddChild(formRow);

        for (int i = 0; i < CanonicalFormations.Length; i++)
        {
            FormationType formation = CanonicalFormations[i];
            var btn = new Button
            {
                Name = $"BtnForm_{formation}",
                Text = FormationRules.GetDisplayName(formation),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0.0f, 30.0f),
                TooltipText = CombatHudFormatters.GetFormationSummary(formation),
                FocusMode = FocusModeEnum.All
            };
            btn.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
            FormationType captured = formation;
            btn.Pressed += () => FormationChosen?.Invoke(captured);
            btn.FocusEntered += () => HelpTextChanged?.Invoke(CombatHudFormatters.GetFormationSummary(captured));
            formRow.AddChild(btn);
            _formationButtons[i] = btn;
        }

        _formationDescLabel = new Label
        {
            Text = string.Empty,
            Modulate = UiThemeFactory.TextMuted,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _formationDescLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        _formationSection.AddChild(_formationDescLabel);

        // 2. Reserve Vent Shortcut (gated on CanUseReserveVents)
        _ventShortcutButton = CreateActionRowButton(
            "BtnTacticsVent",
            "✦ Reserve Vent [R]",
            UiThemeFactory.DraconicAzure,
            "Open Back-Row Reserve Vent selection (executes before normal turn order).",
            () => OpenReserveVentChosen?.Invoke());
        rootVBox.AddChild(_ventShortcutButton);

        // 3. Auto-Attack (Charge) & Auto-Execute Round row
        var autoRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        autoRow.AddThemeConstantOverride("separation", 6);
        rootVBox.AddChild(autoRow);

        _chargeButton = CreateActionRowButton(
            "BtnTacticsCharge",
            "Charge (Auto-Attack) [C]",
            UiThemeFactory.AntiqueGoldBright,
            "Auto-attack each round until canceled ([Esc / B / C]) or battle ends.",
            () => ChargeToggleChosen?.Invoke());
        _chargeButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        autoRow.AddChild(_chargeButton);

        _autoExecuteButton = CreateActionRowButton(
            "BtnTacticsAutoExecute",
            "Auto-Execute: ON",
            UiThemeFactory.HpGreen,
            "Automatically start the round when the final Front hero confirms an order.",
            () => AutoExecuteToggled?.Invoke());
        _autoExecuteButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        autoRow.AddChild(_autoExecuteButton);

        // 4. Flee & Combat Log row
        var utilRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        utilRow.AddThemeConstantOverride("separation", 6);
        rootVBox.AddChild(utilRow);

        _fleeButton = CreateActionRowButton(
            "BtnTacticsFlee",
            "Flee Battle",
            UiThemeFactory.StrainOverdrive,
            "Withdraw safely from a standard encounter.",
            () => FleeChosen?.Invoke());
        _fleeButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        utilRow.AddChild(_fleeButton);

        _logToggleButton = CreateActionRowButton(
            "BtnTacticsCombatLog",
            "Combat Log [L]",
            UiThemeFactory.TextLight,
            "Show or hide the scrollable combat log drawer.",
            () => ToggleLogChosen?.Invoke());
        _logToggleButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        utilRow.AddChild(_logToggleButton);

        // 5. Practice Golem Drill Section (strictly visible ONLY when enemy_practice_golem is in battle)
        _golemSection = new VBoxContainer
        {
            Name = "PracticeGolemTacticsSection",
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _golemSection.AddThemeConstantOverride("separation", 4);
        rootVBox.AddChild(_golemSection);

        _golemSection.AddChild(new HSeparator());

        var golemHdr = new Label
        {
            Text = "Practice Golem Drill Mode",
            Modulate = UiThemeFactory.DraconicAzure,
            MouseFilter = MouseFilterEnum.Ignore
        };
        golemHdr.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        _golemSection.AddChild(golemHdr);

        var golemRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        golemRow.AddThemeConstantOverride("separation", 4);
        _golemSection.AddChild(golemRow);

        for (int i = 0; i < PracticeGolemModes.Length; i++)
        {
            (string modeId, string modeLabel) = PracticeGolemModes[i];
            var btn = new Button
            {
                Name = $"BtnGolemMode_{modeId}",
                Text = modeLabel,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0.0f, 30.0f),
                FocusMode = FocusModeEnum.All
            };
            btn.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
            string capturedMode = modeId;
            btn.Pressed += () => PracticeGolemModeChosen?.Invoke(capturedMode);
            btn.FocusEntered += () => HelpTextChanged?.Invoke($"Switch Practice Golem drill mode to {modeLabel}.");
            golemRow.AddChild(btn);
            _golemModeButtons[i] = btn;
        }

        _golemRetreatButton = CreateActionRowButton(
            "BtnGolemRetreat",
            "Retreat From Drill",
            UiThemeFactory.StrainFeral,
            "Leave the Practice Golem drill cleanly and return to Hearthward Haven.",
            () => PracticeRetreatChosen?.Invoke());
        _golemSection.AddChild(_golemRetreatButton);

        _built = true;
    }

    public void Open(CombatState combat, GameState game, CombatHudViewModel vm, bool isLogOpen)
    {
        EnsureBuilt();
        Visible = true;
        Refresh(combat, game, vm, isLogOpen, grabFocus: true);
    }

    public void Close()
    {
        if (_built)
        {
            SetFocusActive(false);
            Visible = false;
        }
    }

    public void Refresh(CombatState combat, GameState game, CombatHudViewModel vm, bool isLogOpen, bool grabFocus = false)
    {
        EnsureBuilt();
        if (!Visible)
        {
            return;
        }

        string cancelHint = vm.DeviceMode == InputDeviceMode.Gamepad ? "B" : "Esc";
        string chargeHint = vm.DeviceMode == InputDeviceMode.Gamepad ? "Y" : "C";
        string ventHint = vm.DeviceMode == InputDeviceMode.Gamepad ? "L2" : "R";
        string logHint = vm.DeviceMode == InputDeviceMode.Gamepad ? "Select" : "L";
        _closeButton.Text = $"Back [{cancelHint}]";

        // 1. Formations
        _formationSection.Visible = vm.ShowFormations;
        if (vm.ShowFormations)
        {
            _formationDescLabel.Text = CombatHudFormatters.GetFormationSummary(combat.ActiveFormation);
            for (int i = 0; i < CanonicalFormations.Length; i++)
            {
                bool active = combat.ActiveFormation == CanonicalFormations[i];
                Button btn = _formationButtons[i];
                btn.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatPillStyle(active ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.AntiqueGoldMuted, bgAlpha: active ? 0.95f : 0.78f, padH: 5, padV: 3));
                btn.AddThemeStyleboxOverride("focus", UiThemeFactory.CreateCombatPillStyle(UiThemeFactory.AntiqueGoldBright, bgAlpha: 0.98f, padH: 5, padV: 3));
                btn.AddThemeColorOverride("font_color", active ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextLight);
            }
        }

        // 2. Reserve Vent shortcut
        _ventShortcutButton.Visible = vm.CanUseReserveVents;
        if (vm.CanUseReserveVents)
        {
            bool canOpenNow = vm.ShowReserveVentPill;
            _ventShortcutButton.Disabled = !canOpenNow;
            _ventShortcutButton.Text = combat.QueuedReserveVent is not null
                ? $"✦ Reserve Vent (Queued) [{ventHint}]"
                : (canOpenNow
                    ? $"✦ Reserve Vent [{ventHint}]"
                    : $"✦ Reserve Vent (Need {vm.MinAvailableVentCost}% Strain)");
        }

        // 3. Charge & Auto-Execute
        _chargeButton.Text = vm.IsChargeActive
            ? $"Stop Charge [{chargeHint}]"
            : $"Charge (Auto-Atk) [{chargeHint}]";
        _autoExecuteButton.Text = vm.AutoExecuteEnabled ? "Auto-Execute: ON" : "Auto-Execute: OFF";
        _autoExecuteButton.AddThemeColorOverride("font_color", vm.AutoExecuteEnabled ? UiThemeFactory.HpGreen : UiThemeFactory.TextMuted);

        // 4. Flee & Combat Log
        _fleeButton.Disabled = vm.IsBossFight;
        _fleeButton.Text = vm.IsBossFight ? "Flee [Boss Locked]" : "Flee Battle";
        _fleeButton.TooltipText = vm.IsBossFight
            ? "Cannot flee from a Boss encounter."
            : "Withdraw safely from battle.";
        _logToggleButton.Text = isLogOpen ? $"Hide Log [{logHint}]" : $"Combat Log [{logHint}]";

        // 5. Practice Golem Drill Section (ONLY on pack_haven_golem)
        _golemSection.Visible = vm.IsGolemFight;
        if (vm.IsGolemFight)
        {
            string curMode = game.Haven.PracticeGolemMode ?? "neutral";
            for (int i = 0; i < PracticeGolemModes.Length; i++)
            {
                bool active = string.Equals(curMode, PracticeGolemModes[i].ModeId, StringComparison.OrdinalIgnoreCase);
                Button btn = _golemModeButtons[i];
                btn.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatPillStyle(active ? UiThemeFactory.DraconicAzure : UiThemeFactory.AntiqueGoldMuted, bgAlpha: active ? 0.95f : 0.78f, padH: 5, padV: 3));
                btn.AddThemeStyleboxOverride("focus", UiThemeFactory.CreateCombatPillStyle(UiThemeFactory.AntiqueGoldBright, bgAlpha: 0.98f, padH: 5, padV: 3));
                btn.AddThemeColorOverride("font_color", active ? UiThemeFactory.DraconicAzure : UiThemeFactory.TextLight);
            }
        }

        // Size drawer cleanly to content
        float h = 152.0f + (vm.ShowFormations ? 76.0f : 0.0f) + (vm.CanUseReserveVents ? 36.0f : 0.0f) + (vm.IsGolemFight ? 92.0f : 0.0f);
        h = Math.Clamp(h, 168.0f, 360.0f);
        OffsetTop = -(160.0f + h);
        OffsetBottom = -160.0f;

        RebuildFocusOrder();
        SetFocusActive(true);
        if (grabFocus && _focusOrder.Count > 0)
        {
            _focusOrder[0].GrabFocus();
        }
    }

    public void MoveFocus(int delta)
    {
        if (!_built || !Visible || _focusOrder.Count == 0)
        {
            return;
        }

        Control? owner = GetViewport()?.GuiGetFocusOwner();
        int idx = -1;
        for (int i = 0; i < _focusOrder.Count; i++)
        {
            if (ReferenceEquals(_focusOrder[i], owner))
            {
                idx = i;
                break;
            }
        }

        int next = idx < 0
            ? 0
            : ((idx + delta) % _focusOrder.Count + _focusOrder.Count) % _focusOrder.Count;
        _focusOrder[next].GrabFocus();
    }

    public void SetFocusActive(bool active)
    {
        if (!_built)
        {
            return;
        }

        FocusModeEnum mode = active ? FocusModeEnum.All : FocusModeEnum.None;
        for (int i = 0; i < _formationButtons.Length; i++)
        {
            _formationButtons[i].FocusMode = active && _formationSection.Visible ? mode : FocusModeEnum.None;
        }

        _ventShortcutButton.FocusMode = active && _ventShortcutButton.Visible && !_ventShortcutButton.Disabled ? mode : FocusModeEnum.None;
        _chargeButton.FocusMode = active ? mode : FocusModeEnum.None;
        _autoExecuteButton.FocusMode = active ? mode : FocusModeEnum.None;
        _fleeButton.FocusMode = active && !_fleeButton.Disabled ? mode : FocusModeEnum.None;
        _logToggleButton.FocusMode = active ? mode : FocusModeEnum.None;

        for (int i = 0; i < _golemModeButtons.Length; i++)
        {
            _golemModeButtons[i].FocusMode = active && _golemSection.Visible ? mode : FocusModeEnum.None;
        }

        _golemRetreatButton.FocusMode = active && _golemSection.Visible ? mode : FocusModeEnum.None;
    }

    private void RebuildFocusOrder()
    {
        _focusOrder.Clear();
        if (_formationSection.Visible)
        {
            for (int i = 0; i < _formationButtons.Length; i++) _focusOrder.Add(_formationButtons[i]);
        }

        if (_ventShortcutButton.Visible && !_ventShortcutButton.Disabled) _focusOrder.Add(_ventShortcutButton);
        _focusOrder.Add(_chargeButton);
        _focusOrder.Add(_autoExecuteButton);
        if (!_fleeButton.Disabled) _focusOrder.Add(_fleeButton);
        _focusOrder.Add(_logToggleButton);

        if (_golemSection.Visible)
        {
            for (int i = 0; i < _golemModeButtons.Length; i++) _focusOrder.Add(_golemModeButtons[i]);
            _focusOrder.Add(_golemRetreatButton);
        }
    }

    private Button CreateActionRowButton(string name, string text, Color accent, string help, Action onPressed)
    {
        var btn = new Button
        {
            Name = name,
            Text = text,
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(0.0f, 32.0f),
            TooltipText = help,
            FocusMode = FocusModeEnum.All
        };
        btn.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        btn.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatCommandRowStyle(false, accent));
        btn.AddThemeStyleboxOverride("hover", UiThemeFactory.CreateCombatCommandRowStyle(true, accent));
        btn.AddThemeStyleboxOverride("focus", UiThemeFactory.CreateCombatCommandRowStyle(true, UiThemeFactory.AntiqueGoldBright));
        btn.AddThemeColorOverride("font_color", accent);
        btn.Pressed += onPressed;
        btn.FocusEntered += () => HelpTextChanged?.Invoke(help);
        return btn;
    }
}

/// <summary>
/// Opt-in scrollable Combat Log drawer toggled strictly via <c>[L]</c>, <c>☰</c>, or <c>CombatTacticsDrawer</c>.
/// Never pinned permanently over the 3D battle stage!
/// </summary>
internal sealed partial class CombatLogDrawerWidget : PanelContainer
{
    public event Action? CloseRequested;
    public event Action? ExactMathToggled;

    private readonly List<string> _lines = new(64);
    private Label _headerLabel = null!;
    private Button _mathToggleButton = null!;
    private Button _closeButton = null!;
    private RichTextLabel _bodyRich = null!;
    private bool _built;

    public bool IsOpen => _built && Visible;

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

        Name = "CombatLogDrawer";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AnchorLeft = 1.0f;
        AnchorRight = 1.0f;
        AnchorTop = 0.0f;
        AnchorBottom = 0.0f;
        OffsetLeft = -444.0f;
        OffsetRight = -12.0f;
        OffsetTop = 56.0f;
        OffsetBottom = 416.0f;
        CustomMinimumSize = new Vector2(432.0f, 360.0f);
        AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatInspectStyle(UiThemeFactory.AntiqueGold));

        var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 6);
        AddChild(vbox);

        var hdr = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        hdr.AddThemeConstantOverride("separation", 6);
        vbox.AddChild(hdr);

        _headerLabel = new Label
        {
            Text = "Combat Log",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = UiThemeFactory.AntiqueGoldBright,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _headerLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatHeaderFontSize);
        hdr.AddChild(_headerLabel);

        _mathToggleButton = new Button
        {
            Name = "BtnLogExactMath",
            Text = "Details: OFF",
            CustomMinimumSize = new Vector2(106.0f, 28.0f),
            FocusMode = FocusModeEnum.None
        };
        _mathToggleButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        _mathToggleButton.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatCommandRowStyle(false, UiThemeFactory.DraconicAzure));
        _mathToggleButton.Pressed += () => ExactMathToggled?.Invoke();
        hdr.AddChild(_mathToggleButton);

        _closeButton = new Button
        {
            Name = "BtnLogClose",
            Text = "✕",
            CustomMinimumSize = new Vector2(34.0f, 28.0f),
            FocusMode = FocusModeEnum.None
        };
        _closeButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        _closeButton.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatCommandRowStyle(false, UiThemeFactory.TextMuted));
        _closeButton.Pressed += () => CloseRequested?.Invoke();
        hdr.AddChild(_closeButton);

        vbox.AddChild(new HSeparator());

        _bodyRich = new RichTextLabel
        {
            BbcodeEnabled = true,
            ScrollFollowing = true,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SelectionEnabled = false
        };
        _bodyRich.AddThemeFontSizeOverride("normal_font_size", UiThemeFactory.CombatBodyFontSize);
        _bodyRich.AddThemeFontSizeOverride("bold_font_size", UiThemeFactory.CombatBodyFontSize);
        vbox.AddChild(_bodyRich);

        _built = true;
    }

    public void AppendMessage(string message, Color? accent = null)
    {
        EnsureBuilt();
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        string hex = (accent ?? UiThemeFactory.TextLight).ToHtml(false);
        _lines.Add($"[color=#{hex}]{CombatHudFormatters.EscapeBbCode(message)}[/color]");
        if (_lines.Count > 60)
        {
            _lines.RemoveAt(0);
        }
    }

    public void Clear()
    {
        _lines.Clear();
        if (_built)
        {
            _bodyRich.Text = string.Empty;
        }
    }

    public void SetOpen(bool open, CombatState? combat, GameState? game)
    {
        EnsureBuilt();
        Visible = open;
        if (open && combat is not null && game is not null)
        {
            Refresh(combat, game);
        }
    }

    public void Refresh(CombatState combat, GameState game)
    {
        EnsureBuilt();
        if (!Visible)
        {
            return;
        }

        bool showMath = game.ShowExactMathLog;
        _headerLabel.Text = showMath ? "Combat Log + Telemetry" : "Combat Log";
        _mathToggleButton.Text = showMath ? "Details: ON" : "Details: OFF";
        _mathToggleButton.AddThemeColorOverride("font_color", showMath ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextMuted);

        var sb = new StringBuilder();
        if (showMath)
        {
            IReadOnlyList<TelemetryEvent> recent = game.Telemetry.GetRecent(20);
            for (int i = 0; i < recent.Count; i++)
            {
                TelemetryEvent ev = recent[i];
                Color col = ev.EventType switch
                {
                    TelemetryEventType.Combo => UiThemeFactory.AntiqueGoldBright,
                    TelemetryEventType.ReserveVent or TelemetryEventType.ReserveAssist => UiThemeFactory.DraconicAzure,
                    TelemetryEventType.Overburn => UiThemeFactory.StrainOverburn,
                    TelemetryEventType.SkillLearned or TelemetryEventType.InsightGain => new Color("#6EEBFF"),
                    TelemetryEventType.DisruptBreak or TelemetryEventType.ExTurn => UiThemeFactory.HpGreen,
                    _ => UiThemeFactory.ParchmentWarm
                };
                sb.AppendLine($"[color=#{col.ToHtml(false)}][R{ev.RoundNumber} {ev.EventType}] {CombatHudFormatters.EscapeBbCode(ev.Summary)}[/color]");
            }

            if (combat.RoundLog.Count > 0)
            {
                sb.AppendLine("[color=#8C99AA]--- Round Log ---[/color]");
                int start = Math.Max(0, combat.RoundLog.Count - 12);
                for (int i = start; i < combat.RoundLog.Count; i++)
                {
                    CombatLogEntry entry = combat.RoundLog[i];
                    sb.AppendLine($"[color=#E6D6B8]R{entry.RoundNumber} {CombatHudFormatters.EscapeBbCode(entry.Message)}[/color]");
                }
            }
        }
        else
        {
            for (int i = 0; i < _lines.Count; i++)
            {
                sb.AppendLine(_lines[i]);
            }

            if (_lines.Count == 0 && combat.RoundLog.Count > 0)
            {
                int start = Math.Max(0, combat.RoundLog.Count - 14);
                for (int i = start; i < combat.RoundLog.Count; i++)
                {
                    sb.AppendLine($"[color=#F5EFE2]{CombatHudFormatters.EscapeBbCode(combat.RoundLog[i].Message)}[/color]");
                }
            }
        }

        _bodyRich.Text = sb.ToString();
    }
}
