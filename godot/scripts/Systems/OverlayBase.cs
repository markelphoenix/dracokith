using Dracokith.App;
using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.Systems;

/// <summary>
/// Shared base class for all 6 cozy meta-loop, codex/mentor, dialogue, and world map overlays.
/// Implements the locked integration contract for <c>MainController</c> and <c>HeadlessSmokeTest</c>.
/// </summary>
public abstract partial class OverlayBase : Control
{
    private bool _uiBuilt;
    private bool _subscribedToSession;
    private bool _suppressStateRefresh;
    private Control? _pendingFocusTarget;

    protected ColorRect? _shellBackdrop;
    protected MarginContainer? _shellOuterMargin;
    protected PanelContainer? _shellMainFrame;
    protected Button? _shellCloseButton;

    [Signal]
    public delegate void OverlayClosedEventHandler();

    /// <summary>
    /// Canonical overlay identifier (<c>"campfire"</c>, <c>"fishing"</c>, <c>"haven"</c>,
    /// <c>"codex_mentor"</c>, <c>"dialogue"</c>, <c>"world_map"</c>).
    /// </summary>
    public abstract string OverlayId { get; }

    /// <summary>
    /// Whether this overlay is currently open and accepting input.
    /// </summary>
    public bool IsOverlayOpen { get; protected set; }

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        Theme = UiThemeFactory.GetSharedTheme();
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        IsOverlayOpen = false;

        EnsureUiBuilt();
        SubscribeSessionSignals();
    }

    public override void _ExitTree()
    {
        UnsubscribeSessionSignals();
        if (IsOverlayOpen)
        {
            ProceduralAudioEngine.Instance?.StopFishingBeat();
            IsOverlayOpen = false;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || !IsOverlayOpen)
        {
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.Cancel) && CanCloseOnCancel())
        {
            PlayCancel();
            GetViewport()?.SetInputAsHandled();
            CloseOverlay();
        }
    }

    /// <summary>
    /// Opens this overlay, refreshes its live UI from <see cref="GameSession.Instance"/>,
    /// and assigns initial keyboard/gamepad focus.
    /// </summary>
    public virtual void OpenOverlay(string contextId = "")
    {
        EnsureUiBuilt();
        SubscribeSessionSignals();

        Visible = true;

        _suppressStateRefresh = true;
        try
        {
            OnOverlayOpened(contextId ?? string.Empty);
        }
        finally
        {
            _suppressStateRefresh = false;
        }

        IsOverlayOpen = true;
        RefreshContent();
        RequestInitialFocus(GetInitialFocusControl());
    }

    /// <summary>
    /// Stops any active Fishing beat, hides the overlay, and emits <see cref="SignalName.OverlayClosed"/>.
    /// </summary>
    public virtual void CloseOverlay()
    {
        ProceduralAudioEngine.Instance?.StopFishingBeat();

        if (!IsOverlayOpen && !Visible)
        {
            return;
        }

        OnOverlayClosing();
        _pendingFocusTarget = null;
        IsOverlayOpen = false;
        Visible = false;
        EmitSignal(SignalName.OverlayClosed);
    }

    /// <summary>
    /// Builds the overlay's static UI hierarchy once inside <see cref="_Ready"/> or first open.
    /// </summary>
    protected abstract void BuildUi();

    /// <summary>
    /// Re-populates dynamic widgets from live <see cref="GameSession.Instance"/> state.
    /// </summary>
    protected abstract void RefreshContent();

    /// <summary>
    /// Hook invoked when <see cref="OpenOverlay"/> runs with an optional context identifier.
    /// </summary>
    protected virtual void OnOverlayOpened(string contextId)
    {
    }

    /// <summary>
    /// Hook invoked immediately before hiding the overlay inside <see cref="CloseOverlay"/>.
    /// </summary>
    protected virtual void OnOverlayClosing()
    {
    }

    /// <summary>
    /// Override to return the primary interactive control that should receive focus when opened.
    /// </summary>
    protected virtual Control? GetInitialFocusControl() => null;

    /// <summary>
    /// Override to intercept <c>cancel</c> (Escape / Joypad B) when a sub-mode handles Back first.
    /// </summary>
    protected virtual bool CanCloseOnCancel() => true;

    /// <summary>
    /// Hook invoked when <see cref="GameSession.StateChanged"/> fires while this overlay is visible.
    /// </summary>
    protected virtual void OnSessionStateChanged()
    {
        if (Visible && IsOverlayOpen)
        {
            RefreshContent();
        }
    }

    protected void EnsureUiBuilt()
    {
        if (_uiBuilt)
        {
            return;
        }

        _uiBuilt = true;
        BuildUi();
    }

    protected bool TryGetSession(out GameSession session)
    {
        GameSession? current = GameSession.Instance;
        if (current is not null && current.IsInitialized && current.Db is not null && current.State is not null)
        {
            session = current;
            return true;
        }

        session = null!;
        return false;
    }

    protected void RequestInitialFocus(Control? target)
    {
        _pendingFocusTarget = target;
        if (target is null)
        {
            return;
        }

        if (IsInsideTree())
        {
            CallDeferred(MethodName.ApplyPendingFocus);
        }
    }

    /// <summary>
    /// Ensures keyboard/gamepad focus resides on a valid, visible, enabled control inside this overlay.
    /// Called when a higher-priority modal (such as the F1 Debug Overlay) closes over an open overlay
    /// whose previously focused dynamic control may have been rebuilt or hidden.
    /// </summary>
    public void EnsureFocusInsideOverlay()
    {
        if (!Visible || !IsOverlayOpen || IsDebugOverlayOpen())
        {
            return;
        }

        Control? currentOwner = GetViewport()?.GuiGetFocusOwner();
        if (IsValidFocusableControlInOverlay(currentOwner))
        {
            _pendingFocusTarget = null;
            return;
        }

        Control? candidate = null;
        if (IsValidFocusableControlInOverlay(_pendingFocusTarget))
        {
            candidate = _pendingFocusTarget;
        }
        else
        {
            Control? initial = GetInitialFocusControl();
            if (IsValidFocusableControlInOverlay(initial))
            {
                candidate = initial;
            }
            else if (IsValidFocusableControlInOverlay(_shellCloseButton))
            {
                candidate = _shellCloseButton;
            }
        }

        _pendingFocusTarget = null;
        if (candidate is not null)
        {
            candidate.GrabFocus();
        }
    }

    private bool IsDebugOverlayOpen() =>
        GetTree()?.CurrentScene is MainController { DebugOverlay.IsOpen: true };

    private bool IsValidFocusableControlInOverlay(Control? control)
    {
        if (control is null ||
            !GodotObject.IsInstanceValid(control) ||
            !control.IsInsideTree() ||
            !control.IsVisibleInTree() ||
            control.FocusMode == FocusModeEnum.None ||
            (!ReferenceEquals(control, this) && !IsAncestorOf(control)))
        {
            return false;
        }

        return control is not BaseButton { Disabled: true };
    }

    private void ApplyPendingFocus()
    {
        if (!Visible || !IsOverlayOpen)
        {
            return;
        }

        if (IsDebugOverlayOpen())
        {
            // Keep _pendingFocusTarget cached so dynamically rebuilt controls can receive focus once F1 closes.
            return;
        }

        Control? target = _pendingFocusTarget;
        _pendingFocusTarget = null;
        TryGrabFocusSafe(target);
    }

    protected static void TryGrabFocusSafe(Control? control)
    {
        if (control is not null &&
            GodotObject.IsInstanceValid(control) &&
            control.IsInsideTree() &&
            control.IsVisibleInTree() &&
            control.FocusMode != FocusModeEnum.None &&
            control is not BaseButton { Disabled: true })
        {
            control.GrabFocus();
        }
    }

    private void SubscribeSessionSignals()
    {
        if (_subscribedToSession || GameSession.Instance is null || !GodotObject.IsInstanceValid(GameSession.Instance))
        {
            return;
        }

        GameSession.Instance.StateChanged += HandleSessionStateChanged;
        _subscribedToSession = true;
    }

    private void UnsubscribeSessionSignals()
    {
        if (!_subscribedToSession)
        {
            return;
        }

        if (GameSession.Instance is not null && GodotObject.IsInstanceValid(GameSession.Instance))
        {
            GameSession.Instance.StateChanged -= HandleSessionStateChanged;
        }

        _subscribedToSession = false;
    }

    protected void RunWithoutAutoRefresh(Action action)
    {
        bool previous = _suppressStateRefresh;
        _suppressStateRefresh = true;
        try
        {
            action();
        }
        finally
        {
            _suppressStateRefresh = previous;
        }
    }

    private void HandleSessionStateChanged()
    {
        if (_suppressStateRefresh || !GodotObject.IsInstanceValid(this) || !Visible || !IsOverlayOpen)
        {
            return;
        }

        OnSessionStateChanged();
    }

    // =========================================================================
    // Shared Audio & UI Construction Helpers
    // =========================================================================

    protected static void PlayConfirm() => ProceduralAudioEngine.Instance?.PlayUiConfirm();
    protected static void PlayCancel() => ProceduralAudioEngine.Instance?.PlayUiCancel();
    protected static void PlayMove() => ProceduralAudioEngine.Instance?.PlayUiMove();

    protected void BuildStandardShell(
        string title,
        string subtitle,
        out VBoxContainer bodyRoot,
        out Button closeButton,
        out Label subtitleLabel,
        out Label statusLabel,
        int marginH = 26,
        int marginV = 18)
    {
        var backdrop = new ColorRect
        {
            Name = "Backdrop",
            Color = new Color(0.05f, 0.07f, 0.11f, 0.84f),
            MouseFilter = MouseFilterEnum.Stop
        };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);
        _shellBackdrop = backdrop;

        var outerMargin = new MarginContainer
        {
            Name = "OuterMargin"
        };
        outerMargin.SetAnchorsPreset(LayoutPreset.FullRect);
        outerMargin.AddThemeConstantOverride("margin_left", marginH);
        outerMargin.AddThemeConstantOverride("margin_right", marginH);
        outerMargin.AddThemeConstantOverride("margin_top", marginV);
        outerMargin.AddThemeConstantOverride("margin_bottom", marginV);
        AddChild(outerMargin);
        _shellOuterMargin = outerMargin;

        var frame = new PanelContainer
        {
            Name = "MainFrame",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        outerMargin.AddChild(frame);
        _shellMainFrame = frame;

        var mainVBox = new VBoxContainer
        {
            Name = "MainVBox",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        mainVBox.AddThemeConstantOverride("separation", 8);
        frame.AddChild(mainVBox);

        var headerRow = new HBoxContainer
        {
            Name = "HeaderRow",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        headerRow.AddThemeConstantOverride("separation", 12);
        mainVBox.AddChild(headerRow);

        var titleCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        titleCol.AddThemeConstantOverride("separation", 2);
        headerRow.AddChild(titleCol);

        var titleLbl = new Label
        {
            Text = title,
            AutowrapMode = TextServer.AutowrapMode.Off
        };
        titleLbl.AddThemeFontSizeOverride("font_size", 24);
        titleLbl.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
        titleCol.AddChild(titleLbl);

        subtitleLabel = new Label
        {
            Text = subtitle,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        subtitleLabel.AddThemeFontSizeOverride("font_size", 14);
        subtitleLabel.AddThemeColorOverride("font_color", UiThemeFactory.TextMuted);
        titleCol.AddChild(subtitleLabel);

        var rightHeader = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.End
        };
        rightHeader.AddThemeConstantOverride("separation", 10);
        headerRow.AddChild(rightHeader);

        var statusPanel = CreateStyledCard(UiThemeFactory.AntiqueGoldMuted, UiThemeFactory.SlateDark, padH: 10, padV: 6);
        statusPanel.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        rightHeader.AddChild(statusPanel);

        statusLabel = new Label
        {
            Text = string.Empty,
            VerticalAlignment = VerticalAlignment.Center
        };
        statusLabel.AddThemeFontSizeOverride("font_size", 14);
        statusLabel.AddThemeColorOverride("font_color", UiThemeFactory.ParchmentLight);
        statusPanel.AddChild(statusLabel);

        closeButton = new Button
        {
            Text = "Close [Esc / B]",
            CustomMinimumSize = new Vector2(142, 38),
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        closeButton.Pressed += () =>
        {
            PlayCancel();
            CloseOverlay();
        };
        rightHeader.AddChild(closeButton);
        _shellCloseButton = closeButton;

        mainVBox.AddChild(new HSeparator());

        bodyRoot = new VBoxContainer
        {
            Name = "BodyRoot",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        bodyRoot.AddThemeConstantOverride("separation", 8);
        mainVBox.AddChild(bodyRoot);
    }

    protected void SetShellVisible(bool visible, bool blockUnderlyingClicks = true)
    {
        if (_shellBackdrop is not null && GodotObject.IsInstanceValid(_shellBackdrop))
        {
            _shellBackdrop.Visible = visible;
        }

        if (_shellOuterMargin is not null && GodotObject.IsInstanceValid(_shellOuterMargin))
        {
            _shellOuterMargin.Visible = visible;
        }

        MouseFilter = blockUnderlyingClicks ? MouseFilterEnum.Stop : MouseFilterEnum.Pass;
    }

    protected static PanelContainer CreateStyledCard(
        Color? borderColor = null,
        Color? bgColor = null,
        int padH = 10,
        int padV = 8,
        int borderWidth = 2)
    {
        var box = new StyleBoxFlat
        {
            BgColor = bgColor ?? new Color(UiThemeFactory.SlateElevated, 0.92f),
            BorderColor = borderColor ?? UiThemeFactory.AntiqueGoldMuted,
            BorderWidthLeft = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5,
            ContentMarginLeft = padH,
            ContentMarginRight = padH,
            ContentMarginTop = padV,
            ContentMarginBottom = padV,
            AntiAliasing = true
        };

        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", box);
        return panel;
    }

    protected static PanelContainer CreateParchmentPanel(int padH = 14, int padV = 10)
    {
        StyleBoxFlat style = UiThemeFactory.CreateParchmentCardStyle();
        style.ContentMarginLeft = padH;
        style.ContentMarginRight = padH;
        style.ContentMarginTop = padV;
        style.ContentMarginBottom = padV;
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", style);
        return panel;
    }

    protected static PanelContainer CreateBadge(string text, Color accentColor, int fontSize = 12)
    {
        var panel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        panel.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(accentColor));

        var lbl = new Label
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center
        };
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        lbl.AddThemeColorOverride("font_color", UiThemeFactory.TextLight);
        panel.AddChild(lbl);
        return panel;
    }

    protected static Label CreateSectionTitle(string text, Color? color = null, int fontSize = 18)
    {
        var lbl = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        lbl.AddThemeColorOverride("font_color", color ?? UiThemeFactory.AntiqueGoldBright);
        return lbl;
    }

    protected static Label CreateBodyLabel(string text, Color? color = null, int fontSize = 14)
    {
        var lbl = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        lbl.AddThemeColorOverride("font_color", color ?? UiThemeFactory.TextLight);
        return lbl;
    }

    protected static TextureRect CreatePortraitRect(
        string actorId,
        BalanceDatabase? db,
        int size = 72,
        string expression = "neutral")
    {
        var rect = new TextureRect
        {
            Texture = ProceduralSpriteFactory.GetPortraitCard(actorId, db, expression),
            CustomMinimumSize = new Vector2(size, size),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        ProceduralSpriteFactory.ApplyNearestFilter(rect);
        return rect;
    }

    protected static ProgressBar CreateColoredBar(double value, double max, Color fillColor, int height = 18)
    {
        var bar = new ProgressBar
        {
            MinValue = 0.0,
            MaxValue = Math.Max(1.0, max),
            Value = Math.Clamp(value, 0.0, Math.Max(1.0, max)),
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(80, height),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        bar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(fillColor));
        return bar;
    }

    protected static void ClearChildren(Node container)
    {
        for (int i = container.GetChildCount() - 1; i >= 0; i--)
        {
            Node child = container.GetChild(i);
            container.RemoveChild(child);
            child.QueueFree();
        }
    }

    protected static string ResolveItemName(BalanceDatabase db, string itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return "None";
        }

        if (db.Equipment.TryGetValue(itemId, out EquipmentDefinition? eq)) return eq.Name;
        if (db.Consumables.TryGetValue(itemId, out ConsumableDefinition? con)) return con.Name;
        if (db.Reagents.TryGetValue(itemId, out ReagentDefinition? r)) return r.Name;
        if (db.FishingRods.TryGetValue(itemId, out FishingRodDefinition? rod)) return rod.Name;
        if (db.FishingLures.TryGetValue(itemId, out FishingLureDefinition? lure)) return lure.Name;
        if (db.FishSpecies.TryGetValue(itemId, out FishSpeciesDefinition? fish)) return fish.Name;
        if (db.Meals.TryGetValue(itemId, out MealDefinition? meal)) return meal.Name;
        if (db.Skills.TryGetValue(itemId, out SkillDefinition? skill)) return skill.Name;
        if (db.Chassis.TryGetValue(itemId, out ChassisDefinition? ch)) return ch.Name;
        if (db.Affinities.TryGetValue(itemId, out AffinityDefinition? af)) return af.Name;
        if (db.Catalysts.TryGetValue(itemId, out CatalystDefinition? ca)) return ca.Name;
        return itemId;
    }

    protected static string ResolveItemDescription(BalanceDatabase db, string itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return string.Empty;
        }

        if (db.Equipment.TryGetValue(itemId, out EquipmentDefinition? eq)) return eq.Description ?? string.Empty;
        if (db.Consumables.TryGetValue(itemId, out ConsumableDefinition? con)) return con.Description ?? string.Empty;
        if (db.Reagents.TryGetValue(itemId, out ReagentDefinition? r)) return r.Description ?? string.Empty;
        if (db.FishingRods.TryGetValue(itemId, out FishingRodDefinition? rod)) return rod.Description ?? string.Empty;
        if (db.FishingLures.TryGetValue(itemId, out FishingLureDefinition? lure)) return lure.Description ?? string.Empty;
        if (db.FishSpecies.TryGetValue(itemId, out FishSpeciesDefinition? fish)) return fish.Description ?? string.Empty;
        if (db.Meals.TryGetValue(itemId, out MealDefinition? meal)) return meal.Description ?? string.Empty;
        return string.Empty;
    }

    protected static string ResolveActorDisplayName(BalanceDatabase db, string? actorId)
    {
        if (string.IsNullOrWhiteSpace(actorId))
        {
            return "Narrator";
        }

        if (db.Heroes.TryGetValue(actorId, out HeroDefinition? hero)) return hero.Name;
        if (db.Mentors.TryGetValue(actorId, out MentorDefinition? mentor)) return mentor.Name;
        if (db.Npcs.TryGetValue(actorId, out NpcDefinition? npc)) return npc.Name;
        if (db.HavenResidents.TryGetValue(actorId, out HavenResidentDefinition? res)) return res.Name;
        if (db.Enemies.TryGetValue(actorId, out EnemyDefinition? enemy)) return enemy.Name;

        return actorId switch
        {
            "archon_solvayne" => "Archon Solvayne",
            _ => actorId
        };
    }

    protected static string FormatSignedDelta(int value) => value >= 0 ? $"+{value}" : value.ToString();

    protected static string FormatStatBlockNonZero(StatBlock stats, bool includeSign = true)
    {
        var parts = new List<string>(8);
        if (stats.Hp != 0) parts.Add($"HP {(includeSign ? FormatSignedDelta(stats.Hp) : stats.Hp)}");
        if (stats.Ap != 0) parts.Add($"AP {(includeSign ? FormatSignedDelta(stats.Ap) : stats.Ap)}");
        if (stats.Pwr != 0) parts.Add($"PWR {(includeSign ? FormatSignedDelta(stats.Pwr) : stats.Pwr)}");
        if (stats.Def != 0) parts.Add($"DEF {(includeSign ? FormatSignedDelta(stats.Def) : stats.Def)}");
        if (stats.Int != 0) parts.Add($"INT {(includeSign ? FormatSignedDelta(stats.Int) : stats.Int)}");
        if (stats.Mdef != 0) parts.Add($"MDEF {(includeSign ? FormatSignedDelta(stats.Mdef) : stats.Mdef)}");
        if (stats.Agl != 0) parts.Add($"AGL {(includeSign ? FormatSignedDelta(stats.Agl) : stats.Agl)}");
        if (stats.Lck != 0) parts.Add($"LCK {(includeSign ? FormatSignedDelta(stats.Lck) : stats.Lck)}");
        return parts.Count > 0 ? string.Join("  ", parts) : "Balanced (+0)";
    }

    protected static string FormatMealBuffSummary(MealBuffSpec buffs)
    {
        var parts = new List<string>(6);
        if (Math.Abs(buffs.AllStatsMult - 1.0) > 0.001)
            parts.Add($"+{(int)Math.Round((buffs.AllStatsMult - 1.0) * 100)}% All Stats");
        if (Math.Abs(buffs.MaxHpMult - 1.0) > 0.001)
            parts.Add($"+{(int)Math.Round((buffs.MaxHpMult - 1.0) * 100)}% MaxHP");
        if (Math.Abs(buffs.StrainGainMult - 1.0) > 0.001)
            parts.Add($"{(int)Math.Round((buffs.StrainGainMult - 1.0) * 100)}% Strain Gain");
        if (buffs.BackRowCpBonus > 0.0)
            parts.Add($"+{(int)Math.Round(buffs.BackRowCpBonus * 100)}% Back-Row CP");
        if (buffs.ResistElement.HasValue)
            parts.Add($"{buffs.ResistElement.Value} Resist");
        if (buffs.GuardInsightBonus > 0)
            parts.Add($"+{buffs.GuardInsightBonus} Guard Insight Pip");
        if (buffs.ComboDmgBonus > 0.0)
            parts.Add($"+{(int)Math.Round(buffs.ComboDmgBonus * 100)}% Combo DMG");

        return parts.Count > 0 ? string.Join(" | ", parts) : "No active meal buffs";
    }
}
