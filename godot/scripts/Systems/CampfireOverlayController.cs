using Dracokith.App;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.MetaLoops;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.World;
using Godot;

namespace Dracokith.Systems;

/// <summary>
/// Diegetic Campfire Sanctuary overlay (<c>overlayId = "campfire"</c>):
/// dynamic 1..6 recruited hero hearth circle, Strain Grounding &amp; Rest ritual (clearly noting KO Exhaustion
/// requires Sanctuary/Inn Rest), out-of-combat Party Formation &amp; Front/Back Row Editor, recruited-party
/// Campfire Banter &amp; Bond Vignettes, Campfire Cooking, Aspect Loom Codex previewer, and progressive shortcuts.
/// </summary>
public partial class CampfireOverlayController : OverlayBase
{
    private static readonly string[] CanonicalVignetteOrder =
    [
        "vignette_lyra_01",
        "vignette_torin_01",
        "vignette_brenna_01",
        "vignette_juno_01",
        "vignette_nyssa_01"
    ];

    public override string OverlayId => "campfire";

    private Label _subtitleLabel = null!;
    private Label _statusLabel = null!;
    private Button _closeButton = null!;

    // Hearth portrait strip + flame canvas
    private HBoxContainer _leftHeroesBox = null!;
    private HBoxContainer _rightHeroesBox = null!;
    private Control _hearthCanvas = null!;
    private Label _hearthStrainLabel = null!;
    private ProgressBar _hearthStrainBar = null!;
    private Label _hearthMealLabel = null!;
    private Label _hearthExhaustionNotice = null!;
    private double _emberAnimTime;

    // One-click shortcut bar
    private Button _restButton = null!;
    private Button _beaconButton = null!;
    private Button _codexButton = null!;
    private Button _mapButton = null!;

    // Main workspace tabs
    private TabContainer _tabs = null!;
    private int _bondsTabIndex;
    private int _formationTabIndex;
    private int _cookingTabIndex;
    private int _loomTabIndex;
    private PartyFormationEditorWidget _formationEditor = null!;
    private VBoxContainer _banterList = null!;
    private VBoxContainer _vignetteList = null!;
    private PanelContainer _activeMealBanner = null!;
    private GridContainer _mealsGrid = null!;

    // Aspect Loom Codex tab state
    private string _previewChassisId = "chassis_whelp";
    private string? _previewAffinityId = "affinity_ember";
    private string? _previewCatalystId;
    private string? _previewPartnerId;
    private HBoxContainer _chassisRow = null!;
    private HBoxContainer _partnerRow = null!;
    private HBoxContainer _affinityRow = null!;
    private HBoxContainer _catalystRow = null!;
    private TextureRect _dragonPreviewRect = null!;
    private Label _dragonPreviewTitle = null!;
    private Label _dragonPreviewStats = null!;
    private Label _dragonPreviewSkills = null!;
    private Label _loomDiscoveryLabel = null!;

    public PartyFormationEditorWidget FormationEditor => _formationEditor;

    public int RenderedHearthHeroCount { get; private set; }

    public int RenderedVignetteCount { get; private set; }

    public override void _Process(double delta)
    {
        if (!Visible || !IsOverlayOpen)
        {
            return;
        }

        _emberAnimTime += delta;
        if (_hearthCanvas is not null && GodotObject.IsInstanceValid(_hearthCanvas))
        {
            _hearthCanvas.QueueRedraw();
        }
    }

    protected override void BuildUi()
    {
        BuildStandardShell(
            "Alderbrook Sanctuary Hearth",
            "Warm embers, shared meals, companion bonds, and Dragon Strain grounding.",
            out VBoxContainer body,
            out _closeButton,
            out _subtitleLabel,
            out _statusLabel);

        // 1. Atmospheric Hearth Strip (3 Left Heroes | Flickering Campfire & Strain | 3 Right Heroes)
        PanelContainer hearthPanel = CreateStyledCard(
            borderColor: new Color("#E0933D"),
            bgColor: new Color("#1D1819", 0.94f),
            padH: 10,
            padV: 8);
        hearthPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        body.AddChild(hearthPanel);

        var hearthRow = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        hearthRow.AddThemeConstantOverride("separation", 8);
        hearthPanel.AddChild(hearthRow);

        _leftHeroesBox = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _leftHeroesBox.AddThemeConstantOverride("separation", 6);
        hearthRow.AddChild(_leftHeroesBox);

        // Central Campfire & Grounding Monitor
        var fireCol = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(214, 118),
            Alignment = BoxContainer.AlignmentMode.Center
        };
        fireCol.AddThemeConstantOverride("separation", 4);
        hearthRow.AddChild(fireCol);

        _hearthCanvas = new Control
        {
            CustomMinimumSize = new Vector2(204, 52),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _hearthCanvas.Draw += OnDrawHearthCanvas;
        fireCol.AddChild(_hearthCanvas);

        _hearthStrainLabel = CreateBodyLabel("Delve Strain: 0% (Harmonic)", UiThemeFactory.DraconicAzure, 13);
        _hearthStrainLabel.HorizontalAlignment = HorizontalAlignment.Center;
        fireCol.AddChild(_hearthStrainLabel);

        _hearthStrainBar = CreateColoredBar(0, 100, UiThemeFactory.StrainHarmonic, 12);
        fireCol.AddChild(_hearthStrainBar);

        _hearthMealLabel = CreateBodyLabel("Active Meal: None", UiThemeFactory.ParchmentWarm, 12);
        _hearthMealLabel.HorizontalAlignment = HorizontalAlignment.Center;
        fireCol.AddChild(_hearthMealLabel);

        _rightHeroesBox = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _rightHeroesBox.AddThemeConstantOverride("separation", 6);
        hearthRow.AddChild(_rightHeroesBox);

        // 2. One-Click Action & Shortcut Ribbon
        var actionBar = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        actionBar.AddThemeConstantOverride("separation", 8);
        body.AddChild(actionBar);

        _restButton = new Button
        {
            Text = "Rest & Ground Strain (0%)",
            CustomMinimumSize = new Vector2(240, 38),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _restButton.Pressed += OnRestAtCampPressed;
        actionBar.AddChild(_restButton);

        _beaconButton = new Button
        {
            Text = "Haven Fast-Beacon -> Hearthward Haven",
            CustomMinimumSize = new Vector2(260, 38),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _beaconButton.Pressed += OnFastBeaconPressed;
        actionBar.AddChild(_beaconButton);

        _codexButton = new Button
        {
            Text = "Skill Codex & Mentors",
            CustomMinimumSize = new Vector2(190, 38)
        };
        _codexButton.Pressed += () =>
        {
            PlayConfirm();
            CloseOverlay();
            GameSession.Instance?.RequestOverlay("codex_mentor", "codex");
        };
        actionBar.AddChild(_codexButton);

        _mapButton = new Button
        {
            Text = "Illustrated Regional Map",
            CustomMinimumSize = new Vector2(190, 38)
        };
        _mapButton.Pressed += () =>
        {
            PlayConfirm();
            CloseOverlay();
            GameSession.Instance?.RequestOverlay("world_map", "");
        };
        actionBar.AddChild(_mapButton);

        _hearthExhaustionNotice = CreateBodyLabel(
            "Campfire Grounding restores 100% HP/AP, clears Drained, resets Lingering Delve Strain to 0%, and respawns Sunleaf Glade forage nodes. KO Exhaustion stacks still require Sanctuary Rest at Hearthward Haven / Town Inn.",
            UiThemeFactory.TextMuted,
            12);
        body.AddChild(_hearthExhaustionNotice);

        // 3. TabContainer (Bonds & Banter | Party & Formation | Campfire Cooking | Aspect Loom Codex)
        _tabs = new TabContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        body.AddChild(_tabs);

        _bondsTabIndex = _tabs.GetTabCount();
        BuildBondsTab();
        _formationTabIndex = _tabs.GetTabCount();
        BuildFormationTab();
        _cookingTabIndex = _tabs.GetTabCount();
        BuildCookingTab();
        _loomTabIndex = _tabs.GetTabCount();
        BuildAspectCodexTab();

        _tabs.TabChanged += _ =>
        {
            if (IsOverlayOpen)
            {
                PlayMove();
            }
        };
    }

    private void BuildFormationTab()
    {
        var scroll = new ScrollContainer
        {
            Name = "Party & Formation",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _tabs.AddChild(scroll);

        var margin = new MarginContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        margin.AddThemeConstantOverride("margin_left", 8);
        margin.AddThemeConstantOverride("margin_right", 8);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_bottom", 8);
        scroll.AddChild(margin);

        _formationEditor = new PartyFormationEditorWidget();
        margin.AddChild(_formationEditor);
    }

    private void BuildBondsTab()
    {
        var split = new HBoxContainer
        {
            Name = "Bonds & Banter",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        split.AddThemeConstantOverride("separation", 12);
        _tabs.AddChild(split);

        // Left: Reactive Campfire Banter
        var banterCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.42f,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        banterCol.AddThemeConstantOverride("separation", 6);
        split.AddChild(banterCol);

        banterCol.AddChild(CreateSectionTitle("Reactive Campfire Banter", UiThemeFactory.AntiqueGoldBright, 16));
        banterCol.AddChild(CreateBodyLabel(
            "Triggered organically by your journey, Delve Strain, or harmonious multi-romance bonds (+5 Bond XP).",
            UiThemeFactory.TextMuted,
            12));

        var banterScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        banterCol.AddChild(banterScroll);

        _banterList = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _banterList.AddThemeConstantOverride("separation", 6);
        banterScroll.AddChild(_banterList);

        // Right: All 5 Authored Bond Vignettes
        var vignetteCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.58f,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        vignetteCol.AddThemeConstantOverride("separation", 6);
        split.AddChild(vignetteCol);

        vignetteCol.AddChild(CreateSectionTitle("Companion Bond Vignettes (Zero Jealousy Lockouts)", UiThemeFactory.AntiqueGoldBright, 16));
        vignetteCol.AddChild(CreateBodyLabel(
            "Share the fire with recruited companions to deepen bonds (zero jealousy lockouts). First viewing grants +15 Bond XP.",
            UiThemeFactory.TextMuted,
            12));

        var vignetteScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        vignetteCol.AddChild(vignetteScroll);

        _vignetteList = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _vignetteList.AddThemeConstantOverride("separation", 6);
        vignetteScroll.AddChild(_vignetteList);
    }

    private void BuildCookingTab()
    {
        var cookingRoot = new VBoxContainer
        {
            Name = "Campfire Cooking",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        cookingRoot.AddThemeConstantOverride("separation", 8);
        _tabs.AddChild(cookingRoot);

        _activeMealBanner = CreateStyledCard(UiThemeFactory.AntiqueGold, UiThemeFactory.SlateDark, padH: 12, padV: 8);
        _activeMealBanner.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        cookingRoot.AddChild(_activeMealBanner);

        var scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        cookingRoot.AddChild(scroll);

        _mealsGrid = new GridContainer
        {
            Columns = 2,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _mealsGrid.AddThemeConstantOverride("h_separation", 10);
        _mealsGrid.AddThemeConstantOverride("v_separation", 10);
        scroll.AddChild(_mealsGrid);
    }

    private void BuildAspectCodexTab()
    {
        var loomRoot = new HBoxContainer
        {
            Name = "Aspect Loom Codex",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        loomRoot.AddThemeConstantOverride("separation", 12);
        _tabs.AddChild(loomRoot);

        var leftCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.56f,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        leftCol.AddThemeConstantOverride("separation", 8);
        loomRoot.AddChild(leftCol);

        leftCol.AddChild(CreateSectionTitle("3-Slot Aspect Loom Reference (Out-of-Combat Preview)", UiThemeFactory.DraconicAzure, 16));
        _loomDiscoveryLabel = CreateBodyLabel("Discovered Loom Recipes: 0", UiThemeFactory.TextMuted, 13);
        leftCol.AddChild(_loomDiscoveryLabel);

        leftCol.AddChild(CreateBodyLabel("Slot 1 — Chassis:", UiThemeFactory.AntiqueGoldBright, 13));
        _chassisRow = new HBoxContainer();
        _chassisRow.AddThemeConstantOverride("separation", 6);
        leftCol.AddChild(_chassisRow);

        leftCol.AddChild(CreateBodyLabel("Ally-Resonance Hybrid Partner (when Bond Chassis selected):", UiThemeFactory.AntiqueGoldBright, 13));
        _partnerRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _partnerRow.AddThemeConstantOverride("separation", 6);
        leftCol.AddChild(_partnerRow);

        leftCol.AddChild(CreateBodyLabel("Slot 2 — Elemental Affinity (Optional):", UiThemeFactory.AntiqueGoldBright, 13));
        _affinityRow = new HBoxContainer();
        _affinityRow.AddThemeConstantOverride("separation", 6);
        leftCol.AddChild(_affinityRow);

        leftCol.AddChild(CreateBodyLabel("Slot 3 — Catalyst Modifier (Optional):", UiThemeFactory.AntiqueGoldBright, 13));
        _catalystRow = new HBoxContainer();
        _catalystRow.AddThemeConstantOverride("separation", 6);
        leftCol.AddChild(_catalystRow);

        // Right Preview Card
        PanelContainer previewCard = CreateStyledCard(UiThemeFactory.DraconicAzure, UiThemeFactory.SlateDark, padH: 14, padV: 12);
        previewCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        previewCard.SizeFlagsStretchRatio = 0.44f;
        previewCard.SizeFlagsVertical = SizeFlags.ExpandFill;
        loomRoot.AddChild(previewCard);

        var previewVBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        previewVBox.AddThemeConstantOverride("separation", 6);
        previewCard.AddChild(previewVBox);

        var spriteRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        previewVBox.AddChild(spriteRow);

        _dragonPreviewRect = new TextureRect
        {
            CustomMinimumSize = new Vector2(116, 116),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        };
        ProceduralSpriteFactory.ApplyNearestFilter(_dragonPreviewRect);
        spriteRow.AddChild(_dragonPreviewRect);

        _dragonPreviewTitle = CreateSectionTitle("Dragon Form", UiThemeFactory.AntiqueGoldBright, 17);
        _dragonPreviewTitle.HorizontalAlignment = HorizontalAlignment.Center;
        previewVBox.AddChild(_dragonPreviewTitle);

        _dragonPreviewStats = CreateBodyLabel(string.Empty, UiThemeFactory.TextLight, 13);
        previewVBox.AddChild(_dragonPreviewStats);

        _dragonPreviewSkills = CreateBodyLabel(string.Empty, UiThemeFactory.DraconicAzure, 13);
        previewVBox.AddChild(_dragonPreviewSkills);
    }

    protected override void OnOverlayOpened(string contextId)
    {
        _formationEditor?.ResetSelection();

        bool hasSession = TryGetSession(out GameSession session);
        bool hasMultipleHeroes = hasSession && session.State.Party.Heroes.Count >= 2;
        bool hasCozy = hasSession &&
                       session.State.Progression.HasFeature(CanonicalFeatureFlags.CozyLoops);
        bool hasLoom = hasSession &&
                       session.State.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom);

        if ((contextId.Contains("party", StringComparison.OrdinalIgnoreCase) ||
             contextId.Contains("formation", StringComparison.OrdinalIgnoreCase) ||
             contextId.Contains("lineup", StringComparison.OrdinalIgnoreCase)) && hasMultipleHeroes)
        {
            _tabs.CurrentTab = _formationTabIndex;
        }
        else if (contextId.Contains("cook", StringComparison.OrdinalIgnoreCase) && hasCozy)
        {
            _tabs.CurrentTab = _cookingTabIndex;
        }
        else if ((contextId.Contains("loom", StringComparison.OrdinalIgnoreCase) ||
                  contextId.Contains("aspect", StringComparison.OrdinalIgnoreCase)) && hasLoom)
        {
            _tabs.CurrentTab = _loomTabIndex;
        }
        else
        {
            _tabs.CurrentTab = _bondsTabIndex;
        }
    }

    protected override void OnOverlayClosing()
    {
        _formationEditor?.ResetSelection();
    }

    protected override Control? GetInitialFocusControl() => _restButton;

    protected override void RefreshContent()
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        BalanceDatabase db = session.Db;
        GameState state = session.State;

        bool hasHaven = state.Progression.HasFeature(CanonicalFeatureFlags.HavenHub);
        bool hasFastTravel = state.Progression.HasFeature(CanonicalFeatureFlags.FastTravel) &&
                             StoryProgressionEngine.IsZoneAccessible(state, db, MicroContinentEngine.HavenZoneId);
        bool hasCozy = state.Progression.HasFeature(CanonicalFeatureFlags.CozyLoops);
        bool hasLoom = state.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom);
        bool hasMentors = state.Progression.HasFeature(CanonicalFeatureFlags.MentorsCodex);
        bool hasCodex = hasMentors || state.Progression.HasFeature(CanonicalFeatureFlags.ScanCodex);

        string zoneName = db.Zones.TryGetValue(state.ActiveZoneId, out ZoneDefinition? zone)
            ? zone.Name
            : state.ActiveZoneId;
        _statusLabel.Text = hasHaven
            ? $"Zone: {zoneName}  |  {state.Zenny} Zenny  |  Haven Ticks: {state.Haven.TotalBattleTicks}"
            : $"Zone: {zoneName}  |  {state.Zenny} Zenny";
        _subtitleLabel.Text = $"Alderbrook Sanctuary Hearth — {state.DifficultyPreset} Mode{(state.IsNgPlus ? " (NG+)" : string.Empty)}";

        bool inHaven = string.Equals(state.ActiveZoneId, MicroContinentEngine.HavenZoneId, StringComparison.Ordinal);
        _beaconButton.Visible = hasFastTravel;
        _beaconButton.Text = inHaven
            ? "Camp Fast-Beacon -> Alderbrook Vale"
            : "Haven Fast-Beacon -> Hearthward Haven";

        _codexButton.Visible = hasCodex;
        _codexButton.Text = hasMentors ? "Skill Codex & Mentors" : "Skill Codex & Gear";

        bool hasFormations = state.Progression.HasFeature(CanonicalFeatureFlags.Formations);
        bool showFormationTab = state.Party.Heroes.Count >= 2;
        _tabs.SetTabHidden(_formationTabIndex, !showFormationTab);
        _tabs.SetTabTitle(_formationTabIndex, hasFormations ? "Party & Formation" : "Party Lineup");
        _tabs.SetTabHidden(_cookingTabIndex, !hasCozy);
        _tabs.SetTabHidden(_loomTabIndex, !hasLoom);
        if (_tabs.CurrentTab >= 0 && _tabs.CurrentTab < _tabs.GetTabCount() && _tabs.IsTabHidden(_tabs.CurrentTab))
        {
            _tabs.CurrentTab = _bondsTabIndex;
        }

        RefreshHearthStrip(session);
        RefreshBondsAndBanter(session);
        _formationEditor.Refresh(session);
        RefreshCookingTab(session);
        RefreshAspectCodexTab(session);
    }

    private void RefreshHearthStrip(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        ClearChildren(_leftHeroesBox);
        ClearChildren(_rightHeroesBox);

        int count = state.Party.Heroes.Count;
        RenderedHearthHeroCount = count;
        int leftCount = count <= 1 ? count : (count + 1) / 2;
        _rightHeroesBox.Visible = count >= 2;

        int totalExhaustion = 0;
        for (int i = 0; i < count; i++)
        {
            HeroRuntimeState hero = state.Party.Heroes[i];
            HeroDefinition def = db.Heroes[hero.HeroId];
            HeroCombatStatSnapshot snap = session.GetHeroCombatSnapshot(hero.HeroId);
            totalExhaustion += Math.Max(0, hero.ExhaustionStacks);

            int bondRank = state.Bonds.GetBondRank(hero.HeroId);
            string expr = hero.CurrentHp < snap.HumanEffectiveMaxHp * 0.5 || hero.ExhaustionStacks > 0
                ? "damaged"
                : (bondRank >= 2 ? "happy" : "neutral");

            PanelContainer card = CreateStyledCard(
                borderColor: hero.ExhaustionStacks > 0 ? UiThemeFactory.StrainFeral : UiThemeFactory.AntiqueGoldMuted,
                bgColor: new Color(UiThemeFactory.SlatePanel, 0.95f),
                padH: 6,
                padV: 5,
                borderWidth: 2);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var v = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            v.AddThemeConstantOverride("separation", 2);
            card.AddChild(v);

            v.AddChild(CreatePortraitRect(hero.HeroId, db, 62, expr));

            var hpLbl = CreateBodyLabel($"HP {hero.CurrentHp}/{snap.HumanEffectiveMaxHp}", UiThemeFactory.HpGreen, 11);
            hpLbl.HorizontalAlignment = HorizontalAlignment.Center;
            v.AddChild(hpLbl);

            var apLbl = CreateBodyLabel($"AP {hero.CurrentAp}/{snap.EffectiveMaxAp}", UiThemeFactory.ApBlue, 11);
            apLbl.HorizontalAlignment = HorizontalAlignment.Center;
            v.AddChild(apLbl);

            string tagText;
            Color tagColor;
            if (hero.ExhaustionStacks > 0)
            {
                tagText = $"EXH x{hero.ExhaustionStacks} (Inn)";
                tagColor = UiThemeFactory.StrainFeral;
            }
            else if (def.Romanceable)
            {
                tagText = $"Bond R{bondRank} ♥";
                tagColor = bondRank >= 2 ? new Color("#F78FB3") : UiThemeFactory.TextMuted;
            }
            else if (def.BroBond)
            {
                tagText = $"Bro R{bondRank} ★";
                tagColor = bondRank >= 2 ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextMuted;
            }
            else
            {
                tagText = $"Lv {hero.Level} Lead";
                tagColor = UiThemeFactory.DraconicAzure;
            }

            var tagLbl = CreateBodyLabel(tagText, tagColor, 11);
            tagLbl.HorizontalAlignment = HorizontalAlignment.Center;
            v.AddChild(tagLbl);

            if (i < leftCount)
            {
                _leftHeroesBox.AddChild(card);
            }
            else
            {
                _rightHeroesBox.AddChild(card);
            }
        }

        bool showStrain = state.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom) ||
                          state.Party.DelveLingeringStrain > 0;
        _hearthStrainLabel.Visible = showStrain;
        _hearthStrainBar.Visible = showStrain;
        if (showStrain)
        {
            int strain = state.Party.DelveLingeringStrain;
            StrainBand band = CombatDomainHelpers.GetStrainBand(strain);
            Color bandColor = UiThemeFactory.GetStrainBandColor(band);
            _hearthStrainLabel.Text = $"Lingering Strain: {strain}% ({band})";
            _hearthStrainLabel.AddThemeColorOverride("font_color", bandColor);
            _hearthStrainBar.Value = strain;
            _hearthStrainBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(bandColor));
        }

        bool showMeal = state.Progression.HasFeature(CanonicalFeatureFlags.CozyLoops) ||
                        !string.IsNullOrWhiteSpace(state.Party.ActiveMealId);
        _hearthMealLabel.Visible = showMeal;
        if (showMeal)
        {
            MealDefinition? activeMeal = CookingEngine.GetActiveMeal(state, db);
            _hearthMealLabel.Text = activeMeal is not null
                ? $"Meal: {activeMeal.Name}"
                : "Meal: None Active";
        }

        _hearthExhaustionNotice.Text = totalExhaustion > 0
            ? $"⚠ Active Party KO Exhaustion ({totalExhaustion} total stack(s)): Campfire Grounding restores HP/AP & purges Strain to 0%, but KO Exhaustion requires Sanctuary Rest at Hearthward Haven / Town Inn!"
            : "Campfire Grounding restores 100% HP/AP, clears Drained, resets Lingering Delve Strain to 0%, and respawns Sunleaf Glade forage nodes. (Note: KO Exhaustion trauma stacks always require Sanctuary Rest at Hearthward Haven / Town Inn.)";
        _hearthExhaustionNotice.AddThemeColorOverride(
            "font_color",
            totalExhaustion > 0 ? UiThemeFactory.StrainOverdrive : UiThemeFactory.TextMuted);
    }

    private void RefreshBondsAndBanter(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        ClearChildren(_banterList);
        IReadOnlyList<CampfireBanterDefinition> available = BondEngine.GetAvailableCampfireBanter(state, db, includeTriggered: true);
        var availableIds = new HashSet<string>(available.Select(b => b.Id), StringComparer.Ordinal);

        List<CampfireBanterDefinition> recruitedBanters = db.CampfireBanter.Values
            .Where(b => b.ParticipantHeroIds.All(state.Party.HasHero))
            .OrderBy(b => b.Id, StringComparer.Ordinal)
            .ToList();

        if (recruitedBanters.Count == 0)
        {
            PanelContainer emptyCard = CreateStyledCard(UiThemeFactory.SlateHover, UiThemeFactory.SlateDark, padH: 10, padV: 8);
            emptyCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            emptyCard.AddChild(CreateBodyLabel(
                "Gather more companions across Alderbrook Vale to unlock campfire conversations around the hearth.",
                UiThemeFactory.TextMuted,
                12));
            _banterList.AddChild(emptyCard);
        }
        else
        {
            foreach (CampfireBanterDefinition banter in recruitedBanters)
            {
                bool isReady = availableIds.Contains(banter.Id);
                bool alreadySeen = state.WorldSlice.TriggeredBanterIds.Contains(banter.Id);

                PanelContainer card = CreateStyledCard(
                    borderColor: isReady ? UiThemeFactory.AntiqueGold : UiThemeFactory.SlateHover,
                    bgColor: UiThemeFactory.SlateDark,
                    padH: 10,
                    padV: 8);
                card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

                var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                row.AddThemeConstantOverride("separation", 8);
                card.AddChild(row);

                var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                info.AddThemeConstantOverride("separation", 2);
                row.AddChild(info);

                string title = string.IsNullOrWhiteSpace(banter.Title) ? banter.Id : banter.Title;
                info.AddChild(CreateSectionTitle(title, isReady ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextMuted, 15));

                string participants = string.Join(", ", banter.ParticipantHeroIds.Select(id => ResolveActorDisplayName(db, id).Split(' ')[0]));
                string condNote = isReady
                    ? (alreadySeen ? $"Viewed • Participants: {participants}" : $"Ready (+5 Bond XP) • {participants}")
                    : $"Condition not yet met ({FormatBanterCondition(banter.TriggerCondition)})";
                info.AddChild(CreateBodyLabel(condNote, isReady ? UiThemeFactory.ParchmentWarm : UiThemeFactory.TextDisabled, 12));

                string capturedId = banter.Id;
                var btn = new Button
                {
                    Text = alreadySeen ? "Replay" : "Listen",
                    Disabled = !isReady,
                    CustomMinimumSize = new Vector2(88, 34),
                    SizeFlagsVertical = SizeFlags.ShrinkCenter
                };
                btn.Pressed += () =>
                {
                    PlayConfirm();
                    CloseOverlay();
                    GameSession.Instance?.RequestOverlay("dialogue", capturedId);
                };
                row.AddChild(btn);

                _banterList.AddChild(card);
            }
        }

        // Recruited Companion Bond Vignettes (strictly filtered via BondEngine.GetAvailableVignettes)
        ClearChildren(_vignetteList);
        List<BondVignetteDefinition> orderedVignettes = BondEngine
            .GetAvailableVignettes(state, db, hubId: "camp_alder_hearth", includeSeen: true)
            .OrderBy(v =>
            {
                int idx = Array.IndexOf(CanonicalVignetteOrder, v.Id);
                return idx >= 0 ? idx : int.MaxValue;
            })
            .ThenBy(v => v.Id, StringComparer.Ordinal)
            .ToList();

        RenderedVignetteCount = orderedVignettes.Count;

        if (orderedVignettes.Count == 0)
        {
            PanelContainer emptyVig = CreateStyledCard(UiThemeFactory.SlateHover, UiThemeFactory.SlateDark, padH: 10, padV: 10);
            emptyVig.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            emptyVig.AddChild(CreateBodyLabel(
                "Kael rests alone beside the embers. Recruit companions along Alderbrook Vale to share campfire stories and unlock bond vignettes!",
                UiThemeFactory.TextMuted,
                13));
            _vignetteList.AddChild(emptyVig);
            return;
        }

        for (int i = 0; i < orderedVignettes.Count; i++)
        {
            BondVignetteDefinition vig = orderedVignettes[i];
            CompanionBondSummary summary = BondEngine.GetCompanionBondSummary(state, db, vig.HeroId);
            bool seen = state.Bonds.SeenVignetteIds.Contains(vig.Id);
            Color accent = summary.IsBroBond ? UiThemeFactory.AntiqueGold : new Color("#F288B4");

            PanelContainer card = CreateStyledCard(
                borderColor: seen ? UiThemeFactory.AntiqueGoldMuted : accent,
                bgColor: UiThemeFactory.SlateDark,
                padH: 10,
                padV: 8);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 10);
            card.AddChild(row);

            row.AddChild(CreatePortraitRect(vig.HeroId, db, 56, summary.BondRank >= 2 ? "happy" : "neutral"));

            var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            info.AddThemeConstantOverride("separation", 2);
            row.AddChild(info);

            var topLine = new HBoxContainer();
            topLine.AddThemeConstantOverride("separation", 6);
            info.AddChild(topLine);

            Label vigTitle = CreateSectionTitle($"{summary.DisplayName} — \"{vig.Title}\"", UiThemeFactory.ParchmentLight, 15);
            vigTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            topLine.AddChild(vigTitle);
            string trackLabel = summary.IsBroBond
                ? "Sworn Bro-Bond (Mina @ Amberhearth)"
                : "Harmonious Romance";
            topLine.AddChild(CreateBadge(trackLabel, accent, 11));

            info.AddChild(CreateBodyLabel(vig.Summary ?? string.Empty, UiThemeFactory.TextMuted, 12));

            string nextText = summary.NextRankThreshold.HasValue
                ? $"{summary.AffinityScore}/{summary.NextRankThreshold.Value} XP"
                : $"{summary.AffinityScore} XP (MAX)";
            string rewardText = seen ? "Seen • Replayable" : $"First View: +{vig.BondXpReward} Bond XP";
            info.AddChild(CreateBodyLabel(
                $"Bond Rank {summary.BondRank} ({nextText})  |  {rewardText}",
                seen ? UiThemeFactory.TextMuted : UiThemeFactory.AntiqueGoldBright,
                12));

            string capturedVigId = vig.Id;
            var watchBtn = new Button
            {
                Text = seen ? "Replay" : "Share Fire",
                CustomMinimumSize = new Vector2(104, 36),
                SizeFlagsVertical = SizeFlags.ShrinkCenter
            };
            watchBtn.Pressed += () =>
            {
                PlayConfirm();
                CloseOverlay();
                GameSession.Instance?.RequestOverlay("dialogue", capturedVigId);
            };
            row.AddChild(watchBtn);

            _vignetteList.AddChild(card);
        }
    }

    private void RefreshCookingTab(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        ClearChildren(_activeMealBanner);
        MealDefinition? active = CookingEngine.GetActiveMeal(state, db);
        var bannerRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bannerRow.AddThemeConstantOverride("separation", 12);
        _activeMealBanner.AddChild(bannerRow);

        var bannerCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bannerCol.AddThemeConstantOverride("separation", 2);
        bannerRow.AddChild(bannerCol);

        if (active is not null)
        {
            bannerCol.AddChild(CreateSectionTitle($"Active Per-Delve Meal: {active.Name}", UiThemeFactory.AntiqueGoldBright, 16));
            bannerCol.AddChild(CreateBodyLabel(
                $"{FormatMealBuffSummary(active.Buffs)}  •  Persists until next Camp or Inn Rest (replaces prior meal; zero permanent stat exploits).",
                UiThemeFactory.HpGreen,
                13));
        }
        else
        {
            bannerCol.AddChild(CreateSectionTitle("No Active Campfire Meal", UiThemeFactory.TextMuted, 16));
            bannerCol.AddChild(CreateBodyLabel(
                "Cook a meal from caught Alder Bend fish and Sunleaf Glade hunting/foraging reagents! Lasts until next Camp or Inn Rest and awards +10 Bond XP to favorite companions.",
                UiThemeFactory.TextMuted,
                13));
        }

        bannerRow.AddChild(CreateBadge(
            $"Unique Meals Cooked: {state.Mentors.UniqueMealsCooked.Count}/{db.Meals.Count}",
            UiThemeFactory.AntiqueGold,
            13));

        ClearChildren(_mealsGrid);
        foreach (MealDefinition meal in db.Meals.Values.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            bool canCook = CookingEngine.CanCookMeal(state, db, meal.Id);
            bool isActive = string.Equals(state.Party.ActiveMealId, meal.Id, StringComparison.Ordinal);

            PanelContainer card = CreateStyledCard(
                borderColor: isActive ? UiThemeFactory.HpGreen : (canCook ? UiThemeFactory.AntiqueGold : UiThemeFactory.SlateHover),
                bgColor: UiThemeFactory.SlateDark,
                padH: 12,
                padV: 10);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var v = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            v.AddThemeConstantOverride("separation", 5);
            card.AddChild(v);

            var head = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            head.AddThemeConstantOverride("separation", 6);
            v.AddChild(head);

            Label mealTitle = CreateSectionTitle(meal.Name, UiThemeFactory.ParchmentLight, 16);
            mealTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            head.AddChild(mealTitle);
            if (isActive)
            {
                head.AddChild(CreateBadge("ACTIVE", UiThemeFactory.HpGreen, 11));
            }
            if (state.Mentors.UniqueMealsCooked.Contains(meal.Id))
            {
                head.AddChild(CreateBadge("Cooked", UiThemeFactory.DraconicAzure, 11));
            }

            v.AddChild(CreateBodyLabel(meal.Description ?? string.Empty, UiThemeFactory.TextMuted, 12));
            v.AddChild(CreateBodyLabel($"Buffs: {FormatMealBuffSummary(meal.Buffs)}", UiThemeFactory.DraconicAzure, 13));

            // Ingredient requirements with live inventory counts
            var reqCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string ingId in meal.IngredientIds)
            {
                reqCounts[ingId] = (reqCounts.TryGetValue(ingId, out int c) ? c : 0) + 1;
            }

            var ingRow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            ingRow.AddThemeConstantOverride("h_separation", 6);
            ingRow.AddThemeConstantOverride("v_separation", 4);
            v.AddChild(ingRow);

            foreach (KeyValuePair<string, int> kvp in reqCounts)
            {
                int owned = state.Party.GetItemCount(kvp.Key);
                bool enough = owned >= kvp.Value;
                string sourceTag = db.FishSpecies.ContainsKey(kvp.Key) ? "Fish" : "Forage";
                string text = $"[{sourceTag}] {ResolveItemName(db, kvp.Key)}: {owned}/{kvp.Value}";
                ingRow.AddChild(CreateBadge(text, enough ? UiThemeFactory.HpGreen : UiThemeFactory.StrainFeral, 12));
            }

            List<string> recruitedFavs = meal.FavoriteHeroIds
                .Where(id => state.Party.HasHero(id) && db.Heroes.TryGetValue(id, out HeroDefinition? h) && (h.Romanceable || h.BroBond))
                .Select(id => ResolveActorDisplayName(db, id).Split(' ')[0])
                .ToList();
            string favNote = recruitedFavs.Count > 0
                ? $"Favorites (+10 Bond XP): {string.Join(", ", recruitedFavs)}"
                : "Favorites (+10 Bond XP): Recruit more companions to discover favorite meals.";
            v.AddChild(CreateBodyLabel(favNote, new Color("#F7C873"), 12));

            string capturedMealId = meal.Id;
            var cookBtn = new Button
            {
                Text = canCook
                    ? (isActive ? "Re-Cook Meal (Refresh & Bond XP)" : "Cook Meal at Campfire")
                    : "Missing Ingredients",
                Disabled = !canCook,
                CustomMinimumSize = new Vector2(0, 34)
            };
            cookBtn.Pressed += () => OnCookMealPressed(capturedMealId);
            v.AddChild(cookBtn);

            _mealsGrid.AddChild(card);
        }
    }

    private void RefreshAspectCodexTab(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        _loomDiscoveryLabel.Text =
            $"Unlocked Aspects: {state.Party.UnlockedAspectIds.Count}/{db.AllAspectIds.Count}  |  Discovered Loom Recipes: {state.Party.DiscoveredLoomRecipes.Count}";

        List<AllyHybridDefinition> recruitedHybrids = db.AllyHybrids.Values
            .Where(h => state.Party.HasHero(h.PartnerHeroId))
            .OrderBy(h => h.PartnerHeroId, StringComparer.Ordinal)
            .ToList();

        if (!state.Party.UnlockedAspectIds.Contains(_previewChassisId))
        {
            string? firstUnlockedChassis = db.Chassis.Values
                .OrderBy(c => c.Id, StringComparer.Ordinal)
                .FirstOrDefault(c => state.Party.UnlockedAspectIds.Contains(c.Id))
                ?.Id;
            if (!string.IsNullOrWhiteSpace(firstUnlockedChassis))
            {
                _previewChassisId = firstUnlockedChassis;
            }
        }

        if (string.Equals(_previewChassisId, AspectLoomEngine.BondChassisId, StringComparison.Ordinal) &&
            recruitedHybrids.Count == 0)
        {
            _previewChassisId = "chassis_whelp";
        }

        if (_previewPartnerId is null || !recruitedHybrids.Any(h => string.Equals(h.PartnerHeroId, _previewPartnerId, StringComparison.Ordinal)))
        {
            _previewPartnerId = recruitedHybrids.Count > 0 ? recruitedHybrids[0].PartnerHeroId : null;
        }

        if (_previewAffinityId is not null && !state.Party.UnlockedAspectIds.Contains(_previewAffinityId))
        {
            _previewAffinityId = null;
        }

        if (_previewCatalystId is not null && !state.Party.UnlockedAspectIds.Contains(_previewCatalystId))
        {
            _previewCatalystId = null;
        }

        ClearChildren(_chassisRow);
        foreach (ChassisDefinition ch in db.Chassis.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            bool unlocked = state.Party.UnlockedAspectIds.Contains(ch.Id);
            bool bondBlocked = string.Equals(ch.Id, AspectLoomEngine.BondChassisId, StringComparison.Ordinal) && recruitedHybrids.Count == 0;
            bool selected = string.Equals(_previewChassisId, ch.Id, StringComparison.Ordinal);
            string captured = ch.Id;
            var btn = new Button
            {
                Text = selected ? $"[●] {ch.Name}" : (unlocked ? ch.Name : $"🔒 {ch.Name}"),
                Disabled = !unlocked || bondBlocked
            };
            btn.Pressed += () =>
            {
                PlayMove();
                _previewChassisId = captured;
                RefreshAspectCodexTab(session);
            };
            _chassisRow.AddChild(btn);
        }

        ClearChildren(_partnerRow);
        bool isBond = string.Equals(_previewChassisId, AspectLoomEngine.BondChassisId, StringComparison.Ordinal);
        if (recruitedHybrids.Count == 0)
        {
            Label partnerHint = CreateBodyLabel("Recruit companions to preview Ally-Resonance Hybrids.", UiThemeFactory.TextMuted, 12);
            partnerHint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _partnerRow.AddChild(partnerHint);
        }
        else
        {
            foreach (AllyHybridDefinition hyb in recruitedHybrids)
            {
                bool selected = string.Equals(_previewPartnerId, hyb.PartnerHeroId, StringComparison.Ordinal);
                string heroShort = ResolveActorDisplayName(db, hyb.PartnerHeroId).Split(' ')[0];
                string captured = hyb.PartnerHeroId;
                var btn = new Button
                {
                    Text = selected && isBond ? $"[●] {heroShort}" : heroShort,
                    Disabled = !isBond
                };
                btn.Pressed += () =>
                {
                    PlayMove();
                    _previewPartnerId = captured;
                    RefreshAspectCodexTab(session);
                };
                _partnerRow.AddChild(btn);
            }
        }

        ClearChildren(_affinityRow);
        var noAffBtn = new Button
        {
            Text = _previewAffinityId is null ? "[●] None" : "None"
        };
        noAffBtn.Pressed += () =>
        {
            PlayMove();
            _previewAffinityId = null;
            RefreshAspectCodexTab(session);
        };
        _affinityRow.AddChild(noAffBtn);

        foreach (AffinityDefinition af in db.Affinities.Values.OrderBy(a => a.Id, StringComparer.Ordinal))
        {
            bool unlocked = state.Party.UnlockedAspectIds.Contains(af.Id);
            bool selected = string.Equals(_previewAffinityId, af.Id, StringComparison.Ordinal);
            string captured = af.Id;
            var btn = new Button
            {
                Text = selected ? $"[●] {af.Name}" : (unlocked ? af.Name : $"🔒 {af.Name}"),
                Disabled = !unlocked
            };
            btn.Pressed += () =>
            {
                PlayMove();
                _previewAffinityId = captured;
                RefreshAspectCodexTab(session);
            };
            _affinityRow.AddChild(btn);
        }

        ClearChildren(_catalystRow);
        var noCatBtn = new Button
        {
            Text = _previewCatalystId is null ? "[●] None" : "None"
        };
        noCatBtn.Pressed += () =>
        {
            PlayMove();
            _previewCatalystId = null;
            RefreshAspectCodexTab(session);
        };
        _catalystRow.AddChild(noCatBtn);

        foreach (CatalystDefinition cat in db.Catalysts.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            bool unlocked = state.Party.UnlockedAspectIds.Contains(cat.Id);
            bool selected = string.Equals(_previewCatalystId, cat.Id, StringComparison.Ordinal);
            string captured = cat.Id;
            var btn = new Button
            {
                Text = selected ? $"[●] {cat.Name}" : (unlocked ? cat.Name : $"🔒 {cat.Name}"),
                Disabled = !unlocked
            };
            btn.Pressed += () =>
            {
                PlayMove();
                _previewCatalystId = captured;
                RefreshAspectCodexTab(session);
            };
            _catalystRow.AddChild(btn);
        }

        string? partnerParam = isBond ? _previewPartnerId : null;
        AspectSplicePreview preview = session.PreviewAspectSplice(
            _previewChassisId,
            _previewAffinityId,
            _previewCatalystId,
            partnerParam);

        _dragonPreviewRect.Texture = ProceduralSpriteFactory.GetDragonSprite(
            db,
            _previewChassisId,
            _previewAffinityId,
            _previewCatalystId,
            partnerParam);

        _dragonPreviewTitle.Text = string.IsNullOrWhiteSpace(preview.FormName) ? "Dragon Form" : preview.FormName;
        DragonStatMultipliers m = preview.ResolvedMultipliers;
        string lockNote = preview.ValidationErrors.Count > 0
            ? $"\nStatus: {string.Join(" | ", preview.ValidationErrors)}"
            : "\nStatus: Ready for Combat Splice!";
        _dragonPreviewStats.Text =
            $"Slots: {preview.SlotCount}/3  |  Entry AP: {preview.EntryApCost}  |  Upkeep AP: {preview.TurnUpkeepAp}/turn\n" +
            $"Entry Strain: +{preview.EstimatedEntryStrainGain}%  |  Turn Strain: +{preview.EstimatedTurnStrainGain}%\n" +
            $"Dragon MaxHP: {preview.DragonMaxHp}  |  Element: {preview.ResolvedElement}\n" +
            $"Multipliers: HP x{m.Hp:0.00}  PWR x{m.Pwr:0.00}  DEF x{m.Def:0.00}  INT x{m.Int:0.00}  MDEF x{m.Mdef:0.00}  AGL x{m.Agl:0.00}" +
            (preview.AutoPassesFeralCheck ? "\n★ Anchor Catalyst: Auto-passes 80%-99% Feral Brink checks!" : string.Empty) +
            (preview.EnablesTwoStepCatastrophe ? "\n★ Ascend Catalyst: Enables 2-Step Tier-4 Catastrophe!" : string.Empty) +
            lockNote;

        string skillList = string.Join(
            ", ",
            preview.AvailableSkillIds.Select(id => ResolveItemName(db, id)));
        _dragonPreviewSkills.Text = $"Dragon Skills: {skillList}";
    }

    private void OnRestAtCampPressed()
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        PlayConfirm();
        RestResult result = session.RestAtCamp();
        int exhTotal = session.State.Party.Heroes.Sum(h => Math.Max(0, h.ExhaustionStacks));
        if (exhTotal > 0)
        {
            session.ShowToast(
                $"Campfire Grounding complete (Strain {result.PreviousDelveStrain}% -> 0%). Note: {exhTotal} KO Exhaustion stack(s) still require Hearthward Haven / Town Inn!");
        }
    }

    private void OnFastBeaconPressed()
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        PlayConfirm();
        CloseOverlay();
        session.UseCampFastBeacon();
    }

    private void OnCookMealPressed(string mealId)
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        CookMealResult result = session.CookMeal(mealId);
        if (!result.Success)
        {
            PlayCancel();
            session.ShowToast(result.Error ?? "Could not cook meal.");
            return;
        }

        PlayConfirm();
        string mealName = ResolveItemName(session.Db, result.MealId);
        string bondSummary = result.FavoriteBondAwards.Count > 0
            ? " | Bond +10: " + string.Join(", ", result.FavoriteBondAwards.Select(a => ResolveActorDisplayName(session.Db, a.HeroId).Split(' ')[0]))
            : string.Empty;
        string featSummary = result.UnlockedMentorFeats.Count > 0
            ? $" | ★ Mentor Feat Unlocked ({result.UnlockedMentorFeats.Count})!"
            : string.Empty;
        session.ShowToast($"Cooked {mealName}! ({FormatMealBuffSummary(result.ActiveBuffs)}){bondSummary}{featSummary}");
    }

    private void OnDrawHearthCanvas()
    {
        Vector2 size = _hearthCanvas.Size;
        if (size.X <= 1f || size.Y <= 1f)
        {
            return;
        }

        float cx = size.X * 0.5f;
        float cy = size.Y * 0.65f;
        float pulse = (float)(0.88 + 0.12 * Math.Sin(_emberAnimTime * 5.2));
        float flicker = (float)(Math.Sin(_emberAnimTime * 9.5) * 2.5);

        // Warm hearth floor glow
        _hearthCanvas.DrawCircle(new Vector2(cx, cy), 44f * pulse, new Color(0.95f, 0.45f, 0.14f, 0.18f));
        _hearthCanvas.DrawCircle(new Vector2(cx, cy), 28f * pulse, new Color(1.00f, 0.62f, 0.18f, 0.28f));

        // Crossed firewood logs
        _hearthCanvas.DrawLine(new Vector2(cx - 24f, cy + 8f), new Vector2(cx + 22f, cy - 2f), new Color("#5E3A24"), 5f);
        _hearthCanvas.DrawLine(new Vector2(cx - 22f, cy - 2f), new Vector2(cx + 24f, cy + 8f), new Color("#75492D"), 5f);

        // Layered campfire flames
        Vector2[] outerFlame =
        [
            new(cx - 16f, cy + 4f),
            new(cx - 8f, cy - 12f),
            new(cx + flicker, cy - 28f * pulse),
            new(cx + 10f, cy - 10f),
            new(cx + 16f, cy + 4f)
        ];
        _hearthCanvas.DrawColoredPolygon(outerFlame, new Color("#F26419"));

        Vector2[] innerFlame =
        [
            new(cx - 9f, cy + 3f),
            new(cx + (flicker * 0.5f), cy - 18f * pulse),
            new(cx + 9f, cy + 3f)
        ];
        _hearthCanvas.DrawColoredPolygon(innerFlame, new Color("#FFD166"));

        // Rising floating sparks
        for (int i = 0; i < 6; i++)
        {
            float t = (float)((_emberAnimTime * 0.55 + i * 0.17) % 1.0);
            float sx = cx + (float)Math.Sin(_emberAnimTime * 3.0 + i * 1.9) * (12f + i * 2f);
            float sy = cy - 6f - (t * 36f);
            _hearthCanvas.DrawCircle(new Vector2(sx, sy), 1.8f, new Color(1f, 0.85f, 0.35f, 1f - t));
        }
    }

    private static string FormatBanterCondition(string? condition) => condition switch
    {
        "zone_pastoral_valley" => "Visit Alderbrook Vale",
        "delve_strain_gte_50" => "Reach >= 50% Lingering Delve Strain",
        "multi_romance_rank2" => "Reach Bond Rank 2+ with 2+ Female Companions",
        _ => condition ?? "Available"
    };
}
