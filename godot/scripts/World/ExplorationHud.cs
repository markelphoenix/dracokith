using Dracokith.App;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.World;

/// <summary>
/// Compact, non-intrusive 2.5D exploration HUD displaying active Zone name, Field Leader portrait +
/// Field Verb (<c>Q/Tab</c> or <c>L1/R1</c>), Lingering Delve Strain gauge, Active Camp Meal badge,
/// Haven Ticks, Zenny, dynamic proximity interaction banner, and crisp control hint bar.
/// </summary>
public partial class ExplorationHud : CanvasLayer
{
    private Control _rootControl = null!;
    private Label _zoneNameLabel = null!;
    private Label _zoneSubtitleLabel = null!;
    private TextureRect _leaderPortraitRect = null!;
    private Label _leaderNameLabel = null!;
    private PanelContainer _leaderVerbBadge = null!;
    private Label _leaderVerbLabel = null!;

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
    private Button _campOrMapButton = null!;

    private string _activeZoneId = "zone_pastoral_valley";
    private string _activeZoneRegisterText = "Register 1 • Pastoral Vale";

    public Action? OnCampOrMapClicked { get; set; }

    public Action? OnCodexMentorsClicked { get; set; }

    public Action? OnWorldMapClicked { get; set; }

    public Action? OnCycleLeaderClicked { get; set; }

    public override void _Ready()
    {
        Name = "ExplorationHud";
        Layer = 5;
        BuildUi();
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

        // Lingering Delve Strain bar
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

        // Active Camp Meal badge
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

        // Haven Ticks & Zenny
        _havenTicksLabel.Text = $"Haven Ticks: {state.Haven.TotalBattleTicks}";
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
        var topLeftPanel = new PanelContainer
        {
            Name = "TopLeftLeaderCard",
            Position = new Vector2(14, 12),
            CustomMinimumSize = new Vector2(332, 0),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        topLeftPanel.AddThemeStyleboxOverride("panel", CreateCompactHudPanel());
        _rootControl.AddChild(topLeftPanel);

        var tlVbox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        tlVbox.AddThemeConstantOverride("separation", 6);
        topLeftPanel.AddChild(tlVbox);

        // Zone Header Row
        var zoneHeaderRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        zoneHeaderRow.AddThemeConstantOverride("separation", 8);
        tlVbox.AddChild(zoneHeaderRow);

        _zoneNameLabel = new Label
        {
            Text = "Alderbrook Vale",
            Modulate = UiThemeFactory.AntiqueGoldBright,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _zoneNameLabel.AddThemeFontSizeOverride("font_size", 18);
        zoneHeaderRow.AddChild(_zoneNameLabel);

        _zoneSubtitleLabel = new Label
        {
            Text = "Register 1 • Pastoral Vale",
            Modulate = UiThemeFactory.TextMuted,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Right,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _zoneSubtitleLabel.AddThemeFontSizeOverride("font_size", 12);
        zoneHeaderRow.AddChild(_zoneSubtitleLabel);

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

        var swapBtn = CreateHudQuickButton("Q/Tab ↻");
        swapBtn.Pressed += () => OnCycleLeaderClicked?.Invoke();
        verbRow.AddChild(swapBtn);

        // ---------------------------------------------------------------------
        // TOP-RIGHT: Delve Strain Gauge + Meal + Haven Ticks + Zenny
        // ---------------------------------------------------------------------
        var topRightPanel = new PanelContainer
        {
            Name = "TopRightStatusCard",
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            OffsetLeft = -336,
            OffsetTop = 12,
            OffsetRight = -14,
            OffsetBottom = 112,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        topRightPanel.AddThemeStyleboxOverride("panel", CreateCompactHudPanel());
        _rootControl.AddChild(topRightPanel);

        var trVbox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        trVbox.AddThemeConstantOverride("separation", 5);
        topRightPanel.AddChild(trVbox);

        var strainHeader = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        trVbox.AddChild(strainHeader);

        _strainValueLabel = new Label
        {
            Text = "Delve Strain: 0% (Harmonic)",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _strainValueLabel.AddThemeFontSizeOverride("font_size", 13);
        strainHeader.AddChild(_strainValueLabel);

        _modeBadge = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _modeBadge.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(UiThemeFactory.AntiqueGold));
        strainHeader.AddChild(_modeBadge);

        _modeBadgeLabel = new Label
        {
            Text = "Normal",
            Modulate = UiThemeFactory.ParchmentLight,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _modeBadgeLabel.AddThemeFontSizeOverride("font_size", 11);
        _modeBadge.AddChild(_modeBadgeLabel);

        _strainBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 100,
            Value = 0,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 12),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        trVbox.AddChild(_strainBar);

        var metaRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        metaRow.AddThemeConstantOverride("separation", 8);
        trVbox.AddChild(metaRow);

        _mealBadge = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _mealBadge.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(UiThemeFactory.SlateHover));
        metaRow.AddChild(_mealBadge);

        _mealBadgeLabel = new Label
        {
            Text = "Meal: None",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _mealBadgeLabel.AddThemeFontSizeOverride("font_size", 12);
        _mealBadge.AddChild(_mealBadgeLabel);

        _havenTicksLabel = new Label
        {
            Text = "Haven Ticks: 0",
            Modulate = UiThemeFactory.AntiqueGoldBright,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Right,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _havenTicksLabel.AddThemeFontSizeOverride("font_size", 13);
        metaRow.AddChild(_havenTicksLabel);

        _zennyLabel = new Label
        {
            Text = "250z",
            Modulate = new Color("#FFE28A"),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _zennyLabel.AddThemeFontSizeOverride("font_size", 13);
        metaRow.AddChild(_zennyLabel);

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

        var hintsLabel = new Label
        {
            Text = "WASD/Stick: Move  |  Shift/L2: Free Sprint  |  E: Interact  |  F/Click: Field Strike  |  Q/Tab: Swap Leader  |  C: Camp/Map  |  M: Codex/Mentors  |  F1: Playtest",
            Modulate = UiThemeFactory.TextMuted,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        hintsLabel.AddThemeFontSizeOverride("font_size", 12);
        bottomRow.AddChild(hintsLabel);

        _campOrMapButton = CreateHudQuickButton("[C] Campfire");
        _campOrMapButton.Pressed += () => OnCampOrMapClicked?.Invoke();
        bottomRow.AddChild(_campOrMapButton);

        var mapBtn = CreateHudQuickButton("Map");
        mapBtn.Pressed += () => OnWorldMapClicked?.Invoke();
        bottomRow.AddChild(mapBtn);

        var codexBtn = CreateHudQuickButton("[M] Codex");
        codexBtn.Pressed += () => OnCodexMentorsClicked?.Invoke();
        bottomRow.AddChild(codexBtn);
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
