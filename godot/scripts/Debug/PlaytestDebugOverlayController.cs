using System.Text;
using Dracokith.App;
using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.Debug;

/// <summary>
/// High-density <c>F1</c> (or Joypad <c>L3+R3</c> / <c>Select+R3</c>) Rapid-Playtest Debug Drawer.
/// Works seamlessly over Title Screen, 3D World Exploration, Live Isometric Combat, and Cozy Overlays:
/// instant zone/boss warps, active &amp; lingering Strain presets, party recovery, speed/difficulty/RNG/math-log
/// toggles, progression unlocks, live <c>data/*.json</c> hot-reload, named disk snapshots, and live telemetry feed.
/// </summary>
public partial class PlaytestDebugOverlayController : Control
{
    private enum TelemetryFilterMode
    {
        All,
        Damage,
        Combos,
        Strain,
        ExAndDisrupt
    }

    [Signal]
    public delegate void DebugOverlayToggledEventHandler(bool isOpen);

    [Signal]
    public delegate void DebugStateMutatedEventHandler();

    [Signal]
    public delegate void DebugBossRushRequestedEventHandler(bool isAmbushEx);

    private readonly string[] _quickSlots = ["slot_1", "slot_2", "slot_3"];
    private readonly Dictionary<string, Label> _slotStatusLabels = new(StringComparer.Ordinal);
    private readonly Dictionary<DifficultyPreset, Button> _difficultyButtons = new();
    private readonly Dictionary<int, Button> _speedButtons = new();

    private bool _uiBuilt;
    private bool _signalsConnected;
    private TelemetryFilterMode _telemetryFilter = TelemetryFilterMode.All;

    private Label _headerStatusLabel = null!;
    private Label _hotReloadStatusLabel = null!;
    private Label _snapshotFeedbackLabel = null!;
    private Label _telemetryMetricsLabel = null!;
    private RichTextLabel _telemetryLogLabel = null!;
    private CheckButton _ambushExCheck = null!;
    private CheckButton _neutralRngCheck = null!;
    private CheckButton _exactMathLogCheck = null!;
    private CheckButton _ngPlusCheck = null!;
    private LineEdit _customSlotInput = null!;
    private Button _closeButton = null!;

    public bool IsOpen => Visible;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        Theme = UiThemeFactory.GetSharedTheme();
        BuildUi();
        ConnectSessionSignals();
        Visible = false;
    }

    public override void _ExitTree()
    {
        DisconnectSessionSignals();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible)
        {
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.Cancel))
        {
            CloseDrawer();
            GetViewport().SetInputAsHandled();
        }
    }

    public void OpenDrawer()
    {
        if (!_uiBuilt)
        {
            BuildUi();
        }

        ConnectSessionSignals();
        Visible = true;
        RefreshAll();
        ProceduralAudioEngine.Instance?.PlayUiMove();
        EmitSignal(SignalName.DebugOverlayToggled, true);

        if (GodotObject.IsInstanceValid(_closeButton))
        {
            _closeButton.GrabFocus();
        }
    }

    public void CloseDrawer()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        ProceduralAudioEngine.Instance?.PlayUiCancel();
        EmitSignal(SignalName.DebugOverlayToggled, false);
    }

    public void ToggleDrawer()
    {
        if (Visible)
        {
            CloseDrawer();
        }
        else
        {
            OpenDrawer();
        }
    }

    public void RefreshAll()
    {
        if (!_uiBuilt || GameSession.Instance is null || !GameSession.Instance.IsInitialized)
        {
            return;
        }

        GameSession session = GameSession.Instance;
        GameState state = session.State;

        int shownStrain = session.ActiveCombat?.ActiveStrain ?? state.Party.DelveLingeringStrain;
        StrainBand band = CombatDomainHelpers.GetStrainBand(shownStrain);
        string modeTag = session.ActiveCombat is not null
            ? $"COMBAT ({session.ActiveCombat.EncounterPackId} R{session.ActiveCombat.RoundNumber})"
            : $"WORLD ({state.ActiveZoneId})";
        int avgLv = state.Party.Heroes.Count > 0
            ? (int)Math.Round(state.Party.Heroes.Average(h => h.Level))
            : 10;

        _headerStatusLabel.Text =
            $"{modeTag}  |  Diff: {state.DifficultyPreset}  |  Strain: {shownStrain}% ({band})  |  " +
            $"Lv {avgLv}  |  {state.Zenny}z  |  Ticks: {state.Haven.TotalBattleTicks}  |  " +
            $"Speed: {session.CombatSpeedMultiplier}x  |  NG+: {(state.IsNgPlus ? "ON" : "OFF")}";

        foreach (KeyValuePair<DifficultyPreset, Button> kvp in _difficultyButtons)
        {
            kvp.Value.SetPressedNoSignal(kvp.Key == state.DifficultyPreset);
        }

        foreach (KeyValuePair<int, Button> kvp in _speedButtons)
        {
            kvp.Value.SetPressedNoSignal(kvp.Key == session.CombatSpeedMultiplier);
        }

        _neutralRngCheck.SetPressedNoSignal(state.UseNeutralRng);
        _exactMathLogCheck.SetPressedNoSignal(state.ShowExactMathLog);
        _ngPlusCheck.SetPressedNoSignal(state.IsNgPlus);

        RefreshSnapshotStatuses();
        RefreshTelemetryView();
    }

    /// <summary>
    /// Programmatic trigger used by both the F1 UI button and <see cref="HeadlessSmokeTest"/>.
    /// </summary>
    public BalanceReloadResult TriggerHotReload()
    {
        BalanceReloadResult result = GameSession.Instance.HotReloadBalanceData();
        UpdateHotReloadBanner(result.Success, result.Success
            ? $"OK: Live reloaded 8 data/*.json tables ({GameSession.Instance.Db.Heroes.Count} heroes, {GameSession.Instance.Db.Skills.Count} skills, {GameSession.Instance.Db.Enemies.Count} foes)."
            : $"FAILED (kept previous DB): {string.Join(" | ", result.Errors.Take(2))}");
        EmitSignal(SignalName.DebugStateMutated);
        RefreshAll();
        return result;
    }

    public (bool Success, string Message) TriggerSaveSnapshot(string slotName)
    {
        (bool ok, string msg) = GameSession.Instance.SaveSnapshotToDisk(slotName);
        if (GodotObject.IsInstanceValid(_snapshotFeedbackLabel))
        {
            _snapshotFeedbackLabel.Text = ok ? $"Saved '{slotName}' -> {msg}" : $"Save error: {msg}";
            _snapshotFeedbackLabel.AddThemeColorOverride(
                "font_color",
                ok ? UiThemeFactory.HpGreen : UiThemeFactory.StrainFeral);
        }

        RefreshSnapshotStatuses();
        return (ok, msg);
    }

    public (bool Success, string Message) TriggerLoadSnapshot(string slotName)
    {
        (bool ok, string msg) = GameSession.Instance.LoadSnapshotFromDisk(slotName);
        if (GodotObject.IsInstanceValid(_snapshotFeedbackLabel))
        {
            _snapshotFeedbackLabel.Text = ok ? msg : $"Load error: {msg}";
            _snapshotFeedbackLabel.AddThemeColorOverride(
                "font_color",
                ok ? UiThemeFactory.DraconicAzure : UiThemeFactory.StrainFeral);
        }

        EmitSignal(SignalName.DebugStateMutated);
        RefreshAll();
        return (ok, msg);
    }

    private void ConnectSessionSignals()
    {
        if (_signalsConnected || GameSession.Instance is null)
        {
            return;
        }

        GameSession.Instance.StateChanged += OnSessionStateChanged;
        GameSession.Instance.DatabaseReloaded += OnSessionDatabaseReloaded;
        _signalsConnected = true;
    }

    private void DisconnectSessionSignals()
    {
        if (!_signalsConnected || GameSession.Instance is null)
        {
            return;
        }

        GameSession.Instance.StateChanged -= OnSessionStateChanged;
        GameSession.Instance.DatabaseReloaded -= OnSessionDatabaseReloaded;
        _signalsConnected = false;
    }

    private void OnSessionStateChanged()
    {
        if (Visible)
        {
            RefreshAll();
        }
    }

    private void OnSessionDatabaseReloaded(bool ok, string message)
    {
        UpdateHotReloadBanner(ok, message);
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

        // Semi-transparent backdrop dimming active world/combat beneath the drawer
        var scrim = new ColorRect
        {
            Name = "Scrim",
            Color = new Color(0.05f, 0.07f, 0.11f, 0.72f)
        };
        scrim.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(scrim);

        var margin = new MarginContainer();
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 28);
        margin.AddThemeConstantOverride("margin_right", 28);
        margin.AddThemeConstantOverride("margin_top", 20);
        margin.AddThemeConstantOverride("margin_bottom", 20);
        AddChild(margin);

        var drawerPanel = new PanelContainer();
        drawerPanel.AddThemeStyleboxOverride("panel", CreateDrawerStyle());
        margin.AddChild(drawerPanel);

        var rootVBox = new VBoxContainer();
        rootVBox.AddThemeConstantOverride("separation", 10);
        drawerPanel.AddChild(rootVBox);

        // Header Row
        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 12);
        rootVBox.AddChild(headerRow);

        var titleCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        titleCol.AddThemeConstantOverride("separation", 2);
        headerRow.AddChild(titleCol);

        var titleLbl = new Label
        {
            Text = "F1 RAPID-PLAYTEST DEBUG OVERLAY — DRACOKITH (SUNSPIRE REACH)"
        };
        titleLbl.AddThemeFontSizeOverride("font_size", 18);
        titleLbl.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
        titleCol.AddChild(titleLbl);

        _headerStatusLabel = new Label
        {
            Text = "Initializing status...",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _headerStatusLabel.AddThemeFontSizeOverride("font_size", 13);
        _headerStatusLabel.AddThemeColorOverride("font_color", UiThemeFactory.DraconicAzure);
        titleCol.AddChild(_headerStatusLabel);

        _closeButton = new Button
        {
            Text = "Close (F1 / Esc)",
            CustomMinimumSize = new Vector2(140, 36)
        };
        _closeButton.Pressed += CloseDrawer;
        headerRow.AddChild(_closeButton);

        // Main TabContainer for zero-clutter high-density access inside 1280x720
        var tabs = new TabContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rootVBox.AddChild(tabs);

        tabs.AddChild(BuildWarpAndCombatTab());
        tabs.AddChild(BuildStrainAndTuningTab());
        tabs.AddChild(BuildUnlocksAndSnapshotsTab());
        tabs.AddChild(BuildTelemetryTab());
    }

    private Control BuildWarpAndCombatTab()
    {
        var scroll = new ScrollContainer
        {
            Name = "1. Warp & Combat",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };

        var vbox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        vbox.AddThemeConstantOverride("separation", 12);
        scroll.AddChild(vbox);

        vbox.AddChild(CreateSectionTitle("INSTANT ZONE & LANDMARK WARPS (1-CLICK TELEPORT)"));

        var warpGrid = new GridContainer { Columns = 4 };
        warpGrid.AddThemeConstantOverride("h_separation", 8);
        warpGrid.AddThemeConstantOverride("v_separation", 8);
        vbox.AddChild(warpGrid);

        AddActionButton(warpGrid, "Valley Start", () => WarpAndClose("zone_pastoral_valley"));
        AddActionButton(warpGrid, "Campfire Hub", () => WarpAndClose("camp_alder_hearth"));
        AddActionButton(warpGrid, "Fishing Hole", () => WarpAndClose("fish_hole_alder_bend"));
        AddActionButton(warpGrid, "Hunting Grove", () => WarpAndClose("grove_alder_glade"));
        AddActionButton(warpGrid, "Aspect Shrine", () => WarpAndClose("shrine_stone_bastion"));
        AddActionButton(warpGrid, "Ruins Entrance", () => WarpAndClose("zone_ancient_ruins"));
        AddActionButton(warpGrid, "Moral Choice Cradle", () => WarpAndClose("choice_reliquary_seal"));
        AddActionButton(warpGrid, "NG+ Solvayne Vault", () => WarpAndClose("vault_solvayne_echo_01"));
        AddActionButton(warpGrid, "Starter Haven", () => WarpAndClose("zone_frontier_haven"));
        AddActionButton(warpGrid, "Haven Forge Plot", () => WarpAndClose("plot_forge"));
        AddActionButton(warpGrid, "Haven Arena Plot", () => WarpAndClose("plot_arena"));
        AddActionButton(warpGrid, "Haven Respec Shrine", () => WarpAndClose("plot_respec_shrine"));

        vbox.AddChild(new HSeparator());

        var combatHeaderRow = new HBoxContainer();
        combatHeaderRow.AddThemeConstantOverride("separation", 16);
        vbox.AddChild(combatHeaderRow);

        var combatTitle = CreateSectionTitle("DIRECT COMBAT & BOSS ENCOUNTER LAUNCHERS");
        combatTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        combatHeaderRow.AddChild(combatTitle);

        _ambushExCheck = new CheckButton
        {
            Text = "Opening EX Ambush",
            ButtonPressed = false
        };
        combatHeaderRow.AddChild(_ambushExCheck);

        var combatGrid = new GridContainer { Columns = 3 };
        combatGrid.AddThemeConstantOverride("h_separation", 8);
        combatGrid.AddThemeConstantOverride("v_separation", 8);
        vbox.AddChild(combatGrid);

        AddActionButton(combatGrid, "Boss 1: Swarmqueen (boss_mire_broodmother)", () => LaunchCombatAndClose("pack_boss_swarm"));
        AddActionButton(combatGrid, "Boss 2: Aegis-Warden (boss_aegis_warden)", () => LaunchCombatAndClose("pack_boss_warden"));
        AddActionButton(combatGrid, "Boss 3: Hollow Arbiter (boss_hollow_arbiter)", () => LaunchCombatAndClose("pack_boss_duelist"));
        AddActionButton(combatGrid, "Practice Golem (Direct Combat)", () => LaunchCombatAndClose("pack_haven_golem", "neutral"));
        AddActionButton(combatGrid, "Practice Golem: Flat Barrier 100", () => LaunchCombatAndClose("pack_haven_golem", "flat_barrier_100"));
        AddActionButton(combatGrid, "3-Boss Rush Gauntlet (Direct Combat)", () => LaunchBossRushAndClose());
        AddActionButton(combatGrid, "Valley Boars (pack_valley_boars)", () => LaunchCombatAndClose("pack_valley_boars"));
        AddActionButton(combatGrid, "Valley Weak Hoppers (pack_valley_weak)", () => LaunchCombatAndClose("pack_valley_weak"));
        AddActionButton(combatGrid, "Ruins Sentinels (pack_ruins_sentinels)", () => LaunchCombatAndClose("pack_ruins_sentinels"));

        vbox.AddChild(new HSeparator());
        vbox.AddChild(CreateSectionTitle("DIRECT OVERLAY SHORTCUTS"));

        var overlayRow = new GridContainer { Columns = 4 };
        overlayRow.AddThemeConstantOverride("h_separation", 8);
        overlayRow.AddThemeConstantOverride("v_separation", 8);
        vbox.AddChild(overlayRow);

        AddActionButton(overlayRow, "Open Campfire", () => OpenOverlayAndClose("campfire", "camp_alder_hearth"));
        AddActionButton(overlayRow, "Open Fishing Hole", () => OpenOverlayAndClose("fishing", "fish_hole_alder_bend"));
        AddActionButton(overlayRow, "Open Kipp Barter", () => OpenOverlayAndClose("barter", "npc_kipp_barter"));
        AddActionButton(overlayRow, "Open Haven Ledger", () => OpenOverlayAndClose("haven", "plot_forge"));
        AddActionButton(overlayRow, "Open Codex & Mentors", () => OpenOverlayAndClose("codex_mentor", "codex"));
        AddActionButton(overlayRow, "Open World Map", () => OpenOverlayAndClose("world_map", ""));
        AddActionButton(overlayRow, "Open Moral Choice UI", () => OpenOverlayAndClose("dialogue", "moral_choice"));
        AddActionButton(overlayRow, "Open NG+ Vault UI", () => OpenOverlayAndClose("dialogue", "ng_plus_vault"));

        return scroll;
    }

    private Control BuildStrainAndTuningTab()
    {
        var scroll = new ScrollContainer
        {
            Name = "2. Strain & Combat",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };

        var vbox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        vbox.AddThemeConstantOverride("separation", 12);
        scroll.AddChild(vbox);

        vbox.AddChild(CreateSectionTitle("DRAGON STRAIN QUICK-SET (ACTIVE BATTLE + LINGERING DELVE STRAIN)"));

        var strainRow = new HBoxContainer();
        strainRow.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(strainRow);

        AddActionButton(strainRow, "0% Harmonic", () => Mutate(() => GameSession.Instance.DebugSetStrain(0)));
        AddActionButton(strainRow, "30% Harmonic", () => Mutate(() => GameSession.Instance.DebugSetStrain(30)));
        AddActionButton(strainRow, "55% Overdrive", () => Mutate(() => GameSession.Instance.DebugSetStrain(55)));
        AddActionButton(strainRow, "85% Feral Brink", () => Mutate(() => GameSession.Instance.DebugSetStrain(85)));
        AddActionButton(strainRow, "98% Edge", () => Mutate(() => GameSession.Instance.DebugSetStrain(98)));

        vbox.AddChild(new HSeparator());
        vbox.AddChild(CreateSectionTitle("PARTY RECOVERY & COMBAT SPEED"));

        var restoreRow = new HBoxContainer();
        restoreRow.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(restoreRow);

        AddActionButton(restoreRow, "Full Restore Party (HP/AP + Clear Exhaustion)", () =>
            Mutate(() => GameSession.Instance.DebugFullRestoreParty(clearExhaustion: true, clearDelveStrain: false)));
        AddActionButton(restoreRow, "Full Restore + Purge Strain (0%)", () =>
            Mutate(() => GameSession.Instance.DebugFullRestoreParty(clearExhaustion: true, clearDelveStrain: true)));

        var speedRow = new HBoxContainer();
        speedRow.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(speedRow);

        var speedLbl = new Label { Text = "Combat Speed:" };
        speedRow.AddChild(speedLbl);

        AddSpeedButton(speedRow, 1, "1x Normal");
        AddSpeedButton(speedRow, 2, "2x Fast");
        AddSpeedButton(speedRow, 4, "4x Turbo");

        vbox.AddChild(new HSeparator());
        vbox.AddChild(CreateSectionTitle("DIFFICULTY PRESET (LIVE SWITCHER)"));

        var diffRow = new HBoxContainer();
        diffRow.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(diffRow);

        AddDifficultyButton(diffRow, DifficultyPreset.Story, "Story");
        AddDifficultyButton(diffRow, DifficultyPreset.Normal, "Normal");
        AddDifficultyButton(diffRow, DifficultyPreset.Hard, "Hard");
        AddDifficultyButton(diffRow, DifficultyPreset.Ironbound, "Ironbound");

        vbox.AddChild(new HSeparator());
        vbox.AddChild(CreateSectionTitle("DETERMINISTIC SIMULATION & NARRATIVE FLAGS"));

        var flagsGrid = new GridContainer { Columns = 2 };
        flagsGrid.AddThemeConstantOverride("h_separation", 14);
        flagsGrid.AddThemeConstantOverride("v_separation", 8);
        vbox.AddChild(flagsGrid);

        _neutralRngCheck = new CheckButton
        {
            Text = "Neutral RNG Lock (0.50 Deterministic Rolls)"
        };
        _neutralRngCheck.Toggled += enabled => Mutate(() => GameSession.Instance.DebugSetNeutralRng(enabled));
        flagsGrid.AddChild(_neutralRngCheck);

        _exactMathLogCheck = new CheckButton
        {
            Text = "Show Exact Combat Formula Math Log"
        };
        _exactMathLogCheck.Toggled += enabled => Mutate(() => GameSession.Instance.DebugSetShowExactMathLog(enabled));
        flagsGrid.AddChild(_exactMathLogCheck);

        _ngPlusCheck = new CheckButton
        {
            Text = "NG+ Mode / Unseal Archon Solvayne Vault"
        };
        _ngPlusCheck.Toggled += enabled => Mutate(() => GameSession.Instance.DebugSetNgPlus(enabled));
        flagsGrid.AddChild(_ngPlusCheck);

        AddActionButton(flagsGrid, "Reset Moral Choice (choice_reliquary_seal)", () =>
            Mutate(() => GameSession.Instance.DebugResetMoralChoice("choice_reliquary_seal")));

        return scroll;
    }

    private Control BuildUnlocksAndSnapshotsTab()
    {
        var scroll = new ScrollContainer
        {
            Name = "3. Unlocks, Hot-Reload & Snapshots",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };

        var vbox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        vbox.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(vbox);

        vbox.AddChild(CreateSectionTitle("PROGRESSION, UNLOCKS & STATE TOOLS"));

        var unlockGrid = new GridContainer { Columns = 3 };
        unlockGrid.AddThemeConstantOverride("h_separation", 8);
        unlockGrid.AddThemeConstantOverride("v_separation", 6);
        vbox.AddChild(unlockGrid);

        AddActionButton(unlockGrid, "Unlock All Aspects (3x4x3)", () => Mutate(() => GameSession.Instance.DebugUnlockAllAspects()));
        AddActionButton(unlockGrid, "Unlock All 3 Mentors", () => Mutate(() => GameSession.Instance.DebugUnlockAllMentors()));
        AddActionButton(unlockGrid, "Unlock All Codex Skills", () => Mutate(() => GameSession.Instance.DebugUnlockAllCodexSkills()));
        AddActionButton(unlockGrid, "Grant Meals & Fishing Supplies", () => Mutate(() => GameSession.Instance.DebugGrantAllMealsAndFishingSupplies(5)));
        AddActionButton(unlockGrid, "Max Haven Plots (Tier 2)", () => Mutate(() => GameSession.Instance.DebugUpgradeAllHavenPlotsToMax()));
        AddActionButton(unlockGrid, "+3 Haven Ticks", () => Mutate(() => GameSession.Instance.DebugAddHavenTicks(3)));
        AddActionButton(unlockGrid, "+1000 Zenny", () => Mutate(() => GameSession.Instance.DebugAddZenny(1000)));
        AddActionButton(unlockGrid, "Max Slice Bonds (Rank 2)", () => Mutate(() => GameSession.Instance.DebugMaxSliceBonds()));
        AddActionButton(unlockGrid, "Toggle NG+ Vault Flag", () => Mutate(() => GameSession.Instance.DebugToggleNgPlus()));

        var levelAndMasterRow = new HBoxContainer();
        levelAndMasterRow.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(levelAndMasterRow);

        AddActionButton(levelAndMasterRow, "Set Party Lv 10", () => Mutate(() => GameSession.Instance.DebugSetPartyLevel(10)));
        AddActionButton(levelAndMasterRow, "Set Party Lv 15", () => Mutate(() => GameSession.Instance.DebugSetPartyLevel(15)));
        AddActionButton(levelAndMasterRow, "Set Party Lv 20", () => Mutate(() => GameSession.Instance.DebugSetPartyLevel(20)));
        AddActionButton(levelAndMasterRow, "UNLOCK ALL SLICE CONTENT", () => Mutate(() => GameSession.Instance.DebugUnlockAllVerticalSliceContent()));

        vbox.AddChild(new HSeparator());
        vbox.AddChild(CreateSectionTitle("LIVE EXTERNAL JSON HOT-RELOAD (data/*.json)"));

        var reloadRow = new HBoxContainer();
        reloadRow.AddThemeConstantOverride("separation", 10);
        vbox.AddChild(reloadRow);

        var reloadBtn = new Button
        {
            Text = "Reload External data/*.json Live",
            CustomMinimumSize = new Vector2(260, 36)
        };
        reloadBtn.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            TriggerHotReload();
        };
        reloadRow.AddChild(reloadBtn);

        _hotReloadStatusLabel = new Label
        {
            Text = "Ready — edits to data/*.json hot-reload safely without restarting Godot.",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _hotReloadStatusLabel.AddThemeFontSizeOverride("font_size", 13);
        _hotReloadStatusLabel.AddThemeColorOverride("font_color", UiThemeFactory.TextMuted);
        reloadRow.AddChild(_hotReloadStatusLabel);

        vbox.AddChild(new HSeparator());
        vbox.AddChild(CreateSectionTitle("INSTANT NAMED SNAPSHOTS (user://playtest_snapshots/)"));

        for (int i = 0; i < _quickSlots.Length; i++)
        {
            string slot = _quickSlots[i];
            var slotRow = new HBoxContainer();
            slotRow.AddThemeConstantOverride("separation", 8);
            vbox.AddChild(slotRow);

            var nameLbl = new Label
            {
                Text = slot,
                CustomMinimumSize = new Vector2(80, 0)
            };
            nameLbl.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
            slotRow.AddChild(nameLbl);

            AddActionButton(slotRow, $"Save {slot}", () => TriggerSaveSnapshot(slot));
            AddActionButton(slotRow, $"Load {slot}", () => TriggerLoadSnapshot(slot));
            AddActionButton(slotRow, "Delete", () =>
            {
                GameSession.Instance.DeleteSnapshotOnDisk(slot);
                _snapshotFeedbackLabel.Text = $"Deleted snapshot '{slot}'.";
                RefreshSnapshotStatuses();
            });

            var statusLbl = new Label
            {
                Text = "(empty)",
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            statusLbl.AddThemeFontSizeOverride("font_size", 12);
            statusLbl.AddThemeColorOverride("font_color", UiThemeFactory.TextMuted);
            slotRow.AddChild(statusLbl);
            _slotStatusLabels[slot] = statusLbl;
        }

        var customRow = new HBoxContainer();
        customRow.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(customRow);

        _customSlotInput = new LineEdit
        {
            PlaceholderText = "Custom snapshot slot name (e.g. boss2_feral_test)",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        customRow.AddChild(_customSlotInput);

        AddActionButton(customRow, "Save Custom", () =>
        {
            string slot = _customSlotInput.Text.Trim();
            if (!string.IsNullOrWhiteSpace(slot))
            {
                TriggerSaveSnapshot(slot);
            }
        });
        AddActionButton(customRow, "Load Custom", () =>
        {
            string slot = _customSlotInput.Text.Trim();
            if (!string.IsNullOrWhiteSpace(slot))
            {
                TriggerLoadSnapshot(slot);
            }
        });

        _snapshotFeedbackLabel = new Label
        {
            Text = "Select any slot to save or restore full deterministic GameState.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _snapshotFeedbackLabel.AddThemeFontSizeOverride("font_size", 12);
        _snapshotFeedbackLabel.AddThemeColorOverride("font_color", UiThemeFactory.TextMuted);
        vbox.AddChild(_snapshotFeedbackLabel);

        return scroll;
    }

    private Control BuildTelemetryTab()
    {
        var root = new VBoxContainer
        {
            Name = "4. Live Telemetry",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        root.AddThemeConstantOverride("separation", 8);

        var toolbar = new HBoxContainer();
        toolbar.AddThemeConstantOverride("separation", 6);
        root.AddChild(toolbar);

        AddActionButton(toolbar, "All", () => SetTelemetryFilter(TelemetryFilterMode.All));
        AddActionButton(toolbar, "Damage / DPS", () => SetTelemetryFilter(TelemetryFilterMode.Damage));
        AddActionButton(toolbar, "Combos", () => SetTelemetryFilter(TelemetryFilterMode.Combos));
        AddActionButton(toolbar, "Strain & Vents", () => SetTelemetryFilter(TelemetryFilterMode.Strain));
        AddActionButton(toolbar, "EX & Disrupt", () => SetTelemetryFilter(TelemetryFilterMode.ExAndDisrupt));

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        toolbar.AddChild(spacer);

        AddActionButton(toolbar, "Refresh", RefreshTelemetryView);
        AddActionButton(toolbar, "Clear Log", () =>
        {
            GameSession.Instance?.State.Telemetry.Clear();
            RefreshTelemetryView();
        });

        _telemetryMetricsLabel = new Label
        {
            Text = "Events: 0 | Total DMG: 0 | Combos: 0 | Reserve Vents: 0 | EX Turns: 0 | Disrupt Breaks: 0"
        };
        _telemetryMetricsLabel.AddThemeFontSizeOverride("font_size", 13);
        _telemetryMetricsLabel.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
        root.AddChild(_telemetryMetricsLabel);

        var logPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        root.AddChild(logPanel);

        _telemetryLogLabel = new RichTextLabel
        {
            BbcodeEnabled = true,
            ScrollFollowing = true,
            SelectionEnabled = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _telemetryLogLabel.AddThemeFontSizeOverride("normal_font_size", 13);
        logPanel.AddChild(_telemetryLogLabel);

        return root;
    }

    private void SetTelemetryFilter(TelemetryFilterMode mode)
    {
        _telemetryFilter = mode;
        ProceduralAudioEngine.Instance?.PlayUiMove();
        RefreshTelemetryView();
    }

    private void RefreshSnapshotStatuses()
    {
        if (GameSession.Instance is null || !GameSession.Instance.IsInitialized)
        {
            return;
        }

        var existing = new HashSet<string>(GameSession.Instance.ListSnapshotSlots(), StringComparer.Ordinal);
        foreach (KeyValuePair<string, Label> kvp in _slotStatusLabels)
        {
            bool saved = existing.Contains(kvp.Key);
            kvp.Value.Text = saved ? "SAVED ON DISK" : "(empty)";
            kvp.Value.AddThemeColorOverride("font_color", saved ? UiThemeFactory.HpGreen : UiThemeFactory.TextMuted);
        }
    }

    private void RefreshTelemetryView()
    {
        if (!GodotObject.IsInstanceValid(_telemetryLogLabel) || GameSession.Instance?.State is null)
        {
            return;
        }

        List<TelemetryEvent> entries = GameSession.Instance.State.Telemetry.Entries;
        int totalDamage = 0;
        int combos = 0;
        int reserveVents = 0;
        int exTurns = 0;
        int disruptBreaks = 0;

        for (int i = 0; i < entries.Count; i++)
        {
            TelemetryEvent ev = entries[i];
            switch (ev.EventType)
            {
                case TelemetryEventType.Damage:
                    totalDamage += Math.Max(0, ev.Value);
                    break;
                case TelemetryEventType.Combo:
                    combos++;
                    break;
                case TelemetryEventType.ReserveVent:
                    reserveVents++;
                    break;
                case TelemetryEventType.ExTurn:
                    exTurns++;
                    break;
                case TelemetryEventType.DisruptBreak:
                    disruptBreaks++;
                    break;
            }
        }

        _telemetryMetricsLabel.Text =
            $"Events: {entries.Count}  |  Total DMG: {totalDamage}  |  Combos: {combos}  |  " +
            $"Reserve Vents: {reserveVents}  |  EX Turns: {exTurns}  |  Disrupt Breaks: {disruptBreaks}  |  Filter: {_telemetryFilter}";

        var sb = new StringBuilder();
        int shown = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            TelemetryEvent ev = entries[i];
            if (!MatchesTelemetryFilter(ev.EventType))
            {
                continue;
            }

            shown++;
            string colorHex = GetTelemetryColorHex(ev.EventType);
            string strainSnippet = ev.StrainBefore != ev.StrainAfter
                ? $" [Strain {ev.StrainBefore}%->{ev.StrainAfter}%]"
                : string.Empty;
            string comboSnippet = !string.IsNullOrWhiteSpace(ev.ComboName)
                ? $" [Combo #{ev.ComboStep}: {ev.ComboName}]"
                : string.Empty;

            sb.Append($"[color=#9BA7B8]#{ev.SequenceId} R{ev.RoundNumber} {ev.Phase}[/color] ");
            sb.Append($"[color={colorHex}][b]{ev.EventType}[/b][/color]: ");
            sb.Append(ev.Summary);
            if (!string.IsNullOrEmpty(comboSnippet))
            {
                sb.Append($"[color=#F7D47A]{comboSnippet}[/color]");
            }

            if (!string.IsNullOrEmpty(strainSnippet))
            {
                sb.Append($"[color=#38D4E8]{strainSnippet}[/color]");
            }

            sb.AppendLine();
        }

        if (shown == 0)
        {
            sb.Append("[color=#B4AEA0]No telemetry events matching this filter yet. Launch a battle or Practice Golem to stream live DPS, Combos, Strain deltas, Reserve Vents, EX Turns, and Disrupt breaks.[/color]");
        }

        _telemetryLogLabel.Text = sb.ToString();
    }

    private bool MatchesTelemetryFilter(TelemetryEventType type) => _telemetryFilter switch
    {
        TelemetryFilterMode.All => true,
        TelemetryFilterMode.Damage => type is TelemetryEventType.Damage or TelemetryEventType.Heal or TelemetryEventType.Counter or TelemetryEventType.CombatSummary,
        TelemetryFilterMode.Combos => type is TelemetryEventType.Combo or TelemetryEventType.Damage,
        TelemetryFilterMode.Strain => type is TelemetryEventType.StrainChange or TelemetryEventType.Transform or TelemetryEventType.Revert or TelemetryEventType.Overburn or TelemetryEventType.FeralCheck or TelemetryEventType.ReserveVent or TelemetryEventType.ReserveAssist,
        TelemetryFilterMode.ExAndDisrupt => type is TelemetryEventType.ExTurn or TelemetryEventType.DisruptBreak or TelemetryEventType.StatusApplied or TelemetryEventType.InsightGain or TelemetryEventType.SkillLearned,
        _ => true
    };

    private static string GetTelemetryColorHex(TelemetryEventType type) => type switch
    {
        TelemetryEventType.Damage => "#F06236",
        TelemetryEventType.Heal => "#49C66D",
        TelemetryEventType.Combo => "#F7D47A",
        TelemetryEventType.StrainChange or TelemetryEventType.Transform or TelemetryEventType.Revert => "#38D4E8",
        TelemetryEventType.ReserveVent or TelemetryEventType.ReserveAssist => "#55D194",
        TelemetryEventType.Overburn or TelemetryEventType.FeralCheck => "#E84747",
        TelemetryEventType.ExTurn or TelemetryEventType.DisruptBreak => "#C43BFF",
        TelemetryEventType.InsightGain or TelemetryEventType.SkillLearned => "#4AA4EC",
        _ => "#F5EFE2"
    };

    private void UpdateHotReloadBanner(bool ok, string message)
    {
        if (!GodotObject.IsInstanceValid(_hotReloadStatusLabel))
        {
            return;
        }

        _hotReloadStatusLabel.Text = message;
        _hotReloadStatusLabel.AddThemeColorOverride(
            "font_color",
            ok ? UiThemeFactory.HpGreen : UiThemeFactory.StrainFeral);
    }

    private void WarpAndClose(string zoneOrLandmarkId)
    {
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        CloseDrawer();
        GameSession.Instance.DebugWarpToPoint(zoneOrLandmarkId);
    }

    private void LaunchCombatAndClose(string encounterPackId, string practiceGolemMode = "")
    {
        bool ambushEx = GodotObject.IsInstanceValid(_ambushExCheck) && _ambushExCheck.ButtonPressed;
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        CloseDrawer();
        GameSession.Instance.RequestBattle(encounterPackId, ambushEx, practiceGolemMode);
    }

    private void LaunchBossRushAndClose()
    {
        bool ambushEx = GodotObject.IsInstanceValid(_ambushExCheck) && _ambushExCheck.ButtonPressed;
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        CloseDrawer();
        EmitSignal(SignalName.DebugBossRushRequested, ambushEx);
    }

    private void OpenOverlayAndClose(string overlayId, string contextId)
    {
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        CloseDrawer();
        GameSession.Instance.RequestOverlay(overlayId, contextId);
    }

    private void Mutate(Action action)
    {
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        action();
        if (GameSession.Instance.ActiveCombat is not null)
        {
            GameSession.Instance.ActiveCombat.DifficultyPreset = GameSession.Instance.State.DifficultyPreset;
        }

        EmitSignal(SignalName.DebugStateMutated);
        RefreshAll();
    }

    private void AddActionButton(Control parent, string text, Action onPressed)
    {
        var btn = new Button
        {
            Text = text,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        btn.Pressed += onPressed;
        parent.AddChild(btn);
    }

    private void AddDifficultyButton(Control parent, DifficultyPreset preset, string label)
    {
        var btn = new Button
        {
            Text = label,
            ToggleMode = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        btn.Pressed += () => Mutate(() => GameSession.Instance.DebugSetDifficulty(preset));
        parent.AddChild(btn);
        _difficultyButtons[preset] = btn;
    }

    private void AddSpeedButton(Control parent, int multiplier, string label)
    {
        var btn = new Button
        {
            Text = label,
            ToggleMode = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        btn.Pressed += () => Mutate(() => GameSession.Instance.DebugSetCombatSpeed(multiplier));
        parent.AddChild(btn);
        _speedButtons[multiplier] = btn;
    }

    private static Label CreateSectionTitle(string text)
    {
        var lbl = new Label { Text = text };
        lbl.AddThemeFontSizeOverride("font_size", 14);
        lbl.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
        return lbl;
    }

    private static StyleBoxFlat CreateDrawerStyle() => new()
    {
        BgColor = new Color("#121824", 0.96f),
        BorderColor = UiThemeFactory.AntiqueGoldBright,
        BorderWidthLeft = 2,
        BorderWidthRight = 2,
        BorderWidthTop = 2,
        BorderWidthBottom = 2,
        CornerRadiusTopLeft = 8,
        CornerRadiusTopRight = 8,
        CornerRadiusBottomLeft = 8,
        CornerRadiusBottomRight = 8,
        ContentMarginLeft = 16,
        ContentMarginRight = 16,
        ContentMarginTop = 14,
        ContentMarginBottom = 14,
        ShadowSize = 10,
        ShadowColor = new Color(0f, 0f, 0f, 0.55f)
    };
}
