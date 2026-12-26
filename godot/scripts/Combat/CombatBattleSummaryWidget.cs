using System.Text;
using Dracokith.App;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// Post-battle Victory / Defeat / Ironbound Collapse / Safe Withdrawal summary modal (<c>BattleSummaryOverlay</c>).
/// Formats EXP rewards dynamically for any recruited party size (<c>1..6</c> heroes).
/// </summary>
internal sealed partial class CombatBattleSummaryWidget : Control
{
    public event Action? ContinueConfirmed;

    private Label _titleLabel = null!;
    private RichTextLabel _bodyRich = null!;
    private Button _confirmButton = null!;
    private bool _built;

    public bool IsSummaryOpen => _built && Visible;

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

        Name = "BattleSummaryOverlay";
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsPreset(LayoutPreset.FullRect);
        Visible = false;

        var backdrop = new ColorRect
        {
            Color = new Color(0.03f, 0.05f, 0.09f, 0.72f),
            MouseFilter = MouseFilterEnum.Stop
        };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Pass };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(640.0f, 380.0f)
        };
        card.AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatInspectStyle(UiThemeFactory.AntiqueGoldBright));
        center.AddChild(card);

        var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 10);
        card.AddChild(vbox);

        _titleLabel = new Label
        {
            Text = "VICTORY!",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = UiThemeFactory.AntiqueGoldBright,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _titleLabel.AddThemeFontSizeOverride("font_size", 24);
        vbox.AddChild(_titleLabel);

        vbox.AddChild(new HSeparator());

        _bodyRich = new RichTextLabel
        {
            BbcodeEnabled = true,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            ScrollActive = true
        };
        _bodyRich.AddThemeFontSizeOverride("normal_font_size", UiThemeFactory.CombatPrimaryFontSize);
        _bodyRich.AddThemeFontSizeOverride("bold_font_size", UiThemeFactory.CombatHeaderFontSize);
        vbox.AddChild(_bodyRich);

        _confirmButton = new Button
        {
            Name = "BtnBattleSummaryContinue",
            Text = "Continue  [Enter / Space / A]",
            CustomMinimumSize = new Vector2(280.0f, 42.0f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            FocusMode = FocusModeEnum.All
        };
        _confirmButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatHeaderFontSize);
        _confirmButton.Pressed += () => ContinueConfirmed?.Invoke();
        vbox.AddChild(_confirmButton);

        _built = true;
    }

    public void ShowSummary(BattleEndSummary summary, CombatState combat, GameState game, BalanceDatabase db, bool grabFocus = true)
    {
        ArgumentNullException.ThrowIfNull(summary);
        EnsureBuilt();

        _titleLabel.Text = summary.Outcome switch
        {
            CombatOutcome.Victory => "VICTORY!",
            CombatOutcome.IronboundCollapse => "IRONBOUND COLLAPSE — 100% OVERBURN",
            CombatOutcome.Defeat => "PARTY DEFEATED",
            CombatOutcome.Fled => "SAFE WITHDRAWAL",
            _ => "BATTLE ENDED"
        };
        _titleLabel.Modulate = summary.Outcome switch
        {
            CombatOutcome.Victory => UiThemeFactory.AntiqueGoldBright,
            CombatOutcome.IronboundCollapse => UiThemeFactory.StrainOverburn,
            CombatOutcome.Defeat => UiThemeFactory.StrainFeral,
            _ => UiThemeFactory.DraconicAzure
        };

        var sb = new StringBuilder();
        sb.AppendLine($"[b]Rounds Elapsed:[/b] {summary.RoundsElapsed}  (Par: {summary.ParRounds})");

        if (game.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom) || summary.CommittedDelveStrain > 0)
        {
            string strainHex = UiThemeFactory.GetStrainBandColor(CombatDomainHelpers.GetStrainBand(summary.CommittedDelveStrain)).ToHtml(false);
            sb.AppendLine($"[b]Delve Strain Carried:[/b] [color=#{strainHex}]{summary.CommittedDelveStrain}%[/color]");
        }

        if (summary.Outcome == CombatOutcome.Victory)
        {
            sb.AppendLine();
            sb.AppendLine(CombatHudFormatters.FormatPartyExpLine(summary, game, db));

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
                        levelUps.Add($"{hName} Lv{hr.OldLevel}→{hr.NewLevel}");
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
                    dropLabels.Add($"{CombatHudFormatters.ResolveItemDisplayName(db, itemId)} x{qty}");
                }

                sb.AppendLine($"[b]Drops:[/b] {string.Join(", ", dropLabels)}");
            }

            if (summary.HavenTickResult is not null && game.Progression.HasFeature(CanonicalFeatureFlags.HavenHub))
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
                    string rankUp = ba.RankedUp ? $" → Rank {ba.NewBondRank}!" : string.Empty;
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
            sb.AppendLine($"[color=#F29B38][b]KO Exhaustion (-10% MaxHP):[/b] {string.Join(", ", names)} (Clear at Town Inn / Haven Shrine)[/color]");
        }

        _bodyRich.Text = sb.ToString();
        Visible = true;
        SetFocusActive(grabFocus);
        if (grabFocus)
        {
            GrabContinueFocus();
        }
    }

    public void SetFocusActive(bool active)
    {
        if (!_built)
        {
            return;
        }

        _confirmButton.FocusMode = active && Visible && !_confirmButton.Disabled
            ? FocusModeEnum.All
            : FocusModeEnum.None;

        if (!active && _confirmButton.HasFocus())
        {
            _confirmButton.ReleaseFocus();
        }
    }

    public void GrabContinueFocus()
    {
        if (!_built || !Visible || _confirmButton.Disabled || _confirmButton.FocusMode == FocusModeEnum.None)
        {
            return;
        }

        _confirmButton.GrabFocus();
    }

    public void HideSummary()
    {
        if (_built)
        {
            SetFocusActive(false);
            Visible = false;
        }
    }
}
