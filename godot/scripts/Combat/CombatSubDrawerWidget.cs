using Dracokith.App;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// Floating contextual drawer (<c>CombatSubDrawer</c>) displayed directly above <c>CombatRootDeck</c>
/// during <see cref="CombatUiState.CommandSubDrawer"/> for <c>Skills / Kith Art</c>, <c>Items</c>,
/// and <c>Reserve Vent</c>. Uses a lazily-grown pool of reusable <see cref="Button"/> rows (zero
/// <c>QueueFree()</c> rebuilds!) and emits live hover/focus skill previews for the Initiative Ribbon.
/// </summary>
internal sealed partial class CombatSubDrawerWidget : PanelContainer
{
    private sealed class PooledActionEntry
    {
        public Button Button { get; init; } = null!;
        public Action? OnActivated { get; set; }
        public Action? OnFocused { get; set; }
    }

    private const int InitialRowPoolSize = 12;

    public event Action<string, TargetScope, CombatActionType>? SkillChosen;
    public event Action<string, string>? ItemChosen; // itemId, effectType
    public event Action<string, string>? ReserveVentChosen; // heroDefId, ventSkillId
    public event Action? ReserveVentClearChosen;
    public event Action<CombatOrder?>? SpeculativeOrderPreviewChanged;
    public event Action<string>? HelpTextChanged;
    public event Action<bool>? SkillTabChanged;
    public event Action? BackRequested;

    private readonly List<PooledActionEntry> _rowPool = new(InitialRowPoolSize);

    private Label _titleLabel = null!;
    private HBoxContainer _tabRow = null!;
    private Button _artsTabButton = null!;
    private Button _kithTabButton = null!;
    private Button _closeButton = null!;
    private Label _emptyLabel = null!;
    private VBoxContainer _listBox = null!;
    private ScrollContainer _scroll = null!;

    private bool _built;
    private CombatSubDrawerMode _mode = CombatSubDrawerMode.None;
    private bool _kithTabSelected;
    private bool _hasKithTab;
    private bool _pointerHoverEnabled;
    private int _visibleRowCount;

    public CombatSubDrawerMode ActiveMode => _mode;
    public bool IsKithTabSelected => _kithTabSelected;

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

        Name = "CombatSubDrawer";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AnchorLeft = 0.0f;
        AnchorRight = 0.0f;
        AnchorTop = 1.0f;
        AnchorBottom = 1.0f;
        OffsetLeft = 12.0f;
        OffsetRight = 468.0f;
        OffsetTop = -444.0f;
        OffsetBottom = -160.0f;
        CustomMinimumSize = new Vector2(456.0f, 180.0f);
        AddThemeStyleboxOverride("panel", UiThemeFactory.CreateCombatGlassPanelStyle(alpha: 0.94f, border: UiThemeFactory.AntiqueGoldBright, padH: 10, padV: 8));

        var rootVBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        rootVBox.AddThemeConstantOverride("separation", 6);
        AddChild(rootVBox);

        // Header Row (Title + Close)
        var hdrRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        hdrRow.AddThemeConstantOverride("separation", 6);
        rootVBox.AddChild(hdrRow);

        _titleLabel = new Label
        {
            Text = "Skills",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = UiThemeFactory.AntiqueGoldBright,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _titleLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatHeaderFontSize);
        hdrRow.AddChild(_titleLabel);

        _closeButton = new Button
        {
            Name = "BtnSubDrawerClose",
            Text = "Back [Esc]",
            CustomMinimumSize = new Vector2(96.0f, 28.0f),
            FocusMode = FocusModeEnum.None
        };
        _closeButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatTagFontSize);
        _closeButton.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatCommandRowStyle(false, UiThemeFactory.TextMuted));
        _closeButton.AddThemeStyleboxOverride("hover", UiThemeFactory.CreateCombatCommandRowStyle(true, UiThemeFactory.AntiqueGoldBright));
        _closeButton.Pressed += () => BackRequested?.Invoke();
        hdrRow.AddChild(_closeButton);

        // Segmented Tabs (visible only in Skills mode when companion has Kith Art unlocked)
        _tabRow = new HBoxContainer
        {
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _tabRow.AddThemeConstantOverride("separation", 6);
        rootVBox.AddChild(_tabRow);

        _artsTabButton = new Button
        {
            Name = "BtnTabArtsCodex",
            Text = "Arts & Codex",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0.0f, 28.0f),
            FocusMode = FocusModeEnum.None
        };
        _artsTabButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        _artsTabButton.Pressed += () => SetSkillTab(isKith: false);
        _tabRow.AddChild(_artsTabButton);

        _kithTabButton = new Button
        {
            Name = "BtnTabKithArt",
            Text = "✦ Kith Art (0 AP)",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0.0f, 28.0f),
            FocusMode = FocusModeEnum.None
        };
        _kithTabButton.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        _kithTabButton.Pressed += () => SetSkillTab(isKith: true);
        _tabRow.AddChild(_kithTabButton);

        rootVBox.AddChild(new HSeparator());

        _emptyLabel = new Label
        {
            Text = "No actions available.",
            Modulate = UiThemeFactory.TextMuted,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _emptyLabel.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);
        rootVBox.AddChild(_emptyLabel);

        _scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        rootVBox.AddChild(_scroll);

        _listBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _listBox.AddThemeConstantOverride("separation", 4);
        _scroll.AddChild(_listBox);

        for (int i = 0; i < InitialRowPoolSize; i++)
        {
            EnsurePoolCapacity(i + 1);
        }

        _built = true;
    }

    public void SetPointerHoverEnabled(bool enabled)
    {
        _pointerHoverEnabled = enabled;
    }

    public void Open(
        CombatSubDrawerMode mode,
        CombatState combat,
        GameState game,
        BalanceDatabase db,
        CombatHudViewModel vm,
        bool preserveTab = false)
    {
        EnsureBuilt();
        _mode = mode;
        if (!preserveTab || mode != CombatSubDrawerMode.Skills)
        {
            _kithTabSelected = false;
        }

        Visible = true;
        Refresh(combat, game, db, vm, grabFocus: true);
    }

    public void Close()
    {
        _mode = CombatSubDrawerMode.None;
        SpeculativeOrderPreviewChanged?.Invoke(null);
        if (_built)
        {
            SetRowsFocusActive(false);
            Visible = false;
        }
    }

    public bool TrySwitchTab(int delta, CombatState combat, GameState game, BalanceDatabase db, CombatHudViewModel vm)
    {
        if (!_built || !Visible || _mode != CombatSubDrawerMode.Skills || !_hasKithTab)
        {
            return false;
        }

        bool targetKith = delta > 0 ? !_kithTabSelected : !_kithTabSelected;
        if (targetKith != _kithTabSelected)
        {
            _kithTabSelected = targetKith;
            ProceduralAudioEngine.Instance?.PlayUiMove();
            Refresh(combat, game, db, vm, grabFocus: true);
            return true;
        }

        return false;
    }

    public void Refresh(
        CombatState combat,
        GameState game,
        BalanceDatabase db,
        CombatHudViewModel vm,
        bool grabFocus = false)
    {
        EnsureBuilt();
        if (!Visible || _mode is CombatSubDrawerMode.None or CombatSubDrawerMode.Tactics)
        {
            return;
        }

        // Always clear any prior speculative hover preview before repopulating so switching to an
        // all-disabled tab (e.g., Kith Art at 0% Strain) immediately removes stale Chain Brackets.
        SpeculativeOrderPreviewChanged?.Invoke(null);

        string cancelHint = vm.DeviceMode == InputDeviceMode.Gamepad ? "B" : "Esc";
        _closeButton.Text = $"Back [{cancelHint}]";

        _visibleRowCount = 0;
        _emptyLabel.Visible = false;
        _hasKithTab = _mode == CombatSubDrawerMode.Skills && vm.ShowKithTab;
        if (!_hasKithTab)
        {
            _kithTabSelected = false;
        }

        _tabRow.Visible = _hasKithTab;
        if (_hasKithTab)
        {
            StyleTabButton(_artsTabButton, !_kithTabSelected, UiThemeFactory.ApBlue);
            StyleTabButton(_kithTabButton, _kithTabSelected, UiThemeFactory.DraconicAzure);
        }

        switch (_mode)
        {
            case CombatSubDrawerMode.Skills:
                PopulateSkillsOrKith(combat, game, db, vm);
                break;

            case CombatSubDrawerMode.Items:
                PopulateItems(combat, game, db, vm);
                break;

            case CombatSubDrawerMode.ReserveVent:
                PopulateReserveVents(combat, game, db, vm);
                break;
        }

        // Hide unused pooled rows (zero QueueFree!)
        for (int i = _visibleRowCount; i < _rowPool.Count; i++)
        {
            _rowPool[i].Button.Visible = false;
            _rowPool[i].Button.FocusMode = FocusModeEnum.None;
            _rowPool[i].OnActivated = null;
            _rowPool[i].OnFocused = null;
        }

        // Compact height for Reserve Vent (<= 220px) vs Skills/Items (<= 284px)
        float desiredHeight = _mode == CombatSubDrawerMode.ReserveVent
            ? Math.Clamp(92.0f + (_visibleRowCount * 38.0f), 148.0f, 220.0f)
            : Math.Clamp(96.0f + (_hasKithTab ? 34.0f : 0.0f) + (_visibleRowCount * 36.0f), 170.0f, 284.0f);
        OffsetTop = -(160.0f + desiredHeight);
        OffsetBottom = -160.0f;

        SetRowsFocusActive(true);
        ConfigureRowFocusNeighbors();

        if (grabFocus)
        {
            GrabFirstRowFocus();
        }
        else
        {
            Control? focused = GetViewport()?.GuiGetFocusOwner();
            for (int i = 0; i < _visibleRowCount; i++)
            {
                Button btn = _rowPool[i].Button;
                if (ReferenceEquals(btn, focused) && btn.Visible && !btn.Disabled)
                {
                    _rowPool[i].OnFocused?.Invoke();
                    break;
                }
            }
        }
    }

    public void MoveRowFocus(int delta)
    {
        if (!_built || !Visible || _visibleRowCount == 0)
        {
            return;
        }

        var activeButtons = new List<Button>(_visibleRowCount);
        for (int i = 0; i < _visibleRowCount; i++)
        {
            Button btn = _rowPool[i].Button;
            if (btn.Visible && !btn.Disabled)
            {
                activeButtons.Add(btn);
            }
        }

        if (activeButtons.Count == 0)
        {
            return;
        }

        Control? focused = GetViewport()?.GuiGetFocusOwner();
        int idx = -1;
        for (int i = 0; i < activeButtons.Count; i++)
        {
            if (ReferenceEquals(activeButtons[i], focused))
            {
                idx = i;
                break;
            }
        }

        int next = idx < 0
            ? 0
            : ((idx + delta) % activeButtons.Count + activeButtons.Count) % activeButtons.Count;
        activeButtons[next].GrabFocus();
    }

    public void GrabFirstRowFocus()
    {
        if (!_built || !Visible)
        {
            return;
        }

        for (int i = 0; i < _visibleRowCount; i++)
        {
            Button btn = _rowPool[i].Button;
            if (btn.Visible && !btn.Disabled)
            {
                if (btn.HasFocus())
                {
                    _rowPool[i].OnFocused?.Invoke();
                }
                else
                {
                    btn.GrabFocus();
                }
                return;
            }
        }
    }

    public void SetRowsFocusActive(bool active)
    {
        if (!_built)
        {
            return;
        }

        for (int i = 0; i < _visibleRowCount; i++)
        {
            Button btn = _rowPool[i].Button;
            btn.FocusMode = active && btn.Visible && !btn.Disabled ? FocusModeEnum.All : FocusModeEnum.None;
        }
    }

    private void SetSkillTab(bool isKith)
    {
        if (_kithTabSelected == isKith || _mode != CombatSubDrawerMode.Skills || !_hasKithTab)
        {
            return;
        }

        _kithTabSelected = isKith;
        ProceduralAudioEngine.Instance?.PlayUiMove();
        SkillTabChanged?.Invoke(isKith);
    }

    private void PopulateSkillsOrKith(CombatState combat, GameState game, BalanceDatabase db, CombatHudViewModel vm)
    {
        CombatantState? hero = vm.ActiveHero;
        if (hero is null)
        {
            _titleLabel.Text = "Skills";
            _emptyLabel.Text = "No active hero.";
            _emptyLabel.Visible = true;
            return;
        }

        int existingReservedBySlot = vm.ActiveFrontSlot >= 0 && vm.ActiveFrontSlot < 3
            ? (combat.QueuedFrontOrders[vm.ActiveFrontSlot]?.ReservedStrainCost ?? 0)
            : 0;
        int effectiveAvailStrain = combat.AvailableStrain + existingReservedBySlot;

        if (_kithTabSelected && _hasKithTab)
        {
            _titleLabel.Text = $"{hero.DisplayName} — Kith Art (Strain Siphon)";
            HeroRuntimeState? runtime = game.Party.GetHero(hero.DefinitionId);
            IReadOnlyList<SkillDefinition> kithArts = runtime is not null
                ? KithResonanceEngine.GetHeroKithArts(db, runtime)
                : [];

            if (kithArts.Count == 0)
            {
                _emptyLabel.Text = "No Kith Arts available for this hero.";
                _emptyLabel.Visible = true;
                return;
            }

            for (int i = 0; i < kithArts.Count; i++)
            {
                SkillDefinition kith = kithArts[i];
                IReadOnlyList<ElementType> fixedElems = KithResonanceEngine.GetFixedSkillElements(db, hero.DefinitionId, kith);
                string elemStr = string.Join("+", fixedElems);
                int cd = hero.SkillCooldowns.TryGetValue(kith.Id, out int rem) ? rem : 0;
                bool enoughStrain = effectiveAvailStrain >= kith.StrainCost;
                bool usable = cd == 0 && enoughStrain;
                string reason = !usable
                    ? (cd > 0 ? $" [Cooldown {cd}t]" : $" [Need {kith.StrainCost}% Strain]")
                    : string.Empty;

                Color elemCol = fixedElems.Count > 0 ? UiThemeFactory.GetElementColor(fixedElems[0]) : UiThemeFactory.DraconicAzure;
                string label = $"{kith.Name} [{elemStr}]  •  -{kith.StrainCost}% Strain  •  0 AP{CombatHudFormatters.BuildSkillTags(kith)}{reason}";
                string help = !string.IsNullOrWhiteSpace(kith.Description) ? kith.Description : $"{kith.Name} ({elemStr}, -{kith.StrainCost}% Strain).";

                string capturedId = kith.Id;
                TargetScope capturedScope = kith.TargetScope;
                var previewOrder = new CombatOrder
                {
                    ActorId = hero.Id,
                    ActorSlotIndex = hero.SlotIndex,
                    IsPlayer = true,
                    ActionType = CombatActionType.KithArt,
                    SkillId = capturedId
                };

                ConfigurePooledRow(
                    label,
                    elemCol,
                    usable,
                    help,
                    onActivated: () => SkillChosen?.Invoke(capturedId, capturedScope, CombatActionType.KithArt),
                    onFocused: () =>
                    {
                        HelpTextChanged?.Invoke(help);
                        SpeculativeOrderPreviewChanged?.Invoke(usable ? previewOrder : null);
                    });
            }

            return;
        }

        _titleLabel.Text = hero.IsDragon
            ? $"{hero.DisplayName} — Dragon Arts"
            : $"{hero.DisplayName} — Skills & Codex";

        IReadOnlyList<string> skillIds = (hero.IsDragon && combat.Dragon.IsActive)
            ? combat.Dragon.ActiveDragonSkillIds
            : SkillCodexEngine.GetHeroAvailableCombatSkills(game, db, hero.DefinitionId);

        if (skillIds.Count == 0)
        {
            _emptyLabel.Text = "No combat skills learned yet.";
            _emptyLabel.Visible = true;
            return;
        }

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

            bool hideSparkStrain = vm.SuppressResonanceSparkStrainBadge &&
                                   string.Equals(skill.Id, "skill_kael_resonance_spark", StringComparison.Ordinal);

            string costStr;
            if (skill.StrainCost > 0)
            {
                costStr = $"{skill.StrainCost}% Strain";
            }
            else if (skill.StrainGain > 0 && !hideSparkStrain)
            {
                costStr = $"{skill.ApCost} AP  •  +{skill.StrainGain}% Strain";
            }
            else
            {
                costStr = $"{skill.ApCost} AP";
            }

            string reason = !usable
                ? (cd > 0 ? $" [Cooldown {cd}t]" : (!enoughAp ? $" [Need {skill.ApCost} AP]" : $" [Need {skill.StrainCost}% Strain]"))
                : string.Empty;

            Color elemCol = elems.Count > 0 ? UiThemeFactory.GetElementColor(elems[0]) : UiThemeFactory.TextLight;
            string label = $"{skill.Name} [{elemStr}]  •  {costStr}{CombatHudFormatters.BuildSkillTags(skill)}{reason}";
            string help = hideSparkStrain
                ? "Focused spark strike dealing crisp physical damage."
                : (!string.IsNullOrWhiteSpace(skill.Description) ? skill.Description : $"{skill.Name} ({costStr}).");

            string capturedId = skill.Id;
            TargetScope capturedScope = skill.TargetScope;
            var previewOrder = new CombatOrder
            {
                ActorId = hero.Id,
                ActorSlotIndex = hero.SlotIndex,
                IsPlayer = true,
                ActionType = CombatActionType.Skill,
                SkillId = capturedId
            };

            ConfigurePooledRow(
                label,
                elemCol,
                usable,
                help,
                onActivated: () => SkillChosen?.Invoke(capturedId, capturedScope, CombatActionType.Skill),
                onFocused: () =>
                {
                    HelpTextChanged?.Invoke(help);
                    SpeculativeOrderPreviewChanged?.Invoke(usable ? previewOrder : null);
                });
        }
    }

    private void PopulateItems(CombatState combat, GameState game, BalanceDatabase db, CombatHudViewModel vm)
    {
        _titleLabel.Text = "Items & Caught Fish";

        foreach (var kvp in game.Party.Inventory.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            if (kvp.Value <= 0)
            {
                continue;
            }

            string itemId = kvp.Key;
            int queuedElsewhere = 0;
            for (int s = 0; s < 3; s++)
            {
                if (s == vm.ActiveFrontSlot) continue;
                if (combat.QueuedFrontOrders[s] is { ActionType: CombatActionType.Item } o &&
                    string.Equals(o.ItemId, itemId, StringComparison.Ordinal))
                {
                    queuedElsewhere++;
                }
            }

            int remaining = kvp.Value - queuedElsewhere;
            if (remaining <= 0)
            {
                continue;
            }

            string name;
            string effectType;
            int amount;
            if (db.Consumables.TryGetValue(itemId, out ConsumableDefinition? con))
            {
                name = con.Name;
                effectType = con.Effect;
                amount = con.Amount;
            }
            else if (db.FishSpecies.TryGetValue(itemId, out FishSpeciesDefinition? fish))
            {
                name = $"{fish.Name} (Fish)";
                effectType = fish.CombatEffect.Type;
                amount = fish.CombatEffect.Amount;
            }
            else
            {
                continue;
            }

            string effectDesc = CombatHudFormatters.FormatItemEffect(effectType, amount);
            string label = $"{name} x{remaining}  •  {effectDesc}";
            string help = string.Equals(effectType, "reduce_strain", StringComparison.Ordinal)
                ? $"Soothes Dragon Strain ({effectDesc}) immediately."
                : $"Choose an ally to restore {effectDesc}.";

            string capturedItemId = itemId;
            string capturedEffectType = effectType;
            ConfigurePooledRow(
                label,
                string.Equals(effectType, "reduce_strain", StringComparison.Ordinal) ? UiThemeFactory.DraconicAzure : UiThemeFactory.HpGreen,
                usable: true,
                help,
                onActivated: () => ItemChosen?.Invoke(capturedItemId, capturedEffectType),
                onFocused: () =>
                {
                    HelpTextChanged?.Invoke(help);
                    SpeculativeOrderPreviewChanged?.Invoke(null);
                });
        }

        if (_visibleRowCount == 0)
        {
            _emptyLabel.Text = "No combat consumables or fish left in your pack.";
            _emptyLabel.Visible = true;
        }
    }

    private void PopulateReserveVents(CombatState combat, GameState game, BalanceDatabase db, CombatHudViewModel vm)
    {
        CombatOrder? queuedVent = combat.QueuedReserveVent;
        bool hasQueued = queuedVent is not null && !string.IsNullOrWhiteSpace(queuedVent.SkillId);
        int effectiveAvail = combat.AvailableStrain + (queuedVent?.ReservedStrainCost ?? 0);

        _titleLabel.Text = $"Reserve Vent  •  {effectiveAvail}% Strain Available";

        for (int slot = 3; slot <= 5; slot++)
        {
            CombatantState? bh = FormationRules.GetHeroAtSlot(combat, slot);
            if (bh is null)
            {
                continue;
            }

            HeroRuntimeState? runtime = game.Party.GetHero(bh.DefinitionId);
            IReadOnlyList<SkillDefinition> vents = runtime is not null
                ? KithResonanceEngine.GetHeroReserveVents(db, runtime)
                : [];
            if (vents.Count == 0)
            {
                continue;
            }

            SkillDefinition vent = vents[0];
            bool isThisQueued = hasQueued &&
                                queuedVent!.ActorSlotIndex == slot &&
                                string.Equals(queuedVent.SkillId, vent.Id, StringComparison.Ordinal);
            int cd = bh.SkillCooldowns.TryGetValue(vent.Id, out int rem) ? rem : 0;
            bool usable = bh.IsAlive && !bh.IsMerged && !bh.IsDragon && cd == 0 && effectiveAvail >= vent.StrainCost;

            string suffix = isThisQueued
                ? " [QUEUED ✓]"
                : (!bh.IsAlive
                    ? " [KO]"
                    : (cd > 0 ? $" [Cooldown {cd}t]" : (effectiveAvail < vent.StrainCost ? $" [Need {vent.StrainCost}%]" : string.Empty)));

            string label = $"{bh.DisplayName}: {vent.Name}  •  -{vent.StrainCost}% Strain{suffix}";
            string help = !string.IsNullOrWhiteSpace(vent.Description)
                ? $"Priority action before turn order: {vent.Description}"
                : $"Back-row priority vent (-{vent.StrainCost}% Strain).";

            string capturedHeroId = bh.DefinitionId;
            string capturedVentId = vent.Id;
            bool capturedIsQueued = isThisQueued;
            ConfigurePooledRow(
                label,
                isThisQueued ? UiThemeFactory.AntiqueGoldBright : UiThemeFactory.DraconicAzure,
                usable: usable || isThisQueued,
                help,
                onActivated: () =>
                {
                    if (capturedIsQueued)
                    {
                        ReserveVentClearChosen?.Invoke();
                    }
                    else
                    {
                        ReserveVentChosen?.Invoke(capturedHeroId, capturedVentId);
                    }
                },
                onFocused: () =>
                {
                    HelpTextChanged?.Invoke(help);
                    SpeculativeOrderPreviewChanged?.Invoke(null);
                });
        }

        if (hasQueued)
        {
            ConfigurePooledRow(
                "Clear Queued Reserve Vent (Refund Strain)",
                UiThemeFactory.StrainOverdrive,
                usable: true,
                "Cancel the queued Reserve Vent and refund its reserved Strain.",
                onActivated: () => ReserveVentClearChosen?.Invoke(),
                onFocused: () =>
                {
                    HelpTextChanged?.Invoke("Cancel the queued Reserve Vent and refund its reserved Strain.");
                    SpeculativeOrderPreviewChanged?.Invoke(null);
                });
        }

        if (_visibleRowCount == 0)
        {
            _emptyLabel.Text = "No Back-Row heroes with an available Reserve Vent.";
            _emptyLabel.Visible = true;
        }
    }

    private void ConfigurePooledRow(
        string text,
        Color accent,
        bool usable,
        string tooltip,
        Action onActivated,
        Action onFocused)
    {
        EnsurePoolCapacity(_visibleRowCount + 1);
        PooledActionEntry entry = _rowPool[_visibleRowCount];
        _visibleRowCount++;

        entry.OnActivated = onActivated;
        entry.OnFocused = onFocused;

        Button btn = entry.Button;
        btn.Text = text;
        btn.TooltipText = tooltip;
        btn.Disabled = !usable;
        btn.Visible = true;

        btn.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatCommandRowStyle(false, usable ? accent : UiThemeFactory.TextDisabled));
        btn.AddThemeStyleboxOverride("hover", UiThemeFactory.CreateCombatCommandRowStyle(true, accent));
        btn.AddThemeStyleboxOverride("focus", UiThemeFactory.CreateCombatCommandRowStyle(true, UiThemeFactory.AntiqueGoldBright));
        btn.AddThemeColorOverride("font_color", usable ? accent : UiThemeFactory.TextDisabled);
    }

    private void EnsurePoolCapacity(int required)
    {
        while (_rowPool.Count < required)
        {
            int idx = _rowPool.Count;
            var btn = new Button
            {
                Name = $"SubDrawerRow_{idx}",
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0.0f, 32.0f),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                FocusMode = FocusModeEnum.None,
                Visible = false
            };
            btn.AddThemeFontSizeOverride("font_size", UiThemeFactory.CombatBodyFontSize);

            var entry = new PooledActionEntry { Button = btn };
            btn.Pressed += () => entry.OnActivated?.Invoke();
            btn.FocusEntered += () => entry.OnFocused?.Invoke();
            btn.MouseEntered += () =>
            {
                if (_pointerHoverEnabled && btn.Visible && !btn.Disabled)
                {
                    entry.OnFocused?.Invoke();
                }
            };

            _listBox.AddChild(btn);
            _rowPool.Add(entry);
        }
    }

    private void ConfigureRowFocusNeighbors()
    {
        if (!IsInsideTree())
        {
            return;
        }

        var enabled = new List<Button>(_visibleRowCount);
        for (int i = 0; i < _visibleRowCount; i++)
        {
            Button btn = _rowPool[i].Button;
            if (btn.Visible && !btn.Disabled)
            {
                NodePath selfPath = btn.GetPath();
                btn.FocusNeighborLeft = selfPath;
                btn.FocusNeighborRight = selfPath;
                enabled.Add(btn);
            }
        }

        for (int i = 0; i < enabled.Count; i++)
        {
            Button cur = enabled[i];
            Button prev = enabled[(i - 1 + enabled.Count) % enabled.Count];
            Button next = enabled[(i + 1) % enabled.Count];
            cur.FocusNeighborTop = prev.GetPath();
            cur.FocusNeighborBottom = next.GetPath();
        }
    }

    private static void StyleTabButton(Button btn, bool active, Color accent)
    {
        btn.AddThemeStyleboxOverride("normal", UiThemeFactory.CreateCombatPillStyle(active ? accent : UiThemeFactory.AntiqueGoldMuted, bgAlpha: active ? 0.94f : 0.72f, padH: 8, padV: 3));
        btn.AddThemeStyleboxOverride("hover", UiThemeFactory.CreateCombatPillStyle(accent, bgAlpha: 0.96f, padH: 8, padV: 3));
        btn.AddThemeColorOverride("font_color", active ? accent.Lightened(0.20f) : UiThemeFactory.TextMuted);
    }
}
