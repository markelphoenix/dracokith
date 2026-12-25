using Dracokith.App;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// Dedicated interactive 3-Slot Modular Dragon Aspect Loom Modal:
/// Slot 1 Chassis (<c>Whelp</c> / <c>Vanguard</c> / <c>Bond</c> + 5 Ally-Resonance Hybrids) x
/// Slot 2 Affinity (<c>Ember</c> / <c>Gale</c> / <c>Tide</c> / <c>Stone</c>) x
/// Slot 3 Catalyst (<c>Invert</c> / <c>Ascend</c> / <c>Anchor</c>) with live
/// <see cref="AspectLoomEngine.PreviewSplice"/> stat/AP/Strain/element/skill preview and
/// 64x64 procedural Dragon sprite preview.
/// </summary>
public partial class AspectLoomModalController : Control
{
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
    public delegate void ModalClosedEventHandler();

    private bool _uiBuilt;
    private VBoxContainer _chassisList = null!;
    private VBoxContainer _partnerSection = null!;
    private VBoxContainer _partnerList = null!;
    private VBoxContainer _affinityList = null!;
    private VBoxContainer _catalystList = null!;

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

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!IsOpen || !Visible)
        {
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.Cancel) || @event.IsActionPressed("ui_cancel"))
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            CloseModal();
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>
    /// Opens the Aspect Loom Modal, populating all 3 Aspect slots + 5 Ally-Resonance Hybrids
    /// live from <see cref="GameSession.Instance"/> and grabbing gamepad/keyboard focus.
    /// </summary>
    public void OpenModal(
        string? initialChassisId = null,
        string? initialAffinityId = null,
        string? initialCatalystId = null,
        string? initialPartnerId = null)
    {
        BuildUi();

        SelectedChassisId = !string.IsNullOrWhiteSpace(initialChassisId) ? initialChassisId : "chassis_whelp";
        SelectedAffinityId = initialAffinityId ?? string.Empty;
        SelectedCatalystId = initialCatalystId ?? string.Empty;
        SelectedBondPartnerHeroId = !string.IsNullOrWhiteSpace(initialPartnerId)
            ? initialPartnerId
            : FindDefaultFrontBondPartner();

        Visible = true;
        IsOpen = true;
        RefreshPreview();

        if (_firstFocusableButton is not null && GodotObject.IsInstanceValid(_firstFocusableButton))
        {
            _firstFocusableButton.GrabFocus();
        }
        else if (GodotObject.IsInstanceValid(_cancelButton))
        {
            _cancelButton.GrabFocus();
        }
    }

    /// <summary>
    /// Closes the Aspect Loom Modal and emits <see cref="SignalName.ModalClosed"/>.
    /// </summary>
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
    /// Programmatically selects a 3-slot splice configuration and updates the live preview.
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
    /// Recomputes live <see cref="AspectLoomEngine.PreviewSplice"/> data, refreshes all slot buttons,
    /// stat multiplier comparison, 64x64 Dragon preview sprite, skills, and disabled reasons.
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

        RebuildSlotSelectors(db, game, combat, isBondSelected);

        AspectSplicePreview preview = session.PreviewAspectSplice(
            SelectedChassisId,
            effectiveAffinity,
            effectiveCatalyst,
            effectivePartner,
            combat);
        CurrentPreview = preview;

        // 1. Live 64x64 Dragon Sprite Preview (scaled cleanly 2x with Nearest filter)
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

        // 2. Form Name & New Recipe discovery indicator
        _formNameLabel.Text = preview.FormName;
        _formNameLabel.Modulate = auraColor.Lightened(0.20f);
        _recipeBadgeLabel.Text = preview.IsNewRecipeDiscovery
            ? $"NEW LIVING CODEX RECIPE ({preview.SlotCount}-Slot)"
            : $"DISCOVERED RECIPE ({preview.SlotCount}-Slot)";
        _recipeBadgeLabel.Modulate = preview.IsNewRecipeDiscovery
            ? UiThemeFactory.AntiqueGoldBright
            : UiThemeFactory.TextMuted;

        // 3. Exact AP Entry / Upkeep (12/18/25% & 5/8/10%) and Strain gain
        AspectApCostRule apRule = db.GetApCostRule(preview.SlotCount);
        int entryPct = (int)Math.Round(apRule.EntryPct * 100.0);
        int upkeepPct = (int)Math.Round(apRule.UpkeepPct * 100.0);
        CombatantState? kaelLive = combat is not null ? HeroStatCalculator.FindHeroCombatant(combat, HeroStatCalculator.KaelHeroId) : null;
        int kaelCurrAp = kaelLive?.CurrentAp ?? game.Party.GetHero(HeroStatCalculator.KaelHeroId)?.CurrentAp ?? 0;
        int kaelMaxAp = kaelLive?.MaxAp ?? session.GetHeroCombatSnapshot(HeroStatCalculator.KaelHeroId).EffectiveMaxAp;

        _costSummaryLabel.Text =
            $"Entry AP: {preview.EntryApCost} ({entryPct}% MaxAP)  •  Kael AP: {kaelCurrAp}/{kaelMaxAp}\n" +
            $"Turn Upkeep: {preview.TurnUpkeepAp} AP/rd ({upkeepPct}%)  •  Entry Strain: +{preview.EstimatedEntryStrainGain}%  •  Turn Strain: +{preview.EstimatedTurnStrainGain}%/rd";

        // 4. Elemental Affinities & Special Catalyst Traits
        string resistStr = preview.ResolvedResistElement.HasValue ? $"{preview.ResolvedResistElement.Value} (0.5x)" : "None";
        string weakStr = preview.ResolvedWeakElement.HasValue ? $"{preview.ResolvedWeakElement.Value} (1.5x)" : "None";
        var traits = new List<string>();
        if (preview.AutoPassesFeralCheck)
        {
            traits.Add("Anchor: Auto-Pass Feral Checks (80-99%)");
        }

        if (preview.EnablesTwoStepCatastrophe)
        {
            traits.Add("Ascend: 2-Step Tier-4 Catastrophe");
        }

        if (preview.BreathCoeffBonus > 0.001)
        {
            traits.Add($"Breath +{preview.BreathCoeffBonus:0.00}");
        }

        if (preview.CatalystBonusCrit > 0.001)
        {
            traits.Add($"Crit +{(int)Math.Round(preview.CatalystBonusCrit * 100)}%");
        }

        if (effectiveCatalyst == "catalyst_invert")
        {
            traits.Add("Invert: PWR<->DEF, INT<->MDEF & Element Flip");
        }

        string traitLine = traits.Count > 0 ? $"\nCatalyst Traits: {string.Join("  |  ", traits)}" : string.Empty;
        _elementSummaryLabel.Text =
            $"Breath Element: {preview.ResolvedElement}  •  Resist: {resistStr}  •  Weak: {weakStr}  •  Counter: {(int)Math.Round(preview.EffectiveCounterRate * 100)}%{traitLine}";

        // 5. Stat Multiplier Comparison Table (HP / ATK / DEF / INT / MDEF / AGL)
        RebuildStatsComparison(session, preview);

        // 6. Unlocked Dragon / Hybrid Skills
        RebuildDragonSkillsList(db, preview);

        // 7. Validation Errors & Disabled Reasons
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
    }

    private void BuildUi()
    {
        if (_uiBuilt)
        {
            return;
        }

        Theme = UiThemeFactory.GetSharedTheme();
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsPreset(LayoutPreset.FullRect);

        // Dimmed backdrop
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
            CustomMinimumSize = new Vector2(1060.0f, 620.0f)
        };
        center.AddChild(modalPanel);

        var rootVBox = new VBoxContainer
        {
            Name = "RootVBox"
        };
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
        hintLbl.AddThemeFontSizeOverride("font_size", 13);
        hintLbl.Modulate = UiThemeFactory.TextMuted;
        headerRow.AddChild(hintLbl);

        rootVBox.AddChild(new HSeparator());

        // Main Split Content (Left: 3 Slot Pickers, Right: Live Preview)
        var bodySplit = new HBoxContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        bodySplit.AddThemeConstantOverride("separation", 12);
        rootVBox.AddChild(bodySplit);

        // Left Column: Slot 1 (Chassis + 5 Bond Hybrids), Slot 2 (Affinity), Slot 3 (Catalyst)
        var leftScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(465.0f, 0.0f),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        bodySplit.AddChild(leftScroll);

        var leftCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        leftCol.AddThemeConstantOverride("separation", 8);
        leftScroll.AddChild(leftCol);

        leftCol.AddChild(CreateSectionHeader("SLOT 1 — CHASSIS (Required)", UiThemeFactory.AntiqueGoldBright));
        _chassisList = new VBoxContainer();
        _chassisList.AddThemeConstantOverride("separation", 4);
        leftCol.AddChild(_chassisList);

        _partnerSection = new VBoxContainer { Visible = false };
        _partnerSection.AddThemeConstantOverride("separation", 4);
        _partnerSection.AddChild(CreateSectionHeader("BOND PARTNER — 5 ALLY-RESONANCE HYBRIDS", UiThemeFactory.DraconicAzure));
        _partnerList = new VBoxContainer();
        _partnerList.AddThemeConstantOverride("separation", 4);
        _partnerSection.AddChild(_partnerList);
        leftCol.AddChild(_partnerSection);

        leftCol.AddChild(CreateSectionHeader("SLOT 2 — AFFINITY (Optional Element & Breath)", UiThemeFactory.StrainOverdrive));
        _affinityList = new VBoxContainer();
        _affinityList.AddThemeConstantOverride("separation", 4);
        leftCol.AddChild(_affinityList);

        leftCol.AddChild(CreateSectionHeader("SLOT 3 — CATALYST (Optional Splice Modifier)", UiThemeFactory.StrainOverburn));
        _catalystList = new VBoxContainer();
        _catalystList.AddThemeConstantOverride("separation", 4);
        leftCol.AddChild(_catalystList);

        bodySplit.AddChild(new VSeparator());

        // Right Column: Live Sprite, Costs, Multipliers, Elements, Skills & Errors
        var rightScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        bodySplit.AddChild(rightScroll);

        var rightCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        rightCol.AddThemeConstantOverride("separation", 8);
        rightScroll.AddChild(rightCol);

        // Top Sprite + Identity Row
        var previewTop = new HBoxContainer();
        previewTop.AddThemeConstantOverride("separation", 12);
        rightCol.AddChild(previewTop);

        _spriteFrame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(146.0f, 146.0f)
        };
        previewTop.AddChild(_spriteFrame);

        _dragonPreviewRect = new TextureRect
        {
            CustomMinimumSize = new Vector2(128.0f, 128.0f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        };
        _spriteFrame.AddChild(_dragonPreviewRect);

        var identityCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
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
        _recipeBadgeLabel.AddThemeFontSizeOverride("font_size", 13);
        identityCol.AddChild(_recipeBadgeLabel);

        _costSummaryLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _costSummaryLabel.AddThemeFontSizeOverride("font_size", 14);
        identityCol.AddChild(_costSummaryLabel);

        _elementSummaryLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _elementSummaryLabel.AddThemeFontSizeOverride("font_size", 13);
        _elementSummaryLabel.Modulate = UiThemeFactory.ParchmentLight;
        identityCol.AddChild(_elementSummaryLabel);

        // Stat Multiplier Comparison Table
        rightCol.AddChild(CreateSectionHeader("STAT MULTIPLIERS & DRAGON PROJECTION (Human -> Dragon)", UiThemeFactory.AntiqueGold));
        var statsPanel = new PanelContainer();
        statsPanel.AddThemeStyleboxOverride("panel", CreateInsetStyle());
        rightCol.AddChild(statsPanel);

        _statsGrid = new GridContainer { Columns = 4 };
        _statsGrid.AddThemeConstantOverride("h_separation", 16);
        _statsGrid.AddThemeConstantOverride("v_separation", 4);
        statsPanel.AddChild(_statsGrid);

        // Unlocked Dragon Skills
        rightCol.AddChild(CreateSectionHeader("UNLOCKED DRAGON / HYBRID ARTS", UiThemeFactory.DraconicAzure));
        _skillsList = new VBoxContainer();
        _skillsList.AddThemeConstantOverride("separation", 4);
        rightCol.AddChild(_skillsList);

        // Validation Errors Banner
        _errorsPanel = new PanelContainer { Visible = false };
        _errorsPanel.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(UiThemeFactory.StrainFeral));
        rightCol.AddChild(_errorsPanel);

        _errorsLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color("#FFD7D7")
        };
        _errorsLabel.AddThemeFontSizeOverride("font_size", 14);
        _errorsPanel.AddChild(_errorsLabel);

        rootVBox.AddChild(new HSeparator());

        // Footer Buttons
        var footerRow = new HBoxContainer();
        footerRow.AddThemeConstantOverride("separation", 10);
        rootVBox.AddChild(footerRow);

        _cancelButton = new Button
        {
            Text = "Cancel [Esc]",
            CustomMinimumSize = new Vector2(150.0f, 40.0f),
            FocusMode = FocusModeEnum.All
        };
        _cancelButton.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            CloseModal();
        };
        footerRow.AddChild(_cancelButton);

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        footerRow.AddChild(spacer);

        _confirmButton = new Button
        {
            Text = "Confirm Splice & Queue Transform",
            CustomMinimumSize = new Vector2(360.0f, 40.0f),
            FocusMode = FocusModeEnum.All
        };
        _confirmButton.Pressed += OnConfirmPressed;
        footerRow.AddChild(_confirmButton);

        _uiBuilt = true;
    }

    private void RebuildSlotSelectors(BalanceDatabase db, GameState game, CombatState? combat, bool isBondSelected)
    {
        ClearContainer(_chassisList);
        ClearContainer(_partnerList);
        ClearContainer(_affinityList);
        ClearContainer(_catalystList);
        _firstFocusableButton = null;

        // Slot 1: Chassis
        foreach (string cid in CanonicalChassisOrder)
        {
            if (!db.Chassis.TryGetValue(cid, out ChassisDefinition? ch))
            {
                continue;
            }

            bool unlocked = game.Party.UnlockedAspectIds.Contains(ch.Id);
            bool selected = string.Equals(SelectedChassisId, ch.Id, StringComparison.Ordinal);
            string lockTag = unlocked ? string.Empty : " [LOCKED]";
            string statsHint = ch.IsBondHybrid
                ? "Merge w/ Front Partner"
                : $"HP {ch.StatMults?.Hp:0.00}x  PWR {ch.StatMults?.Pwr:0.00}x  AGL {ch.StatMults?.Agl:0.00}x";

            Button btn = CreateSelectableRowButton(
                $"{(selected ? "▶ " : "")}{ch.Name}{lockTag}  —  {statsHint}",
                selected,
                unlocked ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextDisabled);
            btn.TooltipText = ch.Description ?? ch.Name;
            string capturedId = ch.Id;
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
            _firstFocusableButton ??= btn;
        }

        // Bond Partner Picker (all 5 Ally-Resonance Hybrids)
        _partnerSection.Visible = isBondSelected;
        if (isBondSelected)
        {
            foreach (string partnerHeroId in CanonicalPartnerOrder)
            {
                if (!db.AllyHybridsByPartnerHeroId.TryGetValue(partnerHeroId, out AllyHybridDefinition? hybrid))
                {
                    continue;
                }

                string heroName = db.Heroes.TryGetValue(partnerHeroId, out HeroDefinition? hDef) ? hDef.Name : partnerHeroId;
                CombatantState? partnerState = combat is not null ? HeroStatCalculator.FindHeroCombatant(combat, partnerHeroId) : null;
                bool inFrontAlive = partnerState is null || (partnerState.IsFrontRow && partnerState.IsAlive && !partnerState.IsMerged);
                string statusTag = partnerState is null
                    ? "Preview"
                    : (!partnerState.IsAlive ? "KO'd" : (!partnerState.IsFrontRow ? "Back Row (Swap First)" : "Front Ready"));
                int bondRank = game.Bonds.GetBondRank(partnerHeroId);
                string rankTag = bondRank >= 2 ? $" • Rank {bondRank} (+0.05 All)" : $" • Rank {bondRank}";
                bool selected = string.Equals(SelectedBondPartnerHeroId, partnerHeroId, StringComparison.Ordinal);

                Button pBtn = CreateSelectableRowButton(
                    $"{(selected ? "▶ " : "")}{heroName} -> {hybrid.Name} [{statusTag}{rankTag}]",
                    selected,
                    inFrontAlive ? UiThemeFactory.DraconicAzure : UiThemeFactory.StrainOverdrive);
                pBtn.TooltipText = hybrid.Description ?? hybrid.Name;
                string capturedPartner = partnerHeroId;
                pBtn.Pressed += () =>
                {
                    ProceduralAudioEngine.Instance?.PlayUiMove();
                    SelectedBondPartnerHeroId = capturedPartner;
                    RefreshPreview();
                };
                _partnerList.AddChild(pBtn);
            }
        }

        // Slot 2: Affinity (None + 4 Elements)
        Button noneAffBtn = CreateSelectableRowButton(
            $"{(string.IsNullOrEmpty(SelectedAffinityId) ? "▶ " : "")}(None — Base Chassis / Partner Element)",
            string.IsNullOrEmpty(SelectedAffinityId),
            UiThemeFactory.TextMuted);
        noneAffBtn.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            SelectedAffinityId = string.Empty;
            RefreshPreview();
        };
        _affinityList.AddChild(noneAffBtn);

        foreach (string aid in CanonicalAffinityOrder)
        {
            if (!db.Affinities.TryGetValue(aid, out AffinityDefinition? aff))
            {
                continue;
            }

            bool unlocked = game.Party.UnlockedAspectIds.Contains(aff.Id);
            bool selected = string.Equals(SelectedAffinityId, aff.Id, StringComparison.Ordinal);
            string lockTag = unlocked ? string.Empty : " [LOCKED]";
            Color elemColor = unlocked ? UiThemeFactory.GetElementColor(aff.Element) : UiThemeFactory.TextDisabled;

            Button btn = CreateSelectableRowButton(
                $"{(selected ? "▶ " : "")}{aff.Name} [{aff.Element}]{lockTag}  •  Res:{aff.ResistElement} / Wk:{aff.WeakElement}",
                selected,
                elemColor);
            btn.TooltipText = aff.Description ?? aff.Name;
            string capturedId = aff.Id;
            btn.Pressed += () =>
            {
                ProceduralAudioEngine.Instance?.PlayUiMove();
                SelectedAffinityId = capturedId;
                RefreshPreview();
            };
            _affinityList.AddChild(btn);
        }

        // Slot 3: Catalyst (None + 3 Catalysts)
        Button noneCatBtn = CreateSelectableRowButton(
            $"{(string.IsNullOrEmpty(SelectedCatalystId) ? "▶ " : "")}(None — Standard Strain & Stats)",
            string.IsNullOrEmpty(SelectedCatalystId),
            UiThemeFactory.TextMuted);
        noneCatBtn.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            SelectedCatalystId = string.Empty;
            RefreshPreview();
        };
        _catalystList.AddChild(noneCatBtn);

        foreach (string catId in CanonicalCatalystOrder)
        {
            if (!db.Catalysts.TryGetValue(catId, out CatalystDefinition? cat))
            {
                continue;
            }

            bool unlocked = game.Party.UnlockedAspectIds.Contains(cat.Id);
            bool selected = string.Equals(SelectedCatalystId, cat.Id, StringComparison.Ordinal);
            string lockTag = unlocked ? string.Empty : " [LOCKED]";
            string summary = cat.InvertsElementAndStats
                ? "Swap PWR<->DEF, INT<->MDEF & Flip Element (+15% Crit)"
                : (cat.EnablesTwoStepCatastrophe
                    ? "+0.15 All Stats, +0.08 Breath, 2-Step Catastrophe"
                    : "Half Entry/Turn Strain & Auto-Pass Feral Checks");
            Color catCol = unlocked ? ParseColor(cat.AuraHex, UiThemeFactory.StrainOverburn) : UiThemeFactory.TextDisabled;

            Button btn = CreateSelectableRowButton(
                $"{(selected ? "▶ " : "")}{cat.Name}{lockTag}  —  {summary}",
                selected,
                catCol);
            btn.TooltipText = cat.Description ?? cat.Name;
            string capturedId = cat.Id;
            btn.Pressed += () =>
            {
                ProceduralAudioEngine.Instance?.PlayUiMove();
                SelectedCatalystId = capturedId;
                RefreshPreview();
            };
            _catalystList.AddChild(btn);
        }
    }

    private void RebuildStatsComparison(GameSession session, AspectSplicePreview preview)
    {
        ClearContainer(_statsGrid);

        AddGridCell("Stat", UiThemeFactory.AntiqueGoldBright, 13);
        AddGridCell("Human", UiThemeFactory.TextMuted, 13);
        AddGridCell("Mult", UiThemeFactory.DraconicAzure, 13);
        AddGridCell("Dragon", UiThemeFactory.ParchmentLight, 13);

        HeroCombatStatSnapshot humanSnap = session.GetHeroCombatSnapshot(HeroStatCalculator.KaelHeroId);
        DragonStatMultipliers m = preview.ResolvedMultipliers;

        AddStatRow("HP", preview.HumanEffectiveMaxHp, m.Hp, preview.DragonMaxHp);
        AddStatRow("ATK (PWR)", (int)Math.Round(humanSnap.EffectivePwr), m.Pwr, preview.EffectiveStats.Pwr);
        AddStatRow("DEF", (int)Math.Round(humanSnap.EffectiveDef), m.Def, preview.EffectiveStats.Def);
        AddStatRow("INT", (int)Math.Round(humanSnap.EffectiveInt), m.Int, preview.EffectiveStats.Int);
        AddStatRow("MDEF", (int)Math.Round(humanSnap.EffectiveMdef), m.Mdef, preview.EffectiveStats.Mdef);
        AddStatRow("AGL", humanSnap.EffectiveAgl, m.Agl, preview.EffectiveAgl);
    }

    private void AddStatRow(string label, int humanVal, double mult, int dragonVal)
    {
        AddGridCell(label, UiThemeFactory.TextLight, 13);
        AddGridCell(humanVal.ToString(), UiThemeFactory.TextMuted, 13);
        Color multCol = mult > 1.001
            ? UiThemeFactory.HpGreen
            : (mult < 0.999 ? UiThemeFactory.StrainFeral : UiThemeFactory.TextLight);
        AddGridCell($"{mult:0.00}x", multCol, 13);
        Color finalCol = dragonVal >= humanVal ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.StrainOverdrive;
        AddGridCell(dragonVal.ToString(), finalCol, 13);
    }

    private void AddGridCell(string text, Color color, int fontSize)
    {
        var lbl = new Label
        {
            Text = text,
            Modulate = color,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        _statsGrid.AddChild(lbl);
    }

    private void RebuildDragonSkillsList(BalanceDatabase db, AspectSplicePreview preview)
    {
        ClearContainer(_skillsList);

        for (int i = 0; i < preview.AvailableSkillIds.Count; i++)
        {
            string skillId = preview.AvailableSkillIds[i];
            if (!db.Skills.TryGetValue(skillId, out SkillDefinition? skill))
            {
                continue;
            }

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

            var card = new PanelContainer();
            card.AddThemeStyleboxOverride("panel", CreateInsetStyle());
            var row = new VBoxContainer();
            card.AddChild(row);

            var title = new Label
            {
                Text = $"{skill.Name}  [{elemText}]  •  {metricText}{strainText}{pierceTag}",
                Modulate = UiThemeFactory.AntiqueGoldBright,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            title.AddThemeFontSizeOverride("font_size", 13);
            row.AddChild(title);

            if (!string.IsNullOrWhiteSpace(skill.Description))
            {
                var desc = new Label
                {
                    Text = skill.Description,
                    Modulate = UiThemeFactory.TextMuted,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart
                };
                desc.AddThemeFontSizeOverride("font_size", 12);
                row.AddChild(desc);
            }

            _skillsList.AddChild(card);
        }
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

    private string FindDefaultFrontBondPartner()
    {
        CombatState? combat = GameSession.Instance?.ActiveCombat;
        if (combat is not null)
        {
            for (int slot = 0; slot < 3; slot++)
            {
                CombatantState? hero = Dracokith.Core.Combat.FormationRules.GetHeroAtSlot(combat, slot);
                if (hero is not null &&
                    hero.IsAlive &&
                    !hero.IsMerged &&
                    !string.Equals(hero.DefinitionId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal))
                {
                    return hero.DefinitionId;
                }
            }
        }

        return CanonicalPartnerOrder[0];
    }

    private static Button CreateSelectableRowButton(string text, bool isSelected, Color accent)
    {
        var btn = new Button
        {
            Text = text,
            Alignment = HorizontalAlignment.Left,
            ClipText = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            FocusMode = FocusModeEnum.All,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0.0f, 34.0f)
        };
        btn.AddThemeFontSizeOverride("font_size", 13);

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
            btn.AddThemeColorOverride("font_color", accent);
        }

        return btn;
    }

    private static Label CreateSectionHeader(string text, Color color)
    {
        var lbl = new Label
        {
            Text = text,
            Modulate = color
        };
        lbl.AddThemeFontSizeOverride("font_size", 13);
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

    private static void ClearContainer(Node container)
    {
        for (int i = container.GetChildCount() - 1; i >= 0; i--)
        {
            Node child = container.GetChild(i);
            if (child.IsQueuedForDeletion())
            {
                continue;
            }

            if (child is CanvasItem ci)
            {
                ci.Visible = false;
            }

            child.QueueFree();
        }
    }
}
