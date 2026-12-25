using System.Text;
using Dracokith.App;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// Full 4-Phase reactive Combat HUD for <c>dracokith</c> (1280x720, Keyboard/Mouse + Gamepad focusable):
/// Top-edge Initiative Ribbon with glowing Chain Brackets, prominent Dragon Strain Gauge (0–100% + Reserved),
/// Enemy Tactical Strip (Honest Phase Pips, Flat Barrier, Disrupt Meter, Free Scan Azure Rune Insight Pips,
/// Practice Golem Mode switcher), 6-Hero Party Strip (3 Front + 3 Back w/ 0-cost Swap), Phase 0 Command Deck,
/// Dedicated Phase-1 Back-Row Reserve Vent selector, scrollable Event Ticker / Exact Math Log, and
/// Victory/Defeat Summary Banner.
/// </summary>
public partial class CombatHudController : Control
{
    private enum CommandSubMode
    {
        Root,
        Skills,
        KithArt,
        Items
    }

    private sealed partial class EnemyHpPipOverlay : Control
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

    private sealed partial class StrainTickOverlay : Control
    {
        public int ActiveStrain { get; set; }
        public int ReservedStrain { get; set; }

        public override void _Draw()
        {
            if (Size.X <= 4.0f || Size.Y <= 2.0f)
            {
                return;
            }

            // Reserved Strain striped preview band on right edge of current fill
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

            // 50% Overdrive and 80% Feral Brink threshold ticks
            float x50 = Size.X * 0.50f;
            float x80 = Size.X * 0.80f;
            DrawLine(new Vector2(x50, 0.0f), new Vector2(x50, Size.Y), UiThemeFactory.StrainOverdrive, 2.0f);
            DrawLine(new Vector2(x80, 0.0f), new Vector2(x80, Size.Y), UiThemeFactory.StrainFeral, 2.0f);
        }
    }

    public event Action<int>? FrontSlotSelected;
    public event Action<int>? EnemyTargetSelected;
    public event Action<int, int>? SlotSwapRequested;
    public event Action<FormationType>? FormationSwitchRequested;
    public event Action<int>? FreeScanRequested;
    public event Action<int, CombatOrder>? FrontOrderQueued;
    public event Action<int>? FrontOrderCleared;
    public event Action<string, string>? ReserveVentQueued;
    public event Action? ReserveVentCleared;
    public event Action? OpenAspectLoomRequested;
    public event Action? ExecuteRoundRequested;
    public event Action? ToggleSpeedRequested;
    public event Action<string>? PracticeGolemModeChanged;
    public event Action? PracticeRetreatRequested;
    public event Action? BattleEndConfirmed;

    private bool _uiBuilt;
    private CommandSubMode _subMode = CommandSubMode.Root;
    private int _swapSourceSlot = -1;
    private float _inlineBannerTimer;

    // Top Strip: Initiative Ribbon + Strain Gauge
    private Label _phaseRoundLabel = null!;
    private HBoxContainer _ribbonContainer = null!;
    private Label _chainPreviewSummaryLabel = null!;
    private ProgressBar _strainBar = null!;
    private StrainTickOverlay _strainTickOverlay = null!;
    private Label _strainValueLabel = null!;
    private Label _strainBandLabel = null!;
    private Button _speedButton = null!;
    private Button _mathLogToggleButton = null!;

    // Upper-Left: Enemy Tactical Strip + Practice Golem Bar
    private VBoxContainer _enemyListContainer = null!;
    private PanelContainer _golemPanel = null!;
    private HBoxContainer _golemButtonsRow = null!;
    private Label _golemTelemetryLabel = null!;

    // Upper-Right: Combo Counter + Event Ticker / Math Log
    private PanelContainer _comboBannerPanel = null!;
    private Label _comboBannerLabel = null!;
    private PanelContainer _inlineBannerPanel = null!;
    private Label _inlineBannerLabel = null!;
    private PanelContainer _tickerPanel = null!;
    private Label _tickerHeaderLabel = null!;
    private RichTextLabel _tickerRichText = null!;

    // Bottom-Left: 6-Hero Party Strip (3 Front + 3 Back)
    private VBoxContainer _frontPartyList = null!;
    private VBoxContainer _backPartyList = null!;
    private Label _swapModeHintLabel = null!;

    // Bottom-Center: Phase 0 Command Deck
    private Label _activeHeroHeaderLabel = null!;
    private HBoxContainer _formationBar = null!;
    private Button _scanButton = null!;
    private Button _targetCycleButton = null!;
    private Button _allyTargetCycleButton = null!;
    private VBoxContainer _commandContentBox = null!;
    private Button? _defaultCommandButton;
    private Button? _subPanelBackButton;

    // Bottom-Right: Dedicated Back-Row Reserve Vent Panel + Execute Round
    private Label _ventStatusLabel = null!;
    private VBoxContainer _ventListBox = null!;
    private Button _clearVentButton = null!;
    private Button _executeRoundButton = null!;

    // Post-Battle Summary Modal
    private Control _summaryOverlay = null!;
    private Label _summaryTitleLabel = null!;
    private RichTextLabel _summaryBodyRich = null!;
    private Button _summaryConfirmButton = null!;

    private readonly List<string> _tickerLines = [];
    private CombatState? _lastCombat;
    private GameState? _lastGame;
    private BalanceDatabase? _lastDb;
    private bool _lastIsResolving;

    public int SelectedFrontSlot { get; private set; }
    public int SelectedEnemyIndex { get; private set; }
    public int SelectedAllySlot { get; private set; }
    public int SwapSourceSlot => _swapSourceSlot;
    public bool IsExactMathLogVisible { get; private set; }
    public bool IsSummaryVisible => _uiBuilt && _summaryOverlay.Visible;
    public RoundInitiativePreview? LastInitiativePreview { get; private set; }

    public override void _Ready()
    {
        BuildUi();
    }

    public override void _Process(double delta)
    {
        if (_inlineBannerTimer > 0.0f)
        {
            _inlineBannerTimer -= (float)delta;
            if (_inlineBannerTimer <= 0.0f && _uiBuilt)
            {
                _inlineBannerPanel.Visible = false;
            }
        }
    }

    /// <summary>
    /// Selects a Front-Row hero slot [0..2] for command entry and resets command sub-menus.
    /// </summary>
    public void SelectFrontSlot(int slotIndex)
    {
        SelectedFrontSlot = Math.Clamp(slotIndex, 0, 2);
        _subMode = CommandSubMode.Root;
        FrontSlotSelected?.Invoke(SelectedFrontSlot);
        if (_lastCombat is not null && _lastGame is not null && _lastDb is not null)
        {
            RefreshAll(_lastCombat, _lastGame, _lastDb, _lastIsResolving);
            GrabDefaultCommandFocus();
        }
    }

    /// <summary>
    /// Selects an enemy target index.
    /// </summary>
    public void SelectEnemyTarget(int enemyIndex)
    {
        if (_lastCombat is not null && enemyIndex >= 0 && enemyIndex < _lastCombat.Enemies.Count)
        {
            SelectedEnemyIndex = enemyIndex;
            EnemyTargetSelected?.Invoke(SelectedEnemyIndex);
            if (_lastGame is not null && _lastDb is not null)
            {
                RefreshAll(_lastCombat, _lastGame, _lastDb, _lastIsResolving);
            }
        }
    }

    /// <summary>
    /// Cancels any active swap selection or sub-menu and returns to the primary command deck.
    /// Returns true if a transient mode was cancelled.
    /// </summary>
    public bool TryCancelSubMode()
    {
        if (_swapSourceSlot >= 0)
        {
            _swapSourceSlot = -1;
            if (_lastCombat is not null && _lastGame is not null && _lastDb is not null)
            {
                RefreshAll(_lastCombat, _lastGame, _lastDb, _lastIsResolving);
                GrabDefaultCommandFocus();
            }

            return true;
        }

        if (_subMode != CommandSubMode.Root)
        {
            _subMode = CommandSubMode.Root;
            if (_lastCombat is not null && _lastGame is not null && _lastDb is not null)
            {
                RefreshAll(_lastCombat, _lastGame, _lastDb, _lastIsResolving);
                GrabDefaultCommandFocus();
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// Advances <see cref="SelectedFrontSlot"/> to the next living, unmerged Front-Row hero lacking a queued order.
    /// </summary>
    public void AdvanceToNextUnqueuedFrontSlot(CombatState combat)
    {
        for (int offset = 1; offset <= 3; offset++)
        {
            int slot = (SelectedFrontSlot + offset) % 3;
            CombatantState? h = FormationRules.GetHeroAtSlot(combat, slot);
            if (h is not null && h.IsAlive && !h.IsMerged && combat.QueuedFrontOrders[slot] is null)
            {
                SelectedFrontSlot = slot;
                _subMode = CommandSubMode.Root;
                FrontSlotSelected?.Invoke(SelectedFrontSlot);
                return;
            }
        }

        _subMode = CommandSubMode.Root;
    }

    public void GrabDefaultCommandFocus()
    {
        if (!_uiBuilt)
        {
            return;
        }

        if (_summaryOverlay.Visible && GodotObject.IsInstanceValid(_summaryConfirmButton))
        {
            _summaryConfirmButton.GrabFocus();
            return;
        }

        if (_defaultCommandButton is not null &&
            GodotObject.IsInstanceValid(_defaultCommandButton) &&
            !_defaultCommandButton.IsQueuedForDeletion() &&
            !_defaultCommandButton.Disabled)
        {
            _defaultCommandButton.GrabFocus();
        }
        else if (_subPanelBackButton is not null &&
                 GodotObject.IsInstanceValid(_subPanelBackButton) &&
                 !_subPanelBackButton.IsQueuedForDeletion() &&
                 !_subPanelBackButton.Disabled)
        {
            _subPanelBackButton.GrabFocus();
        }
        else if (GodotObject.IsInstanceValid(_executeRoundButton) && !_executeRoundButton.Disabled)
        {
            _executeRoundButton.GrabFocus();
        }
    }

    /// <summary>
    /// Completely refreshes every panel of the Combat HUD from live <see cref="CombatState"/> and <see cref="GameState"/>.
    /// </summary>
    public void RefreshAll(CombatState combat, GameState game, BalanceDatabase db, bool isResolvingRound)
    {
        ArgumentNullException.ThrowIfNull(combat);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        BuildUi();

        _lastCombat = combat;
        _lastGame = game;
        _lastDb = db;
        _lastIsResolving = isResolvingRound;
        IsExactMathLogVisible = game.ShowExactMathLog;

        EnsureValidSelections(combat);

        RefreshTopRibbonAndStrain(combat, game, db, isResolvingRound);
        RefreshEnemyStrip(combat, game, db, isResolvingRound);
        RefreshPartyStrip(combat, game, db, isResolvingRound);
        RefreshCommandDeck(combat, game, db, isResolvingRound);
        RefreshReserveVentAndExecute(combat, game, db, isResolvingRound);
        RefreshEventTicker(combat, game);

        // If a rebuilt container destroyed/hid the previously focused HUD button, restore command focus cleanly
        // without stealing focus from external overlays (AspectLoomModal / F1 Playtest Overlay).
        if (!isResolvingRound && IsVisibleInTree())
        {
            Control? focusOwner = GetViewport()?.GuiGetFocusOwner();
            bool focusDropped = focusOwner is null ||
                                !GodotObject.IsInstanceValid(focusOwner) ||
                                focusOwner.IsQueuedForDeletion() ||
                                !focusOwner.IsVisibleInTree();
            if (focusDropped)
            {
                GrabDefaultCommandFocus();
            }
        }
    }

    public void ShowComboBanner(int hitCount, int totalDamage, string comboLabel)
    {
        BuildUi();
        if (hitCount <= 0 && string.IsNullOrWhiteSpace(comboLabel))
        {
            _comboBannerPanel.Visible = false;
            return;
        }

        string title = string.IsNullOrWhiteSpace(comboLabel)
            ? $"{hitCount} HIT CHAIN!"
            : $"{hitCount} HIT  •  {comboLabel.ToUpperInvariant()}!";
        string dmgLine = totalDamage > 0 ? $"\nTOTAL CHAIN DMG: {totalDamage:N0}" : string.Empty;
        _comboBannerLabel.Text = title + dmgLine;
        _comboBannerPanel.Visible = true;
    }

    public void HideComboBanner()
    {
        if (_uiBuilt)
        {
            _comboBannerPanel.Visible = false;
        }
    }

    public void ShowInlineBanner(string text, Color accentColor)
    {
        BuildUi();
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        _inlineBannerPanel.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(accentColor));
        _inlineBannerLabel.Text = text;
        _inlineBannerLabel.Modulate = accentColor.Lightened(0.45f);
        _inlineBannerPanel.Visible = true;
        _inlineBannerTimer = 3.2f;
    }

    public void AppendEventMessage(string message, Color? accent = null)
    {
        BuildUi();
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        string hex = (accent ?? UiThemeFactory.TextLight).ToHtml(false);
        _tickerLines.Add($"[color=#{hex}]{EscapeBbCode(message)}[/color]");
        if (_tickerLines.Count > 40)
        {
            _tickerLines.RemoveAt(0);
        }

        if (_lastCombat is not null && _lastGame is not null)
        {
            RefreshEventTicker(_lastCombat, _lastGame);
        }
    }

    public void ClearEventTicker()
    {
        _tickerLines.Clear();
        if (_uiBuilt)
        {
            _tickerRichText.Text = string.Empty;
        }
    }

    public void ShowBattleSummary(BattleEndSummary summary, CombatState combat, GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(summary);
        BuildUi();

        _summaryTitleLabel.Text = summary.Outcome switch
        {
            CombatOutcome.Victory => "VICTORY!",
            CombatOutcome.IronboundCollapse => "IRONBOUND COLLAPSE — 100% OVERBURN",
            CombatOutcome.Defeat => "PARTY DEFEATED",
            CombatOutcome.Fled => "SAFE WITHDRAWAL",
            _ => "BATTLE ENDED"
        };
        _summaryTitleLabel.Modulate = summary.Outcome switch
        {
            CombatOutcome.Victory => UiThemeFactory.AntiqueGoldBright,
            CombatOutcome.IronboundCollapse => UiThemeFactory.StrainOverburn,
            CombatOutcome.Defeat => UiThemeFactory.StrainFeral,
            _ => UiThemeFactory.DraconicAzure
        };

        var sb = new StringBuilder();
        sb.AppendLine($"[b]Rounds Elapsed:[/b] {summary.RoundsElapsed}  (Par: {summary.ParRounds})");
        sb.AppendLine($"[b]Delve Lingering Strain Carried:[/b] [color=#{UiThemeFactory.GetStrainBandColor(CombatDomainHelpers.GetStrainBand(summary.CommittedDelveStrain)).ToHtml(false)}]{summary.CommittedDelveStrain}%[/color]");

        if (summary.Outcome == CombatOutcome.Victory)
        {
            string effTag = summary.EarnedEfficiencyBonus
                ? " [color=#F7D47A](PAR EFFICIENCY BONUS!)[/color]"
                : string.Empty;
            sb.AppendLine();
            sb.AppendLine($"[b]Universal 6-Way EXP:[/b] +{summary.BaseExpPerHero} EXP to all 6 heroes{effTag}");
            if (summary.PartyXpBankAdded > 0)
            {
                sb.AppendLine($"[b]Party XP Bank:[/b] +{summary.PartyXpBankAdded} XP (Balance: {game.PartyXpBank})");
            }

            sb.AppendLine($"[b]Zenny Awarded:[/b] +{summary.ZennyAwarded}z  (Total: {game.Zenny}z)");

            if (summary.ExpResult is not null)
            {
                var levelUps = new List<string>();
                for (int i = 0; i < summary.ExpResult.HeroResults.Count; i++)
                {
                    ExpAwardResult hr = summary.ExpResult.HeroResults[i];
                    if (hr.NewLevel > hr.OldLevel)
                    {
                        string hName = db.Heroes.TryGetValue(hr.HeroId, out HeroDefinition? hd) ? hd.Name : hr.HeroId;
                        levelUps.Add($"{hName} Lv{hr.OldLevel}->{hr.NewLevel}");
                    }
                }

                if (levelUps.Count > 0)
                {
                    sb.AppendLine($"[color=#49C66D][b]Level Ups:[/b] {string.Join(", ", levelUps)}[/color]");
                }
            }

            if (summary.DroppedItems.Count > 0)
            {
                var dropLabels = new List<string>();
                for (int i = 0; i < summary.DroppedItems.Count; i++)
                {
                    (string itemId, int qty) = summary.DroppedItems[i];
                    string itemName = ResolveItemDisplayName(db, itemId);
                    dropLabels.Add($"{itemName} x{qty}");
                }

                sb.AppendLine($"[b]Drops:[/b] {string.Join(", ", dropLabels)}");
            }

            if (summary.HavenTickResult is not null)
            {
                sb.AppendLine($"[b]Hearthward Haven:[/b] +{summary.HavenTickResult.TicksApplied} Battle Tick (Total: {summary.HavenTickResult.TotalBattleTicks})");
                if (summary.HavenTickResult.CompletedPlotIds.Count > 0)
                {
                    var plotNames = summary.HavenTickResult.CompletedPlotIds
                        .Select(id => db.HavenPlots.TryGetValue(id, out HavenPlotDefinition? p) ? p.Name : id);
                    sb.AppendLine($"[color=#38D4E8][b]Plot Upgrades Completed:[/b] {string.Join(", ", plotNames)}[/color]");
                }

                if (summary.HavenTickResult.UnlockedMentorFeats.Count > 0)
                {
                    var featNames = summary.HavenTickResult.UnlockedMentorFeats
                        .Select(f => db.Skills.TryGetValue(f.UnlockedSkillId, out SkillDefinition? sk) ? sk.Name : f.UnlockedSkillId);
                    sb.AppendLine($"[color=#F7D47A][b]Mentor Feats Unlocked:[/b] {string.Join(", ", featNames)}[/color]");
                }
            }

            if (summary.BondAwards.Count > 0)
            {
                var bondTexts = new List<string>();
                for (int i = 0; i < summary.BondAwards.Count; i++)
                {
                    BondAwardResult ba = summary.BondAwards[i];
                    string hName = db.Heroes.TryGetValue(ba.HeroId, out HeroDefinition? hd) ? hd.Name : ba.HeroId;
                    string rankUp = ba.RankedUp ? $" -> RANK {ba.NewBondRank}!" : string.Empty;
                    bondTexts.Add($"{hName} +{ba.XpApplied} Bond{rankUp}");
                }

                sb.AppendLine($"[b]Companion Synergy:[/b] {string.Join(", ", bondTexts)}");
            }
        }
        else if (summary.Outcome == CombatOutcome.IronboundCollapse)
        {
            sb.AppendLine();
            sb.AppendLine("[color=#E84747]Ironbound Difficulty: 100% Overburn caused an immediate collapse. Reload or return to Sanctuary.[/color]");
        }

        if (summary.ExhaustedHeroIds.Count > 0)
        {
            var names = summary.ExhaustedHeroIds
                .Select(id => db.Heroes.TryGetValue(id, out HeroDefinition? hd) ? hd.Name : id);
            sb.AppendLine($"[color=#F29B38][b]KO Exhaustion (+1 Stack, -10% MaxHP):[/b] {string.Join(", ", names)} (Clear at Town Inn / Haven Shrine)[/color]");
        }

        _summaryBodyRich.Text = sb.ToString();
        _summaryOverlay.Visible = true;
        _summaryConfirmButton.GrabFocus();
    }

    public void HideBattleSummary()
    {
        if (_uiBuilt)
        {
            _summaryOverlay.Visible = false;
        }
    }

    // =========================================================================
    // UI Construction (Clean 1280x720 Tactical Layout)
    // =========================================================================

    private void BuildUi()
    {
        if (_uiBuilt)
        {
            return;
        }

        Theme = UiThemeFactory.GetSharedTheme();
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);

        var rootMargin = new MarginContainer
        {
            Name = "HudMargins",
            MouseFilter = MouseFilterEnum.Ignore
        };
        rootMargin.SetAnchorsPreset(LayoutPreset.FullRect);
        rootMargin.AddThemeConstantOverride("margin_left", 8);
        rootMargin.AddThemeConstantOverride("margin_right", 8);
        rootMargin.AddThemeConstantOverride("margin_top", 6);
        rootMargin.AddThemeConstantOverride("margin_bottom", 6);
        AddChild(rootMargin);

        var rootVBox = new VBoxContainer
        {
            Name = "HudRootVBox",
            MouseFilter = MouseFilterEnum.Ignore
        };
        rootVBox.AddThemeConstantOverride("separation", 6);
        rootMargin.AddChild(rootVBox);

        // ---------------------------------------------------------------------
        // 1. TOP STRIP: Initiative Ribbon + Chain Brackets (Left) & Strain Gauge (Right)
        // ---------------------------------------------------------------------
        var topRow = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0.0f, 102.0f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        topRow.AddThemeConstantOverride("separation", 8);
        rootVBox.AddChild(topRow);

        var ribbonPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 2.15f,
            MouseFilter = MouseFilterEnum.Stop
        };
        ribbonPanel.AddThemeStyleboxOverride("panel", CreateHudPanelStyle(0.90f));
        topRow.AddChild(ribbonPanel);

        var ribbonVBox = new VBoxContainer();
        ribbonVBox.AddThemeConstantOverride("separation", 3);
        ribbonPanel.AddChild(ribbonVBox);

        var ribbonTopMeta = new HBoxContainer();
        ribbonVBox.AddChild(ribbonTopMeta);

        _phaseRoundLabel = new Label
        {
            Text = "ROUND 1  •  PHASE 0: COMMAND INPUT",
            Modulate = UiThemeFactory.AntiqueGoldBright,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _phaseRoundLabel.AddThemeFontSizeOverride("font_size", 13);
        ribbonTopMeta.AddChild(_phaseRoundLabel);

        _chainPreviewSummaryLabel = new Label
        {
            Text = "Queue adjacent allies to link Chains",
            Modulate = UiThemeFactory.DraconicAzure
        };
        _chainPreviewSummaryLabel.AddThemeFontSizeOverride("font_size", 13);
        ribbonTopMeta.AddChild(_chainPreviewSummaryLabel);

        var ribbonScroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        ribbonVBox.AddChild(ribbonScroll);

        _ribbonContainer = new HBoxContainer();
        _ribbonContainer.AddThemeConstantOverride("separation", 6);
        ribbonScroll.AddChild(_ribbonContainer);

        // Dragon Strain Gauge Panel (Right-Top)
        var strainPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.0f,
            MouseFilter = MouseFilterEnum.Stop
        };
        strainPanel.AddThemeStyleboxOverride("panel", CreateHudPanelStyle(0.92f));
        topRow.AddChild(strainPanel);

        var strainVBox = new VBoxContainer();
        strainVBox.AddThemeConstantOverride("separation", 4);
        strainPanel.AddChild(strainVBox);

        var strainHeader = new HBoxContainer();
        strainHeader.AddThemeConstantOverride("separation", 6);
        strainVBox.AddChild(strainHeader);

        _strainValueLabel = new Label
        {
            Text = "STRAIN 0% | AVAIL 0%",
            Modulate = UiThemeFactory.StrainHarmonic,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _strainValueLabel.AddThemeFontSizeOverride("font_size", 14);
        strainHeader.AddChild(_strainValueLabel);

        _speedButton = new Button
        {
            Text = "1x [V]",
            CustomMinimumSize = new Vector2(66.0f, 26.0f),
            FocusMode = FocusModeEnum.All,
            TooltipText = "Cycle Combat Speed (1x / 2x / 4x) [V / R2]"
        };
        _speedButton.AddThemeFontSizeOverride("font_size", 12);
        _speedButton.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            ToggleSpeedRequested?.Invoke();
        };
        strainHeader.AddChild(_speedButton);

        _mathLogToggleButton = new Button
        {
            Text = "Math Log",
            CustomMinimumSize = new Vector2(78.0f, 26.0f),
            FocusMode = FocusModeEnum.All,
            TooltipText = "Toggle Exact Math & Telemetry Log Details"
        };
        _mathLogToggleButton.AddThemeFontSizeOverride("font_size", 12);
        _mathLogToggleButton.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            if (GameSession.Instance is { IsInitialized: true } sess)
            {
                sess.DebugSetShowExactMathLog(!sess.State.ShowExactMathLog);
                IsExactMathLogVisible = sess.State.ShowExactMathLog;
                if (_lastCombat is not null && _lastGame is not null)
                {
                    RefreshEventTicker(_lastCombat, _lastGame);
                    UpdateMathLogButtonStyle();
                }
            }
        };
        strainHeader.AddChild(_mathLogToggleButton);

        _strainBar = new ProgressBar
        {
            MinValue = 0.0,
            MaxValue = 100.0,
            Value = 0.0,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0.0f, 22.0f)
        };
        strainVBox.AddChild(_strainBar);

        _strainTickOverlay = new StrainTickOverlay
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        _strainTickOverlay.SetAnchorsPreset(LayoutPreset.FullRect);
        _strainBar.AddChild(_strainTickOverlay);

        _strainBandLabel = new Label
        {
            Text = "HARMONIC (0–49%)  •  50% Overdrive  •  80% Feral Pierce",
            Modulate = UiThemeFactory.TextMuted,
            ClipText = true
        };
        _strainBandLabel.AddThemeFontSizeOverride("font_size", 12);
        strainVBox.AddChild(_strainBandLabel);

        // ---------------------------------------------------------------------
        // 2. MIDDLE STAGE OVERLAY BAND (Left: Enemy Cards, Center: Open 3D Stage, Right: Ticker/Combo)
        // ---------------------------------------------------------------------
        var middleRow = new HBoxContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        middleRow.AddThemeConstantOverride("separation", 8);
        rootVBox.AddChild(middleRow);

        // Upper-Left Enemy Tactical Strip
        var leftMiddleCol = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(342.0f, 0.0f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        leftMiddleCol.AddThemeConstantOverride("separation", 5);
        middleRow.AddChild(leftMiddleCol);

        var enemyScroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            MouseFilter = MouseFilterEnum.Pass
        };
        leftMiddleCol.AddChild(enemyScroll);

        _enemyListContainer = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _enemyListContainer.AddThemeConstantOverride("separation", 5);
        enemyScroll.AddChild(_enemyListContainer);

        // Practice Golem Controls (hidden unless Practice Golem encounter)
        _golemPanel = new PanelContainer
        {
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop
        };
        _golemPanel.AddThemeStyleboxOverride("panel", CreateHudPanelStyle(0.92f, UiThemeFactory.DraconicAzure));
        leftMiddleCol.AddChild(_golemPanel);

        var golemVBox = new VBoxContainer();
        golemVBox.AddThemeConstantOverride("separation", 4);
        _golemPanel.AddChild(golemVBox);

        _golemTelemetryLabel = new Label
        {
            Text = "PRACTICE GOLEM DRILL",
            Modulate = UiThemeFactory.DraconicAzure
        };
        _golemTelemetryLabel.AddThemeFontSizeOverride("font_size", 12);
        golemVBox.AddChild(_golemTelemetryLabel);

        _golemButtonsRow = new HBoxContainer();
        _golemButtonsRow.AddThemeConstantOverride("separation", 4);
        golemVBox.AddChild(_golemButtonsRow);

        // Center Transparent Spacer keeping the 3D Diagonal Isometric Arena unobstructed!
        var centerStageSpacer = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        middleRow.AddChild(centerStageSpacer);

        _inlineBannerPanel = new PanelContainer
        {
            Visible = false,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore
        };
        centerStageSpacer.AddChild(_inlineBannerPanel);

        _inlineBannerLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _inlineBannerLabel.AddThemeFontSizeOverride("font_size", 15);
        _inlineBannerPanel.AddChild(_inlineBannerLabel);

        // Upper-Right Combo Banner & Scrollable Event Ticker
        var rightMiddleCol = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(330.0f, 0.0f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        rightMiddleCol.AddThemeConstantOverride("separation", 5);
        middleRow.AddChild(rightMiddleCol);

        _comboBannerPanel = new PanelContainer
        {
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _comboBannerPanel.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateBadgeStyle(UiThemeFactory.AntiqueGoldBright));
        rightMiddleCol.AddChild(_comboBannerPanel);

        _comboBannerLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = UiThemeFactory.ParchmentLight,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _comboBannerLabel.AddThemeFontSizeOverride("font_size", 16);
        _comboBannerPanel.AddChild(_comboBannerLabel);

        _tickerPanel = new PanelContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Stop
        };
        _tickerPanel.AddThemeStyleboxOverride("panel", CreateHudPanelStyle(0.84f));
        rightMiddleCol.AddChild(_tickerPanel);

        var tickerVBox = new VBoxContainer();
        tickerVBox.AddThemeConstantOverride("separation", 3);
        _tickerPanel.AddChild(tickerVBox);

        _tickerHeaderLabel = new Label
        {
            Text = "COMBAT EVENT TICKER",
            Modulate = UiThemeFactory.AntiqueGold
        };
        _tickerHeaderLabel.AddThemeFontSizeOverride("font_size", 12);
        tickerVBox.AddChild(_tickerHeaderLabel);

        _tickerRichText = new RichTextLabel
        {
            BbcodeEnabled = true,
            ScrollFollowing = true,
            FitContent = false,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SelectionEnabled = false
        };
        _tickerRichText.AddThemeFontSizeOverride("normal_font_size", 12);
        _tickerRichText.AddThemeFontSizeOverride("bold_font_size", 12);
        tickerVBox.AddChild(_tickerRichText);

        // ---------------------------------------------------------------------
        // 3. BOTTOM TACTICAL DECK (Left: 6-Hero Strip | Center: Commands | Right: Reserve Vent & Execute)
        // ---------------------------------------------------------------------
        var bottomRow = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0.0f, 258.0f),
            MouseFilter = MouseFilterEnum.Stop
        };
        bottomRow.AddThemeConstantOverride("separation", 8);
        rootVBox.AddChild(bottomRow);

        // Bottom-Left: 6-Hero Party Strip (3 Front + 3 Back)
        var partyPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.62f
        };
        partyPanel.AddThemeStyleboxOverride("panel", CreateHudPanelStyle(0.94f));
        bottomRow.AddChild(partyPanel);

        var partyVBox = new VBoxContainer();
        partyVBox.AddThemeConstantOverride("separation", 3);
        partyPanel.AddChild(partyVBox);

        var partyHeaderRow = new HBoxContainer();
        partyVBox.AddChild(partyHeaderRow);

        var frontHdr = new Label
        {
            Text = "FRONT ROW (ACTIVE 0–2)",
            Modulate = UiThemeFactory.AntiqueGoldBright,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        frontHdr.AddThemeFontSizeOverride("font_size", 12);
        partyHeaderRow.AddChild(frontHdr);

        _swapModeHintLabel = new Label
        {
            Text = "Click ⇄ for 0-Cost Row Swap",
            Modulate = UiThemeFactory.DraconicAzure
        };
        _swapModeHintLabel.AddThemeFontSizeOverride("font_size", 11);
        partyHeaderRow.AddChild(_swapModeHintLabel);

        _frontPartyList = new VBoxContainer();
        _frontPartyList.AddThemeConstantOverride("separation", 3);
        partyVBox.AddChild(_frontPartyList);

        var backHdr = new Label
        {
            Text = "BACK ROW (RESERVE 3–5  •  UNTARGETABLE  •  CP +AP/HP REGEN)",
            Modulate = UiThemeFactory.DraconicAzure
        };
        backHdr.AddThemeFontSizeOverride("font_size", 11);
        partyVBox.AddChild(backHdr);

        _backPartyList = new VBoxContainer();
        _backPartyList.AddThemeConstantOverride("separation", 3);
        partyVBox.AddChild(_backPartyList);

        // Bottom-Center: Phase 0 Command Panel
        var cmdPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.48f
        };
        cmdPanel.AddThemeStyleboxOverride("panel", CreateHudPanelStyle(0.95f));
        bottomRow.AddChild(cmdPanel);

        var cmdVBox = new VBoxContainer();
        cmdVBox.AddThemeConstantOverride("separation", 5);
        cmdPanel.AddChild(cmdVBox);

        // Active hero + Target cycle header
        var cmdTopRow = new HBoxContainer();
        cmdTopRow.AddThemeConstantOverride("separation", 6);
        cmdVBox.AddChild(cmdTopRow);

        _activeHeroHeaderLabel = new Label
        {
            Text = "F0 Kael — Phase 0 Orders",
            Modulate = UiThemeFactory.AntiqueGoldBright,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true
        };
        _activeHeroHeaderLabel.AddThemeFontSizeOverride("font_size", 14);
        cmdTopRow.AddChild(_activeHeroHeaderLabel);

        _targetCycleButton = new Button
        {
            Text = "Foe: --",
            CustomMinimumSize = new Vector2(118.0f, 26.0f),
            FocusMode = FocusModeEnum.All,
            TooltipText = "Cycle targeted enemy"
        };
        _targetCycleButton.AddThemeFontSizeOverride("font_size", 12);
        _targetCycleButton.Pressed += CycleEnemyTarget;
        cmdTopRow.AddChild(_targetCycleButton);

        _allyTargetCycleButton = new Button
        {
            Text = "Ally: --",
            CustomMinimumSize = new Vector2(96.0f, 26.0f),
            FocusMode = FocusModeEnum.All,
            TooltipText = "Cycle ally target for single-ally buffs/heals/items"
        };
        _allyTargetCycleButton.AddThemeFontSizeOverride("font_size", 12);
        _allyTargetCycleButton.Pressed += CycleAllyTarget;
        cmdTopRow.AddChild(_allyTargetCycleButton);

        // Free Actions Row: 5 Formations + Free Scan
        var freeRow = new HBoxContainer();
        freeRow.AddThemeConstantOverride("separation", 4);
        cmdVBox.AddChild(freeRow);

        _formationBar = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _formationBar.AddThemeConstantOverride("separation", 3);
        freeRow.AddChild(_formationBar);

        _scanButton = new Button
        {
            Text = "Scan (Free)",
            CustomMinimumSize = new Vector2(94.0f, 28.0f),
            FocusMode = FocusModeEnum.All,
            TooltipText = "Free 0-AP Scan: reveals exact HP, Honest Phase Pips, Elemental Affinities, Flat Barrier, Disrupt Meter & Azure Rune Insight Pips!"
        };
        _scanButton.AddThemeFontSizeOverride("font_size", 12);
        _scanButton.AddThemeColorOverride("font_color", UiThemeFactory.DraconicAzure);
        _scanButton.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            FreeScanRequested?.Invoke(SelectedEnemyIndex);
        };
        freeRow.AddChild(_scanButton);

        cmdVBox.AddChild(new HSeparator());

        var cmdScroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        cmdVBox.AddChild(cmdScroll);

        _commandContentBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _commandContentBox.AddThemeConstantOverride("separation", 5);
        cmdScroll.AddChild(_commandContentBox);

        // Bottom-Right: Dedicated Back-Row Reserve Vent Panel (1/Round) + Execute Round
        var ventPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.02f
        };
        ventPanel.AddThemeStyleboxOverride("panel", CreateHudPanelStyle(0.95f, UiThemeFactory.DraconicAzure));
        bottomRow.AddChild(ventPanel);

        var ventVBox = new VBoxContainer();
        ventVBox.AddThemeConstantOverride("separation", 4);
        ventPanel.AddChild(ventVBox);

        var ventTitle = new Label
        {
            Text = "BACK-ROW RESERVE VENT (1/RD)",
            Modulate = UiThemeFactory.DraconicAzure
        };
        ventTitle.AddThemeFontSizeOverride("font_size", 12);
        ventVBox.AddChild(ventTitle);

        var ventSubtitle = new Label
        {
            Text = "Executes Phase 1 — Before Fast Dragons!",
            Modulate = UiThemeFactory.AntiqueGoldBright
        };
        ventSubtitle.AddThemeFontSizeOverride("font_size", 11);
        ventVBox.AddChild(ventSubtitle);

        var ventStatusRow = new HBoxContainer();
        ventStatusRow.AddThemeConstantOverride("separation", 4);
        ventVBox.AddChild(ventStatusRow);

        _ventStatusLabel = new Label
        {
            Text = "Slot: OPEN (0 AP, Siphons Strain)",
            Modulate = UiThemeFactory.TextMuted,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true
        };
        _ventStatusLabel.AddThemeFontSizeOverride("font_size", 11);
        ventStatusRow.AddChild(_ventStatusLabel);

        _clearVentButton = new Button
        {
            Text = "Clear",
            CustomMinimumSize = new Vector2(54.0f, 22.0f),
            Visible = false,
            FocusMode = FocusModeEnum.All
        };
        _clearVentButton.AddThemeFontSizeOverride("font_size", 11);
        _clearVentButton.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            ReserveVentCleared?.Invoke();
        };
        ventStatusRow.AddChild(_clearVentButton);

        var ventScroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        ventVBox.AddChild(ventScroll);

        _ventListBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _ventListBox.AddThemeConstantOverride("separation", 4);
        ventScroll.AddChild(_ventListBox);

        _executeRoundButton = new Button
        {
            Text = "EXECUTE ROUND",
            CustomMinimumSize = new Vector2(0.0f, 40.0f),
            FocusMode = FocusModeEnum.All
        };
        _executeRoundButton.AddThemeFontSizeOverride("font_size", 15);
        _executeRoundButton.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            ExecuteRoundRequested?.Invoke();
        };
        ventVBox.AddChild(_executeRoundButton);

        // ---------------------------------------------------------------------
        // 4. POST-BATTLE SUMMARY OVERLAY BANNER
        // ---------------------------------------------------------------------
        BuildSummaryModal();

        _uiBuilt = true;
    }

    private void BuildSummaryModal()
    {
        _summaryOverlay = new Control
        {
            Name = "BattleSummaryOverlay",
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop
        };
        _summaryOverlay.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_summaryOverlay);

        var scrim = new ColorRect
        {
            Color = new Color(0.03f, 0.05f, 0.09f, 0.78f),
            MouseFilter = MouseFilterEnum.Stop
        };
        scrim.SetAnchorsPreset(LayoutPreset.FullRect);
        _summaryOverlay.AddChild(scrim);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        _summaryOverlay.AddChild(center);

        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(680.0f, 410.0f)
        };
        panel.AddThemeStyleboxOverride("panel", CreateHudPanelStyle(0.98f, UiThemeFactory.AntiqueGoldBright));
        center.AddChild(panel);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 10);
        panel.AddChild(vbox);

        _summaryTitleLabel = new Label
        {
            Text = "VICTORY!",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = UiThemeFactory.AntiqueGoldBright
        };
        _summaryTitleLabel.AddThemeFontSizeOverride("font_size", 26);
        vbox.AddChild(_summaryTitleLabel);

        vbox.AddChild(new HSeparator());

        _summaryBodyRich = new RichTextLabel
        {
            BbcodeEnabled = true,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _summaryBodyRich.AddThemeFontSizeOverride("normal_font_size", 15);
        _summaryBodyRich.AddThemeFontSizeOverride("bold_font_size", 15);
        vbox.AddChild(_summaryBodyRich);

        _summaryConfirmButton = new Button
        {
            Text = "Continue [Enter / E / A]",
            CustomMinimumSize = new Vector2(240.0f, 42.0f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            FocusMode = FocusModeEnum.All
        };
        _summaryConfirmButton.AddThemeFontSizeOverride("font_size", 16);
        _summaryConfirmButton.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            BattleEndConfirmed?.Invoke();
        };
        vbox.AddChild(_summaryConfirmButton);
    }

    // =========================================================================
    // Live Data Refresh Sections
    // =========================================================================

    private void RefreshTopRibbonAndStrain(CombatState combat, GameState game, BalanceDatabase db, bool isResolvingRound)
    {
        string phaseText = isResolvingRound
            ? "RESOLVING 4-PHASE ROUND..."
            : combat.Phase switch
            {
                CombatPhase.CommandInput => "PHASE 0: COMMAND INPUT",
                CombatPhase.ReserveVent => "PHASE 1: RESERVE VENT",
                CombatPhase.MainInitiative => "PHASE 2: INITIATIVE RIBBON",
                CombatPhase.EndOfRound => "PHASE 3: END OF ROUND",
                CombatPhase.BattleEnded => $"BATTLE ENDED ({combat.Outcome})",
                _ => "COMBAT"
            };
        string ambushBadge = (combat.IsAmbushEx && combat.RoundNumber == 1) ? "  •  [OPENING AMBUSH EX!]" : string.Empty;
        _phaseRoundLabel.Text = $"ROUND {combat.RoundNumber} (PAR {combat.ParRounds})  •  {phaseText}{ambushBadge}";

        // Live Initiative Ribbon + Glowing Chain Brackets from CombatEngine.PreviewRound
        ClearContainer(_ribbonContainer);
        RoundInitiativePreview preview = GameSession.Instance.Combat.PreviewRound(game, combat);
        LastInitiativePreview = preview;

        // Phase 1 Reserve Vent lead card
        if (combat.QueuedReserveVent is { SkillId: not null } ventOrder &&
            db.Skills.TryGetValue(ventOrder.SkillId, out SkillDefinition? ventSkill))
        {
            CombatantState? ventActor = FormationRules.GetHeroAtSlot(combat, ventOrder.ActorSlotIndex);
            var ventCard = new PanelContainer();
            ventCard.AddThemeStyleboxOverride("panel", CreateBracketChipStyle(UiThemeFactory.DraconicAzure, true));
            var vlbl = new Label
            {
                Text = $"[P1 VENT] {ventActor?.DisplayName ?? ventOrder.ActorId}\n{ventSkill.Name} (-{ventOrder.ReservedStrainCost}%)",
                Modulate = UiThemeFactory.ParchmentLight
            };
            vlbl.AddThemeFontSizeOverride("font_size", 11);
            ventCard.AddChild(vlbl);
            _ribbonContainer.AddChild(ventCard);
        }

        // Group adjacent linked entries by ChainBracketId so glowing Chain Brackets frame linked allies!
        var bracketLookup = new Dictionary<int, ComboBracketPreview>();
        for (int b = 0; b < preview.ChainBrackets.Count; b++)
        {
            bracketLookup[preview.ChainBrackets[b].BracketId] = preview.ChainBrackets[b];
        }

        int i = 0;
        while (i < preview.Ribbon.Count)
        {
            InitiativeRibbonEntry entry = preview.Ribbon[i];
            if (entry.ChainBracketId is { } bid && bracketLookup.TryGetValue(bid, out ComboBracketPreview? bracket))
            {
                Color bracketCol = GetComboResolutionColor(bracket.HighestResolutionType);
                var bracketOuter = new PanelContainer();
                bracketOuter.AddThemeStyleboxOverride("panel", CreateBracketChipStyle(bracketCol, glowing: true));

                var bVBox = new VBoxContainer();
                bVBox.AddThemeConstantOverride("separation", 2);
                bracketOuter.AddChild(bVBox);

                var membersRow = new HBoxContainer();
                membersRow.AddThemeConstantOverride("separation", 4);
                bVBox.AddChild(membersRow);

                while (i < preview.Ribbon.Count && preview.Ribbon[i].ChainBracketId == bid)
                {
                    membersRow.AddChild(CreateInitiativeCard(preview.Ribbon[i], db, inBracket: true));
                    i++;
                }

                string comboTag = FormatBracketPreviewTag(bracket);
                var comboLbl = new Label
                {
                    Text = comboTag,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Modulate = bracketCol.Lightened(0.32f)
                };
                comboLbl.AddThemeFontSizeOverride("font_size", 11);
                bVBox.AddChild(comboLbl);

                _ribbonContainer.AddChild(bracketOuter);
            }
            else
            {
                _ribbonContainer.AddChild(CreateInitiativeCard(entry, db, inBracket: false));
                i++;
            }
        }

        if (preview.ChainBrackets.Count > 0)
        {
            var names = preview.ChainBrackets.Select(FormatBracketPreviewTag);
            _chainPreviewSummaryLabel.Text = string.Join("  |  ", names);
            _chainPreviewSummaryLabel.Modulate = UiThemeFactory.AntiqueGoldBright;
        }
        else
        {
            _chainPreviewSummaryLabel.Text = "Adjacent Front-Row allies link automatically (0 foes between)";
            _chainPreviewSummaryLabel.Modulate = UiThemeFactory.TextMuted;
        }

        // Prominent Dragon Strain Gauge (0–100% + Reserved preview)
        StrainBand band = combat.CurrentStrainBand;
        Color bandColor = UiThemeFactory.GetStrainBandColor(band);
        _strainBar.Value = combat.ActiveStrain;
        _strainBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(bandColor));
        _strainTickOverlay.ActiveStrain = combat.ActiveStrain;
        _strainTickOverlay.ReservedStrain = combat.ReservedStrain;
        _strainTickOverlay.QueueRedraw();

        string resvText = combat.ReservedStrain > 0 ? $"  RESV -{combat.ReservedStrain}%" : string.Empty;
        _strainValueLabel.Text = $"STRAIN {combat.ActiveStrain}%{resvText}  (AVAIL {combat.AvailableStrain}%)";
        _strainValueLabel.Modulate = bandColor.Lightened(0.18f);

        string dragonTag = combat.Dragon.IsActive
            ? " [DRAGON ACTIVE]"
            : (combat.Dragon.IsDrained ? " [DRAINED]" : string.Empty);
        _strainBandLabel.Text = band switch
        {
            StrainBand.Harmonic => $"HARMONIC 0–49% (1.0x){dragonTag}",
            StrainBand.ResonantOverdrive => $"OVERDRIVE 50–79% (+20% Dragon DMG){dragonTag}",
            StrainBand.FeralBrink => $"FERAL BRINK 80–99% (+35% / PIERCE BARRIER!){dragonTag}",
            StrainBand.OverburnBacklash => $"100% OVERBURN BACKLASH!{dragonTag}",
            _ => "HARMONIC"
        };
        _strainBandLabel.Modulate = bandColor;

        _speedButton.Text = $"{GameSession.Instance.CombatSpeedMultiplier}x [V]";
        UpdateMathLogButtonStyle();
    }

    private void RefreshEnemyStrip(CombatState combat, GameState game, BalanceDatabase db, bool isResolvingRound)
    {
        ClearContainer(_enemyListContainer);

        bool hasGolem = false;
        for (int idx = 0; idx < combat.Enemies.Count; idx++)
        {
            CombatantState enemy = combat.Enemies[idx];
            if (enemy.BossArchetype == BossArchetype.PracticeGolem)
            {
                hasGolem = true;
            }

            if (!enemy.IsAlive)
            {
                continue;
            }

            db.Enemies.TryGetValue(enemy.DefinitionId, out EnemyDefinition? def);
            bool isTarget = idx == SelectedEnemyIndex;

            var card = new PanelContainer
            {
                MouseFilter = MouseFilterEnum.Stop
            };
            card.AddThemeStyleboxOverride("panel", CreateHudPanelStyle(
                isTarget ? 0.94f : 0.80f,
                isTarget ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.AntiqueGoldMuted));

            var vbox = new VBoxContainer();
            vbox.AddThemeConstantOverride("separation", 3);
            card.AddChild(vbox);

            // Header row (clickable button to select target!)
            var hdrRow = new HBoxContainer();
            hdrRow.AddThemeConstantOverride("separation", 4);
            vbox.AddChild(hdrRow);

            string targetPrefix = isTarget ? "▶ " : "";
            string bossTag = enemy.IsBoss ? " [BOSS]" : string.Empty;
            var selectBtn = new Button
            {
                Text = $"{targetPrefix}{enemy.DisplayName}{bossTag} Lv{enemy.Level}",
                Alignment = HorizontalAlignment.Left,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0.0f, 24.0f),
                Disabled = isResolvingRound,
                FocusMode = FocusModeEnum.All
            };
            selectBtn.AddThemeFontSizeOverride("font_size", 12);
            if (isTarget)
            {
                selectBtn.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
            }

            int capturedIdx = idx;
            selectBtn.Pressed += () =>
            {
                ProceduralAudioEngine.Instance?.PlayUiMove();
                SelectEnemyTarget(capturedIdx);
            };
            hdrRow.AddChild(selectBtn);

            if (enemy.FlatBarrierValue > 0)
            {
                var barrierBadge = new Label
                {
                    Text = $"SHIELD {enemy.FlatBarrierValue}",
                    Modulate = new Color("#7EF0FF")
                };
                barrierBadge.AddThemeFontSizeOverride("font_size", 11);
                hdrRow.AddChild(barrierBadge);
            }

            // HP Bar with Honest Phase Pips overlay
            var hpBar = new ProgressBar
            {
                MinValue = 0.0,
                MaxValue = Math.Max(1, enemy.EffectiveMaxHp),
                Value = enemy.CurrentHp,
                ShowPercentage = false,
                CustomMinimumSize = new Vector2(0.0f, 16.0f)
            };
            hpBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(new Color("#D64B4B")));
            vbox.AddChild(hpBar);

            if (def is not null && def.PhasePips.Count > 0)
            {
                var pipOverlay = new EnemyHpPipOverlay
                {
                    PhasePips = def.PhasePips,
                    MouseFilter = MouseFilterEnum.Ignore
                };
                pipOverlay.SetAnchorsPreset(LayoutPreset.FullRect);
                hpBar.AddChild(pipOverlay);
            }

            var hpOverlayLbl = new Label
            {
                Text = enemy.IsScanned
                    ? $"HP {enemy.CurrentHp}/{enemy.EffectiveMaxHp}  (Phase {enemy.CurrentPhaseIndex + 1})"
                    : $"HP {(int)Math.Ceiling(100.0 * enemy.CurrentHp / Math.Max(1, enemy.EffectiveMaxHp))}%  [Unscanned]",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore
            };
            hpOverlayLbl.SetAnchorsPreset(LayoutPreset.FullRect);
            hpOverlayLbl.AddThemeFontSizeOverride("font_size", 11);
            hpBar.AddChild(hpOverlayLbl);

            // Disrupt Meter bar (shown for bosses, Practice Golem, or whenever > 0)
            if (enemy.IsBoss || enemy.BossArchetype == BossArchetype.PracticeGolem || enemy.DisruptMeter > 0 || enemy.IsChargingUltimate)
            {
                var disruptRow = new HBoxContainer();
                disruptRow.AddThemeConstantOverride("separation", 6);
                vbox.AddChild(disruptRow);

                string disruptTag = enemy.HasStatus(StatusId.StatusDisrupted)
                    ? "DISRUPTED (+25%)"
                    : (enemy.IsChargingUltimate ? "!! CHARGING !!" : $"Disrupt {enemy.DisruptMeter}/{enemy.DisruptThreshold}");
                var dLbl = new Label
                {
                    Text = disruptTag,
                    Modulate = enemy.IsChargingUltimate
                        ? UiThemeFactory.StrainOverburn
                        : (enemy.HasStatus(StatusId.StatusDisrupted) ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextMuted)
                };
                dLbl.AddThemeFontSizeOverride("font_size", 11);
                disruptRow.AddChild(dLbl);

                var dBar = new ProgressBar
                {
                    MinValue = 0.0,
                    MaxValue = Math.Max(1, enemy.DisruptThreshold),
                    Value = enemy.DisruptMeter,
                    ShowPercentage = false,
                    CustomMinimumSize = new Vector2(0.0f, 10.0f),
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    SizeFlagsVertical = SizeFlags.ShrinkCenter
                };
                dBar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(UiThemeFactory.StrainOverburn));
                disruptRow.AddChild(dBar);
            }

            // Active status pills on enemy
            string statusLine = BuildCompactStatusString(enemy);
            if (!string.IsNullOrEmpty(statusLine))
            {
                var stLbl = new Label
                {
                    Text = statusLine,
                    Modulate = UiThemeFactory.StrainOverdrive,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart
                };
                stLbl.AddThemeFontSizeOverride("font_size", 11);
                vbox.AddChild(stLbl);
            }

            // Scanned Elemental Affinities & Azure Rune Insight Pips
            if (enemy.IsScanned && def is not null)
            {
                string elemSummary = FormatEnemyAffinities(enemy);
                if (!string.IsNullOrEmpty(elemSummary))
                {
                    var elemLbl = new Label
                    {
                        Text = elemSummary,
                        Modulate = UiThemeFactory.ParchmentWarm,
                        AutowrapMode = TextServer.AutowrapMode.WordSmart
                    };
                    elemLbl.AddThemeFontSizeOverride("font_size", 11);
                    vbox.AddChild(elemLbl);
                }

                IReadOnlyList<SkillInsightStatus> azureStatuses = SkillCodexEngine.GetEnemyAzureRuneStatuses(game, db, def);
                if (azureStatuses.Count > 0)
                {
                    var parts = new List<string>(azureStatuses.Count);
                    for (int a = 0; a < azureStatuses.Count; a++)
                    {
                        SkillInsightStatus st = azureStatuses[a];
                        string sName = db.Skills.TryGetValue(st.SkillId, out SkillDefinition? sk) ? sk.Name : st.SkillId;
                        parts.Add(st.IsLearned
                            ? $"✦ {sName} [LEARNED]"
                            : $"✦ {sName} ({st.CurrentPips}/{st.RequiredPips} Pips)");
                    }

                    var azureLbl = new Label
                    {
                        Text = "Azure Rune: " + string.Join(" | ", parts),
                        Modulate = UiThemeFactory.DraconicAzure,
                        AutowrapMode = TextServer.AutowrapMode.WordSmart
                    };
                    azureLbl.AddThemeFontSizeOverride("font_size", 11);
                    vbox.AddChild(azureLbl);
                }
            }

            _enemyListContainer.AddChild(card);
        }

        // Practice Golem Mode Switcher + Retreat button
        _golemPanel.Visible = hasGolem;
        if (hasGolem)
        {
            PracticeGolemMode activeMode = EnemyAi.ParsePracticeGolemMode(game.Haven.PracticeGolemMode);
            _golemTelemetryLabel.Text =
                $"TACTICS GOLEM ({activeMode})  •  Last Chain: {combat.RoundComboHitCounter} HIT / {combat.RoundComboDamageTotal} DMG";

            ClearContainer(_golemButtonsRow);
            (string ModeId, string Label)[] modes =
            [
                ("neutral", "Neutral"),
                ("counter_tester", "Counter"),
                ("flat_barrier_100", "Barrier 100"),
                ("disrupt_test", "Disrupt")
            ];

            for (int m = 0; m < modes.Length; m++)
            {
                string modeId = modes[m].ModeId;
                bool active = EnemyAi.ParsePracticeGolemMode(modeId) == activeMode;
                var mBtn = new Button
                {
                    Text = modes[m].Label,
                    Disabled = isResolvingRound,
                    FocusMode = FocusModeEnum.All,
                    CustomMinimumSize = new Vector2(0.0f, 24.0f)
                };
                mBtn.AddThemeFontSizeOverride("font_size", 11);
                if (active)
                {
                    mBtn.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
                }

                mBtn.Pressed += () =>
                {
                    ProceduralAudioEngine.Instance?.PlayUiMove();
                    PracticeGolemModeChanged?.Invoke(modeId);
                };
                _golemButtonsRow.AddChild(mBtn);
            }

            var retreatBtn = new Button
            {
                Text = "Retreat",
                Disabled = isResolvingRound,
                FocusMode = FocusModeEnum.All,
                CustomMinimumSize = new Vector2(0.0f, 24.0f)
            };
            retreatBtn.AddThemeFontSizeOverride("font_size", 11);
            retreatBtn.AddThemeColorOverride("font_color", UiThemeFactory.StrainFeral);
            retreatBtn.Pressed += () =>
            {
                ProceduralAudioEngine.Instance?.PlayUiCancel();
                PracticeRetreatRequested?.Invoke();
            };
            _golemButtonsRow.AddChild(retreatBtn);
        }
    }

    private void RefreshPartyStrip(CombatState combat, GameState game, BalanceDatabase db, bool isResolvingRound)
    {
        ClearContainer(_frontPartyList);
        ClearContainer(_backPartyList);

        MealBuffSpec meal = HeroStatCalculator.GetActiveMealBuffs(db, game, combat);
        IReadOnlyList<ExTurnEvaluation> exEvals = ExTurnCalculator.EvaluateFrontRowSpeedExTurns(combat, meal.AllStatsMult);
        var exByHeroId = new Dictionary<string, ExTurnEvaluation>(StringComparer.Ordinal);
        for (int e = 0; e < exEvals.Count; e++)
        {
            exByHeroId[exEvals[e].HeroId] = exEvals[e];
        }

        _swapModeHintLabel.Text = _swapSourceSlot >= 0
            ? $"SWAP ACTIVE (Slot {_swapSourceSlot}): Click target slot ✓ or [Esc] Cancel"
            : "Click ⇄ for 0-Cost Row Swap (Phase 0)";
        _swapModeHintLabel.Modulate = _swapSourceSlot >= 0 ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.DraconicAzure;

        for (int slot = 0; slot < 6; slot++)
        {
            CombatantState? hero = FormationRules.GetHeroAtSlot(combat, slot);
            if (hero is null)
            {
                continue;
            }

            bool isFront = slot <= 2;
            bool isSelected = isFront && slot == SelectedFrontSlot;
            bool isSwapSource = slot == _swapSourceSlot;
            bool canSwapHere = !isResolvingRound &&
                               combat.Phase == CombatPhase.CommandInput &&
                               !hero.IsMerged &&
                               (_swapSourceSlot < 0 || FormationRules.CanSwapSlots(combat, _swapSourceSlot, slot));

            var card = new PanelContainer();
            Color borderCol = isSwapSource
                ? UiThemeFactory.DraconicAzure
                : (isSelected ? UiThemeFactory.AntiqueGoldBright : (isFront ? UiThemeFactory.AntiqueGoldMuted : new Color("#3A4F6B")));
            card.AddThemeStyleboxOverride("panel", CreateCompactCardStyle(isSelected, borderCol, isFront));

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            card.AddChild(row);

            // Portrait card (ProceduralSpriteFactory.GetPortraitCard w/ Nearest)
            string expr = !hero.IsAlive
                ? "damaged"
                : ((double)hero.CurrentHp / Math.Max(1, hero.EffectiveMaxHp) < 0.35 ? "damaged" : (hero.IsDragon ? "determined" : "neutral"));
            var portrait = new TextureRect
            {
                Texture = ProceduralSpriteFactory.GetPortraitCard(hero.DefinitionId, db, expr),
                CustomMinimumSize = new Vector2(30.0f, 30.0f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
            };
            ProceduralSpriteFactory.ApplyNearestFilter(portrait);
            row.AddChild(portrait);

            // Name + Status + Queued Order Column
            var infoCol = new VBoxContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            infoCol.AddThemeConstantOverride("separation", 1);
            row.AddChild(infoCol);

            var topLine = new HBoxContainer();
            topLine.AddThemeConstantOverride("separation", 4);
            infoCol.AddChild(topLine);

            string slotPrefix = isFront ? $"F{slot}" : $"B{slot}";
            string formBadge = hero.IsDragon ? " [DRG]" : (hero.IsMerged ? " [MRG]" : string.Empty);
            var nameBtn = new Button
            {
                Text = $"{slotPrefix} {hero.DisplayName}{formBadge}",
                Flat = true,
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(104.0f, 18.0f),
                Disabled = !isFront || isResolvingRound || !hero.IsAlive || hero.IsMerged,
                FocusMode = isFront ? FocusModeEnum.All : FocusModeEnum.None
            };
            nameBtn.AddThemeFontSizeOverride("font_size", 12);
            nameBtn.AddThemeColorOverride("font_color", !hero.IsAlive
                ? UiThemeFactory.StrainFeral
                : (isSelected ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.TextLight));
            int capturedSlot = slot;
            nameBtn.Pressed += () =>
            {
                ProceduralAudioEngine.Instance?.PlayUiMove();
                SelectFrontSlot(capturedSlot);
            };
            topLine.AddChild(nameBtn);

            // EX-Turn indicator
            if (isFront && hero.IsAlive && !hero.IsMerged)
            {
                if (exByHeroId.TryGetValue(hero.Id, out ExTurnEvaluation? exEval) && exEval.EarnsExTurn)
                {
                    var exLbl = new Label
                    {
                        Text = "EX RDY",
                        Modulate = UiThemeFactory.AntiqueGoldBright
                    };
                    exLbl.AddThemeFontSizeOverride("font_size", 10);
                    topLine.AddChild(exLbl);
                }
                else if (hero.ExCooldownRounds > 0)
                {
                    var exCd = new Label
                    {
                        Text = "EX CD",
                        Modulate = UiThemeFactory.TextMuted
                    };
                    exCd.AddThemeFontSizeOverride("font_size", 10);
                    topLine.AddChild(exCd);
                }
            }

            // Queued order chip on Front slots, or CP Regen tag on Back slots
            string orderText;
            Color orderColor;
            if (isFront)
            {
                CombatOrder? q = combat.QueuedFrontOrders[slot];
                if (hero.IsMerged)
                {
                    orderText = "[Merged w/ Kael]";
                    orderColor = UiThemeFactory.DraconicAzure;
                }
                else if (!hero.IsAlive)
                {
                    orderText = "[KO]";
                    orderColor = UiThemeFactory.StrainFeral;
                }
                else if (q is null)
                {
                    orderText = "[Unassigned]";
                    orderColor = UiThemeFactory.TextMuted;
                }
                else
                {
                    orderText = $"[{FormatShortOrder(q, db)}]";
                    orderColor = UiThemeFactory.HpGreen;
                }
            }
            else
            {
                bool isVenting = combat.QueuedReserveVent is { ActorSlotIndex: var vSlot } && vSlot == slot;
                orderText = isVenting
                    ? "[P1 VENT QUEUED]"
                    : $"CP +{(int)Math.Round(hero.BackRowCpRate * 100)}% AP";
                orderColor = isVenting ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.DraconicAzure;
            }

            var ordLbl = new Label
            {
                Text = orderText,
                Modulate = orderColor,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                HorizontalAlignment = HorizontalAlignment.Right,
                ClipText = true
            };
            ordLbl.AddThemeFontSizeOverride("font_size", 11);
            topLine.AddChild(ordLbl);

            // Second line: Compact HP / AP bars + Status badges
            var barsRow = new HBoxContainer();
            barsRow.AddThemeConstantOverride("separation", 6);
            infoCol.AddChild(barsRow);

            barsRow.AddChild(CreateMiniMeter($"HP {hero.CurrentHp}/{hero.EffectiveMaxHp}", hero.CurrentHp, hero.EffectiveMaxHp, UiThemeFactory.HpGreen));
            barsRow.AddChild(CreateMiniMeter($"AP {hero.CurrentAp}/{hero.MaxAp}", hero.CurrentAp, hero.MaxAp, UiThemeFactory.ApBlue));

            string statusBadges = BuildCompactStatusString(hero);
            if (!string.IsNullOrEmpty(statusBadges))
            {
                var stLbl = new Label
                {
                    Text = statusBadges,
                    Modulate = UiThemeFactory.AntiqueGoldBright,
                    ClipText = true
                };
                stLbl.AddThemeFontSizeOverride("font_size", 10);
                barsRow.AddChild(stLbl);
            }

            // 1-Click Zero-Cost Swap Button (⇄ / ✓)
            var swapBtn = new Button
            {
                Text = isSwapSource ? "✕" : (_swapSourceSlot >= 0 ? "✓" : "⇄"),
                CustomMinimumSize = new Vector2(30.0f, 28.0f),
                Disabled = !canSwapHere,
                FocusMode = FocusModeEnum.All,
                TooltipText = hero.IsMerged
                    ? "Cannot swap a Merged Bond partner while transformed."
                    : (_swapSourceSlot >= 0 ? $"Swap Slot {_swapSourceSlot} <-> Slot {slot} (0 AP, Free)" : $"Swap {hero.DisplayName} with another Front/Back hero (0 AP, Free)")
            };
            swapBtn.AddThemeFontSizeOverride("font_size", 12);
            if (isSwapSource || (_swapSourceSlot >= 0 && canSwapHere))
            {
                swapBtn.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
            }

            swapBtn.Pressed += () => OnSwapButtonPressed(capturedSlot);
            row.AddChild(swapBtn);

            if (isFront)
            {
                _frontPartyList.AddChild(card);
            }
            else
            {
                _backPartyList.AddChild(card);
            }
        }
    }

    private void RefreshCommandDeck(CombatState combat, GameState game, BalanceDatabase db, bool isResolvingRound)
    {
        CombatantState? hero = FormationRules.GetHeroAtSlot(combat, SelectedFrontSlot);
        bool canCommand = !isResolvingRound &&
                          combat.Phase == CombatPhase.CommandInput &&
                          combat.Outcome == CombatOutcome.Ongoing &&
                          hero is not null &&
                          hero.IsAlive &&
                          !hero.IsMerged;

        // Formation Switcher (Free 0 AP Phase 0 Action)
        ClearContainer(_formationBar);
        FormationType[] formations =
        [
            FormationType.Standard,
            FormationType.Vanguard,
            FormationType.Bulwark,
            FormationType.Relay,
            FormationType.Sanctum
        ];

        for (int f = 0; f < formations.Length; f++)
        {
            FormationType form = formations[f];
            bool active = combat.ActiveFormation == form;
            var fBtn = new Button
            {
                Text = FormationRules.GetDisplayName(form),
                Disabled = isResolvingRound || combat.Phase != CombatPhase.CommandInput,
                FocusMode = FocusModeEnum.All,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0.0f, 28.0f),
                TooltipText = GetFormationTooltip(form)
            };
            fBtn.AddThemeFontSizeOverride("font_size", 11);
            if (active)
            {
                fBtn.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
                fBtn.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateBadgeStyle(UiThemeFactory.AntiqueGold));
            }

            FormationType capturedForm = form;
            fBtn.Pressed += () =>
            {
                ProceduralAudioEngine.Instance?.PlayUiMove();
                FormationSwitchRequested?.Invoke(capturedForm);
            };
            _formationBar.AddChild(fBtn);
        }

        _scanButton.Disabled = isResolvingRound || combat.Phase != CombatPhase.CommandInput || SelectedEnemyIndex < 0;

        // Target labels
        string enemyTargetName = (SelectedEnemyIndex >= 0 && SelectedEnemyIndex < combat.Enemies.Count)
            ? combat.Enemies[SelectedEnemyIndex].DisplayName
            : "--";
        _targetCycleButton.Text = $"Foe: {Truncate(enemyTargetName, 14)}";
        _targetCycleButton.Disabled = isResolvingRound;

        CombatantState? allyTarget = FormationRules.GetHeroAtSlot(combat, SelectedAllySlot);
        _allyTargetCycleButton.Text = $"Ally: {Truncate(allyTarget?.DisplayName ?? "--", 10)}";
        _allyTargetCycleButton.Disabled = isResolvingRound;

        // Active Front Hero Header
        if (hero is not null)
        {
            MealBuffSpec meal = HeroStatCalculator.GetActiveMealBuffs(db, game, combat);
            int effAgl = ExTurnCalculator.ComputeCombatEffectiveAgl(hero, combat, meal.AllStatsMult);
            HeroDefinition? hDef = db.Heroes.TryGetValue(hero.DefinitionId, out HeroDefinition? hd) ? hd : null;
            string fixedElem = hDef is not null && hDef.FixedElements.Count > 0
                ? string.Join("/", hDef.FixedElements)
                : "Phys";
            _activeHeroHeaderLabel.Text = $"F{SelectedFrontSlot} {hero.DisplayName} ({fixedElem})  •  EffAGL {effAgl}";
        }
        else
        {
            _activeHeroHeaderLabel.Text = "No active Front-Row hero selected";
        }

        // Rebuild Command Content
        ClearContainer(_commandContentBox);
        _defaultCommandButton = null;
        _subPanelBackButton = null;

        if (!canCommand || hero is null)
        {
            var waitLbl = new Label
            {
                Text = isResolvingRound
                    ? "Executing round actions..."
                    : "Select a living, unmerged Front-Row hero (F0–F2) to queue orders.",
                Modulate = UiThemeFactory.TextMuted
            };
            waitLbl.AddThemeFontSizeOverride("font_size", 13);
            _commandContentBox.AddChild(waitLbl);
            return;
        }

        switch (_subMode)
        {
            case CommandSubMode.Root:
                BuildRootCommandGrid(combat, game, db, hero);
                break;
            case CommandSubMode.Skills:
                BuildSkillsSubPanel(combat, game, db, hero);
                break;
            case CommandSubMode.KithArt:
                BuildKithArtSubPanel(combat, game, db, hero);
                break;
            case CommandSubMode.Items:
                BuildItemsSubPanel(combat, game, db, hero);
                break;
        }
    }

    private void BuildRootCommandGrid(CombatState combat, GameState game, BalanceDatabase db, CombatantState hero)
    {
        var grid = new GridContainer { Columns = 3 };
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 6);
        _commandContentBox.AddChild(grid);

        bool isKael = string.Equals(hero.DefinitionId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal);

        // 1. Attack
        Button atkBtn = CreateCommandButton("Attack", "Basic physical strike on targeted enemy (0 AP)", UiThemeFactory.TextLight);
        atkBtn.Pressed += () => QueueSimpleOrder(new CombatOrder
        {
            ActionType = CombatActionType.Attack,
            TargetIndex = SelectedEnemyIndex
        });
        grid.AddChild(atkBtn);
        _defaultCommandButton = atkBtn;

        // 2. Skills (Base + Open Codex or Dragon Skills)
        string skillsTitle = hero.IsDragon ? "Dragon Arts" : "Skills & Codex";
        Button sklBtn = CreateCommandButton(skillsTitle, "Use innate skills, Open Party Codex skills, or active Dragon/Hybrid Arts", UiThemeFactory.ApBlue);
        sklBtn.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            _subMode = CommandSubMode.Skills;
            RefreshCommandDeck(combat, game, db, _lastIsResolving);
            GrabDefaultCommandFocus();
        };
        grid.AddChild(sklBtn);

        // 3. Kith Art (Fixed-Element Strain Siphon!)
        string kithLabel = isKael ? "Kith / Spark" : "Kith Art (Strain)";
        Button kithBtn = CreateCommandButton(
            kithLabel,
            isKael
                ? "Kael generates Dragon Strain via Aspect Loom or Resonance Spark (+15% Strain)"
                : "Fixed-Element Strain Siphon (0 AP, consumes Battle Strain even while Kael is human!)",
            UiThemeFactory.StrainOverdrive);
        kithBtn.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            _subMode = CommandSubMode.KithArt;
            RefreshCommandDeck(combat, game, db, _lastIsResolving);
            GrabDefaultCommandFocus();
        };
        grid.AddChild(kithBtn);

        // 4. Dragon Loom / Revert (Kael) OR Guard & Observe
        if (isKael)
        {
            if (hero.IsDragon && combat.Dragon.IsActive)
            {
                Button revBtn = CreateCommandButton(
                    "Revert (+25% DEF)",
                    "Voluntary 0-AP Revert to Human Form with +25% DEF/MDEF defensive stance and safe Bond partner un-merge.",
                    UiThemeFactory.DraconicAzure);
                revBtn.Pressed += () => QueueSimpleOrder(new CombatOrder { ActionType = CombatActionType.Revert });
                grid.AddChild(revBtn);
            }
            else
            {
                bool drained = combat.Dragon.IsDrained || hero.HasStatus(StatusId.StatusDrained);
                Button loomBtn = CreateCommandButton(
                    drained ? "Dragon [DRAINED]" : "Dragon Loom",
                    drained
                        ? "Kael is Drained from Overburn and cannot transform again until resting."
                        : "Open 3-Slot Modular Aspect Loom (Chassis x Affinity x Catalyst + 5 Bond Hybrids)",
                    drained ? UiThemeFactory.TextDisabled : UiThemeFactory.DraconicAzure);
                loomBtn.Disabled = false; // Allow opening modal even when Drained so player can inspect exact disabled reasons!
                loomBtn.Pressed += () =>
                {
                    ProceduralAudioEngine.Instance?.PlayUiConfirm();
                    OpenAspectLoomRequested?.Invoke();
                };
                grid.AddChild(loomBtn);
            }
        }
        else
        {
            Button clearBtn = CreateCommandButton("Clear Order", "Clear this hero's queued Phase 0 order & release any reserved Strain", UiThemeFactory.TextMuted);
            clearBtn.Disabled = combat.QueuedFrontOrders[SelectedFrontSlot] is null;
            clearBtn.Pressed += () =>
            {
                ProceduralAudioEngine.Instance?.PlayUiCancel();
                FrontOrderCleared?.Invoke(SelectedFrontSlot);
            };
            grid.AddChild(clearBtn);
        }

        // 5. Guard & Observe (50% mitigation + Azure Rune Insight Pips!)
        Button guardBtn = CreateCommandButton(
            "Guard & Observe",
            "Mitigates 50% incoming damage AND grants +1 Azure Rune Insight Pip when foes cast learnable skills!",
            UiThemeFactory.AntiqueGoldBright);
        guardBtn.Pressed += () => QueueSimpleOrder(new CombatOrder { ActionType = CombatActionType.Guard });
        grid.AddChild(guardBtn);

        // 6. Item (Consumables + Caught Fish)
        Button itemBtn = CreateCommandButton("Item / Fish", "Use combat consumables or caught fish from inventory on selected ally", UiThemeFactory.HpGreen);
        itemBtn.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            _subMode = CommandSubMode.Items;
            RefreshCommandDeck(combat, game, db, _lastIsResolving);
            GrabDefaultCommandFocus();
        };
        grid.AddChild(itemBtn);

        // Secondary utility row: Flee (non-boss) + Clear Order (for Kael)
        var footRow = new HBoxContainer();
        footRow.AddThemeConstantOverride("separation", 6);
        _commandContentBox.AddChild(footRow);

        bool isBossPack = db.EncounterPacks.TryGetValue(combat.EncounterPackId, out EncounterPackDefinition? pack) && pack.IsBossEncounter;
        var fleeBtn = new Button
        {
            Text = isBossPack ? "Flee (Boss Locked)" : "Flee",
            Disabled = isBossPack,
            CustomMinimumSize = new Vector2(126.0f, 26.0f),
            FocusMode = FocusModeEnum.All,
            TooltipText = isBossPack ? "Cannot flee from a Boss encounter." : "Withdraw safely from battle."
        };
        fleeBtn.AddThemeFontSizeOverride("font_size", 12);
        fleeBtn.Pressed += () => QueueSimpleOrder(new CombatOrder { ActionType = CombatActionType.Flee });
        footRow.AddChild(fleeBtn);

        if (isKael && combat.QueuedFrontOrders[SelectedFrontSlot] is not null)
        {
            var clearKaelBtn = new Button
            {
                Text = "Clear Kael Order",
                CustomMinimumSize = new Vector2(130.0f, 26.0f),
                FocusMode = FocusModeEnum.All
            };
            clearKaelBtn.AddThemeFontSizeOverride("font_size", 12);
            clearKaelBtn.Pressed += () =>
            {
                ProceduralAudioEngine.Instance?.PlayUiCancel();
                FrontOrderCleared?.Invoke(SelectedFrontSlot);
            };
            footRow.AddChild(clearKaelBtn);
        }

        // Show currently queued order description if any
        CombatOrder? existing = combat.QueuedFrontOrders[SelectedFrontSlot];
        if (existing is not null)
        {
            var queuedLbl = new Label
            {
                Text = $"Queued: {FormatShortOrder(existing, db)}",
                Modulate = UiThemeFactory.HpGreen,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            queuedLbl.AddThemeFontSizeOverride("font_size", 12);
            footRow.AddChild(queuedLbl);
        }
    }

    private void BuildSkillsSubPanel(CombatState combat, GameState game, BalanceDatabase db, CombatantState hero)
    {
        AddSubPanelHeader(hero.IsDragon ? "DRAGON / HYBRID ARTS" : "BASE & OPEN CODEX SKILLS", combat, game, db);

        IReadOnlyList<string> skillIds = (hero.IsDragon && combat.Dragon.IsActive)
            ? combat.Dragon.ActiveDragonSkillIds
            : SkillCodexEngine.GetHeroAvailableCombatSkills(game, db, hero.DefinitionId);

        int existingReservedBySlot = combat.QueuedFrontOrders[SelectedFrontSlot]?.ReservedStrainCost ?? 0;
        int effectiveAvailStrain = combat.AvailableStrain + existingReservedBySlot;

        for (int i = 0; i < skillIds.Count; i++)
        {
            if (!db.Skills.TryGetValue(skillIds[i], out SkillDefinition? skill))
            {
                continue;
            }

            IReadOnlyList<ElementType> elems = ComboResolver.GetEffectiveSkillElements(skill, hero, combat.Dragon);
            string elemStr = string.Join("+", elems);
            int cd = hero.SkillCooldowns.TryGetValue(skill.Id, out int rem) ? rem : 0;
            bool enoughAp = hero.CurrentAp >= skill.ApCost;
            bool enoughStrain = skill.StrainCost <= 0 || effectiveAvailStrain >= skill.StrainCost;
            bool usable = cd == 0 && enoughAp && enoughStrain;

            string costStr = skill.StrainCost > 0
                ? $"{skill.StrainCost}% Strain"
                : (skill.StrainGain > 0 ? $"{skill.ApCost} AP / +{skill.StrainGain}% Strain" : $"{skill.ApCost} AP");
            string tags = BuildSkillTags(skill);
            string reason = !usable
                ? (cd > 0 ? $" [CD {cd}t]" : (!enoughAp ? $" [Need {skill.ApCost} AP]" : $" [Need {skill.StrainCost}% Strain]"))
                : string.Empty;

            Color elemCol = elems.Count > 0 ? UiThemeFactory.GetElementColor(elems[0]) : UiThemeFactory.TextLight;
            var btn = new Button
            {
                Text = $"{skill.Name} [{elemStr}] • {costStr}{tags}{reason}",
                Alignment = HorizontalAlignment.Left,
                Disabled = !usable,
                FocusMode = FocusModeEnum.All,
                CustomMinimumSize = new Vector2(0.0f, 30.0f),
                TooltipText = skill.Description ?? skill.Name
            };
            btn.AddThemeFontSizeOverride("font_size", 12);
            if (usable)
            {
                btn.AddThemeColorOverride("font_color", elemCol);
            }

            string capturedSkillId = skill.Id;
            TargetScope capturedScope = skill.TargetScope;
            btn.Pressed += () => QueueSkillOrder(capturedSkillId, capturedScope, CombatActionType.Skill, combat);
            _commandContentBox.AddChild(btn);
            _defaultCommandButton ??= usable ? btn : null;
        }
    }

    private void BuildKithArtSubPanel(CombatState combat, GameState game, BalanceDatabase db, CombatantState hero)
    {
        AddSubPanelHeader("KITH ART — FIXED-ELEMENT STRAIN SIPHON (0 AP)", combat, game, db);

        HeroRuntimeState? heroRuntime = game.Party.GetHero(hero.DefinitionId);
        IReadOnlyList<SkillDefinition> kithArts = heroRuntime is not null
            ? KithResonanceEngine.GetHeroKithArts(db, heroRuntime)
            : [];

        if (kithArts.Count == 0)
        {
            // Kael generates Strain via Resonance Spark / Aspect Loom
            var note = new Label
            {
                Text = "Kael fuels Battle Strain via Dragon Loom or Resonance Spark (+15% Strain, capped at 95% in human form) so his companions can siphon it!",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = UiThemeFactory.ParchmentWarm
            };
            note.AddThemeFontSizeOverride("font_size", 12);
            _commandContentBox.AddChild(note);

            if (!hero.IsDragon && db.Skills.TryGetValue("skill_kael_resonance_spark", out SkillDefinition? spark))
            {
                bool enoughAp = hero.CurrentAp >= spark.ApCost;
                var sparkBtn = new Button
                {
                    Text = $"{spark.Name} [Physical] • {spark.ApCost} AP • +15% Strain (Safe Human Cap 95%)",
                    Alignment = HorizontalAlignment.Left,
                    Disabled = !enoughAp,
                    FocusMode = FocusModeEnum.All,
                    CustomMinimumSize = new Vector2(0.0f, 34.0f),
                    TooltipText = spark.Description ?? spark.Name
                };
                sparkBtn.AddThemeFontSizeOverride("font_size", 12);
                sparkBtn.AddThemeColorOverride("font_color", UiThemeFactory.StrainOverdrive);
                sparkBtn.Pressed += () => QueueSkillOrder(spark.Id, spark.TargetScope, CombatActionType.Skill, combat);
                _commandContentBox.AddChild(sparkBtn);
                _defaultCommandButton = enoughAp ? sparkBtn : null;
            }

            return;
        }

        int existingReservedBySlot = combat.QueuedFrontOrders[SelectedFrontSlot]?.ReservedStrainCost ?? 0;
        int effectiveAvailStrain = combat.AvailableStrain + existingReservedBySlot;

        for (int i = 0; i < kithArts.Count; i++)
        {
            SkillDefinition kith = kithArts[i];
            IReadOnlyList<ElementType> fixedElems = KithResonanceEngine.GetFixedSkillElements(db, hero.DefinitionId, kith);
            string elemStr = string.Join("+", fixedElems);
            int cd = hero.SkillCooldowns.TryGetValue(kith.Id, out int rem) ? rem : 0;
            bool enoughStrain = effectiveAvailStrain >= kith.StrainCost;
            bool usable = cd == 0 && enoughStrain;
            string reason = !usable
                ? (cd > 0 ? $" [CD {cd}t]" : $" [Need {kith.StrainCost}% Strain; Avail {effectiveAvailStrain}%]")
                : string.Empty;

            Color elemCol = fixedElems.Count > 0 ? UiThemeFactory.GetElementColor(fixedElems[0]) : UiThemeFactory.StrainOverdrive;
            var btn = new Button
            {
                Text = $"{kith.Name} [Fixed: {elemStr}] • -{kith.StrainCost}% Strain • 0 AP{BuildSkillTags(kith)}{reason}",
                Alignment = HorizontalAlignment.Left,
                Disabled = !usable,
                FocusMode = FocusModeEnum.All,
                CustomMinimumSize = new Vector2(0.0f, 36.0f),
                TooltipText = kith.Description ?? kith.Name
            };
            btn.AddThemeFontSizeOverride("font_size", 12);
            if (usable)
            {
                btn.AddThemeColorOverride("font_color", elemCol);
            }

            string capturedId = kith.Id;
            TargetScope capturedScope = kith.TargetScope;
            btn.Pressed += () => QueueSkillOrder(capturedId, capturedScope, CombatActionType.KithArt, combat);
            _commandContentBox.AddChild(btn);

            if (!string.IsNullOrWhiteSpace(kith.Description))
            {
                var desc = new Label
                {
                    Text = kith.Description,
                    Modulate = UiThemeFactory.TextMuted,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart
                };
                desc.AddThemeFontSizeOverride("font_size", 11);
                _commandContentBox.AddChild(desc);
            }

            _defaultCommandButton ??= usable ? btn : null;
        }
    }

    private void BuildItemsSubPanel(CombatState combat, GameState game, BalanceDatabase db, CombatantState hero)
    {
        AddSubPanelHeader("COMBAT CONSUMABLES & CAUGHT FISH (Targets Selected Ally)", combat, game, db);

        var items = new List<(string ItemId, string Name, string EffectDesc, int RemainingStock)>();

        foreach (var kvp in game.Party.Inventory.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            if (kvp.Value <= 0)
            {
                continue;
            }

            string itemId = kvp.Key;
            int alreadyQueuedOtherSlots = 0;
            for (int s = 0; s < 3; s++)
            {
                if (s == SelectedFrontSlot) continue;
                if (combat.QueuedFrontOrders[s] is { ActionType: CombatActionType.Item } o &&
                    string.Equals(o.ItemId, itemId, StringComparison.Ordinal))
                {
                    alreadyQueuedOtherSlots++;
                }
            }

            int remaining = kvp.Value - alreadyQueuedOtherSlots;
            if (remaining <= 0)
            {
                continue;
            }

            if (db.Consumables.TryGetValue(itemId, out ConsumableDefinition? con))
            {
                items.Add((itemId, con.Name, FormatItemEffect(con.Effect, con.Amount), remaining));
            }
            else if (db.FishSpecies.TryGetValue(itemId, out FishSpeciesDefinition? fish))
            {
                items.Add((itemId, $"{fish.Name} (Fish)", FormatItemEffect(fish.CombatEffect.Type, fish.CombatEffect.Amount), remaining));
            }
        }

        if (items.Count == 0)
        {
            var emptyLbl = new Label
            {
                Text = "No combat consumables or fish remaining in inventory.",
                Modulate = UiThemeFactory.TextMuted
            };
            emptyLbl.AddThemeFontSizeOverride("font_size", 12);
            _commandContentBox.AddChild(emptyLbl);
            return;
        }

        CombatantState? ally = FormationRules.GetHeroAtSlot(combat, SelectedAllySlot) ?? hero;
        for (int i = 0; i < items.Count; i++)
        {
            (string itemId, string name, string effectDesc, int stock) = items[i];
            var btn = new Button
            {
                Text = $"{name} x{stock}  •  {effectDesc}  ->  {ally.DisplayName}",
                Alignment = HorizontalAlignment.Left,
                FocusMode = FocusModeEnum.All,
                CustomMinimumSize = new Vector2(0.0f, 30.0f)
            };
            btn.AddThemeFontSizeOverride("font_size", 12);
            btn.AddThemeColorOverride("font_color", UiThemeFactory.HpGreen);

            string capturedItemId = itemId;
            string capturedTargetId = ally.Id;
            int capturedTargetSlot = ally.SlotIndex;
            btn.Pressed += () => QueueSimpleOrder(new CombatOrder
            {
                ActionType = CombatActionType.Item,
                ItemId = capturedItemId,
                TargetId = capturedTargetId,
                TargetIndex = capturedTargetSlot
            });
            _commandContentBox.AddChild(btn);
            _defaultCommandButton ??= btn;
        }
    }

    private void AddSubPanelHeader(string title, CombatState combat, GameState game, BalanceDatabase db)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        _commandContentBox.AddChild(row);

        var backBtn = new Button
        {
            Text = "← Back",
            CustomMinimumSize = new Vector2(68.0f, 24.0f),
            FocusMode = FocusModeEnum.All
        };
        backBtn.AddThemeFontSizeOverride("font_size", 11);
        backBtn.Pressed += () =>
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            _subMode = CommandSubMode.Root;
            RefreshCommandDeck(combat, game, db, _lastIsResolving);
            GrabDefaultCommandFocus();
        };
        row.AddChild(backBtn);
        _subPanelBackButton = backBtn;

        var lbl = new Label
        {
            Text = title,
            Modulate = UiThemeFactory.AntiqueGoldBright,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        lbl.AddThemeFontSizeOverride("font_size", 12);
        row.AddChild(lbl);
    }

    private void RefreshReserveVentAndExecute(CombatState combat, GameState game, BalanceDatabase db, bool isResolvingRound)
    {
        ClearContainer(_ventListBox);

        CombatOrder? queuedVent = combat.QueuedReserveVent;
        bool hasQueuedVent = queuedVent is not null && !string.IsNullOrWhiteSpace(queuedVent.SkillId);
        _clearVentButton.Visible = hasQueuedVent && !isResolvingRound && combat.Phase == CombatPhase.CommandInput;

        if (hasQueuedVent && db.Skills.TryGetValue(queuedVent!.SkillId!, out SkillDefinition? qSkill))
        {
            CombatantState? qActor = FormationRules.GetHeroAtSlot(combat, queuedVent.ActorSlotIndex);
            _ventStatusLabel.Text = $"FILLED: {qActor?.DisplayName} — {qSkill.Name} (-{queuedVent.ReservedStrainCost}%)";
            _ventStatusLabel.Modulate = UiThemeFactory.AntiqueGoldBright;
        }
        else
        {
            _ventStatusLabel.Text = $"1/Rd Slot OPEN  •  Avail Strain: {combat.AvailableStrain}%";
            _ventStatusLabel.Modulate = UiThemeFactory.TextMuted;
        }

        int prevVentReserved = queuedVent?.ReservedStrainCost ?? 0;
        int effectiveAvailForVent = combat.AvailableStrain + prevVentReserved;

        for (int slot = 3; slot <= 5; slot++)
        {
            CombatantState? backHero = FormationRules.GetHeroAtSlot(combat, slot);
            if (backHero is null)
            {
                continue;
            }

            HeroRuntimeState? runtime = game.Party.GetHero(backHero.DefinitionId);
            IReadOnlyList<SkillDefinition> vents = runtime is not null
                ? KithResonanceEngine.GetHeroReserveVents(db, runtime)
                : [];
            if (vents.Count == 0)
            {
                continue;
            }

            SkillDefinition ventSkill = vents[0];
            bool isThisQueued = hasQueuedVent &&
                                queuedVent!.ActorSlotIndex == slot &&
                                string.Equals(queuedVent.SkillId, ventSkill.Id, StringComparison.Ordinal);

            int cd = backHero.SkillCooldowns.TryGetValue(ventSkill.Id, out int rem) ? rem : 0;
            bool canQueue = !isResolvingRound &&
                            combat.Phase == CombatPhase.CommandInput &&
                            combat.Outcome == CombatOutcome.Ongoing &&
                            backHero.IsAlive &&
                            !backHero.IsMerged &&
                            cd == 0 &&
                            effectiveAvailForVent >= ventSkill.StrainCost;

            string statusSuffix = isThisQueued
                ? " [QUEUED ✓]"
                : (!backHero.IsAlive
                    ? " [KO]"
                    : (cd > 0 ? $" [CD {cd}t]" : (effectiveAvailForVent < ventSkill.StrainCost ? $" [Need {ventSkill.StrainCost}%]" : string.Empty)));

            var btn = new Button
            {
                Text = $"{backHero.DisplayName}: {ventSkill.Name} (-{ventSkill.StrainCost}%){statusSuffix}",
                Alignment = HorizontalAlignment.Left,
                Disabled = !canQueue && !isThisQueued,
                FocusMode = FocusModeEnum.All,
                CustomMinimumSize = new Vector2(0.0f, 34.0f),
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                TooltipText = $"{ventSkill.Description ?? ventSkill.Name}\n(Executes Phase 1 — Before Fast Dragons!)"
            };
            btn.AddThemeFontSizeOverride("font_size", 11);

            if (isThisQueued)
            {
                btn.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateBadgeStyle(UiThemeFactory.AntiqueGoldBright));
                btn.AddThemeColorOverride("font_color", UiThemeFactory.ParchmentLight);
            }
            else if (canQueue)
            {
                btn.AddThemeColorOverride("font_color", UiThemeFactory.DraconicAzure);
            }

            string capturedHeroId = backHero.DefinitionId;
            string capturedVentId = ventSkill.Id;
            bool capturedQueued = isThisQueued;
            btn.Pressed += () =>
            {
                if (capturedQueued)
                {
                    ProceduralAudioEngine.Instance?.PlayUiCancel();
                    ReserveVentCleared?.Invoke();
                }
                else
                {
                    ProceduralAudioEngine.Instance?.PlayUiConfirm();
                    ReserveVentQueued?.Invoke(capturedHeroId, capturedVentId);
                }
            };
            _ventListBox.AddChild(btn);
        }

        // Execute Round Button State
        int aliveFront = 0;
        int queuedFront = 0;
        for (int s = 0; s < 3; s++)
        {
            CombatantState? fh = FormationRules.GetHeroAtSlot(combat, s);
            if (fh is not null && fh.IsAlive && !fh.IsMerged)
            {
                aliveFront++;
                if (combat.QueuedFrontOrders[s] is not null)
                {
                    queuedFront++;
                }
            }
        }

        bool allReady = aliveFront > 0 && queuedFront >= aliveFront;
        _executeRoundButton.Disabled = isResolvingRound ||
                                       combat.Phase != CombatPhase.CommandInput ||
                                       combat.Outcome != CombatOutcome.Ongoing;
        _executeRoundButton.Text = isResolvingRound
            ? "EXECUTING..."
            : (allReady ? $"EXECUTE ROUND ({queuedFront}/{aliveFront} READY!)" : $"EXECUTE ROUND ({queuedFront}/{aliveFront})");

        if (allReady && !_executeRoundButton.Disabled)
        {
            _executeRoundButton.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateBadgeStyle(UiThemeFactory.AntiqueGoldBright));
            _executeRoundButton.AddThemeColorOverride("font_color", UiThemeFactory.ParchmentLight);
        }
        else
        {
            _executeRoundButton.RemoveThemeStyleboxOverride("normal");
            _executeRoundButton.RemoveThemeColorOverride("font_color");
        }
    }

    private void RefreshEventTicker(CombatState combat, GameState game)
    {
        bool showMath = game.ShowExactMathLog;
        _tickerHeaderLabel.Text = showMath
            ? "COMBAT LOG + EXACT MATH TELEMETRY"
            : "COMBAT EVENT TICKER";

        var sb = new StringBuilder();
        if (showMath)
        {
            IReadOnlyList<TelemetryEvent> recent = game.Telemetry.GetRecent(18);
            for (int i = 0; i < recent.Count; i++)
            {
                TelemetryEvent ev = recent[i];
                Color col = ev.EventType switch
                {
                    TelemetryEventType.Combo => UiThemeFactory.AntiqueGoldBright,
                    TelemetryEventType.ReserveVent or TelemetryEventType.ReserveAssist => UiThemeFactory.DraconicAzure,
                    TelemetryEventType.Overburn => UiThemeFactory.StrainOverburn,
                    TelemetryEventType.SkillLearned or TelemetryEventType.InsightGain => new Color("#6EEBFF"),
                    TelemetryEventType.DisruptBreak or TelemetryEventType.ExTurn => UiThemeFactory.HpGreen,
                    _ => UiThemeFactory.ParchmentWarm
                };
                sb.AppendLine($"[color=#{col.ToHtml(false)}][R{ev.RoundNumber} {ev.EventType}] {EscapeBbCode(ev.Summary)}[/color]");
            }

            if (combat.RoundLog.Count > 0)
            {
                sb.AppendLine("[color=#8C99AA]--- Round Log ---[/color]");
                int start = Math.Max(0, combat.RoundLog.Count - 10);
                for (int i = start; i < combat.RoundLog.Count; i++)
                {
                    CombatLogEntry entry = combat.RoundLog[i];
                    sb.AppendLine($"[color=#E6D6B8]R{entry.RoundNumber} {EscapeBbCode(entry.Message)}[/color]");
                }
            }
        }
        else
        {
            for (int i = 0; i < _tickerLines.Count; i++)
            {
                sb.AppendLine(_tickerLines[i]);
            }

            if (_tickerLines.Count == 0 && combat.RoundLog.Count > 0)
            {
                int start = Math.Max(0, combat.RoundLog.Count - 12);
                for (int i = start; i < combat.RoundLog.Count; i++)
                {
                    sb.AppendLine($"[color=#F5EFE2]{EscapeBbCode(combat.RoundLog[i].Message)}[/color]");
                }
            }
        }

        _tickerRichText.Text = sb.ToString();
    }

    // =========================================================================
    // Interaction Helpers
    // =========================================================================

    private void QueueSimpleOrder(CombatOrder order)
    {
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        _subMode = CommandSubMode.Root;
        FrontOrderQueued?.Invoke(SelectedFrontSlot, order);
    }

    private void QueueSkillOrder(string skillId, TargetScope scope, CombatActionType actionType, CombatState combat)
    {
        CombatantState? ally = FormationRules.GetHeroAtSlot(combat, SelectedAllySlot);
        var order = new CombatOrder
        {
            ActionType = actionType,
            SkillId = skillId,
            TargetIndex = scope == TargetScope.SingleAlly ? SelectedAllySlot : SelectedEnemyIndex,
            TargetId = scope == TargetScope.SingleAlly ? ally?.Id : null
        };
        QueueSimpleOrder(order);
    }

    private void OnSwapButtonPressed(int clickedSlot)
    {
        if (_lastCombat is null || _lastGame is null || _lastDb is null)
        {
            return;
        }

        if (_swapSourceSlot < 0)
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            _swapSourceSlot = clickedSlot;
            RefreshPartyStrip(_lastCombat, _lastGame, _lastDb, _lastIsResolving);
            return;
        }

        if (_swapSourceSlot == clickedSlot)
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            _swapSourceSlot = -1;
            RefreshPartyStrip(_lastCombat, _lastGame, _lastDb, _lastIsResolving);
            return;
        }

        int source = _swapSourceSlot;
        _swapSourceSlot = -1;
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        SlotSwapRequested?.Invoke(source, clickedSlot);
    }

    private void CycleEnemyTarget()
    {
        if (_lastCombat is null || _lastCombat.Enemies.Count == 0)
        {
            return;
        }

        int count = _lastCombat.Enemies.Count;
        for (int offset = 1; offset <= count; offset++)
        {
            int next = (SelectedEnemyIndex + offset) % count;
            if (_lastCombat.Enemies[next].IsAlive)
            {
                ProceduralAudioEngine.Instance?.PlayUiMove();
                SelectEnemyTarget(next);
                return;
            }
        }
    }

    private void CycleAllyTarget()
    {
        if (_lastCombat is null)
        {
            return;
        }

        for (int offset = 1; offset <= 6; offset++)
        {
            int next = (SelectedAllySlot + offset) % 6;
            CombatantState? h = FormationRules.GetHeroAtSlot(_lastCombat, next);
            if (h is not null && h.IsAlive && !h.IsMerged)
            {
                SelectedAllySlot = next;
                ProceduralAudioEngine.Instance?.PlayUiMove();
                if (_lastGame is not null && _lastDb is not null)
                {
                    RefreshCommandDeck(_lastCombat, _lastGame, _lastDb, _lastIsResolving);
                }

                return;
            }
        }
    }

    private void EnsureValidSelections(CombatState combat)
    {
        CombatantState? curFront = FormationRules.GetHeroAtSlot(combat, SelectedFrontSlot);
        if (curFront is null || !curFront.IsAlive || curFront.IsMerged)
        {
            for (int s = 0; s < 3; s++)
            {
                CombatantState? candidate = FormationRules.GetHeroAtSlot(combat, s);
                if (candidate is not null && candidate.IsAlive && !candidate.IsMerged)
                {
                    SelectedFrontSlot = s;
                    break;
                }
            }
        }

        if (SelectedEnemyIndex < 0 || SelectedEnemyIndex >= combat.Enemies.Count || !combat.Enemies[SelectedEnemyIndex].IsAlive)
        {
            for (int i = 0; i < combat.Enemies.Count; i++)
            {
                if (combat.Enemies[i].IsAlive)
                {
                    SelectedEnemyIndex = i;
                    break;
                }
            }
        }

        CombatantState? curAlly = FormationRules.GetHeroAtSlot(combat, SelectedAllySlot);
        if (curAlly is null || !curAlly.IsAlive || curAlly.IsMerged)
        {
            SelectedAllySlot = SelectedFrontSlot;
        }
    }

    private void UpdateMathLogButtonStyle()
    {
        if (IsExactMathLogVisible)
        {
            _mathLogToggleButton.Text = "Math: ON";
            _mathLogToggleButton.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
        }
        else
        {
            _mathLogToggleButton.Text = "Math Log";
            _mathLogToggleButton.RemoveThemeColorOverride("font_color");
        }
    }

    // =========================================================================
    // Formatting & Styling Helpers
    // =========================================================================

    private static Control CreateInitiativeCard(InitiativeRibbonEntry entry, BalanceDatabase db, bool inBracket)
    {
        var card = new PanelContainer();
        Color borderCol = entry.IsPlayer
            ? (inBracket ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.DraconicAzure)
            : UiThemeFactory.StrainFeral;
        card.AddThemeStyleboxOverride("panel", CreateBracketChipStyle(borderCol, glowing: false));

        string actionName = entry.IsPlayer
            ? (entry.Order is not null ? FormatShortOrder(entry.Order, db) : "Order")
            : (!string.IsNullOrWhiteSpace(entry.PreviewSkillId) && db.Skills.TryGetValue(entry.PreviewSkillId, out SkillDefinition? es)
                ? Truncate(es.Name, 14)
                : "Act");

        var lbl = new Label
        {
            Text = $"{Truncate(entry.DisplayName, 11)} ({entry.InitiativeScore})\n{actionName}",
            Modulate = entry.IsPlayer ? UiThemeFactory.TextLight : new Color("#FFCACA")
        };
        lbl.AddThemeFontSizeOverride("font_size", 11);
        card.AddChild(lbl);
        return card;
    }

    private static string FormatBracketPreviewTag(ComboBracketPreview bracket)
    {
        string name = bracket.OutputDisplayName ?? bracket.HighestResolutionType.ToString();
        return bracket.HighestResolutionType switch
        {
            ComboResolutionType.Catastrophe => $"☄ CATASTROPHE: {name} [PIERCE]",
            ComboResolutionType.SignatureFinisher => $"★ FINISHER: {name}",
            ComboResolutionType.DirectionalFusion => $"⚡ FUSION: {name}",
            ComboResolutionType.ResonanceAmp => $"✦ AMP: {name}",
            ComboResolutionType.BuffBroadcast => FormatBroadcastPreview(bracket, name),
            ComboResolutionType.PhysicalChain => $"⚔ CHAIN: {name}",
            _ => name
        };
    }

    private static string FormatBroadcastPreview(ComboBracketPreview bracket, string fallbackName)
    {
        ComboStepResolution? step = bracket.StepResolutions.LastOrDefault(s => s.BroadcastBuffs.Count > 0);
        if (step is null || step.BroadcastBuffs.Count == 0)
        {
            return $"◈ BROADCAST: {fallbackName}";
        }

        var parts = step.BroadcastBuffs.Select(b => ShortStatusTag(b.BroadcastStatusId));
        return $"◈ BROADCAST -> Front {string.Join("+", parts)}";
    }

    private static Color GetComboResolutionColor(ComboResolutionType type) => type switch
    {
        ComboResolutionType.Catastrophe => UiThemeFactory.StrainOverburn,
        ComboResolutionType.SignatureFinisher => UiThemeFactory.AntiqueGoldBright,
        ComboResolutionType.DirectionalFusion => UiThemeFactory.StrainOverdrive,
        ComboResolutionType.ResonanceAmp => UiThemeFactory.DraconicAzure,
        ComboResolutionType.BuffBroadcast => UiThemeFactory.HpGreen,
        ComboResolutionType.PhysicalChain => UiThemeFactory.ParchmentLight,
        _ => UiThemeFactory.AntiqueGold
    };

    private static string FormatShortOrder(CombatOrder order, BalanceDatabase db) => order.ActionType switch
    {
        CombatActionType.Attack => "Attack",
        CombatActionType.Guard => "Guard+Obs",
        CombatActionType.Transform => FormatTransformShortName(order, db),
        CombatActionType.Revert => "Revert",
        CombatActionType.Flee => "Flee",
        CombatActionType.Item => !string.IsNullOrWhiteSpace(order.ItemId)
            ? Truncate(ResolveItemDisplayName(db, order.ItemId), 14)
            : "Item",
        CombatActionType.KithArt or CombatActionType.Skill => !string.IsNullOrWhiteSpace(order.SkillId) &&
            db.Skills.TryGetValue(order.SkillId, out SkillDefinition? sk)
            ? Truncate(sk.Name, 15)
            : order.ActionType.ToString(),
        _ => order.ActionType.ToString()
    };

    private static string FormatTransformShortName(CombatOrder order, BalanceDatabase db)
    {
        if (!string.IsNullOrWhiteSpace(order.BondPartnerHeroId) &&
            db.AllyHybridsByPartnerHeroId.TryGetValue(order.BondPartnerHeroId, out AllyHybridDefinition? hyb))
        {
            return $"Loom:{Truncate(hyb.Name, 11)}";
        }

        if (!string.IsNullOrWhiteSpace(order.ChassisId) &&
            db.Chassis.TryGetValue(order.ChassisId, out ChassisDefinition? ch))
        {
            return $"Loom:{Truncate(ch.Name, 11)}";
        }

        return "Dragon Loom";
    }

    private static string BuildSkillTags(SkillDefinition skill)
    {
        var tags = new List<string>();
        if (skill.TargetScope == TargetScope.AllEnemies) tags.Add("AoE");
        else if (skill.TargetScope == TargetScope.FrontAllies) tags.Add("Front");
        if (skill.PiercesFlatBarrier) tags.Add("PIERCE");
        if (skill.IsBuffBroadcaster) tags.Add("Broadcaster");
        if (skill.Broadcastable) tags.Add("Broadcastable");
        if (skill.DisruptBuildup > 0) tags.Add($"+{skill.DisruptBuildup} Disrupt");
        if (skill.PriorityOffset > 0) tags.Add("Fast");
        else if (skill.PriorityOffset < 0) tags.Add("Heavy");
        return tags.Count > 0 ? $" ({string.Join(", ", tags)})" : string.Empty;
    }

    private static string FormatEnemyAffinities(CombatantState enemy)
    {
        var weak = new List<string>();
        var resist = new List<string>();
        var immune = new List<string>();
        var absorb = new List<string>();

        foreach (var kvp in enemy.ElementAffinities)
        {
            switch (kvp.Value)
            {
                case ElementAffinity.Weak: weak.Add(kvp.Key.ToString()); break;
                case ElementAffinity.Resist: resist.Add(kvp.Key.ToString()); break;
                case ElementAffinity.Immune: immune.Add(kvp.Key.ToString()); break;
                case ElementAffinity.Absorb: absorb.Add(kvp.Key.ToString()); break;
            }
        }

        var parts = new List<string>();
        if (weak.Count > 0) parts.Add($"WK:{string.Join(",", weak)}");
        if (resist.Count > 0) parts.Add($"RS:{string.Join(",", resist)}");
        if (immune.Count > 0) parts.Add($"IM:{string.Join(",", immune)}");
        if (absorb.Count > 0) parts.Add($"AB:{string.Join(",", absorb)}");
        return string.Join("  |  ", parts);
    }

    private static string BuildCompactStatusString(CombatantState combatant)
    {
        var tags = new List<string>();
        if (combatant.IsGuarding)
        {
            tags.Add("GRD");
        }

        for (int i = 0; i < combatant.Statuses.Count; i++)
        {
            ActiveStatusInstance s = combatant.Statuses[i];
            if (s.RemainingTurns == 0)
            {
                continue;
            }

            string t = ShortStatusTag(s.StatusId);
            tags.Add(s.RemainingTurns > 0 ? $"{t}({s.RemainingTurns})" : t);
        }

        return string.Join(" ", tags);
    }

    private static string ShortStatusTag(StatusId id) => id switch
    {
        StatusId.BuffMight => "MGT",
        StatusId.BuffAegis => "AEG",
        StatusId.BuffHaste => "HST",
        StatusId.BuffFocus => "FOC",
        StatusId.BuffWard100 => "WRD100",
        StatusId.BuffBarrier50 => "BAR50",
        StatusId.BuffBarrier35 => "BAR35",
        StatusId.BuffTaunt => "TNT",
        StatusId.BuffBastionCounter => "CTR100",
        StatusId.StatusTethered => "TETH",
        StatusId.StatusRattled => "RATL",
        StatusId.StatusDrained => "DRN",
        StatusId.StatusDisrupted => "DSRPT",
        StatusId.DebuffWeaken => "WKN",
        StatusId.DebuffSunder => "SND",
        StatusId.DebuffSlow => "SLW",
        StatusId.DebuffBlind => "BLD",
        StatusId.DotBurn => "BRN",
        StatusId.DotPoison => "PSN",
        _ => id.ToString()
    };

    private static string GetFormationTooltip(FormationType formation) => formation switch
    {
        FormationType.Standard => "Standard [Aggro 33/33/33]: Balanced 1.00x stats on all Front slots.",
        FormationType.Vanguard => "Vanguard [Aggro 55/25/20]: Slot 0 gets +40% PWR, 2x Counter Rate, -15% DEF.",
        FormationType.Bulwark => "Bulwark [Aggro 33/33/33]: All Front slots gain +25% DEF & MDEF, -20% AGL.",
        FormationType.Relay => "Relay [Aggro 33/33/33]: Slots 1 & 2 inherit Slot 0's EffAGL while S0 is alive & unmerged; all Front -40% DEF/MDEF.",
        FormationType.Sanctum => "Sanctum [Aggro 45/40/15]: Slot 2 gains +35% INT & +35% Heal Power with minimal aggro.",
        _ => formation.ToString()
    };

    private static string FormatItemEffect(string effectType, int amount) => effectType switch
    {
        "heal_hp" => $"+{amount} HP",
        "restore_ap" => $"+{amount} AP",
        "reduce_strain" => $"-{amount}% Strain",
        "heal_hp_and_ap" => $"+{amount} HP & AP",
        _ => $"{effectType} ({amount})"
    };

    private static string ResolveItemDisplayName(BalanceDatabase db, string itemId)
    {
        if (db.Consumables.TryGetValue(itemId, out ConsumableDefinition? c)) return c.Name;
        if (db.Reagents.TryGetValue(itemId, out ReagentDefinition? r)) return r.Name;
        if (db.Equipment.TryGetValue(itemId, out EquipmentDefinition? e)) return e.Name;
        if (db.FishSpecies.TryGetValue(itemId, out FishSpeciesDefinition? f)) return f.Name;
        if (db.FishingLures.TryGetValue(itemId, out FishingLureDefinition? l)) return l.Name;
        if (db.FishingRods.TryGetValue(itemId, out FishingRodDefinition? rod)) return rod.Name;
        return itemId;
    }

    private static Button CreateCommandButton(string text, string tooltip, Color color)
    {
        var btn = new Button
        {
            Text = text,
            TooltipText = tooltip,
            CustomMinimumSize = new Vector2(0.0f, 38.0f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.All
        };
        btn.AddThemeFontSizeOverride("font_size", 13);
        btn.AddThemeColorOverride("font_color", color);
        return btn;
    }

    private static Control CreateMiniMeter(string labelText, int current, int max, Color fillColor)
    {
        var bar = new ProgressBar
        {
            MinValue = 0.0,
            MaxValue = Math.Max(1, max),
            Value = Math.Clamp(current, 0, Math.Max(1, max)),
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(102.0f, 15.0f)
        };
        bar.AddThemeStyleboxOverride("fill", UiThemeFactory.CreateHudBarStyle(fillColor));

        var lbl = new Label
        {
            Text = labelText,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        lbl.SetAnchorsPreset(LayoutPreset.FullRect);
        lbl.AddThemeFontSizeOverride("font_size", 10);
        bar.AddChild(lbl);
        return bar;
    }

    private static StyleBoxFlat CreateHudPanelStyle(float alpha, Color? border = null) => new()
    {
        BgColor = new Color(UiThemeFactory.SlatePanel, alpha),
        BorderColor = border ?? UiThemeFactory.AntiqueGold,
        BorderWidthLeft = 2,
        BorderWidthRight = 2,
        BorderWidthTop = 2,
        BorderWidthBottom = 2,
        CornerRadiusTopLeft = 6,
        CornerRadiusTopRight = 6,
        CornerRadiusBottomLeft = 6,
        CornerRadiusBottomRight = 6,
        ContentMarginLeft = 8,
        ContentMarginRight = 8,
        ContentMarginTop = 6,
        ContentMarginBottom = 6
    };

    private static StyleBoxFlat CreateCompactCardStyle(bool isSelected, Color borderColor, bool isFront) => new()
    {
        BgColor = isSelected
            ? new Color(UiThemeFactory.SlateHover, 0.94f)
            : new Color(isFront ? UiThemeFactory.SlateDark : UiThemeFactory.SlateVoid, 0.90f),
        BorderColor = borderColor,
        BorderWidthLeft = isSelected ? 3 : 2,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 4,
        CornerRadiusTopRight = 4,
        CornerRadiusBottomLeft = 4,
        CornerRadiusBottomRight = 4,
        ContentMarginLeft = 5,
        ContentMarginRight = 5,
        ContentMarginTop = 2,
        ContentMarginBottom = 2
    };

    private static StyleBoxFlat CreateBracketChipStyle(Color borderColor, bool glowing) => new()
    {
        BgColor = new Color(borderColor.Darkened(0.72f), glowing ? 0.94f : 0.88f),
        BorderColor = borderColor,
        BorderWidthLeft = glowing ? 3 : 2,
        BorderWidthRight = glowing ? 3 : 2,
        BorderWidthTop = glowing ? 2 : 1,
        BorderWidthBottom = glowing ? 2 : 1,
        CornerRadiusTopLeft = 5,
        CornerRadiusTopRight = 5,
        CornerRadiusBottomLeft = 5,
        CornerRadiusBottomRight = 5,
        ContentMarginLeft = 6,
        ContentMarginRight = 6,
        ContentMarginTop = 3,
        ContentMarginBottom = 3,
        ShadowSize = glowing ? 6 : 0,
        ShadowColor = glowing ? new Color(borderColor, 0.45f) : Colors.Transparent
    };

    private static string Truncate(string s, int maxLen) =>
        s.Length <= maxLen ? s : string.Concat(s.AsSpan(0, Math.Max(1, maxLen - 1)), "…");

    private static string EscapeBbCode(string text) =>
        text.Replace("[", "[lb]", StringComparison.Ordinal);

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
