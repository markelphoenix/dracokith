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
/// and <c>zone_ancient_ruins</c> with progressive zone unlocks, bouncing BoF-style <c>!</c> story pins,
/// Fast-Travel gating, and an in-world Adventure Chronicle.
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

    // Right: In-World Adventure Chronicle (Story Progress & Recruited Party)
    private PanelContainer _chronicleObjectiveCard = null!;
    private Label _chronicleObjectiveTitle = null!;
    private Label _chronicleObjectiveBody = null!;
    private Label _chronicleRosterTitle = null!;
    private HBoxContainer _chronicleRosterRow = null!;
    private ProgressBar _overallProgressBar = null!;
    private Label _overallProgressLabel = null!;
    private VBoxContainer _chronicleList = null!;
    private Button _endingSummaryButton = null!;

    public string? ActiveStoryPinZoneId { get; private set; }

    public bool CanFastTravelToSelectedZone => _fastTravelButton is not null && !_fastTravelButton.Disabled;

    public bool IsZonePinUnlocked(string zoneId) =>
        TryGetSession(out GameSession session) && session.IsZoneAccessible(zoneId);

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
            "Explore Sunspire Reach, follow ! story markers, and track your Adventure Chronicle.",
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
                Name = $"WorldMapPin_{zoneId}",
                Text = zoneId,
                CustomMinimumSize = new Vector2(180, 48)
            };
            pinBtn.FocusEntered += () =>
            {
                _selectedZoneId = capturedZone;
                RefreshSelectedZoneDetail();
            };
            pinBtn.Pressed += () =>
            {
                if (!TryGetSession(out GameSession session))
                {
                    return;
                }

                bool isHere = string.Equals(session.State.ActiveZoneId, capturedZone, StringComparison.Ordinal);
                bool unlocked = StoryProgressionEngine.IsZoneAccessible(session.State, session.Db, capturedZone);
                bool canTravel = unlocked && (isHere || session.State.Progression.HasFeature(CanonicalFeatureFlags.FastTravel));

                if (!canTravel)
                {
                    if (string.Equals(_selectedZoneId, capturedZone, StringComparison.Ordinal))
                    {
                        PlayCancel();
                        session.ShowToast(unlocked
                            ? "Fast-Travel unlocks once the western road to Hearthward Haven opens."
                            : GetZoneLockHint(capturedZone));
                    }
                    else
                    {
                        PlayMove();
                        _selectedZoneId = capturedZone;
                        RefreshSelectedZoneDetail();
                    }

                    return;
                }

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
            Name = "BtnWorldMapFastTravel",
            Text = "Fast-Travel Now",
            CustomMinimumSize = new Vector2(186, 44),
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        _fastTravelButton.Pressed += () => PerformFastTravel(_selectedZoneId);
        detailRow.AddChild(_fastTravelButton);

        // Right: In-World Adventure Chronicle (Story Progress & Recruited Party)
        PanelContainer rightCard = CreateStyledCard(UiThemeFactory.AntiqueGold, UiThemeFactory.SlateDark, padH: 12, padV: 10);
        rightCard.Name = "AdventureChroniclePanel";
        rightCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rightCard.SizeFlagsStretchRatio = 0.38f;
        rightCard.SizeFlagsVertical = SizeFlags.ExpandFill;
        split.AddChild(rightCard);

        var rightVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        rightVBox.AddThemeConstantOverride("separation", 6);
        rightCard.AddChild(rightVBox);

        rightVBox.AddChild(CreateSectionTitle("Adventure Chronicle", UiThemeFactory.AntiqueGoldBright, 16));
        rightVBox.AddChild(CreateBodyLabel("Story Progress & Recruited Party", UiThemeFactory.TextMuted, 11));

        // Compact Current Objective Card
        _chronicleObjectiveCard = CreateStyledCard(UiThemeFactory.DraconicAzure, UiThemeFactory.SlateVoid, padH: 8, padV: 6, borderWidth: 1);
        _chronicleObjectiveCard.Name = "ChronicleObjectiveCard";
        _chronicleObjectiveCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rightVBox.AddChild(_chronicleObjectiveCard);

        var objVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        objVBox.AddThemeConstantOverride("separation", 2);
        _chronicleObjectiveCard.AddChild(objVBox);

        _chronicleObjectiveTitle = CreateBodyLabel("! Current Objective", UiThemeFactory.AntiqueGoldBright, 12);
        objVBox.AddChild(_chronicleObjectiveTitle);
        _chronicleObjectiveBody = CreateBodyLabel(string.Empty, UiThemeFactory.ParchmentLight, 11);
        objVBox.AddChild(_chronicleObjectiveBody);

        // Compact Recruited Party Roster Strip
        var rosterCard = CreateStyledCard(UiThemeFactory.AntiqueGoldMuted, UiThemeFactory.SlateVoid, padH: 8, padV: 5, borderWidth: 1);
        rosterCard.Name = "ChronicleRosterStrip";
        rosterCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rightVBox.AddChild(rosterCard);

        var rosterVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rosterVBox.AddThemeConstantOverride("separation", 4);
        rosterCard.AddChild(rosterVBox);

        _chronicleRosterTitle = CreateBodyLabel("Companions: 1/6", UiThemeFactory.ParchmentWarm, 12);
        rosterVBox.AddChild(_chronicleRosterTitle);

        _chronicleRosterRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _chronicleRosterRow.AddThemeConstantOverride("separation", 6);
        rosterVBox.AddChild(_chronicleRosterRow);

        _overallProgressLabel = CreateBodyLabel("Story Progress: 0/6 Chapters", UiThemeFactory.DraconicAzure, 12);
        rightVBox.AddChild(_overallProgressLabel);
        _overallProgressBar = CreateColoredBar(0, 6, UiThemeFactory.DraconicAzure, 12);
        rightVBox.AddChild(_overallProgressBar);

        var checkScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightVBox.AddChild(checkScroll);

        _chronicleList = new VBoxContainer
        {
            Name = "AdventureChronicleList",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _chronicleList.AddThemeConstantOverride("separation", 5);
        checkScroll.AddChild(_chronicleList);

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

        StoryObjectiveSummary? obj = StoryProgressionEngine.GetCurrentObjective(state, db);
        ActiveStoryPinZoneId = obj is not null && !obj.IsCampaignArcComplete ? obj.TargetZoneId : null;

        int unlockedZonesCount = db.Zones.Keys.Count(z => StoryProgressionEngine.IsZoneAccessible(state, db, z));
        bool fastTravelUnlocked = state.Progression.HasFeature(CanonicalFeatureFlags.FastTravel);

        string currentZoneName = db.Zones.TryGetValue(state.ActiveZoneId, out ZoneDefinition? cur)
            ? cur.Name
            : state.ActiveZoneId;
        _statusLabel.Text = $"Current Location: {currentZoneName}  |  Open Regions: {unlockedZonesCount}/{db.Zones.Count}";
        _subtitleLabel.Text = fastTravelUnlocked
            ? "Select any unlocked zone pin (click twice or click Fast-Travel) to warp across Sunspire Reach."
            : "Follow the golden ! pin for your next Story Beat. Fast-Travel unlocks when Hearthward Haven opens.";

        foreach ((string zoneId, _, _, _) in MapPins)
        {
            if (_pinButtons.TryGetValue(zoneId, out Button? btn) && db.Zones.TryGetValue(zoneId, out ZoneDefinition? z))
            {
                bool unlocked = StoryProgressionEngine.IsZoneAccessible(state, db, zoneId);
                bool isHere = string.Equals(state.ActiveZoneId, zoneId, StringComparison.Ordinal);
                bool visited = state.WorldSlice.VisitedZoneIds.Contains(zoneId);
                bool hasStoryPin = unlocked && string.Equals(ActiveStoryPinZoneId, zoneId, StringComparison.Ordinal);

                if (!unlocked)
                {
                    btn.Text = $"🔒 {z.Name}\n[Locked]";
                }
                else if (hasStoryPin)
                {
                    btn.Text = $"{(isHere ? "★ " : string.Empty)}! {z.Name}\n{(isHere ? "(STORY HERE)" : "[Story Pin !]")}";
                }
                else if (isHere)
                {
                    btn.Text = $"★ {z.Name}\n(YOU ARE HERE)";
                }
                else if (!fastTravelUnlocked)
                {
                    btn.Text = $"{z.Name}\n[Walk From Valley]";
                }
                else
                {
                    btn.Text = visited ? $"{z.Name}\n[Visited]" : $"{z.Name}\n[Travel]";
                }
            }
        }

        PositionPinButtons();
        RefreshSelectedZoneDetail();
        RefreshAdventureChronicle(session, obj);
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

        bool unlocked = StoryProgressionEngine.IsZoneAccessible(state, db, zone.Id);
        bool fastTravel = state.Progression.HasFeature(CanonicalFeatureFlags.FastTravel);
        bool isHere = string.Equals(state.ActiveZoneId, zone.Id, StringComparison.Ordinal);
        StoryObjectiveSummary? obj = StoryProgressionEngine.GetCurrentObjective(state, db);

        _selectedZoneTitle.Text = !unlocked
            ? $"🔒 {zone.Name} (Region Locked)"
            : $"{zone.Name} (Visual Register {zone.VisualRegister}){(isHere ? " — Current Zone" : string.Empty)}";

        if (!unlocked)
        {
            _selectedZoneDesc.Text = GetZoneLockHint(zone.Id);
            _fastTravelButton.Disabled = true;
            _fastTravelButton.Text = "🔒 Region Locked";
        }
        else if (isHere)
        {
            string storyPinLine = string.Equals(ActiveStoryPinZoneId, zone.Id, StringComparison.Ordinal) && obj is not null
                ? $"\n! Next Story Beat: {obj.Title} — {obj.ObjectiveText}"
                : string.Empty;
            _selectedZoneDesc.Text = $"{zone.Description}{storyPinLine}";
            _fastTravelButton.Disabled = false;
            _fastTravelButton.Text = $"Warp to {zone.Name} Start";
        }
        else if (!fastTravel)
        {
            _selectedZoneDesc.Text =
                $"{zone.Description}\nTravel on foot from Alderbrook Vale until Hearthward Haven's Fast-Travel beacon opens.";
            _fastTravelButton.Disabled = true;
            _fastTravelButton.Text = "Fast-Travel Locked";
        }
        else
        {
            string storyPinLine = string.Equals(ActiveStoryPinZoneId, zone.Id, StringComparison.Ordinal) && obj is not null
                ? $"\n! Next Story Beat: {obj.Title} — {obj.ObjectiveText}"
                : string.Empty;
            _selectedZoneDesc.Text = $"{zone.Description}{storyPinLine}";
            _fastTravelButton.Disabled = false;
            _fastTravelButton.Text = $"Fast-Travel -> {zone.Name}";
        }
    }

    private void RefreshAdventureChronicle(GameSession session, StoryObjectiveSummary? obj)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;
        bool isSandbox = state.Progression.StartMode == GameStartMode.VerticalSliceSandbox;

        // Current Objective Card
        if (obj is not null)
        {
            _chronicleObjectiveTitle.Text = obj.IsCampaignArcComplete
                ? $"★ Stage {obj.CurrentStageIndex}/5 — {obj.Title}"
                : $"! Stage {obj.CurrentStageIndex}/5 — {obj.Title}";
            _chronicleObjectiveBody.Text = obj.ObjectiveText;
        }
        else
        {
            _chronicleObjectiveTitle.Text = "★ Sunspire Reach";
            _chronicleObjectiveBody.Text = "Explore Sunspire Reach with your companions.";
        }

        // Recruited Party Roster Strip
        _chronicleRosterTitle.Text = $"Companions: {state.Party.Heroes.Count}/{db.Heroes.Count}";
        ClearChildren(_chronicleRosterRow);
        List<HeroDefinition> orderedHeroes = db.Heroes.Values
            .OrderBy(h => h.StartingSlot)
            .ThenBy(h => h.Id, StringComparer.Ordinal)
            .ToList();
        for (int i = 0; i < orderedHeroes.Count; i++)
        {
            HeroDefinition hDef = orderedHeroes[i];
            if (state.Party.HasHero(hDef.Id))
            {
                TextureRect portrait = CreatePortraitRect(hDef.Id, db, 34, "neutral");
                portrait.TooltipText = hDef.Name;
                _chronicleRosterRow.AddChild(portrait);
            }
            else
            {
                PanelContainer unknown = CreateStyledCard(UiThemeFactory.SlateHover, UiThemeFactory.SlateDark, padH: 4, padV: 4, borderWidth: 1);
                unknown.CustomMinimumSize = new Vector2(34, 34);
                var qLbl = CreateBodyLabel("?", UiThemeFactory.TextDisabled, 14);
                qLbl.HorizontalAlignment = HorizontalAlignment.Center;
                qLbl.VerticalAlignment = VerticalAlignment.Center;
                unknown.AddChild(qLbl);
                _chronicleRosterRow.AddChild(unknown);
            }
        }

        // Story Chapter Progress Bar & List
        int totalBeats = Math.Max(1, db.OrderedStoryBeats.Count);
        int completedBeats = isSandbox ? totalBeats : state.Progression.CompletedStoryBeatIds.Count;
        _overallProgressBar.MaxValue = totalBeats;
        _overallProgressBar.Value = Math.Min(completedBeats, totalBeats);
        _overallProgressLabel.Text = isSandbox
            ? $"Full-Roster Sandbox • All {state.Party.Heroes.Count} Heroes & {db.Zones.Count} Zones Open"
            : $"Story Progress: {completedBeats}/{totalBeats} Chapters • Party {state.Party.Heroes.Count}/{db.Heroes.Count}";

        ClearChildren(_chronicleList);
        for (int i = 0; i < db.OrderedStoryBeats.Count; i++)
        {
            StoryBeatDefinition beat = db.OrderedStoryBeats[i];
            bool done = isSandbox || state.Progression.IsBeatCompleted(beat.Id);
            bool isNext = !isSandbox && !done && string.Equals(beat.Id, obj?.NextBeatId, StringComparison.Ordinal);

            Color border = done
                ? UiThemeFactory.HpGreen
                : (isNext ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.SlateHover);
            PanelContainer rowCard = CreateStyledCard(border, UiThemeFactory.SlateVoid, padH: 8, padV: 5, borderWidth: 1);
            rowCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var v = new VBoxContainer();
            v.AddThemeConstantOverride("separation", 1);
            rowCard.AddChild(v);

            if (done)
            {
                string recruitSummary = !string.IsNullOrWhiteSpace(beat.RecruitHeroId) &&
                                        db.Heroes.TryGetValue(beat.RecruitHeroId, out HeroDefinition? hDef)
                    ? $"Recruited {hDef.Name}"
                    : "Journey Begun";
                string detail = !string.IsNullOrWhiteSpace(beat.MechanicSpotlightTitle)
                    ? $"{recruitSummary} • {beat.MechanicSpotlightTitle}"
                    : recruitSummary;
                v.AddChild(CreateBodyLabel($"✓ Stage {beat.StageIndex}: {beat.Title}", UiThemeFactory.HpGreen, 12));
                v.AddChild(CreateBodyLabel(detail, UiThemeFactory.ParchmentWarm, 11));
            }
            else if (isNext)
            {
                string targetZoneName = db.Zones.TryGetValue(beat.ZoneId, out ZoneDefinition? tz) ? tz.Name : beat.ZoneId;
                v.AddChild(CreateBodyLabel($"! Stage {beat.StageIndex}: {beat.Title}", UiThemeFactory.AntiqueGoldBright, 12));
                v.AddChild(CreateBodyLabel($"{targetZoneName} — {obj?.ObjectiveText}", UiThemeFactory.ParchmentLight, 11));
            }
            else
            {
                v.AddChild(CreateBodyLabel($"○ Chapter {beat.StageIndex + 1} — Undiscovered", UiThemeFactory.TextDisabled, 12));
                v.AddChild(CreateBodyLabel("Continue traveling across Alderbrook Vale to uncover this chapter.", UiThemeFactory.TextDisabled, 10));
            }

            _chronicleList.AddChild(rowCard);
        }

        bool showEndingBtn = isSandbox ||
                             state.WorldSlice.MoralChoicesByNode.Count > 0 ||
                             StoryProgressionEngine.IsZoneAccessible(state, db, MicroContinentEngine.RuinsZoneId);
        _endingSummaryButton.Visible = showEndingBtn;
        if (showEndingBtn)
        {
            bool moralDone = state.WorldSlice.MoralChoicesByNode.ContainsKey("choice_reliquary_seal");
            EndingSummary ending = session.EvaluateEndingSummary();
            _endingSummaryButton.Text = moralDone
                ? $"View Ending Chronicle ({ending.PrimaryEndingTitle})"
                : "Preview Ending Chronicle & NG+";
        }
    }

    private void PerformFastTravel(string zoneId)
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        bool isHere = string.Equals(session.State.ActiveZoneId, zoneId, StringComparison.Ordinal);
        if (!StoryProgressionEngine.IsZoneAccessible(session.State, session.Db, zoneId))
        {
            PlayCancel();
            session.ShowToast(GetZoneLockHint(zoneId));
            return;
        }

        if (!isHere && !session.State.Progression.HasFeature(CanonicalFeatureFlags.FastTravel))
        {
            PlayCancel();
            session.ShowToast("Fast-Travel unlocks once the western road to Hearthward Haven opens.");
            return;
        }

        PlayConfirm();
        CloseOverlay();
        session.TravelToZone(zoneId, viaFastTravelMap: true, spawnPoint: "fast_travel");
    }

    private static string GetZoneLockHint(string zoneId) => zoneId switch
    {
        MicroContinentEngine.HavenZoneId =>
            "🔒 Locked — Clear the frontier road west of Alderbrook Vale as your journey unfolds to reach Hearthward Haven and awaken Fast-Travel.",
        MicroContinentEngine.RuinsZoneId =>
            "🔒 Locked — Follow the eastern trail to the Whispering Waterfall Pool once your company is whole to unseal the Sunken Reliquary of Veyl.",
        _ => "🔒 Locked — Continue your journey across Alderbrook Vale to open this region."
    };

    private void OnDrawRegionalMap()
    {
        Vector2 size = _mapCanvas.Size;
        if (size.X <= 10f || size.Y <= 10f)
        {
            return;
        }

        GameSession? session = GameSession.Instance;
        bool hasSession = session is { IsInitialized: true };
        bool havenOpen = !hasSession || session!.IsZoneAccessible(MicroContinentEngine.HavenZoneId);
        bool ruinsOpen = !hasSession || session!.IsZoneAccessible(MicroContinentEngine.RuinsZoneId);
        bool fastTravelOpen = !hasSession || session!.HasFeature(CanonicalFeatureFlags.FastTravel);

        // Warm Yoshikawa watercolor parchment base
        _mapCanvas.DrawRect(new Rect2(0, 0, size.X, size.Y), UiThemeFactory.ParchmentLight);
        _mapCanvas.DrawRect(new Rect2(6, 6, size.X - 12, size.Y - 12), UiThemeFactory.ParchmentWarm, filled: false, width: 2.5f);

        // Stylized terrain biomes
        Vector2 havenPos = new(size.X * MapPins[0].NormPos.X, size.Y * MapPins[0].NormPos.Y);
        Vector2 valleyPos = new(size.X * MapPins[1].NormPos.X, size.Y * MapPins[1].NormPos.Y);
        Vector2 ruinsPos = new(size.X * MapPins[2].NormPos.X, size.Y * MapPins[2].NormPos.Y);

        _mapCanvas.DrawCircle(havenPos, 74f, havenOpen ? new Color("#D8B884", 0.36f) : new Color("#8A8E96", 0.22f));
        _mapCanvas.DrawCircle(valleyPos, 92f, new Color("#88BA78", 0.32f));
        _mapCanvas.DrawCircle(ruinsPos, 78f, ruinsOpen ? new Color("#65A3B0", 0.34f) : new Color("#8A8E96", 0.22f));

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
        if (havenOpen)
        {
            _mapCanvas.DrawLine(havenPos, valleyPos, new Color("#7D5B34", 0.85f), 4f, antialiased: true);
        }
        else
        {
            _mapCanvas.DrawDashedLine(havenPos, valleyPos, new Color("#6F747D", 0.60f), 3f, 8f);
        }

        if (ruinsOpen)
        {
            _mapCanvas.DrawLine(valleyPos, ruinsPos, new Color("#496C75", 0.85f), 4f, antialiased: true);
        }
        else
        {
            _mapCanvas.DrawDashedLine(valleyPos, ruinsPos, new Color("#6F747D", 0.60f), 3f, 8f);
        }

        Font font = ThemeDB.FallbackFont;

        // Dashed golden Camp Fast-Beacon arc between Haven & Valley (only when Haven & Fast-Travel are unlocked)
        if (havenOpen && fastTravelOpen)
        {
            Vector2 beaconMid = new((havenPos.X + valleyPos.X) * 0.5f, Math.Min(havenPos.Y, valleyPos.Y) - 62f);
            _mapCanvas.DrawDashedLine(havenPos, beaconMid, new Color("#D9822B", 0.85f), 2.5f, 8f);
            _mapCanvas.DrawDashedLine(beaconMid, valleyPos, new Color("#D9822B", 0.85f), 2.5f, 8f);
            _mapCanvas.DrawString(font, new Vector2(beaconMid.X - 54f, beaconMid.Y - 6f), "Camp Fast-Beacon", HorizontalAlignment.Left, -1, 12, new Color("#8C4B12"));
        }

        _mapCanvas.DrawString(font, new Vector2(18f, 28f), "SUNSPIRE REACH — VAELORA", HorizontalAlignment.Left, -1, 16, new Color("#4F3A1E"));

        // Compass Rose (bottom-left)
        Vector2 compass = new(56f, size.Y - 56f);
        _mapCanvas.DrawArc(compass, 24f, 0f, Mathf.Tau, 24, new Color("#7C6234", 0.8f), 2f);
        _mapCanvas.DrawLine(compass + new Vector2(0, -28), compass + new Vector2(0, 28), new Color("#5E4826"), 2f);
        _mapCanvas.DrawLine(compass + new Vector2(-24, 0), compass + new Vector2(24, 0), new Color("#5E4826"), 2f);
        _mapCanvas.DrawString(font, compass + new Vector2(-5f, -31f), "N", HorizontalAlignment.Left, -1, 13, new Color("#4F3A1E"));

        // Draw Zone Node Pins + Pulsing Player Beacon + BoF-Style Bouncing ! Story Pin
        string activeZone = session?.State?.ActiveZoneId ?? MicroContinentEngine.ValleyZoneId;
        float pulse = (float)(1.0 + 0.22 * Math.Sin(_pulseTime * 4.5));

        foreach ((string zoneId, Vector2 norm, string tag, Color accent) in MapPins)
        {
            Vector2 pos = new(size.X * norm.X, size.Y * norm.Y);
            bool unlocked = !hasSession || session!.IsZoneAccessible(zoneId);
            bool isHere = string.Equals(activeZone, zoneId, StringComparison.Ordinal);
            bool isSelected = string.Equals(_selectedZoneId, zoneId, StringComparison.Ordinal);
            bool hasStoryPin = unlocked && string.Equals(ActiveStoryPinZoneId, zoneId, StringComparison.Ordinal);

            if (isHere)
            {
                _mapCanvas.DrawArc(pos, 22f * pulse, 0f, Mathf.Tau, 28, UiThemeFactory.DraconicAzure, 3f);
            }

            if (isSelected)
            {
                _mapCanvas.DrawArc(pos, 17f, 0f, Mathf.Tau, 24, UiThemeFactory.AntiqueGoldBright, 3f);
            }

            Color nodeFill = unlocked ? accent : new Color("#59606B");
            _mapCanvas.DrawCircle(pos, 12f, new Color("#1A1612"));
            _mapCanvas.DrawCircle(pos, 9f, nodeFill);
            _mapCanvas.DrawCircle(pos, 3.5f, unlocked ? UiThemeFactory.ParchmentLight : new Color("#9BA2AD"));
            _mapCanvas.DrawString(
                font,
                pos + new Vector2(-62f, -20f),
                unlocked ? tag : "🔒 LOCKED",
                HorizontalAlignment.Left,
                -1,
                11,
                unlocked ? new Color("#3A2B18") : new Color("#59606B"));

            if (hasStoryPin)
            {
                float bounce = (float)Math.Abs(Math.Sin(_pulseTime * 5.0)) * 7f;
                Vector2 exPos = pos + new Vector2(0f, -38f - bounce);
                _mapCanvas.DrawArc(exPos, 16f * (0.92f + (0.08f * pulse)), 0f, Mathf.Tau, 24, UiThemeFactory.AntiqueGoldBright, 2.5f);
                _mapCanvas.DrawCircle(exPos, 13f, new Color("#1B140A"));
                _mapCanvas.DrawCircle(exPos, 11f, UiThemeFactory.AntiqueGoldBright);
                _mapCanvas.DrawString(font, exPos + new Vector2(-3.5f, 5.5f), "!", HorizontalAlignment.Left, -1, 16, UiThemeFactory.InkDark);
                _mapCanvas.DrawString(font, exPos + new Vector2(-30f, -18f), "NEXT BEAT", HorizontalAlignment.Left, -1, 10, new Color("#7A4908"));
            }
        }
    }
}
