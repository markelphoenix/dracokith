using Dracokith.App;
using Dracokith.Core.Data;
using Dracokith.Core.MetaLoops;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.World;
using Godot;

namespace Dracokith.Systems;

/// <summary>
/// Stylized Illustrated Regional Parchment Map of Sunspire Reach (<c>overlayId = "world_map"</c>):
/// clickable &amp; gamepad-focusable node pins for <c>zone_frontier_haven</c>, <c>zone_pastoral_valley</c>,
/// and <c>zone_ancient_ruins</c> with instant Fast-Travel + live Micro-Continent Completion Checklist.
/// </summary>
public partial class WorldMapOverlayController : OverlayBase
{
    private static readonly (string ZoneId, Vector2 NormPos, string Tag, Color Accent)[] MapPins =
    [
        ("zone_frontier_haven", new Vector2(0.19f, 0.44f), "Register 2 • Settlement", new Color("#D4A76A")),
        ("zone_pastoral_valley", new Vector2(0.50f, 0.56f), "Register 1 • Pastoral Hub", new Color("#5CC97A")),
        ("zone_ancient_ruins", new Vector2(0.81f, 0.38f), "Register 3/4 • Sub-Dungeon", new Color("#38D4E8"))
    ];

    public override string OverlayId => "world_map";

    private Label _subtitleLabel = null!;
    private Label _statusLabel = null!;
    private Button _closeButton = null!;

    // Left: Illustrated Parchment Map + Node Pin Buttons + Selected Zone Footer
    private Control _mapCanvas = null!;
    private readonly Dictionary<string, Button> _pinButtons = new(StringComparer.Ordinal);
    private Label _selectedZoneTitle = null!;
    private Label _selectedZoneDesc = null!;
    private Button _fastTravelButton = null!;
    private string _selectedZoneId = MicroContinentEngine.ValleyZoneId;
    private double _pulseTime;

    // Right: Live Micro-Continent Completion Checklist
    private ProgressBar _overallProgressBar = null!;
    private Label _overallProgressLabel = null!;
    private VBoxContainer _checklistBox = null!;
    private Button _endingSummaryButton = null!;

    public override void _Process(double delta)
    {
        if (!Visible || !IsOverlayOpen)
        {
            return;
        }

        _pulseTime += delta;
        if (_mapCanvas is not null && GodotObject.IsInstanceValid(_mapCanvas))
        {
            _mapCanvas.QueueRedraw();
            PositionPinButtons();
        }
    }

    protected override void BuildUi()
    {
        BuildStandardShell(
            "Illustrated Regional Map — Sunspire Reach",
            "Instant Fast-Travel across the All-Systems Micro-Continent & live vertical-slice completion tracker.",
            out VBoxContainer body,
            out _closeButton,
            out _subtitleLabel,
            out _statusLabel);

        var split = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        split.AddThemeConstantOverride("separation", 14);
        body.AddChild(split);

        // Left: Parchment Map Canvas + Selected Zone Detail Footer
        var leftCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.62f,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        leftCol.AddThemeConstantOverride("separation", 8);
        split.AddChild(leftCol);

        PanelContainer mapFrame = CreateParchmentPanel(padH: 6, padV: 6);
        mapFrame.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        mapFrame.SizeFlagsVertical = SizeFlags.ExpandFill;
        leftCol.AddChild(mapFrame);

        _mapCanvas = new Control
        {
            CustomMinimumSize = new Vector2(560, 340),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _mapCanvas.Draw += OnDrawRegionalMap;
        mapFrame.AddChild(_mapCanvas);

        // Create focusable / clickable node pin buttons floating on the parchment map
        foreach ((string zoneId, _, _, _) in MapPins)
        {
            string capturedZone = zoneId;
            var pinBtn = new Button
            {
                Text = zoneId,
                CustomMinimumSize = new Vector2(174, 46)
            };
            pinBtn.FocusEntered += () =>
            {
                _selectedZoneId = capturedZone;
                RefreshSelectedZoneDetail();
            };
            pinBtn.Pressed += () =>
            {
                if (string.Equals(_selectedZoneId, capturedZone, StringComparison.Ordinal))
                {
                    PerformFastTravel(capturedZone);
                }
                else
                {
                    PlayMove();
                    _selectedZoneId = capturedZone;
                    RefreshSelectedZoneDetail();
                }
            };
            _mapCanvas.AddChild(pinBtn);
            _pinButtons[zoneId] = pinBtn;
        }

        // Selected Zone Detail Footer
        PanelContainer detailCard = CreateStyledCard(UiThemeFactory.AntiqueGold, UiThemeFactory.SlateDark, padH: 12, padV: 10);
        detailCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        leftCol.AddChild(detailCard);

        var detailRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        detailRow.AddThemeConstantOverride("separation", 12);
        detailCard.AddChild(detailRow);

        var detailInfo = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        detailInfo.AddThemeConstantOverride("separation", 3);
        detailRow.AddChild(detailInfo);

        _selectedZoneTitle = CreateSectionTitle("Alderbrook Vale", UiThemeFactory.AntiqueGoldBright, 16);
        detailInfo.AddChild(_selectedZoneTitle);
        _selectedZoneDesc = CreateBodyLabel(string.Empty, UiThemeFactory.TextMuted, 12);
        detailInfo.AddChild(_selectedZoneDesc);

        _fastTravelButton = new Button
        {
            Text = "Fast-Travel Now",
            CustomMinimumSize = new Vector2(182, 44),
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        _fastTravelButton.Pressed += () => PerformFastTravel(_selectedZoneId);
        detailRow.AddChild(_fastTravelButton);

        // Right: Live Micro-Continent Completion Checklist
        PanelContainer rightCard = CreateStyledCard(UiThemeFactory.AntiqueGold, UiThemeFactory.SlateDark, padH: 12, padV: 10);
        rightCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rightCard.SizeFlagsStretchRatio = 0.38f;
        rightCard.SizeFlagsVertical = SizeFlags.ExpandFill;
        split.AddChild(rightCard);

        var rightVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        rightVBox.AddThemeConstantOverride("separation", 6);
        rightCard.AddChild(rightVBox);

        rightVBox.AddChild(CreateSectionTitle("Sunspire Reach Checklist", UiThemeFactory.AntiqueGoldBright, 16));
        _overallProgressLabel = CreateBodyLabel("Vertical Slice Mastery: 0%", UiThemeFactory.DraconicAzure, 13);
        rightVBox.AddChild(_overallProgressLabel);
        _overallProgressBar = CreateColoredBar(0, 9, UiThemeFactory.DraconicAzure, 14);
        rightVBox.AddChild(_overallProgressBar);

        var checkScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightVBox.AddChild(checkScroll);

        _checklistBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _checklistBox.AddThemeConstantOverride("separation", 5);
        checkScroll.AddChild(_checklistBox);

        _endingSummaryButton = new Button
        {
            Text = "View Ending Chronicle & NG+",
            CustomMinimumSize = new Vector2(0, 36)
        };
        _endingSummaryButton.Pressed += () =>
        {
            PlayConfirm();
            CloseOverlay();
            GameSession.Instance?.RequestOverlay("dialogue", "ending");
        };
        rightVBox.AddChild(_endingSummaryButton);
    }

    protected override void OnOverlayOpened(string contextId)
    {
        if (TryGetSession(out GameSession session))
        {
            _selectedZoneId = session.Db.Zones.ContainsKey(contextId)
                ? contextId
                : session.State.ActiveZoneId;
        }
    }

    protected override Control? GetInitialFocusControl() =>
        _pinButtons.TryGetValue(_selectedZoneId, out Button? btn) ? btn : _fastTravelButton;

    protected override void RefreshContent()
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        BalanceDatabase db = session.Db;
        GameState state = session.State;

        string currentZoneName = db.Zones.TryGetValue(state.ActiveZoneId, out ZoneDefinition? cur)
            ? cur.Name
            : state.ActiveZoneId;
        _statusLabel.Text = $"Current Location: {currentZoneName}  |  Visited: {state.WorldSlice.VisitedZoneIds.Count}/{db.Zones.Count}";
        _subtitleLabel.Text = "Select any zone pin (click twice or click Fast-Travel) to warp instantly across Sunspire Reach.";

        foreach ((string zoneId, _, _, _) in MapPins)
        {
            if (_pinButtons.TryGetValue(zoneId, out Button? btn) && db.Zones.TryGetValue(zoneId, out ZoneDefinition? z))
            {
                bool isHere = string.Equals(state.ActiveZoneId, zoneId, StringComparison.Ordinal);
                bool visited = state.WorldSlice.VisitedZoneIds.Contains(zoneId);
                btn.Text = isHere ? $"★ {z.Name}\n(YOU ARE HERE)" : (visited ? $"{z.Name}\n[Visited]" : $"{z.Name}\n[Travel]");
            }
        }

        PositionPinButtons();
        RefreshSelectedZoneDetail();
        RefreshChecklist(session);
        _mapCanvas.QueueRedraw();
    }

    private void PositionPinButtons()
    {
        Vector2 size = _mapCanvas.Size;
        if (size.X <= 10f || size.Y <= 10f)
        {
            return;
        }

        foreach ((string zoneId, Vector2 norm, _, _) in MapPins)
        {
            if (_pinButtons.TryGetValue(zoneId, out Button? btn))
            {
                Vector2 btnSize = btn.Size.X > 1f && btn.Size.Y > 1f ? btn.Size : btn.CustomMinimumSize;
                Vector2 center = new(size.X * norm.X, size.Y * norm.Y);
                btn.Position = new Vector2(
                    Math.Clamp(center.X - (btnSize.X * 0.5f), 8f, Math.Max(8f, size.X - btnSize.X - 8f)),
                    Math.Clamp(center.Y + 18f, 8f, Math.Max(8f, size.Y - btnSize.Y - 8f)));
            }
        }
    }

    private void RefreshSelectedZoneDetail()
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        BalanceDatabase db = session.Db;
        GameState state = session.State;

        if (!db.Zones.TryGetValue(_selectedZoneId, out ZoneDefinition? zone))
        {
            return;
        }

        bool isHere = string.Equals(state.ActiveZoneId, zone.Id, StringComparison.Ordinal);
        _selectedZoneTitle.Text = $"{zone.Name} (Visual Register {zone.VisualRegister}){(isHere ? " — Current Zone" : string.Empty)}";
        _selectedZoneDesc.Text =
            $"{zone.Description}\n" +
            $"Hubs/Plots: {zone.HubIds.Count}  |  Encounter Packs: {zone.RoamingPackIds.Count}";
        _fastTravelButton.Text = isHere ? $"Warp to {zone.Name} Start" : $"Fast-Travel -> {zone.Name}";
    }

    private void RefreshChecklist(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        int valleyObsTotal = db.FieldObstacles.Values.Count(o => string.Equals(o.ZoneId, MicroContinentEngine.ValleyZoneId, StringComparison.Ordinal));
        int valleyObsDone = db.FieldObstacles.Values.Count(o => string.Equals(o.ZoneId, MicroContinentEngine.ValleyZoneId, StringComparison.Ordinal) &&
                                                                state.WorldSlice.ClearedObstacleIds.Contains(o.Id));

        bool shrineDone = state.WorldSlice.LootedShrineIds.Contains("shrine_stone_bastion");
        int fishCaught = state.Fishing.CaughtSpeciesIds.Count;
        int fishTotal = db.FishSpecies.Count;
        int mealsCooked = state.Mentors.UniqueMealsCooked.Count;
        int mealsTotal = db.Meals.Count;
        int vignettesSeen = state.Bonds.SeenVignetteIds.Count;
        int vignettesTotal = db.BondVignettes.Count;
        int havenTier2 = HavenEngine.CountPlotsAtTierOrHigher(state, db, 2);
        int havenTotal = db.HavenPlots.Count;

        int ruinsPuzzlesTotal = db.FieldObstacles.Values.Count(o => string.Equals(o.ZoneId, MicroContinentEngine.RuinsZoneId, StringComparison.Ordinal));
        int ruinsPuzzlesDone = db.FieldObstacles.Values.Count(o => string.Equals(o.ZoneId, MicroContinentEngine.RuinsZoneId, StringComparison.Ordinal) &&
                                                                   state.WorldSlice.ClearedObstacleIds.Contains(o.Id));

        string[] bossPacks = ["pack_boss_swarm", "pack_boss_warden", "pack_boss_duelist"];
        int bossesDone = bossPacks.Count(p => state.WorldSlice.DefeatedPackIds.Contains(p));

        bool moralDone = state.WorldSlice.MoralChoicesByNode.ContainsKey("choice_reliquary_seal");
        EndingSummary ending = session.EvaluateEndingSummary();
        bool ngVaultViewed = state.WorldSlice.NgPlusVaultViewed;
        bool ngUnlocked = state.IsNgPlus || state.WorldSlice.NgPlusVaultUnlocked;

        (string Title, string Detail, bool Done)[] items =
        [
            ("Valley 6-Hero Field Verbs", $"{valleyObsDone}/{valleyObsTotal} obstacles cleared", valleyObsDone >= valleyObsTotal && valleyObsTotal > 0),
            ("Hidden Aspect Shrine", shrineDone ? "Monolith of Anchor & Stone awakened!" : "Undiscovered (Stone + Anchor)", shrineDone),
            ("Rhythm Fishing & Stamp Card", $"{fishCaught}/{fishTotal} species • {state.Fishing.StampCardBoxes}/6 stamps", fishCaught >= 3),
            ("Campfire Cooking", $"{mealsCooked}/{mealsTotal} unique meals cooked", mealsCooked >= 2),
            ("Companion Bond Vignettes", $"{vignettesSeen}/{vignettesTotal} seen • {BondEngine.CountRomanceCompanionsAtRank(state, db, 2)}/4 Romance R2+", vignettesSeen >= vignettesTotal && vignettesTotal > 0),
            ("Hearthward Haven Plots", $"{havenTier2}/{havenTotal} plots Tier 2 • {state.Haven.TotalBattleTicks} ticks", havenTier2 >= 2),
            ("Sunken Reliquary Puzzles", $"{ruinsPuzzlesDone}/{ruinsPuzzlesTotal} puzzles solved", ruinsPuzzlesDone >= ruinsPuzzlesTotal && ruinsPuzzlesTotal > 0),
            ("3 Contrasting Ruins Bosses", $"{bossesDone}/3 defeated (Swarm / Warden / Arbiter)", bossesDone >= 3),
            ("Stasis Cradle Moral Choice", moralDone ? ending.PrimaryEndingTitle : "Awaiting choice in Inner Sanctum", moralDone),
            ("NG+ Solvayne Perspective Vault", ngVaultViewed ? "Archon Solvayne's Log 01 Viewed!" : (ngUnlocked ? "Unsealed — Ready in Ruins!" : "Sealed (Playthrough 1)"), ngVaultViewed)
        ];

        int completedCount = items.Count(x => x.Done);
        _overallProgressBar.MaxValue = items.Length;
        _overallProgressBar.Value = completedCount;
        int pct = (int)Math.Round((completedCount / (double)items.Length) * 100.0);
        _overallProgressLabel.Text = $"Micro-Continent Completion: {completedCount}/{items.Length} Milestones ({pct}%)";

        ClearChildren(_checklistBox);
        foreach ((string title, string detail, bool done) in items)
        {
            PanelContainer rowCard = CreateStyledCard(
                borderColor: done ? UiThemeFactory.HpGreen : UiThemeFactory.SlateHover,
                bgColor: UiThemeFactory.SlateVoid,
                padH: 8,
                padV: 5,
                borderWidth: 1);
            rowCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var v = new VBoxContainer();
            v.AddThemeConstantOverride("separation", 1);
            rowCard.AddChild(v);

            v.AddChild(CreateBodyLabel(
                $"{(done ? "✓" : "○")} {title}",
                done ? UiThemeFactory.HpGreen : UiThemeFactory.ParchmentLight,
                13));
            v.AddChild(CreateBodyLabel(detail, done ? UiThemeFactory.ParchmentWarm : UiThemeFactory.TextMuted, 11));
            _checklistBox.AddChild(rowCard);
        }

        _endingSummaryButton.Text = moralDone
            ? $"View Ending Chronicle ({ending.PrimaryEndingTitle})"
            : "Preview Ending Chronicle & NG+";
    }

    private void PerformFastTravel(string zoneId)
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        PlayConfirm();
        CloseOverlay();
        session.TravelToZone(zoneId, viaFastTravelMap: true, spawnPoint: "fast_travel");
    }

    private void OnDrawRegionalMap()
    {
        Vector2 size = _mapCanvas.Size;
        if (size.X <= 10f || size.Y <= 10f)
        {
            return;
        }

        // Warm Yoshikawa watercolor parchment base
        _mapCanvas.DrawRect(new Rect2(0, 0, size.X, size.Y), UiThemeFactory.ParchmentLight);
        _mapCanvas.DrawRect(new Rect2(6, 6, size.X - 12, size.Y - 12), UiThemeFactory.ParchmentWarm, filled: false, width: 2.5f);

        // Stylized terrain biomes (West Frontier Plateau, Center Emerald Valley, East Oxidized Reliquary Spires)
        Vector2 havenPos = new(size.X * MapPins[0].NormPos.X, size.Y * MapPins[0].NormPos.Y);
        Vector2 valleyPos = new(size.X * MapPins[1].NormPos.X, size.Y * MapPins[1].NormPos.Y);
        Vector2 ruinsPos = new(size.X * MapPins[2].NormPos.X, size.Y * MapPins[2].NormPos.Y);

        _mapCanvas.DrawCircle(havenPos, 74f, new Color("#D8B884", 0.36f));
        _mapCanvas.DrawCircle(valleyPos, 92f, new Color("#88BA78", 0.32f));
        _mapCanvas.DrawCircle(ruinsPos, 78f, new Color("#65A3B0", 0.34f));

        // Winding Alder Brook river curve across Valley
        Vector2[] river =
        [
            new(size.X * 0.43f, size.Y * 0.14f),
            new(size.X * 0.48f, size.Y * 0.36f),
            new(size.X * 0.56f, size.Y * 0.54f),
            new(size.X * 0.52f, size.Y * 0.78f),
            new(size.X * 0.62f, size.Y * 0.94f)
        ];
        _mapCanvas.DrawPolyline(river, new Color("#4D9EC4", 0.68f), 7f, antialiased: true);

        // Frontier Road (Haven <-> Valley) & Eastern Cliff Road (Valley <-> Ruins)
        _mapCanvas.DrawLine(havenPos, valleyPos, new Color("#7D5B34", 0.85f), 4f, antialiased: true);
        _mapCanvas.DrawLine(valleyPos, ruinsPos, new Color("#496C75", 0.85f), 4f, antialiased: true);

        // Dashed golden Camp Fast-Beacon arc between Haven & Valley
        Vector2 beaconMid = new((havenPos.X + valleyPos.X) * 0.5f, Math.Min(havenPos.Y, valleyPos.Y) - 62f);
        _mapCanvas.DrawDashedLine(havenPos, beaconMid, new Color("#D9822B", 0.85f), 2.5f, 8f);
        _mapCanvas.DrawDashedLine(beaconMid, valleyPos, new Color("#D9822B", 0.85f), 2.5f, 8f);

        Font font = ThemeDB.FallbackFont;
        _mapCanvas.DrawString(font, new Vector2(beaconMid.X - 54f, beaconMid.Y - 6f), "Camp Fast-Beacon", HorizontalAlignment.Left, -1, 12, new Color("#8C4B12"));
        _mapCanvas.DrawString(font, new Vector2(18f, 28f), "SUNSPIRE REACH — VAELORA", HorizontalAlignment.Left, -1, 16, new Color("#4F3A1E"));

        // Compass Rose (bottom-left)
        Vector2 compass = new(56f, size.Y - 56f);
        _mapCanvas.DrawArc(compass, 24f, 0f, Mathf.Tau, 24, new Color("#7C6234", 0.8f), 2f);
        _mapCanvas.DrawLine(compass + new Vector2(0, -28), compass + new Vector2(0, 28), new Color("#5E4826"), 2f);
        _mapCanvas.DrawLine(compass + new Vector2(-24, 0), compass + new Vector2(24, 0), new Color("#5E4826"), 2f);
        _mapCanvas.DrawString(font, compass + new Vector2(-5f, -31f), "N", HorizontalAlignment.Left, -1, 13, new Color("#4F3A1E"));

        // Draw Zone Node Pins + Pulsing Player Beacon
        string activeZone = GameSession.Instance?.State?.ActiveZoneId ?? MicroContinentEngine.ValleyZoneId;
        float pulse = (float)(1.0 + 0.22 * Math.Sin(_pulseTime * 4.5));

        foreach ((string zoneId, Vector2 norm, string tag, Color accent) in MapPins)
        {
            Vector2 pos = new(size.X * norm.X, size.Y * norm.Y);
            bool isHere = string.Equals(activeZone, zoneId, StringComparison.Ordinal);
            bool isSelected = string.Equals(_selectedZoneId, zoneId, StringComparison.Ordinal);

            if (isHere)
            {
                _mapCanvas.DrawArc(pos, 22f * pulse, 0f, Mathf.Tau, 28, UiThemeFactory.DraconicAzure, 3f);
            }

            if (isSelected)
            {
                _mapCanvas.DrawArc(pos, 17f, 0f, Mathf.Tau, 24, UiThemeFactory.AntiqueGoldBright, 3f);
            }

            _mapCanvas.DrawCircle(pos, 12f, new Color("#1A1612"));
            _mapCanvas.DrawCircle(pos, 9f, accent);
            _mapCanvas.DrawCircle(pos, 3.5f, UiThemeFactory.ParchmentLight);
            _mapCanvas.DrawString(font, pos + new Vector2(-62f, -20f), tag, HorizontalAlignment.Left, -1, 11, new Color("#3A2B18"));
        }
    }
}
