using Dracokith.App;
using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.World;
using Godot;

namespace Dracokith.Systems;

/// <summary>
/// Unified Narrative, Companion Bond Vignette, Campfire Banter, NPC/Mentor Dialogue,
/// Telegraphed Moral Choice (<c>choice_reliquary_seal</c>), Complete Ending Summary + NG+ Launch,
/// and Replay-Rewarded NG+ Antagonist Perspective Vault (<c>vault_solvayne_echo_01</c>) overlay
/// (<c>overlayId = "dialogue"</c>).
/// </summary>
public partial class DialogueBondOverlayController : OverlayBase
{
    private enum DialogueMode
    {
        Lines,
        StoryBeatLines,
        StoryBeatSpotlight,
        MoralChoiceSelection,
        EndingSummary,
        NgPlusVaultLocked,
        RewardComplete
    }

    public override string OverlayId => "dialogue";

    private Label _subtitleLabel = null!;
    private Label _statusLabel = null!;
    private Button _closeButton = null!;

    // Primary parchment dialogue stage (standard full-shell modes)
    private PanelContainer _stageCard = null!;
    private VBoxContainer _stageBody = null!;
    private HBoxContainer _speakerRow = null!;
    private TextureRect _speakerPortrait = null!;
    private Label _sceneTitleLabel = null!;
    private Label _speakerNameLabel = null!;
    private Label _dialogueBodyLabel = null!;
    private Label _progressHintLabel = null!;
    private VBoxContainer _extraContentBox = null!;
    private HBoxContainer _choicesActionRow = null!;
    private Button _continueButton = null!;
    private Button _skipButton = null!;

    // Live-world bottom-third Story Beat dialogue frame (upper >= 2/3 live 3D scene unobstructed)
    private Control _storyDialogueHost = null!;
    private PanelContainer _storyDialogueFrame = null!;
    private Label _storyBeatTitleLabel = null!;
    private PanelContainer _storyPortraitFrame = null!;
    private TextureRect _storySpeakerPortrait = null!;
    private Label _storySpeakerNameLabel = null!;
    private Label _storyDialogueBodyLabel = null!;
    private Label _storyLineProgressLabel = null!;
    private Button _storySkipButton = null!;
    private Button _storyNextButton = null!;

    // Celebratory Companion Recruited Banner + 1-Card Mechanic Spotlight overlay
    private Control _storySpotlightHost = null!;
    private PanelContainer _recruitBanner = null!;
    private TextureRect _recruitHeroPortrait = null!;
    private Label _recruitHeroNameLabel = null!;
    private HFlowContainer _recruitBadgesRow = null!;
    private PanelContainer _spotlightCard = null!;
    private Label _spotlightTitleLabel = null!;
    private Label _spotlightBodyLabel = null!;
    private HFlowContainer _spotlightUnlocksRow = null!;
    private Label _spotlightObjectiveLabel = null!;
    private Button _spotlightContinueButton = null!;

    // Current dialogue playback state
    private DialogueMode _mode = DialogueMode.Lines;
    private string _activeContextId = string.Empty;
    private string _activeTitle = string.Empty;
    private string _activeKind = string.Empty; // "story_beat", "vignette", "banter", "moral_reaction", "vault", "npc"
    private IReadOnlyList<DialogueLine> _lines = [];
    private int _lineIndex;
    private string? _vaultLogText;
    private string? _pendingVaultRewardText;
    private MoralChoiceDefinition? _activeMoralChoice;
    private MoralChoiceResult? _lastMoralResult;
    private StoryBeatDefinition? _activeStoryBeat;
    private StoryBeatCompletionResult? _lastStoryBeatResult;
    private bool _isLiveWorldStoryMode;
    private string _currentSpeakerId = string.Empty;
    private string _currentSpeakerExpression = "neutral";
    private string? _shortcutOverlayId;
    private string? _shortcutContextId;
    private string? _shortcutLabel;

    public bool IsLiveWorldStoryMode => _isLiveWorldStoryMode;

    public bool IsSpotlightBannerVisible => _mode == DialogueMode.StoryBeatSpotlight && _storySpotlightHost is { Visible: true };

    public string ActiveStoryBeatId => _activeStoryBeat?.Id ?? string.Empty;

    public int CurrentLineIndex => _lineIndex;

    public int TotalLineCount => _lines.Count;

    public string CurrentSpeakerId => _currentSpeakerId;

    public string CurrentSpeakerExpression => _currentSpeakerExpression;

    public void OpenStoryBeat(StoryBeatDefinition beat)
    {
        ArgumentNullException.ThrowIfNull(beat);
        OpenOverlay($"story_beat:{beat.Id}");
    }

    protected override bool CanCloseOnCancel() => _mode != DialogueMode.StoryBeatLines;

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || !IsOverlayOpen)
        {
            return;
        }

        if (_mode is DialogueMode.Lines or DialogueMode.StoryBeatLines &&
            @event.IsActionPressed(GameSession.InputActions.Interact))
        {
            GetViewport()?.SetInputAsHandled();
            AdvanceLine();
            return;
        }

        if (_mode == DialogueMode.StoryBeatLines &&
            @event.IsActionPressed(GameSession.InputActions.Cancel))
        {
            GetViewport()?.SetInputAsHandled();
            CompleteCurrentLinesImmediately();
            return;
        }

        if (_mode == DialogueMode.StoryBeatSpotlight &&
            (@event.IsActionPressed(GameSession.InputActions.Interact) ||
             @event.IsActionPressed(GameSession.InputActions.Cancel)))
        {
            GetViewport()?.SetInputAsHandled();
            PlayConfirm();
            CloseOverlay();
            return;
        }

        base._UnhandledInput(@event);
    }

    protected override void BuildUi()
    {
        BuildStandardShell(
            "Chronicle & Campfire Dialogue",
            "Spoken story moments, companion bonds, telegraphed moral choices, and Echo Vaults.",
            out VBoxContainer body,
            out _closeButton,
            out _subtitleLabel,
            out _statusLabel,
            marginH: 56,
            marginV: 30);

        _stageCard = CreateParchmentPanel(padH: 20, padV: 16);
        _stageCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _stageCard.SizeFlagsVertical = SizeFlags.ExpandFill;
        _stageCard.GuiInput += OnStageCardGuiInput;
        body.AddChild(_stageCard);

        _stageBody = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _stageBody.AddThemeConstantOverride("separation", 12);
        _stageCard.AddChild(_stageBody);

        _sceneTitleLabel = CreateSectionTitle("Scene Title", new Color("#4F3518"), 20);
        _stageBody.AddChild(_sceneTitleLabel);

        // Speaker Portrait + Nameplate + Dialogue Text
        _speakerRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _speakerRow.AddThemeConstantOverride("separation", 16);
        _stageBody.AddChild(_speakerRow);

        _speakerPortrait = new TextureRect
        {
            CustomMinimumSize = new Vector2(120, 120),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = SizeFlags.ShrinkBegin
        };
        ProceduralSpriteFactory.ApplyNearestFilter(_speakerPortrait);
        _speakerRow.AddChild(_speakerPortrait);

        var textCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        textCol.AddThemeConstantOverride("separation", 6);
        _speakerRow.AddChild(textCol);

        _speakerNameLabel = CreateSectionTitle("Speaker", new Color("#263A59"), 18);
        textCol.AddChild(_speakerNameLabel);

        _dialogueBodyLabel = new Label
        {
            Text = string.Empty,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _dialogueBodyLabel.AddThemeFontSizeOverride("font_size", 17);
        _dialogueBodyLabel.AddThemeColorOverride("font_color", UiThemeFactory.InkDark);
        _dialogueBodyLabel.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0f));
        textCol.AddChild(_dialogueBodyLabel);

        // Extra dynamic content (Moral Choice cards, Ending Epilogues, Archon Solvayne log)
        var extraScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _stageBody.AddChild(extraScroll);

        _extraContentBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _extraContentBox.AddThemeConstantOverride("separation", 10);
        extraScroll.AddChild(_extraContentBox);

        // Footer Controls
        var footer = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        footer.AddThemeConstantOverride("separation", 10);
        _stageBody.AddChild(footer);

        _progressHintLabel = CreateBodyLabel(string.Empty, new Color("#5A4A32"), 13);
        _progressHintLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _progressHintLabel.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0f));
        footer.AddChild(_progressHintLabel);

        _choicesActionRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        _choicesActionRow.AddThemeConstantOverride("separation", 8);
        footer.AddChild(_choicesActionRow);

        _skipButton = new Button
        {
            Text = "Complete Scene",
            CustomMinimumSize = new Vector2(142, 38)
        };
        _skipButton.Pressed += CompleteCurrentLinesImmediately;
        footer.AddChild(_skipButton);

        _continueButton = new Button
        {
            Text = "Next [E / Space]",
            CustomMinimumSize = new Vector2(168, 38)
        };
        _continueButton.Pressed += OnContinueButtonPressed;
        footer.AddChild(_continueButton);

        BuildLiveWorldStoryDialogueUi();
        BuildStorySpotlightOverlayUi();
    }

    private void BuildLiveWorldStoryDialogueUi()
    {
        _storyDialogueHost = new Control
        {
            Name = "StoryDialogueHost",
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop
        };
        _storyDialogueHost.SetAnchorsPreset(LayoutPreset.FullRect);
        _storyDialogueHost.GuiInput += OnStoryHostGuiInput;
        AddChild(_storyDialogueHost);

        _storyDialogueFrame = CreateParchmentPanel(padH: 18, padV: 10);
        _storyDialogueFrame.Name = "StoryDialogueFrame";
        _storyDialogueFrame.AnchorLeft = 0.04f;
        _storyDialogueFrame.AnchorRight = 0.96f;
        _storyDialogueFrame.AnchorTop = 1.0f;
        _storyDialogueFrame.AnchorBottom = 1.0f;
        _storyDialogueFrame.GrowVertical = GrowDirection.Begin;
        _storyDialogueFrame.OffsetTop = -214f;
        _storyDialogueFrame.OffsetBottom = -14f;
        _storyDialogueFrame.MouseFilter = MouseFilterEnum.Stop;
        _storyDialogueFrame.GuiInput += OnStoryHostGuiInput;
        _storyDialogueHost.AddChild(_storyDialogueFrame);

        var frameVBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        frameVBox.AddThemeConstantOverride("separation", 6);
        _storyDialogueFrame.AddChild(frameVBox);

        var headerRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        headerRow.AddThemeConstantOverride("separation", 8);
        frameVBox.AddChild(headerRow);

        _storyBeatTitleLabel = CreateSectionTitle("Story Beat", new Color("#4F3518"), 15);
        _storyBeatTitleLabel.Name = "StoryBeatTitleLabel";
        _storyBeatTitleLabel.AutowrapMode = TextServer.AutowrapMode.Off;
        _storyBeatTitleLabel.ClipText = true;
        _storyBeatTitleLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _storyBeatTitleLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        headerRow.AddChild(_storyBeatTitleLabel);

        _storyLineProgressLabel = CreateBodyLabel("Line 1 / 1", new Color("#5A4A32"), 13);
        _storyLineProgressLabel.Name = "StoryLineProgressLabel";
        _storyLineProgressLabel.AutowrapMode = TextServer.AutowrapMode.Off;
        _storyLineProgressLabel.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        _storyLineProgressLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _storyLineProgressLabel.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0f));
        headerRow.AddChild(_storyLineProgressLabel);

        var contentRow = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        contentRow.AddThemeConstantOverride("separation", 14);
        frameVBox.AddChild(contentRow);

        _storyPortraitFrame = CreateStyledCard(UiThemeFactory.AntiqueGoldMuted, UiThemeFactory.SlateDark, padH: 4, padV: 4, borderWidth: 3);
        _storyPortraitFrame.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        contentRow.AddChild(_storyPortraitFrame);

        _storySpeakerPortrait = new TextureRect
        {
            Name = "StorySpeakerPortrait",
            CustomMinimumSize = new Vector2(112, 112),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        };
        ProceduralSpriteFactory.ApplyNearestFilter(_storySpeakerPortrait);
        _storyPortraitFrame.AddChild(_storySpeakerPortrait);

        var textCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        textCol.AddThemeConstantOverride("separation", 4);
        contentRow.AddChild(textCol);

        _storySpeakerNameLabel = CreateSectionTitle("Kael Vyrn", new Color("#263A59"), 18);
        _storySpeakerNameLabel.Name = "StorySpeakerNameLabel";
        textCol.AddChild(_storySpeakerNameLabel);

        _storyDialogueBodyLabel = new Label
        {
            Name = "StoryDialogueBodyLabel",
            Text = string.Empty,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _storyDialogueBodyLabel.AddThemeFontSizeOverride("font_size", 17);
        _storyDialogueBodyLabel.AddThemeColorOverride("font_color", UiThemeFactory.InkDark);
        _storyDialogueBodyLabel.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0f));
        textCol.AddChild(_storyDialogueBodyLabel);

        var footerRow = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.End
        };
        footerRow.AddThemeConstantOverride("separation", 8);
        textCol.AddChild(footerRow);

        _storySkipButton = new Button
        {
            Name = "BtnStorySkip",
            Text = "Skip",
            CustomMinimumSize = new Vector2(90, 32)
        };
        _storySkipButton.Pressed += CompleteCurrentLinesImmediately;
        footerRow.AddChild(_storySkipButton);

        _storyNextButton = new Button
        {
            Name = "BtnStoryNext",
            Text = "Next [E / Space]",
            CustomMinimumSize = new Vector2(168, 32)
        };
        _storyNextButton.Pressed += OnContinueButtonPressed;
        footerRow.AddChild(_storyNextButton);
    }

    private void BuildStorySpotlightOverlayUi()
    {
        _storySpotlightHost = new Control
        {
            Name = "StorySpotlightOverlay",
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop
        };
        _storySpotlightHost.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_storySpotlightHost);

        var softScrim = new ColorRect
        {
            Name = "StorySpotlightScrim",
            Color = new Color(0.05f, 0.07f, 0.11f, 0.44f),
            MouseFilter = MouseFilterEnum.Stop
        };
        softScrim.SetAnchorsPreset(LayoutPreset.FullRect);
        _storySpotlightHost.AddChild(softScrim);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Pass };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        _storySpotlightHost.AddChild(center);

        PanelContainer outerCard = CreateStyledCard(UiThemeFactory.AntiqueGoldBright, new Color("#121926", 0.96f), padH: 20, padV: 16, borderWidth: 3);
        outerCard.CustomMinimumSize = new Vector2(720, 0);
        center.AddChild(outerCard);

        var cardVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        cardVBox.AddThemeConstantOverride("separation", 12);
        outerCard.AddChild(cardVBox);

        // Celebratory Companion Recruited Banner
        _recruitBanner = CreateStyledCard(UiThemeFactory.AntiqueGoldBright, new Color("#1D2A3F", 0.96f), padH: 14, padV: 12, borderWidth: 2);
        _recruitBanner.Name = "CompanionRecruitedBanner";
        _recruitBanner.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        cardVBox.AddChild(_recruitBanner);

        var recRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        recRow.AddThemeConstantOverride("separation", 14);
        _recruitBanner.AddChild(recRow);

        _recruitHeroPortrait = new TextureRect
        {
            Name = "RecruitHeroPortrait",
            CustomMinimumSize = new Vector2(96, 96),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        ProceduralSpriteFactory.ApplyNearestFilter(_recruitHeroPortrait);
        recRow.AddChild(_recruitHeroPortrait);

        var recCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        recCol.AddThemeConstantOverride("separation", 6);
        recRow.AddChild(recCol);

        recCol.AddChild(CreateSectionTitle("★ COMPANION JOINED THE PARTY!", UiThemeFactory.AntiqueGoldBright, 14));

        _recruitHeroNameLabel = CreateSectionTitle("Companion Name", UiThemeFactory.ParchmentLight, 20);
        _recruitHeroNameLabel.Name = "RecruitHeroNameLabel";
        recCol.AddChild(_recruitHeroNameLabel);

        _recruitBadgesRow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _recruitBadgesRow.AddThemeConstantOverride("h_separation", 8);
        _recruitBadgesRow.AddThemeConstantOverride("v_separation", 6);
        recCol.AddChild(_recruitBadgesRow);

        // Single-Card Mechanic Spotlight (strictly 1 card — zero multi-page tutorial chains)
        _spotlightCard = CreateStyledCard(UiThemeFactory.DraconicAzure, new Color("#162133", 0.96f), padH: 14, padV: 12, borderWidth: 2);
        _spotlightCard.Name = "MechanicSpotlightCard";
        _spotlightCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        cardVBox.AddChild(_spotlightCard);

        var spotVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        spotVBox.AddThemeConstantOverride("separation", 6);
        _spotlightCard.AddChild(spotVBox);

        _spotlightTitleLabel = CreateSectionTitle("Mechanic Spotlight", UiThemeFactory.DraconicAzure, 17);
        _spotlightTitleLabel.Name = "MechanicSpotlightTitleLabel";
        spotVBox.AddChild(_spotlightTitleLabel);

        _spotlightBodyLabel = CreateBodyLabel(string.Empty, UiThemeFactory.ParchmentLight, 14);
        _spotlightBodyLabel.Name = "MechanicSpotlightBodyLabel";
        spotVBox.AddChild(_spotlightBodyLabel);

        _spotlightUnlocksRow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _spotlightUnlocksRow.AddThemeConstantOverride("h_separation", 8);
        _spotlightUnlocksRow.AddThemeConstantOverride("v_separation", 6);
        spotVBox.AddChild(_spotlightUnlocksRow);

        _spotlightObjectiveLabel = CreateBodyLabel(string.Empty, UiThemeFactory.AntiqueGoldBright, 13);
        _spotlightObjectiveLabel.Name = "NextObjectiveLabel";
        cardVBox.AddChild(_spotlightObjectiveLabel);

        var btnRow = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.End
        };
        cardVBox.AddChild(btnRow);

        _spotlightContinueButton = new Button
        {
            Name = "BtnSpotlightContinue",
            Text = "Continue Adventure [E / Space]",
            CustomMinimumSize = new Vector2(240, 40)
        };
        _spotlightContinueButton.Pressed += () =>
        {
            PlayConfirm();
            CloseOverlay();
        };
        btnRow.AddChild(_spotlightContinueButton);
    }

    protected override void OnOverlayOpened(string contextId)
    {
        _activeContextId = contextId.Trim();
        _lines = [];
        _lineIndex = 0;
        _vaultLogText = null;
        _pendingVaultRewardText = null;
        _activeMoralChoice = null;
        _lastMoralResult = null;
        _activeStoryBeat = null;
        _lastStoryBeatResult = null;
        _isLiveWorldStoryMode = false;
        _currentSpeakerId = string.Empty;
        _currentSpeakerExpression = "neutral";
        _shortcutOverlayId = null;
        _shortcutContextId = null;
        _shortcutLabel = null;

        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        ResolveContext(session, _activeContextId);
    }

    protected override void OnOverlayClosing()
    {
        _isLiveWorldStoryMode = false;
        if (_storyDialogueHost is not null && GodotObject.IsInstanceValid(_storyDialogueHost))
        {
            _storyDialogueHost.Visible = false;
        }

        if (_storySpotlightHost is not null && GodotObject.IsInstanceValid(_storySpotlightHost))
        {
            _storySpotlightHost.Visible = false;
        }

        SetShellVisible(true, blockUnderlyingClicks: true);
    }

    protected override Control? GetInitialFocusControl() => _mode switch
    {
        DialogueMode.StoryBeatLines => _storyNextButton,
        DialogueMode.StoryBeatSpotlight => _spotlightContinueButton,
        _ => _continueButton.Visible ? _continueButton : _closeButton
    };

    protected override void RefreshContent()
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        GameState state = session.State;
        _statusLabel.Text = $"Difficulty: {state.DifficultyPreset}  |  {(state.IsNgPlus ? "NG+ Active" : "Playthrough 1")}";
        RenderCurrentMode(session);
    }

    private void ResolveContext(GameSession session, string ctx)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        // 0. Organic Story Beat (accepts both "story_beat:<id>" and bare "<id>")
        string candidateBeatId = ctx.StartsWith("story_beat:", StringComparison.OrdinalIgnoreCase)
            ? ctx["story_beat:".Length..].Trim()
            : ctx;
        if (!string.IsNullOrWhiteSpace(candidateBeatId) &&
            db.StoryBeats.TryGetValue(candidateBeatId, out StoryBeatDefinition? beat))
        {
            _activeStoryBeat = beat;
            _activeTitle = beat.Title;
            _activeKind = "story_beat";
            _lines = beat.DialogueLines;
            _lineIndex = 0;
            _isLiveWorldStoryMode = true;

            if (_lines.Count > 0)
            {
                _mode = DialogueMode.StoryBeatLines;
            }
            else
            {
                RunWithoutAutoRefresh(() => _lastStoryBeatResult = session.CompleteStoryBeat(beat.Id));
                _mode = DialogueMode.StoryBeatSpotlight;
            }

            return;
        }

        // 1. Telegraphed Moral Choice
        if (string.Equals(ctx, "moral_choice", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ctx, "choice_reliquary_seal", StringComparison.OrdinalIgnoreCase) ||
            db.MoralChoices.ContainsKey(ctx))
        {
            string choiceId = db.MoralChoices.ContainsKey(ctx) ? ctx : "choice_reliquary_seal";
            if (db.MoralChoices.TryGetValue(choiceId, out MoralChoiceDefinition? choice))
            {
                _activeMoralChoice = choice;
                _activeTitle = choice.Title ?? "The Stasis Cradle of Veyl";
                _activeKind = "moral_choice";
                _mode = DialogueMode.MoralChoiceSelection;
                return;
            }
        }

        // 2. Ending Summary Screen
        if (string.Equals(ctx, "ending", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ctx, "ending_summary", StringComparison.OrdinalIgnoreCase))
        {
            _activeTitle = "Sunspire Reach — Ending Chronicle";
            _activeKind = "ending";
            _mode = DialogueMode.EndingSummary;
            return;
        }

        // 3. Replay-Rewarded NG+ Antagonist Perspective Vault
        if (string.Equals(ctx, "ng_plus_vault", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ctx, "vault_solvayne_echo_01", StringComparison.OrdinalIgnoreCase) ||
            db.NgPlusVaults.ContainsKey(ctx))
        {
            string vaultId = db.NgPlusVaults.ContainsKey(ctx) ? ctx : "vault_solvayne_echo_01";
            NgPlusVaultResult vaultRes = session.TryAccessNgPlusVault(vaultId);
            _activeTitle = string.IsNullOrWhiteSpace(vaultRes.Title) ? "Archon Solvayne's Echo Vault" : vaultRes.Title;
            _activeKind = "vault";

            if (vaultRes.IsLocked)
            {
                _mode = DialogueMode.NgPlusVaultLocked;
                _vaultLogText = vaultRes.LockedHint ?? vaultRes.Error;
                return;
            }

            _vaultLogText = vaultRes.LogText;
            _lines = vaultRes.Lines;
            _lineIndex = 0;
            _pendingVaultRewardText = vaultRes.IsFirstView && !string.IsNullOrWhiteSpace(vaultRes.RewardItemId)
                ? $"NG+ Vault Reward Claimed: {ResolveItemName(db, vaultRes.RewardItemId)}" +
                  (!string.IsNullOrWhiteSpace(vaultRes.RewardBannerId) ? $" + Banner '{vaultRes.RewardBannerId}'!" : "!")
                : "NG+ Echo Vault Archive Revisited.";
            _mode = DialogueMode.Lines;
            return;
        }

        // 4. Companion Bond Vignette
        if (db.BondVignettes.TryGetValue(ctx, out BondVignetteDefinition? vignette))
        {
            _activeTitle = $"{ResolveActorDisplayName(db, vignette.HeroId)} — \"{vignette.Title}\"";
            _activeKind = "vignette";
            _lines = vignette.Lines;
            _lineIndex = 0;
            _mode = DialogueMode.Lines;
            return;
        }

        // 5. Reactive Campfire Banter
        if (db.CampfireBanter.TryGetValue(ctx, out CampfireBanterDefinition? banter))
        {
            _activeTitle = $"Campfire Banter — \"{banter.Title ?? banter.Id}\"";
            _activeKind = "banter";
            _lines = banter.Lines;
            _lineIndex = 0;
            _mode = DialogueMode.Lines;
            return;
        }

        // 6. Task-Based Mentors in the World (speaking unlocks them!)
        if (db.Mentors.TryGetValue(ctx, out MentorDefinition? mentor))
        {
            bool newlyUnlocked = MentorEngine.UnlockMentor(state, db, mentor.Id);
            if (newlyUnlocked)
            {
                session.NotifyStateChanged();
                session.ShowToast($"Mentor Unlocked: {mentor.Name} ({mentor.RoleTitle})!");
            }

            _activeTitle = $"{mentor.Name} — {mentor.RoleTitle}";
            _activeKind = "npc";
            _shortcutOverlayId = "codex_mentor";
            _shortcutContextId = "mentors";
            _shortcutLabel = "Open Mentors Desk";
            _lines =
            [
                new DialogueLine
                {
                    Speaker = mentor.Id,
                    Text = $"{mentor.Description} Apprentice under my creed '{mentor.CreedName ?? mentor.CreedId}' ({mentor.CreedDescription}) anytime from Camp or the Mentors menu — 0 Zenny!"
                },
                new DialogueLine
                {
                    Speaker = "hero_kael",
                    Text = $"We'll put your lessons to work, {mentor.Name.Split(' ')[0]}. Complete party feats unlock your skills straight into our open Skill Codex."
                }
            ];
            _lineIndex = 0;
            _mode = DialogueMode.Lines;
            return;
        }

        // 7. World NPCs
        if (db.Npcs.TryGetValue(ctx, out NpcDefinition? npc))
        {
            _activeTitle = $"{npc.Name} — {npc.Role}";
            _activeKind = "npc";
            if (string.Equals(npc.Id, "npc_kipp_barter", StringComparison.Ordinal))
            {
                _shortcutOverlayId = "fishing";
                _shortcutContextId = "barter";
                _shortcutLabel = "Open Kipp's Barter";
                _lines =
                [
                    new DialogueLine
                    {
                        Speaker = npc.Id,
                        Text = "Gulp-glint! Bring me Alder Bend fish and I'll trade Barter Points for lures, carbon rods, and accessories — plus stamp your 6-Box Angler Card!"
                    }
                ];
            }
            else
            {
                _shortcutOverlayId = "haven";
                _shortcutContextId = "plot_respec_shrine";
                _shortcutLabel = "Open Respec Shrine";
                _lines =
                [
                    new DialogueLine
                    {
                        Speaker = npc.Id,
                        Text = "Welcome to Hearthward's Archive. Rest at our Sanctuary to clear KO Exhaustion, test combos on the Tactics Golem, or recalibrate Mentor growth once Tier 2 is raised!"
                    }
                ];
            }
            _lineIndex = 0;
            _mode = DialogueMode.Lines;
            return;
        }

        // 8. Haven Residents
        if (db.HavenResidents.TryGetValue(ctx, out HavenResidentDefinition? resident))
        {
            _activeTitle = $"{resident.Name} — Hearthward Haven";
            _activeKind = "npc";
            _shortcutOverlayId = "haven";
            _shortcutContextId = resident.SpecialtyPlotId;
            _shortcutLabel = "Open Haven Ledger";
            _lines =
            [
                new DialogueLine
                {
                    Speaker = resident.Id,
                    Text = $"Glad to lend a hand in Hearthward Haven! Reassign me freely anytime at the Haven Ledger — my specialty perk: {resident.PerkDescription}"
                }
            ];
            _lineIndex = 0;
            _mode = DialogueMode.Lines;
            return;
        }

        // 9. Fallback custom lore / message string
        _activeTitle = "Sunspire Reach Chronicle";
        _activeKind = "npc";
        _lines =
        [
            new DialogueLine
            {
                Speaker = "hero_kael",
                Text = string.IsNullOrWhiteSpace(ctx)
                    ? "The breeze over Sunspire Reach smells like pine and rain. Let's keep moving."
                    : ctx
            }
        ];
        _lineIndex = 0;
        _mode = DialogueMode.Lines;
    }

    private void RenderCurrentMode(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        bool isStoryLines = _mode == DialogueMode.StoryBeatLines;
        bool isStorySpotlight = _mode == DialogueMode.StoryBeatSpotlight;
        _isLiveWorldStoryMode = isStoryLines || isStorySpotlight;

        SetShellVisible(!_isLiveWorldStoryMode, blockUnderlyingClicks: true);
        _storyDialogueHost.Visible = isStoryLines;
        _storySpotlightHost.Visible = isStorySpotlight;

        if (isStoryLines)
        {
            RenderStoryBeatLinesMode(db);
            return;
        }

        if (isStorySpotlight)
        {
            RenderStoryBeatSpotlightMode(session);
            return;
        }

        ClearChildren(_extraContentBox);
        ClearChildren(_choicesActionRow);

        _sceneTitleLabel.Text = _activeTitle;

        switch (_mode)
        {
            case DialogueMode.Lines:
                RenderLinesMode(db);
                break;
            case DialogueMode.MoralChoiceSelection:
                RenderMoralChoiceMode(session);
                break;
            case DialogueMode.EndingSummary:
                RenderEndingSummaryMode(session);
                break;
            case DialogueMode.NgPlusVaultLocked:
                RenderNgPlusVaultLockedMode(db, state);
                break;
            case DialogueMode.RewardComplete:
                RenderRewardCompleteMode(db);
                break;
        }
    }

    private void RenderStoryBeatLinesMode(BalanceDatabase db)
    {
        DialogueLine current = _lines.Count > 0 && _lineIndex < _lines.Count
            ? _lines[_lineIndex]
            : new DialogueLine { Speaker = "hero_kael", Text = "..." };

        string speakerId = current.Speaker ?? "hero_kael";
        string expr = ResolveLineExpression(current);
        _currentSpeakerId = speakerId;
        _currentSpeakerExpression = expr;

        _storyBeatTitleLabel.Text = _activeTitle;
        _storySpeakerPortrait.Texture = ProceduralSpriteFactory.GetPortraitCard(speakerId, db, expr);
        _storyPortraitFrame.AddThemeStyleboxOverride(
            "panel",
            CreateStyledCardStyle(GetExpressionBorderColor(expr), UiThemeFactory.SlateDark, padH: 4, padV: 4, borderWidth: 3));
        _storySpeakerNameLabel.Text = ResolveActorDisplayName(db, speakerId);
        _storyDialogueBodyLabel.Text = current.Text;

        int total = Math.Max(1, _lines.Count);
        int currentNum = Math.Min(_lineIndex + 1, total);
        bool isLast = _lineIndex >= Math.Max(0, _lines.Count - 1);
        _storyLineProgressLabel.Text = $"Line {currentNum} / {total}";
        _storySkipButton.Visible = _lines.Count > 1 && !isLast;
        _storyNextButton.Text = isLast ? "Finish [E / Space]" : "Next [E / Space]";
    }

    private void RenderStoryBeatSpotlightMode(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;
        StoryBeatDefinition? beat = _activeStoryBeat;
        if (beat is null)
        {
            CloseOverlay();
            return;
        }

        // Companion Recruited Banner
        HeroDefinition? heroDef = null;
        bool hasRecruit = !string.IsNullOrWhiteSpace(beat.RecruitHeroId) &&
                          db.Heroes.TryGetValue(beat.RecruitHeroId, out heroDef);
        _recruitBanner.Visible = hasRecruit;
        if (hasRecruit && heroDef is not null)
        {
            _recruitHeroPortrait.Texture = ProceduralSpriteFactory.GetPortraitCard(heroDef, "happy");
            HeroRuntimeState? runtimeHero = state.Party.GetHero(heroDef.Id);
            int heroLevel = _lastStoryBeatResult?.RecruitedHero?.Level ?? runtimeHero?.Level ?? 10;
            string lineageOrArchetype = !string.IsNullOrWhiteSpace(heroDef.Lineage)
                ? heroDef.Lineage
                : heroDef.Archetype;
            _recruitHeroNameLabel.Text = $"{heroDef.Name} ({lineageOrArchetype}) — Lv {heroLevel}";

            ClearChildren(_recruitBadgesRow);

            string elemText = heroDef.FixedElements.Count > 0
                ? string.Join(" / ", heroDef.FixedElements)
                : "Physical";
            Color elemColor = heroDef.FixedElements.Count > 0
                ? UiThemeFactory.GetElementColor(heroDef.FixedElements[0])
                : UiThemeFactory.AntiqueGold;
            PanelContainer elemBadge = CreateBadge(elemText, elemColor, 12);
            elemBadge.Name = "RecruitHeroElementBadge";
            _recruitBadgesRow.AddChild(elemBadge);

            PanelContainer verbBadge = CreateBadge($"Field Verb: {heroDef.FieldVerbName}", UiThemeFactory.DraconicAzure, 12);
            verbBadge.Name = "RecruitHeroVerbBadge";
            _recruitBadgesRow.AddChild(verbBadge);

            int slot = _lastStoryBeatResult?.RecruitedHero?.AssignedSlotIndex ?? state.Party.GetHeroSlotIndex(heroDef.Id);
            if (slot >= 0)
            {
                string slotLabel = slot >= PartyState.SlotsPerRow
                    ? $"Back Row • Reserve Slot {slot - PartyState.SlotsPerRow + 1}"
                    : $"Front Row • Slot {slot + 1}";
                PanelContainer slotBadge = CreateBadge(
                    slotLabel,
                    slot >= PartyState.SlotsPerRow ? new Color("#B07DFF") : UiThemeFactory.HpGreen,
                    12);
                slotBadge.Name = "RecruitHeroSlotBadge";
                _recruitBadgesRow.AddChild(slotBadge);
            }
        }

        // Single-Card Mechanic Spotlight
        bool hasSpotlight = !string.IsNullOrWhiteSpace(beat.MechanicSpotlightTitle);
        _spotlightCard.Visible = hasSpotlight;
        if (hasSpotlight)
        {
            _spotlightTitleLabel.Text = beat.MechanicSpotlightTitle ?? string.Empty;
            _spotlightBodyLabel.Text = beat.MechanicSpotlightBody ?? string.Empty;

            ClearChildren(_spotlightUnlocksRow);
            IReadOnlyList<string> zones = _lastStoryBeatResult is { NewlyUnlockedZoneIds.Count: > 0 }
                ? _lastStoryBeatResult.NewlyUnlockedZoneIds
                : beat.UnlocksZoneIds;
            for (int i = 0; i < zones.Count; i++)
            {
                string zName = db.Zones.TryGetValue(zones[i], out ZoneDefinition? z) ? z.Name : zones[i];
                _spotlightUnlocksRow.AddChild(CreateBadge($"Zone Unlocked: {zName}", UiThemeFactory.HpGreen, 12));
            }

            IReadOnlyList<string> aspects = _lastStoryBeatResult is { NewlyUnlockedAspectIds.Count: > 0 }
                ? _lastStoryBeatResult.NewlyUnlockedAspectIds
                : beat.UnlocksAspectIds;
            for (int i = 0; i < aspects.Count; i++)
            {
                _spotlightUnlocksRow.AddChild(CreateBadge($"Aspect: {ResolveItemName(db, aspects[i])}", UiThemeFactory.DraconicAzure, 12));
            }

            IReadOnlyList<string> mentors = _lastStoryBeatResult is { NewlyUnlockedMentorIds.Count: > 0 }
                ? _lastStoryBeatResult.NewlyUnlockedMentorIds
                : beat.UnlocksMentorIds;
            for (int i = 0; i < mentors.Count; i++)
            {
                string mName = db.Mentors.TryGetValue(mentors[i], out MentorDefinition? m) ? m.Name : mentors[i];
                _spotlightUnlocksRow.AddChild(CreateBadge($"Mentor: {mName}", UiThemeFactory.AntiqueGoldBright, 12));
            }
        }

        _spotlightObjectiveLabel.Text = !string.IsNullOrWhiteSpace(beat.NextObjectiveText)
            ? $"Next Objective: {beat.NextObjectiveText}"
            : string.Empty;
        _spotlightObjectiveLabel.Visible = !string.IsNullOrWhiteSpace(_spotlightObjectiveLabel.Text);
    }

    private string ResolveLineExpression(DialogueLine line)
    {
        if (!string.IsNullOrWhiteSpace(line.Expression) &&
            !string.Equals(line.Expression, "neutral", StringComparison.OrdinalIgnoreCase))
        {
            return line.Expression.Trim().ToLowerInvariant();
        }

        return _activeKind == "vignette" && _lineIndex == _lines.Count - 1 ? "happy" : "neutral";
    }

    private static Color GetExpressionBorderColor(string expression) => expression switch
    {
        "happy" => UiThemeFactory.AntiqueGoldBright,
        "determined" => new Color("#E87A48"),
        "surprised" => UiThemeFactory.DraconicAzure,
        "damaged" => UiThemeFactory.StrainFeral,
        _ => UiThemeFactory.AntiqueGoldMuted
    };

    private static StyleBoxFlat CreateStyledCardStyle(Color borderColor, Color bgColor, int padH, int padV, int borderWidth) => new()
    {
        BgColor = bgColor,
        BorderColor = borderColor,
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
        ContentMarginBottom = padV
    };

    private void RenderLinesMode(BalanceDatabase db)
    {
        _speakerRow.Visible = true;
        _continueButton.Visible = true;
        _skipButton.Visible = _lines.Count > 1 && _lineIndex < _lines.Count - 1;

        DialogueLine current = _lines.Count > 0 && _lineIndex < _lines.Count
            ? _lines[_lineIndex]
            : new DialogueLine { Speaker = "hero_kael", Text = "..." };

        string speakerId = current.Speaker ?? "hero_kael";
        string expr = ResolveLineExpression(current);
        _currentSpeakerId = speakerId;
        _currentSpeakerExpression = expr;
        _speakerPortrait.Texture = ProceduralSpriteFactory.GetPortraitCard(speakerId, db, expr);
        _speakerNameLabel.Text = ResolveActorDisplayName(db, speakerId);
        _dialogueBodyLabel.Text = current.Text;

        if (!string.IsNullOrWhiteSpace(_vaultLogText))
        {
            PanelContainer logBox = CreateStyledCard(new Color("#9B6BFF"), UiThemeFactory.SlateDark, padH: 12, padV: 10);
            logBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var logV = new VBoxContainer();
            logV.AddThemeConstantOverride("separation", 4);
            logBox.AddChild(logV);
            logV.AddChild(CreateSectionTitle("PRECURSOR ECHO RECORD — ARCHON SOLVAYNE", new Color("#D4B8FF"), 14));
            logV.AddChild(CreateBodyLabel(_vaultLogText, UiThemeFactory.ParchmentLight, 13));
            _extraContentBox.AddChild(logBox);
        }

        if (!string.IsNullOrWhiteSpace(_shortcutOverlayId) && !string.IsNullOrWhiteSpace(_shortcutLabel))
        {
            string targetOverlay = _shortcutOverlayId;
            string targetCtx = _shortcutContextId ?? string.Empty;
            var scBtn = new Button
            {
                Text = _shortcutLabel,
                CustomMinimumSize = new Vector2(150, 38)
            };
            scBtn.Pressed += () =>
            {
                PlayConfirm();
                CloseOverlay();
                GameSession.Instance?.RequestOverlay(targetOverlay, targetCtx);
            };
            _choicesActionRow.AddChild(scBtn);
        }

        bool isLast = _lineIndex >= Math.Max(0, _lines.Count - 1);
        _progressHintLabel.Text = $"Line {Math.Min(_lineIndex + 1, Math.Max(1, _lines.Count))} / {Math.Max(1, _lines.Count)}";
        _continueButton.Text = isLast
            ? (_activeKind == "moral_reaction" ? "View Ending Summary ->" : "Finish [E / Space]")
            : "Next [E / Space]";
    }

    private void RenderMoralChoiceMode(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;
        MoralChoiceDefinition choice = _activeMoralChoice!;

        _speakerRow.Visible = true;
        _continueButton.Visible = false;
        _skipButton.Visible = false;

        _speakerPortrait.Texture = ProceduralSpriteFactory.GetPortraitCard("hero_kael", db, "determined");
        _speakerNameLabel.Text = "Telegraphed Moral Crossroads — Zero Blind Lockouts";
        _dialogueBodyLabel.Text = choice.Prompt ?? choice.Description ?? string.Empty;

        string? priorOpt = state.WorldSlice.MoralChoicesByNode.TryGetValue(choice.Id, out string? existing) ? existing : null;
        bool bondClaimed = state.WorldSlice.ClaimedMoralChoiceBondNodeIds.Contains(choice.Id);
        bool rewardClaimed = state.WorldSlice.ClaimedMoralChoiceRewardsByNode.TryGetValue(choice.Id, out string? claimedRewardId);

        var cardsRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        cardsRow.AddThemeConstantOverride("separation", 12);
        _extraContentBox.AddChild(cardsRow);

        Button? firstOptBtn = null;
        for (int i = 0; i < choice.Options.Count; i++)
        {
            MoralChoiceOptionDefinition opt = choice.Options[i];
            bool isDefiance = string.Equals(opt.EndingFlag, "ending_flag_defiance", StringComparison.Ordinal);
            Color accent = isDefiance ? new Color("#E87A48") : UiThemeFactory.DraconicAzure;
            string endingTitle = isDefiance
                ? "Ending Path: Unbound Dawn — Mortal Freedom"
                : "Ending Path: Living Archive — Measured Stewardship";
            List<string> recruitedAffirming = opt.AffirmingHeroIds
                .Where(state.Party.HasHero)
                .Select(id => ResolveActorDisplayName(db, id).Split(' ')[0])
                .ToList();
            string affirming = recruitedAffirming.Count > 0
                ? string.Join(", ", recruitedAffirming)
                : "None currently recruited";
            string rewardName = !string.IsNullOrWhiteSpace(opt.RewardItemId) ? ResolveItemName(db, opt.RewardItemId) : "None";
            bool alreadyChosen = string.Equals(priorOpt, opt.Id, StringComparison.Ordinal);

            PanelContainer optCard = CreateStyledCard(accent, UiThemeFactory.SlateDark, padH: 14, padV: 12);
            optCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            cardsRow.AddChild(optCard);

            var v = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            v.AddThemeConstantOverride("separation", 6);
            optCard.AddChild(v);

            v.AddChild(CreateSectionTitle(opt.Label, accent.Lightened(0.2f), 16));
            v.AddChild(CreateBadge(endingTitle, accent, 12));
            v.AddChild(CreateBodyLabel(opt.Description ?? string.Empty, UiThemeFactory.ParchmentLight, 13));
            string bondLine = bondClaimed
                ? $"Affirming Companions: {affirming} (Bond XP already claimed this playthrough)"
                : $"Affirming Companions (+5 Bond XP): {affirming}";
            string relicLine = rewardClaimed && !string.IsNullOrWhiteSpace(claimedRewardId)
                ? $"Relic Reward: {rewardName} (Already claimed {ResolveItemName(db, claimedRewardId)} this playthrough)  |  Ending Flag: {opt.EndingFlag}"
                : $"Relic Reward: {rewardName}  |  Ending Flag: {opt.EndingFlag}";
            v.AddChild(CreateBodyLabel(bondLine, UiThemeFactory.AntiqueGoldBright, 12));
            v.AddChild(CreateBodyLabel(relicLine, UiThemeFactory.HpGreen, 12));

            string capturedChoiceId = choice.Id;
            string capturedOptionId = opt.Id;
            string buttonText = alreadyChosen
                ? "✓ Chosen — View Reaction & Ending"
                : priorOpt is not null
                    ? $"Switch Ending Path: {opt.Label} (Ending Flag Only)"
                    : $"Choose: {opt.Label}";
            var chooseBtn = new Button
            {
                Text = buttonText,
                CustomMinimumSize = new Vector2(0, 40)
            };
            chooseBtn.Pressed += () => SelectMoralOption(session, capturedChoiceId, capturedOptionId);
            v.AddChild(chooseBtn);
            firstOptBtn ??= chooseBtn;
        }

        _progressHintLabel.Text = priorOpt is not null
            ? "Decision recorded for this playthrough. Relic & Bond XP are granted once per playthrough (reset via F1 or NG+)."
            : "Both options clearly telegraph their Ending Path, companion affirmations, and relic reward.";
        if (firstOptBtn is not null)
        {
            RequestInitialFocus(firstOptBtn);
        }
    }

    private void RenderEndingSummaryMode(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;
        EndingSummary summary = session.EvaluateEndingSummary();

        _speakerRow.Visible = false;
        _continueButton.Visible = false;
        _skipButton.Visible = false;

        PanelContainer headerBanner = CreateStyledCard(UiThemeFactory.AntiqueGoldBright, UiThemeFactory.SlateDark, padH: 16, padV: 12);
        headerBanner.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _extraContentBox.AddChild(headerBanner);

        var hv = new VBoxContainer();
        hv.AddThemeConstantOverride("separation", 5);
        headerBanner.AddChild(hv);

        hv.AddChild(CreateSectionTitle($"★ {summary.PrimaryEndingTitle} ({summary.PrimaryEndingId})", UiThemeFactory.AntiqueGoldBright, 20));
        string primaryProse = summary.PrimaryEndingId switch
        {
            "ending_unbound_dawn" =>
                "With the Stasis Cradle shattered, the twelve slumbering voices rise into warm Sunspire air. Kael and his found family step back into the daylight proving mortals need no Archon's glass cage to survive the Dragon-Heart.",
            "ending_living_archive" =>
                "Severed from Archon Solvayne's control lattice, the Reliquary's preserved memories flow cleanly into Hearthward Haven's living archive—honoring the past without surrendering mortal tomorrow.",
            _ =>
                "The Stasis Cradle of Veyl still awaits your judgment inside the Inner Sanctum of the Sunken Reliquary."
        };
        hv.AddChild(CreateBodyLabel(primaryProse, UiThemeFactory.ParchmentLight, 14));

        // Multi-Romance & Torin Sworn-Brotherhood Epilogue Cards
        var epilogueRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        epilogueRow.AddThemeConstantOverride("separation", 10);
        _extraContentBox.AddChild(epilogueRow);

        // Romance Epilogue
        PanelContainer romCard = CreateStyledCard(new Color("#F288B4"), UiThemeFactory.SlateDark, padH: 12, padV: 10);
        romCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        epilogueRow.AddChild(romCard);
        var rv = new VBoxContainer();
        rv.AddThemeConstantOverride("separation", 4);
        romCard.AddChild(rv);

        string romNames = summary.HarmoniousRomanceRank2HeroIds.Count > 0
            ? string.Join(", ", summary.HarmoniousRomanceRank2HeroIds.Select(id => ResolveActorDisplayName(db, id).Split(' ')[0]))
            : "None at Rank 2+ yet";
        rv.AddChild(CreateSectionTitle(
            summary.IsHarmoniousMultiRomanceEnding ? "♥ Harmonious Found-Family Romance Epilogue" : "Companion Hearts Epilogue",
            new Color("#F78FB3"),
            15));
        rv.AddChild(CreateBodyLabel(
            summary.IsHarmoniousMultiRomanceEnding
                ? $"Rank 2+ Harmonious Bonds: {romNames}. Around the Alderbrook embers, zero rivalry divides the hearth—every partner shares Kael's fire openly and fiercely as Sunspire Reach dawns."
                : $"Rank 2+ Romance Bonds: {romNames}. Share campfire vignettes, favorite meals, and Kith Arts to deepen harmonious multi-partner bonds with zero lockouts!",
            UiThemeFactory.ParchmentLight,
            12));

        // Torin Bro-Bond & Haven Epilogue
        PanelContainer broCard = CreateStyledCard(UiThemeFactory.AntiqueGold, UiThemeFactory.SlateDark, padH: 12, padV: 10);
        broCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        epilogueRow.AddChild(broCard);
        var bv = new VBoxContainer();
        bv.AddThemeConstantOverride("separation", 4);
        broCard.AddChild(bv);

        bv.AddChild(CreateSectionTitle("★ Sworn Brotherhood & Hearthward Haven", UiThemeFactory.AntiqueGoldBright, 15));
        bv.AddChild(CreateBodyLabel(
            summary.IsTorinSwornBrotherEnding
                ? "Torin Varro (Rank 2+ Sworn Brother): Haven's courier route carried his carved finch home to Mina at Amberhearth—and Kael already has his best-man coat reserved!"
                : "Torin Varro: Still whittling his river-stone finch for Mina at Amberhearth; reach Bond Rank 2 to seal his Sworn Brotherhood epilogue.",
            UiThemeFactory.ParchmentLight,
            12));
        bv.AddChild(CreateBodyLabel(
            $"Hearthward Haven: {summary.HavenPlotsAtTier2}/4 Plots Tier 2  |  Difficulty: {state.DifficultyPreset}{(summary.IsIronbound ? " (IRONBOUND!)" : string.Empty)}  |  Flags: {string.Join(", ", summary.EndingFlags)}",
            UiThemeFactory.DraconicAzure,
            12));

        if (_lastMoralResult is { AffirmingBondAwards.Count: > 0 })
        {
            string bondGains = string.Join(
                ", ",
                _lastMoralResult.AffirmingBondAwards.Select(a => $"{ResolveActorDisplayName(db, a.HeroId).Split(' ')[0]} (+{a.XpApplied} Bond XP)"));
            bv.AddChild(CreateBodyLabel($"Moral Affirmation Bonds: {bondGains}", UiThemeFactory.HpGreen, 12));
        }

        // Launch Replay-Rewarded NG+ Button!
        var ngPlusBtn = new Button
        {
            Text = "★ Launch Replay-Rewarded New Game+ (Unseals Solvayne Vault!)",
            CustomMinimumSize = new Vector2(390, 42)
        };
        ngPlusBtn.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayVictoryFanfare();
            CloseOverlay();
            session.StartNewGamePlusFromCurrent();
        };
        _choicesActionRow.AddChild(ngPlusBtn);

        var keepPlayingBtn = new Button
        {
            Text = "Continue Exploring",
            CustomMinimumSize = new Vector2(160, 42)
        };
        keepPlayingBtn.Pressed += () =>
        {
            PlayConfirm();
            CloseOverlay();
        };
        _choicesActionRow.AddChild(keepPlayingBtn);

        _progressHintLabel.Text = "New Game+ carries over Aspects, Skill Codex, Mentors, Hero Levels/Gear, Fishing & Bonds while unsealing Archon Solvayne's Echo Vault!";
        RequestInitialFocus(ngPlusBtn);
    }

    private void RenderNgPlusVaultLockedMode(BalanceDatabase db, GameState state)
    {
        _speakerRow.Visible = true;
        _continueButton.Visible = false;
        _skipButton.Visible = false;

        _speakerPortrait.Texture = ProceduralSpriteFactory.GetPortraitCard("archon_solvayne", db, "neutral");
        _speakerNameLabel.Text = "🔒 SEALED BY RESONANCE ECHO (Playthrough 1)";
        _dialogueBodyLabel.Text =
            _vaultLogText ?? "Sealed by Resonance Echo — unlocks on New Game+ (or via F1 Playtest Flag) to reveal Archon Solvayne's private memory log.";

        PanelContainer infoCard = CreateStyledCard(new Color("#9B6BFF"), UiThemeFactory.SlateDark, padH: 12, padV: 10);
        infoCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        infoCard.AddChild(CreateBodyLabel(
            $"Current Status: Playthrough 1 (NG+ Unlocked: {state.IsNgPlus || state.WorldSlice.NgPlusVaultUnlocked}).\n" +
            "Complete the Stasis Cradle Moral Choice and launch Replay-Rewarded New Game+ (or toggle NG+ in the F1 Playtest Overlay) to unseal Archon Solvayne's private memory log and claim Solvayne's Glass Prism (acc_solvayne_prism)!",
            UiThemeFactory.ParchmentLight,
            13));
        _extraContentBox.AddChild(infoCard);

        var okBtn = new Button
        {
            Text = "Step Back [Esc / B]",
            CustomMinimumSize = new Vector2(170, 38)
        };
        okBtn.Pressed += () =>
        {
            PlayCancel();
            CloseOverlay();
        };
        _choicesActionRow.AddChild(okBtn);
        _progressHintLabel.Text = "Replay-Rewarded NG+ Antagonist Perspective Vault (vault_solvayne_echo_01).";
        RequestInitialFocus(okBtn);
    }

    private void RenderRewardCompleteMode(BalanceDatabase db)
    {
        _speakerRow.Visible = true;
        _continueButton.Visible = false;
        _skipButton.Visible = false;

        if (_lines.Count > 0)
        {
            string speaker = _lines[^1].Speaker ?? "hero_kael";
            _speakerPortrait.Texture = ProceduralSpriteFactory.GetPortraitCard(speaker, db, "happy");
            _speakerNameLabel.Text = ResolveActorDisplayName(db, speaker);
        }

        _dialogueBodyLabel.Text = _pendingVaultRewardText ?? "Scene completed!";

        var closeBtn = new Button
        {
            Text = "Continue [E / Esc]",
            CustomMinimumSize = new Vector2(160, 38)
        };
        closeBtn.Pressed += () =>
        {
            PlayConfirm();
            CloseOverlay();
        };
        _choicesActionRow.AddChild(closeBtn);
        _progressHintLabel.Text = "Progress recorded cleanly.";
        RequestInitialFocus(closeBtn);
    }

    private void OnStageCardGuiInput(InputEvent @event)
    {
        if (_mode == DialogueMode.Lines &&
            @event is InputEventMouseButton mb &&
            mb.Pressed &&
            mb.ButtonIndex == MouseButton.Left)
        {
            _stageCard.AcceptEvent();
            AdvanceLine();
        }
    }

    private void OnStoryHostGuiInput(InputEvent @event)
    {
        if (_mode == DialogueMode.StoryBeatLines &&
            @event is InputEventMouseButton mb &&
            mb.Pressed &&
            mb.ButtonIndex == MouseButton.Left)
        {
            GetViewport()?.SetInputAsHandled();
            AdvanceLine();
        }
    }

    private void SelectMoralOption(GameSession session, string choiceId, string optionId)
    {
        MoralChoiceResult res = null!;
        RunWithoutAutoRefresh(() => res = session.SelectMoralChoice(choiceId, optionId));
        if (!res.Success)
        {
            PlayCancel();
            session.ShowToast(res.Error ?? "Could not record moral choice.");
            return;
        }

        ProceduralAudioEngine.Instance?.PlayVictoryFanfare();
        _lastMoralResult = res;
        string rewardNote = !string.IsNullOrWhiteSpace(res.RewardItemId)
            ? $" Relic: {ResolveItemName(session.Db, res.RewardItemId)}."
            : string.Empty;
        session.ShowToast($"Moral Choice Recorded -> {res.EndingSummary.PrimaryEndingTitle}.{rewardNote}");

        _activeKind = "moral_reaction";
        _lines = res.ReactionLines;
        _lineIndex = 0;
        _mode = _lines.Count > 0 ? DialogueMode.Lines : DialogueMode.EndingSummary;
        RenderCurrentMode(session);
        RequestInitialFocus(_continueButton.Visible ? _continueButton : _closeButton);
    }

    private void OnContinueButtonPressed()
    {
        AdvanceLine();
    }

    private void AdvanceLine()
    {
        if (!TryGetSession(out GameSession session))
        {
            CloseOverlay();
            return;
        }

        if (_lineIndex < _lines.Count - 1)
        {
            PlayMove();
            _lineIndex++;
            RenderCurrentMode(session);
            return;
        }

        FinalizeLines(session);
    }

    private void CompleteCurrentLinesImmediately()
    {
        if (!TryGetSession(out GameSession session))
        {
            CloseOverlay();
            return;
        }

        _lineIndex = Math.Max(0, _lines.Count - 1);
        FinalizeLines(session);
    }

    private void FinalizeLines(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        if (_activeKind == "story_beat" && _activeStoryBeat is not null)
        {
            RunWithoutAutoRefresh(() => _lastStoryBeatResult = session.CompleteStoryBeat(_activeStoryBeat.Id));
            bool hasRecruit = !string.IsNullOrWhiteSpace(_activeStoryBeat.RecruitHeroId);
            bool hasSpotlight = !string.IsNullOrWhiteSpace(_activeStoryBeat.MechanicSpotlightTitle);

            if (hasRecruit)
            {
                ProceduralAudioEngine.Instance?.PlayVictoryFanfare();
            }
            else
            {
                PlayConfirm();
            }

            if (hasRecruit || hasSpotlight)
            {
                _mode = DialogueMode.StoryBeatSpotlight;
                RenderCurrentMode(session);
                RequestInitialFocus(_spotlightContinueButton);
                return;
            }

            CloseOverlay();
            return;
        }

        if (_activeKind == "vignette")
        {
            VignetteResult res = null!;
            RunWithoutAutoRefresh(() => res = session.CompleteBondVignette(_activeContextId));
            if (res.Success && !res.AlreadySeen && res.BondAward is not null)
            {
                ProceduralAudioEngine.Instance?.PlayVictoryFanfare();
                string rankNote = res.BondAward.RankedUp ? $" ★ RANK UP -> Bond Rank {res.BondAward.NewBondRank}!" : string.Empty;
                string summaryText =
                    $"Completed \"{res.Title}\" with {ResolveActorDisplayName(db, res.HeroId)}!\n" +
                    $"+{res.BondAward.XpApplied} Bond XP (Total: {res.BondAward.NewAffinityScore}, Rank {res.BondAward.NewBondRank}){rankNote}";
                session.ShowToast(summaryText.Replace('\n', ' '));
                _pendingVaultRewardText = summaryText;
                _mode = DialogueMode.RewardComplete;
                RenderCurrentMode(session);
                return;
            }

            PlayConfirm();
            CloseOverlay();
            return;
        }

        if (_activeKind == "banter")
        {
            CampfireBanterResult res = BondEngine.TriggerCampfireBanter(state, db, _activeContextId);
            if (res.Success && !res.AlreadyTriggered && res.BondAwards.Count > 0)
            {
                PlayConfirm();
                RunWithoutAutoRefresh(() => session.NotifyStateChanged());
                string names = string.Join(", ", res.BondAwards.Select(a => ResolveActorDisplayName(db, a.HeroId).Split(' ')[0]));
                session.ShowToast($"Campfire Banter complete! +5 Bond XP to {names}.");
            }
            else
            {
                PlayConfirm();
            }

            CloseOverlay();
            return;
        }

        if (_activeKind == "moral_reaction")
        {
            PlayConfirm();
            _activeTitle = "Sunspire Reach — Ending Chronicle";
            _mode = DialogueMode.EndingSummary;
            RenderCurrentMode(session);
            return;
        }

        if (_activeKind == "vault")
        {
            ProceduralAudioEngine.Instance?.PlayVictoryFanfare();
            if (!string.IsNullOrWhiteSpace(_pendingVaultRewardText))
            {
                session.ShowToast(_pendingVaultRewardText);
                _mode = DialogueMode.RewardComplete;
                RenderCurrentMode(session);
                return;
            }

            CloseOverlay();
            return;
        }

        PlayConfirm();
        CloseOverlay();
    }
}
