using System.Text;
using Dracokith.App;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// Draws Honest Boss Phase Pips (<c>EnemyDefinition.PhasePips</c>) directly over the focused enemy's HP bar.
/// </summary>
internal sealed partial class EnemyHpPipOverlay : Control
{
    public IReadOnlyList<double> PhasePips { get; set; } = [];

    public override void _Draw()
    {
        if (PhasePips.Count == 0 || Size.X <= 4.0f || Size.Y <= 2.0f)
        {
            return;
        }

        for (int i = 0; i < PhasePips.Count; i++)
        {
            float ratio = (float)Math.Clamp(PhasePips[i], 0.02, 0.98);
            float x = Size.X * ratio;
            DrawLine(new Vector2(x, 0.0f), new Vector2(x, Size.Y), UiThemeFactory.AntiqueGoldBright, 2.0f);
            Vector2[] diamond =
            [
                new Vector2(x, -2.0f),
                new Vector2(x + 4.0f, 3.0f),
                new Vector2(x, 8.0f),
                new Vector2(x - 4.0f, 3.0f)
            ];
            DrawColoredPolygon(diamond, UiThemeFactory.AntiqueGoldBright);
        }
    }
}

/// <summary>
/// Full-viewport transparent canvas (<c>TargetReticleOverlay</c>, <see cref="Control.MouseFilterEnum.Ignore"/>)
/// drawing bouncing gold corner brackets and a downward chevron cursor projected onto live 3D actor bounds
/// during <see cref="CombatUiState.TargetSelect"/> and <see cref="CombatUiState.QuickInspect"/>.
/// </summary>
internal sealed partial class TargetReticleCanvas : Control
{
    private readonly List<ActorScreenProjection> _targets = new(6);
    private Color _reticleColor = UiThemeFactory.AntiqueGoldBright;
    private float _pulseTime;
    private bool _isInspectStyle;

    public override void _Ready()
    {
        Name = "TargetReticleOverlay";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        Visible = false;
    }

    public override void _Process(double delta)
    {
        if (!Visible || _targets.Count == 0)
        {
            return;
        }

        _pulseTime += (float)delta * 5.2f;
        QueueRedraw();
    }

    public void SetTargets(IReadOnlyList<ActorScreenProjection> projections, Color color, bool isInspectStyle)
    {
        _targets.Clear();
        for (int i = 0; i < projections.Count; i++)
        {
            if (projections[i].IsValid)
            {
                _targets.Add(projections[i]);
            }
        }

        _reticleColor = color;
        _isInspectStyle = isInspectStyle;
        Visible = _targets.Count > 0;
        QueueRedraw();
    }

    public void ClearTargets()
    {
        _targets.Clear();
        Visible = false;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!Visible || _targets.Count == 0)
        {
            return;
        }

        float bob = MathF.Sin(_pulseTime) * 5.0f;
        float expand = 4.0f + (MathF.Sin(_pulseTime * 0.85f) * 2.5f);
        Color glowCol = new(_reticleColor.R, _reticleColor.G, _reticleColor.B, 0.35f);
        Color shadowCol = new(0.04f, 0.05f, 0.08f, 0.85f);

        for (int i = 0; i < _targets.Count; i++)
        {
            ActorScreenProjection p = _targets[i];
            Rect2 b = p.ScreenBounds.Grow(expand);
            float arm = Math.Clamp(Math.Min(b.Size.X, b.Size.Y) * 0.24f, 10.0f, 22.0f);

            // Soft corner bracket framing around the 3D billboard bounds
            DrawBracketCorner(new Vector2(b.Position.X, b.Position.Y), new Vector2(1, 0), new Vector2(0, 1), arm, _reticleColor, shadowCol);
            DrawBracketCorner(new Vector2(b.End.X, b.Position.Y), new Vector2(-1, 0), new Vector2(0, 1), arm, _reticleColor, shadowCol);
            DrawBracketCorner(new Vector2(b.Position.X, b.End.Y), new Vector2(1, 0), new Vector2(0, -1), arm, _reticleColor, shadowCol);
            DrawBracketCorner(new Vector2(b.End.X, b.End.Y), new Vector2(-1, 0), new Vector2(0, -1), arm, _reticleColor, shadowCol);

            // Bouncing BoF-style downward pointer diamond/chevron above actor head
            Vector2 tip = new(p.Head.X, Math.Max(60.0f, b.Position.Y - 8.0f + bob));
            Vector2[] chevron =
            [
                tip,
                tip + new Vector2(-11.0f, -15.0f),
                tip + new Vector2(0.0f, -10.0f),
                tip + new Vector2(11.0f, -15.0f)
            ];
            Vector2[] chevronShadow =
            [
                tip + new Vector2(0.0f, 2.0f),
                tip + new Vector2(-12.5f, -15.0f),
                tip + new Vector2(0.0f, -9.0f),
                tip + new Vector2(12.5f, -15.0f)
            ];
            DrawColoredPolygon(chevronShadow, shadowCol);
            DrawColoredPolygon(chevron, _isInspectStyle ? UiThemeFactory.DraconicAzure : _reticleColor);

            // Subtle ellipse ring at feet
            DrawArc(p.Feet, Math.Clamp(b.Size.X * 0.36f, 18.0f, 48.0f), 0.0f, Mathf.Tau, 24, glowCol, 2.0f);
        }
    }

    private void DrawBracketCorner(Vector2 corner, Vector2 dirX, Vector2 dirY, float len, Color col, Color shadow)
    {
        Vector2 offset = new(1.0f, 1.0f);
        DrawLine(corner + offset, corner + (dirX * len) + offset, shadow, 4.0f);
        DrawLine(corner + offset, corner + (dirY * len) + offset, shadow, 4.0f);
        DrawLine(corner, corner + (dirX * len), col, 2.5f);
        DrawLine(corner, corner + (dirY * len), col, 2.5f);
    }
}

/// <summary>
/// Manages the 3 on-stage targeting/inspection controls (<c>TargetReticleOverlay</c>,
/// <c>EnemyTargetNameplate</c>, and <c>CombatQuickInspectPopover</c>) inside a transparent FullRect layer.
/// </summary>
internal sealed partial class CombatTargetingOverlayWidget : Control
{
    public event Action<int>? QuickInspectCycleRequested;
    public event Action? QuickInspectCloseRequested;

    private TargetReticleCanvas _reticleCanvas = null!;

    // Compact EnemyTargetNameplate (TargetSelect only)
    private PanelContainer _nameplate = null!;
    private Label _npTitleLabel = null!;
    private Label _npHpLabel = null!;
    private ProgressBar _npHpBar = null!;
    private EnemyHpPipOverlay _npPipOverlay = null!;
    private Label _npAffinitiesLabel = null!;
    private Label _npStatusBadgeLabel = null!;

    // Free Scan QuickInspect Popover (QuickInspect only)
    private PanelContainer _inspectPopover = null!;
    private Label _inspectTitleLabel = null!;
    private ProgressBar _inspectHpBar = null!;
    private EnemyHpPipOverlay _inspectPipOverlay = null!;
    private Label _inspectHpValueLabel = null!;
    private RichTextLabel _inspectBodyRich = null!;
    private Label _inspectFooterHintLabel = null!;
    private Button _inspectPrevButton = null!;
    private Button _inspectNextButton = null!;
    private Button _inspectCloseButton = null!;

    private bool _built;

    public Control ReticleOverlay => _reticleCanvas;
    public PanelContainer TargetNameplate => _nameplate;
    public PanelContainer QuickInspectPopover => _inspectPopover;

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

        Name = "CombatTargetingLayer";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);

        // 1. TargetReticleOverlay (non-occluding custom-draw canvas)
        _reticleCanvas = new TargetReticleCanvas();
        AddChild(_reticleCanvas);

        // 2. Compact Floating EnemyTargetNameplate (TargetSelect only)
        _nameplate = new PanelContainer
        {
            Name = "EnemyTargetNameplate",
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(296.0f, 82.0f)
        };
        _nameplate.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatGlassPanelStyle(alpha: 0.92f, border: UiThemeFactory.AntiqueGoldBright, padH: 10, padV: 6));
        AddChild(_nameplate);

        var npCol = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        npCol.AddThemeConstantOverride("separation", 3);
        _nameplate.AddChild(npCol);

        var npHdr = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        npHdr.AddThemeConstantOverride("separation", 6);
        npCol.AddChild(npHdr);

        _npTitleLabel = new Label
        {
            Text = "Enemy",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = UiThemeFactory.AntiqueGoldBright,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _npTitleLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatPrimaryFontSize);
        npHdr.AddChild(_npTitleLabel);

        _npHpLabel = new Label
        {
            Text = "100%",
            HorizontalAlignment = HorizontalAlignment.Right,
            Modulate = UiThemeFactory.ParchmentLight,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _npHpLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        npHdr.AddChild(_npHpLabel);

        var npBarWrap = new Control
        {
            CustomMinimumSize = new Vector2(272.0f, 14.0f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        npCol.AddChild(npBarWrap);

        _npHpBar = new ProgressBar
        {
            MinValue = 0.0,
            MaxValue = 100.0,
            Value = 100.0,
            ShowPercentage = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _npHpBar.SetAnchorsPreset(LayoutPreset.FullRect);
        _npHpBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(UiThemeFactory.StrainFeral));
        npBarWrap.AddChild(_npHpBar);

        _npPipOverlay = new EnemyHpPipOverlay
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        _npPipOverlay.SetAnchorsPreset(LayoutPreset.FullRect);
        npBarWrap.AddChild(_npPipOverlay);

        _npAffinitiesLabel = new Label
        {
            Text = string.Empty,
            Modulate = UiThemeFactory.ParchmentWarm,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _npAffinitiesLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        npCol.AddChild(_npAffinitiesLabel);

        _npStatusBadgeLabel = new Label
        {
            Text = string.Empty,
            Modulate = UiThemeFactory.DraconicAzure,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _npStatusBadgeLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        npCol.AddChild(_npStatusBadgeLabel);

        // 3. Free Scan CombatQuickInspectPopover (QuickInspect only)
        _inspectPopover = new PanelContainer
        {
            Name = "CombatQuickInspectPopover",
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(432.0f, 292.0f)
        };
        _inspectPopover.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatInspectStyle(UiThemeFactory.DraconicAzure));
        AddChild(_inspectPopover);

        var insCol = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        insCol.AddThemeConstantOverride("separation", 6);
        _inspectPopover.AddChild(insCol);

        var insHdr = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        insHdr.AddThemeConstantOverride("separation", 6);
        insCol.AddChild(insHdr);

        _inspectTitleLabel = new Label
        {
            Text = "Scan — Enemy",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = UiThemeFactory.DraconicAzure,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _inspectTitleLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatHeaderFontSize);
        insHdr.AddChild(_inspectTitleLabel);

        _inspectPrevButton = new Button
        {
            Name = "BtnInspectPrev",
            Text = "◄",
            CustomMinimumSize = new Vector2(34.0f, 28.0f),
            FocusMode = FocusModeEnum.None
        };
        _inspectPrevButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        _inspectPrevButton.Pressed += () => QuickInspectCycleRequested?.Invoke(-1);
        insHdr.AddChild(_inspectPrevButton);

        _inspectNextButton = new Button
        {
            Name = "BtnInspectNext",
            Text = "►",
            CustomMinimumSize = new Vector2(34.0f, 28.0f),
            FocusMode = FocusModeEnum.None
        };
        _inspectNextButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        _inspectNextButton.Pressed += () => QuickInspectCycleRequested?.Invoke(1);
        insHdr.AddChild(_inspectNextButton);

        _inspectCloseButton = new Button
        {
            Name = "BtnInspectClose",
            Text = "✕",
            CustomMinimumSize = new Vector2(34.0f, 28.0f),
            FocusMode = FocusModeEnum.None
        };
        _inspectCloseButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        _inspectCloseButton.Pressed += () => QuickInspectCloseRequested?.Invoke();
        insHdr.AddChild(_inspectCloseButton);

        // Exact HP bar + Honest Phase Pips
        var insHpWrap = new Control
        {
            CustomMinimumSize = new Vector2(400.0f, 20.0f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        insCol.AddChild(insHpWrap);

        _inspectHpBar = new ProgressBar
        {
            MinValue = 0.0,
            MaxValue = 100.0,
            Value = 100.0,
            ShowPercentage = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _inspectHpBar.SetAnchorsPreset(LayoutPreset.FullRect);
        _inspectHpBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(UiThemeFactory.StrainFeral));
        insHpWrap.AddChild(_inspectHpBar);

        _inspectPipOverlay = new EnemyHpPipOverlay
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        _inspectPipOverlay.SetAnchorsPreset(LayoutPreset.FullRect);
        insHpWrap.AddChild(_inspectPipOverlay);

        _inspectHpValueLabel = new Label
        {
            Text = "HP 0/0",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Modulate = UiThemeFactory.TextLight,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _inspectHpValueLabel.SetAnchorsPreset(LayoutPreset.FullRect);
        _inspectHpValueLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        insHpWrap.AddChild(_inspectHpValueLabel);

        _inspectBodyRich = new RichTextLabel
        {
            BbcodeEnabled = true,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            ScrollActive = true
        };
        _inspectBodyRich.AddThemeFontSizeOverride("normal_font_size", UiThemeFactory.CombatBodyFontSize);
        _inspectBodyRich.AddThemeFontSizeOverride("bold_font_size", UiThemeFactory.CombatBodyFontSize);
        insCol.AddChild(_inspectBodyRich);

        _inspectFooterHintLabel = new Label
        {
            Text = "[←/→] Cycle Foe   •   [Esc / I / Right-Click] Close (0 AP, Free)",
            Modulate = UiThemeFactory.TextMuted,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _inspectFooterHintLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        insCol.AddChild(_inspectFooterHintLabel);

        _built = true;
    }

    public void HideAll()
    {
        if (!_built)
        {
            return;
        }

        _reticleCanvas.ClearTargets();
        _nameplate.Visible = false;
        _inspectPopover.Visible = false;
    }

    public void ShowTargetSelection(
        IReadOnlyList<ActorScreenProjection> projections,
        ActorScreenProjection primaryAnchor,
        Vector2 clampedNameplateTopLeft,
        string actionTitle,
        CombatantState? focusedEnemy,
        CombatantState? focusedAlly,
        bool isAoE,
        bool isAllyGroup,
        GameState game,
        BalanceDatabase db)
    {
        EnsureBuilt();
        _inspectPopover.Visible = false;

        Color reticleCol = isAllyGroup ? UiThemeFactory.HpGreen : UiThemeFactory.AntiqueGoldBright;
        _reticleCanvas.SetTargets(projections, reticleCol, isInspectStyle: false);

        _nameplate.Visible = true;
        _nameplate.Position = clampedNameplateTopLeft;

        if (isAoE && !isAllyGroup)
        {
            _npTitleLabel.Text = $"{actionTitle}  →  All Living Enemies";
            _npHpLabel.Text = $"{projections.Count} Targets";
            _npHpBar.MaxValue = 100.0;
            _npHpBar.Value = 100.0;
            _npHpBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(UiThemeFactory.StrainOverdrive));
            _npPipOverlay.PhasePips = [];
            _npPipOverlay.QueueRedraw();
            _npAffinitiesLabel.Text = "Affects every living enemy on stage.";
            _npStatusBadgeLabel.Text = string.Empty;
            _npStatusBadgeLabel.Visible = false;
            return;
        }

        if (isAllyGroup)
        {
            if (isAoE || focusedAlly is null)
            {
                _npTitleLabel.Text = $"{actionTitle}  →  Allies";
                _npHpLabel.Text = $"{projections.Count} Allies";
                _npHpBar.MaxValue = 100.0;
                _npHpBar.Value = 100.0;
                _npHpBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(UiThemeFactory.HpGreen));
                _npPipOverlay.PhasePips = [];
                _npPipOverlay.QueueRedraw();
                _npAffinitiesLabel.Text = "Applies to highlighted party members.";
                _npStatusBadgeLabel.Visible = false;
                return;
            }

            int maxHp = Math.Max(1, focusedAlly.EffectiveMaxHp);
            _npTitleLabel.Text = $"{focusedAlly.DisplayName}  (Lv {focusedAlly.Level})";
            _npHpLabel.Text = $"{focusedAlly.CurrentHp}/{maxHp} HP";
            _npHpBar.MaxValue = maxHp;
            _npHpBar.Value = Math.Clamp(focusedAlly.CurrentHp, 0, maxHp);
            _npHpBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(UiThemeFactory.HpGreen));
            _npPipOverlay.PhasePips = [];
            _npPipOverlay.QueueRedraw();
            _npAffinitiesLabel.Text = $"AP {focusedAlly.CurrentAp}/{focusedAlly.MaxAp}  •  {(focusedAlly.IsFrontRow ? "Front Row" : "Back Row")}";
            string st = CombatHudFormatters.BuildCompactStatusString(focusedAlly);
            _npStatusBadgeLabel.Text = st;
            _npStatusBadgeLabel.Visible = !string.IsNullOrWhiteSpace(st);
            return;
        }

        if (focusedEnemy is not null)
        {
            int maxHp = Math.Max(1, focusedEnemy.EffectiveMaxHp);
            _npTitleLabel.Text = $"{focusedEnemy.DisplayName}  Lv{focusedEnemy.Level}";
            _npHpLabel.Text = focusedEnemy.IsScanned
                ? $"{focusedEnemy.CurrentHp}/{maxHp}"
                : $"{(int)Math.Ceiling(100.0 * focusedEnemy.CurrentHp / maxHp)}%";
            _npHpBar.MaxValue = maxHp;
            _npHpBar.Value = Math.Clamp(focusedEnemy.CurrentHp, 0, maxHp);
            _npHpBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(UiThemeFactory.StrainFeral));

            IReadOnlyList<double> pips = db.Enemies.TryGetValue(focusedEnemy.DefinitionId, out EnemyDefinition? eDef)
                ? eDef.PhasePips
                : [];
            _npPipOverlay.PhasePips = pips;
            _npPipOverlay.QueueRedraw();

            string affText = focusedEnemy.IsScanned
                ? CombatHudFormatters.FormatCompactEnemyWeakResist(focusedEnemy)
                : (game.Progression.HasFeature(CanonicalFeatureFlags.ScanCodex)
                    ? "Press [I / X] for Free Scan"
                    : "Choose target and confirm");
            _npAffinitiesLabel.Text = string.IsNullOrWhiteSpace(affText) ? "Balanced elemental profile" : affText;

            var badges = new List<string>();
            if (focusedEnemy.FlatBarrierValue > 0) badges.Add($"Barrier {focusedEnemy.FlatBarrierValue}");
            if (focusedEnemy.DisruptThreshold > 0) badges.Add($"Stagger {focusedEnemy.DisruptMeter}/{focusedEnemy.DisruptThreshold}");
            if (focusedEnemy.IsChargingUltimate) badges.Add("⚠ CHARGING!");
            if (eDef is not null && game.Progression.HasFeature(CanonicalFeatureFlags.ScanCodex))
            {
                IReadOnlyList<SkillInsightStatus> runes = SkillCodexEngine.GetEnemyAzureRuneStatuses(game, db, eDef);
                for (int r = 0; r < runes.Count; r++)
                {
                    if (!runes[r].IsLearned)
                    {
                        badges.Add($"✦ Rune {runes[r].CurrentPips}/{runes[r].RequiredPips}");
                        break;
                    }
                }
            }

            _npStatusBadgeLabel.Text = string.Join("  •  ", badges);
            _npStatusBadgeLabel.Visible = badges.Count > 0;
        }
    }

    public void ShowQuickInspect(
        ScanActionResult scan,
        CombatantState enemy,
        ActorScreenProjection projection,
        Vector2 clampedPopoverTopLeft,
        int livingEnemyCount,
        InputDeviceMode deviceMode,
        BalanceDatabase db)
    {
        EnsureBuilt();
        _nameplate.Visible = false;

        if (projection.IsValid)
        {
            _reticleCanvas.SetTargets([projection], UiThemeFactory.DraconicAzure, isInspectStyle: true);
        }
        else
        {
            _reticleCanvas.ClearTargets();
        }

        _inspectPopover.Position = clampedPopoverTopLeft;
        _inspectPopover.Visible = true;

        _inspectTitleLabel.Text = $"Free Scan — {scan.EnemyName} (Lv {enemy.Level})";
        _inspectPrevButton.Visible = livingEnemyCount > 1;
        _inspectNextButton.Visible = livingEnemyCount > 1;

        int maxHp = Math.Max(1, scan.MaxHp);
        _inspectHpBar.MaxValue = maxHp;
        _inspectHpBar.Value = Math.Clamp(scan.CurrentHp, 0, maxHp);
        _inspectHpValueLabel.Text = $"HP {scan.CurrentHp} / {maxHp}";
        _inspectPipOverlay.PhasePips = scan.PhasePips;
        _inspectPipOverlay.QueueRedraw();

        var sb = new StringBuilder();
        if (scan.PhasePips.Count > 0)
        {
            string pipPcts = string.Join(", ", scan.PhasePips.Select(p => $"{(int)Math.Round(p * 100)}%"));
            sb.AppendLine($"[b]Honest Phase Pips:[/b] Phase {scan.CurrentPhaseIndex + 1} / {scan.PhasePips.Count + 1}  (Transitions at {pipPcts})");
        }

        sb.AppendLine($"[b]Affinities:[/b] {CombatHudFormatters.EscapeBbCode(CombatHudFormatters.FormatEnemyAffinities(scan.ElementAffinities))}");

        string barrierText = scan.FlatBarrierValue > 0
            ? $"[color=#6EEBFF]Flat Barrier {scan.FlatBarrierValue} (Use Pierce / Catastrophe)[/color]"
            : "None";
        string disruptText = scan.DisruptThreshold > 0
            ? $"{scan.DisruptMeter} / {scan.DisruptThreshold}"
            : "—";
        sb.AppendLine($"[b]Barrier:[/b] {barrierText}   •   [b]Disrupt:[/b] {disruptText}");

        if (enemy.IsChargingUltimate)
        {
            sb.AppendLine("[color=#E84747][b]⚠ Telegraph:[/b] Charging Ultimate! Disrupt or Guard now![/color]");
        }

        string statusLine = CombatHudFormatters.BuildCompactStatusString(enemy);
        if (!string.IsNullOrWhiteSpace(statusLine))
        {
            sb.AppendLine($"[b]Statuses:[/b] {CombatHudFormatters.EscapeBbCode(statusLine)}");
        }

        if (scan.AzureRuneSkills.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("[color=#38D4E8][b]✦ Azure Rune Learnable Arts:[/b][/color]");
            for (int i = 0; i < scan.AzureRuneSkills.Count; i++)
            {
                SkillInsightStatus rune = scan.AzureRuneSkills[i];
                string skillName = db.Skills.TryGetValue(rune.SkillId, out SkillDefinition? sk) ? sk.Name : rune.SkillId;
                string progress = rune.IsLearned
                    ? "[color=#49C66D]LEARNED ✓[/color]"
                    : $"[color=#F7D47A]{rune.CurrentPips}/{rune.RequiredPips} Insight Pips[/color] (Guard or hit Weakness)";
                sb.AppendLine($"  • {CombatHudFormatters.EscapeBbCode(skillName)} — {progress}");
            }
        }

        _inspectBodyRich.Text = sb.ToString();
        _inspectFooterHintLabel.Text = deviceMode == InputDeviceMode.Gamepad
            ? "[←/→] Cycle Foe   •   [B / X] Close (0 AP, Free)"
            : "[←/→] Cycle Foe   •   [Esc / I / Right-Click] Close (0 AP, Free)";
    }

    public Vector2 GetNameplateSize() =>
        _built && _nameplate.Size.X > 10.0f ? _nameplate.Size : new Vector2(296.0f, 88.0f);

    public Vector2 GetInspectPopoverSize() =>
        _built && _inspectPopover.Size.X > 10.0f ? _inspectPopover.Size : new Vector2(432.0f, 292.0f);
}
