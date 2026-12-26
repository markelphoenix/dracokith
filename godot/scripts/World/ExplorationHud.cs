using Dracokith.App;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Godot;

namespace Dracokith.World;

/// <summary>
/// Compact, non-intrusive 2.5D exploration HUD displaying active Zone name, Field Leader portrait +
/// Field Verb (<c>Q/X</c> or <c>L1/R1</c>), 1-line Current Objective Banner, progressively revealed
/// Lingering Delve Strain gauge, Active Camp Meal badge, Haven Ticks, Zenny, dynamic proximity
/// interaction banner, and crisp control hint bar.
/// </summary>
public partial class ExplorationHud : CanvasLayer
{
    private Control _rootControl = null!;
    private PanelContainer _topLeftPanel = null!;
    private Label _zoneNameLabel = null!;
    private Label _zoneSubtitleLabel = null!;
    private TextureRect _leaderPortraitRect = null!;
    private Label _leaderNameLabel = null!;
    private PanelContainer _leaderVerbBadge = null!;
    private Label _leaderVerbLabel = null!;
    private Button _swapLeaderButton = null!;

    private PanelContainer _objectivePanel = null!;
    private Label _objectivePinLabel = null!;
    private Label _objectiveLabel = null!;

    private PanelContainer _topRightPanel = null!;
    private HBoxContainer _strainHeader = null!;
    private ProgressBar _strainBar = null!;
    private Label _strainValueLabel = null!;
    private PanelContainer _mealBadge = null!;
    private Label _mealBadgeLabel = null!;
    private Label _havenTicksLabel = null!;
    private Label _zennyLabel = null!;
    private PanelContainer _modeBadge = null!;
    private Label _modeBadgeLabel = null!;

    private PanelContainer _contextPromptPanel = null!;
    private Label _contextPromptLabel = null!;
    private Label _hintsLabel = null!;
    private Button _campOrMapButton = null!;
    private Button _mapButton = null!;
    private Button _codexButton = null!;

    private string _activeZoneId = "zone_pastoral_valley";
    private string _activeZoneRegisterText = "Register 1 • Pastoral Vale";
    private bool _sessionSignalConnected;

    public Action? OnCampOrMapClicked { get; set; }

    public Action? OnCodexMentorsClicked { get; set; }

    public Action? OnWorldMapClicked { get; set; }

    public Action? OnCycleLeaderClicked { get; set; }

    public string CurrentObjectiveText => _objectiveLabel?.Text ?? string.Empty;

    public bool IsObjectiveBannerVisible => _objectivePanel is not null && _objectivePanel.Visible;

    public bool IsStrainVisible => _strainBar is not null && _strainBar.Visible;

    public bool IsMealBadgeVisible => _mealBadge is not null && _mealBadge.Visible;

    public bool IsHavenTicksVisible => _havenTicksLabel is not null && _havenTicksLabel.Visible;

    public override void _Ready()
    {
        Name = "ExplorationHud";
        Layer = 5;
        BuildUi();
        ConnectSessionSignals();
        Refresh();
    }

    public override void _ExitTree()
    {
        DisconnectSessionSignals();
    }

    private void ConnectSessionSignals()
    {
        GameSession? session = GameSession.Instance;
        if (_sessionSignalConnected || session is null || !GodotObject.IsInstanceValid(session))
        {
            return;
        }

        session.StateChanged += Refresh;
        session.StoryBeatCompleted += OnStoryBeatCompleted;
        _sessionSignalConnected = true;
    }

    private void DisconnectSessionSignals()
    {
        GameSession? session = GameSession.Instance;
        if (!_sessionSignalConnected || session is null || !GodotObject.IsInstanceValid(session))
        {
            _sessionSignalConnected = false;
            return;
        }

        session.StateChanged -= Refresh;
        session.StoryBeatCompleted -= OnStoryBeatCompleted;
        _sessionSignalConnected = false;
    }

    private void OnStoryBeatCompleted(string _)
    {
        Refresh();
    }

    public void SetZoneHeader(string zoneId, string zoneName, string registerSubtitle)
    {
        _activeZoneId = zoneId;
        _activeZoneRegisterText = registerSubtitle;

        if (_zoneNameLabel is not null)
        {
            _zoneNameLabel.Text = zoneName;
        }

        if (_zoneSubtitleLabel is not null)
        {
            _zoneSubtitleLabel.Text = registerSubtitle;
        }

        if (_campOrMapButton is not null)
        {
            _campOrMapButton.Text = string.Equals(zoneId, "zone_pastoral_valley", StringComparison.Ordinal)
                ? "[C] Campfire"
                : "[C] World Map";
        }

        _topLeftPanel?.ResetSize();
    }

    public void SetHudVisible(bool visible)
    {
        Visible = visible;
    }

    public void SetContextPrompt(string? promptText)
    {
        if (_contextPromptPanel is null || _contextPromptLabel is null)
        {
            return;
        }

        bool hasPrompt = !string.IsNullOrWhiteSpace(promptText);
        _contextPromptPanel.Visible = hasPrompt;
        if (hasPrompt)
        {
            _contextPromptLabel.Text = promptText!;
        }
    }

    public void Refresh()
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized || _rootControl is null)
        {
            return;
        }

        GameState state = session.State;

        if (session.Db.Zones.TryGetValue(_activeZoneId, out ZoneDefinition? zoneDef))
        {
            _zoneNameLabel.Text = zoneDef.Name;
            _zoneSubtitleLabel.Text = _activeZoneRegisterText;
        }

        // Active Field Leader portrait + Field Verb badge
        HeroDefinition leaderDef = session.ActiveFieldLeaderDefinition;
        HeroRuntimeState leaderState = session.ActiveFieldLeader;
        _leaderPortraitRect.Texture = ProceduralSpriteFactory.GetPortraitCard(leaderDef, "neutral");
        ProceduralSpriteFactory.ApplyNearestFilter(_leaderPortraitRect);

        _leaderNameLabel.Text = $"{leaderDef.Name}  (Lv {leaderState.Level})";
        string shortVerb = PlayerPartyController3D.FormatShortVerbName(leaderDef.FieldVerbName);
        _leaderVerbLabel.Text = $"Verb: {shortVerb}";

        Color leaderAccent = ParseHexOrFallback(leaderDef.Palette.Accent, UiThemeFactory.DraconicAzure);
        _leaderVerbBadge.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(leaderAccent));

        bool canSwapLeader = state.Party.Heroes.Count >= 2;
        _swapLeaderButton.Visible = canSwapLeader;

        // Top-Center 1-Line Current Objective Banner
        StoryObjectiveSummary? obj = StoryProgressionEngine.GetCurrentObjective(state, session.Db);
        if (obj is not null && !string.IsNullOrWhiteSpace(obj.ObjectiveText))
        {
            _objectivePanel.Visible = true;
            _objectivePinLabel.Text = obj.IsCampaignArcComplete ? "★" : "!";
            _objectiveLabel.Text = obj.ObjectiveText;
        }
        else
        {
            _objectivePanel.Visible = false;
        }

        // Progressive feature-flag disclosure
        bool showStrain = state.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom) ||
                          state.Party.DelveLingeringStrain > 0;
        bool showMeal = state.Progression.HasFeature(CanonicalFeatureFlags.CozyLoops) ||
                        !string.IsNullOrWhiteSpace(state.Party.ActiveMealId);
        bool showHaven = state.Progression.HasFeature(CanonicalFeatureFlags.HavenHub);
        bool hasCamp = state.Progression.HasFeature(CanonicalFeatureFlags.CampfireLoops);
        bool hasMentors = state.Progression.HasFeature(CanonicalFeatureFlags.MentorsCodex);
        bool hasCodex = hasMentors || state.Progression.HasFeature(CanonicalFeatureFlags.ScanCodex);
        bool inValley = string.Equals(_activeZoneId, "zone_pastoral_valley", StringComparison.Ordinal);

        // Lingering Delve Strain bar
        _strainHeader.Visible = showStrain;
        _strainBar.Visible = showStrain;
        if (showStrain)
        {
            int strain = Math.Clamp(state.Party.DelveLingeringStrain, 0, 100);
            StrainBand band = CombatDomainHelpers.GetStrainBand(strain);
            Color strainColor = UiThemeFactory.GetStrainBandColor(band);
            _strainBar.Value = strain;
            _strainBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(strainColor));
            string bandName = band switch
            {
                StrainBand.Harmonic => "Harmonic",
                StrainBand.ResonantOverdrive => "Overdrive",
                StrainBand.FeralBrink => "Feral Brink",
                StrainBand.OverburnBacklash => "Overburn",
                _ => "Harmonic"
            };
            _strainValueLabel.Text = $"Delve Strain: {strain}% ({bandName})";
            _strainValueLabel.Modulate = strainColor.Lightened(0.20f);
        }

        // Active Camp Meal badge
        _mealBadge.Visible = showMeal;
        if (showMeal)
        {
            if (!string.IsNullOrWhiteSpace(state.Party.ActiveMealId) &&
                session.Db.Meals.TryGetValue(state.Party.ActiveMealId, out MealDefinition? meal))
            {
                _mealBadgeLabel.Text = $"Meal: {meal.Name}";
                _mealBadgeLabel.Modulate = UiThemeFactory.ParchmentLight;
                _mealBadge.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(new Color("#E89B42")));
            }
            else
            {
                _mealBadgeLabel.Text = "Meal: None";
                _mealBadgeLabel.Modulate = UiThemeFactory.TextMuted;
                _mealBadge.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(UiThemeFactory.SlateHover));
            }
        }

        // Haven Ticks & Zenny
        _havenTicksLabel.Visible = showHaven;
        if (showHaven)
        {
            _havenTicksLabel.Text = $"Haven Ticks: {state.Haven.TotalBattleTicks}";
        }

        _zennyLabel.Text = $"{state.Zenny}z";

        // Difficulty / NG+ pill
        string modeText = state.IsNgPlus
            ? $"{state.DifficultyPreset} • NG+"
            : state.DifficultyPreset.ToString();
        _modeBadgeLabel.Text = modeText;
        Color modeColor = state.DifficultyPreset == DifficultyPreset.Ironbound
            ? UiThemeFactory.StrainFeral
            : (state.IsNgPlus ? new Color("#B276FF") : UiThemeFactory.AntiqueGold);
        _modeBadge.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(modeColor));

        // Progressive bottom quick-action buttons & control hints
        _campOrMapButton.Visible = !inValley || hasCamp;
        _codexButton.Visible = hasCodex;
        _codexButton.Text = hasMentors ? "[M] Codex/Mentors" : "[M] Codex";

        var hintParts = new List<string>(8)
        {
            "WASD/Stick: Move",
            "Shift/L2: Sprint",
            "E: Interact",
            "F/Click: Field Strike"
        };
        if (canSwapLeader)
        {
            hintParts.Add("Q/X: Swap Leader");
        }

        if (!inValley || hasCamp)
        {
            hintParts.Add(inValley ? "C: Camp" : "C: Map");
        }

        if (hasCodex)
        {
            hintParts.Add(hasMentors ? "M: Codex/Mentors" : "M: Codex");
        }

        hintParts.Add("F1: Playtest");
        _hintsLabel.Text = string.Join("  |  ", hintParts);

        _topLeftPanel?.ResetSize();
        _topRightPanel?.ResetSize();
    }

    private void BuildUi()
    {
        Theme sharedTheme = UiThemeFactory.GetSharedTheme();

        _rootControl = new Control
        {
            Name = "HudRoot",
            Theme = sharedTheme,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _rootControl.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_rootControl);

        // ---------------------------------------------------------------------
        // TOP-LEFT: Zone Title + Active Field Leader Portrait & Verb Badge
        // ---------------------------------------------------------------------
        _topLeftPanel = new PanelContainer
        {
            Name = "TopLeftLeaderCard",
            Position = new Vector2(14, 12),
            OffsetLeft = 14,
            OffsetTop = 12,
            OffsetRight = 318,
            CustomMinimumSize = new Vector2(304, 0),
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _topLeftPanel.AddThemeStyleboxOverride("panel", CreateCompactHudPanel());
        _rootControl.AddChild(_topLeftPanel);

        var tlVbox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        tlVbox.AddThemeConstantOverride("separation", 5);
        _topLeftPanel.AddChild(tlVbox);

        // Zone Header (stacked vertically so long zone names like "Sunken Reliquary of Veyl" never collide with Objective Banner)
        var zoneHeaderCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        zoneHeaderCol.AddThemeConstantOverride("separation", 1);
        tlVbox.AddChild(zoneHeaderCol);

        _zoneNameLabel = new Label
        {
            Text = "Alderbrook Vale",
            Modulate = UiThemeFactory.AntiqueGoldBright,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _zoneNameLabel.AddThemeFontSizeOverride("font_size", 18);
        zoneHeaderCol.AddChild(_zoneNameLabel);

        _zoneSubtitleLabel = new Label
        {
            Text = "Register 1 • Pastoral Vale",
            Modulate = UiThemeFactory.TextMuted,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Left,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _zoneSubtitleLabel.AddThemeFontSizeOverride("font_size", 12);
        zoneHeaderCol.AddChild(_zoneSubtitleLabel);

        // Leader Info Row
        var leaderRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        leaderRow.AddThemeConstantOverride("separation", 10);
        tlVbox.AddChild(leaderRow);

        _leaderPortraitRect = new TextureRect
        {
            CustomMinimumSize = new Vector2(54, 54),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        leaderRow.AddChild(_leaderPortraitRect);

        var leaderMetaVbox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        leaderMetaVbox.AddThemeConstantOverride("separation", 4);
        leaderRow.AddChild(leaderMetaVbox);

        _leaderNameLabel = new Label
        {
            Text = "Kael Vyrn (Lv 10)",
            Modulate = UiThemeFactory.TextLight,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _leaderNameLabel.AddThemeFontSizeOverride("font_size", 15);
        leaderMetaVbox.AddChild(_leaderNameLabel);

        var verbRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        verbRow.AddThemeConstantOverride("separation", 6);
        leaderMetaVbox.AddChild(verbRow);

        _leaderVerbBadge = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _leaderVerbBadge.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(UiThemeFactory.DraconicAzure));
        verbRow.AddChild(_leaderVerbBadge);

        _leaderVerbLabel = new Label
        {
            Text = "Verb: Blade Slash",
            Modulate = UiThemeFactory.ParchmentLight,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _leaderVerbLabel.AddThemeFontSizeOverride("font_size", 12);
        _leaderVerbBadge.AddChild(_leaderVerbLabel);

        _swapLeaderButton = CreateHudQuickButton("Q/X ↻");
        _swapLeaderButton.Name = "BtnSwapLeader";
        _swapLeaderButton.Pressed += () => OnCycleLeaderClicked?.Invoke();
        verbRow.AddChild(_swapLeaderButton);

        // ---------------------------------------------------------------------
        // TOP-CENTER: 1-Line Current Objective Banner
        // ---------------------------------------------------------------------
        _objectivePanel = new PanelContainer
        {
            Name = "CurrentObjectiveBanner",
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = -282,
            OffsetRight = 282,
            OffsetTop = 12,
            OffsetBottom = 50,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _objectivePanel.AddThemeStyleboxOverride("panel", CreateCompactHudPanel(padV: 5));
        _rootControl.AddChild(_objectivePanel);

        var objRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        objRow.AddThemeConstantOverride("separation", 8);
        _objectivePanel.AddChild(objRow);

        var objPinBox = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        objPinBox.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(UiThemeFactory.AntiqueGoldBright));
        objRow.AddChild(objPinBox);

        _objectivePinLabel = new Label
        {
            Text = "!",
            Modulate = UiThemeFactory.AntiqueGoldBright,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            CustomMinimumSize = new Vector2(14, 0),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _objectivePinLabel.AddThemeFontSizeOverride("font_size", 13);
        objPinBox.AddChild(_objectivePinLabel);

        _objectiveLabel = new Label
        {
            Name = "CurrentObjectiveLabel",
            Text = string.Empty,
            Modulate = UiThemeFactory.ParchmentLight,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _objectiveLabel.AddThemeFontSizeOverride("font_size", 13);
        objRow.AddChild(_objectiveLabel);

        // ---------------------------------------------------------------------
        // TOP-RIGHT: Zenny + Mode Pill + Progressive Strain / Meal / Haven Ticks
        // ---------------------------------------------------------------------
        _topRightPanel = new PanelContainer
        {
            Name = "TopRightStatusCard",
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            GrowHorizontal = Control.GrowDirection.Begin,
            OffsetLeft = -336,
            OffsetTop = 12,
            OffsetRight = -14,
            CustomMinimumSize = new Vector2(322, 0),
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _topRightPanel.AddThemeStyleboxOverride("panel", CreateCompactHudPanel());
        _rootControl.AddChild(_topRightPanel);

        var trVbox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        trVbox.AddThemeConstantOverride("separation", 5);
        _topRightPanel.AddChild(trVbox);

        var topMetaRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        topMetaRow.AddThemeConstantOverride("separation", 8);
        trVbox.AddChild(topMetaRow);

        _zennyLabel = new Label
        {
            Name = "ZennyLabel",
            Text = "250z",
            Modulate = new Color("#FFE28A"),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _zennyLabel.AddThemeFontSizeOverride("font_size", 13);
        topMetaRow.AddChild(_zennyLabel);

        _havenTicksLabel = new Label
        {
            Name = "HavenTicksLabel",
            Text = "Haven Ticks: 0",
            Modulate = UiThemeFactory.AntiqueGoldBright,
            HorizontalAlignment = HorizontalAlignment.Right,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _havenTicksLabel.AddThemeFontSizeOverride("font_size", 13);
        topMetaRow.AddChild(_havenTicksLabel);

        _modeBadge = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _modeBadge.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(UiThemeFactory.AntiqueGold));
        topMetaRow.AddChild(_modeBadge);

        _modeBadgeLabel = new Label
        {
            Text = "Normal",
            Modulate = UiThemeFactory.ParchmentLight,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _modeBadgeLabel.AddThemeFontSizeOverride("font_size", 11);
        _modeBadge.AddChild(_modeBadgeLabel);

        _strainHeader = new HBoxContainer
        {
            Name = "DelveStrainRow",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        trVbox.AddChild(_strainHeader);

        _strainValueLabel = new Label
        {
            Name = "DelveStrainLabel",
            Text = "Delve Strain: 0% (Harmonic)",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _strainValueLabel.AddThemeFontSizeOverride("font_size", 13);
        _strainHeader.AddChild(_strainValueLabel);

        _strainBar = new ProgressBar
        {
            Name = "DelveStrainBar",
            MinValue = 0,
            MaxValue = 100,
            Value = 0,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 12),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        trVbox.AddChild(_strainBar);

        _mealBadge = new PanelContainer
        {
            Name = "ActiveMealBadge",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _mealBadge.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(UiThemeFactory.SlateHover));
        trVbox.AddChild(_mealBadge);

        _mealBadgeLabel = new Label
        {
            Text = "Meal: None",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _mealBadgeLabel.AddThemeFontSizeOverride("font_size", 12);
        _mealBadge.AddChild(_mealBadgeLabel);

        // ---------------------------------------------------------------------
        // BOTTOM-CENTER: Proximity Context Prompt Pill (Auto-Step Hint)
        // ---------------------------------------------------------------------
        _contextPromptPanel = new PanelContainer
        {
            Name = "ContextPromptBanner",
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = -280,
            OffsetRight = 280,
            OffsetTop = -92,
            OffsetBottom = -54,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        StyleBoxFlat promptBox = UiThemeFactory.CreateBadgeStyle(UiThemeFactory.AntiqueGoldBright);
        promptBox.BgColor = new Color(UiThemeFactory.SlateDark, 0.94f);
        promptBox.ContentMarginLeft = 14;
        promptBox.ContentMarginRight = 14;
        promptBox.ContentMarginTop = 6;
        promptBox.ContentMarginBottom = 6;
        _contextPromptPanel.AddThemeStyleboxOverride("panel", promptBox);
        _rootControl.AddChild(_contextPromptPanel);

        _contextPromptLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Modulate = UiThemeFactory.AntiqueGoldBright,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _contextPromptLabel.AddThemeFontSizeOverride("font_size", 15);
        _contextPromptPanel.AddChild(_contextPromptLabel);

        // ---------------------------------------------------------------------
        // BOTTOM STRIP: Compact Control Hints + Quick-Open Buttons
        // ---------------------------------------------------------------------
        var bottomPanel = new PanelContainer
        {
            Name = "ControlHintBar",
            AnchorLeft = 0.0f,
            AnchorRight = 1.0f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = 14,
            OffsetRight = -14,
            OffsetTop = -44,
            OffsetBottom = -10,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        bottomPanel.AddThemeStyleboxOverride("panel", CreateCompactHudPanel(padV: 4));
        _rootControl.AddChild(bottomPanel);

        var bottomRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        bottomRow.AddThemeConstantOverride("separation", 10);
        bottomPanel.AddChild(bottomRow);

        _hintsLabel = new Label
        {
            Text = "WASD/Stick: Move  |  Shift/L2: Sprint  |  E: Interact  |  F/Click: Field Strike  |  F1: Playtest",
            Modulate = UiThemeFactory.TextMuted,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _hintsLabel.AddThemeFontSizeOverride("font_size", 12);
        bottomRow.AddChild(_hintsLabel);

        _campOrMapButton = CreateHudQuickButton("[C] Campfire");
        _campOrMapButton.Name = "BtnHudCampOrMap";
        _campOrMapButton.Pressed += () => OnCampOrMapClicked?.Invoke();
        bottomRow.AddChild(_campOrMapButton);

        _mapButton = CreateHudQuickButton("Map");
        _mapButton.Name = "BtnHudMap";
        _mapButton.Pressed += () => OnWorldMapClicked?.Invoke();
        bottomRow.AddChild(_mapButton);

        _codexButton = CreateHudQuickButton("[M] Codex");
        _codexButton.Name = "BtnHudCodex";
        _codexButton.Pressed += () => OnCodexMentorsClicked?.Invoke();
        bottomRow.AddChild(_codexButton);
    }

    private static Button CreateHudQuickButton(string text)
    {
        var btn = new Button
        {
            Text = text,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(0, 24)
        };
        btn.AddThemeFontSizeOverride("font_size", 12);
        return btn;
    }

    private static StyleBoxFlat CreateCompactHudPanel(int padV = 8) => new()
    {
        BgColor = new Color(UiThemeFactory.SlateDark, 0.86f),
        BorderColor = new Color(UiThemeFactory.AntiqueGold, 0.85f),
        BorderWidthLeft = 2,
        BorderWidthRight = 2,
        BorderWidthTop = 2,
        BorderWidthBottom = 2,
        CornerRadiusTopLeft = 6,
        CornerRadiusTopRight = 6,
        CornerRadiusBottomLeft = 6,
        CornerRadiusBottomRight = 6,
        ContentMarginLeft = 10,
        ContentMarginRight = 10,
        ContentMarginTop = padV,
        ContentMarginBottom = padV,
        AntiAliasing = true
    };

    private static Color ParseHexOrFallback(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return fallback;
        }

        try
        {
            return new Color(hex);
        }
        catch
        {
            return fallback;
        }
    }
}
