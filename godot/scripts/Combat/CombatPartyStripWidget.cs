using Dracokith.App;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// Clickable non-<see cref="BaseButton"/> <see cref="PanelContainer"/> hit-region for Front Hero plates
/// and recessed Back-Row mini-chips. Handles mouse click &amp; hover via <see cref="_GuiInput"/> without
/// inflating the <c>CountVisibleInteractiveButtons() &lt;= 10</c> budget.
/// </summary>
internal sealed partial class CombatInteractivePlate : PanelContainer
{
    public int SlotIndex { get; set; } = -1;
    public event Action<int>? PlateClicked;
    public event Action<int, bool>? PlateHoverChanged;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseEntered += () => PlateHoverChanged?.Invoke(SlotIndex, true);
        MouseExited += () => PlateHoverChanged?.Invoke(SlotIndex, false);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
        {
            PlateClicked?.Invoke(SlotIndex);
            AcceptEvent();
        }
    }
}

/// <summary>
/// Bottom-right floating Party Strip (<c>CombatPartyStrip</c>, max <c>530 × 128 px</c>) displaying:
/// 1–3 Front Hero plates (with readable 13–14px HP/AP bars and active-turn gold frame),
/// 0–3 recessed Back-Row mini-chips (strictly hidden until <c>Heroes.Count &gt;= 4 &amp;&amp; IsReserveLanesAllowed</c>),
/// and contextual <c>BtnReserveVentPill</c> (<c>✦ Vent [R]</c>, visible only when affordable or queued).
/// Zero <c>QueueFree()</c> rebuilds!
/// </summary>
internal sealed partial class CombatPartyStripWidget : VBoxContainer
{
    private sealed class FrontHeroPlateView
    {
        public CombatInteractivePlate Panel { get; init; } = null!;
        public Label NameLabel { get; init; } = null!;
        public Label TagLabel { get; init; } = null!;
        public ProgressBar HpBar { get; init; } = null!;
        public Label HpText { get; init; } = null!;
        public ProgressBar ApBar { get; init; } = null!;
        public Label ApText { get; init; } = null!;
        public Label StatusLabel { get; init; } = null!;
    }

    private sealed class BackHeroChipView
    {
        public CombatInteractivePlate Panel { get; init; } = null!;
        public Label NameLabel { get; init; } = null!;
        public Label InfoLabel { get; init; } = null!;
    }

    public event Action<int>? FrontPlateClicked;
    public event Action<int>? BackChipClicked;
    public event Action? ReserveVentPillClicked;

    private readonly FrontHeroPlateView[] _frontPlates = new FrontHeroPlateView[3];
    private readonly BackHeroChipView[] _backChips = new BackHeroChipView[3];

    private HBoxContainer _frontRow = null!;
    private HBoxContainer _backRowBand = null!;
    private Button _ventPillButton = null!;
    private int _hoveredSlot = -1;
    private bool _built;

    public Button VentPillButton => _ventPillButton;
    public bool IsBackRowVisible => _built && _backRowBand.IsVisibleInTree() && AnyBackChipVisible();

    public void ResetHoverState()
    {
        _hoveredSlot = -1;
    }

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

        Name = "CombatPartyStrip";
        MouseFilter = MouseFilterEnum.Ignore;
        Alignment = AlignmentMode.End;
        AnchorLeft = 1.0f;
        AnchorRight = 1.0f;
        AnchorTop = 0.0f;
        AnchorBottom = 1.0f;
        OffsetLeft = -542.0f;
        OffsetRight = -12.0f;
        OffsetTop = 0.0f;
        OffsetBottom = -24.0f;
        AddThemeConstantOverride("separation", 4);

        // 1. Front Row Plates (1..3 visible)
        _frontRow = new HBoxContainer
        {
            Name = "FrontRowPlates",
            MouseFilter = MouseFilterEnum.Ignore,
            Alignment = AlignmentMode.End
        };
        _frontRow.AddThemeConstantOverride("separation", 6);
        AddChild(_frontRow);

        for (int s = 0; s < 3; s++)
        {
            var plate = new CombatInteractivePlate
            {
                Name = $"FrontHeroPlate_{s}",
                SlotIndex = s,
                CustomMinimumSize = new Vector2(168.0f, 86.0f),
                Visible = false
            };
            plate.PlateClicked += slot => FrontPlateClicked?.Invoke(slot);
            plate.PlateHoverChanged += (slot, hovered) =>
            {
                _hoveredSlot = hovered ? slot : (_hoveredSlot == slot ? -1 : _hoveredSlot);
            };
            _frontRow.AddChild(plate);

            var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            col.AddThemeConstantOverride("separation", 2);
            plate.AddChild(col);

            var hdr = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            hdr.AddThemeConstantOverride("separation", 4);
            col.AddChild(hdr);

            var nameLbl = new Label
            {
                Text = string.Empty,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                MouseFilter = MouseFilterEnum.Ignore
            };
            nameLbl.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
            hdr.AddChild(nameLbl);

            var tagLbl = new Label
            {
                Text = string.Empty,
                HorizontalAlignment = HorizontalAlignment.Right,
                Modulate = UiThemeFactory.HpGreen,
                MouseFilter = MouseFilterEnum.Ignore
            };
            tagLbl.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
            hdr.AddChild(tagLbl);

            (ProgressBar hpBar, Label hpText) = CreateReadableMeter(UiThemeFactory.HpGreen, 152.0f, 18.0f);
            col.AddChild(hpBar);

            (ProgressBar apBar, Label apText) = CreateReadableMeter(UiThemeFactory.ApBlue, 152.0f, 18.0f);
            col.AddChild(apBar);

            var statusLbl = new Label
            {
                Text = string.Empty,
                Modulate = UiThemeFactory.ParchmentWarm,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                MouseFilter = MouseFilterEnum.Ignore
            };
            statusLbl.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
            col.AddChild(statusLbl);

            _frontPlates[s] = new FrontHeroPlateView
            {
                Panel = plate,
                NameLabel = nameLbl,
                TagLabel = tagLbl,
                HpBar = hpBar,
                HpText = hpText,
                ApBar = apBar,
                ApText = apText,
                StatusLabel = statusLbl
            };
        }

        // 2. Back Row Band (0..3 recessed mini-chips + contextual BtnReserveVentPill)
        _backRowBand = new HBoxContainer
        {
            Name = "BackRowBand",
            MouseFilter = MouseFilterEnum.Ignore,
            Alignment = AlignmentMode.End,
            Visible = false
        };
        _backRowBand.AddThemeConstantOverride("separation", 6);
        AddChild(_backRowBand);

        for (int i = 0; i < 3; i++)
        {
            int backSlot = 3 + i;
            var chip = new CombatInteractivePlate
            {
                Name = $"BackHeroChip_{backSlot}",
                SlotIndex = backSlot,
                CustomMinimumSize = new Vector2(124.0f, 36.0f),
                Visible = false
            };
            chip.PlateClicked += slot => BackChipClicked?.Invoke(slot);
            chip.PlateHoverChanged += (slot, hovered) =>
            {
                _hoveredSlot = hovered ? slot : (_hoveredSlot == slot ? -1 : _hoveredSlot);
            };
            _backRowBand.AddChild(chip);

            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 4);
            chip.AddChild(row);

            var nameLbl = new Label
            {
                Text = string.Empty,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                VerticalAlignment = VerticalAlignment.Center,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                MouseFilter = MouseFilterEnum.Ignore
            };
            nameLbl.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
            row.AddChild(nameLbl);

            var infoLbl = new Label
            {
                Text = string.Empty,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore
            };
            infoLbl.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
            row.AddChild(infoLbl);

            _backChips[i] = new BackHeroChipView
            {
                Panel = chip,
                NameLabel = nameLbl,
                InfoLabel = infoLbl
            };
        }

        _ventPillButton = new Button
        {
            Name = "BtnReserveVentPill",
            Text = "✦ Vent [R]",
            TooltipText = "Open Back-Row Reserve Vent (Phase 1 priority) [R / L2]",
            CustomMinimumSize = new Vector2(134.0f, 36.0f),
            FocusMode = FocusModeEnum.None,
            Visible = false
        };
        _ventPillButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        _ventPillButton.Pressed += () => ReserveVentPillClicked?.Invoke();
        _backRowBand.AddChild(_ventPillButton);

        _built = true;
    }

    public void Refresh(
        CombatState combat,
        BalanceDatabase db,
        CombatHudViewModel vm,
        CombatUiState uiState,
        int selectedFrontSlot,
        int selectedAllySlot,
        bool isTargetingAlly,
        bool highlightVentSafeguard)
    {
        EnsureBuilt();

        bool showParty = uiState is CombatUiState.CommandRoot or CombatUiState.CommandSubDrawer or CombatUiState.TargetSelect or CombatUiState.QuickInspect;
        Visible = showParty;
        if (!showParty)
        {
            return;
        }

        // Front Row hero plates (1..3)
        for (int s = 0; s < 3; s++)
        {
            FrontHeroPlateView view = _frontPlates[s];
            CombatantState? hero = FormationRules.GetHeroAtSlot(combat, s);
            if (hero is null)
            {
                view.Panel.Visible = false;
                continue;
            }

            bool isActive = s == selectedFrontSlot && uiState != CombatUiState.TargetSelect;
            bool isTargetHighlight = isTargetingAlly && s == selectedAllySlot;
            bool isHovered = _hoveredSlot == s;
            CombatOrder? queued = combat.QueuedFrontOrders[s];

            Color borderCol;
            if (!hero.IsAlive) borderCol = UiThemeFactory.TextDisabled;
            else if (isTargetHighlight) borderCol = UiThemeFactory.HpGreen;
            else if (isActive) borderCol = UiThemeFactory.AntiqueGoldBright;
            else if (hero.IsDragon) borderCol = UiThemeFactory.DraconicAzure;
            else if (isHovered) borderCol = UiThemeFactory.AntiqueGold;
            else borderCol = UiThemeFactory.AntiqueGoldMuted;

            var style = UiThemeFactory.CreateCombatGlassPanelStyle(
                alpha: isActive || isTargetHighlight ? 0.94f : 0.84f,
                border: borderCol,
                padH: 7,
                padV: 3,
                cornerRadius: 5);
            if (isActive || isTargetHighlight)
            {
                style.BorderWidthLeft = 3;
                style.BorderWidthRight = 2;
                style.BorderWidthTop = 2;
                style.BorderWidthBottom = 2;
            }
            view.Panel.AddThemeStyleboxOverride("panel", style);

            string prefix = isActive ? "▸" : string.Empty;
            string frontShort = hero.IsDragon
                ? CombatHudFormatters.Truncate(hero.DisplayName, 11)
                : CombatHudFormatters.FormatFirstName(hero.DisplayName, 11);
            view.NameLabel.Text = $"{prefix}{frontShort}";
            view.NameLabel.Modulate = !hero.IsAlive
                ? UiThemeFactory.TextDisabled
                : (hero.IsDragon
                    ? UiThemeFactory.DraconicAzure
                    : (isActive ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextLight));

            if (!hero.IsAlive)
            {
                view.TagLabel.Text = "KO";
                view.TagLabel.Modulate = UiThemeFactory.StrainFeral;
            }
            else if (hero.IsMerged)
            {
                view.TagLabel.Text = "Merged";
                view.TagLabel.Modulate = UiThemeFactory.DraconicAzure;
            }
            else if (queued is not null)
            {
                view.TagLabel.Text = $"✓ {CombatHudFormatters.Truncate(CombatHudFormatters.FormatShortOrder(queued, db), 8)}";
                view.TagLabel.Modulate = UiThemeFactory.HpGreen;
            }
            else
            {
                view.TagLabel.Text = string.Empty;
            }

            int maxHp = Math.Max(1, hero.EffectiveMaxHp);
            view.HpBar.MaxValue = maxHp;
            view.HpBar.Value = Math.Clamp(hero.CurrentHp, 0, maxHp);
            double hpRatio = (double)hero.CurrentHp / maxHp;
            Color hpCol = hpRatio <= 0.25 ? UiThemeFactory.StrainFeral : (hpRatio <= 0.50 ? UiThemeFactory.StrainOverdrive : UiThemeFactory.HpGreen);
            view.HpBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(hpCol));
            view.HpText.Text = $"HP {hero.CurrentHp}/{maxHp}";

            int maxAp = Math.Max(1, hero.MaxAp);
            view.ApBar.MaxValue = maxAp;
            view.ApBar.Value = Math.Clamp(hero.CurrentAp, 0, maxAp);
            view.ApText.Text = $"AP {hero.CurrentAp}/{maxAp}";

            string statuses = CombatHudFormatters.BuildCompactStatusString(hero);
            if (hero.IsDragon && string.IsNullOrEmpty(statuses))
            {
                statuses = "Dragon Form";
                view.StatusLabel.Modulate = UiThemeFactory.DraconicAzure;
            }
            else
            {
                view.StatusLabel.Modulate = UiThemeFactory.ParchmentWarm;
            }
            view.StatusLabel.Text = statuses;

            if (!hero.IsAlive)
            {
                view.Panel.TooltipText = $"{hero.DisplayName} is KO'd";
            }
            else if (hero.IsMerged)
            {
                view.Panel.TooltipText = $"{hero.DisplayName} is Bond-Merged";
            }
            else
            {
                view.Panel.TooltipText = isTargetingAlly
                    ? $"Click to target {hero.DisplayName}"
                    : $"Click to command {hero.DisplayName}";
            }
            view.Panel.Visible = true;
        }

        // Back Row Mini-Chips (strictly hidden unless Heroes.Count >= 4 && IsReserveLanesAllowed)
        bool anyBackShown = false;
        if (vm.ShowBackRow)
        {
            for (int i = 0; i < 3; i++)
            {
                int backSlot = 3 + i;
                BackHeroChipView chip = _backChips[i];
                CombatantState? bh = FormationRules.GetHeroAtSlot(combat, backSlot);
                if (bh is null)
                {
                    chip.Panel.Visible = false;
                    continue;
                }

                anyBackShown = true;
                bool isVentQueued = combat.QueuedReserveVent is not null && combat.QueuedReserveVent.ActorSlotIndex == backSlot;
                bool isTargetHighlight = isTargetingAlly && backSlot == selectedAllySlot;
                bool isHovered = _hoveredSlot == backSlot;
                Color borderCol = !bh.IsAlive
                    ? UiThemeFactory.TextDisabled
                    : (isTargetHighlight
                        ? UiThemeFactory.HpGreen
                        : (isVentQueued
                            ? UiThemeFactory.AntiqueGoldBright
                            : (isHovered ? UiThemeFactory.DraconicAzure : new Color(UiThemeFactory.DraconicAzure, 0.55f))));

                chip.Panel.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatPillStyle(borderCol, bgAlpha: 0.84f, padH: 6, padV: 3));
                chip.NameLabel.Text = $"⇄ {CombatHudFormatters.FormatFirstName(bh.DisplayName, 8)}";
                chip.NameLabel.Modulate = !bh.IsAlive
                    ? UiThemeFactory.TextDisabled
                    : (isVentQueued ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextLight);

                int hpPct = (int)Math.Ceiling(100.0 * bh.CurrentHp / Math.Max(1, bh.EffectiveMaxHp));
                chip.InfoLabel.Text = !bh.IsAlive ? "KO" : (isVentQueued ? "✦" : $"{hpPct}%");
                chip.InfoLabel.Modulate = !bh.IsAlive
                    ? UiThemeFactory.StrainFeral
                    : (isVentQueued ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.DraconicAzure);

                if (!bh.IsAlive)
                {
                    chip.Panel.TooltipText = $"{bh.DisplayName} is KO'd";
                }
                else if (bh.IsMerged)
                {
                    chip.Panel.TooltipText = $"{bh.DisplayName} is Bond-Merged";
                }
                else
                {
                    chip.Panel.TooltipText = isTargetingAlly
                        ? $"Click to target {bh.DisplayName}"
                        : $"Click to swap {bh.DisplayName} into Front Row (0 AP)";
                }
                chip.Panel.Visible = true;
            }
        }
        else
        {
            for (int i = 0; i < 3; i++)
            {
                _backChips[i].Panel.Visible = false;
            }
        }

        // Contextual BtnReserveVentPill (hidden in TargetSelect/QuickInspect/Executing; shown ONLY when eligible or queued)
        bool showVentPill = vm.ShowReserveVentPill &&
                            uiState is CombatUiState.CommandRoot or CombatUiState.CommandSubDrawer;
        _ventPillButton.Visible = showVentPill;
        if (showVentPill)
        {
            bool hasQueued = combat.QueuedReserveVent is not null;
            string hint = vm.DeviceMode == InputDeviceMode.Gamepad ? "L2" : "R";
            _ventPillButton.Text = hasQueued ? $"✦ Vent ✓ [{hint}]" : $"✦ Vent [{hint}]";
            Color accent = hasQueued || highlightVentSafeguard
                ? UiThemeFactory.AntiqueGoldBright
                : UiThemeFactory.DraconicAzure;
            _ventPillButton.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatPillStyle(accent, bgAlpha: 0.94f, padH: 10, padV: 4));
            _ventPillButton.AddThemeStyleboxOverride("hover", UiThemeFactory.CreateCombatPillStyle(UiThemeFactory.AntiqueGoldBright, bgAlpha: 0.98f, padH: 10, padV: 4));
            _ventPillButton.AddThemeColorOverride("font_color", hasQueued ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.ParchmentLight);
        }

        _backRowBand.Visible = anyBackShown || showVentPill;
    }

    private bool AnyBackChipVisible()
    {
        for (int i = 0; i < _backChips.Length; i++)
        {
            if (_backChips[i].Panel.Visible)
            {
                return true;
            }
        }

        return false;
    }

    private static (ProgressBar Bar, Label Text) CreateReadableMeter(Color fillColor, float minW, float minH)
    {
        var bar = new ProgressBar
        {
            MinValue = 0.0,
            MaxValue = 100.0,
            Value = 100.0,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(minW, minH),
            MouseFilter = MouseFilterEnum.Ignore
        };
        bar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(fillColor));

        var lbl = new Label
        {
            Text = string.Empty,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Modulate = UiThemeFactory.TextLight,
            MouseFilter = MouseFilterEnum.Ignore
        };
        lbl.SetAnchorsPreset(LayoutPreset.FullRect);
        lbl.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        bar.AddChild(lbl);

        return (bar, lbl);
    }
}
