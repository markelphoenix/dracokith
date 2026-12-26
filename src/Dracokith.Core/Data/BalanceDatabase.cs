using Dracokith.Core.Models;

namespace Dracokith.Core.Data;

/// <summary>
/// Immutable, ID-indexed in-memory balance database loaded from all 8 <c>data/*.json</c> files.
/// Pure .NET 10 with zero Godot dependency.
/// </summary>
public sealed class BalanceDatabase
{
    private readonly HashSet<string> _allItemIds;
    private readonly HashSet<string> _allAspectIds;
    private readonly HashSet<string> _allFieldVerbIds;

    public BalanceDatabase(
        string sourceDirectory,
        DateTimeOffset loadedAtUtc,
        HeroesFile heroesFile,
        SkillsFile skillsFile,
        AspectsFile aspectsFile,
        EnemiesFile enemiesFile,
        MentorsFile mentorsFile,
        ItemsAndCraftingFile itemsAndCraftingFile,
        HavenFile havenFile,
        WorldSliceFile worldSliceFile)
    {
        SourceDirectory = sourceDirectory;
        LoadedAtUtc = loadedAtUtc;

        HeroesFile = heroesFile;
        SkillsFile = skillsFile;
        AspectsFile = aspectsFile;
        EnemiesFile = enemiesFile;
        MentorsFile = mentorsFile;
        ItemsAndCraftingFile = itemsAndCraftingFile;
        HavenFile = havenFile;
        WorldSliceFile = worldSliceFile;

        var duplicateErrors = new List<string>();

        Heroes = IndexById(heroesFile.Heroes, h => h.Id, "heroes.json:heroes", duplicateErrors);
        Skills = IndexById(skillsFile.Skills, s => s.Id, "skills.json:skills", duplicateErrors);
        ComboRecipes = IndexById(skillsFile.ComboRecipes, c => c.Id, "skills.json:combo_recipes", duplicateErrors);
        FinisherRecipes = IndexById(skillsFile.FinisherRecipes, f => f.Id, "skills.json:finisher_recipes", duplicateErrors);

        Chassis = IndexById(aspectsFile.Chassis, c => c.Id, "aspects.json:chassis", duplicateErrors);
        AllyHybrids = IndexById(aspectsFile.AllyHybrids, h => h.Id, "aspects.json:ally_hybrids", duplicateErrors);
        AllyHybridsByPartnerHeroId = IndexById(aspectsFile.AllyHybrids, h => h.PartnerHeroId, "aspects.json:ally_hybrids.partner_hero_id", duplicateErrors);
        Affinities = IndexById(aspectsFile.Affinities, a => a.Id, "aspects.json:affinities", duplicateErrors);
        Catalysts = IndexById(aspectsFile.Catalysts, c => c.Id, "aspects.json:catalysts", duplicateErrors);

        var apCosts = new Dictionary<int, AspectApCostRule>();
        foreach (var kvp in aspectsFile.ApCostBySlots)
        {
            if (int.TryParse(kvp.Key, out int slots))
            {
                apCosts[slots] = kvp.Value;
            }
            else
            {
                duplicateErrors.Add($"aspects.json:ap_cost_by_slots contains non-integer slot key '{kvp.Key}'.");
            }
        }
        ApCostBySlots = apCosts;
        StrainRules = aspectsFile.StrainRules;

        Enemies = IndexById(enemiesFile.Enemies, e => e.Id, "enemies.json:enemies", duplicateErrors);
        EncounterPacks = IndexById(enemiesFile.EncounterPacks, p => p.Id, "enemies.json:encounter_packs", duplicateErrors);

        Mentors = IndexById(mentorsFile.Mentors, m => m.Id, "mentors.json:mentors", duplicateErrors);
        MentorFeats = IndexById(
            mentorsFile.Mentors.SelectMany(m => m.Feats),
            f => f.FeatId,
            "mentors.json:feats",
            duplicateErrors);
        RespecGoldCost = mentorsFile.RespecGoldCost;

        Equipment = IndexById(itemsAndCraftingFile.Equipment, e => e.Id, "items_and_crafting.json:equipment", duplicateErrors);
        Consumables = IndexById(itemsAndCraftingFile.Consumables, c => c.Id, "items_and_crafting.json:consumables", duplicateErrors);
        Reagents = IndexById(itemsAndCraftingFile.Reagents, r => r.Id, "items_and_crafting.json:reagents", duplicateErrors);
        Meals = IndexById(itemsAndCraftingFile.Meals, m => m.Id, "items_and_crafting.json:meals", duplicateErrors);
        FishingRods = IndexById(itemsAndCraftingFile.FishingRods, r => r.Id, "items_and_crafting.json:fishing_rods", duplicateErrors);
        FishingLures = IndexById(itemsAndCraftingFile.FishingLures, l => l.Id, "items_and_crafting.json:fishing_lures", duplicateErrors);
        FishSpecies = IndexById(itemsAndCraftingFile.FishSpecies, f => f.Id, "items_and_crafting.json:fish_species", duplicateErrors);
        BarterOffers = IndexById(itemsAndCraftingFile.BarterOffers, b => b.Id, "items_and_crafting.json:barter_offers", duplicateErrors);
        StampCardRewards = itemsAndCraftingFile.StampCardRewards;

        HavenPlots = IndexById(havenFile.Plots, p => p.Id, "haven.json:plots", duplicateErrors);
        HavenResidents = IndexById(havenFile.Residents, r => r.Id, "haven.json:residents", duplicateErrors);
        ArenaChallenges = IndexById(havenFile.ArenaChallenges, c => c.Id, "haven.json:arena_challenges", duplicateErrors);
        ForgeRecipes = IndexById(havenFile.ForgeRecipes, r => r.Id, "haven.json:forge_recipes", duplicateErrors);
        PracticeGolemConfig = havenFile.PracticeGolemConfig;

        DifficultyPresets = IndexById(worldSliceFile.DifficultyPresets, d => d.Id, "world_slice.json:difficulty_presets", duplicateErrors);
        Zones = IndexById(worldSliceFile.Zones, z => z.Id, "world_slice.json:zones", duplicateErrors);
        FieldObstacles = IndexById(worldSliceFile.FieldObstacles, o => o.Id, "world_slice.json:field_obstacles", duplicateErrors);
        ForageNodes = IndexById(worldSliceFile.ForageNodes, f => f.Id, "world_slice.json:forage_nodes", duplicateErrors);
        AspectShrines = IndexById(worldSliceFile.AspectShrines, s => s.Id, "world_slice.json:aspect_shrines", duplicateErrors);
        BondVignettes = IndexById(worldSliceFile.BondVignettes, v => v.Id, "world_slice.json:bond_vignettes", duplicateErrors);
        MoralChoices = IndexById(worldSliceFile.MoralChoices, c => c.Id, "world_slice.json:moral_choices", duplicateErrors);
        NgPlusVaults = IndexById(worldSliceFile.NgPlusVaults, v => v.Id, "world_slice.json:ng_plus_vaults", duplicateErrors);
        CampfireBanter = IndexById(worldSliceFile.CampfireBanter, b => b.Id, "world_slice.json:campfire_banter", duplicateErrors);
        Npcs = IndexById(worldSliceFile.Npcs, n => n.Id, "world_slice.json:npcs", duplicateErrors);
        IReadOnlyList<StoryBeatDefinition> storyBeats = worldSliceFile.StoryBeats ?? [];
        if (worldSliceFile.StoryBeats is null)
        {
            duplicateErrors.Add("world_slice.json:story_beats cannot be null.");
        }

        StoryBeats = IndexById(storyBeats, b => b.Id, "world_slice.json:story_beats", duplicateErrors);
        OrderedStoryBeats = StoryBeats.Values
            .OrderBy(b => b.StageIndex)
            .ThenBy(b => b.Id, StringComparer.Ordinal)
            .ToList();

        DuplicateIdErrors = duplicateErrors;

        _allItemIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in Equipment.Keys) _allItemIds.Add(id);
        foreach (string id in Consumables.Keys) _allItemIds.Add(id);
        foreach (string id in Reagents.Keys) _allItemIds.Add(id);
        foreach (string id in FishingRods.Keys) _allItemIds.Add(id);
        foreach (string id in FishingLures.Keys) _allItemIds.Add(id);
        foreach (string id in FishSpecies.Keys) _allItemIds.Add(id);

        _allAspectIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in Chassis.Keys) _allAspectIds.Add(id);
        foreach (string id in Affinities.Keys) _allAspectIds.Add(id);
        foreach (string id in Catalysts.Keys) _allAspectIds.Add(id);

        _allFieldVerbIds = new HashSet<string>(CanonicalFieldVerbIds.All, StringComparer.Ordinal);
        foreach (HeroDefinition hero in Heroes.Values)
        {
            if (!string.IsNullOrWhiteSpace(hero.FieldVerbId))
            {
                _allFieldVerbIds.Add(hero.FieldVerbId);
            }
        }
    }

    public string SourceDirectory { get; }
    public DateTimeOffset LoadedAtUtc { get; }
    public IReadOnlyList<string> DuplicateIdErrors { get; }

    public HeroesFile HeroesFile { get; }
    public SkillsFile SkillsFile { get; }
    public AspectsFile AspectsFile { get; }
    public EnemiesFile EnemiesFile { get; }
    public MentorsFile MentorsFile { get; }
    public ItemsAndCraftingFile ItemsAndCraftingFile { get; }
    public HavenFile HavenFile { get; }
    public WorldSliceFile WorldSliceFile { get; }

    public IReadOnlyDictionary<string, HeroDefinition> Heroes { get; }
    public IReadOnlyDictionary<string, SkillDefinition> Skills { get; }
    public IReadOnlyDictionary<string, ComboRecipeDefinition> ComboRecipes { get; }
    public IReadOnlyDictionary<string, FinisherRecipeDefinition> FinisherRecipes { get; }

    public IReadOnlyDictionary<string, ChassisDefinition> Chassis { get; }
    public IReadOnlyDictionary<string, AllyHybridDefinition> AllyHybrids { get; }
    public IReadOnlyDictionary<string, AllyHybridDefinition> AllyHybridsByPartnerHeroId { get; }
    public IReadOnlyDictionary<string, AffinityDefinition> Affinities { get; }
    public IReadOnlyDictionary<string, CatalystDefinition> Catalysts { get; }
    public IReadOnlyDictionary<int, AspectApCostRule> ApCostBySlots { get; }
    public StrainRulesDefinition StrainRules { get; }

    public IReadOnlyDictionary<string, EnemyDefinition> Enemies { get; }
    public IReadOnlyDictionary<string, EncounterPackDefinition> EncounterPacks { get; }

    public IReadOnlyDictionary<string, MentorDefinition> Mentors { get; }
    public IReadOnlyDictionary<string, MentorFeatDefinition> MentorFeats { get; }
    public int RespecGoldCost { get; }

    public IReadOnlyDictionary<string, EquipmentDefinition> Equipment { get; }
    public IReadOnlyDictionary<string, ConsumableDefinition> Consumables { get; }
    public IReadOnlyDictionary<string, ReagentDefinition> Reagents { get; }
    public IReadOnlyDictionary<string, MealDefinition> Meals { get; }
    public IReadOnlyDictionary<string, FishingRodDefinition> FishingRods { get; }
    public IReadOnlyDictionary<string, FishingLureDefinition> FishingLures { get; }
    public IReadOnlyDictionary<string, FishSpeciesDefinition> FishSpecies { get; }
    public IReadOnlyDictionary<string, BarterOfferDefinition> BarterOffers { get; }
    public IReadOnlyList<StampCardRewardDefinition> StampCardRewards { get; }

    public IReadOnlyDictionary<string, HavenPlotDefinition> HavenPlots { get; }
    public IReadOnlyDictionary<string, HavenResidentDefinition> HavenResidents { get; }
    public IReadOnlyDictionary<string, ArenaChallengeDefinition> ArenaChallenges { get; }
    public IReadOnlyDictionary<string, ForgeRecipeDefinition> ForgeRecipes { get; }
    public PracticeGolemConfigDefinition? PracticeGolemConfig { get; }

    public IReadOnlyDictionary<string, DifficultyPresetDefinition> DifficultyPresets { get; }
    public IReadOnlyDictionary<string, ZoneDefinition> Zones { get; }
    public IReadOnlyDictionary<string, FieldObstacleDefinition> FieldObstacles { get; }
    public IReadOnlyDictionary<string, ForageNodeDefinition> ForageNodes { get; }
    public IReadOnlyDictionary<string, AspectShrineDefinition> AspectShrines { get; }
    public IReadOnlyDictionary<string, BondVignetteDefinition> BondVignettes { get; }
    public IReadOnlyDictionary<string, MoralChoiceDefinition> MoralChoices { get; }
    public IReadOnlyDictionary<string, NgPlusVaultDefinition> NgPlusVaults { get; }
    public IReadOnlyDictionary<string, CampfireBanterDefinition> CampfireBanter { get; }
    public IReadOnlyDictionary<string, NpcDefinition> Npcs { get; }
    public IReadOnlyDictionary<string, StoryBeatDefinition> StoryBeats { get; }
    public IReadOnlyList<StoryBeatDefinition> OrderedStoryBeats { get; }

    public IReadOnlySet<string> AllItemIds => _allItemIds;
    public IReadOnlySet<string> AllAspectIds => _allAspectIds;
    public IReadOnlySet<string> AllFieldVerbIds => _allFieldVerbIds;

    public bool HasItem(string? itemId) => !string.IsNullOrWhiteSpace(itemId) && _allItemIds.Contains(itemId);

    public bool HasAspect(string? aspectId) => !string.IsNullOrWhiteSpace(aspectId) && _allAspectIds.Contains(aspectId);

    public DifficultyPresetDefinition GetDifficultyPreset(DifficultyPreset preset)
    {
        string id = CanonicalDifficultyIds.ToId(preset);
        if (DifficultyPresets.TryGetValue(id, out DifficultyPresetDefinition? def))
        {
            return def;
        }

        throw new KeyNotFoundException($"Difficulty preset '{id}' was not found in BalanceDatabase.");
    }

    public AspectApCostRule GetApCostRule(int slotCount)
    {
        int clamped = Math.Clamp(slotCount, 1, 3);
        if (ApCostBySlots.TryGetValue(clamped, out AspectApCostRule? rule))
        {
            return rule;
        }

        throw new KeyNotFoundException($"Aspect AP cost rule for slot count {clamped} was not found in BalanceDatabase.");
    }

    private static IReadOnlyDictionary<string, T> IndexById<T>(
        IEnumerable<T>? items,
        Func<T, string> keySelector,
        string sourceLabel,
        List<string> errors)
    {
        var map = new Dictionary<string, T>(StringComparer.Ordinal);
        if (items is null)
        {
            return map;
        }

        foreach (T item in items)
        {
            if (item is null)
            {
                errors.Add($"{sourceLabel} contains a null entry.");
                continue;
            }

            string id = keySelector(item);
            if (string.IsNullOrWhiteSpace(id))
            {
                errors.Add($"{sourceLabel} contains an entry with an empty or whitespace ID.");
                continue;
            }

            if (!map.TryAdd(id, item))
            {
                errors.Add($"{sourceLabel} contains duplicate ID '{id}'.");
            }
        }

        return map;
    }
}
