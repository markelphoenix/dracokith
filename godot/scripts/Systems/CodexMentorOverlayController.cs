using Dracokith.App;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.MetaLoops;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Godot;

namespace Dracokith.Systems;

/// <summary>
/// Unified 4-tab Progression &amp; Party Hub overlay (<c>overlayId = "codex_mentor"</c>):
/// 1) Open Party Skill Codex (0 Ink, 0 singleton caps, 8 slots/hero) &amp; Enemy Bestiary / Insight Pips;
/// 2) Task-Based Mentors (3 Mentors, 9 Live Feat Progress Bars, 10-Level Growth Preview, Free Assign &amp; Respec);
/// 3) Party Stats, Weight/EffAGL Equipment Loadout (with live Weight/AGL delta preview) &amp; Party XP Bank;
/// 4) Companion Bonds &amp; Relationships (Harmonious Pro-Harem Romance + Torin Bro-Bond &amp; Mina).
/// </summary>
public partial class CodexMentorOverlayController : OverlayBase
{
    public override string OverlayId => "codex_mentor";

    private Label _subtitleLabel = null!;
    private Label _statusLabel = null!;
    private Button _closeButton = null!;

    // Shared Hero Selector bar
    private HBoxContainer _heroStrip = null!;
    private string _selectedHeroId = "hero_kael";
    private TabContainer _tabs = null!;
    private int _codexTabIndex;
    private int _mentorsTabIndex;
    private int _partyGearTabIndex;
    private int _formationTabIndex;
    private int _bondsTabIndex;

    // Tab 0: Open Party Skill Codex & Bestiary
    private Label _codexSlotHeader = null!;
    private VBoxContainer _codexSkillsList = null!;
    private VBoxContainer _bestiaryList = null!;

    // Tab 1: Task-Based Mentors (3 Mentors & 9 Feats + 10-Level Projection)
    private VBoxContainer _mentorsCardsList = null!;
    private Label _growthProjectionHeader = null!;
    private Label _growthProjectionBody = null!;
    private Button _openRespecShrineBtn = null!;
    private string? _inspectedMentorId;

    // Tab 2: Party, Equipment & Party XP Bank
    private TextureRect _partyPortrait = null!;
    private Label _partyHeroHeader = null!;
    private Label _partyStatsBody = null!;
    private Button _editFormationBtn = null!;
    private Label _xpBankLabel = null!;
    private HBoxContainer _xpSpendRow = null!;
    private Label _equippedSummaryLabel = null!;
    private Label _equipDeltaPreviewLabel = null!;
    private VBoxContainer _inventoryEquipList = null!;
    private string? _hoveredEquipmentId;

    // Tab 3: Party & Formation
    private PartyFormationEditorWidget _formationEditor = null!;

    // Tab 4: Bonds & Relationships
    private PanelContainer _bondsHeaderBanner = null!;
    private VBoxContainer _bondsCardsList = null!;

    public PartyFormationEditorWidget FormationEditor => _formationEditor;

    protected override void BuildUi()
    {
        BuildStandardShell(
            "Party Skill Codex, Mentors, Equipment & Bonds",
            "Open Party Skill Codex (0 Ink, 0 singleton caps) • Transparent Task-Based Mentors • Weight/AGL Loadout • Party Formation & Bonds.",
            out VBoxContainer body,
            out _closeButton,
            out _subtitleLabel,
            out _statusLabel);

        // Shared 1..6 Hero Selector Strip
        _heroStrip = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _heroStrip.AddThemeConstantOverride("separation", 6);
        body.AddChild(_heroStrip);

        _tabs = new TabContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        body.AddChild(_tabs);

        _codexTabIndex = _tabs.GetTabCount();
        BuildCodexBestiaryTab();
        _mentorsTabIndex = _tabs.GetTabCount();
        BuildMentorsTab();
        _partyGearTabIndex = _tabs.GetTabCount();
        BuildPartyEquipmentTab();
        _formationTabIndex = _tabs.GetTabCount();
        BuildFormationTab();
        _bondsTabIndex = _tabs.GetTabCount();
        BuildBondsTab();

        _tabs.TabChanged += _ =>
        {
            if (!IsOverlayOpen)
            {
                return;
            }

            PlayMove();
            RefreshContent();
        };
    }

    private void BuildFormationTab()
    {
        var scroll = new ScrollContainer
        {
            Name = "Party & Formation",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _tabs.AddChild(scroll);

        var margin = new MarginContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        margin.AddThemeConstantOverride("margin_left", 8);
        margin.AddThemeConstantOverride("margin_right", 8);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_bottom", 8);
        scroll.AddChild(margin);

        _formationEditor = new PartyFormationEditorWidget();
        margin.AddChild(_formationEditor);
    }

    private void BuildCodexBestiaryTab()
    {
        var split = new HBoxContainer
        {
            Name = "Skill Codex & Bestiary",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        split.AddThemeConstantOverride("separation", 12);
        _tabs.AddChild(split);

        // Left: Open Party Skill Codex
        var leftCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.56f,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        leftCol.AddThemeConstantOverride("separation", 6);
        split.AddChild(leftCol);

        leftCol.AddChild(CreateSectionTitle("Open Party Skill Codex (0 Skill Ink • Zero Singleton Caps)", UiThemeFactory.DraconicAzure, 15));
        _codexSlotHeader = CreateBodyLabel("Equipped Codex Slots: 0/8", UiThemeFactory.AntiqueGoldBright, 13);
        leftCol.AddChild(_codexSlotHeader);

        var codexScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        leftCol.AddChild(codexScroll);

        _codexSkillsList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _codexSkillsList.AddThemeConstantOverride("separation", 6);
        codexScroll.AddChild(_codexSkillsList);

        // Right: Enemy Bestiary & Insight Pip Tracker
        var rightCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.44f,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightCol.AddThemeConstantOverride("separation", 6);
        split.AddChild(rightCol);

        rightCol.AddChild(CreateSectionTitle("Enemy Bestiary & Azure Rune Insight Pips", UiThemeFactory.AntiqueGoldBright, 15));
        rightCol.AddChild(CreateBodyLabel(
            "Guard-Observe OR Weakness-Break enemies in battle to fill Insight Pips (1/2 -> 2/2) deterministically with zero RNG!",
            UiThemeFactory.TextMuted,
            12));

        var bestiaryScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightCol.AddChild(bestiaryScroll);

        _bestiaryList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _bestiaryList.AddThemeConstantOverride("separation", 6);
        bestiaryScroll.AddChild(_bestiaryList);
    }

    private void BuildMentorsTab()
    {
        var split = new HBoxContainer
        {
            Name = "Task-Based Mentors (3)",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        split.AddThemeConstantOverride("separation", 12);
        _tabs.AddChild(split);

        // Left: 3 Mentor Cards with 9 Live Feat Progress Bars
        var leftScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.62f,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        split.AddChild(leftScroll);

        _mentorsCardsList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _mentorsCardsList.AddThemeConstantOverride("separation", 8);
        leftScroll.AddChild(_mentorsCardsList);

        // Right: Live 10-Level Growth Projection & Respec Trigger
        PanelContainer rightCard = CreateStyledCard(UiThemeFactory.DraconicAzure, UiThemeFactory.SlateDark, padH: 12, padV: 10);
        rightCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rightCard.SizeFlagsStretchRatio = 0.38f;
        rightCard.SizeFlagsVertical = SizeFlags.ExpandFill;
        split.AddChild(rightCard);

        var rightVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        rightVBox.AddThemeConstantOverride("separation", 8);
        rightCard.AddChild(rightVBox);

        _growthProjectionHeader = CreateSectionTitle("10-Level Growth Projection", UiThemeFactory.AntiqueGoldBright, 16);
        rightVBox.AddChild(_growthProjectionHeader);

        var projScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightVBox.AddChild(projScroll);

        _growthProjectionBody = CreateBodyLabel(string.Empty, UiThemeFactory.ParchmentLight, 13);
        _growthProjectionBody.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        projScroll.AddChild(_growthProjectionBody);

        _openRespecShrineBtn = new Button
        {
            Text = "Open Growth Respec Shrine (Haven)",
            CustomMinimumSize = new Vector2(0, 38)
        };
        _openRespecShrineBtn.Pressed += () =>
        {
            PlayConfirm();
            CloseOverlay();
            GameSession.Instance?.RequestOverlay("haven", "plot_respec_shrine");
        };
        rightVBox.AddChild(_openRespecShrineBtn);
    }

    private void BuildPartyEquipmentTab()
    {
        var split = new HBoxContainer
        {
            Name = "Party, Gear & XP Bank",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        split.AddThemeConstantOverride("separation", 12);
        _tabs.AddChild(split);

        // Left: Selected Hero Stat Breakdown & Party XP Bank Spender
        PanelContainer leftPanel = CreateStyledCard(UiThemeFactory.AntiqueGold, UiThemeFactory.SlateDark, padH: 12, padV: 10);
        leftPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        leftPanel.SizeFlagsStretchRatio = 0.48f;
        leftPanel.SizeFlagsVertical = SizeFlags.ExpandFill;
        split.AddChild(leftPanel);

        var leftVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        leftVBox.AddThemeConstantOverride("separation", 8);
        leftPanel.AddChild(leftVBox);

        var heroHead = new HBoxContainer();
        heroHead.AddThemeConstantOverride("separation", 10);
        leftVBox.AddChild(heroHead);

        _partyPortrait = new TextureRect
        {
            CustomMinimumSize = new Vector2(82, 82),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        };
        ProceduralSpriteFactory.ApplyNearestFilter(_partyPortrait);
        heroHead.AddChild(_partyPortrait);

        _partyHeroHeader = CreateBodyLabel(string.Empty, UiThemeFactory.ParchmentLight, 14);
        _partyHeroHeader.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        heroHead.AddChild(_partyHeroHeader);

        _partyStatsBody = CreateBodyLabel(string.Empty, UiThemeFactory.TextLight, 13);
        leftVBox.AddChild(_partyStatsBody);

        _editFormationBtn = new Button
        {
            Name = "BtnJumpToFormationEditor",
            Text = "Edit Formation & Rows →",
            CustomMinimumSize = new Vector2(0, 32)
        };
        _editFormationBtn.Pressed += () =>
        {
            PlayMove();
            _tabs.CurrentTab = _formationTabIndex;
        };
        leftVBox.AddChild(_editFormationBtn);

        leftVBox.AddChild(new HSeparator());

        _xpBankLabel = CreateSectionTitle("Party Efficiency XP Bank: 0 XP", UiThemeFactory.DraconicAzure, 15);
        leftVBox.AddChild(_xpBankLabel);

        _xpSpendRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _xpSpendRow.AddThemeConstantOverride("separation", 6);
        leftVBox.AddChild(_xpSpendRow);

        // Right: Equipment Loadout & Live Weight/EffAGL Delta Preview
        var rightCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.52f,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightCol.AddThemeConstantOverride("separation", 6);
        split.AddChild(rightCol);

        rightCol.AddChild(CreateSectionTitle("Equipment Loadout (Live Weight & EffAGL Delta)", UiThemeFactory.AntiqueGoldBright, 15));

        PanelContainer equippedCard = CreateStyledCard(UiThemeFactory.AntiqueGoldMuted, UiThemeFactory.SlateDark, padH: 10, padV: 6);
        equippedCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rightCol.AddChild(equippedCard);
        _equippedSummaryLabel = CreateBodyLabel(string.Empty, UiThemeFactory.ParchmentLight, 13);
        equippedCard.AddChild(_equippedSummaryLabel);

        PanelContainer deltaCard = CreateStyledCard(UiThemeFactory.DraconicAzure, UiThemeFactory.SlateVoid, padH: 10, padV: 6);
        deltaCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rightCol.AddChild(deltaCard);
        _equipDeltaPreviewLabel = CreateBodyLabel("Hover or focus any owned weapon, armor, or accessory below to preview exact Weight & EffAGL deltas.", UiThemeFactory.DraconicAzure, 12);
        deltaCard.AddChild(_equipDeltaPreviewLabel);

        var equipScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightCol.AddChild(equipScroll);

        _inventoryEquipList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _inventoryEquipList.AddThemeConstantOverride("separation", 6);
        equipScroll.AddChild(_inventoryEquipList);
    }

    private void BuildBondsTab()
    {
        var root = new VBoxContainer
        {
            Name = "Bonds & Relationships",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        root.AddThemeConstantOverride("separation", 8);
        _tabs.AddChild(root);

        _bondsHeaderBanner = CreateStyledCard(new Color("#F288B4"), UiThemeFactory.SlateDark, padH: 12, padV: 8);
        _bondsHeaderBanner.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        root.AddChild(_bondsHeaderBanner);

        var scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        root.AddChild(scroll);

        _bondsCardsList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _bondsCardsList.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_bondsCardsList);
    }

    protected override void OnOverlayOpened(string contextId)
    {
        _hoveredEquipmentId = null;
        _formationEditor?.ResetSelection();

        bool hasSession = TryGetSession(out GameSession session);
        bool hasMentors = hasSession &&
                          session.State.Progression.HasFeature(CanonicalFeatureFlags.MentorsCodex);
        bool hasFormations = hasSession &&
                             session.State.Progression.HasFeature(CanonicalFeatureFlags.Formations);
        bool showFormationTab = hasSession &&
                                session.State.Party.Heroes.Count >= 2 &&
                                (hasMentors || hasFormations);

        if ((contextId.Contains("formation", StringComparison.OrdinalIgnoreCase) ||
             contextId.Contains("lineup", StringComparison.OrdinalIgnoreCase)) && showFormationTab)
        {
            _tabs.CurrentTab = _formationTabIndex;
        }
        else if (contextId.Contains("mentor", StringComparison.OrdinalIgnoreCase) && hasMentors)
        {
            _tabs.CurrentTab = _mentorsTabIndex;
            if (hasSession && session.Db.Mentors.ContainsKey(contextId))
            {
                _inspectedMentorId = contextId;
            }
        }
        else if (contextId.Contains("party", StringComparison.OrdinalIgnoreCase) ||
                 contextId.Contains("equip", StringComparison.OrdinalIgnoreCase) ||
                 contextId.Contains("xp", StringComparison.OrdinalIgnoreCase))
        {
            _tabs.CurrentTab = _partyGearTabIndex;
        }
        else if (contextId.Contains("bond", StringComparison.OrdinalIgnoreCase))
        {
            _tabs.CurrentTab = _bondsTabIndex;
        }
        else
        {
            _tabs.CurrentTab = _codexTabIndex;
        }
    }

    protected override void OnOverlayClosing()
    {
        _formationEditor?.ResetSelection();
    }

    protected override Control? GetInitialFocusControl() =>
        _heroStrip.GetChildCount() > 0 ? _heroStrip.GetChild<Control>(0) : _closeButton;

    protected override void RefreshContent()
    {
        if (!TryGetSession(out GameSession session))
        {
            return;
        }

        BalanceDatabase db = session.Db;
        GameState state = session.State;

        if (state.Party.GetHero(_selectedHeroId) is null && state.Party.Heroes.Count > 0)
        {
            _selectedHeroId = state.Party.Heroes[0].HeroId;
        }

        bool hasMentors = state.Progression.HasFeature(CanonicalFeatureFlags.MentorsCodex);
        bool hasFormations = state.Progression.HasFeature(CanonicalFeatureFlags.Formations);
        bool backRowAllowed = state.Party.Heroes.Count >= 4 &&
                              state.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes);
        bool showFormationTab = state.Party.Heroes.Count >= 2 && (hasMentors || hasFormations);
        bool hasHaven = state.Progression.HasFeature(CanonicalFeatureFlags.HavenHub);

        _tabs.SetTabHidden(_mentorsTabIndex, !hasMentors);
        _tabs.SetTabHidden(_formationTabIndex, !showFormationTab);
        _tabs.SetTabTitle(_formationTabIndex, hasFormations ? "Party & Formation" : "Party Lineup");
        if (_tabs.CurrentTab >= 0 && _tabs.CurrentTab < _tabs.GetTabCount() && _tabs.IsTabHidden(_tabs.CurrentTab))
        {
            _tabs.CurrentTab = _codexTabIndex;
        }

        _editFormationBtn.Visible = showFormationTab;
        if (showFormationTab)
        {
            _editFormationBtn.Text = backRowAllowed
                ? "Edit Formation & Rows →"
                : (hasFormations ? "Edit Party & Formation →" : "Edit Party Lineup →");
        }

        _openRespecShrineBtn.Visible = hasHaven;

        IReadOnlyList<string> unlockedCodex = SkillCodexEngine.GetAllUnlockedCodexSkills(state);
        _statusLabel.Text = hasMentors
            ? $"Codex Skills: {unlockedCodex.Count}  |  Mentors: {state.Mentors.UnlockedMentorIds.Count}/{db.Mentors.Count}  |  Party XP Bank: {state.PartyXpBank}"
            : $"Codex Skills: {unlockedCodex.Count}  |  Party XP Bank: {state.PartyXpBank}";
        _subtitleLabel.Text =
            $"Party Progression Ledger — Selected Hero: {ResolveActorDisplayName(db, _selectedHeroId)}";

        RefreshHeroStrip(session);
        RefreshCodexBestiaryTab(session);
        RefreshMentorsTab(session);
        RefreshPartyEquipmentTab(session);
        _formationEditor.Refresh(session);
        RefreshBondsTab(session);
    }

    private void RefreshHeroStrip(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        ClearChildren(_heroStrip);
        for (int i = 0; i < state.Party.Heroes.Count; i++)
        {
            HeroRuntimeState hero = state.Party.Heroes[i];
            HeroDefinition def = db.Heroes[hero.HeroId];
            bool selected = string.Equals(hero.HeroId, _selectedHeroId, StringComparison.Ordinal);
            string shortName = def.Name.Split(' ')[0];
            string mentorShort = !string.IsNullOrWhiteSpace(hero.ActiveMentorId) && db.Mentors.TryGetValue(hero.ActiveMentorId, out MentorDefinition? m)
                ? $" • {m.Name.Split(' ')[0]}"
                : string.Empty;

            string capturedHeroId = hero.HeroId;
            var btn = new Button
            {
                Text = selected ? $"[●] {shortName} Lv{hero.Level}{mentorShort}" : $"{shortName} Lv{hero.Level}{mentorShort}",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 34)
            };
            btn.Pressed += () =>
            {
                PlayMove();
                _selectedHeroId = capturedHeroId;
                _hoveredEquipmentId = null;
                RefreshContent();
            };
            _heroStrip.AddChild(btn);
        }
    }

    private void RefreshCodexBestiaryTab(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;
        HeroRuntimeState? hero = state.Party.GetHero(_selectedHeroId);
        if (hero is null)
        {
            return;
        }

        string heroName = ResolveActorDisplayName(db, hero.HeroId);
        string shareNote = state.Party.Heroes.Count <= 1
            ? "Open Party Skill Codex (ZERO Skill Ink, ZERO singleton caps)"
            : $"All {state.Party.Heroes.Count} recruited heroes share learned skills freely (ZERO Skill Ink, ZERO singleton caps)!";
        _codexSlotHeader.Text =
            $"{heroName} — Equipped Codex Slots: {hero.EquippedCodexSkillIds.Count}/{HeroRuntimeState.MaxEquippedCodexSkills}  |  {shareNote}";

        ClearChildren(_codexSkillsList);
        IReadOnlyList<string> unlockedSkillIds = SkillCodexEngine.GetAllUnlockedCodexSkills(state);

        if (unlockedSkillIds.Count == 0)
        {
            PanelContainer emptyHint = CreateStyledCard(UiThemeFactory.SlateHover, UiThemeFactory.SlateDark, padH: 10, padV: 8);
            emptyHint.AddChild(CreateBodyLabel(
                "No Codex skills learned yet! Guard-Observe or Weakness-Break enemies carrying Azure Rune skills in combat, or complete Task-Based Mentor Feats (e.g., Scan 4 foes, Catch 3 fish, Cook 2 meals) to unlock skills for the whole party.",
                UiThemeFactory.TextMuted,
                13));
            _codexSkillsList.AddChild(emptyHint);
        }
        else
        {
            foreach (string skillId in unlockedSkillIds)
            {
                if (!db.Skills.TryGetValue(skillId, out SkillDefinition? skill))
                {
                    continue;
                }

                bool equippedOnHero = hero.EquippedCodexSkillIds.Contains(skill.Id, StringComparer.Ordinal);
                bool isFull = hero.EquippedCodexSkillIds.Count >= HeroRuntimeState.MaxEquippedCodexSkills;
                List<string> equippedByNames = state.Party.Heroes
                    .Where(h => h.EquippedCodexSkillIds.Contains(skill.Id, StringComparer.Ordinal))
                    .Select(h => ResolveActorDisplayName(db, h.HeroId).Split(' ')[0])
                    .ToList();

                Color sourceColor = skill.Category == SkillCategory.CodexMentor
                    ? UiThemeFactory.AntiqueGoldBright
                    : UiThemeFactory.DraconicAzure;

                PanelContainer card = CreateStyledCard(
                    borderColor: equippedOnHero ? UiThemeFactory.HpGreen : sourceColor,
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

                var head = new HBoxContainer();
                head.AddThemeConstantOverride("separation", 6);
                info.AddChild(head);

                Label skillNameLbl = CreateBodyLabel(skill.Name, UiThemeFactory.ParchmentLight, 14);
                skillNameLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                head.AddChild(skillNameLbl);
                head.AddChild(CreateBadge(
                    skill.Category == SkillCategory.CodexMentor ? "Mentor Feat" : "Azure Rune",
                    sourceColor,
                    10));
                head.AddChild(CreateBadge($"{skill.ApCost} AP", UiThemeFactory.ApBlue, 10));
                if (skill.Elements.Count > 0)
                {
                    head.AddChild(CreateBadge(skill.Elements[0].ToString(), UiThemeFactory.GetElementColor(skill.Elements[0]), 10));
                }

                info.AddChild(CreateBodyLabel(skill.Description ?? string.Empty, UiThemeFactory.TextMuted, 11));
                string countLabel = equippedByNames.Count == 1 ? "1 hero" : $"{equippedByNames.Count} heroes";
                string holdersText = equippedByNames.Count > 0
                    ? $"Equipped by ({countLabel}): {string.Join(", ", equippedByNames)}"
                    : "Not currently slotted on any hero";
                info.AddChild(CreateBodyLabel(holdersText, equippedOnHero ? UiThemeFactory.HpGreen : UiThemeFactory.TextMuted, 11));

                string capturedSkillId = skill.Id;
                var toggleBtn = new Button
                {
                    Text = equippedOnHero ? "Unequip (Free)" : (isFull ? "8/8 Full" : "Equip (Free)"),
                    Disabled = !equippedOnHero && isFull,
                    CustomMinimumSize = new Vector2(118, 34),
                    SizeFlagsVertical = SizeFlags.ShrinkCenter
                };
                toggleBtn.Pressed += () =>
                {
                    CodexEquipResult res = equippedOnHero
                        ? session.UnequipCodexSkill(hero.HeroId, capturedSkillId)
                        : session.EquipCodexSkill(hero.HeroId, capturedSkillId);
                    if (res.Success)
                    {
                        PlayConfirm();
                    }
                    else
                    {
                        PlayCancel();
                        session.ShowToast(res.Error ?? "Could not update Codex slot.");
                    }
                };
                row.AddChild(toggleBtn);

                _codexSkillsList.AddChild(card);
            }
        }

        // Enemy Bestiary & Insight Pip Tracker
        ClearChildren(_bestiaryList);
        foreach (EnemyDefinition enemy in db.Enemies.Values.OrderBy(e => e.IsBoss).ThenBy(e => e.Level).ThenBy(e => e.Id, StringComparer.Ordinal))
        {
            bool scanned = state.Party.ScannedEnemyIds.Contains(enemy.Id);
            bool defeated = state.Party.BestiaryKilledEnemyIds.Contains(enemy.Id);
            IReadOnlyList<SkillInsightStatus> azureStatuses = SkillCodexEngine.GetEnemyAzureRuneStatuses(state, db, enemy);

            PanelContainer card = CreateStyledCard(
                borderColor: enemy.IsBoss ? UiThemeFactory.AntiqueGold : (scanned ? UiThemeFactory.DraconicAzure : UiThemeFactory.SlateHover),
                bgColor: UiThemeFactory.SlateDark,
                padH: 8,
                padV: 6);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 8);
            card.AddChild(row);

            var spriteRect = new TextureRect
            {
                Texture = ProceduralSpriteFactory.GetEnemySprite(enemy.Id),
                CustomMinimumSize = new Vector2(46, 46),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsVertical = SizeFlags.ShrinkCenter
            };
            ProceduralSpriteFactory.ApplyNearestFilter(spriteRect);
            row.AddChild(spriteRect);

            var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            info.AddThemeConstantOverride("separation", 2);
            row.AddChild(info);

            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            info.AddChild(head);
            Label enemyNameLbl = CreateBodyLabel($"{enemy.Name} (Lv {enemy.Level})", UiThemeFactory.ParchmentLight, 14);
            enemyNameLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            head.AddChild(enemyNameLbl);
            head.AddChild(CreateBadge(scanned ? "Scanned" : "Unscanned", scanned ? UiThemeFactory.HpGreen : UiThemeFactory.SlateHover, 10));
            if (defeated)
            {
                head.AddChild(CreateBadge("Defeated", UiThemeFactory.AntiqueGold, 10));
            }

            if (scanned)
            {
                string affs = enemy.ElementAffinities.Count > 0
                    ? string.Join(", ", enemy.ElementAffinities.Select(kvp => $"{kvp.Key}:{kvp.Value}"))
                    : "Neutral affinities";
                info.AddChild(CreateBodyLabel($"HP {enemy.Stats.Hp} • {affs}", UiThemeFactory.TextMuted, 11));
            }
            else
            {
                info.AddChild(CreateBodyLabel("Use free Scan in battle to log weaknesses & stats.", UiThemeFactory.TextDisabled, 11));
            }

            if (azureStatuses.Count > 0)
            {
                foreach (SkillInsightStatus insight in azureStatuses)
                {
                    string skillName = ResolveItemName(db, insight.SkillId);
                    string pipStr = insight.IsLearned
                        ? $"★ Azure Rune: {skillName} ({insight.CurrentPips}/{insight.RequiredPips} LEARNED!)"
                        : $"◆ Azure Rune: {skillName} — Insight Pips: {insight.CurrentPips}/{insight.RequiredPips}";
                    info.AddChild(CreateBodyLabel(pipStr, insight.IsLearned ? UiThemeFactory.HpGreen : UiThemeFactory.DraconicAzure, 12));
                }
            }

            _bestiaryList.AddChild(card);
        }
    }

    private void RefreshMentorsTab(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;
        HeroRuntimeState? hero = state.Party.GetHero(_selectedHeroId);
        if (hero is null)
        {
            return;
        }

        string heroShort = ResolveActorDisplayName(db, hero.HeroId).Split(' ')[0];

        if (string.IsNullOrWhiteSpace(_inspectedMentorId) ||
            !db.Mentors.ContainsKey(_inspectedMentorId) ||
            (!MentorEngine.IsMentorUnlocked(state, _inspectedMentorId) && state.Mentors.UnlockedMentorIds.Count > 0))
        {
            _inspectedMentorId = db.Mentors.Values
                .OrderBy(m => m.Id, StringComparer.Ordinal)
                .FirstOrDefault(m => MentorEngine.IsMentorUnlocked(state, m.Id))?.Id
                ?? db.Mentors.Values.OrderBy(m => m.Id, StringComparer.Ordinal).FirstOrDefault()?.Id;
        }

        ClearChildren(_mentorsCardsList);
        foreach (MentorDefinition mentor in db.Mentors.Values.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            bool unlocked = MentorEngine.IsMentorUnlocked(state, mentor.Id);
            bool assignedToSelected = string.Equals(hero.ActiveMentorId, mentor.Id, StringComparison.Ordinal);
            bool inspected = string.Equals(_inspectedMentorId, mentor.Id, StringComparison.Ordinal);

            List<string> apprentices = state.Party.Heroes
                .Where(h => string.Equals(h.ActiveMentorId, mentor.Id, StringComparison.Ordinal))
                .Select(h => ResolveActorDisplayName(db, h.HeroId).Split(' ')[0])
                .ToList();

            PanelContainer card = CreateStyledCard(
                borderColor: assignedToSelected ? UiThemeFactory.HpGreen : (inspected ? UiThemeFactory.DraconicAzure : UiThemeFactory.AntiqueGoldMuted),
                bgColor: UiThemeFactory.SlateDark,
                padH: 10,
                padV: 8);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var v = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            v.AddThemeConstantOverride("separation", 5);
            card.AddChild(v);

            // Top row: Portrait + Title + Growth Deltas + Assign/Inspect Buttons
            var topRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            topRow.AddThemeConstantOverride("separation", 10);
            v.AddChild(topRow);

            topRow.AddChild(CreatePortraitRect(mentor.Id, db, 60, unlocked ? "neutral" : "determined"));

            var headInfo = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            headInfo.AddThemeConstantOverride("separation", 2);
            topRow.AddChild(headInfo);

            var titleLine = new HBoxContainer();
            titleLine.AddThemeConstantOverride("separation", 6);
            headInfo.AddChild(titleLine);

            Label mentorTitleLbl = CreateSectionTitle($"{mentor.Name} — {mentor.RoleTitle}", UiThemeFactory.ParchmentLight, 15);
            mentorTitleLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            titleLine.AddChild(mentorTitleLbl);
            string locationName = !string.IsNullOrWhiteSpace(mentor.LocationZoneId) &&
                                  db.Zones.TryGetValue(mentor.LocationZoneId, out ZoneDefinition? mz)
                ? mz.Name
                : (mentor.LocationZoneId ?? "Sunspire Reach");
            titleLine.AddChild(CreateBadge(
                unlocked ? "Unlocked" : $"Meet in {locationName}",
                unlocked ? UiThemeFactory.HpGreen : UiThemeFactory.StrainOverdrive,
                10));

            headInfo.AddChild(CreateBodyLabel(
                $"Passive Creed ({mentor.CreedName ?? mentor.CreedId}): {mentor.CreedDescription}",
                UiThemeFactory.AntiqueGoldBright,
                12));
            headInfo.AddChild(CreateBodyLabel(
                $"Growth / Level: {FormatStatBlockNonZero(mentor.GrowthDeltas, includeSign: true)}",
                UiThemeFactory.DraconicAzure,
                12));
            if (apprentices.Count > 0)
            {
                headInfo.AddChild(CreateBodyLabel($"Apprenticed: {string.Join(", ", apprentices)}", UiThemeFactory.HpGreen, 11));
            }

            var btnCol = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            btnCol.AddThemeConstantOverride("separation", 4);
            topRow.AddChild(btnCol);

            string capturedMentorId = mentor.Id;
            var inspectBtn = new Button
            {
                Text = inspected ? "[Previewing +10 Lv]" : "Preview +10 Lv",
                CustomMinimumSize = new Vector2(146, 30)
            };
            inspectBtn.Pressed += () =>
            {
                PlayMove();
                _inspectedMentorId = capturedMentorId;
                RefreshMentorsTab(session);
            };
            btnCol.AddChild(inspectBtn);

            var assignBtn = new Button
            {
                Text = assignedToSelected
                    ? $"Unassign {heroShort} (Free)"
                    : (unlocked ? $"Assign {heroShort} (Free)" : "Locked Mentor"),
                Disabled = !unlocked && !assignedToSelected,
                CustomMinimumSize = new Vector2(146, 30)
            };
            assignBtn.Pressed += () =>
            {
                string? targetMentor = assignedToSelected ? null : capturedMentorId;
                MentorAssignResult res = session.AssignMentor(hero.HeroId, targetMentor);
                if (res.Success)
                {
                    PlayConfirm();
                    _inspectedMentorId = capturedMentorId;
                    session.ShowToast(targetMentor is null
                        ? $"{heroShort} is now unapprenticed."
                        : $"{heroShort} apprenticed to {mentor.Name} (0 Zenny)!");
                }
                else
                {
                    PlayCancel();
                    session.ShowToast(res.Error ?? "Cannot assign mentor.");
                }
            };
            btnCol.AddChild(assignBtn);

            // All 3 Tracked Party Feats for this Mentor (9 Total across 3 Mentors!)
            foreach (MentorFeatDefinition feat in mentor.Feats)
            {
                int currentVal = state.Mentors.GetMetric(feat.Metric);
                bool completed = state.Mentors.CompletedFeatIds.Contains(feat.FeatId);
                string skillName = ResolveItemName(db, feat.UnlockSkillId);

                var featRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                featRow.AddThemeConstantOverride("separation", 8);
                v.AddChild(featRow);

                var featDesc = CreateBodyLabel(
                    $"{(completed ? "✓" : "•")} {feat.Description} -> {skillName}",
                    completed ? UiThemeFactory.HpGreen : UiThemeFactory.TextLight,
                    12);
                featDesc.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                featRow.AddChild(featDesc);

                var bar = CreateColoredBar(Math.Min(currentVal, feat.Threshold), feat.Threshold,
                    completed ? UiThemeFactory.HpGreen : UiThemeFactory.AntiqueGold, 14);
                bar.CustomMinimumSize = new Vector2(105, 14);
                bar.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
                featRow.AddChild(bar);

                var countLbl = CreateBodyLabel(
                    completed ? "UNLOCKED" : $"{currentVal}/{feat.Threshold}",
                    completed ? UiThemeFactory.HpGreen : UiThemeFactory.AntiqueGoldBright,
                    12);
                countLbl.AutowrapMode = TextServer.AutowrapMode.Off;
                countLbl.CustomMinimumSize = new Vector2(76, 0);
                countLbl.HorizontalAlignment = HorizontalAlignment.Right;
                featRow.AddChild(countLbl);
            }

            _mentorsCardsList.AddChild(card);
        }

        // Right Column: Live 10-Level Growth Preview (`MentorEngine.ProjectGrowthPreview`)
        MentorDefinition? candidate = !string.IsNullOrWhiteSpace(_inspectedMentorId) &&
                                      db.Mentors.TryGetValue(_inspectedMentorId, out MentorDefinition? found)
            ? found
            : null;
        GrowthPreviewResult preview = MentorEngine.ProjectGrowthPreview(hero, candidate, db, levels: 10);
        StatBlock accumulated = MentorEngine.ComputeAccumulatedMentorDelta(hero, db);

        string heroFullName = ResolveActorDisplayName(db, hero.HeroId);
        string mentorTitle = candidate is not null ? candidate.Name : "Unapprenticed (Base Growth)";
        _growthProjectionHeader.Text = $"{heroFullName}: +10 Lv Projection\nUnder {mentorTitle}";

        StatBlock cur = preview.CurrentBaseStats;
        StatBlock proj = preview.ProjectedBaseStats;
        StatBlock perLv = preview.PerLevelGrowthWithMentor;
        StatBlock mContrib = preview.ProjectedMentorContribution;

        _growthProjectionBody.Text =
            $"Levels Projected: Lv {preview.CurrentLevel} -> Lv {preview.ProjectedLevel} (+{preview.ProjectedLevelGain} levels)\n" +
            $"Per-Level Mentor Delta: {FormatStatBlockNonZero(preview.MentorDeltaPerLevel, includeSign: true)}\n\n" +
            $"STAT   NOW  ->  LV {preview.ProjectedLevel}   (/LV)   (10-LV MENTOR)\n" +
            $"HP     {cur.Hp,4}  ->  {proj.Hp,4}   ({FormatSignedDelta(perLv.Hp),3})   ({FormatSignedDelta(mContrib.Hp),4})\n" +
            $"AP     {cur.Ap,4}  ->  {proj.Ap,4}   ({FormatSignedDelta(perLv.Ap),3})   ({FormatSignedDelta(mContrib.Ap),4})\n" +
            $"PWR    {cur.Pwr,4}  ->  {proj.Pwr,4}   ({FormatSignedDelta(perLv.Pwr),3})   ({FormatSignedDelta(mContrib.Pwr),4})\n" +
            $"DEF    {cur.Def,4}  ->  {proj.Def,4}   ({FormatSignedDelta(perLv.Def),3})   ({FormatSignedDelta(mContrib.Def),4})\n" +
            $"INT    {cur.Int,4}  ->  {proj.Int,4}   ({FormatSignedDelta(perLv.Int),3})   ({FormatSignedDelta(mContrib.Int),4})\n" +
            $"MDEF   {cur.Mdef,4}  ->  {proj.Mdef,4}   ({FormatSignedDelta(perLv.Mdef),3})   ({FormatSignedDelta(mContrib.Mdef),4})\n" +
            $"AGL    {cur.Agl,4}  ->  {proj.Agl,4}   ({FormatSignedDelta(perLv.Agl),3})   ({FormatSignedDelta(mContrib.Agl),4})\n" +
            $"LCK    {cur.Lck,4}  ->  {proj.Lck,4}   ({FormatSignedDelta(perLv.Lck),3})   ({FormatSignedDelta(mContrib.Lck),4})\n\n" +
            $"Historical Mentor Deltas Accrued:\n{FormatStatBlockNonZero(accumulated, includeSign: true)}\n\n" +
            $"Respec Fee at Haven Shrine T2: {MentorEngine.GetRespecCost(state, db)} Zenny.";
    }

    private void RefreshPartyEquipmentTab(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;
        HeroRuntimeState? hero = state.Party.GetHero(_selectedHeroId);
        if (hero is null)
        {
            return;
        }

        HeroDefinition def = db.Heroes[hero.HeroId];
        HeroCombatStatSnapshot snap = session.GetHeroCombatSnapshot(hero.HeroId);
        int expNext = MentorEngine.GetExpToNextLevel(hero.Level);

        _partyPortrait.Texture = ProceduralSpriteFactory.GetPortraitCard(def, hero.ExhaustionStacks > 0 ? "damaged" : "neutral");
        string fixedElems = string.Join(", ", def.FixedElements);
        int slotIdx = state.Party.GetHeroSlotIndex(hero.HeroId);
        string rowStr = slotIdx is >= 0 and <= 2
            ? $"Front Slot {slotIdx + 1}"
            : (slotIdx >= 3 ? $"Back Slot {slotIdx - 2}" : "Unassigned");
        string formTag = state.Progression.HasFeature(CanonicalFeatureFlags.Formations) && state.Party.Heroes.Count >= 2
            ? $" ({state.Party.ActiveFormation})"
            : string.Empty;
        _partyHeroHeader.Text =
            $"{def.Name} ({def.Lineage ?? def.Archetype})\n" +
            $"Lv {hero.Level}  |  EXP {hero.Exp} / {expNext}  |  {rowStr}{formTag}\n" +
            $"Field Verb: {def.FieldVerbName}  |  Fixed: {fixedElems}";

        string sureEyeNote = HeroStatCalculator.HasMentorCreed(db, hero, CanonicalCreedIds.SureEyeForge)
            ? " (Sure-Eye Forge: -4 Wt, +15% Acc!)"
            : string.Empty;

        _partyStatsBody.Text =
            $"HP: {hero.CurrentHp} / {snap.HumanEffectiveMaxHp}    AP: {hero.CurrentAp} / {snap.EffectiveMaxAp}    KO Exhaustion: {hero.ExhaustionStacks}/3\n" +
            $"PWR: {snap.EffectiveStats.Pwr}    DEF: {snap.EffectiveStats.Def}    INT: {snap.EffectiveStats.Int}    MDEF: {snap.EffectiveStats.Mdef}\n" +
            $"EffAGL: {snap.EffectiveAgl}  (Base+Gear AGL {snap.BaseStats.Agl + snap.EquipmentBonuses.Agl} - Wt Penalty {snap.WeightPenalty})    LCK: {snap.EffectiveLck}\n" +
            $"Effective Weight: {snap.EffectiveWeight}{sureEyeNote}\n" +
            $"Counter: {(int)Math.Round(snap.EffectiveCounterRate * 100)}%   Back-Row CP: {(int)Math.Round(snap.EffectiveBackRowCpRate * 100)}%   " +
            $"Crit+: {(int)Math.Round(snap.EquipmentBonusCrit * 100)}%   Combo+: {(int)Math.Round(snap.EquipmentComboDmgBonus * 100)}%   Strain x{snap.EquipmentStrainGainMult:0.00}";

        // Party XP Bank Spender
        _xpBankLabel.Text = $"Party Efficiency XP Bank: {state.PartyXpBank} XP (Spend freely on {def.Name.Split(' ')[0]}!)";
        ClearChildren(_xpSpendRow);

        int xpNeededForLevel = Math.Max(1, expNext - hero.Exp);
        (string Label, int Amount)[] spendOptions =
        [
            ("+100 XP", Math.Min(100, state.PartyXpBank)),
            ("+500 XP", Math.Min(500, state.PartyXpBank)),
            ($"+Next Lv ({xpNeededForLevel})", Math.Min(xpNeededForLevel, state.PartyXpBank)),
            ("Spend All", state.PartyXpBank)
        ];

        foreach ((string label, int amount) in spendOptions)
        {
            bool enabled = state.PartyXpBank > 0 && amount > 0 && hero.Level < MentorEngine.MaxHeroLevel;
            int capturedAmt = amount;
            var btn = new Button
            {
                Text = label,
                Disabled = !enabled,
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            btn.Pressed += () =>
            {
                SpendPartyXpBankResult res = MentorEngine.SpendPartyXpBank(state, db, hero.HeroId, capturedAmt);
                if (res.Success)
                {
                    PlayConfirm();
                    session.NotifyStateChanged();
                    string lvNote = res.LevelsGained > 0 ? $" -> LEVEL UP to Lv {res.NewLevel}!" : string.Empty;
                    session.ShowToast($"Spent {res.AmountSpent} Party Bank XP on {def.Name.Split(' ')[0]}{lvNote}");
                }
                else
                {
                    PlayCancel();
                    session.ShowToast(res.Error ?? "Cannot spend Party XP Bank.");
                }
            };
            _xpSpendRow.AddChild(btn);
        }

        // Equipped Loadout Summary
        string? curWpn = state.Party.GetWeaponId(hero.HeroId);
        string? curArm = state.Party.GetArmorId(hero.HeroId);
        string? curAcc = state.Party.GetAccessoryId(hero.HeroId);

        _equippedSummaryLabel.Text =
            $"Weapon:    {ResolveItemName(db, curWpn ?? string.Empty)}\n" +
            $"Armor:     {ResolveItemName(db, curArm ?? string.Empty)}\n" +
            $"Accessory: {ResolveItemName(db, curAcc ?? string.Empty)}";

        UpdateEquipmentDeltaPreview(session, hero, _hoveredEquipmentId);

        // Inventory Equipment List (filtered to eligible equipment for this hero)
        ClearChildren(_inventoryEquipList);

        if (!string.IsNullOrWhiteSpace(curAcc))
        {
            PanelContainer unequipRow = CreateStyledCard(UiThemeFactory.SlateHover, UiThemeFactory.SlateDark, padH: 8, padV: 5);
            unequipRow.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var h = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            unequipRow.AddChild(h);

            var lbl = CreateBodyLabel($"Unequip Accessory: {ResolveItemName(db, curAcc)}", UiThemeFactory.TextMuted, 13);
            lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            h.AddChild(lbl);

            var unBtn = new Button { Text = "Unequip", CustomMinimumSize = new Vector2(96, 30) };
            unBtn.Pressed += () => UnequipAccessory(session, hero);
            h.AddChild(unBtn);
            _inventoryEquipList.AddChild(unequipRow);
        }

        List<(EquipmentDefinition Def, int Count)> ownedEquip = state.Party.Inventory
            .Where(kvp => kvp.Value > 0 && db.Equipment.ContainsKey(kvp.Key))
            .Select(kvp => (Def: db.Equipment[kvp.Key], Count: kvp.Value))
            .Where(x => x.Def.EquipByHeroIds.Count == 0 || x.Def.EquipByHeroIds.Contains(hero.HeroId, StringComparer.Ordinal))
            .OrderBy(x => x.Def.Slot)
            .ThenBy(x => x.Def.Name, StringComparer.Ordinal)
            .ToList();

        if (ownedEquip.Count == 0)
        {
            PanelContainer hint = CreateStyledCard(UiThemeFactory.SlateHover, UiThemeFactory.SlateDark, padH: 8, padV: 8);
            hint.AddChild(CreateBodyLabel(
                "No spare eligible equipment in inventory for this hero. Craft upgrades at Hearthward Haven Forge, open Valley field-verb chests, or barter with Kipp!",
                UiThemeFactory.TextMuted,
                12));
            _inventoryEquipList.AddChild(hint);
        }
        else
        {
            foreach ((EquipmentDefinition eq, int count) in ownedEquip)
            {
                PanelContainer card = CreateStyledCard(UiThemeFactory.AntiqueGoldMuted, UiThemeFactory.SlateDark, padH: 8, padV: 6);
                card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

                var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                row.AddThemeConstantOverride("separation", 8);
                card.AddChild(row);

                var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                info.AddThemeConstantOverride("separation", 1);
                row.AddChild(info);

                info.AddChild(CreateBodyLabel(
                    $"[{eq.Slot}] {eq.Name} (x{count})  •  Weight {FormatSignedDelta(eq.Weight)}  •  {FormatStatBlockNonZero(eq.StatBonuses)}",
                    UiThemeFactory.ParchmentLight,
                    13));
                info.AddChild(CreateBodyLabel(eq.Description ?? string.Empty, UiThemeFactory.TextMuted, 11));

                string capturedEqId = eq.Id;
                var equipBtn = new Button
                {
                    Text = "Equip",
                    CustomMinimumSize = new Vector2(88, 32),
                    SizeFlagsVertical = SizeFlags.ShrinkCenter
                };
                equipBtn.MouseEntered += () =>
                {
                    _hoveredEquipmentId = capturedEqId;
                    UpdateEquipmentDeltaPreview(session, hero, capturedEqId);
                };
                equipBtn.FocusEntered += () =>
                {
                    _hoveredEquipmentId = capturedEqId;
                    UpdateEquipmentDeltaPreview(session, hero, capturedEqId);
                };
                equipBtn.Pressed += () => EquipItemOnHero(session, hero, eq);
                row.AddChild(equipBtn);

                _inventoryEquipList.AddChild(card);
            }
        }
    }

    private void UpdateEquipmentDeltaPreview(GameSession session, HeroRuntimeState hero, string? candidateEquipId)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        if (string.IsNullOrWhiteSpace(candidateEquipId) || !db.Equipment.TryGetValue(candidateEquipId, out EquipmentDefinition? candidate))
        {
            _equipDeltaPreviewLabel.Text =
                "Hover or focus any equipment below to preview exact Weight, EffAGL, and combat stat deltas before equipping.";
            return;
        }

        HeroCombatStatSnapshot before = HeroStatCalculator.ComputeCombatSnapshot(db, state, hero);

        // Temporarily preview swap non-destructively by saving and restoring the slot
        Dictionary<string, string?> slotMap = candidate.Slot switch
        {
            EquipmentSlot.Weapon => state.Party.EquippedWeapons,
            EquipmentSlot.Armor => state.Party.EquippedArmor,
            _ => state.Party.EquippedAccessories
        };
        slotMap.TryGetValue(hero.HeroId, out string? previousId);
        slotMap[hero.HeroId] = candidate.Id;
        HeroCombatStatSnapshot after = HeroStatCalculator.ComputeCombatSnapshot(db, state, hero);
        slotMap[hero.HeroId] = previousId;

        int wtDelta = after.EffectiveWeight - before.EffectiveWeight;
        int aglDelta = after.EffectiveAgl - before.EffectiveAgl;
        int hpDelta = after.HumanEffectiveMaxHp - before.HumanEffectiveMaxHp;
        int pwrDelta = after.EffectiveStats.Pwr - before.EffectiveStats.Pwr;
        int defDelta = after.EffectiveStats.Def - before.EffectiveStats.Def;
        int intDelta = after.EffectiveStats.Int - before.EffectiveStats.Int;
        int mdefDelta = after.EffectiveStats.Mdef - before.EffectiveStats.Mdef;

        _equipDeltaPreviewLabel.Text =
            $"Preview Equipping {candidate.Name} ({candidate.Slot}):  " +
            $"Weight {before.EffectiveWeight} -> {after.EffectiveWeight} ({FormatSignedDelta(wtDelta)})  |  " +
            $"EffAGL {before.EffectiveAgl} -> {after.EffectiveAgl} ({FormatSignedDelta(aglDelta)})\n" +
            $"Stats Delta: MaxHP {FormatSignedDelta(hpDelta)}  PWR {FormatSignedDelta(pwrDelta)}  DEF {FormatSignedDelta(defDelta)}  INT {FormatSignedDelta(intDelta)}  MDEF {FormatSignedDelta(mdefDelta)}";
    }

    private void EquipItemOnHero(GameSession session, HeroRuntimeState hero, EquipmentDefinition eq)
    {
        GameState state = session.State;
        BalanceDatabase db = session.Db;

        if (!state.Party.TryConsumeItem(eq.Id, 1))
        {
            PlayCancel();
            session.ShowToast($"No '{eq.Name}' available in inventory.");
            return;
        }

        Dictionary<string, string?> slotMap = eq.Slot switch
        {
            EquipmentSlot.Weapon => state.Party.EquippedWeapons,
            EquipmentSlot.Armor => state.Party.EquippedArmor,
            _ => state.Party.EquippedAccessories
        };

        if (slotMap.TryGetValue(hero.HeroId, out string? previousId) && !string.IsNullOrWhiteSpace(previousId))
        {
            state.Party.AddItem(previousId, 1);
        }

        slotMap[hero.HeroId] = eq.Id;
        ClampHeroVitals(state, db, hero);
        _hoveredEquipmentId = null;

        PlayConfirm();
        session.NotifyStateChanged();
        session.ShowToast($"Equipped {eq.Name} on {ResolveActorDisplayName(db, hero.HeroId).Split(' ')[0]}!");
    }

    private void UnequipAccessory(GameSession session, HeroRuntimeState hero)
    {
        GameState state = session.State;
        BalanceDatabase db = session.Db;
        string? curAcc = state.Party.GetAccessoryId(hero.HeroId);
        if (string.IsNullOrWhiteSpace(curAcc))
        {
            return;
        }

        state.Party.EquippedAccessories[hero.HeroId] = null;
        state.Party.AddItem(curAcc, 1);
        ClampHeroVitals(state, db, hero);

        PlayConfirm();
        session.NotifyStateChanged();
        session.ShowToast($"Unequipped {ResolveItemName(db, curAcc)}.");
    }

    private static void ClampHeroVitals(GameState state, BalanceDatabase db, HeroRuntimeState hero)
    {
        int maxHp = MentorEngine.ComputeEffectiveMaxHp(state, db, hero);
        int maxAp = MentorEngine.ComputeEffectiveMaxAp(state, db, hero);
        if (hero.CurrentHp > 0)
        {
            hero.CurrentHp = Math.Clamp(hero.CurrentHp, 1, maxHp);
        }
        hero.CurrentAp = Math.Clamp(hero.CurrentAp, 0, maxAp);
    }

    private void RefreshBondsTab(GameSession session)
    {
        BalanceDatabase db = session.Db;
        GameState state = session.State;

        ClearChildren(_bondsHeaderBanner);
        int recruitedRomanceTotal = state.Party.Heroes.Count(
            h => db.Heroes.TryGetValue(h.HeroId, out HeroDefinition? d) && d.Romanceable);
        bool hasTorin = state.Party.HasHero("hero_torin");
        int romanceR2 = BondEngine.CountRomanceCompanionsAtRank(state, db, 2);
        bool multiRomance = BondEngine.IsHarmoniousMultiRomanceActive(state, db);

        var headVBox = new VBoxContainer();
        headVBox.AddThemeConstantOverride("separation", 3);
        _bondsHeaderBanner.AddChild(headVBox);

        string headerTitle = recruitedRomanceTotal == 0
            ? "Companion Bonds & Found Family"
            : (multiRomance
                ? $"♥ Harmonious Pro-Harem Hearth ACTIVE ({romanceR2}/{recruitedRomanceTotal} Romance Companions at Rank 2+ — Zero Jealousy Lockouts!)"
                : $"Companion Bonds & Found Family ({romanceR2}/{recruitedRomanceTotal} Recruited Romance Companions at Rank 2+ • Zero Jealousy Lockouts)");
        headVBox.AddChild(CreateSectionTitle(
            headerTitle,
            multiRomance ? new Color("#F78FB3") : UiThemeFactory.AntiqueGoldBright,
            15));

        if (hasTorin)
        {
            int torinRank = state.Bonds.GetBondRank("hero_torin");
            headVBox.AddChild(CreateBodyLabel(
                $"Torin's Sworn Brotherhood: Rank {torinRank} (Devoted to sweetheart Mina waiting at Amberhearth — zero romantic rivalry!). Bond Rank 2+ grants +5% Kith Art potency & +5% Ally-Resonance Hybrid stats.",
                UiThemeFactory.ParchmentLight,
                12));
        }
        else
        {
            headVBox.AddChild(CreateBodyLabel(
                "Bond Rank 2+ grants +5% Kith Art potency & +5% Ally-Resonance Hybrid stats with zero jealousy lockouts.",
                UiThemeFactory.ParchmentLight,
                12));
        }

        ClearChildren(_bondsCardsList);
        int renderedCount = 0;
        foreach (HeroRuntimeState hero in state.Party.Heroes)
        {
            HeroDefinition def = db.Heroes[hero.HeroId];
            if (!def.Romanceable && !def.BroBond)
            {
                continue;
            }

            renderedCount++;
            CompanionBondSummary sum = BondEngine.GetCompanionBondSummary(state, db, hero.HeroId);
            Color accent = sum.IsBroBond ? UiThemeFactory.AntiqueGoldBright : new Color("#F288B4");

            PanelContainer card = CreateStyledCard(
                borderColor: sum.BondRank >= 2 ? accent : UiThemeFactory.SlateHover,
                bgColor: UiThemeFactory.SlateDark,
                padH: 10,
                padV: 8);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 10);
            card.AddChild(row);

            row.AddChild(CreatePortraitRect(hero.HeroId, db, 68, sum.BondRank >= 2 ? "happy" : "neutral"));

            var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            info.AddThemeConstantOverride("separation", 3);
            row.AddChild(info);

            var topLine = new HBoxContainer();
            topLine.AddThemeConstantOverride("separation", 6);
            info.AddChild(topLine);

            Label bondTitleLbl = CreateSectionTitle($"{def.Name} — Bond Rank {sum.BondRank} / {BondEngine.MaxBondRank}", UiThemeFactory.ParchmentLight, 15);
            bondTitleLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            topLine.AddChild(bondTitleLbl);
            topLine.AddChild(CreateBadge(
                sum.IsBroBond ? "Sworn Bro-Bond • Mina @ Amberhearth" : "Harmonious Romance ♥",
                accent,
                11));
            if (sum.BondRank >= 2)
            {
                topLine.AddChild(CreateBadge("+5% Kith Art & Hybrid Bonus", UiThemeFactory.HpGreen, 11));
            }

            int nextThreshold = sum.NextRankThreshold ?? Math.Max(1, sum.AffinityScore);
            var xpRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            xpRow.AddThemeConstantOverride("separation", 8);
            info.AddChild(xpRow);

            xpRow.AddChild(CreateColoredBar(sum.AffinityScore, nextThreshold, accent, 14));
            Label bondXpLbl = CreateBodyLabel(
                sum.NextRankThreshold.HasValue ? $"{sum.AffinityScore}/{sum.NextRankThreshold.Value} Bond XP" : $"{sum.AffinityScore} XP (MAX)",
                UiThemeFactory.ParchmentLight,
                12);
            bondXpLbl.AutowrapMode = TextServer.AutowrapMode.Off;
            bondXpLbl.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            xpRow.AddChild(bondXpLbl);

            string favMeals = string.Join(", ", def.FavoriteMealIds.Select(id => ResolveItemName(db, id)));
            info.AddChild(CreateBodyLabel($"Favorite Meals (+10 Bond XP): {favMeals}", UiThemeFactory.TextMuted, 12));

            // Milestone badges
            List<string> milestones = (sum.IsBroBond ? state.Bonds.BroBondMilestoneFlags : state.Bonds.RomanceMilestoneFlags)
                .Where(f => f.Contains(hero.HeroId, StringComparison.Ordinal) ||
                            (sum.IsBroBond && f.Contains("torin", StringComparison.Ordinal)))
                .OrderBy(f => f, StringComparer.Ordinal)
                .ToList();

            if (milestones.Count > 0)
            {
                var badgeRow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                badgeRow.AddThemeConstantOverride("h_separation", 6);
                badgeRow.AddThemeConstantOverride("v_separation", 4);
                info.AddChild(badgeRow);
                foreach (string flag in milestones)
                {
                    badgeRow.AddChild(CreateBadge($"★ {FormatMilestoneLabel(flag)}", accent, 10));
                }
            }

            if (!string.IsNullOrWhiteSpace(def.BondVignetteId))
            {
                string capturedVig = def.BondVignetteId;
                var vigBtn = new Button
                {
                    Text = sum.VignetteSeen ? "Replay Vignette" : "View Vignette",
                    CustomMinimumSize = new Vector2(128, 36),
                    SizeFlagsVertical = SizeFlags.ShrinkCenter
                };
                vigBtn.Pressed += () =>
                {
                    PlayConfirm();
                    CloseOverlay();
                    session.RequestOverlay("dialogue", capturedVig);
                };
                row.AddChild(vigBtn);
            }

            _bondsCardsList.AddChild(card);
        }

        if (renderedCount == 0)
        {
            PanelContainer emptyBondCard = CreateStyledCard(UiThemeFactory.SlateHover, UiThemeFactory.SlateDark, padH: 12, padV: 12);
            emptyBondCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            emptyBondCard.AddChild(CreateBodyLabel(
                "Kael travels solo for now. Meet companions across Alderbrook Vale to form harmonious bonds and unlock Kith Resonance synergies!",
                UiThemeFactory.TextMuted,
                13));
            _bondsCardsList.AddChild(emptyBondCard);
        }
    }

    private static string FormatMilestoneLabel(string flag) => flag switch
    {
        "bro_bond_torin_mina_amberhearth" => "Best-Man Pact (Mina @ Amberhearth)",
        _ => flag.Replace("romance_", string.Empty)
                 .Replace("bro_bond_", string.Empty)
                 .Replace("hero_", string.Empty)
                 .Replace('_', ' ')
    };
}
