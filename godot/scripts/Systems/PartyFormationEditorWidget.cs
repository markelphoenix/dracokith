using Dracokith.App;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Godot;

namespace Dracokith.Systems;

/// <summary>
/// Reusable out-of-combat Party Formation &amp; Front/Back Row Lineup Editor mounted in both
/// <see cref="CampfireOverlayController"/> and <see cref="CodexMentorOverlayController"/>.
/// Progressively reveals Formations (Stage 2 / Lyra) and the 3+3 Back Row (Stage 3 / Brenna, 4+ heroes),
/// enforces the Empty Front-Row Guard via <see cref="GameSession.TrySwapOutOfCombatPartySlots"/>,
/// and updates in place without destructive focus churn.
/// </summary>
public partial class PartyFormationEditorWidget : VBoxContainer
{
    private static readonly FormationType[] CanonicalFormations =
    [
        FormationType.Standard,
        FormationType.Vanguard,
        FormationType.Bulwark,
        FormationType.Relay,
        FormationType.Sanctum
    ];

    private readonly Button[] _slotButtons = new Button[6];
    private readonly Dictionary<FormationType, Button> _formationButtons = new();

    private Label _titleLabel = null!;
    private Label _selectionHintLabel = null!;
    private VBoxContainer _frontRowSection = null!;
    private HBoxContainer _frontRowSlotsContainer = null!;
    private VBoxContainer _backRowSection = null!;
    private HBoxContainer _backRowSlotsContainer = null!;
    private VBoxContainer _formationSelectorSection = null!;
    private Label _formationSummaryLabel = null!;

    private int _selectedSlot = -1;
    private bool _uiBuilt;

    public int SelectedSlot => _selectedSlot;

    public bool IsBackRowSectionVisible => _backRowSection is not null && _backRowSection.Visible;

    public bool IsFormationSelectorVisible => _formationSelectorSection is not null && _formationSelectorSection.Visible;

    public PartyFormationEditorWidget()
    {
        Name = "PartyFormationEditor";
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        AddThemeConstantOverride("separation", 10);
    }

    public override void _Ready()
    {
        EnsureUiBuilt();
    }

    public void Refresh(GameSession session)
    {
        EnsureUiBuilt();
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        GameState state = session.State;
        BalanceDatabase db = session.Db;
        state.Party.EnsureSlotArraysNormalized();

        int heroCount = state.Party.Heroes.Count;
        bool backRowAllowed = heroCount >= 4 && state.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes);
        bool formationsAllowed = heroCount >= 2 && state.Progression.HasFeature(CanonicalFeatureFlags.Formations);

        if (_selectedSlot >= 3 && !backRowAllowed)
        {
            _selectedSlot = -1;
        }

        _backRowSection.Visible = backRowAllowed;
        _backRowSlotsContainer.Visible = backRowAllowed;
        _formationSelectorSection.Visible = formationsAllowed;

        _titleLabel.Text = backRowAllowed
            ? (formationsAllowed ? "Party Lineup, Reserve Rows & Tactical Formation" : "Party Lineup & Reserve Rows")
            : (formationsAllowed ? "Party Lineup & Tactical Formation" : "Party Lineup");

        if (heroCount <= 1)
        {
            _selectionHintLabel.Text = "Kael currently travels solo in Front Slot 1. Recruit companions along Alderbrook Vale to arrange your party lineup.";
        }
        else if (_selectedSlot >= 0)
        {
            string selectedRowName = _selectedSlot < PartyState.SlotsPerRow
                ? $"Front {_selectedSlot + 1}"
                : $"Back {_selectedSlot - PartyState.SlotsPerRow + 1}";
            _selectionHintLabel.Text = $"Selected {selectedRowName} — click another slot to swap positions, or click {selectedRowName} again to deselect.";
        }
        else
        {
            _selectionHintLabel.Text = backRowAllowed
                ? "Click any slot to select, then click another slot to swap Front/Back positions. At least 1 conscious hero must stay in the Front Row."
                : "Click any Front Row slot to select, then click another Front slot to reorder aggro positions.";
        }

        FormationType activeFormation = state.Party.ActiveFormation;

        for (int slot = 0; slot < 6; slot++)
        {
            Button btn = _slotButtons[slot];
            bool isFront = slot < PartyState.SlotsPerRow;
            int partyIdx = isFront
                ? state.Party.FrontIndices[slot]
                : state.Party.BackIndices[slot - PartyState.SlotsPerRow];

            string header = isFront
                ? (heroCount >= 2
                    ? $"Front {slot + 1}  •  Aggro {FormationRules.GetAggroWeight(activeFormation, slot)}%"
                    : $"Front {slot + 1}")
                : $"Back {slot - PartyState.SlotsPerRow + 1} (Reserve)";

            string body;
            bool isSelected = _selectedSlot == slot;
            bool isKo = false;
            if (partyIdx >= 0 && partyIdx < state.Party.Heroes.Count)
            {
                HeroRuntimeState hero = state.Party.Heroes[partyIdx];
                HeroDefinition? def = db.Heroes.TryGetValue(hero.HeroId, out HeroDefinition? d) ? d : null;
                string name = def?.Name ?? hero.HeroId;
                isKo = hero.CurrentHp <= 0;
                string koTag = isKo ? " [KO]" : string.Empty;
                string elems = def is not null && def.FixedElements.Count > 0
                    ? string.Join("/", def.FixedElements)
                    : "Physical";
                int maxHp = MentorEngine.ComputeEffectiveMaxHp(state, db, hero);
                int maxAp = MentorEngine.ComputeEffectiveMaxAp(state, db, hero);
                string reserveNote = !isFront && def is not null
                    ? $"\nReserve AP Regen: +{(int)Math.Round(def.BackRowCpRate * 100.0)}%/rd"
                    : string.Empty;
                body = $"{name}{koTag} (Lv {hero.Level})\n{elems}  •  HP {hero.CurrentHp}/{maxHp}  AP {hero.CurrentAp}/{maxAp}{reserveNote}";
            }
            else
            {
                body = "[ Empty Slot ]\nClick to move a hero here";
            }

            btn.Text = $"{(isSelected ? "▶ " : string.Empty)}{header}\n{body}";
            ApplySlotButtonStyle(btn, isSelected, partyIdx >= 0, isFront, isKo);
        }

        if (formationsAllowed)
        {
            for (int i = 0; i < CanonicalFormations.Length; i++)
            {
                FormationType form = CanonicalFormations[i];
                if (_formationButtons.TryGetValue(form, out Button? fBtn))
                {
                    bool isActive = form == activeFormation;
                    fBtn.Text = isActive
                        ? $"[●] {FormationRules.GetDisplayName(form)}"
                        : FormationRules.GetDisplayName(form);
                    fBtn.SetPressedNoSignal(isActive);
                }
            }

            _formationSummaryLabel.Text = FormatFormationSummary(activeFormation);
        }
    }

    public void ResetSelection()
    {
        _selectedSlot = -1;
    }

    private void EnsureUiBuilt()
    {
        if (_uiBuilt)
        {
            return;
        }

        _uiBuilt = true;

        _titleLabel = new Label
        {
            Text = "Party Lineup",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _titleLabel.AddThemeFontSizeOverride("font_size", 18);
        _titleLabel.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
        AddChild(_titleLabel);

        _selectionHintLabel = new Label
        {
            Text = "Click any slot to select, then click another slot to swap Front/Back positions.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _selectionHintLabel.AddThemeFontSizeOverride("font_size", 13);
        _selectionHintLabel.AddThemeColorOverride("font_color", UiThemeFactory.TextMuted);
        AddChild(_selectionHintLabel);

        // Front Row Section (Slots 0..2)
        _frontRowSection = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _frontRowSection.AddThemeConstantOverride("separation", 6);
        AddChild(_frontRowSection);

        var frontLbl = new Label { Text = "FRONT ROW (Active Vanguard — 1 to 3 Heroes)" };
        frontLbl.AddThemeFontSizeOverride("font_size", 14);
        frontLbl.AddThemeColorOverride("font_color", UiThemeFactory.DraconicAzure);
        _frontRowSection.AddChild(frontLbl);

        _frontRowSlotsContainer = new HBoxContainer
        {
            Name = "FrontRowSlotsContainer",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _frontRowSlotsContainer.AddThemeConstantOverride("separation", 10);
        _frontRowSection.AddChild(_frontRowSlotsContainer);

        for (int s = 0; s < 3; s++)
        {
            int capturedSlot = s;
            var btn = new Button
            {
                Name = $"BtnFormationSlot{s}",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 92),
                Alignment = HorizontalAlignment.Left
            };
            btn.AddThemeFontSizeOverride("font_size", 13);
            btn.Pressed += () => OnSlotClicked(capturedSlot);
            _frontRowSlotsContainer.AddChild(btn);
            _slotButtons[s] = btn;
        }

        // Back Row Section (Slots 3..5 — hidden until 4+ heroes & ReserveLanes unlocked)
        _backRowSection = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _backRowSection.AddThemeConstantOverride("separation", 6);
        AddChild(_backRowSection);

        var backLbl = new Label { Text = "BACK ROW (Reserve Lanes — AP Recovery, Passive Assists & Reserve Vents)" };
        backLbl.AddThemeFontSizeOverride("font_size", 14);
        backLbl.AddThemeColorOverride("font_color", new Color("#B07DFF"));
        _backRowSection.AddChild(backLbl);

        _backRowSlotsContainer = new HBoxContainer
        {
            Name = "BackRowSlotsContainer",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _backRowSlotsContainer.AddThemeConstantOverride("separation", 10);
        _backRowSection.AddChild(_backRowSlotsContainer);

        for (int s = 3; s < 6; s++)
        {
            int capturedSlot = s;
            var btn = new Button
            {
                Name = $"BtnFormationSlot{s}",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 96),
                Alignment = HorizontalAlignment.Left
            };
            btn.AddThemeFontSizeOverride("font_size", 13);
            btn.Pressed += () => OnSlotClicked(capturedSlot);
            _backRowSlotsContainer.AddChild(btn);
            _slotButtons[s] = btn;
        }

        // Tactical Formation Selector (hidden until Stage 2 / Formations unlocked & >= 2 heroes)
        _formationSelectorSection = new VBoxContainer
        {
            Name = "FormationSelectorSection",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _formationSelectorSection.AddThemeConstantOverride("separation", 8);
        AddChild(_formationSelectorSection);

        _formationSelectorSection.AddChild(new HSeparator());

        var formHeader = new Label { Text = "TACTICAL BATTLE FORMATION (Persists Into Combat)" };
        formHeader.AddThemeFontSizeOverride("font_size", 14);
        formHeader.AddThemeColorOverride("font_color", UiThemeFactory.AntiqueGoldBright);
        _formationSelectorSection.AddChild(formHeader);

        var formRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        formRow.AddThemeConstantOverride("separation", 8);
        _formationSelectorSection.AddChild(formRow);

        for (int i = 0; i < CanonicalFormations.Length; i++)
        {
            FormationType form = CanonicalFormations[i];
            var fBtn = new Button
            {
                Name = $"BtnFormation{form}",
                Text = FormationRules.GetDisplayName(form),
                ToggleMode = true,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 38)
            };
            fBtn.AddThemeFontSizeOverride("font_size", 13);
            fBtn.Pressed += () => OnFormationClicked(form);
            formRow.AddChild(fBtn);
            _formationButtons[form] = fBtn;
        }

        var summaryPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        summaryPanel.AddThemeStyleboxOverride("panel", CreateSummaryStyle());
        _formationSelectorSection.AddChild(summaryPanel);

        _formationSummaryLabel = new Label
        {
            Name = "FormationSummaryLabel",
            Text = FormatFormationSummary(FormationType.Standard),
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _formationSummaryLabel.AddThemeFontSizeOverride("font_size", 13);
        _formationSummaryLabel.AddThemeColorOverride("font_color", UiThemeFactory.ParchmentLight);
        summaryPanel.AddChild(_formationSummaryLabel);
    }

    private void OnSlotClicked(int slot)
    {
        GameSession? session = GameSession.Instance;
        if (session is not { IsInitialized: true })
        {
            return;
        }

        if (_selectedSlot == -1)
        {
            _selectedSlot = slot;
            ProceduralAudioEngine.Instance?.PlayUiMove();
            Refresh(session);
            return;
        }

        if (_selectedSlot == slot)
        {
            _selectedSlot = -1;
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            Refresh(session);
            return;
        }

        int sourceSlot = _selectedSlot;
        _selectedSlot = -1;
        if (session.TrySwapOutOfCombatPartySlots(sourceSlot, slot, out string? error))
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            session.ShowToast($"Swapped {FormatSlotLabel(sourceSlot)} ↔ {FormatSlotLabel(slot)}.");
        }
        else
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            session.ShowToast(error ?? "Cannot swap those party slots.");
        }

        Refresh(session);
    }

    private void OnFormationClicked(FormationType formation)
    {
        GameSession? session = GameSession.Instance;
        if (session is not { IsInitialized: true })
        {
            return;
        }

        if (session.TrySetOutOfCombatFormation(formation, out string? error))
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            session.ShowToast($"Party Formation set to {FormationRules.GetDisplayName(formation)}.");
        }
        else
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            session.ShowToast(error ?? "Cannot switch formation right now.");
        }

        Refresh(session);
    }

    private static string FormatSlotLabel(int slot) =>
        slot < PartyState.SlotsPerRow
            ? $"Front {slot + 1}"
            : $"Back {slot - PartyState.SlotsPerRow + 1}";

    private static string FormatFormationSummary(FormationType formation) => formation switch
    {
        FormationType.Standard =>
            "Standard — Even 33% / 33% / 33% Front Row aggro split with neutral (1.0x) offensive, defensive, and speed modifiers.",
        FormationType.Vanguard =>
            "Vanguard — Front 1 (55% aggro) gains +40% PWR & 2x Counter rate at -15% DEF; Front 2 (25%) and Front 3 (20%) keep neutral 1.0x stats.",
        FormationType.Bulwark =>
            "Bulwark — Even 33% / 33% / 33% Front Row aggro; all Front heroes gain +25% DEF & +25% MDEF at -20% AGL to weather heavy attacks.",
        FormationType.Relay =>
            "Relay — Even 33% / 33% / 33% Front Row aggro; Front 2 & Front 3 inherit Front 1's Effective AGL (while Front 1 is conscious) at -40% DEF & -40% MDEF for fast combo chains.",
        FormationType.Sanctum =>
            "Sanctum — Front 1 (45% aggro) & Front 2 (40% aggro) keep neutral 1.0x stats to shield Front 3 (15% aggro), who gains +35% INT & +35% Healing.",
        _ => "Balanced formation."
    };

    private static void ApplySlotButtonStyle(Button btn, bool selected, bool occupied, bool isFront, bool isKo = false)
    {
        Color border = selected
            ? UiThemeFactory.AntiqueGoldBright
            : (isKo
                ? UiThemeFactory.StrainFeral
                : (occupied
                    ? (isFront ? UiThemeFactory.DraconicAzure : new Color("#9B6BFF"))
                    : UiThemeFactory.SlateHover));
        Color bg = selected
            ? new Color("#2A3B56", 0.96f)
            : (occupied ? new Color("#1A2334", 0.94f) : new Color("#131823", 0.85f));

        var style = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = selected ? 3 : 2,
            BorderWidthRight = selected ? 3 : 1,
            BorderWidthTop = selected ? 3 : 1,
            BorderWidthBottom = selected ? 3 : 1,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 8,
            ContentMarginBottom = 8
        };
        btn.AddThemeStyleboxOverride("normal", style);
    }

    private static StyleBoxFlat CreateSummaryStyle() => new()
    {
        BgColor = new Color("#141B29", 0.92f),
        BorderColor = UiThemeFactory.AntiqueGoldMuted,
        BorderWidthLeft = 2,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 5,
        CornerRadiusTopRight = 5,
        CornerRadiusBottomLeft = 5,
        CornerRadiusBottomRight = 5,
        ContentMarginLeft = 12,
        ContentMarginRight = 12,
        ContentMarginTop = 8,
        ContentMarginBottom = 8
    };
}
