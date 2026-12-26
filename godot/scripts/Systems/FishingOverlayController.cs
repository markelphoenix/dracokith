using Dracokith.App;
using Dracokith.Core.Data;
using Dracokith.Core.MetaLoops;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Godot;

namespace Dracokith.Systems;

/// <summary>
/// Interactive 100 BPM Rhythm-Tactile Fishing &amp; Kipp's Amphibious Barter / 6-Box Stamp Card overlay
/// (<c>overlayId = "fishing"</c> and <c>"barter"</c>).
/// </summary>
public partial class FishingOverlayController : OverlayBase
{
    public override string OverlayId => "fishing";

    private Label _subtitleLabel = null!;
    private Label _statusLabel = null!;
    private Button _closeButton = null!;
    private TabContainer _tabs = null!;

    // Tab 0: Fishing Hole UI
    private HBoxContainer _rodButtonsBox = null!;
    private HBoxContainer _lureButtonsBox = null!;
    private HBoxContainer _stratumButtonsBox = null!;
    private Control _tankCanvas = null!;
    private Label _phaseBannerLabel = null!;
    private Label _techLabel = null!;
    private ProgressBar _techBar = null!;
    private Label _tensionLabel = null!;
    private ProgressBar _tensionBar = null!;
    private Label _oddsLabel = null!;
    private Button _primaryActionButton = null!;
    private Button _hookBiteButton = null!;
    private Button _cancelCastButton = null!;
    private HBoxContainer _speciesLogRow = null!;

    // Tab 1: Kipp's Barter & Stamp Card UI
    private Label _barterPointsLabel = null!;
    private Label _secretStockLabel = null!;
    private HBoxContainer _stampBoxesRow = null!;
    private HBoxContainer _stampMilestonesRow = null!;
    private VBoxContainer _fishTradeList = null!;
    private VBoxContainer _barterOffersList = null!;

    // Active fishing simulation state
    private FishingSession? _activeSession;
    private bool _reelButtonHeld;
    private double _animTime;
    private string _lastFeedbackText = "Select Rod, Lure & Depth Stratum, then Cast Line to start the 100 BPM rhythm!";
    private Color _lastFeedbackColor = UiThemeFactory.ParchmentLight;
    private double _feedbackFlashTimer;
    private double _lastTwitchDeltaMs;
    private bool _lastTwitchOnBeat;

    public override void _Process(double delta)
    {
        if (!Visible || !IsOverlayOpen)
        {
            return;
        }

        if (GetTree()?.CurrentScene is MainController { DebugOverlay.IsOpen: true })
        {
            _reelButtonHeld = false;
            return;
        }

        _animTime += delta;
        if (_feedbackFlashTimer > 0.0)
        {
            _feedbackFlashTimer = Math.Max(0.0, _feedbackFlashTimer - delta);
        }

        if (_tabs.CurrentTab == 0)
        {
            if (_activeSession is not null && _activeSession.Phase == FishingSessionPhase.Hooked && TryGetSession(out GameSession session))
            {
                bool reeling = _reelButtonHeld ||
                               Input.IsActionPressed(GameSession.InputActions.Interact) ||
                               Input.IsActionPressed(GameSession.InputActions.FieldAction);

                FishingReelStepResult step = FishingEngine.ReelStep(_activeSession, reeling, delta);
                UpdateLiveFishingReadout(session);

                if (step.IsCaught && !_activeSession.CatchRecorded)
                {
                    ProceduralAudioEngine.Instance?.StopFishingBeat();
                    ProceduralAudioEngine.Instance?.PlayVictoryFanfare();
                    FishingCatchResult catchResult = null!;
                    RunWithoutAutoRefresh(() => catchResult = session.CompleteFishingCatch(_activeSession));
                    _reelButtonHeld = false;

                    string newTag = catchResult.IsNewSpecies ? " [NEW SPECIES!]" : string.Empty;
                    string stampTag = catchResult.StampsAdded > 0 ? $" +{catchResult.StampsAdded} Stamp ({catchResult.CurrentStampBoxes}/6)!" : string.Empty;
                    string featTag = catchResult.UnlockedMentorFeats.Count > 0 ? " ★ Osric Angler Feat Unlocked!" : string.Empty;
                    SetFeedback(
                        $"CAUGHT {catchResult.FishName}!{newTag}{stampTag}{featTag}",
                        UiThemeFactory.HpGreen);
                    session.ShowToast($"Caught {catchResult.FishName}!{newTag}{stampTag}{featTag}");
                    RefreshContent();
                }
                else if (step.IsLineBroken)
                {
                    ProceduralAudioEngine.Instance?.StopFishingBeat();
                    PlayCancel();
                    _reelButtonHeld = false;
                    SetFeedback(
                        "LINE SNAPPED! Ease off the reel during red THRASH surges to let tension bleed.",
                        UiThemeFactory.StrainFeral);
                    RefreshContent();
                }
            }

            if (_tankCanvas is not null && GodotObject.IsInstanceValid(_tankCanvas))
            {
                _tankCanvas.QueueRedraw();
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || !IsOverlayOpen)
        {
            return;
        }

        if (_tabs.CurrentTab == 0 && _activeSession is { Phase: FishingSessionPhase.Luring })
        {
            if (@event.IsActionPressed(GameSession.InputActions.Interact))
            {
                GetViewport()?.SetInputAsHandled();
                PerformBeatTwitch();
                return;
            }

            if (@event is not InputEventMouseButton && @event.IsActionPressed(GameSession.InputActions.FieldAction))
            {
                GetViewport()?.SetInputAsHandled();
                PerformRollBite();
                return;
            }
        }

        base._UnhandledInput(@event);
    }

    private void OnTankCanvasGuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton mb)
        {
            return;
        }

        if (mb.ButtonIndex == MouseButton.Left)
        {
            if (mb.Pressed)
            {
                if (_activeSession is null ||
                    _activeSession.Phase is FishingSessionPhase.Idle or FishingSessionPhase.Caught or FishingSessionPhase.LineBroken or FishingSessionPhase.Cancelled)
                {
                    StartCast();
                }
                else if (_activeSession.Phase == FishingSessionPhase.Luring)
                {
                    PerformBeatTwitch();
                }
                else if (_activeSession.Phase == FishingSessionPhase.Hooked)
                {
                    _reelButtonHeld = true;
                }
            }
            else
            {
                _reelButtonHeld = false;
            }

            _tankCanvas.AcceptEvent();
        }
        else if (mb.ButtonIndex == MouseButton.Right && mb.Pressed && _activeSession is { Phase: FishingSessionPhase.Luring })
        {
            PerformRollBite();
            _tankCanvas.AcceptEvent();
        }
    }

    protected override void BuildUi()
    {
        BuildStandardShell(
            "Alder Bend Fishing Pier & Kipp's Barter",
            "100 BPM rhythm-tactile angling across 3 river depth strata, 6-box Angler Stamp Card, and Amphibious Barter.",
            out VBoxContainer body,
            out _closeButton,
            out _subtitleLabel,
            out _statusLabel);

        _tabs = new TabContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        body.AddChild(_tabs);

        BuildFishingHoleTab();
        BuildBarterStampTab();

        _tabs.TabChanged += OnTabChanged;
    }

    private void BuildFishingHoleTab()
    {
        var holeRoot = new VBoxContainer
        {
            Name = "Fishing Hole (100 BPM)",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        holeRoot.AddThemeConstantOverride("separation", 6);
        _tabs.AddChild(holeRoot);

        // Gear & Stratum Selector Strip
        PanelContainer gearBar = CreateStyledCard(UiThemeFactory.AntiqueGoldMuted, UiThemeFactory.SlateDark, padH: 10, padV: 6);
        gearBar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        holeRoot.AddChild(gearBar);

        var gearVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        gearVBox.AddThemeConstantOverride("separation", 5);
        gearBar.AddChild(gearVBox);

        var row1 = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row1.AddThemeConstantOverride("separation", 10);
        gearVBox.AddChild(row1);

        row1.AddChild(CreateBodyLabel("Rod:", UiThemeFactory.AntiqueGoldBright, 13));
        _rodButtonsBox = new HBoxContainer();
        _rodButtonsBox.AddThemeConstantOverride("separation", 5);
        row1.AddChild(_rodButtonsBox);

        row1.AddChild(new VSeparator());

        row1.AddChild(CreateBodyLabel("Stratum:", UiThemeFactory.DraconicAzure, 13));
        _stratumButtonsBox = new HBoxContainer();
        _stratumButtonsBox.AddThemeConstantOverride("separation", 5);
        row1.AddChild(_stratumButtonsBox);

        var row2 = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row2.AddThemeConstantOverride("separation", 8);
        gearVBox.AddChild(row2);

        row2.AddChild(CreateBodyLabel("Lure:", UiThemeFactory.AntiqueGoldBright, 13));
        _lureButtonsBox = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _lureButtonsBox.AddThemeConstantOverride("separation", 5);
        row2.AddChild(_lureButtonsBox);

        // Underwater Cross-Section Canvas
        PanelContainer tankFrame = CreateStyledCard(UiThemeFactory.DraconicAzure, UiThemeFactory.SlateVoid, padH: 4, padV: 4);
        tankFrame.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        tankFrame.SizeFlagsVertical = SizeFlags.ExpandFill;
        holeRoot.AddChild(tankFrame);

        _tankCanvas = new Control
        {
            CustomMinimumSize = new Vector2(640, 236),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Stop
        };
        _tankCanvas.Draw += OnDrawTankCanvas;
        _tankCanvas.GuiInput += OnTankCanvasGuiInput;
        tankFrame.AddChild(_tankCanvas);

        // Live Feedback + Meters Row
        _phaseBannerLabel = CreateBodyLabel(_lastFeedbackText, UiThemeFactory.ParchmentLight, 14);
        holeRoot.AddChild(_phaseBannerLabel);

        var metersRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        metersRow.AddThemeConstantOverride("separation", 12);
        holeRoot.AddChild(metersRow);

        var techCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        techCol.AddThemeConstantOverride("separation", 2);
        metersRow.AddChild(techCol);
        _techLabel = CreateBodyLabel("TECH 1 / 4 (1.00x Rare) • Beat Chain: 0 • Window: ±120ms", UiThemeFactory.DraconicAzure, 13);
        techCol.AddChild(_techLabel);
        _techBar = CreateColoredBar(1, 4, UiThemeFactory.DraconicAzure, 14);
        techCol.AddChild(_techBar);

        var tensionCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        tensionCol.AddThemeConstantOverride("separation", 2);
        metersRow.AddChild(tensionCol);
        _tensionLabel = CreateBodyLabel("Line Tension: 0 / 100 (0%)", UiThemeFactory.HpGreen, 13);
        tensionCol.AddChild(_tensionLabel);
        _tensionBar = CreateColoredBar(0, 100, UiThemeFactory.HpGreen, 14);
        tensionCol.AddChild(_tensionBar);

        // Controls & Species Odds Row
        var controlsRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        controlsRow.AddThemeConstantOverride("separation", 8);
        holeRoot.AddChild(controlsRow);

        _primaryActionButton = new Button
        {
            Text = "Cast Line [E / Space]",
            CustomMinimumSize = new Vector2(235, 40)
        };
        _primaryActionButton.ButtonDown += OnPrimaryButtonDown;
        _primaryActionButton.ButtonUp += OnPrimaryButtonUp;
        _primaryActionButton.Pressed += OnPrimaryButtonPressed;
        controlsRow.AddChild(_primaryActionButton);

        _hookBiteButton = new Button
        {
            Text = "Strike / Roll Bite! [F / Right-Click]",
            CustomMinimumSize = new Vector2(236, 40),
            Disabled = true
        };
        _hookBiteButton.Pressed += PerformRollBite;
        controlsRow.AddChild(_hookBiteButton);

        _cancelCastButton = new Button
        {
            Text = "Pull Line",
            CustomMinimumSize = new Vector2(106, 40),
            Disabled = true
        };
        _cancelCastButton.Pressed += CancelActiveCast;
        controlsRow.AddChild(_cancelCastButton);

        _oddsLabel = CreateBodyLabel(string.Empty, UiThemeFactory.TextMuted, 12);
        _oddsLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _oddsLabel.VerticalAlignment = VerticalAlignment.Center;
        controlsRow.AddChild(_oddsLabel);

        // 6-Species Catch Log Strip
        _speciesLogRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _speciesLogRow.AddThemeConstantOverride("separation", 6);
        holeRoot.AddChild(_speciesLogRow);
    }

    private void BuildBarterStampTab()
    {
        var barterRoot = new VBoxContainer
        {
            Name = "Kipp's Amphibious Barter & Stamp Card",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        barterRoot.AddThemeConstantOverride("separation", 8);
        _tabs.AddChild(barterRoot);

        // Top Bar: Kipp Portrait + Barter Balance + 6-Box Visual Stamp Card
        PanelContainer topCard = CreateStyledCard(UiThemeFactory.AntiqueGold, UiThemeFactory.SlateDark, padH: 12, padV: 8);
        topCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        barterRoot.AddChild(topCard);

        var topRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        topRow.AddThemeConstantOverride("separation", 12);
        topCard.AddChild(topRow);

        topRow.AddChild(CreatePortraitRect("npc_kipp_barter", GameSession.Instance?.Db, 72, "happy"));

        var kippInfo = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        kippInfo.AddThemeConstantOverride("separation", 3);
        topRow.AddChild(kippInfo);

        kippInfo.AddChild(CreateSectionTitle("Kipp the Pearl-Gill — Amphibious Barter & 6-Box Stamp Card", UiThemeFactory.AntiqueGoldBright, 16));
        _barterPointsLabel = CreateBodyLabel("Barter Points: 0 pts", UiThemeFactory.DraconicAzure, 14);
        kippInfo.AddChild(_barterPointsLabel);
        _secretStockLabel = CreateBodyLabel(
            "Bring a Gilded Brass Coin lure to unlock Kipp's Secret Barter Stock! Earn +1 Stamp per unique fish species caught or per 100 Barter Points spent.",
            UiThemeFactory.TextMuted,
            12);
        kippInfo.AddChild(_secretStockLabel);

        // Visual 6-Box Stamp Card
        var stampCol = new VBoxContainer { CustomMinimumSize = new Vector2(360, 0) };
        stampCol.AddThemeConstantOverride("separation", 6);
        topRow.AddChild(stampCol);

        _stampBoxesRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _stampBoxesRow.AddThemeConstantOverride("separation", 6);
        stampCol.AddChild(_stampBoxesRow);

        _stampMilestonesRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _stampMilestonesRow.AddThemeConstantOverride("separation", 6);
        stampCol.AddChild(_stampMilestonesRow);

        // Split Body: Left = Trade Caught Fish | Right = Purchase Tactical Stock
        var split = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        split.AddThemeConstantOverride("separation", 12);
        barterRoot.AddChild(split);

        var leftCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.45f,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        leftCol.AddThemeConstantOverride("separation", 6);
        split.AddChild(leftCol);

        leftCol.AddChild(CreateSectionTitle("Trade Caught Fish for Barter Points", UiThemeFactory.ParchmentLight, 15));
        var fishScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        leftCol.AddChild(fishScroll);

        _fishTradeList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _fishTradeList.AddThemeConstantOverride("separation", 6);
        fishScroll.AddChild(_fishTradeList);

        var rightCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.55f,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightCol.AddThemeConstantOverride("separation", 6);
        split.AddChild(rightCol);

        rightCol.AddChild(CreateSectionTitle("Kipp's Barter Stock (Accessories, Lures & Provisions)", UiThemeFactory.ParchmentLight, 15));
        var offersScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightCol.AddChild(offersScroll);

        _barterOffersList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _barterOffersList.AddThemeConstantOverride("separation", 6);
        offersScroll.AddChild(_barterOffersList);
    }

    protected override void OnOverlayOpened(string contextId)
    {
        _activeSession = null;
        _reelButtonHeld = false;
        ProceduralAudioEngine.Instance?.StopFishingBeat();

        bool openBarter = contextId.Contains("barter", StringComparison.OrdinalIgnoreCase) ||
                          contextId.Contains("kipp", StringComparison.OrdinalIgnoreCase);
        _tabs.CurrentTab = openBarter ? 1 : 0;

        SetFeedback(
            "Select Rod, Lure & Depth Stratum, then Cast Line to sync with the 100 BPM rhythm ring!",
            UiThemeFactory.ParchmentLight);
    }

    protected override void OnOverlayClosing()
    {
        _activeSession = null;
        _reelButtonHeld = false;
        ProceduralAudioEngine.Instance?.StopFishingBeat();
    }

    protected override Control? GetInitialFocusControl() =>
        _tabs.CurrentTab == 0 ? _primaryActionButton : _closeButton;

    private void OnTabChanged(long tabIndex)
    {
        if (!IsOverlayOpen)
        {
            return;
        }

        PlayMove();
        if (tabIndex != 0)
        {
            _activeSession = null;
            _reelButtonHeld = false;
            ProceduralAudioEngine.Instance?.StopFishingBeat();
        }

        RefreshContent();
    }

    protected override void RefreshContent()
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        BalanceDatabase db = session.Db;
        GameState state = session.State;

        _statusLabel.Text =
            $"Species: {state.Fishing.CaughtSpeciesIds.Count}/{db.FishSpecies.Count}  |  Stamps: {state.Fishing.StampCardBoxes}/6  |  Barter: {state.Fishing.BarterPointsBalance} pts";
        _subtitleLabel.Text =
            $"Alder Bend Fishing Pier • Beat Window: ±{(int)Math.Round(FishingEngine.GetEffectiveBeatWindowSeconds(state, db) * 1000)}ms" +
            (MentorEngine.PartyHasCreed(state, db, CanonicalCreedIds.FieldScholar) ? " • ★ Osric Field Scholar (+15% Rare)" : string.Empty);

        RefreshFishingGearSelectors(session);
        UpdateLiveFishingReadout(session);
        RefreshSpeciesLog(session);
        RefreshBarterAndStampTab(session);
        _tankCanvas.QueueRedraw();
    }

    private void RefreshFishingGearSelectors(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;
        bool busy = _activeSession is { Phase: FishingSessionPhase.Luring or FishingSessionPhase.Hooked };

        // 2 Rods
        ClearChildren(_rodButtonsBox);
        foreach (FishingRodDefinition rod in db.FishingRods.Values.OrderBy(r => r.MaxTension))
        {
            bool unlocked = rod.UnlockedByDefault ||
                            state.Fishing.UnlockedRodIds.Contains(rod.Id) ||
                            state.Party.GetItemCount(rod.Id) > 0;
            bool equipped = string.Equals(state.Fishing.EquippedRodId, rod.Id, StringComparison.Ordinal);
            string capturedId = rod.Id;
            var btn = new Button
            {
                Text = equipped
                    ? $"[●] {rod.Name} (MaxT {(int)rod.MaxTension})"
                    : (unlocked ? $"{rod.Name} (MaxT {(int)rod.MaxTension})" : $"🔒 {rod.Name}"),
                Disabled = busy || !unlocked
            };
            btn.Pressed += () =>
            {
                PlayMove();
                if (FishingEngine.SelectRod(state, db, capturedId))
                {
                    session.NotifyStateChanged();
                }
            };
            _rodButtonsBox.AddChild(btn);
        }

        // 3 Strata
        FishingStratum activeStratum = db.FishingLures.TryGetValue(state.Fishing.EquippedLureId, out FishingLureDefinition? curLure)
            ? curLure.Stratum
            : FishingStratum.Shallow;

        ClearChildren(_stratumButtonsBox);
        (FishingStratum Stratum, string Label)[] strata =
        [
            (FishingStratum.Shallow, "Topwater (0-2.5m)"),
            (FishingStratum.Mid, "Mid (2.5-6m)"),
            (FishingStratum.Deep, "Deep (6-10m)")
        ];
        foreach ((FishingStratum stratum, string label) in strata)
        {
            FishingLureDefinition? matchingOwnedLure = db.FishingLures.Values
                .Where(l => l.Stratum == stratum && IsLureOwned(state, l))
                .OrderByDescending(l => l.BonusWeightMult)
                .ThenBy(l => l.Id, StringComparer.Ordinal)
                .FirstOrDefault();

            bool isSelected = activeStratum == stratum;
            var btn = new Button
            {
                Text = isSelected ? $"[●] {label}" : (matchingOwnedLure is not null ? label : $"🔒 {label}"),
                Disabled = busy || matchingOwnedLure is null
            };
            if (matchingOwnedLure is not null)
            {
                string targetLureId = matchingOwnedLure.Id;
                btn.Pressed += () =>
                {
                    PlayMove();
                    if (FishingEngine.SelectLure(state, db, targetLureId))
                    {
                        session.NotifyStateChanged();
                    }
                };
            }
            _stratumButtonsBox.AddChild(btn);
        }

        // 4 Lures
        ClearChildren(_lureButtonsBox);
        foreach (FishingLureDefinition lure in db.FishingLures.Values.OrderBy(l => l.Stratum).ThenBy(l => l.PriceGold))
        {
            bool owned = IsLureOwned(state, lure);
            bool equipped = string.Equals(state.Fishing.EquippedLureId, lure.Id, StringComparison.Ordinal);
            string tag = lure.Stratum switch
            {
                FishingStratum.Shallow => "Top",
                FishingStratum.Mid => "Mid",
                _ => "Deep"
            };
            string capturedId = lure.Id;
            var btn = new Button
            {
                Text = equipped
                    ? $"[●] {lure.Name} ({tag})"
                    : (owned ? $"{lure.Name} ({tag})" : $"🔒 {lure.Name} ({tag})"),
                Disabled = busy || !owned
            };
            btn.Pressed += () =>
            {
                PlayMove();
                if (FishingEngine.SelectLure(state, db, capturedId))
                {
                    session.NotifyStateChanged();
                }
            };
            _lureButtonsBox.AddChild(btn);
        }
    }

    private void UpdateLiveFishingReadout(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        _phaseBannerLabel.Text = _lastFeedbackText;
        _phaseBannerLabel.AddThemeColorOverride("font_color", _lastFeedbackColor);

        int tech = _activeSession?.TechLevel ?? 1;
        int chain = _activeSession?.BeatChain ?? 0;
        double rareMult = FishingEngine.GetTechRareMultiplier(tech);
        double windowMs = (_activeSession?.BeatWindowSeconds ?? FishingEngine.GetEffectiveBeatWindowSeconds(state, db)) * 1000.0;

        _techLabel.Text = $"TECH {tech} / 4 ({rareMult:0.00}x Rare)  •  Beat Chain: {chain}  •  Window: ±{(int)Math.Round(windowMs)}ms";
        _techBar.Value = tech;
        Color techColor = tech switch
        {
            4 => UiThemeFactory.AntiqueGoldBright,
            3 => UiThemeFactory.HpGreen,
            2 => UiThemeFactory.DraconicAzure,
            _ => UiThemeFactory.ApBlue
        };
        _techBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(techColor));

        double tension = _activeSession?.Tension ?? 0.0;
        double maxTension = _activeSession?.MaxTension ?? 100.0;
        double tensionPct = maxTension > 0.0 ? Math.Clamp((tension / maxTension) * 100.0, 0.0, 100.0) : 0.0;

        _tensionBar.MaxValue = maxTension;
        _tensionBar.Value = tension;
        Color tensionColor = tensionPct >= 75.0
            ? UiThemeFactory.StrainFeral
            : (tensionPct >= 45.0 ? UiThemeFactory.StrainOverdrive : UiThemeFactory.HpGreen);
        _tensionBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(tensionColor));
        _tensionLabel.Text = $"Line Tension: {(int)Math.Round(tension)} / {(int)Math.Round(maxTension)} ({(int)Math.Round(tensionPct)}%)";
        _tensionLabel.AddThemeColorOverride("font_color", tensionColor);

        if (_activeSession is null || _activeSession.Phase is FishingSessionPhase.Caught or FishingSessionPhase.LineBroken or FishingSessionPhase.Idle or FishingSessionPhase.Cancelled)
        {
            _primaryActionButton.Text = "Cast Line [E / Space]";
            _hookBiteButton.Disabled = true;
            _cancelCastButton.Disabled = true;

            FishingSession previewSession = session.StartFishingSession();
            _oddsLabel.Text = FormatSpeciesOdds(previewSession, state, db);
        }
        else if (_activeSession.Phase == FishingSessionPhase.Luring)
        {
            _primaryActionButton.Text = "Twitch on Beat! [E / Space / Click]";
            _hookBiteButton.Text = "Strike / Roll Bite! [F / Right-Click]";
            _hookBiteButton.Disabled = false;
            _cancelCastButton.Disabled = false;
            _oddsLabel.Text = FormatSpeciesOdds(_activeSession, state, db);
        }
        else if (_activeSession.Phase == FishingSessionPhase.Hooked)
        {
            FishingFishBehavior behavior = _activeSession.CurrentFishBehavior;
            _primaryActionButton.Text = behavior == FishingFishBehavior.Calm
                ? "HOLD TO REEL! [E / Hold]"
                : "⚠ THRASHING — EASE OFF!";
            _hookBiteButton.Disabled = true;
            _cancelCastButton.Disabled = false;
            string fishName = _activeSession.HookedFish?.Name ?? "Fish";
            _oddsLabel.Text =
                $"HOOKED: {fishName}  |  Dist: {_activeSession.Distance:0.0}m / {_activeSession.CastDistance:0.0}m  |  Phase: {behavior.ToString().ToUpperInvariant()}";
        }
    }

    private void RefreshSpeciesLog(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        ClearChildren(_speciesLogRow);
        foreach (FishSpeciesDefinition fish in db.FishSpecies.Values.OrderBy(f => f.Stratum).ThenBy(f => f.BarterPoints))
        {
            bool caught = state.Fishing.CaughtSpeciesIds.Contains(fish.Id);
            int invCount = state.Party.GetItemCount(fish.Id);
            Color border = caught
                ? (fish.IsRareInStratum ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.DraconicAzure)
                : UiThemeFactory.SlateHover;

            PanelContainer card = CreateStyledCard(border, UiThemeFactory.SlateDark, padH: 6, padV: 4, borderWidth: 1);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var v = new VBoxContainer();
            v.AddThemeConstantOverride("separation", 1);
            card.AddChild(v);

            string stratumTag = fish.Stratum == FishingStratum.Shallow ? "Top" : fish.Stratum.ToString();
            v.AddChild(CreateBodyLabel(
                caught ? fish.Name : $"??? ({stratumTag})",
                caught ? UiThemeFactory.ParchmentLight : UiThemeFactory.TextDisabled,
                12));
            v.AddChild(CreateBodyLabel(
                caught ? $"Bag: x{invCount} • {fish.BarterPoints} pts" : $"{stratumTag} • {fish.BarterPoints} pts",
                caught ? UiThemeFactory.DraconicAzure : UiThemeFactory.TextMuted,
                11));

            _speciesLogRow.AddChild(card);
        }
    }

    private void RefreshBarterAndStampTab(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        _barterPointsLabel.Text =
            $"Barter Points Balance: {state.Fishing.BarterPointsBalance} pts  |  Total Spent: {state.Fishing.TotalBarterPointsSpent} pts  |  Total Catches: {state.Fishing.TotalCatches}";

        bool secretUnlocked = FishingEngine.HasSecretBarterStockUnlocked(state);
        _secretStockLabel.Text = secretUnlocked
            ? "★ Kipp's Secret Barter Stock UNLOCKED (Gilded Brass Coin recognized)! Every 100 Barter Points spent stamps +1 box."
            : "Tip: Obtain the Gilded Brass Coin lure to unlock Kipp's Secret Stock (Combo Band & Strain Stabilizer). +1 Stamp per new species or per 100 pts spent.";
        _secretStockLabel.AddThemeColorOverride("font_color", secretUnlocked ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextMuted);

        // Visual 6-Box Angler Stamp Card
        ClearChildren(_stampBoxesRow);
        for (int boxIdx = 1; boxIdx <= FishingState.MaxStampCardBoxes; boxIdx++)
        {
            bool stamped = boxIdx <= state.Fishing.StampCardBoxes;
            bool isMilestone = boxIdx is 3 or 6;
            PanelContainer box = CreateStyledCard(
                borderColor: stamped ? UiThemeFactory.AntiqueGoldBright : (isMilestone ? UiThemeFactory.DraconicAzure : UiThemeFactory.SlateHover),
                bgColor: stamped ? new Color("#2D4A42") : UiThemeFactory.SlateVoid,
                padH: 8,
                padV: 6);
            box.CustomMinimumSize = new Vector2(52, 46);

            var lbl = new Label
            {
                Text = stamped ? $"★ {boxIdx}" : (isMilestone ? $"[{boxIdx}*]" : $"{boxIdx}"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            lbl.AddThemeFontSizeOverride("font_size", 14);
            lbl.AddThemeColorOverride("font_color", stamped ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextMuted);
            box.AddChild(lbl);
            _stampBoxesRow.AddChild(box);
        }

        // Milestone Claim Buttons (3 Stamps & 6 Stamps)
        ClearChildren(_stampMilestonesRow);
        foreach (StampCardRewardDefinition reward in db.StampCardRewards.OrderBy(r => r.StampsRequired))
        {
            bool claimed = state.Fishing.ClaimedStampMilestones.Contains(reward.StampsRequired);
            bool eligible = !claimed && state.Fishing.StampCardBoxes >= reward.StampsRequired;
            string rewardNames = string.Join(" + ", reward.RewardItemIds.Select(id => ResolveItemName(db, id)));
            int milestone = reward.StampsRequired;

            var btn = new Button
            {
                Text = claimed
                    ? $"✓ {milestone}-Stamp Claimed"
                    : (eligible ? $"★ Claim {milestone}-Stamp: {rewardNames}" : $"{milestone} Stamps: {rewardNames}"),
                Disabled = !eligible
            };
            btn.Pressed += () =>
            {
                StampRewardResult res = FishingEngine.ClaimStampReward(state, db, milestone);
                if (res.Success)
                {
                    ProceduralAudioEngine.Instance?.PlayVictoryFanfare();
                    session.NotifyStateChanged();
                    session.ShowToast($"Claimed {milestone}-Stamp Reward: {string.Join(", ", res.GrantedItemIds.Select(id => ResolveItemName(db, id)))}!");
                }
                else
                {
                    PlayCancel();
                    session.ShowToast(res.Error ?? "Cannot claim stamp reward yet.");
                }
            };
            _stampMilestonesRow.AddChild(btn);
        }

        // Trade Caught Fish List
        ClearChildren(_fishTradeList);
        foreach (FishSpeciesDefinition fish in db.FishSpecies.Values.OrderBy(f => f.BarterPoints))
        {
            int owned = state.Party.GetItemCount(fish.Id);
            PanelContainer rowCard = CreateStyledCard(
                borderColor: owned > 0 ? UiThemeFactory.DraconicAzure : UiThemeFactory.SlateHover,
                bgColor: UiThemeFactory.SlateDark,
                padH: 8,
                padV: 6);
            rowCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 6);
            rowCard.AddChild(row);

            var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            info.AddThemeConstantOverride("separation", 1);
            row.AddChild(info);

            info.AddChild(CreateBodyLabel($"{fish.Name}  (Owned: x{owned})", owned > 0 ? UiThemeFactory.ParchmentLight : UiThemeFactory.TextDisabled, 14));
            info.AddChild(CreateBodyLabel($"{fish.BarterPoints} Barter Pts each  •  {fish.Description}", UiThemeFactory.TextMuted, 11));

            string capturedFishId = fish.Id;
            var trade1 = new Button
            {
                Text = $"+{fish.BarterPoints} pts (x1)",
                Disabled = owned <= 0,
                CustomMinimumSize = new Vector2(100, 32),
                SizeFlagsVertical = SizeFlags.ShrinkCenter
            };
            trade1.Pressed += () => TradeFish(session, capturedFishId, 1);
            row.AddChild(trade1);

            var tradeAll = new Button
            {
                Text = $"All (x{owned})",
                Disabled = owned <= 1,
                CustomMinimumSize = new Vector2(78, 32),
                SizeFlagsVertical = SizeFlags.ShrinkCenter
            };
            tradeAll.Pressed += () => TradeFish(session, capturedFishId, owned);
            row.AddChild(tradeAll);

            _fishTradeList.AddChild(rowCard);
        }

        // Kipp's Barter Stock List
        ClearChildren(_barterOffersList);
        IReadOnlyList<BarterOfferDefinition> availableOffers = FishingEngine.GetAvailableBarterOffers(state, db);
        foreach (BarterOfferDefinition offer in availableOffers)
        {
            string itemName = ResolveItemName(db, offer.ItemId);
            string itemDesc = ResolveItemDescription(db, offer.ItemId);
            int owned = state.Party.GetItemCount(offer.ItemId);
            bool canAfford = state.Fishing.BarterPointsBalance >= offer.BarterPointsCost;

            PanelContainer card = CreateStyledCard(
                borderColor: offer.RequiresSecretStock ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.AntiqueGoldMuted,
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

            var titleRow = new HBoxContainer();
            titleRow.AddThemeConstantOverride("separation", 6);
            info.AddChild(titleRow);

            titleRow.AddChild(CreateBodyLabel($"{itemName} (Bag: x{owned})", UiThemeFactory.ParchmentLight, 14));
            if (offer.RequiresSecretStock)
            {
                titleRow.AddChild(CreateBadge("SECRET STOCK", UiThemeFactory.AntiqueGoldBright, 10));
            }

            info.AddChild(CreateBodyLabel(itemDesc, UiThemeFactory.TextMuted, 11));

            string capturedOfferId = offer.Id;
            var buyBtn = new Button
            {
                Text = $"Barter ({offer.BarterPointsCost} pts)",
                Disabled = !canAfford,
                CustomMinimumSize = new Vector2(132, 34),
                SizeFlagsVertical = SizeFlags.ShrinkCenter
            };
            buyBtn.Pressed += () => PurchaseBarterOffer(session, capturedOfferId);
            row.AddChild(buyBtn);

            _barterOffersList.AddChild(card);
        }

        if (!secretUnlocked)
        {
            PanelContainer hint = CreateStyledCard(UiThemeFactory.SlateHover, UiThemeFactory.SlateVoid, padH: 10, padV: 6);
            hint.AddChild(CreateBodyLabel(
                "🔒 Secret Stock (2 Tactical Accessories) — Acquire 'Gilded Brass Coin' lure above to reveal Kipp's rare stock!",
                UiThemeFactory.TextMuted,
                12));
            _barterOffersList.AddChild(hint);
        }
    }

    private void OnPrimaryButtonDown()
    {
        if (_activeSession is { Phase: FishingSessionPhase.Hooked })
        {
            _reelButtonHeld = true;
        }
    }

    private void OnPrimaryButtonUp()
    {
        _reelButtonHeld = false;
    }

    private void OnPrimaryButtonPressed()
    {
        if (_activeSession is null ||
            _activeSession.Phase is FishingSessionPhase.Idle or FishingSessionPhase.Caught or FishingSessionPhase.LineBroken or FishingSessionPhase.Cancelled)
        {
            StartCast();
        }
        else if (_activeSession.Phase == FishingSessionPhase.Luring)
        {
            PerformBeatTwitch();
        }
    }

    private void StartCast()
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        try
        {
            _activeSession = session.StartFishingSession();
        }
        catch (Exception ex)
        {
            PlayCancel();
            SetFeedback(ex.Message, UiThemeFactory.StrainFeral);
            return;
        }

        _reelButtonHeld = false;
        ProceduralAudioEngine.Instance?.PlayFishingCast();
        ProceduralAudioEngine.Instance?.PlayFishingSplash();
        ProceduralAudioEngine.Instance?.StartFishingBeat();

        SetFeedback(
            $"Cast {_activeSession.Lure.Name} ({_activeSession.Stratum}, {_activeSession.CastDistance:0.0}m)! Tap [E / Space / Click] on the 100 BPM pulse to raise TECH 1->4, then Strike [F / Right-Click]!",
            UiThemeFactory.DraconicAzure);
        RefreshContent();
    }

    private void PerformBeatTwitch()
    {
        if (_activeSession is null || _activeSession.Phase != FishingSessionPhase.Luring || !TryGetSession(out GameSession session))
        {
            return;
        }

        double offset = ProceduralAudioEngine.Instance?.GetBeatTimingOffsetSeconds() ?? 0.0;
        FishingTwitchResult twitch = _activeSession.TwitchOnBeat(offset);
        _lastTwitchOnBeat = twitch.WasOnBeat;
        _lastTwitchDeltaMs = twitch.TimingDeltaSeconds * 1000.0;
        _feedbackFlashTimer = 0.45;

        if (twitch.WasOnBeat)
        {
            ProceduralAudioEngine.Instance?.PlayComboChime(Math.Min(8, twitch.BeatChain));
            SetFeedback(
                $"ON BEAT! (±{_lastTwitchDeltaMs:0}ms) -> Chain {twitch.BeatChain} | TECH {twitch.TechLevel} ({twitch.TechRareMultiplier:0.00}x Rare). Press [F / Right-Click] to Strike!",
                UiThemeFactory.HpGreen);
        }
        else
        {
            ProceduralAudioEngine.Instance?.PlayFishingSplash();
            SetFeedback(
                $"Off beat (±{_lastTwitchDeltaMs:0}ms, window ±{twitch.BeatWindowSeconds * 1000.0:0}ms) -> Chain {twitch.BeatChain} | TECH {twitch.TechLevel}.",
                UiThemeFactory.StrainOverdrive);
        }

        UpdateLiveFishingReadout(session);
        _tankCanvas.QueueRedraw();
    }

    private void PerformRollBite()
    {
        if (_activeSession is null || _activeSession.Phase != FishingSessionPhase.Luring || !TryGetSession(out GameSession session))
        {
            return;
        }

        FishingBiteResult bite = session.RollFishingBite(_activeSession);
        if (!bite.Success || bite.HookedFish is null)
        {
            PlayCancel();
            SetFeedback(bite.Error ?? "No fish bit on that strike.", UiThemeFactory.StrainOverdrive);
            return;
        }

        ProceduralAudioEngine.Instance?.PlayFishingBite();
        SetFeedback(
            $"BITE! Hooked {bite.HookedFish.Name} at {_activeSession.Distance:0.0}m! Hold [E / Reel] during CALM, release during red THRASH!",
            UiThemeFactory.AntiqueGoldBright);
        RefreshContent();
    }

    private void CancelActiveCast()
    {
        _activeSession = null;
        _reelButtonHeld = false;
        ProceduralAudioEngine.Instance?.StopFishingBeat();
        PlayCancel();
        SetFeedback("Line reeled back in. Ready to cast again.", UiThemeFactory.TextMuted);
        RefreshContent();
    }

    private void TradeFish(GameSession session, string fishSpeciesId, int qty)
    {
        BarterDepositResult res = FishingEngine.TradeFishForBarterPoints(session.State, session.Db, fishSpeciesId, qty);
        if (!res.Success)
        {
            PlayCancel();
            session.ShowToast(res.Error ?? "Could not trade fish.");
            return;
        }

        PlayConfirm();
        session.NotifyStateChanged();
        session.ShowToast($"Traded x{res.QuantityTraded} {ResolveItemName(session.Db, res.FishSpeciesId)} for +{res.PointsEarned} Barter Points!");
    }

    private void PurchaseBarterOffer(GameSession session, string offerId)
    {
        BarterPurchaseResult res = FishingEngine.BarterFish(session.State, session.Db, offerId);
        if (!res.Success)
        {
            PlayCancel();
            session.ShowToast(res.Error ?? "Cannot complete barter.");
            return;
        }

        PlayConfirm();
        session.NotifyStateChanged();
        string stampText = res.StampsAdded > 0 ? $" ★ +{res.StampsAdded} Stamp ({res.CurrentStampBoxes}/6)!" : string.Empty;
        session.ShowToast($"Bartered {ResolveItemName(session.Db, res.ItemId)} for {res.BarterPointsSpent} pts!{stampText}");
    }

    private void SetFeedback(string text, Color color)
    {
        _lastFeedbackText = text;
        _lastFeedbackColor = color;
        if (_phaseBannerLabel is not null && GodotObject.IsInstanceValid(_phaseBannerLabel))
        {
            _phaseBannerLabel.Text = text;
            _phaseBannerLabel.AddThemeColorOverride("font_color", color);
        }
    }

    private void OnDrawTankCanvas()
    {
        Vector2 size = _tankCanvas.Size;
        if (size.X <= 4f || size.Y <= 4f)
        {
            return;
        }

        float skyH = size.Y * 0.16f;
        float waterTop = skyH;
        float waterH = size.Y - waterTop;
        float bandH = waterH / 3.0f;
        float pierX = 56f;
        float maxCastX = size.X - 42f;
        float spanX = Math.Max(40f, maxCastX - pierX);

        FishingStratum activeStratum = _activeSession?.Stratum ?? FishingStratum.Shallow;
        if (_activeSession is null && TryGetSession(out GameSession sess) &&
            sess.Db.FishingLures.TryGetValue(sess.State.Fishing.EquippedLureId, out FishingLureDefinition? lureDef))
        {
            activeStratum = lureDef.Stratum;
        }

        // Sky & Sunlit Bank
        _tankCanvas.DrawRect(new Rect2(0, 0, size.X, skyH), new Color("#28435E"));
        _tankCanvas.DrawRect(new Rect2(0, skyH - 12, pierX + 20, 12), new Color("#6D4C32")); // Wooden pier
        _tankCanvas.DrawRect(new Rect2(14, skyH, 8, waterH * 0.35f), new Color("#4B3321")); // Pier piling
        _tankCanvas.DrawRect(new Rect2(46, skyH, 8, waterH * 0.45f), new Color("#4B3321"));

        // 3 Depth Strata Bands (Topwater / Mid / Deep)
        Color shallowCol = activeStratum == FishingStratum.Shallow ? new Color("#236E8C") : new Color("#1B546E");
        Color midCol = activeStratum == FishingStratum.Mid ? new Color("#194D6E") : new Color("#133A54");
        Color deepCol = activeStratum == FishingStratum.Deep ? new Color("#12314A") : new Color("#0D2336");

        _tankCanvas.DrawRect(new Rect2(0, waterTop, size.X, bandH), shallowCol);
        _tankCanvas.DrawRect(new Rect2(0, waterTop + bandH, size.X, bandH), midCol);
        _tankCanvas.DrawRect(new Rect2(0, waterTop + bandH * 2f, size.X, bandH), deepCol);

        // Stratum divider lines
        _tankCanvas.DrawLine(new Vector2(0, waterTop + bandH), new Vector2(size.X, waterTop + bandH), new Color(1f, 1f, 1f, 0.16f), 1.5f);
        _tankCanvas.DrawLine(new Vector2(0, waterTop + bandH * 2f), new Vector2(size.X, waterTop + bandH * 2f), new Color(1f, 1f, 1f, 0.16f), 1.5f);

        // Animated surface ripples
        for (int x = 0; x < (int)size.X; x += 28)
        {
            float wy = waterTop + (float)Math.Sin(_animTime * 3.0 + x * 0.06) * 2.2f;
            _tankCanvas.DrawLine(new Vector2(x, wy), new Vector2(x + 18, wy), new Color("#8FE4FA", 0.55f), 2f);
        }

        // Distance markers (0m..12m) along riverbed
        Font font = ThemeDB.FallbackFont;
        for (int m = 0; m <= 12; m += 2)
        {
            float mx = pierX + (m / 12.0f) * spanX;
            _tankCanvas.DrawLine(new Vector2(mx, size.Y - 12f), new Vector2(mx, size.Y - 4f), new Color(UiThemeFactory.AntiqueGold, 0.5f), 1.5f);
            _tankCanvas.DrawString(font, new Vector2(mx - 8f, size.Y - 14f), $"{m}m", HorizontalAlignment.Left, -1, 11, new Color(UiThemeFactory.TextMuted, 0.85f));
        }

        // Stratum labels on left
        _tankCanvas.DrawString(font, new Vector2(10f, waterTop + 18f), "TOPWATER (0-2.5m)", HorizontalAlignment.Left, -1, 12,
            activeStratum == FishingStratum.Shallow ? UiThemeFactory.AntiqueGoldBright : new Color(1f, 1f, 1f, 0.55f));
        _tankCanvas.DrawString(font, new Vector2(10f, waterTop + bandH + 18f), "MID (2.5-6.0m)", HorizontalAlignment.Left, -1, 12,
            activeStratum == FishingStratum.Mid ? UiThemeFactory.AntiqueGoldBright : new Color(1f, 1f, 1f, 0.55f));
        _tankCanvas.DrawString(font, new Vector2(10f, waterTop + bandH * 2f + 18f), "DEEP (6.0-10.0m)", HorizontalAlignment.Left, -1, 12,
            activeStratum == FishingStratum.Deep ? UiThemeFactory.AntiqueGoldBright : new Color(1f, 1f, 1f, 0.55f));

        // Fish shadow silhouettes patrolling each stratum
        for (int i = 0; i < 6; i++)
        {
            int band = i / 2;
            bool isRare = (i % 2) == 1;
            float speed = isRare ? 26f : 42f;
            float dir = (i % 2 == 0) ? 1f : -1f;
            float fx = pierX + 40f + (float)(((i * 117.0) + (_animTime * speed * dir) + 4000.0) % Math.Max(80.0, spanX - 70.0));
            float fy = waterTop + (band + 0.52f) * bandH + (float)Math.Sin(_animTime * 2.2 + i) * 7f;
            float bodyLen = isRare ? 20f : 13f;
            Color silCol = isRare ? new Color("#F7D47A", 0.34f) : new Color("#081724", 0.45f);
            DrawFishSilhouette(_tankCanvas, new Vector2(fx, fy), bodyLen, dir, silCol);
        }

        // Active Bobber / Lure & Fishing Line
        double dist = _activeSession?.Distance ?? FishingEngine.GetInitialCastDistance(activeStratum);
        float lureX = pierX + (float)(Math.Clamp(dist / FishingEngine.MaxCastDistance, 0.0, 1.0) * spanX);
        int stratumIndex = activeStratum switch
        {
            FishingStratum.Shallow => 0,
            FishingStratum.Mid => 1,
            _ => 2
        };
        float beatProg = ProceduralAudioEngine.Instance?.CurrentBeatProgress01 ?? 0f;
        float bobOffset = _activeSession is { Phase: FishingSessionPhase.Luring }
            ? (float)Math.Sin(beatProg * Math.PI * 2.0) * 5f
            : (float)Math.Sin(_animTime * 4.0) * 2.5f;
        float lureY = waterTop + (stratumIndex + 0.5f) * bandH + bobOffset;

        Vector2 rodTip = new(pierX + 18f, skyH - 22f);
        _tankCanvas.DrawLine(new Vector2(pierX - 18f, skyH - 8f), rodTip, new Color("#C8A262"), 3f);

        if (_activeSession is { Phase: FishingSessionPhase.Luring or FishingSessionPhase.Hooked })
        {
            bool isThrashing = _activeSession.Phase == FishingSessionPhase.Hooked &&
                               _activeSession.CurrentFishBehavior == FishingFishBehavior.Thrash;
            Color lineColor = isThrashing ? UiThemeFactory.StrainFeral : new Color("#E4F4FF", 0.85f);
            _tankCanvas.DrawLine(rodTip, new Vector2(lureX, lureY), lineColor, isThrashing ? 2.5f : 1.5f);

            // Bobber / Lure icon
            _tankCanvas.DrawCircle(new Vector2(lureX, lureY), 7f, UiThemeFactory.AntiqueGoldBright);
            _tankCanvas.DrawCircle(new Vector2(lureX, lureY), 4f, UiThemeFactory.StrainFeral);

            if (_activeSession.Phase == FishingSessionPhase.Hooked)
            {
                float shakeX = isThrashing ? (float)Math.Sin(_animTime * 42.0) * 6f : 0f;
                Vector2 fishPos = new(lureX + 18f + shakeX, lureY);
                Color fishCol = isThrashing ? UiThemeFactory.StrainFeral : UiThemeFactory.DraconicAzure;
                DrawFishSilhouette(_tankCanvas, fishPos, 24f, 1f, fishCol);

                if (isThrashing)
                {
                    _tankCanvas.DrawArc(fishPos, 24f + (float)((_animTime * 30.0) % 14.0), 0f, Mathf.Tau, 24, new Color(UiThemeFactory.StrainFeral, 0.7f), 2.5f);
                }

                string stateTxt = isThrashing ? "THRASH! EASE REEL!" : "CALM — REEL NOW!";
                _tankCanvas.DrawString(font, new Vector2(size.X * 0.5f - 76f, skyH - 8f), stateTxt, HorizontalAlignment.Left, -1, 16, fishCol);
            }
        }

        // Live 100 BPM Rhythm Pulse Ring (Top-Right HUD on Canvas)
        Vector2 ringCenter = new(size.X - 88f, waterTop + 56f);
        float targetRadius = 24f;
        bool beatRunning = ProceduralAudioEngine.Instance?.IsFishingBeatRunning == true;
        float shrinkRadius = beatRunning
            ? targetRadius + (1.0f - beatProg) * 32f
            : targetRadius + 14f;

        double distToBeat = Math.Min(beatProg, 1.0f - beatProg) * ProceduralAudioEngine.BeatPeriodSeconds;
        double activeWin = _activeSession?.BeatWindowSeconds ?? FishingEngine.BaseBeatWindowSeconds;
        bool insideWindow = beatRunning && distToBeat <= activeWin;

        _tankCanvas.DrawCircle(ringCenter, targetRadius + 14f, new Color(0.05f, 0.10f, 0.16f, 0.65f));
        _tankCanvas.DrawArc(ringCenter, targetRadius, 0f, Mathf.Tau, 32,
            insideWindow ? UiThemeFactory.HpGreen : UiThemeFactory.AntiqueGoldBright,
            insideWindow ? 4.5f : 2.5f);

        if (beatRunning)
        {
            Color pulseCol = insideWindow ? UiThemeFactory.HpGreen : UiThemeFactory.DraconicAzure;
            _tankCanvas.DrawArc(ringCenter, shrinkRadius, 0f, Mathf.Tau, 32, new Color(pulseCol, 0.9f), 3f);
        }

        _tankCanvas.DrawString(font, new Vector2(ringCenter.X - 34f, ringCenter.Y + 4f), "100 BPM", HorizontalAlignment.Left, -1, 13,
            insideWindow ? UiThemeFactory.HpGreen : UiThemeFactory.ParchmentLight);
        _tankCanvas.DrawString(font, new Vector2(ringCenter.X - 30f, ringCenter.Y + 42f), $"TECH {_activeSession?.TechLevel ?? 1}", HorizontalAlignment.Left, -1, 13,
            UiThemeFactory.AntiqueGoldBright);

        if (_feedbackFlashTimer > 0.0)
        {
            string hitTxt = _lastTwitchOnBeat ? $"ON BEAT ±{_lastTwitchDeltaMs:0}ms" : $"OFF ±{_lastTwitchDeltaMs:0}ms";
            _tankCanvas.DrawString(font, new Vector2(ringCenter.X - 44f, ringCenter.Y - 34f), hitTxt, HorizontalAlignment.Left, -1, 13,
                _lastTwitchOnBeat ? UiThemeFactory.HpGreen : UiThemeFactory.StrainOverdrive);
        }
    }

    private static void DrawFishSilhouette(Control canvas, Vector2 pos, float length, float dir, Color color)
    {
        float half = length * 0.5f;
        Vector2[] body =
        [
            new(pos.X + (half * dir), pos.Y),
            new(pos.X, pos.Y - (half * 0.45f)),
            new(pos.X - (half * dir), pos.Y),
            new(pos.X, pos.Y + (half * 0.45f))
        ];
        canvas.DrawColoredPolygon(body, color);

        Vector2[] tail =
        [
            new(pos.X - (half * 0.85f * dir), pos.Y),
            new(pos.X - (half * 1.45f * dir), pos.Y - (half * 0.42f)),
            new(pos.X - (half * 1.45f * dir), pos.Y + (half * 0.42f))
        ];
        canvas.DrawColoredPolygon(tail, color);
    }

    private static bool IsLureOwned(GameState state, FishingLureDefinition lure) =>
        lure.UnlockedByDefault ||
        state.Party.GetItemCount(lure.Id) > 0 ||
        string.Equals(state.Fishing.EquippedLureId, lure.Id, StringComparison.Ordinal);

    private static string FormatSpeciesOdds(FishingSession session, GameState state, BalanceDatabase db)
    {
        IReadOnlyList<FishingSpeciesWeight> weights = FishingEngine.ComputeSpeciesWeights(session, state, db);
        double total = weights.Sum(w => w.Weight);
        if (total <= 0.0)
        {
            return string.Empty;
        }

        return "Attraction: " + string.Join(
            "  |  ",
            weights.Select(w =>
            {
                string name = ResolveItemName(db, w.SpeciesId);
                double pct = (w.Weight / total) * 100.0;
                return $"{name} {(int)Math.Round(pct)}%";
            }));
    }
}
