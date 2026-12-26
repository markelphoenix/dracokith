using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// Canonical 6-state progressive-disclosure Combat UI finite state machine (F10).
/// </summary>
public enum CombatUiState
{
    CommandRoot,
    CommandSubDrawer,
    TargetSelect,
    QuickInspect,
    Executing,
    BattleSummary
}

/// <summary>
/// Active sub-drawer mode while <see cref="CombatUiState.CommandSubDrawer"/> is active.
/// </summary>
public enum CombatSubDrawerMode
{
    None,
    Skills,
    Items,
    ReserveVent,
    Tactics
}

/// <summary>
/// Last active input device for live contextual glyph switching in <c>CombatHelpFooter</c> and focus hygiene.
/// </summary>
public enum InputDeviceMode
{
    KeyboardMouse,
    Gamepad
}

/// <summary>
/// Target selection grouping for <see cref="CombatUiState.TargetSelect"/>.
/// </summary>
public enum TargetSelectionGroup
{
    None,
    SingleEnemy,
    AllEnemies,
    SingleAlly,
    FrontAllies,
    AllAllies,
    Self
}

/// <summary>
/// Combat-specific Godot <see cref="InputMap"/> action names configured in <c>godot/project.godot</c> (M3).
/// </summary>
public static class CombatInputActions
{
    public const string Tactics = "combat_tactics";
    public const string Vent = "combat_vent";
    public const string Inspect = "combat_inspect";
    public const string Charge = "combat_charge";
    public const string Log = "combat_log";
    public const string SwapPrev = "combat_swap_prev";
    public const string SwapNext = "combat_swap_next";
}

/// <summary>
/// Allocation-free 2D viewport projection snapshot of a 3D <see cref="CombatBillboardActor3D"/>.
/// </summary>
public readonly record struct ActorScreenProjection(
    bool IsValid,
    Vector2 Center,
    Vector2 Head,
    Vector2 Feet,
    Rect2 ScreenBounds);

/// <summary>
/// Pure ViewModel snapshot computing all Stage 0–5 progressive-disclosure gates,
/// dynamic Reserve Vent cost thresholds, and live party/enemy rosters without touching Godot nodes.
/// </summary>
internal sealed class CombatHudViewModel
{
    public readonly List<int> LivingFrontSlots = new(3);
    public readonly List<int> OccupiedBackSlots = new(3);
    public readonly List<int> LivingBackSlots = new(3);
    public readonly List<int> LivingEnemyIndices = new(6);

    public int ActiveFrontSlot { get; private set; } = -1;
    public CombatantState? ActiveHero { get; private set; }
    public int BackRowLivingCount { get; private set; }
    public int MinAvailableVentCost { get; private set; } = int.MaxValue;
    public bool CanUseReserveVents { get; private set; }
    public bool ShowBackRow { get; private set; }
    public bool ShowStrainPill { get; private set; }
    public bool ShowReserveVentPill { get; private set; }
    public bool HasEligibleUnqueuedReserveVent { get; private set; }
    public bool ShowDragonCommand { get; private set; }
    public bool ShowHeroSkills { get; private set; }
    public bool ShowScanInspect { get; private set; }
    public bool ShowElementalCombos { get; private set; }
    public bool ShowFormations { get; private set; }
    public bool ShowKithTab { get; private set; }
    public bool SuppressResonanceSparkStrainBadge { get; private set; }
    public bool IsGolemFight { get; private set; }
    public bool IsBossFight { get; private set; }
    public bool AutoExecuteEnabled { get; set; } = true;
    public bool IsChargeActive { get; set; }
    public InputDeviceMode DeviceMode { get; set; } = InputDeviceMode.KeyboardMouse;

    public void Update(
        CombatState combat,
        GameState game,
        BalanceDatabase db,
        int selectedFrontSlot)
    {
        LivingFrontSlots.Clear();
        OccupiedBackSlots.Clear();
        LivingBackSlots.Clear();
        LivingEnemyIndices.Clear();

        for (int s = 0; s < 3; s++)
        {
            CombatantState? fh = FormationRules.GetHeroAtSlot(combat, s);
            if (fh is not null && fh.IsAlive && !fh.IsMerged)
            {
                LivingFrontSlots.Add(s);
            }
        }

        MinAvailableVentCost = int.MaxValue;
        for (int s = 3; s <= 5; s++)
        {
            CombatantState? bh = FormationRules.GetHeroAtSlot(combat, s);
            if (bh is null)
            {
                continue;
            }

            OccupiedBackSlots.Add(s);
            if (!bh.IsAlive || bh.IsMerged || bh.IsDragon)
            {
                continue;
            }

            LivingBackSlots.Add(s);

            if (!db.Heroes.TryGetValue(bh.DefinitionId, out HeroDefinition? heroDef) ||
                string.IsNullOrWhiteSpace(heroDef.ReserveVentId) ||
                !db.Skills.TryGetValue(heroDef.ReserveVentId, out SkillDefinition? vent) ||
                vent.Category != SkillCategory.ReserveVent)
            {
                continue;
            }

            if (bh.SkillCooldowns.TryGetValue(vent.Id, out int cd) && cd > 0)
            {
                continue;
            }

            if (vent.StrainCost < MinAvailableVentCost)
            {
                MinAvailableVentCost = vent.StrainCost;
            }
        }

        BackRowLivingCount = LivingBackSlots.Count;

        for (int i = 0; i < combat.Enemies.Count; i++)
        {
            if (combat.Enemies[i].IsAlive)
            {
                LivingEnemyIndices.Add(i);
            }
        }

        ActiveFrontSlot = selectedFrontSlot;
        ActiveHero = (selectedFrontSlot >= 0 && selectedFrontSlot <= 2)
            ? FormationRules.GetHeroAtSlot(combat, selectedFrontSlot)
            : null;
        if (ActiveHero is null || !ActiveHero.IsAlive || ActiveHero.IsMerged)
        {
            if (LivingFrontSlots.Count > 0)
            {
                ActiveFrontSlot = LivingFrontSlots[0];
                ActiveHero = FormationRules.GetHeroAtSlot(combat, ActiveFrontSlot);
            }
            else
            {
                ActiveFrontSlot = -1;
                ActiveHero = null;
            }
        }

        bool hasDragonLoom = game.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom);
        bool hasKithResonance = game.Progression.HasFeature(CanonicalFeatureFlags.KithResonance);
        bool hasReserveLanes = game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes);
        bool hasFormations = game.Progression.HasFeature(CanonicalFeatureFlags.Formations);
        bool hasScanCodex = game.Progression.HasFeature(CanonicalFeatureFlags.ScanCodex);
        bool hasHeroSkills = game.Progression.HasFeature(CanonicalFeatureFlags.HeroSkills);

        ShowHeroSkills = hasHeroSkills;
        ShowScanInspect = hasScanCodex;
        ShowElementalCombos = combat.IsElementalCombosAllowed;
        ShowStrainPill = hasDragonLoom || combat.ActiveStrain > 0;
        ShowBackRow = combat.Heroes.Count >= 4 && combat.IsReserveLanesAllowed;
        ShowFormations = hasFormations && combat.Heroes.Count >= 2;
        SuppressResonanceSparkStrainBadge = !hasDragonLoom && !hasKithResonance;

        CanUseReserveVents = BackRowLivingCount >= 1 && hasReserveLanes && hasKithResonance;
        bool canAffordAnyVent = MinAvailableVentCost < int.MaxValue && combat.AvailableStrain >= MinAvailableVentCost;
        ShowReserveVentPill = CanUseReserveVents && (combat.QueuedReserveVent is not null || canAffordAnyVent);
        HasEligibleUnqueuedReserveVent = CanUseReserveVents && combat.QueuedReserveVent is null && canAffordAnyVent;

        ShowDragonCommand = ActiveHero is not null &&
                            string.Equals(ActiveHero.DefinitionId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal) &&
                            hasDragonLoom;

        bool activeHasCompanionKith = false;
        if (ActiveHero is not null &&
            !ActiveHero.IsDragon &&
            hasKithResonance &&
            game.Party.GetHero(ActiveHero.DefinitionId) is HeroRuntimeState activeRuntime)
        {
            activeHasCompanionKith = KithResonanceEngine.GetHeroKithArts(db, activeRuntime).Count > 0;
        }
        ShowKithTab = activeHasCompanionKith;

        IsGolemFight = string.Equals(combat.EncounterPackId, "pack_haven_golem", StringComparison.Ordinal) ||
                       combat.Enemies.Any(e => e.BossArchetype == BossArchetype.PracticeGolem);
        IsBossFight = db.EncounterPacks.TryGetValue(combat.EncounterPackId, out EncounterPackDefinition? pack) &&
                      pack.IsBossEncounter;
    }

    public static int ComputeDynamicMinVentCost(CombatState combat, BalanceDatabase db)
    {
        int minCost = int.MaxValue;
        for (int s = 3; s <= 5; s++)
        {
            CombatantState? bh = FormationRules.GetHeroAtSlot(combat, s);
            if (bh is null || !bh.IsAlive || bh.IsMerged || bh.IsDragon)
            {
                continue;
            }

            if (!db.Heroes.TryGetValue(bh.DefinitionId, out HeroDefinition? heroDef) ||
                string.IsNullOrWhiteSpace(heroDef.ReserveVentId) ||
                !db.Skills.TryGetValue(heroDef.ReserveVentId, out SkillDefinition? vent) ||
                vent.Category != SkillCategory.ReserveVent)
            {
                continue;
            }

            if (bh.SkillCooldowns.TryGetValue(vent.Id, out int cd) && cd > 0)
            {
                continue;
            }

            if (vent.StrainCost < minCost)
            {
                minCost = vent.StrainCost;
            }
        }

        return minCost;
    }
}
