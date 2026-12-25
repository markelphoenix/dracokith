using System.Text.Json.Serialization;

namespace Dracokith.Core.Models;

/// <summary>
/// Tracks how many level-ups a hero gained under a given mentor (or null for unapprenticed levels),
/// enabling exact Growth Recalibration (Respec) at <c>plot_respec_shrine</c> (§2.1).
/// </summary>
public sealed record MentorLevelSegment
{
    [JsonPropertyName("mentor_id")]
    public string? MentorId { get; init; }

    [JsonPropertyName("levels")]
    public int Levels { get; init; }
}

/// <summary>
/// Persistent out-of-combat runtime state for one of the 6 playable heroes.
/// </summary>
public sealed class HeroRuntimeState
{
    public const int MaxEquippedCodexSkills = 8;

    [JsonPropertyName("hero_id")]
    public string HeroId { get; set; } = string.Empty;

    [JsonPropertyName("level")]
    public int Level { get; set; } = 10;

    [JsonPropertyName("exp")]
    public int Exp { get; set; }

    [JsonPropertyName("current_hp")]
    public int CurrentHp { get; set; }

    [JsonPropertyName("current_ap")]
    public int CurrentAp { get; set; }

    /// <summary>
    /// KO Exhaustion trauma stacks [0..3] (-10% EffectiveMaxHP per stack; cleared at Town Inn / Haven Sanctuary Rest).
    /// </summary>
    [JsonPropertyName("exhaustion_stacks")]
    public int ExhaustionStacks { get; set; }

    /// <summary>
    /// Whether the hero currently suffers <c>status_drained</c> (-15% EffectiveMaxHP; cleared at Campfire / Inn).
    /// </summary>
    [JsonPropertyName("has_drained")]
    public bool HasDrained { get; set; }

    [JsonPropertyName("active_mentor_id")]
    public string? ActiveMentorId { get; set; }

    /// <summary>
    /// Ordered history of mentored level-ups summing to <c>Level - 1</c> (§2.1).
    /// </summary>
    [JsonPropertyName("mentor_history")]
    public List<MentorLevelSegment> MentorHistory { get; set; } = [];

    /// <summary>
    /// Active skills slotted from the open Party Skill Codex (up to 8 slots, zero singleton caps).
    /// </summary>
    [JsonPropertyName("equipped_codex_skill_ids")]
    public List<string> EquippedCodexSkillIds { get; set; } = [];
}

/// <summary>
/// Persistent party composition, formation, shared Codex, Aspect unlocks, inventory, and equipment state.
/// </summary>
public sealed class PartyState
{
    [JsonPropertyName("heroes")]
    public List<HeroRuntimeState> Heroes { get; set; } = [];

    [JsonPropertyName("front_indices")]
    public int[] FrontIndices { get; set; } = [0, 1, 2];

    [JsonPropertyName("back_indices")]
    public int[] BackIndices { get; set; } = [3, 4, 5];

    [JsonPropertyName("active_formation")]
    public FormationType ActiveFormation { get; set; } = FormationType.Standard;

    [JsonPropertyName("active_meal_id")]
    public string? ActiveMealId { get; set; }

    /// <summary>
    /// Per-delve Lingering Strain persisted across sequential dungeon encounters [0..95] (§5.1).
    /// </summary>
    [JsonPropertyName("delve_lingering_strain")]
    public int DelveLingeringStrain { get; set; }

    [JsonPropertyName("unlocked_aspect_ids")]
    public HashSet<string> UnlockedAspectIds { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Living Aspect Codex recipe keys (e.g. <c>"chassis_whelp|affinity_ember|catalyst_anchor"</c>).
    /// </summary>
    [JsonPropertyName("discovered_loom_recipes")]
    public HashSet<string> DiscoveredLoomRecipes { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("learned_codex_skill_ids")]
    public HashSet<string> LearnedCodexSkillIds { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Party-wide Guard-Observe / Weakness-Break Insight Pip progress by Azure Rune skill ID (§7.1).
    /// </summary>
    [JsonPropertyName("skill_insight_pips")]
    public Dictionary<string, int> SkillInsightPips { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("scanned_enemy_ids")]
    public HashSet<string> ScannedEnemyIds { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("bestiary_killed_enemy_ids")]
    public HashSet<string> BestiaryKilledEnemyIds { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("inventory")]
    public Dictionary<string, int> Inventory { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("equipped_weapons")]
    public Dictionary<string, string?> EquippedWeapons { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("equipped_armor")]
    public Dictionary<string, string?> EquippedArmor { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("equipped_accessories")]
    public Dictionary<string, string?> EquippedAccessories { get; set; } = new(StringComparer.Ordinal);

    public HeroRuntimeState? GetHero(string heroId)
    {
        for (int i = 0; i < Heroes.Count; i++)
        {
            if (string.Equals(Heroes[i].HeroId, heroId, StringComparison.Ordinal))
            {
                return Heroes[i];
            }
        }

        return null;
    }

    public int GetItemCount(string itemId) =>
        Inventory.TryGetValue(itemId, out int count) ? count : 0;

    public void AddItem(string itemId, int quantity = 1)
    {
        if (quantity <= 0 || string.IsNullOrWhiteSpace(itemId))
        {
            return;
        }

        Inventory[itemId] = GetItemCount(itemId) + quantity;
    }

    public bool TryConsumeItem(string itemId, int quantity = 1)
    {
        if (quantity <= 0)
        {
            return true;
        }

        int current = GetItemCount(itemId);
        if (current < quantity)
        {
            return false;
        }

        int next = current - quantity;
        if (next == 0)
        {
            Inventory.Remove(itemId);
        }
        else
        {
            Inventory[itemId] = next;
        }

        return true;
    }

    public string? GetWeaponId(string heroId) =>
        EquippedWeapons.TryGetValue(heroId, out string? id) ? id : null;

    public string? GetArmorId(string heroId) =>
        EquippedArmor.TryGetValue(heroId, out string? id) ? id : null;

    public string? GetAccessoryId(string heroId) =>
        EquippedAccessories.TryGetValue(heroId, out string? id) ? id : null;
}
