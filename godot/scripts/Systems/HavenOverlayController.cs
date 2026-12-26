using Dracokith.App;
using Dracokith.Core.Data;
using Dracokith.Core.MetaLoops;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.World;
using Godot;

namespace Dracokith.Systems;

/// <summary>
/// Hearthward Haven management overlay (<c>overlayId = "haven"</c>):
/// 4 deterministic battle-ticked plots (ZERO real-time clocks), 4 freely reassignable residents,
/// Artisan Forge &amp; Fieldcraft shops (with Bram/Tilli discounts &amp; Aspect Lore Tablet),
/// Combat Arena / Boss Rush &amp; Practice Golem launcher, and Mentor Growth Respec Shrine.
/// </summary>
public partial class HavenOverlayController : OverlayBase
{
    private static readonly (string ModeId, string Label, string Description)[] PracticeGolemModes =
    [
        ("neutral", "Neutral Dummy", "Standard regenerating target for Combo, DPS & Strain testing."),
        ("counter_tester", "Counter Tester", "Strikes Front Row every round to test Vanguard & Bastion Counter rates."),
        ("flat_barrier_100", "Flat Barrier (100)", "Projects a 100 Flat Barrier to test Feral Brink & Brenna Barrier-Pierce."),
        ("disrupt_test", "Disrupt Charge", "Telegraphs a heavy charge to test 100-pt Disrupt Meter breaks & EX Turns.")
    ];

    public override string OverlayId => "haven";

    private Label _subtitleLabel = null!;
    private Label _statusLabel = null!;
    private Button _closeButton = null!;
    private Button _sanctuaryRestBtn = null!;
    private TabContainer _tabs = null!;

    // Tab 0: Plots & Residents
    private GridContainer _plotsGrid = null!;
    private VBoxContainer _residentsList = null!;

    // Tab 1: Forge & Fieldcraft Shop
    private Label _forgeDiscountLabel = null!;
    private VBoxContainer _forgeRecipesList = null!;
    private VBoxContainer _forgeStockList = null!;
    private Label _fieldcraftDiscountLabel = null!;
    private VBoxContainer _fieldcraftStockList = null!;
    private PanelContainer _loreTabletCard = null!;

    // Tab 2: Arena & Practice Golem
    private VBoxContainer _golemModesBox = null!;
    private Button _launchGolemBtn = null!;
    private Label _arenaTierStatusLabel = null!;
    private VBoxContainer _arenaChallengesBox = null!;
    private string _selectedGolemMode = "neutral";

    // Tab 3: Growth Respec Shrine
    private Label _respecShrineStatusLabel = null!;
    private HBoxContainer _respecHeroRow = null!;
    private HBoxContainer _respecMentorRow = null!;
    private Label _respecPreviewLabel = null!;
    private Button _executeRespecBtn = null!;
    private string _selectedRespecHeroId = "hero_kael";
    private string? _selectedRespecMentorId;

    protected override void BuildUi()
    {
        BuildStandardShell(
            "Hearthward Haven — Frontier Settlement Ledger",
            "Deterministic battle-ticked construction (1 Battle or Discovery = +1 Tick • ZERO real-time clocks • ZERO resident lockouts).",
            out VBoxContainer body,
            out _closeButton,
            out _subtitleLabel,
            out _statusLabel);

        // Quick Sanctuary Rest bar (clearly contrasting Town Inn/Haven Sanctuary vs Campfire)
        var topStrip = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        topStrip.AddThemeConstantOverride("separation", 10);
        body.AddChild(topStrip);

        Label restNotice = CreateBodyLabel(
            "Hearthward Haven Sanctuary Rest cures KO Exhaustion trauma stacks (-10% MaxHP/stack), restores 100% HP/AP, and grounds Strain to 0%.",
            UiThemeFactory.ParchmentWarm,
            13);
        restNotice.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        topStrip.AddChild(restNotice);

        _sanctuaryRestBtn = new Button
        {
            Text = "Sanctuary Rest (Cure KO Exhaustion)",
            CustomMinimumSize = new Vector2(270, 34)
        };
        _sanctuaryRestBtn.Pressed += OnSanctuaryRestPressed;
        topStrip.AddChild(_sanctuaryRestBtn);

        _tabs = new TabContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        body.AddChild(_tabs);

        BuildPlotsAndResidentsTab();
        BuildForgeAndFieldcraftTab();
        BuildArenaTab();
        BuildRespecShrineTab();

        _tabs.TabChanged += _ =>
        {
            if (IsOverlayOpen)
            {
                PlayMove();
            }
        };
    }

    private void BuildPlotsAndResidentsTab()
    {
        var root = new HBoxContainer
        {
            Name = "Plots & Residents",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        root.AddThemeConstantOverride("separation", 12);
        _tabs.AddChild(root);

        // Left: 4 Battle-Ticked Plots
        var plotsCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.56f,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        plotsCol.AddThemeConstantOverride("separation", 6);
        root.AddChild(plotsCol);

        plotsCol.AddChild(CreateSectionTitle("4 Battle-Ticked Haven Plots", UiThemeFactory.AntiqueGoldBright, 16));
        var plotsScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        plotsCol.AddChild(plotsScroll);

        _plotsGrid = new GridContainer
        {
            Columns = 2,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _plotsGrid.AddThemeConstantOverride("h_separation", 8);
        _plotsGrid.AddThemeConstantOverride("v_separation", 8);
        plotsScroll.AddChild(_plotsGrid);

        // Right: 4 Freely Reassignable Multi-Clan Residents
        var resCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.44f,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        resCol.AddThemeConstantOverride("separation", 6);
        root.AddChild(resCol);

        resCol.AddChild(CreateSectionTitle("4 Reassignable Residents (Free Anytime)", UiThemeFactory.AntiqueGoldBright, 16));
        resCol.AddChild(CreateBodyLabel(
            "Assign a resident to their ★ Specialty Plot to cut Tier-2 build ticks by -1 (min 1) and activate discounts/bonuses!",
            UiThemeFactory.TextMuted,
            12));

        var resScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        resCol.AddChild(resScroll);

        _residentsList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _residentsList.AddThemeConstantOverride("separation", 6);
        resScroll.AddChild(_residentsList);
    }

    private void BuildForgeAndFieldcraftTab()
    {
        var split = new HBoxContainer
        {
            Name = "Forge & Fieldcraft Shop",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        split.AddThemeConstantOverride("separation", 12);
        _tabs.AddChild(split);

        // Left: Artisan Forge Recipes + Forge Stock
        var leftCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        leftCol.AddThemeConstantOverride("separation", 6);
        split.AddChild(leftCol);

        leftCol.AddChild(CreateSectionTitle("Artisan Forge (plot_forge)", UiThemeFactory.AntiqueGoldBright, 16));
        _forgeDiscountLabel = CreateBodyLabel(string.Empty, UiThemeFactory.HpGreen, 12);
        leftCol.AddChild(_forgeDiscountLabel);

        var forgeScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        leftCol.AddChild(forgeScroll);

        var forgeInner = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        forgeInner.AddThemeConstantOverride("separation", 8);
        forgeScroll.AddChild(forgeInner);

        forgeInner.AddChild(CreateBodyLabel("Forge Crafting Recipes (Reagents/Fish + Zenny):", UiThemeFactory.ParchmentWarm, 13));
        _forgeRecipesList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _forgeRecipesList.AddThemeConstantOverride("separation", 6);
        forgeInner.AddChild(_forgeRecipesList);

        forgeInner.AddChild(new HSeparator());
        forgeInner.AddChild(CreateBodyLabel("Forge Direct Purchase Stock:", UiThemeFactory.ParchmentWarm, 13));
        _forgeStockList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _forgeStockList.AddThemeConstantOverride("separation", 6);
        forgeInner.AddChild(_forgeStockList);

        // Right: Fieldcraft Supplier + Decoded Aspect Lore Tablet
        var rightCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightCol.AddThemeConstantOverride("separation", 6);
        split.AddChild(rightCol);

        rightCol.AddChild(CreateSectionTitle("Fieldcraft & Fishing Supplier (plot_fieldcraft)", UiThemeFactory.DraconicAzure, 16));
        _fieldcraftDiscountLabel = CreateBodyLabel(string.Empty, UiThemeFactory.HpGreen, 12);
        rightCol.AddChild(_fieldcraftDiscountLabel);

        _loreTabletCard = CreateStyledCard(UiThemeFactory.DraconicAzure, UiThemeFactory.SlateDark, padH: 10, padV: 8);
        _loreTabletCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rightCol.AddChild(_loreTabletCard);

        var fcScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightCol.AddChild(fcScroll);

        _fieldcraftStockList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _fieldcraftStockList.AddThemeConstantOverride("separation", 6);
        fcScroll.AddChild(_fieldcraftStockList);
    }

    private void BuildArenaTab()
    {
        var split = new HBoxContainer
        {
            Name = "Combat Arena & Practice Golem",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        split.AddThemeConstantOverride("separation", 12);
        _tabs.AddChild(split);

        // Left: Practice Golem Card
        PanelContainer golemCard = CreateStyledCard(UiThemeFactory.DraconicAzure, UiThemeFactory.SlateDark, padH: 12, padV: 10);
        golemCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        golemCard.SizeFlagsVertical = SizeFlags.ExpandFill;
        split.AddChild(golemCard);

        var golemVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        golemVBox.AddThemeConstantOverride("separation", 8);
        golemCard.AddChild(golemVBox);

        var golemHead = new HBoxContainer();
        golemHead.AddThemeConstantOverride("separation", 10);
        golemVBox.AddChild(golemHead);

        var golemTex = new TextureRect
        {
            Texture = ProceduralSpriteFactory.GetEnemySprite("enemy_practice_golem"),
            CustomMinimumSize = new Vector2(68, 68),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        };
        ProceduralSpriteFactory.ApplyNearestFilter(golemTex);
        golemHead.AddChild(golemTex);

        var golemTitleCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        golemTitleCol.AddChild(CreateSectionTitle("Hearthward Tactics Practice Golem", UiThemeFactory.DraconicAzure, 17));
        golemTitleCol.AddChild(CreateBodyLabel(
            "Live regenerating combat sandbox (Tier 1+). Test 3-Slot Aspect Looms, Directional Combos, Counters, Flat Barriers, and Disrupt Breaks with live telemetry!",
            UiThemeFactory.TextMuted,
            12));
        golemHead.AddChild(golemTitleCol);

        golemVBox.AddChild(CreateBodyLabel("Select Practice Golem Mode:", UiThemeFactory.AntiqueGoldBright, 13));

        _golemModesBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        _golemModesBox.AddThemeConstantOverride("separation", 6);
        golemVBox.AddChild(_golemModesBox);

        _launchGolemBtn = new Button
        {
            Text = "Launch Practice Golem Battle!",
            CustomMinimumSize = new Vector2(0, 42)
        };
        _launchGolemBtn.Pressed += OnLaunchPracticeGolemPressed;
        golemVBox.AddChild(_launchGolemBtn);

        // Right: Sunspire 3-Boss Rush & Arena Challenges
        PanelContainer arenaCard = CreateStyledCard(UiThemeFactory.AntiqueGold, UiThemeFactory.SlateDark, padH: 12, padV: 10);
        arenaCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        arenaCard.SizeFlagsVertical = SizeFlags.ExpandFill;
        split.AddChild(arenaCard);

        var arenaVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        arenaVBox.AddThemeConstantOverride("separation", 8);
        arenaCard.AddChild(arenaVBox);

        arenaVBox.AddChild(CreateSectionTitle("Combat Arena — Sunspire Boss Rush", UiThemeFactory.AntiqueGoldBright, 17));
        _arenaTierStatusLabel = CreateBodyLabel(string.Empty, UiThemeFactory.TextMuted, 13);
        arenaVBox.AddChild(_arenaTierStatusLabel);

        var arenaScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        arenaVBox.AddChild(arenaScroll);

        _arenaChallengesBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _arenaChallengesBox.AddThemeConstantOverride("separation", 8);
        arenaScroll.AddChild(_arenaChallengesBox);
    }

    private void BuildRespecShrineTab()
    {
        var root = new VBoxContainer
        {
            Name = "Growth Respec Shrine",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        root.AddThemeConstantOverride("separation", 8);
        _tabs.AddChild(root);

        PanelContainer headerCard = CreateStyledCard(UiThemeFactory.AntiqueGold, UiThemeFactory.SlateDark, padH: 12, padV: 8);
        headerCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        root.AddChild(headerCard);

        var headerRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        headerRow.AddThemeConstantOverride("separation", 12);
        headerCard.AddChild(headerRow);

        headerRow.AddChild(CreatePortraitRect("npc_respec_keeper", GameSession.Instance?.Db, 64, "neutral"));

        var headInfo = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        headInfo.AddThemeConstantOverride("separation", 2);
        headerRow.AddChild(headInfo);

        headInfo.AddChild(CreateSectionTitle("Archivist Orlo — Mentor Growth Recalibration (Respec)", UiThemeFactory.AntiqueGoldBright, 16));
        _respecShrineStatusLabel = CreateBodyLabel(string.Empty, UiThemeFactory.TextLight, 13);
        headInfo.AddChild(_respecShrineStatusLabel);

        root.AddChild(CreateBodyLabel("1. Choose Hero to Recalibrate:", UiThemeFactory.AntiqueGoldBright, 13));
        _respecHeroRow = new HBoxContainer();
        _respecHeroRow.AddThemeConstantOverride("separation", 6);
        root.AddChild(_respecHeroRow);

        root.AddChild(CreateBodyLabel("2. Choose Target Mentor Growth Curve (Replays all Lv 1 -> Current Level level-ups):", UiThemeFactory.AntiqueGoldBright, 13));
        _respecMentorRow = new HBoxContainer();
        _respecMentorRow.AddThemeConstantOverride("separation", 6);
        root.AddChild(_respecMentorRow);

        PanelContainer previewPanel = CreateStyledCard(UiThemeFactory.DraconicAzure, UiThemeFactory.SlateDark, padH: 14, padV: 12);
        previewPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        previewPanel.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(previewPanel);

        _respecPreviewLabel = CreateBodyLabel(string.Empty, UiThemeFactory.ParchmentLight, 14);
        previewPanel.AddChild(_respecPreviewLabel);

        _executeRespecBtn = new Button
        {
            Text = "Perform Growth Recalibration",
            CustomMinimumSize = new Vector2(0, 42)
        };
        _executeRespecBtn.Pressed += OnExecuteRespecPressed;
        root.AddChild(_executeRespecBtn);
    }

    protected override void OnOverlayOpened(string contextId)
    {
        if (TryGetSession(out GameSession session) && !string.IsNullOrWhiteSpace(session.State.Haven.PracticeGolemMode))
        {
            _selectedGolemMode = session.State.Haven.PracticeGolemMode;
        }

        if (contextId.Contains("forge", StringComparison.OrdinalIgnoreCase) ||
            contextId.Contains("fieldcraft", StringComparison.OrdinalIgnoreCase))
        {
            _tabs.CurrentTab = 1;
        }
        else if (contextId.Contains("arena", StringComparison.OrdinalIgnoreCase) ||
                 contextId.Contains("golem", StringComparison.OrdinalIgnoreCase))
        {
            _tabs.CurrentTab = 2;
        }
        else if (contextId.Contains("respec", StringComparison.OrdinalIgnoreCase) ||
                 contextId.Contains("shrine", StringComparison.OrdinalIgnoreCase))
        {
            _tabs.CurrentTab = 3;
        }
        else
        {
            _tabs.CurrentTab = 0;
        }
    }

    protected override Control? GetInitialFocusControl() => _sanctuaryRestBtn;

    protected override void RefreshContent()
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        BalanceDatabase db = session.Db;
        GameState state = session.State;

        int tier2Count = HavenEngine.CountPlotsAtTierOrHigher(state, db, 2);
        _statusLabel.Text =
            $"Battle Ticks: {state.Haven.TotalBattleTicks}  |  Tier-2 Plots: {tier2Count}/{db.HavenPlots.Count}  |  {state.Zenny} Zenny";
        _subtitleLabel.Text =
            "Hearthward Haven — Deterministic Battle-Tick Construction (1 Battle or Discovery = +1 Tick, ZERO real-time clocks)";

        RefreshPlotsAndResidents(session);
        RefreshForgeAndFieldcraft(session);
        RefreshArenaTab(session);
        RefreshRespecShrineTab(session);
    }

    private void RefreshPlotsAndResidents(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        ClearChildren(_plotsGrid);
        foreach (HavenPlotDefinition plot in db.HavenPlots.Values.OrderBy(p => p.Id, StringComparer.Ordinal))
        {
            int tier = state.Haven.GetPlotLevel(plot.Id);
            bool inProgress = state.Haven.PlotUpgradeInProgress.TryGetValue(plot.Id, out bool prog) && prog;
            int remaining = state.Haven.PlotUpgradeTicksRemaining.TryGetValue(plot.Id, out int rem) ? rem : 0;
            bool hasSpecialty = HavenEngine.IsSpecialtyResidentAssigned(state, db, plot.Id);
            int effectiveTicks = HavenEngine.GetEffectiveUpgradeTicks(state, db, plot.Id);

            PanelContainer card = CreateStyledCard(
                borderColor: tier >= plot.MaxTier ? UiThemeFactory.HpGreen : (inProgress ? UiThemeFactory.DraconicAzure : UiThemeFactory.AntiqueGold),
                bgColor: UiThemeFactory.SlateDark,
                padH: 10,
                padV: 8);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var v = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            v.AddThemeConstantOverride("separation", 5);
            card.AddChild(v);

            var head = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            head.AddThemeConstantOverride("separation", 6);
            v.AddChild(head);

            Label plotNameLbl = CreateSectionTitle(plot.Name, UiThemeFactory.ParchmentLight, 15);
            plotNameLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            head.AddChild(plotNameLbl);
            head.AddChild(CreateBadge($"Tier {tier}/{plot.MaxTier}", tier >= plot.MaxTier ? UiThemeFactory.HpGreen : UiThemeFactory.AntiqueGold, 11));

            v.AddChild(CreateBodyLabel(plot.Description ?? string.Empty, UiThemeFactory.TextMuted, 12));

            string specName = db.HavenResidents.TryGetValue(plot.SpecialtyResidentId, out HavenResidentDefinition? specRes)
                ? specRes.Name
                : plot.SpecialtyResidentId;
            v.AddChild(CreateBodyLabel(
                hasSpecialty ? $"★ Specialty Active: {specName}" : $"Specialty Resident: {specName} (unassigned here)",
                hasSpecialty ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextMuted,
                12));

            if (tier >= plot.MaxTier)
            {
                v.AddChild(CreateColoredBar(1, 1, UiThemeFactory.HpGreen, 14));
                v.AddChild(CreateBodyLabel("Tier 2 Complete — All perks & stock unlocked!", UiThemeFactory.HpGreen, 12));
            }
            else if (inProgress)
            {
                int totalTicks = Math.Max(effectiveTicks, remaining);
                int doneTicks = Math.Max(0, totalTicks - remaining);
                v.AddChild(CreateColoredBar(doneTicks, Math.Max(1, totalTicks), UiThemeFactory.DraconicAzure, 14));
                v.AddChild(CreateBodyLabel(
                    $"Upgrading -> Tier {tier + 1}: {doneTicks}/{totalTicks} Battle Ticks ({remaining} remaining)",
                    UiThemeFactory.DraconicAzure,
                    12));
            }
            else
            {
                v.AddChild(CreateColoredBar(0, Math.Max(1, effectiveTicks), UiThemeFactory.AntiqueGoldMuted, 14));
                bool canAfford = state.Zenny >= plot.UpgradeGoldCost;
                string capturedPlotId = plot.Id;
                var upgBtn = new Button
                {
                    Text = $"Start Tier {tier + 1} Upgrade ({plot.UpgradeGoldCost}z • {effectiveTicks} Battle Ticks)",
                    Disabled = !canAfford,
                    CustomMinimumSize = new Vector2(0, 34)
                };
                upgBtn.Pressed += () =>
                {
                    PlotUpgradeStartResult res = session.StartHavenPlotUpgrade(capturedPlotId);
                    if (res.Success)
                    {
                        PlayConfirm();
                        session.ShowToast($"Started {plot.Name} Tier {res.TargetTier} ({res.RequiredTicks} Battle Ticks, -{res.GoldPaid}z)!");
                    }
                    else
                    {
                        PlayCancel();
                        session.ShowToast(res.Error ?? "Cannot start plot upgrade.");
                    }
                };
                v.AddChild(upgBtn);
            }

            _plotsGrid.AddChild(card);
        }

        // Residents Reassignment Dropdowns
        ClearChildren(_residentsList);
        List<HavenPlotDefinition> orderedPlots = db.HavenPlots.Values.OrderBy(p => p.Id, StringComparer.Ordinal).ToList();

        foreach (HavenResidentDefinition res in db.HavenResidents.Values.OrderBy(r => r.Id, StringComparer.Ordinal))
        {
            state.Haven.ResidentAssignments.TryGetValue(res.Id, out string? currentPlotId);
            bool isSpecialtyMatch = string.Equals(currentPlotId, res.SpecialtyPlotId, StringComparison.Ordinal);

            PanelContainer card = CreateStyledCard(
                borderColor: isSpecialtyMatch ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.SlateHover,
                bgColor: UiThemeFactory.SlateDark,
                padH: 8,
                padV: 7);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 8);
            card.AddChild(row);

            row.AddChild(CreatePortraitRect(res.Id, db, 52, isSpecialtyMatch ? "happy" : "neutral"));

            var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            info.AddThemeConstantOverride("separation", 2);
            row.AddChild(info);

            info.AddChild(CreateBodyLabel($"{res.Name} ({res.Clan.Replace('_', ' ')})", UiThemeFactory.ParchmentLight, 14));
            info.AddChild(CreateBodyLabel(res.PerkDescription, isSpecialtyMatch ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextMuted, 11));

            var dropdown = new OptionButton
            {
                CustomMinimumSize = new Vector2(180, 32),
                SizeFlagsVertical = SizeFlags.ShrinkCenter
            };

            int selectedIndex = 0;
            for (int p = 0; p < orderedPlots.Count; p++)
            {
                HavenPlotDefinition plot = orderedPlots[p];
                bool isSpec = string.Equals(plot.Id, res.SpecialtyPlotId, StringComparison.Ordinal);
                dropdown.AddItem(isSpec ? $"★ {plot.Name}" : plot.Name, p);
                if (string.Equals(plot.Id, currentPlotId, StringComparison.Ordinal))
                {
                    selectedIndex = p;
                }
            }
            dropdown.Selected = selectedIndex;

            string capturedResidentId = res.Id;
            dropdown.ItemSelected += idx =>
            {
                int i = (int)idx;
                if (i >= 0 && i < orderedPlots.Count)
                {
                    string targetPlotId = orderedPlots[i].Id;
                    ResidentAssignResult assignRes = session.AssignHavenResident(capturedResidentId, targetPlotId);
                    if (assignRes.Success)
                    {
                        PlayConfirm();
                        session.ShowToast(
                            $"{res.Name} assigned to {orderedPlots[i].Name}" +
                            (assignRes.IsSpecialtyMatch ? " (★ Specialty Bonus Active!)" : "."));
                    }
                }
            };
            row.AddChild(dropdown);

            _residentsList.AddChild(card);
        }
    }

    private void RefreshForgeAndFieldcraft(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        // Forge Discount & Recipes
        int forgeTier = state.Haven.GetPlotLevel(HavenEngine.ForgePlotId);
        double bramDiscount = HavenEngine.GetSpecialtyResidentDiscount(state, db, HavenEngine.ForgePlotId);
        _forgeDiscountLabel.Text = bramDiscount > 0.0
            ? $"Tier {forgeTier}/2  •  ★ Bram Assigned: {(int)Math.Round(bramDiscount * 100)}% Forge Crafting & Shop Discount!"
            : $"Tier {forgeTier}/2  •  Assign Bram the Ember-Smith to plot_forge for 15% off!";
        _forgeDiscountLabel.AddThemeColorOverride("font_color", bramDiscount > 0.0 ? UiThemeFactory.HpGreen : UiThemeFactory.TextMuted);

        ClearChildren(_forgeRecipesList);
        foreach (ForgeRecipeDefinition recipe in db.ForgeRecipes.Values.OrderBy(r => r.RequiresPlotTier).ThenBy(r => r.Id, StringComparer.Ordinal))
        {
            string outName = ResolveItemName(db, recipe.OutputItemId);
            string outDesc = ResolveItemDescription(db, recipe.OutputItemId);
            int effCost = bramDiscount > 0.0
                ? Math.Max(0, (int)Math.Floor(recipe.GoldCost * (1.0 - bramDiscount)))
                : recipe.GoldCost;
            bool tierMet = forgeTier >= recipe.RequiresPlotTier;

            var ingCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string ing in recipe.IngredientIds)
            {
                ingCounts[ing] = (ingCounts.TryGetValue(ing, out int c) ? c : 0) + 1;
            }
            bool hasIngs = ingCounts.All(kvp => state.Party.GetItemCount(kvp.Key) >= kvp.Value);
            bool canCraft = tierMet && hasIngs && state.Zenny >= effCost;

            PanelContainer card = CreateStyledCard(
                borderColor: canCraft ? UiThemeFactory.AntiqueGold : UiThemeFactory.SlateHover,
                bgColor: UiThemeFactory.SlateDark,
                padH: 8,
                padV: 6);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 8);
            card.AddChild(row);

            var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            info.AddThemeConstantOverride("separation", 2);
            row.AddChild(info);

            info.AddChild(CreateBodyLabel($"{outName} (Requires Forge T{recipe.RequiresPlotTier})", tierMet ? UiThemeFactory.ParchmentLight : UiThemeFactory.TextDisabled, 14));
            info.AddChild(CreateBodyLabel(outDesc, UiThemeFactory.TextMuted, 11));

            string ingSummary = string.Join(", ", ingCounts.Select(kvp => $"{ResolveItemName(db, kvp.Key)} {state.Party.GetItemCount(kvp.Key)}/{kvp.Value}"));
            string priceStr = bramDiscount > 0.0 && effCost < recipe.GoldCost
                ? $"{effCost}z (was {recipe.GoldCost}z, -15%)"
                : $"{effCost}z";
            info.AddChild(CreateBodyLabel($"Needs: {ingSummary}  •  Cost: {priceStr}", hasIngs ? UiThemeFactory.DraconicAzure : UiThemeFactory.StrainOverdrive, 11));

            string capturedRecipeId = recipe.Id;
            var craftBtn = new Button
            {
                Text = tierMet ? $"Craft ({effCost}z)" : $"Needs T{recipe.RequiresPlotTier}",
                Disabled = !canCraft,
                CustomMinimumSize = new Vector2(110, 34),
                SizeFlagsVertical = SizeFlags.ShrinkCenter
            };
            craftBtn.Pressed += () =>
            {
                ForgeCraftResult res = session.CraftForgeRecipe(capturedRecipeId);
                if (res.Success)
                {
                    PlayConfirm();
                    session.ShowToast($"Crafted {ResolveItemName(db, res.OutputItemId)} (-{res.GoldPaid}z)!");
                }
                else
                {
                    PlayCancel();
                    session.ShowToast(res.Error ?? "Cannot craft recipe.");
                }
            };
            row.AddChild(craftBtn);

            _forgeRecipesList.AddChild(card);
        }

        // Forge Direct Stock
        PopulatePlotStockList(session, HavenEngine.ForgePlotId, _forgeStockList);

        // Fieldcraft Discount, Aspect Lore Tablet & Stock
        int fcTier = state.Haven.GetPlotLevel(HavenEngine.FieldcraftPlotId);
        double tilliDiscount = HavenEngine.GetSpecialtyResidentDiscount(state, db, HavenEngine.FieldcraftPlotId);
        _fieldcraftDiscountLabel.Text = tilliDiscount > 0.0
            ? $"Tier {fcTier}/2  •  ★ Tilli Assigned: {(int)Math.Round(tilliDiscount * 100)}% Supplier Discount!"
            : $"Tier {fcTier}/2  •  Assign Tilli Reed-Weaver to plot_fieldcraft for 10% off!";
        _fieldcraftDiscountLabel.AddThemeColorOverride("font_color", tilliDiscount > 0.0 ? UiThemeFactory.HpGreen : UiThemeFactory.TextMuted);

        ClearChildren(_loreTabletCard);
        var tabletVBox = new VBoxContainer();
        tabletVBox.AddThemeConstantOverride("separation", 3);
        _loreTabletCard.AddChild(tabletVBox);

        if (HavenEngine.IsAspectLoreTabletDecoded(state))
        {
            bool shrineFound = state.WorldSlice.LootedShrineIds.Contains("shrine_stone_bastion");
            tabletVBox.AddChild(CreateSectionTitle(
                shrineFound ? "★ Aspect Lore Tablet Decoded (Shrine Discovered!)" : "★ Aspect Lore Tablet Decoded — Hidden Shrine Clue!",
                UiThemeFactory.DraconicAzure,
                14));
            tabletVBox.AddChild(CreateBodyLabel(
                "\"Cut Alderbrook Vale's thorn-choked creek (Kael: Blade Slash) and shatter the collapsed limestone alcove (Brenna: Heavy Push) to awaken the Monolith of Anchor & Stone (shrine_stone_bastion) — unlocking Stone Affinity & Anchor Catalyst!\"",
                UiThemeFactory.ParchmentLight,
                12));
        }
        else
        {
            tabletVBox.AddChild(CreateSectionTitle("Weathered Aspect Lore Tablet (Locked — Needs Fieldcraft Tier 2)", UiThemeFactory.TextMuted, 14));
            tabletVBox.AddChild(CreateBodyLabel(
                "Upgrade Fieldcraft & Fishing Supplier to Tier 2 so Tilli can decode the Hidden Aspect Shrine coordinates.",
                UiThemeFactory.TextMuted,
                12));
        }

        PopulatePlotStockList(session, HavenEngine.FieldcraftPlotId, _fieldcraftStockList);
    }

    private void PopulatePlotStockList(GameSession session, string plotId, VBoxContainer targetContainer)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        ClearChildren(targetContainer);
        IReadOnlyList<PlotStockEntry> stock = HavenEngine.GetAvailablePlotStock(state, db, plotId);

        foreach (PlotStockEntry entry in stock)
        {
            string name = ResolveItemName(db, entry.ItemId);
            string desc = ResolveItemDescription(db, entry.ItemId);
            int owned = state.Party.GetItemCount(entry.ItemId);
            bool canAfford = state.Zenny >= entry.EffectiveGoldPrice;

            PanelContainer card = CreateStyledCard(UiThemeFactory.SlateHover, UiThemeFactory.SlateDark, padH: 8, padV: 5);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 6);
            card.AddChild(row);

            var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            info.AddThemeConstantOverride("separation", 1);
            row.AddChild(info);

            info.AddChild(CreateBodyLabel($"{name}  (Bag: x{owned})", UiThemeFactory.ParchmentLight, 13));
            string priceNote = entry.DiscountApplied
                ? $"{entry.EffectiveGoldPrice}z (Discounted from {entry.BaseGoldPrice}z)"
                : $"{entry.EffectiveGoldPrice}z";
            info.AddChild(CreateBodyLabel($"{priceNote}  •  {desc}", UiThemeFactory.TextMuted, 11));

            string capturedPlotId = plotId;
            string capturedItemId = entry.ItemId;
            var buyBtn = new Button
            {
                Text = $"Buy ({entry.EffectiveGoldPrice}z)",
                Disabled = !canAfford,
                CustomMinimumSize = new Vector2(106, 32),
                SizeFlagsVertical = SizeFlags.ShrinkCenter
            };
            buyBtn.Pressed += () =>
            {
                PlotPurchaseResult res = session.PurchaseHavenStock(capturedPlotId, capturedItemId, 1);
                if (res.Success)
                {
                    PlayConfirm();
                    session.ShowToast($"Purchased {ResolveItemName(db, res.ItemId)} (-{res.TotalGoldPaid}z)!");
                }
                else
                {
                    PlayCancel();
                    session.ShowToast(res.Error ?? "Could not purchase item.");
                }
            };
            row.AddChild(buyBtn);

            targetContainer.AddChild(card);
        }
    }

    private void RefreshArenaTab(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        ClearChildren(_golemModesBox);
        foreach ((string modeId, string label, string desc) in PracticeGolemModes)
        {
            bool selected = string.Equals(_selectedGolemMode, modeId, StringComparison.Ordinal);
            PanelContainer card = CreateStyledCard(
                borderColor: selected ? UiThemeFactory.DraconicAzure : UiThemeFactory.SlateHover,
                bgColor: selected ? new Color("#1D3347") : UiThemeFactory.SlateVoid,
                padH: 8,
                padV: 6);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 8);
            card.AddChild(row);

            string capturedMode = modeId;
            var selectBtn = new Button
            {
                Text = selected ? $"[●] {label}" : label,
                CustomMinimumSize = new Vector2(168, 32)
            };
            selectBtn.Pressed += () =>
            {
                PlayMove();
                _selectedGolemMode = capturedMode;
                if (!HavenEngine.SetPracticeGolemMode(state, db, capturedMode))
                {
                    state.Haven.PracticeGolemMode = capturedMode;
                }
                RefreshArenaTab(session);
            };
            row.AddChild(selectBtn);

            var descLbl = CreateBodyLabel(desc, UiThemeFactory.TextMuted, 12);
            descLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            descLbl.VerticalAlignment = VerticalAlignment.Center;
            row.AddChild(descLbl);

            _golemModesBox.AddChild(card);
        }

        _launchGolemBtn.Text = $"Launch Practice Golem ({_selectedGolemMode}) -> Isometric Arena";

        // Arena Boss Rush & Challenges
        int arenaTier = state.Haven.GetPlotLevel(HavenEngine.ArenaPlotId);
        bool corvoBonus = HavenEngine.IsSpecialtyResidentAssigned(state, db, HavenEngine.ArenaPlotId);
        _arenaTierStatusLabel.Text =
            $"Combat Arena Tier {arenaTier}/2" +
            (corvoBonus ? "  •  ★ Corvo Assigned: +15% Arena Gold & Party XP Bank!" : "  •  Assign Corvo to plot_arena for +15% payouts!");

        ClearChildren(_arenaChallengesBox);
        foreach (ArenaChallengeDefinition challenge in db.ArenaChallenges.Values.OrderBy(c => c.RequiresPlotTier).ThenBy(c => c.Id, StringComparer.Ordinal))
        {
            bool unlocked = arenaTier >= challenge.RequiresPlotTier;
            bool cleared = state.Haven.ClearedArenaChallengeIds.Contains(challenge.Id);

            PanelContainer card = CreateStyledCard(
                borderColor: unlocked ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.SlateHover,
                bgColor: UiThemeFactory.SlateVoid,
                padH: 10,
                padV: 8);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var v = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            v.AddThemeConstantOverride("separation", 5);
            card.AddChild(v);

            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            v.AddChild(head);
            Label challengeTitle = CreateSectionTitle(challenge.Name, unlocked ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextDisabled, 16);
            challengeTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            head.AddChild(challengeTitle);
            if (cleared)
            {
                head.AddChild(CreateBadge("CLEARED", UiThemeFactory.HpGreen, 11));
            }
            else if (!unlocked)
            {
                head.AddChild(CreateBadge($"Needs Arena Tier {challenge.RequiresPlotTier}", UiThemeFactory.StrainOverdrive, 11));
            }

            v.AddChild(CreateBodyLabel(challenge.Description ?? string.Empty, UiThemeFactory.TextMuted, 12));
            string rewards = string.Join(", ", challenge.RewardItemIds.Select(id => ResolveItemName(db, id)));
            v.AddChild(CreateBodyLabel($"First-Clear Reward: {rewards}", UiThemeFactory.DraconicAzure, 12));

            string capturedChallengeId = challenge.Id;
            var launchBtn = new Button
            {
                Text = unlocked ? $"Launch {challenge.Name} ({challenge.Id})!" : $"Upgrade Arena to Tier {challenge.RequiresPlotTier} to Unlock",
                Disabled = !unlocked,
                CustomMinimumSize = new Vector2(0, 38)
            };
            launchBtn.Pressed += () =>
            {
                PlayConfirm();
                CloseOverlay();
                session.RequestBattle(capturedChallengeId, false, "");
            };
            v.AddChild(launchBtn);

            if (unlocked && challenge.EncounterPackIds.Count > 0)
            {
                var rematchRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                rematchRow.AddThemeConstantOverride("separation", 6);
                v.AddChild(rematchRow);

                for (int b = 0; b < challenge.EncounterPackIds.Count; b++)
                {
                    string packId = challenge.EncounterPackIds[b];
                    string shortTitle = db.EncounterPacks.TryGetValue(packId, out EncounterPackDefinition? pack) && !string.IsNullOrWhiteSpace(pack.Name)
                        ? pack.Name.Split('—').Last().Trim()
                        : packId;
                    var singleBtn = new Button
                    {
                        Text = $"Boss {b + 1}: {shortTitle}",
                        SizeFlagsHorizontal = SizeFlags.ExpandFill
                    };
                    singleBtn.Pressed += () =>
                    {
                        PlayConfirm();
                        CloseOverlay();
                        session.RequestBattle(packId, false, "");
                    };
                    rematchRow.AddChild(singleBtn);
                }
            }

            _arenaChallengesBox.AddChild(card);
        }
    }

    private void RefreshRespecShrineTab(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        int shrineTier = state.Haven.GetPlotLevel(HavenEngine.RespecShrinePlotId);
        int respecCost = MentorEngine.GetRespecCost(state, db);
        bool sableAssigned = HavenEngine.IsSpecialtyResidentAssigned(state, db, HavenEngine.RespecShrinePlotId);
        string costNote = sableAssigned
            ? $"{respecCost} Zenny (25% Sable Discount from {db.RespecGoldCost}z!)"
            : $"{respecCost} Zenny (Assign Sable to plot_respec_shrine -> 112z!)";

        _respecShrineStatusLabel.Text = shrineTier >= 2
            ? $"Respec Shrine Tier 2 ACTIVE!  •  Recalibration Fee: {costNote}"
            : $"Respec Shrine Tier 1 — Upgrade plot_respec_shrine to Tier 2 to unlock Growth Recalibration ({costNote}).";
        _respecShrineStatusLabel.AddThemeColorOverride("font_color", shrineTier >= 2 ? UiThemeFactory.HpGreen : UiThemeFactory.StrainOverdrive);

        if (state.Party.GetHero(_selectedRespecHeroId) is null && state.Party.Heroes.Count > 0)
        {
            _selectedRespecHeroId = state.Party.Heroes[0].HeroId;
        }

        if (!string.IsNullOrWhiteSpace(_selectedRespecMentorId) &&
            (!db.Mentors.ContainsKey(_selectedRespecMentorId) ||
             !MentorEngine.IsMentorUnlocked(state, _selectedRespecMentorId)))
        {
            _selectedRespecMentorId = null;
        }

        // Hero selector buttons
        ClearChildren(_respecHeroRow);
        foreach (HeroRuntimeState hero in state.Party.Heroes)
        {
            string heroName = ResolveActorDisplayName(db, hero.HeroId).Split(' ')[0];
            bool selected = string.Equals(_selectedRespecHeroId, hero.HeroId, StringComparison.Ordinal);
            string capturedHeroId = hero.HeroId;
            var btn = new Button
            {
                Text = selected ? $"[●] {heroName} (Lv{hero.Level})" : $"{heroName} (Lv{hero.Level})"
            };
            btn.Pressed += () =>
            {
                PlayMove();
                _selectedRespecHeroId = capturedHeroId;
                RefreshRespecShrineTab(session);
            };
            _respecHeroRow.AddChild(btn);
        }

        // Mentor selector buttons
        ClearChildren(_respecMentorRow);
        var noneBtn = new Button
        {
            Text = _selectedRespecMentorId is null ? "[●] Unapprenticed (Base)" : "Unapprenticed (Base)"
        };
        noneBtn.Pressed += () =>
        {
            PlayMove();
            _selectedRespecMentorId = null;
            RefreshRespecShrineTab(session);
        };
        _respecMentorRow.AddChild(noneBtn);

        foreach (MentorDefinition mentor in db.Mentors.Values.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            bool unlocked = MentorEngine.IsMentorUnlocked(state, mentor.Id);
            bool selected = string.Equals(_selectedRespecMentorId, mentor.Id, StringComparison.Ordinal);
            string capturedMentorId = mentor.Id;
            var btn = new Button
            {
                Text = selected ? $"[●] {mentor.Name}" : (unlocked ? mentor.Name : $"🔒 {mentor.Name}"),
                Disabled = !unlocked
            };
            btn.Pressed += () =>
            {
                PlayMove();
                _selectedRespecMentorId = capturedMentorId;
                RefreshRespecShrineTab(session);
            };
            _respecMentorRow.AddChild(btn);
        }

        // Exact Before -> After Stat Preview
        HeroRuntimeState? targetHero = state.Party.GetHero(_selectedRespecHeroId);
        if (targetHero is not null && db.Heroes.TryGetValue(targetHero.HeroId, out HeroDefinition? heroDef))
        {
            StatBlock before = MentorEngine.ComputeHeroBaseStats(targetHero, db);
            int levelUps = Math.Max(0, targetHero.Level - 1);
            StatBlock targetPerLevel = !string.IsNullOrWhiteSpace(_selectedRespecMentorId) &&
                                       db.Mentors.TryGetValue(_selectedRespecMentorId, out MentorDefinition? targetMentor)
                ? targetMentor.GrowthDeltas
                : StatBlock.Zero;
            StatBlock after = MentorEngine.ComputeHeroBaseStats(heroDef, targetHero.Level, targetPerLevel.Scale(levelUps));
            StatBlock diff = after - before;

            string currentMentorLabel = !string.IsNullOrWhiteSpace(targetHero.ActiveMentorId) && db.Mentors.TryGetValue(targetHero.ActiveMentorId, out MentorDefinition? cm)
                ? cm.Name
                : "Unapprenticed";
            string targetMentorLabel = !string.IsNullOrWhiteSpace(_selectedRespecMentorId) && db.Mentors.TryGetValue(_selectedRespecMentorId, out MentorDefinition? tm)
                ? tm.Name
                : "Unapprenticed (Base Growth)";

            _respecPreviewLabel.Text =
                $"Hero: {heroDef.Name} (Lv {targetHero.Level} — {levelUps} level-ups replayed)\n" +
                $"Current Active Mentor: {currentMentorLabel}  ->  Target Curve: {targetMentorLabel}\n\n" +
                $"Current Base Stats:    HP {before.Hp}  AP {before.Ap}  PWR {before.Pwr}  DEF {before.Def}  INT {before.Int}  MDEF {before.Mdef}  AGL {before.Agl}  LCK {before.Lck}\n" +
                $"After Respec Stats:    HP {after.Hp}  AP {after.Ap}  PWR {after.Pwr}  DEF {after.Def}  INT {after.Int}  MDEF {after.Mdef}  AGL {after.Agl}  LCK {after.Lck}\n" +
                $"Net Stat Delta:        {FormatStatBlockNonZero(diff, includeSign: true)}\n\n" +
                $"Protected Floors Guarantee: MaxHP >= 30, MaxAP >= 15, Core Stats >= 5.";

            bool canRespec = shrineTier >= 2 && state.Zenny >= respecCost;
            _executeRespecBtn.Disabled = !canRespec;
            _executeRespecBtn.Text = shrineTier < 2
                ? $"Requires Respec Shrine Tier 2 ({respecCost}z)"
                : (state.Zenny < respecCost
                    ? $"Insufficient Zenny ({state.Zenny}/{respecCost}z)"
                    : $"Recalibrate {heroDef.Name}'s Growth ({respecCost} Zenny)");
        }
    }

    private void OnSanctuaryRestPressed()
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        PlayConfirm();
        RestResult res = session.RestAtInn();
        session.ShowToast(
            $"Sanctuary Rest complete! Restored 100% HP/AP, Strain {res.PreviousDelveStrain}% -> 0%, Cleared {res.TotalExhaustionStacksCleared} KO Exhaustion stack(s).");
    }

    private void OnLaunchPracticeGolemPressed()
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        PlayConfirm();
        if (!HavenEngine.SetPracticeGolemMode(session.State, session.Db, _selectedGolemMode))
        {
            session.State.Haven.PracticeGolemMode = _selectedGolemMode;
        }

        string packId = session.Db.PracticeGolemConfig?.EncounterPackId ?? "pack_haven_golem";
        CloseOverlay();
        session.RequestBattle(packId, false, _selectedGolemMode);
    }

    private void OnExecuteRespecPressed()
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        RespecResult result = session.RespecHeroGrowth(_selectedRespecHeroId, _selectedRespecMentorId, requireShrineTier2: true);
        if (!result.Success)
        {
            PlayCancel();
            session.ShowToast(result.Error ?? "Could not perform growth recalibration.");
            return;
        }

        PlayConfirm();
        string heroName = ResolveActorDisplayName(session.Db, result.HeroId);
        session.ShowToast($"Recalibrated {heroName}'s growth (-{result.GoldCostPaid}z)! Delta: {FormatStatBlockNonZero(result.StatsAfter - result.StatsBefore)}");
    }
}
