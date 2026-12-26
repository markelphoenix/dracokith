using Dracokith.App;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// Hollow 2.5px BoF IV color-coded peripheral rim around the viewport edges:
/// Green (Opening Ambush EX), Blue (Standard Speed), Red (Enemy Leads / Boss Charging Ultimate).
/// Non-occluding (<see cref="Control.MouseFilterEnum.Ignore"/>).
/// </summary>
internal sealed partial class CombatPeripheralRim : Control
{
    private Color _rimColor = UiThemeFactory.RimSpeedBlue;
    private float _pulsePhase;
    private bool _pulseAlert;

    public override void _Ready()
    {
        Name = "CombatPeripheralRim";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    public override void _Process(double delta)
    {
        if (!Visible || !_pulseAlert)
        {
            return;
        }

        _pulsePhase += (float)delta * 4.5f;
        QueueRedraw();
    }

    public void SetRimState(Color rimColor, bool pulseAlert)
    {
        bool changed = _rimColor != rimColor || _pulseAlert != pulseAlert;
        _rimColor = rimColor;
        _pulseAlert = pulseAlert;
        if (changed)
        {
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (Size.X <= 8.0f || Size.Y <= 8.0f)
        {
            return;
        }

        float alpha = _pulseAlert ? 0.58f + (0.28f * MathF.Sin(_pulsePhase)) : 0.62f;
        var col = new Color(_rimColor.R, _rimColor.G, _rimColor.B, alpha);
        DrawRect(new Rect2(1.0f, 1.0f, Size.X - 2.0f, Size.Y - 2.0f), col, filled: false, width: 2.5f);
    }
}

/// <summary>
/// Draws the 50% Overdrive / 80% Feral Brink threshold ticks and reserved-Strain preview stripe
/// directly over the Strain <see cref="ProgressBar"/>.
/// </summary>
internal sealed partial class StrainTickOverlay : Control
{
    public int ActiveStrain { get; set; }
    public int ReservedStrain { get; set; }

    public override void _Draw()
    {
        if (Size.X <= 4.0f || Size.Y <= 2.0f)
        {
            return;
        }

        if (ReservedStrain > 0 && ActiveStrain > 0)
        {
            float availX = Size.X * Math.Clamp((ActiveStrain - ReservedStrain) / 100.0f, 0.0f, 1.0f);
            float activeX = Size.X * Math.Clamp(ActiveStrain / 100.0f, 0.0f, 1.0f);
            if (activeX > availX + 1.0f)
            {
                var rect = new Rect2(availX, 2.0f, activeX - availX, Math.Max(2.0f, Size.Y - 4.0f));
                DrawRect(rect, new Color(0.98f, 0.95f, 0.72f, 0.55f), filled: true);
                DrawRect(rect, UiThemeFactory.AntiqueGoldBright, filled: false, width: 1.5f);
            }
        }

        float x50 = Size.X * 0.50f;
        float x80 = Size.X * 0.80f;
        DrawLine(new Vector2(x50, 0.0f), new Vector2(x50, Size.Y), UiThemeFactory.StrainOverdrive, 2.0f);
        DrawLine(new Vector2(x80, 0.0f), new Vector2(x80, Size.Y), UiThemeFactory.StrainFeral, 2.0f);
    }
}

/// <summary>
/// Dynamic arcade <c>N HIT!</c> Combo Counter floating below the top-right cluster during active chains in
/// <see cref="CombatUiState.Executing"/>. Kept as a sibling of <c>CombatTopStrip</c> so top chrome height
/// stays strictly <c>&lt;= 54px</c> while occlusion telemetry honestly includes it whenever visible.
/// </summary>
internal sealed partial class CombatComboCounterWidget : PanelContainer
{
    private Label _hitsLabel = null!;
    private Label _detailLabel = null!;
    private bool _built;

    public override void _Ready()
    {
        EnsureBuilt();
    }

    public void EnsureBuilt()
    {
        if (_built)
        {
            return;
        }

        Name = "CombatComboCounter";
        MouseFilter = MouseFilterEnum.Ignore;
        AnchorLeft = 1.0f;
        AnchorRight = 1.0f;
        AnchorTop = 0.0f;
        AnchorBottom = 0.0f;
        OffsetLeft = -232.0f;
        OffsetRight = -12.0f;
        OffsetTop = 56.0f;
        OffsetBottom = 114.0f;
        CustomMinimumSize = new Vector2(204.0f, 54.0f);
        AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(UiThemeFactory.AntiqueGoldBright, bgAlpha: 0.92f, padH: 10, padV: 4));
        Visible = false;

        var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 1);
        AddChild(vbox);

        _hitsLabel = new Label
        {
            Text = "2 HIT!",
            HorizontalAlignment = HorizontalAlignment.Right,
            Modulate = UiThemeFactory.AntiqueGoldBright,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _hitsLabel.AddThemeFontSizeOverride("font_size", 18);
        vbox.AddChild(_hitsLabel);

        _detailLabel = new Label
        {
            Text = string.Empty,
            HorizontalAlignment = HorizontalAlignment.Right,
            Modulate = UiThemeFactory.ParchmentLight,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _detailLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        vbox.AddChild(_detailLabel);

        _built = true;
    }

    public void ShowCombo(int hitCount, int cumulativeDamage, string comboName)
    {
        EnsureBuilt();
        if (hitCount <= 0 && string.IsNullOrWhiteSpace(comboName))
        {
            Visible = false;
            return;
        }

        _hitsLabel.Text = $"{Math.Max(2, hitCount)} HIT!";
        string namePart = string.IsNullOrWhiteSpace(comboName) ? "Chain" : CombatHudFormatters.Truncate(comboName, 18);
        _detailLabel.Text = cumulativeDamage > 0 ? $"{namePart} • {cumulativeDamage:N0}" : namePart;
        Visible = true;
    }

    public void HideCombo()
    {
        if (_built)
        {
            Visible = false;
        }
    }
}

/// <summary>
/// Slim floating top strip (<c>&lt;= 50px</c> bottom edge) housing pooled <c>CombatInitiativeRibbon</c>
/// with live Chain Bracket glow, 1-line <c>CombatActionBanner</c>, contextual <c>CombatStrainPill</c>,
/// and compact Speed / Log utility buttons. Zero <c>QueueFree()</c> rebuilds!
/// </summary>
internal sealed partial class CombatTopStripWidget : Control
{
    private sealed class PooledRibbonChip
    {
        public PanelContainer Panel { get; init; } = null!;
        public TextureRect Portrait { get; init; } = null!;
        public Label NameLabel { get; init; } = null!;
    }

    private const int MaxPooledTurnChips = 10;

    public event Action? SpeedToggleClicked;
    public event Action? LogToggleClicked;

    private readonly PooledRibbonChip[] _turnChips = new PooledRibbonChip[MaxPooledTurnChips];

    private PanelContainer _initiativeRibbon = null!;
    private Label _roundBadgeLabel = null!;
    private PanelContainer _ventRibbonChip = null!;
    private Label _ventRibbonLabel = null!;
    private PanelContainer _chainTagChip = null!;
    private Label _chainTagLabel = null!;

    private PanelContainer _actionBanner = null!;
    private Label _actionBannerLabel = null!;

    private PanelContainer _strainPill = null!;
    private ProgressBar _strainBar = null!;
    private StrainTickOverlay _strainTickOverlay = null!;
    private Label _strainValueLabel = null!;

    private PanelContainer _utilityPill = null!;
    private Button _speedButton = null!;
    private Button _logButton = null!;

    private bool _built;

    public PanelContainer StrainPillPanel => _strainPill;
    public PanelContainer InitiativeRibbonPanel => _initiativeRibbon;
    public PanelContainer ActionBannerPanel => _actionBanner;
    public Button SpeedButton => _speedButton;
    public Button LogButton => _logButton;

    public override void _Ready()
    {
        EnsureBuilt();
    }

    public void EnsureBuilt()
    {
        if (_built)
        {
            return;
        }

        Name = "CombatTopStrip";
        MouseFilter = MouseFilterEnum.Ignore;
        AnchorLeft = 0.0f;
        AnchorRight = 1.0f;
        AnchorTop = 0.0f;
        AnchorBottom = 0.0f;
        OffsetLeft = 0.0f;
        OffsetRight = 0.0f;
        OffsetTop = 4.0f;
        OffsetBottom = 50.0f;
        CustomMinimumSize = new Vector2(0.0f, 46.0f);

        // 1. Floating Top-Left Initiative Ribbon (pooled, zero QueueFree)
        _initiativeRibbon = new PanelContainer
        {
            Name = "CombatInitiativeRibbon",
            MouseFilter = MouseFilterEnum.Stop,
            AnchorLeft = 0.0f,
            AnchorRight = 0.0f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = 10.0f,
            OffsetTop = 0.0f,
            OffsetBottom = 44.0f,
            CustomMinimumSize = new Vector2(160.0f, 44.0f)
        };
        _initiativeRibbon.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(UiThemeFactory.RimSpeedBlue, bgAlpha: 0.88f, padH: 8, padV: 4));
        AddChild(_initiativeRibbon);

        var ribbonRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        ribbonRow.AddThemeConstantOverride("separation", 5);
        _initiativeRibbon.AddChild(ribbonRow);

        _roundBadgeLabel = new Label
        {
            Text = "R1",
            VerticalAlignment = VerticalAlignment.Center,
            Modulate = UiThemeFactory.AntiqueGoldBright,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _roundBadgeLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        ribbonRow.AddChild(_roundBadgeLabel);

        // Pre-allocated Phase-1 Reserve Vent ribbon chip
        _ventRibbonChip = new PanelContainer
        {
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _ventRibbonChip.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(UiThemeFactory.DraconicAzure, bgAlpha: 0.92f, padH: 6, padV: 2));
        _ventRibbonLabel = new Label
        {
            Text = "✦ Vent",
            Modulate = UiThemeFactory.DraconicAzure,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _ventRibbonLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        _ventRibbonChip.AddChild(_ventRibbonLabel);
        ribbonRow.AddChild(_ventRibbonChip);

        // Pre-allocated turn order chips
        for (int i = 0; i < MaxPooledTurnChips; i++)
        {
            var chipPanel = new PanelContainer
            {
                Visible = false,
                MouseFilter = MouseFilterEnum.Ignore
            };
            chipPanel.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(UiThemeFactory.AntiqueGoldMuted, bgAlpha: 0.84f, padH: 5, padV: 2));

            var chipHBox = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            chipHBox.AddThemeConstantOverride("separation", 4);
            chipPanel.AddChild(chipHBox);

            var portrait = new TextureRect
            {
                CustomMinimumSize = new Vector2(18.0f, 22.0f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore
            };
            ProceduralSpriteFactory.ApplyNearestFilter(portrait);
            chipHBox.AddChild(portrait);

            var nameLbl = new Label
            {
                Text = string.Empty,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore
            };
            nameLbl.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
            chipHBox.AddChild(nameLbl);

            ribbonRow.AddChild(chipPanel);
            _turnChips[i] = new PooledRibbonChip
            {
                Panel = chipPanel,
                Portrait = portrait,
                NameLabel = nameLbl
            };
        }

        // Pre-allocated Chain Bracket tag chip
        _chainTagChip = new PanelContainer
        {
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _chainTagChip.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(UiThemeFactory.AntiqueGoldBright, bgAlpha: 0.94f, padH: 7, padV: 2));
        _chainTagLabel = new Label
        {
            Text = string.Empty,
            VerticalAlignment = VerticalAlignment.Center,
            Modulate = UiThemeFactory.AntiqueGoldBright,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _chainTagLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        _chainTagChip.AddChild(_chainTagLabel);
        ribbonRow.AddChild(_chainTagChip);

        // 2. Top-Center 1-Line Execution Action Banner (hidden except Executing / urgent callout)
        _actionBanner = new PanelContainer
        {
            Name = "CombatActionBanner",
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = -256.0f,
            OffsetRight = 256.0f,
            OffsetTop = 2.0f,
            OffsetBottom = 42.0f,
            CustomMinimumSize = new Vector2(360.0f, 38.0f)
        };
        _actionBanner.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(UiThemeFactory.AntiqueGoldBright, bgAlpha: 0.92f, padH: 14, padV: 4));
        AddChild(_actionBanner);

        _actionBannerLabel = new Label
        {
            Text = string.Empty,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Modulate = UiThemeFactory.ParchmentLight,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _actionBannerLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatPrimaryFontSize);
        _actionBanner.AddChild(_actionBannerLabel);

        // 3. Top-Right Floating Cluster: Progressive Strain Pill + Utility Pill (Speed & Log)
        var rightCluster = new HBoxContainer
        {
            Name = "TopRightCluster",
            MouseFilter = MouseFilterEnum.Ignore,
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = -356.0f,
            OffsetRight = -10.0f,
            OffsetTop = 0.0f,
            OffsetBottom = 44.0f,
            Alignment = BoxContainer.AlignmentMode.End
        };
        rightCluster.AddThemeConstantOverride("separation", 6);
        AddChild(rightCluster);

        _strainPill = new PanelContainer
        {
            Name = "CombatStrainPill",
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(214.0f, 44.0f)
        };
        _strainPill.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(UiThemeFactory.StrainHarmonic, bgAlpha: 0.88f, padH: 8, padV: 4));
        rightCluster.AddChild(_strainPill);

        var strainRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        strainRow.AddThemeConstantOverride("separation", 6);
        _strainPill.AddChild(strainRow);

        var strainTitle = new Label
        {
            Text = "Strain",
            VerticalAlignment = VerticalAlignment.Center,
            Modulate = UiThemeFactory.ParchmentWarm,
            MouseFilter = MouseFilterEnum.Ignore
        };
        strainTitle.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        strainRow.AddChild(strainTitle);

        var strainBarWrap = new Control
        {
            CustomMinimumSize = new Vector2(88.0f, 18.0f),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore
        };
        strainRow.AddChild(strainBarWrap);

        _strainBar = new ProgressBar
        {
            MinValue = 0.0,
            MaxValue = 100.0,
            Value = 0.0,
            ShowPercentage = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _strainBar.SetAnchorsPreset(LayoutPreset.FullRect);
        strainBarWrap.AddChild(_strainBar);

        _strainTickOverlay = new StrainTickOverlay
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        _strainTickOverlay.SetAnchorsPreset(LayoutPreset.FullRect);
        strainBarWrap.AddChild(_strainTickOverlay);

        _strainValueLabel = new Label
        {
            Text = "0%",
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            CustomMinimumSize = new Vector2(46.0f, 0.0f),
            Modulate = UiThemeFactory.StrainHarmonic,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _strainValueLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        strainRow.AddChild(_strainValueLabel);

        _utilityPill = new PanelContainer
        {
            Name = "TopUtilityPill",
            MouseFilter = MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(118.0f, 44.0f)
        };
        _utilityPill.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(UiThemeFactory.AntiqueGoldMuted, bgAlpha: 0.86f, padH: 6, padV: 4));
        rightCluster.AddChild(_utilityPill);

        var utilRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        utilRow.AddThemeConstantOverride("separation", 4);
        _utilityPill.AddChild(utilRow);

        _speedButton = new Button
        {
            Name = "BtnCombatSpeed",
            Text = "1x",
            TooltipText = "Cycle Combat Speed (1x / 2x / 4x) [V / R2]",
            CustomMinimumSize = new Vector2(56.0f, 32.0f),
            FocusMode = FocusModeEnum.None
        };
        _speedButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        _speedButton.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatCommandRowStyle(false, UiThemeFactory.AntiqueGold));
        _speedButton.AddThemeStyleboxOverride("hover", UiThemeFactory.CreateCombatCommandRowStyle(true, UiThemeFactory.AntiqueGoldBright));
        _speedButton.Pressed += () => SpeedToggleClicked?.Invoke();
        utilRow.AddChild(_speedButton);

        _logButton = new Button
        {
            Name = "BtnCombatLog",
            Text = "☰",
            TooltipText = "Toggle Combat Log [L / Select]",
            CustomMinimumSize = new Vector2(42.0f, 32.0f),
            FocusMode = FocusModeEnum.None
        };
        _logButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        _logButton.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatCommandRowStyle(false, UiThemeFactory.DraconicAzure));
        _logButton.AddThemeStyleboxOverride("hover", UiThemeFactory.CreateCombatCommandRowStyle(true, UiThemeFactory.DraconicAzure));
        _logButton.Pressed += () => LogToggleClicked?.Invoke();
        utilRow.AddChild(_logButton);

        _built = true;
    }

    public (Color RimColor, bool PulseAlert) Refresh(
        CombatState combat,
        BalanceDatabase db,
        CombatHudViewModel vm,
        RoundInitiativePreview preview,
        CombatUiState uiState,
        int speedMultiplier,
        bool isLogOpen)
    {
        EnsureBuilt();

        // Compute BoF IV color-coded rim (Green Ambush EX / Red Enemy Alert or Boss Charging / Blue Speed)
        bool bossCharging = false;
        for (int i = 0; i < combat.Enemies.Count; i++)
        {
            if (combat.Enemies[i].IsAlive && combat.Enemies[i].IsChargingUltimate)
            {
                bossCharging = true;
                break;
            }
        }

        bool enemyLeads = preview.Ribbon.Count > 0 && !preview.Ribbon[0].IsPlayer;
        Color rimColor;
        bool pulseAlert = false;
        if (combat.IsAmbushEx && combat.RoundNumber == 1)
        {
            rimColor = UiThemeFactory.RimAmbushGreen;
        }
        else if (bossCharging || enemyLeads)
        {
            rimColor = UiThemeFactory.RimAlertRed;
            pulseAlert = bossCharging;
        }
        else
        {
            rimColor = UiThemeFactory.RimSpeedBlue;
        }

        Visible = uiState != CombatUiState.BattleSummary;

        // 1. Initiative Ribbon visibility & state dimming
        bool showRibbon = uiState is CombatUiState.CommandRoot or CombatUiState.CommandSubDrawer or CombatUiState.TargetSelect or CombatUiState.QuickInspect;
        _initiativeRibbon.Visible = showRibbon;
        _initiativeRibbon.Modulate = uiState == CombatUiState.QuickInspect
            ? new Color(0.75f, 0.75f, 0.80f, 0.85f)
            : Colors.White;

        if (showRibbon)
        {
            _initiativeRibbon.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(rimColor, bgAlpha: 0.88f, padH: 8, padV: 4));
            _roundBadgeLabel.Text = combat.IsAmbushEx && combat.RoundNumber == 1
                ? "EX!"
                : $"R{combat.RoundNumber}";
            _roundBadgeLabel.Modulate = combat.IsAmbushEx && combat.RoundNumber == 1
                ? UiThemeFactory.RimAmbushGreen
                : UiThemeFactory.AntiqueGoldBright;

            // Phase-1 Reserve Vent chip
            bool hasVentChip = combat.QueuedReserveVent is not null && !string.IsNullOrWhiteSpace(combat.QueuedReserveVent.SkillId);
            if (hasVentChip)
            {
                CombatantState? vActor = FormationRules.GetHeroAtSlot(combat, combat.QueuedReserveVent!.ActorSlotIndex);
                _ventRibbonLabel.Text = $"✦ {CombatHudFormatters.FormatFirstName(vActor?.DisplayName ?? "Vent", 8)}";
                _ventRibbonChip.Visible = true;
            }
            else
            {
                _ventRibbonChip.Visible = false;
            }

            bool hasChainChip = vm.ShowElementalCombos && preview.ChainBrackets.Count > 0;

            // Pooled turn chips (capped cleanly so total width stays well clear of top-right cluster at x = 924)
            int maxChips = (hasVentChip && hasChainChip)
                ? 4
                : (hasChainChip || hasVentChip ? 5 : 7);
            int visibleCount = Math.Min(Math.Min(preview.Ribbon.Count, MaxPooledTurnChips), maxChips);
            for (int i = 0; i < MaxPooledTurnChips; i++)
            {
                PooledRibbonChip chip = _turnChips[i];
                if (i >= visibleCount)
                {
                    chip.Panel.Visible = false;
                    continue;
                }

                InitiativeRibbonEntry entry = preview.Ribbon[i];
                bool inChain = vm.ShowElementalCombos && entry.ChainBracketId.HasValue;
                Color borderCol = entry.IsPlayer
                    ? (inChain ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.DraconicAzure)
                    : UiThemeFactory.StrainFeral;

                chip.Panel.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(borderCol, bgAlpha: inChain ? 0.94f : 0.84f, padH: 5, padV: 2));

                string actorDefId = ResolveActorDefinitionId(combat, entry);
                chip.Portrait.Texture = entry.IsPlayer
                    ? ProceduralSpriteFactory.GetHeroSprite(actorDefId, db)
                    : ProceduralSpriteFactory.GetEnemySprite(actorDefId);

                string shortName = entry.IsPlayer
                    ? CombatHudFormatters.FormatFirstName(entry.DisplayName, 8)
                    : CombatHudFormatters.Truncate(entry.DisplayName, 8);
                bool isActiveActor = entry.IsPlayer && entry.SlotOrEnemyIndex == vm.ActiveFrontSlot;
                chip.NameLabel.Text = inChain ? $"⚡{shortName}" : shortName;
                chip.NameLabel.Modulate = !entry.IsPlayer
                    ? new Color("#FFCACA")
                    : (isActiveActor || inChain ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextLight);
                chip.Panel.Visible = true;
            }

            // Glowing live Chain Bracket summary chip
            if (hasChainChip)
            {
                ComboBracketPreview leadBracket = preview.ChainBrackets[0];
                Color bracketCol = CombatHudFormatters.GetComboResolutionColor(leadBracket.HighestResolutionType);
                _chainTagChip.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(bracketCol, bgAlpha: 0.94f, padH: 7, padV: 2));
                _chainTagLabel.Text = CombatHudFormatters.FormatBracketPreviewTag(leadBracket);
                _chainTagLabel.Modulate = bracketCol.Lightened(0.15f);
                _chainTagChip.Visible = true;
            }
            else
            {
                _chainTagChip.Visible = false;
            }

            _initiativeRibbon.ResetSize();
            if (_initiativeRibbon.Size.X > 760.0f)
            {
                _initiativeRibbon.Size = new Vector2(760.0f, 44.0f);
            }
        }

        // 2. Action Banner (hidden outside Executing unless explicitly shown as transient banner)
        if (uiState != CombatUiState.Executing && !_transientBannerActive)
        {
            _actionBanner.Visible = false;
        }

        // 3. Progressive Strain Pill
        _strainPill.Visible = vm.ShowStrainPill && uiState != CombatUiState.BattleSummary;
        if (_strainPill.Visible)
        {
            Color bandCol = UiThemeFactory.GetStrainBandColor(combat.CurrentStrainBand);
            _strainPill.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(bandCol, bgAlpha: 0.88f, padH: 8, padV: 4));
            _strainBar.Value = Math.Clamp(combat.ActiveStrain, 0, 100);
            _strainBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(bandCol));
            _strainTickOverlay.ActiveStrain = combat.ActiveStrain;
            _strainTickOverlay.ReservedStrain = combat.ReservedStrain;
            _strainTickOverlay.QueueRedraw();

            _strainValueLabel.Text = combat.ReservedStrain > 0
                ? $"{combat.AvailableStrain}%"
                : $"{combat.ActiveStrain}%";
            _strainValueLabel.Modulate = bandCol.Lightened(0.15f);
            _strainPill.TooltipText = combat.ReservedStrain > 0
                ? $"Dragon Strain: {combat.ActiveStrain}% ({combat.AvailableStrain}% available after queued arts) — {combat.CurrentStrainBand}"
                : $"Dragon Strain: {combat.ActiveStrain}% — {combat.CurrentStrainBand}";
        }

        // 4. Utility Pill (Speed & Log)
        _speedButton.Text = $"{Math.Max(1, speedMultiplier)}x";
        _logButton.AddThemeColorOverride("font_color", isLogOpen ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextLight);

        return (rimColor, pulseAlert);
    }

    private bool _transientBannerActive;

    public void ShowActionBanner(string text, Color accentColor, bool isTransientNotice = false)
    {
        EnsureBuilt();
        if (string.IsNullOrWhiteSpace(text))
        {
            _actionBanner.Visible = false;
            _transientBannerActive = false;
            return;
        }

        _transientBannerActive = isTransientNotice;
        _actionBanner.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(accentColor, bgAlpha: 0.94f, padH: 14, padV: 4));
        _actionBannerLabel.Text = text;
        _actionBannerLabel.Modulate = accentColor.Lightened(0.35f);
        _actionBanner.Visible = true;
    }

    public void HideActionBanner()
    {
        _transientBannerActive = false;
        if (_built)
        {
            _actionBanner.Visible = false;
        }
    }

    private static string ResolveActorDefinitionId(CombatState combat, InitiativeRibbonEntry entry)
    {
        if (entry.IsPlayer)
        {
            for (int i = 0; i < combat.Heroes.Count; i++)
            {
                if (string.Equals(combat.Heroes[i].Id, entry.ActorId, StringComparison.Ordinal))
                {
                    return combat.Heroes[i].DefinitionId;
                }
            }

            return HeroStatCalculator.KaelHeroId;
        }

        for (int i = 0; i < combat.Enemies.Count; i++)
        {
            if (string.Equals(combat.Enemies[i].Id, entry.ActorId, StringComparison.Ordinal))
            {
                return combat.Enemies[i].DefinitionId;
            }
        }

        return combat.Enemies.Count > 0 ? combat.Enemies[0].DefinitionId : "enemy_thorn_boar";
    }
}
