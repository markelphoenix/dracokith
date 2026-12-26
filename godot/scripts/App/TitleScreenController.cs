using Dracokith.Core.Models;
using Godot;

namespace Dracokith.App;

/// <summary>
/// Atmospheric stylized startup screen for <c>dracokith</c> — Vertical Slice (Sunspire Reach).
/// Supports Difficulty preset selection (Story / Normal / Hard / Ironbound), immediate NG+ toggle,
/// Continue / Load Snapshot slots, Quick-Jump Practice Golem &amp; 3-Boss Rush sandbox entry, and
/// F1 Rapid-Playtest access with full keyboard/mouse + gamepad focus navigation.
/// </summary>
public partial class TitleScreenController : Control
{
    [Signal]
    public delegate void StartNewGameRequestedEventHandler(int difficultyPreset, bool isNgPlus);

    [Signal]
    public delegate void StartSandboxRequestedEventHandler(int difficultyPreset, bool isNgPlus);

    [Signal]
    public delegate void LoadSnapshotRequestedEventHandler(string slotName);

    [Signal]
    public delegate void QuickPracticeArenaRequestedEventHandler(int difficultyPreset, bool isNgPlus);

    [Signal]
    public delegate void QuickBossRushRequestedEventHandler(int difficultyPreset, bool isNgPlus);

    [Signal]
    public delegate void OpenDebugOverlayRequestedEventHandler();

    private readonly Dictionary<DifficultyPreset, Button> _difficultyButtons = new();

    private DifficultyPreset _selectedDifficulty = DifficultyPreset.Normal;
    private bool _selectedNgPlus;
    private bool _uiBuilt;

    private Label _difficultyDescriptionLabel = null!;
    private CheckButton _ngPlusToggle = null!;
    private Button _startNewGameButton = null!;
    private Button _startSandboxButton = null!;
    private OptionButton _snapshotOption = null!;
    private Button _loadSnapshotButton = null!;
    private Label _snapshotStatusLabel = null!;
    private Label _databaseStatusLabel = null!;
    private TextureRect _dragonShowcaseRect = null!;

    public DifficultyPreset SelectedDifficulty => _selectedDifficulty;

    public bool SelectedNgPlus => _selectedNgPlus;

    public override void _Ready()
    {
        Theme = UiThemeFactory.GetSharedTheme();
        BuildUi();
        RefreshAll();
    }

    public void OpenTitleScreen()
    {
        if (!_uiBuilt)
        {
            BuildUi();
        }

        Visible = true;
        RefreshAll();
        if (GodotObject.IsInstanceValid(_startNewGameButton) &&
            GetTree()?.CurrentScene is not MainController { DebugOverlay.IsOpen: true })
        {
            _startNewGameButton.GrabFocus();
        }
    }

    public void EnsureFocusInsideTitleScreen()
    {
        if (!Visible || GetTree()?.CurrentScene is MainController { DebugOverlay.IsOpen: true })
        {
            return;
        }

        Control? currentOwner = GetViewport()?.GuiGetFocusOwner();
        if (currentOwner is not null &&
            GodotObject.IsInstanceValid(currentOwner) &&
            currentOwner.IsInsideTree() &&
            currentOwner.IsVisibleInTree() &&
            currentOwner.FocusMode != FocusModeEnum.None &&
            currentOwner is not BaseButton { Disabled: true } &&
            (ReferenceEquals(currentOwner, this) || IsAncestorOf(currentOwner)))
        {
            return;
        }

        if (GodotObject.IsInstanceValid(_startNewGameButton) &&
            _startNewGameButton.IsInsideTree() &&
            _startNewGameButton.IsVisibleInTree() &&
            !_startNewGameButton.Disabled)
        {
            _startNewGameButton.GrabFocus();
        }
    }

    public void CloseTitleScreen()
    {
        Visible = false;
    }

    public void RefreshAll()
    {
        if (!_uiBuilt)
        {
            return;
        }

        UpdateDifficultyButtons();
        RefreshSnapshotList();
        RefreshDatabaseSummary();
    }

    public void RefreshSnapshotList()
    {
        if (!_uiBuilt || !GodotObject.IsInstanceValid(_snapshotOption))
        {
            return;
        }

        _snapshotOption.Clear();
        string[] slots = GameSession.Instance?.IsInitialized == true
            ? GameSession.Instance.ListSnapshotSlots()
            : [];

        if (slots.Length == 0)
        {
            _snapshotOption.AddItem("No saved snapshots yet");
            _snapshotOption.Disabled = true;
            _loadSnapshotButton.Disabled = true;
            _snapshotStatusLabel.Text = "Tip: Press F1 anytime in-game to save/load instant snapshots.";
            return;
        }

        for (int i = 0; i < slots.Length; i++)
        {
            _snapshotOption.AddItem(slots[i], i);
        }

        _snapshotOption.Select(0);
        _snapshotOption.Disabled = false;
        _loadSnapshotButton.Disabled = false;
        _snapshotStatusLabel.Text = $"{slots.Length} snapshot slot(s) ready in user://playtest_snapshots/.";
    }

    private void BuildUi()
    {
        if (_uiBuilt)
        {
            return;
        }

        _uiBuilt = true;
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        // Atmospheric twilight-slate backdrop with golden horizon bands
        var backdrop = new ColorRect
        {
            Name = "Backdrop",
            Color = new Color("#0E1420")
        };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var horizonGlow = new ColorRect
        {
            Name = "HorizonBand",
            Color = new Color(0.85f, 0.63f, 0.25f, 0.08f),
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0.56f,
            AnchorBottom = 0.92f
        };
        AddChild(horizonGlow);

        var azureAccentStripe = new ColorRect
        {
            Name = "AzureAccentStripe",
            Color = new Color(UiThemeFactory.DraconicAzure, 0.28f),
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetBottom = 4f
        };
        AddChild(azureAccentStripe);

        var margin = new MarginContainer();
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 32);
        margin.AddThemeConstantOverride("margin_right", 32);
        margin.AddThemeConstantOverride("margin_top", 16);
        margin.AddThemeConstantOverride("margin_bottom", 14);
        AddChild(margin);

        var rootVBox = new VBoxContainer();
        rootVBox.AddThemeConstantOverride("separation", 10);
        margin.AddChild(rootVBox);

        // Top Title Header Banner
        var headerPanel = new PanelContainer();
        headerPanel.AddThemeStyleboxOverride("panel", CreateHeaderBannerStyle());
        rootVBox.AddChild(headerPanel);

        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 16);
        headerPanel.AddChild(headerRow);

        var titleColumn = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        titleColumn.AddThemeConstantOverride("separation", 2);
        headerRow.AddChild(titleColumn);

        var emblemTag = new Label
        {
            Text = "2.5D HD-2D TACTICAL JRPG  •  VAELORA"
        };
        emblemTag.AddThemeFontSizeOverride("font_size", 12);
        emblemTag.AddThemeColorOverride("font_color", UiThemeFactory.DraconicAzure);
        titleColumn.AddChild(emblemTag);

        var titleLabel = new Label
        {
            Text = "DRACOKITH — SUNSPIRE REACH"
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 30);
        titleLabel.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
        titleColumn.AddChild(titleLabel);

        var subtitleLabel = new Label
        {
            Text = "Sunspire Reach — Travel, forge bonds, awaken the Dragon-Heart Loom, and gather your found family across Alderbrook Vale.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        subtitleLabel.AddThemeFontSizeOverride("font_size", 13);
        subtitleLabel.AddThemeColorOverride("font_color", UiThemeFactory.TextMuted);
        titleColumn.AddChild(subtitleLabel);

        _dragonShowcaseRect = new TextureRect
        {
            CustomMinimumSize = new Vector2(72, 72),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize
        };
        ProceduralSpriteFactory.ApplyNearestFilter(_dragonShowcaseRect);
        headerRow.AddChild(_dragonShowcaseRect);

        // Main 2-Column Content Row
        var bodyRow = new HBoxContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        bodyRow.AddThemeConstantOverride("separation", 18);
        rootVBox.AddChild(bodyRow);

        // Left Column: Found-Family Showcase & Quick Sandbox Overview
        var leftPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.15f
        };
        bodyRow.AddChild(leftPanel);

        var leftVBox = new VBoxContainer();
        leftVBox.AddThemeConstantOverride("separation", 10);
        leftPanel.AddChild(leftVBox);

        var rosterHeading = new Label
        {
            Text = "COMPANIONS OF SUNSPIRE REACH — MEET & RECRUIT ALONG THE TRAIL"
        };
        rosterHeading.AddThemeFontSizeOverride("font_size", 14);
        rosterHeading.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
        leftVBox.AddChild(rosterHeading);

        var heroGrid = new GridContainer
        {
            Columns = 3
        };
        heroGrid.AddThemeConstantOverride("h_separation", 10);
        heroGrid.AddThemeConstantOverride("v_separation", 10);
        leftVBox.AddChild(heroGrid);

        PopulateHeroShowcase(heroGrid);

        leftVBox.AddChild(new HSeparator());

        var highlightLabel = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Text =
                "[color=#F7D47A][b]ADVENTURE HIGHLIGHTS[/b][/color]\n" +
                "• [color=#38D4E8]Organic Story Adventure:[/color] Begin solo as Kael Vyrn in Alderbrook Vale — travel the trail, experience story beats, and recruit each companion naturally.\n" +
                "• [color=#F29B38]Focused Tactical Combat & Dragon Loom:[/color] Clean progressive HUD, elemental chains, free Scan, modular Dragon splices, and 3+3 reserve tactics.\n" +
                "• [color=#49C66D]Warm Frontier Loops:[/color] Campfire stories & cooking, rhythm fishing, companion bonds, mentors, and Hearthward Haven.\n" +
                "• [color=#C43BFF]Instant Sandbox Option:[/color] Prefer all 6 heroes unlocked right away? Launch Full-Roster Sandbox or jump to any stage via [b]F1[/b]."
        };
        highlightLabel.AddThemeFontSizeOverride("normal_font_size", 13);
        leftVBox.AddChild(highlightLabel);

        // Right Column: Campaign Setup, Quick Sandbox & Snapshot Loader
        var rightPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.95f
        };
        bodyRow.AddChild(rightPanel);

        var rightScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightPanel.AddChild(rightScroll);

        var rightVBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        rightVBox.AddThemeConstantOverride("separation", 5);
        rightScroll.AddChild(rightVBox);

        var setupHeading = new Label
        {
            Text = "EXPEDITION SETUP"
        };
        setupHeading.AddThemeFontSizeOverride("font_size", 14);
        setupHeading.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
        rightVBox.AddChild(setupHeading);

        // Difficulty Selector Grid
        var diffGrid = new GridContainer { Columns = 2 };
        diffGrid.AddThemeConstantOverride("h_separation", 8);
        diffGrid.AddThemeConstantOverride("v_separation", 4);
        rightVBox.AddChild(diffGrid);

        AddDifficultyButton(diffGrid, DifficultyPreset.Story, "Story");
        AddDifficultyButton(diffGrid, DifficultyPreset.Normal, "Normal (Default)");
        AddDifficultyButton(diffGrid, DifficultyPreset.Hard, "Hard");
        AddDifficultyButton(diffGrid, DifficultyPreset.Ironbound, "Ironbound");

        _difficultyDescriptionLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _difficultyDescriptionLabel.AddThemeFontSizeOverride("font_size", 11);
        _difficultyDescriptionLabel.AddThemeColorOverride("font_color", UiThemeFactory.TextMuted);
        rightVBox.AddChild(_difficultyDescriptionLabel);

        // NG+ Toggle
        _ngPlusToggle = new CheckButton
        {
            Name = "CheckTitleNgPlus",
            Text = "New Game+ Mode (Unseal Solvayne Vault Immediately)",
            ButtonPressed = false
        };
        _ngPlusToggle.AddThemeFontSizeOverride("font_size", 13);
        _ngPlusToggle.Toggled += OnNgPlusToggled;
        rightVBox.AddChild(_ngPlusToggle);

        // Primary CTA: Organic Story Campaign
        _startNewGameButton = new Button
        {
            Name = "BtnStartNewAdventure",
            Text = "Start New Adventure",
            CustomMinimumSize = new Vector2(0, 38)
        };
        _startNewGameButton.AddThemeFontSizeOverride("font_size", 15);
        _startNewGameButton.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
        _startNewGameButton.AddThemeStyleboxOverride("normal", CreatePrimaryAdventureButtonStyle(isHover: false));
        _startNewGameButton.AddThemeStyleboxOverride("hover", CreatePrimaryAdventureButtonStyle(isHover: true));
        _startNewGameButton.AddThemeStyleboxOverride("focus", CreatePrimaryAdventureButtonStyle(isHover: true));
        _startNewGameButton.Pressed += OnStartNewGamePressed;
        rightVBox.AddChild(_startNewGameButton);

        var adventureCaption = new Label
        {
            Text = "Start solo as Kael — travel Alderbrook Vale, unlock mechanics, and recruit companions organically.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        adventureCaption.AddThemeFontSizeOverride("font_size", 11);
        adventureCaption.AddThemeColorOverride("font_color", UiThemeFactory.TextMuted);
        rightVBox.AddChild(adventureCaption);

        // Secondary CTA: Full-Roster Sandbox (Lv 10)
        _startSandboxButton = new Button
        {
            Name = "BtnStartFullRosterSandbox",
            Text = "Full-Roster Sandbox (Lv 10)",
            CustomMinimumSize = new Vector2(0, 32)
        };
        _startSandboxButton.AddThemeFontSizeOverride("font_size", 13);
        _startSandboxButton.Pressed += OnStartSandboxPressed;
        rightVBox.AddChild(_startSandboxButton);

        var sandboxCaption = new Label
        {
            Text = "All 6 Lv 10 heroes, 3 zones, and vertical-slice systems unlocked immediately.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        sandboxCaption.AddThemeFontSizeOverride("font_size", 11);
        sandboxCaption.AddThemeColorOverride("font_color", UiThemeFactory.TextMuted);
        rightVBox.AddChild(sandboxCaption);

        rightVBox.AddChild(new HSeparator());

        // Quick-Jump Practice Arena / Boss Sandbox
        var sandboxLabel = new Label
        {
            Text = "INSTANT COMBAT SANDBOX"
        };
        sandboxLabel.AddThemeFontSizeOverride("font_size", 13);
        sandboxLabel.AddThemeColorOverride("font_color", UiThemeFactory.DraconicAzure);
        rightVBox.AddChild(sandboxLabel);

        var sandboxRow = new HBoxContainer();
        sandboxRow.AddThemeConstantOverride("separation", 8);
        rightVBox.AddChild(sandboxRow);

        var practiceBtn = new Button
        {
            Name = "BtnQuickPracticeGolem",
            Text = "Practice Golem Arena",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 30)
        };
        practiceBtn.AddThemeFontSizeOverride("font_size", 13);
        practiceBtn.Pressed += OnQuickPracticeArenaPressed;
        sandboxRow.AddChild(practiceBtn);

        var bossRushBtn = new Button
        {
            Name = "BtnQuickBossRush",
            Text = "3-Boss Rush Sandbox",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 30)
        };
        bossRushBtn.AddThemeFontSizeOverride("font_size", 13);
        bossRushBtn.Pressed += OnQuickBossRushPressed;
        sandboxRow.AddChild(bossRushBtn);

        rightVBox.AddChild(new HSeparator());

        // Continue / Load Snapshot
        var snapHeading = new Label
        {
            Text = "CONTINUE / LOAD PLAYTEST SNAPSHOT"
        };
        snapHeading.AddThemeFontSizeOverride("font_size", 13);
        snapHeading.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGold);
        rightVBox.AddChild(snapHeading);

        var snapRow = new HBoxContainer();
        snapRow.AddThemeConstantOverride("separation", 8);
        rightVBox.AddChild(snapRow);

        _snapshotOption = new OptionButton
        {
            Name = "OptionSnapshotSlots",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 28)
        };
        _snapshotOption.AddThemeFontSizeOverride("font_size", 13);
        snapRow.AddChild(_snapshotOption);

        _loadSnapshotButton = new Button
        {
            Name = "BtnLoadSnapshot",
            Text = "Load Slot",
            CustomMinimumSize = new Vector2(0, 28)
        };
        _loadSnapshotButton.AddThemeFontSizeOverride("font_size", 13);
        _loadSnapshotButton.Pressed += OnLoadSnapshotPressed;
        snapRow.AddChild(_loadSnapshotButton);

        var refreshSnapBtn = new Button
        {
            Name = "BtnRefreshSnapshots",
            Text = "Refresh",
            CustomMinimumSize = new Vector2(0, 28)
        };
        refreshSnapBtn.AddThemeFontSizeOverride("font_size", 13);
        refreshSnapBtn.Pressed += OnRefreshSnapshotsPressed;
        snapRow.AddChild(refreshSnapBtn);

        _snapshotStatusLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _snapshotStatusLabel.AddThemeFontSizeOverride("font_size", 11);
        _snapshotStatusLabel.AddThemeColorOverride("font_color", UiThemeFactory.TextMuted);
        rightVBox.AddChild(_snapshotStatusLabel);

        rightVBox.AddChild(new HSeparator());

        // Utility Footer Buttons (F1 Drawer & Quit)
        var utilRow = new HBoxContainer();
        utilRow.AddThemeConstantOverride("separation", 8);
        rightVBox.AddChild(utilRow);

        var f1Btn = new Button
        {
            Name = "BtnOpenPlaytestDrawer",
            Text = "Open F1 Playtest Drawer",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 28)
        };
        f1Btn.AddThemeFontSizeOverride("font_size", 13);
        f1Btn.Pressed += OnOpenDebugOverlayPressed;
        utilRow.AddChild(f1Btn);

        var quitBtn = new Button
        {
            Name = "BtnTitleQuit",
            Text = "Quit",
            CustomMinimumSize = new Vector2(0, 28)
        };
        quitBtn.AddThemeFontSizeOverride("font_size", 13);
        quitBtn.Pressed += OnQuitPressed;
        utilRow.AddChild(quitBtn);

        // Bottom Controls & Live DB Status Bar
        var footerRow = new HBoxContainer();
        footerRow.AddThemeConstantOverride("separation", 12);
        rootVBox.AddChild(footerRow);

        var controlsHint = new Label
        {
            Text = "Controls: WASD/Arrows Move • Shift Sprint • Q/X Swap Leader • E Interact • F Field Strike • C Camp • M Codex/Mentors • V Speed • F1 Playtest",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        controlsHint.AddThemeFontSizeOverride("font_size", 12);
        controlsHint.AddThemeColorOverride("font_color", UiThemeFactory.TextMuted);
        footerRow.AddChild(controlsHint);

        _databaseStatusLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Right
        };
        _databaseStatusLabel.AddThemeFontSizeOverride("font_size", 12);
        _databaseStatusLabel.AddThemeColorOverride("font_color", UiThemeFactory.HpGreen);
        footerRow.AddChild(_databaseStatusLabel);
    }

    private void PopulateHeroShowcase(GridContainer grid)
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        _dragonShowcaseRect.Texture = ProceduralSpriteFactory.GetDragonSprite(
            session.Db,
            "chassis_vanguard",
            "affinity_ember",
            "catalyst_ascend");

        List<HeroDefinition> heroes = session.Db.Heroes.Values
            .OrderBy(h => h.StartingSlot)
            .ThenBy(h => h.Id, StringComparer.Ordinal)
            .ToList();

        for (int i = 0; i < heroes.Count; i++)
        {
            HeroDefinition hero = heroes[i];
            var card = new PanelContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            card.AddThemeStyleboxOverride("panel", CreateHeroCardStyle(hero.Palette.Primary));

            var cardRow = new HBoxContainer();
            cardRow.AddThemeConstantOverride("separation", 8);
            card.AddChild(cardRow);

            var portrait = new TextureRect
            {
                Texture = ProceduralSpriteFactory.GetPortraitCard(hero, "neutral"),
                CustomMinimumSize = new Vector2(56, 56),
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize
            };
            ProceduralSpriteFactory.ApplyNearestFilter(portrait);
            cardRow.AddChild(portrait);

            var info = new VBoxContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            info.AddThemeConstantOverride("separation", 2);
            cardRow.AddChild(info);

            var nameLbl = new Label
            {
                Text = hero.Name
            };
            nameLbl.AddThemeFontSizeOverride("font_size", 14);
            nameLbl.AddThemeColorOverride("font_color", UiThemeFactory.ParchmentLight);
            info.AddChild(nameLbl);

            var verbLbl = new Label
            {
                Text = hero.FieldVerbName,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            verbLbl.AddThemeFontSizeOverride("font_size", 11);
            verbLbl.AddThemeColorOverride("font_color", UiThemeFactory.DraconicAzure);
            info.AddChild(verbLbl);

            string roleText = string.Equals(hero.Id, "hero_kael", StringComparison.Ordinal)
                ? $"Lead • {string.Join("/", hero.FixedElements)}"
                : $"{string.Join("/", hero.FixedElements)} • Meet in Alderbrook Vale";
            var roleLbl = new Label
            {
                Text = roleText,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            roleLbl.AddThemeFontSizeOverride("font_size", 11);
            roleLbl.AddThemeColorOverride("font_color", UiThemeFactory.TextMuted);
            info.AddChild(roleLbl);

            grid.AddChild(card);
        }
    }

    private void AddDifficultyButton(GridContainer parent, DifficultyPreset preset, string label)
    {
        var btn = new Button
        {
            Name = $"BtnDifficulty{preset}",
            Text = label,
            ToggleMode = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 28)
        };
        btn.AddThemeFontSizeOverride("font_size", 13);
        btn.Pressed += () => SelectDifficulty(preset);
        parent.AddChild(btn);
        _difficultyButtons[preset] = btn;
    }

    private void SelectDifficulty(DifficultyPreset preset)
    {
        _selectedDifficulty = preset;
        ProceduralAudioEngine.Instance?.PlayUiMove();
        UpdateDifficultyButtons();
    }

    private void UpdateDifficultyButtons()
    {
        foreach (KeyValuePair<DifficultyPreset, Button> kvp in _difficultyButtons)
        {
            kvp.Value.SetPressedNoSignal(kvp.Key == _selectedDifficulty);
        }

        GameSession? session = GameSession.Instance;
        if (session is not null && session.IsInitialized)
        {
            DifficultyPresetDefinition def = session.Db.GetDifficultyPreset(_selectedDifficulty);
            string ironboundTag = def.IronboundOverburnDefeat ? " [100% Strain = Collapse]" : string.Empty;
            _difficultyDescriptionLabel.Text =
                $"{def.Name}: {def.Description} (Enemy HP {def.EnemyHpMult:0.00}x, ATK {def.EnemyAtkMult:0.00}x, Player DMG {def.PlayerDmgMult:0.00}x){ironboundTag}";
        }
        else
        {
            _difficultyDescriptionLabel.Text = $"Selected difficulty: {_selectedDifficulty}";
        }
    }

    private void RefreshDatabaseSummary()
    {
        GameSession? session = GameSession.Instance;
        if (session is not null && session.IsInitialized)
        {
            _databaseStatusLabel.Text =
                $"Live DB OK ({session.Db.Heroes.Count} Heroes • {session.Db.Skills.Count} Skills • {session.Db.Enemies.Count} Foes • {session.Db.Zones.Count} Zones)";
            _databaseStatusLabel.AddThemeColorOverride("font_color", UiThemeFactory.HpGreen);
        }
        else
        {
            _databaseStatusLabel.Text = $"DB Load Error: {session?.LastLoadError ?? "GameSession missing"}";
            _databaseStatusLabel.AddThemeColorOverride("font_color", UiThemeFactory.StrainFeral);
        }
    }

    private void OnNgPlusToggled(bool toggledOn)
    {
        _selectedNgPlus = toggledOn;
        ProceduralAudioEngine.Instance?.PlayUiMove();
    }

    private void OnStartNewGamePressed()
    {
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        EmitSignal(SignalName.StartNewGameRequested, (int)_selectedDifficulty, _selectedNgPlus);
    }

    private void OnStartSandboxPressed()
    {
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        EmitSignal(SignalName.StartSandboxRequested, (int)_selectedDifficulty, _selectedNgPlus);
    }

    private void OnQuickPracticeArenaPressed()
    {
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        EmitSignal(SignalName.QuickPracticeArenaRequested, (int)_selectedDifficulty, _selectedNgPlus);
    }

    private void OnQuickBossRushPressed()
    {
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        EmitSignal(SignalName.QuickBossRushRequested, (int)_selectedDifficulty, _selectedNgPlus);
    }

    private void OnLoadSnapshotPressed()
    {
        if (_snapshotOption.Disabled || _snapshotOption.Selected < 0)
        {
            return;
        }

        string slotName = _snapshotOption.GetItemText(_snapshotOption.Selected);
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        EmitSignal(SignalName.LoadSnapshotRequested, slotName);
    }

    private void OnRefreshSnapshotsPressed()
    {
        ProceduralAudioEngine.Instance?.PlayUiMove();
        RefreshSnapshotList();
    }

    private void OnOpenDebugOverlayPressed()
    {
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        EmitSignal(SignalName.OpenDebugOverlayRequested);
    }

    private void OnQuitPressed()
    {
        ProceduralAudioEngine.Instance?.PlayUiCancel();
        GetTree().Quit(0);
    }

    private static StyleBoxFlat CreateHeaderBannerStyle() => new()
    {
        BgColor = new Color("#161F30", 0.96f),
        BorderColor = UiThemeFactory.AntiqueGold,
        BorderWidthLeft = 2,
        BorderWidthRight = 2,
        BorderWidthTop = 2,
        BorderWidthBottom = 2,
        CornerRadiusTopLeft = 8,
        CornerRadiusTopRight = 8,
        CornerRadiusBottomLeft = 8,
        CornerRadiusBottomRight = 8,
        ContentMarginLeft = 18,
        ContentMarginRight = 18,
        ContentMarginTop = 12,
        ContentMarginBottom = 12,
        ShadowSize = 8,
        ShadowColor = new Color(0f, 0f, 0f, 0.45f)
    };

    private static StyleBoxFlat CreateHeroCardStyle(string accentHex)
    {
        Color accent = Color.HtmlIsValid(accentHex) ? new Color(accentHex) : UiThemeFactory.AntiqueGoldMuted;
        return new StyleBoxFlat
        {
            BgColor = new Color("#1A2233", 0.94f),
            BorderColor = accent.Lightened(0.15f),
            BorderWidthLeft = 3,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 6,
            ContentMarginBottom = 6
        };
    }

    private static StyleBoxFlat CreatePrimaryAdventureButtonStyle(bool isHover) => new()
    {
        BgColor = isHover ? new Color("#2A3954", 0.98f) : new Color("#1F2B42", 0.96f),
        BorderColor = isHover ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.AntiqueGold,
        BorderWidthLeft = 2,
        BorderWidthRight = 2,
        BorderWidthTop = 2,
        BorderWidthBottom = 2,
        CornerRadiusTopLeft = 6,
        CornerRadiusTopRight = 6,
        CornerRadiusBottomLeft = 6,
        CornerRadiusBottomRight = 6,
        ContentMarginLeft = 14,
        ContentMarginRight = 14,
        ContentMarginTop = 8,
        ContentMarginBottom = 8
    };
}
