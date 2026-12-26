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

    public void EnsureCollectionsNormalized()
    {
        HeroId ??= string.Empty;
        MentorHistory = MentorHistory is null
            ? []
            : MentorHistory.Where(s => s is not null).ToList();
        EquippedCodexSkillIds = EquippedCodexSkillIds is null
            ? []
            : EquippedCodexSkillIds.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
    }
}

/// <summary>
/// Persistent party composition, formation, shared Codex, Aspect unlocks, inventory, and equipment state.
/// </summary>
public sealed class PartyState
{
    public const int EmptySlot = -1;
    public const int SlotsPerRow = 3;

    [JsonPropertyName("heroes")]
    public List<HeroRuntimeState> Heroes { get; set; } = [];

    [JsonPropertyName("front_indices")]
    public int[] FrontIndices { get; set; } = [EmptySlot, EmptySlot, EmptySlot];

    [JsonPropertyName("back_indices")]
    public int[] BackIndices { get; set; } = [EmptySlot, EmptySlot, EmptySlot];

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

    public bool HasHero(string heroId) =>
        !string.IsNullOrWhiteSpace(heroId) && GetHero(heroId) is not null;

    public int GetHeroSlotIndex(string heroId)
    {
        if (string.IsNullOrWhiteSpace(heroId))
        {
            return EmptySlot;
        }

        int listIndex = -1;
        for (int i = 0; i < Heroes.Count; i++)
        {
            if (string.Equals(Heroes[i].HeroId, heroId, StringComparison.Ordinal))
            {
                listIndex = i;
                break;
            }
        }

        if (listIndex < 0)
        {
            return EmptySlot;
        }

        int frontLimit = FrontIndices is null ? 0 : Math.Min(SlotsPerRow, FrontIndices.Length);
        for (int s = 0; s < frontLimit; s++)
        {
            if (FrontIndices![s] == listIndex)
            {
                return s;
            }
        }

        int backLimit = BackIndices is null ? 0 : Math.Min(SlotsPerRow, BackIndices.Length);
        for (int b = 0; b < backLimit; b++)
        {
            if (BackIndices![b] == listIndex)
            {
                return b + SlotsPerRow;
            }
        }

        return EmptySlot;
    }

    /// <summary>
    /// Coalesces null collections after JSON deserialization, removes null/blank elements,
    /// normalizes each hero's inner collections, and enforces <see cref="StringComparer.Ordinal"/>
    /// across all party sets and dictionaries.
    /// </summary>
    public void EnsureCollectionsNormalized()
    {
        Heroes = Heroes is null
            ? []
            : Heroes.Where(h => h is not null).ToList();
        for (int i = 0; i < Heroes.Count; i++)
        {
            Heroes[i].EnsureCollectionsNormalized();
        }

        UnlockedAspectIds = NormalizeStringSet(UnlockedAspectIds);
        DiscoveredLoomRecipes = NormalizeStringSet(DiscoveredLoomRecipes);
        LearnedCodexSkillIds = NormalizeStringSet(LearnedCodexSkillIds);
        SkillInsightPips = NormalizeStringDictionary(SkillInsightPips);
        ScannedEnemyIds = NormalizeStringSet(ScannedEnemyIds);
        BestiaryKilledEnemyIds = NormalizeStringSet(BestiaryKilledEnemyIds);
        Inventory = NormalizeStringDictionary(Inventory);
        EquippedWeapons = NormalizeStringDictionary(EquippedWeapons);
        EquippedArmor = NormalizeStringDictionary(EquippedArmor);
        EquippedAccessories = NormalizeStringDictionary(EquippedAccessories);
    }

    private static HashSet<string> NormalizeStringSet(HashSet<string>? source)
    {
        var normalized = new HashSet<string>(StringComparer.Ordinal);
        if (source is not null)
        {
            foreach (string item in source)
            {
                if (!string.IsNullOrWhiteSpace(item))
                {
                    normalized.Add(item);
                }
            }
        }

        return normalized;
    }

    private static Dictionary<string, T> NormalizeStringDictionary<T>(Dictionary<string, T>? source)
    {
        var normalized = new Dictionary<string, T>(StringComparer.Ordinal);
        if (source is not null)
        {
            foreach (KeyValuePair<string, T> kvp in source)
            {
                if (!string.IsNullOrWhiteSpace(kvp.Key))
                {
                    normalized[kvp.Key] = kvp.Value;
                }
            }
        }

        return normalized;
    }

    /// <summary>
    /// Guarantees <see cref="FrontIndices"/> and <see cref="BackIndices"/> are strictly length 3,
    /// clamps out-of-range or duplicate entries to <see cref="EmptySlot"/> (-1), slots any unslotted
    /// recruited heroes into the first open Front (0..2) then Back (3..5) slot, and guarantees at least
    /// one occupied Front slot whenever <see cref="Heroes"/> is non-empty.
    /// </summary>
    public void EnsureSlotArraysNormalized()
    {
        EnsureCollectionsNormalized();

        int[] newFront = [EmptySlot, EmptySlot, EmptySlot];
        int[] newBack = [EmptySlot, EmptySlot, EmptySlot];
        var placed = new HashSet<int>();

        if (FrontIndices is not null)
        {
            int limit = Math.Min(SlotsPerRow, FrontIndices.Length);
            for (int s = 0; s < limit; s++)
            {
                int idx = FrontIndices[s];
                if (idx >= 0 && idx < Heroes.Count && placed.Add(idx))
                {
                    newFront[s] = idx;
                }
            }
        }

        if (BackIndices is not null)
        {
            int limit = Math.Min(SlotsPerRow, BackIndices.Length);
            for (int b = 0; b < limit; b++)
            {
                int idx = BackIndices[b];
                if (idx >= 0 && idx < Heroes.Count && placed.Add(idx))
                {
                    newBack[b] = idx;
                }
            }
        }

        FrontIndices = newFront;
        BackIndices = newBack;

        for (int i = 0; i < Heroes.Count; i++)
        {
            if (!placed.Contains(i))
            {
                int assignedSlot = AssignHeroToFirstOpenSlot(i);
                if (assignedSlot >= 0)
                {
                    placed.Add(i);
                }
            }
        }

        if (Heroes.Count > 0 &&
            FrontIndices[0] == EmptySlot &&
            FrontIndices[1] == EmptySlot &&
            FrontIndices[2] == EmptySlot)
        {
            for (int b = 0; b < SlotsPerRow; b++)
            {
                if (BackIndices[b] != EmptySlot)
                {
                    FrontIndices[0] = BackIndices[b];
                    BackIndices[b] = EmptySlot;
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Idempotently assigns <paramref name="partyListIndex"/> to the first vacant slot across
    /// Front (0..2) then Back (3..5), returning its final slot index or <see cref="EmptySlot"/> (-1).
    /// </summary>
    public int AssignHeroToFirstOpenSlot(int partyListIndex)
    {
        if (partyListIndex < 0 || partyListIndex >= Heroes.Count)
        {
            return EmptySlot;
        }

        if (FrontIndices is null || FrontIndices.Length != SlotsPerRow)
        {
            int[] resizedFront = [EmptySlot, EmptySlot, EmptySlot];
            if (FrontIndices is not null)
            {
                int copyLen = Math.Min(SlotsPerRow, FrontIndices.Length);
                for (int s = 0; s < copyLen; s++)
                {
                    int idx = FrontIndices[s];
                    resizedFront[s] = idx >= 0 && idx < Heroes.Count ? idx : EmptySlot;
                }
            }

            FrontIndices = resizedFront;
        }

        if (BackIndices is null || BackIndices.Length != SlotsPerRow)
        {
            int[] resizedBack = [EmptySlot, EmptySlot, EmptySlot];
            if (BackIndices is not null)
            {
                int copyLen = Math.Min(SlotsPerRow, BackIndices.Length);
                for (int b = 0; b < copyLen; b++)
                {
                    int idx = BackIndices[b];
                    resizedBack[b] = idx >= 0 && idx < Heroes.Count ? idx : EmptySlot;
                }
            }

            BackIndices = resizedBack;
        }

        for (int s = 0; s < SlotsPerRow; s++)
        {
            if (FrontIndices[s] == partyListIndex)
            {
                return s;
            }
        }

        for (int b = 0; b < SlotsPerRow; b++)
        {
            if (BackIndices[b] == partyListIndex)
            {
                return b + SlotsPerRow;
            }
        }

        for (int s = 0; s < SlotsPerRow; s++)
        {
            if (FrontIndices[s] < 0 || FrontIndices[s] >= Heroes.Count)
            {
                FrontIndices[s] = partyListIndex;
                return s;
            }
        }

        for (int b = 0; b < SlotsPerRow; b++)
        {
            if (BackIndices[b] < 0 || BackIndices[b] >= Heroes.Count)
            {
                BackIndices[b] = partyListIndex;
                return b + SlotsPerRow;
            }
        }

        return EmptySlot;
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
