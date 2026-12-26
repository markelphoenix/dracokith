using Dracokith.App;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// Progressive 3-Slot Modular Dragon Aspect Loom Modal (F15):
/// Slot 1 Chassis (<c>Whelp</c> / <c>Vanguard</c> / <c>Bond</c> + Ally-Resonance Hybrids) x
/// Slot 2 Affinity (<c>Ember</c> / <c>Gale</c> / <c>Tide</c> / <c>Stone</c>) x
/// Slot 3 Catalyst (<c>Invert</c> / <c>Ascend</c> / <c>Anchor</c>) with pooled slot controls
/// (zero focus-dropping <c>QueueFree()</c> rebuilds), strict recruited living Front-Row Bond
/// partner filtering, <c>LivingFront &gt;= 2</c> guard, clean unlocked vs. discovery-gated separation,
/// live <see cref="AspectLoomEngine.PreviewSplice"/> stat/AP/Strain/element/skill preview, and
/// 64x64 procedural Dragon sprite preview.
/// </summary>
public partial class AspectLoomModalController : Control
{
    private sealed class PooledSkillCard
    {
        public PanelContainer Card { get; init; } = null!;
        public Label TitleLabel { get; init; } = null!;
        public Label DescLabel { get; init; } = null!;
    }

    private static readonly string[] CanonicalChassisOrder = ["chassis_whelp", "chassis_vanguard", "chassis_bond"];
    private static readonly string[] CanonicalAffinityOrder = ["affinity_ember", "affinity_gale", "affinity_tide", "affinity_stone"];
    private static readonly string[] CanonicalCatalystOrder = ["catalyst_invert", "catalyst_ascend", "catalyst_anchor"];
    private static readonly string[] CanonicalPartnerOrder = ["hero_lyra", "hero_torin", "hero_brenna", "hero_juno", "hero_nyssa"];

    [Signal]
    public delegate void SpliceConfirmedEventHandler(
        string chassisId,
        string affinityId,
        string catalystId,
        string bondPartnerHeroId);

    [Signal]
    public delegate void ModalOpenedEventHandler();

    [Signal]
    public delegate void ModalClosedEventHandler();

    private readonly Dictionary<string, Button> _chassisButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _partnerButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _affinityButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _catalystButtons = new(StringComparer.Ordinal);
    private readonly Label[,] _statCells = new Label[7, 4];
    private readonly List<PooledSkillCard> _skillCards = [];

    private bool _uiBuilt;
    private VBoxContainer _chassisList = null!;
    private Label _chassisDiscoveryHint = null!;
    private VBoxContainer _partnerSection = null!;
    private VBoxContainer _partnerList = null!;
    private Label _partnerHintLabel = null!;
    private VBoxContainer _affinityList = null!;
    private Button _noneAffinityButton = null!;
    private Label _affinityDiscoveryHint = null!;
    private VBoxContainer _catalystList = null!;
    private Button _noneCatalystButton = null!;
    private Label _catalystDiscoveryHint = null!;

    private PanelContainer _spriteFrame = null!;
    private TextureRect _dragonPreviewRect = null!;
    private Label _formNameLabel = null!;
    private Label _recipeBadgeLabel = null!;
    private Label _costSummaryLabel = null!;
    private Label _elementSummaryLabel = null!;
    private GridContainer _statsGrid = null!;
    private VBoxContainer _skillsList = null!;
    private PanelContainer _errorsPanel = null!;
    private Label _errorsLabel = null!;
    private Button _confirmButton = null!;
    private Button _cancelButton = null!;
    private Button? _firstFocusableButton;

    public bool IsOpen { get; private set; }
    public string SelectedChassisId { get; private set; } = "chassis_whelp";
    public string SelectedAffinityId { get; private set; } = string.Empty;
    public string SelectedCatalystId { get; private set; } = string.Empty;
    public string SelectedBondPartnerHeroId { get; private set; } = string.Empty;
    public AspectSplicePreview? CurrentPreview { get; private set; }

    public override void _Ready()
    {
        BuildUi();
        Visible = false;
        IsOpen = false;
    }

    public override void _Process(double delta)
    {
        if (!IsOpen || !Visible || IsDebugOverlayOpen())
        {
            return;
        }

        EnsureFocusInsideModal();
    }

    public override void _Input(InputEvent @event)
    {
        if (!IsOpen || !Visible)
        {
            return;
        }

        if (GetViewport()?.GuiGetFocusOwner() is LineEdit or TextEdit)
        {
            return;
        }

        if (IsDebugOverlayOpen())
        {
            return;
        }

        if (@event.IsEcho())
        {
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.Cancel) ||
            @event.IsActionPressed("ui_cancel") ||
            @event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
        {
            Viewport? vp = GetViewport();
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            vp?.SetInputAsHandled();
            CloseModal();
        }
    }

    /// <summary>
    /// Opens the Aspect Loom Modal, defaulting cleanly to the first unlocked valid Chassis
    /// (never pre-selecting a locked Aspect or disabled Bond Hybrid), filtering Bond partners to
    /// currently recruited living unmerged Front-Row companions, and grabbing focus.
    /// </summary>
    public void OpenModal(
        string? initialChassisId = null,
        string? initialAffinityId = null,
        string? initialCatalystId = null,
        string? initialPartnerId = null)
    {
        BuildUi();

        GameSession? session = GameSession.Instance;
        GameState? game = session?.State;
        BalanceDatabase? db = session?.Db;
        CombatState? combat = session?.ActiveCombat;

        string candidateChassis = !string.IsNullOrWhiteSpace(initialChassisId) ? initialChassisId : "chassis_whelp";
        if (game is not null && db is not null)
        {
            bool chassisUnlocked = game.Party.UnlockedAspectIds.Contains(candidateChassis);
            bool bondEligible = CanUseBondChassis(db, game, combat);
            if (!chassisUnlocked ||
                (string.Equals(candidateChassis, AspectLoomEngine.BondChassisId, StringComparison.Ordinal) && !bondEligible))
            {
                candidateChassis = FindFirstUnlockedChassis(game, bondEligible);
            }
        }

        SelectedChassisId = candidateChassis;
        SelectedAffinityId = initialAffinityId ?? string.Empty;
        SelectedCatalystId = initialCatalystId ?? string.Empty;
        SelectedBondPartnerHeroId = !string.IsNullOrWhiteSpace(initialPartnerId)
            ? initialPartnerId
            : FindDefaultFrontBondPartner();

        Visible = true;
        IsOpen = true;
        EmitSignal(SignalName.ModalOpened);
        RefreshPreview();

        if (!IsDebugOverlayOpen())
        {
            Button? initialTarget = FindFirstFocusableModalButton();
            if (initialTarget is not null)
            {
                initialTarget.GrabFocus();
            }
        }
    }

    public void CloseModal()
    {
        if (!IsOpen && !Visible)
        {
            return;
        }

        IsOpen = false;
        Visible = false;
        EmitSignal(SignalName.ModalClosed);
    }

    /// <summary>
    /// Programmatically selects a 3-slot splice configuration and updates the live preview
    /// (preserves explicit selection even when invalid so validation errors can be inspected).
    /// </summary>
    public void SelectSplice(
        string chassisId,
        string? affinityId = null,
        string? catalystId = null,
        string? bondPartnerHeroId = null)
    {
        BuildUi();

        SelectedChassisId = string.IsNullOrWhiteSpace(chassisId) ? "chassis_whelp" : chassisId;
        SelectedAffinityId = affinityId ?? string.Empty;
        SelectedCatalystId = catalystId ?? string.Empty;
        SelectedBondPartnerHeroId = !string.IsNullOrWhiteSpace(bondPartnerHeroId)
            ? bondPartnerHeroId
            : FindDefaultFrontBondPartner();

        RefreshPreview();
    }

    /// <summary>
    /// Recomputes live <see cref="AspectLoomEngine.PreviewSplice"/> data and updates all pooled slot
    /// selectors, stat comparison cells, 64x64 Dragon preview sprite, skills, and disabled reasons in place.
    /// </summary>
    public void RefreshPreview()
    {
        BuildUi();

        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        BalanceDatabase db = session.Db;
        GameState game = session.State;
        CombatState? combat = session.ActiveCombat;

        bool isBondSelected = db.Chassis.TryGetValue(SelectedChassisId, out ChassisDefinition? chDef) && chDef.IsBondHybrid;
        string? effectiveAffinity = string.IsNullOrWhiteSpace(SelectedAffinityId) ? null : SelectedAffinityId;
        string? effectiveCatalyst = string.IsNullOrWhiteSpace(SelectedCatalystId) ? null : SelectedCatalystId;
        string? effectivePartner = isBondSelected && !string.IsNullOrWhiteSpace(SelectedBondPartnerHeroId)
            ? SelectedBondPartnerHeroId
            : null;

        RefreshSlotSelectors(db, game, combat, isBondSelected);

        AspectSplicePreview preview = session.PreviewAspectSplice(
            SelectedChassisId,
            effectiveAffinity,
            effectiveCatalyst,
            effectivePartner,
            combat);
        CurrentPreview = preview;

        // 1. Live 64x64 Dragon Sprite Preview
        ImageTexture dragonTex = ProceduralSpriteFactory.GetDragonSprite(
            db,
            SelectedChassisId,
            effectiveAffinity,
            effectiveCatalyst,
            effectivePartner);
        _dragonPreviewRect.Texture = dragonTex;
        ProceduralSpriteFactory.ApplyNearestFilter(_dragonPreviewRect);

        Color auraColor = ParseColor(preview.AuraHex, UiThemeFactory.DraconicAzure);
        var frameStyle = new StyleBoxFlat
        {
            BgColor = new Color(UiThemeFactory.SlateVoid, 0.94f),
            BorderColor = auraColor,
            BorderWidthLeft = 3,
            BorderWidthRight = 3,
            BorderWidthTop = 3,
            BorderWidthBottom = 3,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 8,
            ContentMarginBottom = 8
        };
        _spriteFrame.AddThemeStyleboxOverride("panel", frameStyle);

        // 2. Form Name & Recipe Discovery Badge
        _formNameLabel.Text = preview.FormName;
        _formNameLabel.Modulate = auraColor.Lightened(0.20f);
        _recipeBadgeLabel.Text = preview.IsNewRecipeDiscovery
            ? $"NEW LIVING CODEX RECIPE ({preview.SlotCount}-Slot)"
            : $"DISCOVERED RECIPE ({preview.SlotCount}-Slot)";
        _recipeBadgeLabel.Modulate = preview.IsNewRecipeDiscovery
            ? UiThemeFactory.AntiqueGoldBright
            : UiThemeFactory.TextMuted;

        // 3. AP Entry / Upkeep and Strain Cost
        AspectApCostRule apRule = db.GetApCostRule(preview.SlotCount);
        int entryPct = (int)Math.Round(apRule.EntryPct * 100.0);
        int upkeepPct = (int)Math.Round(apRule.UpkeepPct * 100.0);
        CombatantState? kaelLive = combat is not null ? HeroStatCalculator.FindHeroCombatant(combat, HeroStatCalculator.KaelHeroId) : null;
        int kaelCurrAp = kaelLive?.CurrentAp ?? game.Party.GetHero(HeroStatCalculator.KaelHeroId)?.CurrentAp ?? 0;
        int kaelMaxAp = kaelLive?.MaxAp ?? session.GetHeroCombatSnapshot(HeroStatCalculator.KaelHeroId).EffectiveMaxAp;

        _costSummaryLabel.Text =
            $"Entry AP: {preview.EntryApCost} ({entryPct}% MaxAP)  •  Kael AP: {kaelCurrAp}/{kaelMaxAp}\n" +
            $"Turn Upkeep: {preview.TurnUpkeepAp} AP/rd ({upkeepPct}%)  •  Entry Strain: +{preview.EstimatedEntryStrainGain}%  •  Turn Strain: +{preview.EstimatedTurnStrainGain}%/rd";

        // 4. Elemental Affinities & Catalyst Traits
        string resistStr = preview.ResolvedResistElement.HasValue ? $"{preview.ResolvedResistElement.Value} (0.5x)" : "None";
        string weakStr = preview.ResolvedWeakElement.HasValue ? $"{preview.ResolvedWeakElement.Value} (1.5x)" : "None";
        var traits = new List<string>();
        if (preview.AutoPassesFeralCheck) traits.Add("Anchor: Auto-Pass Feral Checks (80–99%)");
        if (preview.EnablesTwoStepCatastrophe) traits.Add("Ascend: 2-Step Tier-4 Catastrophe");
        if (preview.BreathCoeffBonus > 0.001) traits.Add($"Breath +{preview.BreathCoeffBonus:0.00}");
        if (preview.CatalystBonusCrit > 0.001) traits.Add($"Crit +{(int)Math.Round(preview.CatalystBonusCrit * 100)}%");
        if (effectiveCatalyst == "catalyst_invert") traits.Add("Invert: PWR↔DEF, INT↔MDEF & Element Flip");

        string traitLine = traits.Count > 0 ? $"\nCatalyst Traits: {string.Join("  |  ", traits)}" : string.Empty;
        _elementSummaryLabel.Text =
            $"Breath Element: {preview.ResolvedElement}  •  Resist: {resistStr}  •  Weak: {weakStr}  •  Counter: {(int)Math.Round(preview.EffectiveCounterRate * 100)}%{traitLine}";

        // 5. Stat Multiplier Comparison Table (pooled cells)
        RefreshStatsComparison(session, preview);

        // 6. Unlocked Dragon / Hybrid Skills (pooled cards)
        RefreshDragonSkillsList(db, preview);

        // 7. Validation Errors & Confirm Button
        bool hasErrors = !preview.IsValid && preview.ValidationErrors.Count > 0;
        _errorsPanel.Visible = hasErrors;
        if (hasErrors)
        {
            _errorsLabel.Text = "Cannot Transform:\n• " + string.Join("\n• ", preview.ValidationErrors);
        }

        _confirmButton.Disabled = !preview.IsValid;
        _confirmButton.Text = preview.IsValid
            ? $"Queue Splice: {preview.FormName} (-{preview.EntryApCost} AP)"
            : "Splice Unavailable (See Reasons Above)";

        EnsureFocusInsideModal();
    }

    public void EnsureFocusInsideModal()
    {
        if (!_uiBuilt || !IsOpen || !Visible || !IsVisibleInTree() || IsDebugOverlayOpen())
        {
            return;
        }

        Control? owner = GetViewport()?.GuiGetFocusOwner();
        bool ownerValid = owner is not null &&
                          GodotObject.IsInstanceValid(owner) &&
                          !owner.IsQueuedForDeletion() &&
                          owner.IsVisibleInTree() &&
                          IsAncestorOf(owner) &&
                          owner.FocusMode != FocusModeEnum.None &&
                          (owner is not BaseButton ownerBtn || !ownerBtn.Disabled);
        if (ownerValid)
        {
            return;
        }

        Button? target = FindFirstFocusableModalButton();
        if (target is not null)
        {
            target.GrabFocus();
        }
    }

    private bool IsDebugOverlayOpen()
    {
        if (!IsInsideTree())
        {
            return false;
        }

        if (GetTree()?.CurrentScene is MainController main)
        {
            if (main.DebugOverlay is not null &&
                GodotObject.IsInstanceValid(main.DebugOverlay) &&
                main.DebugOverlay.IsOpen)
            {
                return true;
            }

            if (main.ActiveOverlay is not null &&
                GodotObject.IsInstanceValid(main.ActiveOverlay) &&
                main.ActiveOverlay.IsOverlayOpen)
            {
                return true;
            }
        }

        return false;
    }

    private Button? FindFirstFocusableModalButton()
    {
        if (IsButtonFocusable(_firstFocusableButton))
        {
            return _firstFocusableButton;
        }

        for (int i = 0; i < CanonicalChassisOrder.Length; i++)
        {
            if (_chassisButtons.TryGetValue(CanonicalChassisOrder[i], out Button? btn) && IsButtonFocusable(btn))
            {
                return btn;
            }
        }

        if (GodotObject.IsInstanceValid(_partnerSection) && _partnerSection.Visible)
        {
            for (int i = 0; i < CanonicalPartnerOrder.Length; i++)
            {
                if (_partnerButtons.TryGetValue(CanonicalPartnerOrder[i], out Button? btn) && IsButtonFocusable(btn))
                {
                    return btn;
                }
            }
        }

        if (IsButtonFocusable(_noneAffinityButton))
        {
            return _noneAffinityButton;
        }

        for (int i = 0; i < CanonicalAffinityOrder.Length; i++)
        {
            if (_affinityButtons.TryGetValue(CanonicalAffinityOrder[i], out Button? btn) && IsButtonFocusable(btn))
            {
                return btn;
            }
        }

        if (IsButtonFocusable(_noneCatalystButton))
        {
            return _noneCatalystButton;
        }

        for (int i = 0; i < CanonicalCatalystOrder.Length; i++)
        {
            if (_catalystButtons.TryGetValue(CanonicalCatalystOrder[i], out Button? btn) && IsButtonFocusable(btn))
            {
                return btn;
            }
        }

        if (IsButtonFocusable(_confirmButton))
        {
            return _confirmButton;
        }

        return IsButtonFocusable(_cancelButton) ? _cancelButton : null;
    }

    private static bool IsButtonFocusable(Button? btn) =>
        btn is not null &&
        GodotObject.IsInstanceValid(btn) &&
        !btn.IsQueuedForDeletion() &&
        btn.Visible &&
        btn.IsVisibleInTree() &&
        !btn.Disabled &&
        btn.FocusMode != FocusModeEnum.None;

    private void BuildUi()
    {
        if (_uiBuilt)
        {
            return;
        }

        Theme = UiThemeFactory.GetSharedTheme();
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsPreset(LayoutPreset.FullRect);

        var backdrop = new ColorRect
        {
            Name = "Backdrop",
            Color = new Color(0.04f, 0.06f, 0.10f, 0.78f),
            MouseFilter = MouseFilterEnum.Stop
        };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer
        {
            Name = "CenterContainer",
            MouseFilter = MouseFilterEnum.Pass
        };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var modalPanel = new PanelContainer
        {
            Name = "LoomPanel",
            CustomMinimumSize = new Vector2(1080.0f, 624.0f)
        };
        center.AddChild(modalPanel);

        var rootVBox = new VBoxContainer { Name = "RootVBox" };
        rootVBox.AddThemeConstantOverride("separation", 8);
        modalPanel.AddChild(rootVBox);

        // Header Row
        var headerRow = new HBoxContainer();
        rootVBox.AddChild(headerRow);

        var titleLbl = new Label
        {
            Text = "3-SLOT DRAGON ASPECT LOOM  —  Kael's Modular Splice Forge",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        titleLbl.AddThemeFontSizeOverride("font_size", 20);
        titleLbl.Modulate = UiThemeFactory.AntiqueGoldBright;
        headerRow.AddChild(titleLbl);

        var hintLbl = new Label
        {
            Text = "1-Slot: 12% AP  |  2-Slot: 18% AP  |  3-Slot: 25% AP  •  [Esc / B] Close"
        };
        hintLbl.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        hintLbl.Modulate = UiThemeFactory.TextMuted;
        headerRow.AddChild(hintLbl);

        rootVBox.AddChild(new HSeparator());

        // Main Split Content
        var bodySplit = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        bodySplit.AddThemeConstantOverride("separation", 12);
        rootVBox.AddChild(bodySplit);

        var leftScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(476.0f, 0.0f),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        bodySplit.AddChild(leftScroll);

        var leftCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        leftCol.AddThemeConstantOverride("separation", 8);
        leftScroll.AddChild(leftCol);

        // Slot 1: Chassis (pre-allocated pooled buttons)
        leftCol.AddChild(CreateSectionHeader("SLOT 1 — CHASSIS (Required)", UiThemeFactory.AntiqueGoldBright));
        _chassisList = new VBoxContainer();
        _chassisList.AddThemeConstantOverride("separation", 4);
        leftCol.AddChild(_chassisList);

        for (int i = 0; i < CanonicalChassisOrder.Length; i++)
        {
            string cid = CanonicalChassisOrder[i];
            Button btn = CreatePooledSelectorButton($"BtnLoomChassis_{cid}");
            string capturedId = cid;
            btn.Pressed += () =>
            {
                ProceduralAudioEngine.Instance?.PlayUiMove();
                SelectedChassisId = capturedId;
                if (capturedId == AspectLoomEngine.BondChassisId && string.IsNullOrWhiteSpace(SelectedBondPartnerHeroId))
                {
                    SelectedBondPartnerHeroId = FindDefaultFrontBondPartner();
                }

                RefreshPreview();
            };
            _chassisList.AddChild(btn);
            _chassisButtons[cid] = btn;
        }

        _chassisDiscoveryHint = CreateDiscoveryHintLabel();
        leftCol.AddChild(_chassisDiscoveryHint);

        // Bond Partner Section (pre-allocated pooled buttons — strictly filtered to recruited living Front-Row allies!)
        _partnerSection = new VBoxContainer { Visible = false };
        _partnerSection.AddThemeConstantOverride("separation", 4);
        _partnerSection.AddChild(CreateSectionHeader("BOND PARTNER — FRONT-ROW ALLY RESONANCE", UiThemeFactory.DraconicAzure));
        _partnerList = new VBoxContainer();
        _partnerList.AddThemeConstantOverride("separation", 4);
        _partnerSection.AddChild(_partnerList);

        for (int i = 0; i < CanonicalPartnerOrder.Length; i++)
        {
            string pid = CanonicalPartnerOrder[i];
            Button pBtn = CreatePooledSelectorButton($"BtnLoomPartner_{pid}");
            string capturedPartner = pid;
            pBtn.Pressed += () =>
            {
                ProceduralAudioEngine.Instance?.PlayUiMove();
                SelectedBondPartnerHeroId = capturedPartner;
                RefreshPreview();
            };
            _partnerList.AddChild(pBtn);
            _partnerButtons[pid] = pBtn;
        }

        _partnerHintLabel = CreateDiscoveryHintLabel();
        _partnerSection.AddChild(_partnerHintLabel);
        leftCol.AddChild(_partnerSection);

        // Slot 2: Affinity (pooled None + 4 Affinities)
        leftCol.AddChild(CreateSectionHeader("SLOT 2 — AFFINITY (Optional Element & Breath)", UiThemeFactory.StrainOverdrive));
        _affinityList = new VBoxContainer();
        _affinityList.AddThemeConstantOverride("separation", 4);
        leftCol.AddChild(_affinityList);

        _noneAffinityButton = CreatePooledSelectorButton("BtnLoomAffinity_none");
        _noneAffinityButton.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            SelectedAffinityId = string.Empty;
            RefreshPreview();
        };
        _affinityList.AddChild(_noneAffinityButton);

        for (int i = 0; i < CanonicalAffinityOrder.Length; i++)
        {
            string aid = CanonicalAffinityOrder[i];
            Button btn = CreatePooledSelectorButton($"BtnLoomAffinity_{aid}");
            string capturedId = aid;
            btn.Pressed += () =>
            {
                ProceduralAudioEngine.Instance?.PlayUiMove();
                SelectedAffinityId = capturedId;
                RefreshPreview();
            };
            _affinityList.AddChild(btn);
            _affinityButtons[aid] = btn;
        }

        _affinityDiscoveryHint = CreateDiscoveryHintLabel();
        leftCol.AddChild(_affinityDiscoveryHint);

        // Slot 3: Catalyst (pooled None + 3 Catalysts)
        leftCol.AddChild(CreateSectionHeader("SLOT 3 — CATALYST (Optional Splice Modifier)", UiThemeFactory.StrainOverburn));
        _catalystList = new VBoxContainer();
        _catalystList.AddThemeConstantOverride("separation", 4);
        leftCol.AddChild(_catalystList);

        _noneCatalystButton = CreatePooledSelectorButton("BtnLoomCatalyst_none");
        _noneCatalystButton.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            SelectedCatalystId = string.Empty;
            RefreshPreview();
        };
        _catalystList.AddChild(_noneCatalystButton);

        for (int i = 0; i < CanonicalCatalystOrder.Length; i++)
        {
            string catId = CanonicalCatalystOrder[i];
            Button btn = CreatePooledSelectorButton($"BtnLoomCatalyst_{catId}");
            string capturedId = catId;
            btn.Pressed += () =>
            {
                ProceduralAudioEngine.Instance?.PlayUiMove();
                SelectedCatalystId = capturedId;
                RefreshPreview();
            };
            _catalystList.AddChild(btn);
            _catalystButtons[catId] = btn;
        }

        _catalystDiscoveryHint = CreateDiscoveryHintLabel();
        leftCol.AddChild(_catalystDiscoveryHint);

        bodySplit.AddChild(new VSeparator());

        // Right Column: Live Preview
        var rightScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        bodySplit.AddChild(rightScroll);

        var rightCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rightCol.AddThemeConstantOverride("separation", 8);
        rightScroll.AddChild(rightCol);

        var previewTop = new HBoxContainer();
        previewTop.AddThemeConstantOverride("separation", 12);
        rightCol.AddChild(previewTop);

        _spriteFrame = new PanelContainer { CustomMinimumSize = new Vector2(146.0f, 146.0f) };
        previewTop.AddChild(_spriteFrame);

        _dragonPreviewRect = new TextureRect
        {
            CustomMinimumSize = new Vector2(128.0f, 128.0f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        };
        _spriteFrame.AddChild(_dragonPreviewRect);

        var identityCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        identityCol.AddThemeConstantOverride("separation", 4);
        previewTop.AddChild(identityCol);

        _formNameLabel = new Label
        {
            Text = "Whelp Dragon",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _formNameLabel.AddThemeFontSizeOverride("font_size", 22);
        identityCol.AddChild(_formNameLabel);

        _recipeBadgeLabel = new Label();
        _recipeBadgeLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        identityCol.AddChild(_recipeBadgeLabel);

        _costSummaryLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _costSummaryLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        identityCol.AddChild(_costSummaryLabel);

        _elementSummaryLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = UiThemeFactory.ParchmentLight
        };
        _elementSummaryLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        identityCol.AddChild(_elementSummaryLabel);

        rightCol.AddChild(CreateSectionHeader("STAT MULTIPLIERS & DRAGON PROJECTION (Human → Dragon)", UiThemeFactory.AntiqueGold));
        var statsPanel = new PanelContainer();
        statsPanel.AddThemeStyleboxOverride("panel", CreateInsetStyle());
        rightCol.AddChild(statsPanel);

        _statsGrid = new GridContainer { Columns = 4 };
        _statsGrid.AddThemeConstantOverride("h_separation", 16);
        _statsGrid.AddThemeConstantOverride("v_separation", 4);
        statsPanel.AddChild(_statsGrid);

        // Pre-allocate 7 rows x 4 columns of pooled stat labels
        for (int r = 0; r < 7; r++)
        {
            for (int c = 0; c < 4; c++)
            {
                var cell = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                cell.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
                _statsGrid.AddChild(cell);
                _statCells[r, c] = cell;
            }
        }
        SetStatCell(0, 0, "Stat", UiThemeFactory.AntiqueGoldBright);
        SetStatCell(0, 1, "Human", UiThemeFactory.TextMuted);
        SetStatCell(0, 2, "Mult", UiThemeFactory.DraconicAzure);
        SetStatCell(0, 3, "Dragon", UiThemeFactory.ParchmentLight);

        rightCol.AddChild(CreateSectionHeader("UNLOCKED DRAGON / HYBRID ARTS", UiThemeFactory.DraconicAzure));
        _skillsList = new VBoxContainer();
        _skillsList.AddThemeConstantOverride("separation", 4);
        rightCol.AddChild(_skillsList);

        _errorsPanel = new PanelContainer { Visible = false };
        _errorsPanel.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(UiThemeFactory.StrainFeral));
        rightCol.AddChild(_errorsPanel);

        _errorsLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color("#FFD7D7")
        };
        _errorsLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        _errorsPanel.AddChild(_errorsLabel);

        rootVBox.AddChild(new HSeparator());

        var footerRow = new HBoxContainer();
        footerRow.AddThemeConstantOverride("separation", 10);
        rootVBox.AddChild(footerRow);

        _cancelButton = new Button
        {
            Text = "Cancel [Esc]",
            CustomMinimumSize = new Vector2(150.0f, 40.0f),
            FocusMode = FocusModeEnum.All
        };
        _cancelButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatPrimaryFontSize);
        _cancelButton.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            CloseModal();
        };
        footerRow.AddChild(_cancelButton);

        footerRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        _confirmButton = new Button
        {
            Text = "Confirm Splice & Queue Transform",
            CustomMinimumSize = new Vector2(360.0f, 40.0f),
            FocusMode = FocusModeEnum.All
        };
        _confirmButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatPrimaryFontSize);
        _confirmButton.Pressed += OnConfirmPressed;
        footerRow.AddChild(_confirmButton);

        _uiBuilt = true;
    }

    private void RefreshSlotSelectors(BalanceDatabase db, GameState game, CombatState? combat, bool isBondSelected)
    {
        _firstFocusableButton = null;

        int livingFrontCount = CountLivingUnmergedFrontHeroes(game, combat);
        List<string> eligiblePartners = GetEligibleFrontBondPartners(db, game, combat);
        bool bondUnlocked = game.Party.UnlockedAspectIds.Contains(AspectLoomEngine.BondChassisId);
        bool bondCanBeSelected = bondUnlocked && livingFrontCount >= 2 && eligiblePartners.Count > 0;

        // 1. Slot 1: Chassis (unlocked buttons only; locked chassis summarized cleanly)
        int lockedChassisCount = 0;
        for (int i = 0; i < CanonicalChassisOrder.Length; i++)
        {
            string cid = CanonicalChassisOrder[i];
            if (!_chassisButtons.TryGetValue(cid, out Button? btn) || !db.Chassis.TryGetValue(cid, out ChassisDefinition? ch))
            {
                continue;
            }

            bool unlocked = game.Party.UnlockedAspectIds.Contains(ch.Id);
            if (!unlocked)
            {
                lockedChassisCount++;
                btn.Visible = false;
                btn.FocusMode = FocusModeEnum.None;
                continue;
            }

            bool selected = string.Equals(SelectedChassisId, ch.Id, StringComparison.Ordinal);
            bool disabled = ch.IsBondHybrid && !bondCanBeSelected;
            string statsHint = ch.IsBondHybrid
                ? (disabled ? "Requires 2+ Living Front Heroes" : "Merge w/ Front Partner")
                : $"HP {ch.StatMults?.Hp:0.00}x  PWR {ch.StatMults?.Pwr:0.00}x  AGL {ch.StatMults?.Agl:0.00}x";

            btn.Visible = true;
            btn.Disabled = disabled;
            btn.FocusMode = disabled ? FocusModeEnum.None : FocusModeEnum.All;
            btn.Text = $"{(selected ? "▶ " : "")}{ch.Name}  —  {statsHint}";
            btn.TooltipText = disabled
                ? "Requires Kael plus at least one living Front-Row companion to merge."
                : (ch.Description ?? ch.Name);
            ApplySelectorRowStyle(btn, selected, disabled ? UiThemeFactory.TextDisabled : UiThemeFactory.AntiqueGoldBright);

            if (!disabled && _firstFocusableButton is null)
            {
                _firstFocusableButton = btn;
            }
        }

        _chassisDiscoveryHint.Visible = lockedChassisCount > 0;
        if (lockedChassisCount > 0)
        {
            _chassisDiscoveryHint.Text = $"Undiscovered Chassis ({lockedChassisCount}): Progress the story to unlock additional forms.";
        }

        // 2. Bond Partner Picker (strictly recruited living unmerged Front-Row companions!)
        _partnerSection.Visible = isBondSelected;
        if (isBondSelected)
        {
            var eligibleSet = new HashSet<string>(eligiblePartners, StringComparer.Ordinal);
            for (int i = 0; i < CanonicalPartnerOrder.Length; i++)
            {
                string pid = CanonicalPartnerOrder[i];
                if (!_partnerButtons.TryGetValue(pid, out Button? pBtn))
                {
                    continue;
                }

                if (!eligibleSet.Contains(pid) || !db.AllyHybridsByPartnerHeroId.TryGetValue(pid, out AllyHybridDefinition? hybrid))
                {
                    pBtn.Visible = false;
                    pBtn.FocusMode = FocusModeEnum.None;
                    continue;
                }

                string heroName = db.Heroes.TryGetValue(pid, out HeroDefinition? hDef) ? hDef.Name : pid;
                int bondRank = game.Bonds.GetBondRank(pid);
                string rankTag = bondRank >= 2 ? $" • Rank {bondRank} (+0.05 All)" : $" • Rank {bondRank}";
                bool selected = string.Equals(SelectedBondPartnerHeroId, pid, StringComparison.Ordinal);

                pBtn.Visible = true;
                pBtn.Disabled = false;
                pBtn.FocusMode = FocusModeEnum.All;
                pBtn.Text = $"{(selected ? "▶ " : "")}{heroName} → {hybrid.Name} [Front Ready{rankTag}]";
                pBtn.TooltipText = hybrid.Description ?? hybrid.Name;
                ApplySelectorRowStyle(pBtn, selected, UiThemeFactory.DraconicAzure);
            }

            bool hasLivingBackCompanion = HasLivingBackRowCompanion(game, combat);
            if (eligiblePartners.Count == 0)
            {
                _partnerHintLabel.Text = hasLivingBackCompanion
                    ? "No companion in the Front Row. Swap a Back-Row ally forward to Bond-merge."
                    : "Requires at least one living Front-Row companion to Bond-merge.";
                _partnerHintLabel.Visible = true;
            }
            else if (game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes) && hasLivingBackCompanion)
            {
                _partnerHintLabel.Text = "Swap Back-Row allies into the Front Row to Bond-merge with them.";
                _partnerHintLabel.Visible = true;
            }
            else
            {
                _partnerHintLabel.Visible = false;
            }
        }
        else
        {
            foreach (Button pBtn in _partnerButtons.Values)
            {
                pBtn.Visible = false;
                pBtn.FocusMode = FocusModeEnum.None;
            }
        }

        // 3. Slot 2: Affinity (clean separation of unlocked vs discovery-gated)
        int unlockedAffinities = 0;
        int lockedAffinities = 0;
        for (int i = 0; i < CanonicalAffinityOrder.Length; i++)
        {
            string aid = CanonicalAffinityOrder[i];
            if (!_affinityButtons.TryGetValue(aid, out Button? btn) || !db.Affinities.TryGetValue(aid, out AffinityDefinition? aff))
            {
                continue;
            }

            bool unlocked = game.Party.UnlockedAspectIds.Contains(aff.Id);
            if (!unlocked)
            {
                lockedAffinities++;
                btn.Visible = false;
                btn.FocusMode = FocusModeEnum.None;
                continue;
            }

            unlockedAffinities++;
            bool selected = string.Equals(SelectedAffinityId, aff.Id, StringComparison.Ordinal);
            Color elemColor = UiThemeFactory.GetElementColor(aff.Element);

            btn.Visible = true;
            btn.Disabled = false;
            btn.FocusMode = FocusModeEnum.All;
            btn.Text = $"{(selected ? "▶ " : "")}{aff.Name} [{aff.Element}]  •  Res:{aff.ResistElement} / Wk:{aff.WeakElement}";
            btn.TooltipText = aff.Description ?? aff.Name;
            ApplySelectorRowStyle(btn, selected, elemColor);
        }

        _noneAffinityButton.Visible = unlockedAffinities > 0;
        _noneAffinityButton.FocusMode = unlockedAffinities > 0 ? FocusModeEnum.All : FocusModeEnum.None;
        if (unlockedAffinities > 0)
        {
            bool noneSelected = string.IsNullOrEmpty(SelectedAffinityId);
            _noneAffinityButton.Text = $"{(noneSelected ? "▶ " : "")}(None — Base Chassis / Partner Element)";
            ApplySelectorRowStyle(_noneAffinityButton, noneSelected, UiThemeFactory.TextMuted);
        }

        _affinityDiscoveryHint.Visible = lockedAffinities > 0;
        if (lockedAffinities > 0)
        {
            _affinityDiscoveryHint.Text = unlockedAffinities == 0
                ? $"Affinities (0/{CanonicalAffinityOrder.Length} unlocked): Discover elemental Affinities via Story Beats & Dragon Shrines."
                : $"Undiscovered Affinities ({lockedAffinities}): Explore Dragon Shrines & Story Beats.";
        }

        // 4. Slot 3: Catalyst (hide empty (None) row when 0/3 unlocked, e.g. Stage 2!)
        int unlockedCatalysts = 0;
        int lockedCatalysts = 0;
        for (int i = 0; i < CanonicalCatalystOrder.Length; i++)
        {
            string catId = CanonicalCatalystOrder[i];
            if (!_catalystButtons.TryGetValue(catId, out Button? btn) || !db.Catalysts.TryGetValue(catId, out CatalystDefinition? cat))
            {
                continue;
            }

            bool unlocked = game.Party.UnlockedAspectIds.Contains(cat.Id);
            if (!unlocked)
            {
                lockedCatalysts++;
                btn.Visible = false;
                btn.FocusMode = FocusModeEnum.None;
                continue;
            }

            unlockedCatalysts++;
            bool selected = string.Equals(SelectedCatalystId, cat.Id, StringComparison.Ordinal);
            string summary = cat.InvertsElementAndStats
                ? "Swap PWR↔DEF, INT↔MDEF & Flip Element (+15% Crit)"
                : (cat.EnablesTwoStepCatastrophe
                    ? "+0.15 All Stats, +0.08 Breath, 2-Step Catastrophe"
                    : "Half Entry/Turn Strain & Auto-Pass Feral Checks");
            Color catCol = ParseColor(cat.AuraHex, UiThemeFactory.StrainOverburn);

            btn.Visible = true;
            btn.Disabled = false;
            btn.FocusMode = FocusModeEnum.All;
            btn.Text = $"{(selected ? "▶ " : "")}{cat.Name}  —  {summary}";
            btn.TooltipText = cat.Description ?? cat.Name;
            ApplySelectorRowStyle(btn, selected, catCol);
        }

        _noneCatalystButton.Visible = unlockedCatalysts > 0;
        _noneCatalystButton.FocusMode = unlockedCatalysts > 0 ? FocusModeEnum.All : FocusModeEnum.None;
        if (unlockedCatalysts > 0)
        {
            bool noneSelected = string.IsNullOrEmpty(SelectedCatalystId);
            _noneCatalystButton.Text = $"{(noneSelected ? "▶ " : "")}(None — Standard Strain & Stats)";
            ApplySelectorRowStyle(_noneCatalystButton, noneSelected, UiThemeFactory.TextMuted);
        }

        _catalystDiscoveryHint.Visible = lockedCatalysts > 0;
        if (lockedCatalysts > 0)
        {
            _catalystDiscoveryHint.Text = unlockedCatalysts == 0
                ? $"Catalysts (0/{CanonicalCatalystOrder.Length} unlocked): Discover Catalysts as your party grows & at Shrines."
                : $"Undiscovered Catalysts ({lockedCatalysts}): Explore Dragon Shrines & Story Beats.";
        }
    }

    private void RefreshStatsComparison(GameSession session, AspectSplicePreview preview)
    {
        HeroCombatStatSnapshot humanSnap = session.GetHeroCombatSnapshot(HeroStatCalculator.KaelHeroId);
        DragonStatMultipliers m = preview.ResolvedMultipliers;

        SetStatRow(1, "HP", preview.HumanEffectiveMaxHp, m.Hp, preview.DragonMaxHp);
        SetStatRow(2, "ATK (PWR)", (int)Math.Round(humanSnap.EffectivePwr), m.Pwr, preview.EffectiveStats.Pwr);
        SetStatRow(3, "DEF", (int)Math.Round(humanSnap.EffectiveDef), m.Def, preview.EffectiveStats.Def);
        SetStatRow(4, "INT", (int)Math.Round(humanSnap.EffectiveInt), m.Int, preview.EffectiveStats.Int);
        SetStatRow(5, "MDEF", (int)Math.Round(humanSnap.EffectiveMdef), m.Mdef, preview.EffectiveStats.Mdef);
        SetStatRow(6, "AGL", humanSnap.EffectiveAgl, m.Agl, preview.EffectiveAgl);
    }

    private void SetStatRow(int row, string label, int humanVal, double mult, int dragonVal)
    {
        SetStatCell(row, 0, label, UiThemeFactory.TextLight);
        SetStatCell(row, 1, humanVal.ToString(), UiThemeFactory.TextMuted);
        Color multCol = mult > 1.001
            ? UiThemeFactory.HpGreen
            : (mult < 0.999 ? UiThemeFactory.StrainFeral : UiThemeFactory.TextLight);
        SetStatCell(row, 2, $"{mult:0.00}x", multCol);
        Color finalCol = dragonVal >= humanVal ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.StrainOverdrive;
        SetStatCell(row, 3, dragonVal.ToString(), finalCol);
    }

    private void SetStatCell(int row, int col, string text, Color color)
    {
        Label lbl = _statCells[row, col];
        lbl.Text = text;
        lbl.Modulate = color;
    }

    private void RefreshDragonSkillsList(BalanceDatabase db, AspectSplicePreview preview)
    {
        int shown = 0;
        for (int i = 0; i < preview.AvailableSkillIds.Count; i++)
        {
            string skillId = preview.AvailableSkillIds[i];
            if (!db.Skills.TryGetValue(skillId, out SkillDefinition? skill))
            {
                continue;
            }

            while (_skillCards.Count <= shown)
            {
                _skillCards.Add(CreatePooledSkillCard());
            }

            PooledSkillCard entry = _skillCards[shown];
            shown++;

            string elemText = string.Equals(skill.Id, AspectLoomEngine.BaseDragonBreathSkillId, StringComparison.Ordinal)
                ? preview.ResolvedElement.ToString()
                : (skill.Category == SkillCategory.Dragon && skill.DamageType == DamageCategory.Breath && preview.AffinityId is not null
                    ? preview.ResolvedElement.ToString()
                    : string.Join("+", skill.Elements));

            string metricText = skill.DamageType == DamageCategory.Breath
                ? $"Breath {skill.BreathCoeff + preview.BreathCoeffBonus:0.00}"
                : $"{skill.PowerMult:0.00}x {skill.DamageType}";
            string pierceTag = skill.PiercesFlatBarrier ? " • PIERCE" : string.Empty;
            string strainText = skill.StrainGain > 0 ? $" • +{skill.StrainGain}% Strain" : string.Empty;

            entry.TitleLabel.Text = $"{skill.Name}  [{elemText}]  •  {metricText}{strainText}{pierceTag}";
            entry.DescLabel.Text = skill.Description ?? string.Empty;
            entry.DescLabel.Visible = !string.IsNullOrWhiteSpace(skill.Description);
            entry.Card.Visible = true;
        }

        for (int i = shown; i < _skillCards.Count; i++)
        {
            _skillCards[i].Card.Visible = false;
        }
    }

    private PooledSkillCard CreatePooledSkillCard()
    {
        var card = new PanelContainer { Visible = false };
        card.AddThemeStyleboxOverride("panel", CreateInsetStyle());
        var row = new VBoxContainer();
        row.AddThemeConstantOverride("separation", 2);
        card.AddChild(row);

        var title = new Label
        {
            Modulate = UiThemeFactory.AntiqueGoldBright,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        title.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        row.AddChild(title);

        var desc = new Label
        {
            Modulate = UiThemeFactory.TextMuted,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        desc.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        row.AddChild(desc);

        _skillsList.AddChild(card);
        return new PooledSkillCard { Card = card, TitleLabel = title, DescLabel = desc };
    }

    private void OnConfirmPressed()
    {
        if (CurrentPreview is null || !CurrentPreview.IsValid)
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            return;
        }

        ProceduralAudioEngine.Instance?.PlayDragonTransform();
        string ch = CurrentPreview.ChassisId;
        string aff = CurrentPreview.AffinityId ?? string.Empty;
        string cat = CurrentPreview.CatalystId ?? string.Empty;
        string partner = CurrentPreview.BondPartnerHeroId ?? string.Empty;

        IsOpen = false;
        Visible = false;
        EmitSignal(SignalName.SpliceConfirmed, ch, aff, cat, partner);
    }

    // =========================================================================
    // Strict Bond Partner & Living-Front Filtering Helpers (F15)
    // =========================================================================

    private string FindDefaultFrontBondPartner()
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return string.Empty;
        }

        List<string> eligible = GetEligibleFrontBondPartners(session.Db, session.State, session.ActiveCombat);
        return eligible.Count > 0 ? eligible[0] : string.Empty;
    }

    private static bool CanUseBondChassis(BalanceDatabase db, GameState game, CombatState? combat) =>
        game.Party.UnlockedAspectIds.Contains(AspectLoomEngine.BondChassisId) &&
        CountLivingUnmergedFrontHeroes(game, combat) >= 2 &&
        GetEligibleFrontBondPartners(db, game, combat).Count > 0;

    private static string FindFirstUnlockedChassis(GameState game, bool allowBond)
    {
        for (int i = 0; i < CanonicalChassisOrder.Length; i++)
        {
            string cid = CanonicalChassisOrder[i];
            if (!game.Party.UnlockedAspectIds.Contains(cid))
            {
                continue;
            }

            if (string.Equals(cid, AspectLoomEngine.BondChassisId, StringComparison.Ordinal) && !allowBond)
            {
                continue;
            }

            return cid;
        }

        return "chassis_whelp";
    }

    private static int CountLivingUnmergedFrontHeroes(GameState game, CombatState? combat)
    {
        int count = 0;
        if (combat is not null)
        {
            for (int slot = 0; slot < 3; slot++)
            {
                CombatantState? h = FormationRules.GetHeroAtSlot(combat, slot);
                if (h is not null && h.IsAlive && !h.IsMerged)
                {
                    count++;
                }
            }
            return count;
        }

        game.Party.EnsureSlotArraysNormalized();
        for (int slot = 0; slot < 3; slot++)
        {
            int idx = game.Party.FrontIndices[slot];
            if (idx >= 0 && idx < game.Party.Heroes.Count && game.Party.Heroes[idx].CurrentHp > 0)
            {
                count++;
            }
        }
        return count;
    }

    private static List<string> GetEligibleFrontBondPartners(BalanceDatabase db, GameState game, CombatState? combat)
    {
        var eligible = new List<string>(2);
        if (combat is not null)
        {
            for (int slot = 0; slot < 3; slot++)
            {
                CombatantState? h = FormationRules.GetHeroAtSlot(combat, slot);
                if (h is null || !h.IsAlive || h.IsMerged || !h.IsFrontRow)
                {
                    continue;
                }

                if (string.Equals(h.DefinitionId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal))
                {
                    continue;
                }

                if (game.Party.HasHero(h.DefinitionId) && db.AllyHybridsByPartnerHeroId.ContainsKey(h.DefinitionId))
                {
                    eligible.Add(h.DefinitionId);
                }
            }
            return eligible;
        }

        game.Party.EnsureSlotArraysNormalized();
        for (int slot = 0; slot < 3; slot++)
        {
            int idx = game.Party.FrontIndices[slot];
            if (idx < 0 || idx >= game.Party.Heroes.Count)
            {
                continue;
            }

            HeroRuntimeState h = game.Party.Heroes[idx];
            if (h.CurrentHp <= 0 || string.Equals(h.HeroId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal))
            {
                continue;
            }

            if (db.AllyHybridsByPartnerHeroId.ContainsKey(h.HeroId))
            {
                eligible.Add(h.HeroId);
            }
        }
        return eligible;
    }

    private static bool HasLivingBackRowCompanion(GameState game, CombatState? combat)
    {
        if (combat is not null)
        {
            for (int slot = 3; slot <= 5; slot++)
            {
                CombatantState? h = FormationRules.GetHeroAtSlot(combat, slot);
                if (h is not null && h.IsAlive && !h.IsMerged &&
                    !string.Equals(h.DefinitionId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        game.Party.EnsureSlotArraysNormalized();
        for (int i = 0; i < 3; i++)
        {
            int idx = game.Party.BackIndices[i];
            if (idx >= 0 && idx < game.Party.Heroes.Count)
            {
                HeroRuntimeState h = game.Party.Heroes[idx];
                if (h.CurrentHp > 0 && !string.Equals(h.HeroId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }
        return false;
    }

    // =========================================================================
    // Styling Helpers (14px+ Readable Typography)
    // =========================================================================

    private static Button CreatePooledSelectorButton(string name)
    {
        var btn = new Button
        {
            Name = name,
            Alignment = HorizontalAlignment.Left,
            ClipText = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            FocusMode = FocusModeEnum.All,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0.0f, 36.0f),
            Visible = false
        };
        btn.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        return btn;
    }

    private static void ApplySelectorRowStyle(Button btn, bool isSelected, Color accent)
    {
        if (isSelected)
        {
            var selBox = new StyleBoxFlat
            {
                BgColor = new Color(accent.Darkened(0.62f), 0.96f),
                BorderColor = accent,
                BorderWidthLeft = 3,
                BorderWidthRight = 2,
                BorderWidthTop = 2,
                BorderWidthBottom = 2,
                CornerRadiusTopLeft = 5,
                CornerRadiusTopRight = 5,
                CornerRadiusBottomLeft = 5,
                CornerRadiusBottomRight = 5,
                ContentMarginLeft = 10,
                ContentMarginRight = 10,
                ContentMarginTop = 5,
                ContentMarginBottom = 5
            };
            btn.AddThemeStyleboxOverride("normal", selBox);
            btn.AddThemeStyleboxOverride("hover", selBox);
            btn.AddThemeColorOverride("font_color", UiThemeFactory.ParchmentLight);
        }
        else
        {
            btn.RemoveThemeStyleboxOverride("normal");
            btn.RemoveThemeStyleboxOverride("hover");
            btn.AddThemeColorOverride("font_color", accent);
        }
    }

    private static Label CreateSectionHeader(string text, Color color)
    {
        var lbl = new Label
        {
            Text = text,
            Modulate = color
        };
        lbl.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        return lbl;
    }

    private static Label CreateDiscoveryHintLabel()
    {
        var lbl = new Label
        {
            Modulate = UiThemeFactory.TextMuted,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Visible = false
        };
        lbl.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        return lbl;
    }

    private static StyleBoxFlat CreateInsetStyle() => new()
    {
        BgColor = new Color(UiThemeFactory.SlateDark, 0.88f),
        BorderColor = UiThemeFactory.AntiqueGoldMuted,
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 4,
        CornerRadiusTopRight = 4,
        CornerRadiusBottomLeft = 4,
        CornerRadiusBottomRight = 4,
        ContentMarginLeft = 8,
        ContentMarginRight = 8,
        ContentMarginTop = 6,
        ContentMarginBottom = 6
    };

    private static Color ParseColor(string? hex, Color fallback)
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
