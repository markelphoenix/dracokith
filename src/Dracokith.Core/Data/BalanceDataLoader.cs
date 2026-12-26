using System.Text.Json;
using System.Text.Json.Serialization;
using Dracokith.Core.Models;

namespace Dracokith.Core.Data;

/// <summary>
/// Structured result returned by <see cref="BalanceDataLoader.Validate(BalanceDatabase)"/>.
/// </summary>
public sealed record BalanceValidationResult(bool IsValid, IReadOnlyList<string> Errors)
{
    public static BalanceValidationResult Valid { get; } = new(true, []);
}

/// <summary>
/// Non-throwing hot-reload result returned by <see cref="BalanceDataLoader.ReloadFromDirectory(string)"/>.
/// </summary>
public sealed record BalanceReloadResult(bool Success, BalanceDatabase? Database, IReadOnlyList<string> Errors)
{
    public static BalanceReloadResult Ok(BalanceDatabase database) => new(true, database, []);

    public static BalanceReloadResult Fail(IReadOnlyList<string> errors) => new(false, null, errors);
}

/// <summary>
/// Exception thrown by <see cref="BalanceDataLoader.LoadFromDirectory(string)"/> when JSON parsing
/// or cross-file schema validation fails.
/// </summary>
public sealed class BalanceDataLoadException : Exception
{
    public IReadOnlyList<string> Errors { get; }

    public BalanceDataLoadException(string message, IReadOnlyList<string> errors, Exception? innerException = null)
        : base(message, innerException)
    {
        Errors = errors;
    }
}

/// <summary>
/// Loads, indexes, validates, and safely hot-reloads all 8 canonical <c>data/*.json</c> tables.
/// </summary>
public static class BalanceDataLoader
{
    public const string HeroesFileName = "heroes.json";
    public const string SkillsFileName = "skills.json";
    public const string AspectsFileName = "aspects.json";
    public const string EnemiesFileName = "enemies.json";
    public const string MentorsFileName = "mentors.json";
    public const string ItemsAndCraftingFileName = "items_and_crafting.json";
    public const string HavenFileName = "haven.json";
    public const string WorldSliceFileName = "world_slice.json";

    private static readonly string[] ForbiddenCharterItemTokens =
    [
        "field_trap",
        "stealth_bait",
        "smoke_bomb",
        "skill_ink"
    ];

    /// <summary>
    /// Shared <see cref="JsonSerializerOptions"/> configured for canonical <c>snake_case</c>
    /// balance JSON and runtime save snapshot round-tripping.
    /// </summary>
    public static JsonSerializerOptions CreateJsonOptions(bool writeIndented = true)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            WriteIndented = writeIndented
        };

        options.Converters.Add(new StatusIdJsonConverter());
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false));
        return options;
    }

    private static readonly JsonSerializerOptions ReadOptions = CreateJsonOptions(writeIndented: false);

    /// <summary>
    /// Loads and validates all 8 JSON balance tables from <paramref name="dataDir"/>.
    /// Throws <see cref="BalanceDataLoadException"/> with structured diagnostics on failure.
    /// </summary>
    public static BalanceDatabase LoadFromDirectory(string dataDir)
    {
        BalanceReloadResult result = ReloadFromDirectory(dataDir);
        if (!result.Success || result.Database is null)
        {
            string summary = string.Join(Environment.NewLine, result.Errors.Select(e => $"  - {e}"));
            throw new BalanceDataLoadException(
                $"Failed to load balance database from '{dataDir}' ({result.Errors.Count} error(s)):{Environment.NewLine}{summary}",
                result.Errors);
        }

        return result.Database;
    }

    /// <summary>
    /// Safely loads and validates all 8 JSON balance tables from <paramref name="dataDir"/>
    /// without throwing, allowing live hot-reloading while keeping any previous valid database active on error.
    /// </summary>
    public static BalanceReloadResult ReloadFromDirectory(string dataDir)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(dataDir))
        {
            return BalanceReloadResult.Fail(["Data directory path cannot be null or empty."]);
        }

        if (!Directory.Exists(dataDir))
        {
            return BalanceReloadResult.Fail([$"Data directory does not exist: '{dataDir}'."]);
        }

        HeroesFile? heroesFile = TryDeserializeFile<HeroesFile>(dataDir, HeroesFileName, errors);
        SkillsFile? skillsFile = TryDeserializeFile<SkillsFile>(dataDir, SkillsFileName, errors);
        AspectsFile? aspectsFile = TryDeserializeFile<AspectsFile>(dataDir, AspectsFileName, errors);
        EnemiesFile? enemiesFile = TryDeserializeFile<EnemiesFile>(dataDir, EnemiesFileName, errors);
        MentorsFile? mentorsFile = TryDeserializeFile<MentorsFile>(dataDir, MentorsFileName, errors);
        ItemsAndCraftingFile? itemsFile = TryDeserializeFile<ItemsAndCraftingFile>(dataDir, ItemsAndCraftingFileName, errors);
        HavenFile? havenFile = TryDeserializeFile<HavenFile>(dataDir, HavenFileName, errors);
        WorldSliceFile? worldFile = TryDeserializeFile<WorldSliceFile>(dataDir, WorldSliceFileName, errors);

        if (errors.Count > 0 ||
            heroesFile is null ||
            skillsFile is null ||
            aspectsFile is null ||
            enemiesFile is null ||
            mentorsFile is null ||
            itemsFile is null ||
            havenFile is null ||
            worldFile is null)
        {
            return BalanceReloadResult.Fail(errors);
        }

        var db = new BalanceDatabase(
            Path.GetFullPath(dataDir),
            DateTimeOffset.UtcNow,
            heroesFile,
            skillsFile,
            aspectsFile,
            enemiesFile,
            mentorsFile,
            itemsFile,
            havenFile,
            worldFile);

        BalanceValidationResult validation = Validate(db);
        if (!validation.IsValid)
        {
            return BalanceReloadResult.Fail(validation.Errors);
        }

        return BalanceReloadResult.Ok(db);
    }

    /// <summary>
    /// Runs comprehensive structural, mathematical, charter-guardrail, and cross-file ID validation
    /// across all 8 loaded data tables.
    /// </summary>
    public static BalanceValidationResult Validate(BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(db);

        var errors = new List<string>();

        // 0. Duplicate ID errors captured during indexing
        errors.AddRange(db.DuplicateIdErrors);

        // 1. Schema versions
        ValidateSchemaVersion(HeroesFileName, db.HeroesFile.SchemaVersion, errors);
        ValidateSchemaVersion(SkillsFileName, db.SkillsFile.SchemaVersion, errors);
        ValidateSchemaVersion(AspectsFileName, db.AspectsFile.SchemaVersion, errors);
        ValidateSchemaVersion(EnemiesFileName, db.EnemiesFile.SchemaVersion, errors);
        ValidateSchemaVersion(MentorsFileName, db.MentorsFile.SchemaVersion, errors);
        ValidateSchemaVersion(ItemsAndCraftingFileName, db.ItemsAndCraftingFile.SchemaVersion, errors);
        ValidateSchemaVersion(HavenFileName, db.HavenFile.SchemaVersion, errors);
        ValidateSchemaVersion(WorldSliceFileName, db.WorldSliceFile.SchemaVersion, errors);

        // 2. Heroes validation
        if (db.Heroes.Count == 0)
        {
            errors.Add("heroes.json must define at least one hero.");
        }

        foreach (HeroDefinition hero in db.Heroes.Values)
        {
            ValidateHeroLv10Invariant(hero, errors);

            if (hero.BackRowCpRate < 0.12 - 1e-9 || hero.BackRowCpRate > 0.20 + 1e-9)
            {
                errors.Add($"heroes.json:{hero.Id} back_row_cp_rate ({hero.BackRowCpRate}) must be in [0.12, 0.20].");
            }

            if (hero.StartingSlot is < 0 or > 5)
            {
                errors.Add($"heroes.json:{hero.Id} starting_slot ({hero.StartingSlot}) must be in [0, 5].");
            }

            ValidateOptionalEquipmentRef($"heroes.json:{hero.Id}.default_equipment.weapon_id", hero.DefaultEquipment.WeaponId, db, errors);
            ValidateOptionalEquipmentRef($"heroes.json:{hero.Id}.default_equipment.armor_id", hero.DefaultEquipment.ArmorId, db, errors);
            ValidateOptionalEquipmentRef($"heroes.json:{hero.Id}.default_equipment.accessory_id", hero.DefaultEquipment.AccessoryId, db, errors);

            foreach (string skillId in hero.BaseSkillIds)
            {
                ValidateSkillRef($"heroes.json:{hero.Id}.base_skill_ids", skillId, db, errors);
            }

            ValidateOptionalSkillRef($"heroes.json:{hero.Id}.kith_art_id", hero.KithArtId, db, errors);
            ValidateOptionalSkillRef($"heroes.json:{hero.Id}.reserve_vent_id", hero.ReserveVentId, db, errors);
            ValidateOptionalSkillRef($"heroes.json:{hero.Id}.reserve_assist_id", hero.ReserveAssistId, db, errors);

            if (!string.IsNullOrWhiteSpace(hero.BondVignetteId) && !db.BondVignettes.ContainsKey(hero.BondVignetteId))
            {
                errors.Add($"heroes.json:{hero.Id}.bond_vignette_id references unknown vignette '{hero.BondVignetteId}'.");
            }

            foreach (string mealId in hero.FavoriteMealIds)
            {
                if (!db.Meals.ContainsKey(mealId))
                {
                    errors.Add($"heroes.json:{hero.Id}.favorite_meal_ids references unknown meal '{mealId}'.");
                }
            }
        }

        // 3. Skills & Combo Recipes validation
        if (db.Skills.Count == 0)
        {
            errors.Add("skills.json must define at least one skill.");
        }

        foreach (SkillDefinition skill in db.Skills.Values)
        {
            if (skill.HitCount < 0)
            {
                errors.Add($"skills.json:{skill.Id} has negative hit_count ({skill.HitCount}).");
            }

            foreach (StatusEffectSpec status in skill.StatusEffects)
            {
                if (!CanonicalStatusIds.All.Contains(status.StatusId))
                {
                    errors.Add($"skills.json:{skill.Id}.status_effects references unknown canonical status_id '{status.StatusId}'.");
                }
            }

            foreach (StatusEffectSpec status in skill.SelfStatusEffects)
            {
                if (!CanonicalStatusIds.All.Contains(status.StatusId))
                {
                    errors.Add($"skills.json:{skill.Id}.self_status_effects references unknown canonical status_id '{status.StatusId}'.");
                }
            }

            if (!string.IsNullOrWhiteSpace(skill.BroadcastOverrideStatusId) &&
                !CanonicalStatusIds.All.Contains(skill.BroadcastOverrideStatusId))
            {
                errors.Add($"skills.json:{skill.Id}.broadcast_override_status_id references unknown status '{skill.BroadcastOverrideStatusId}'.");
            }
        }

        foreach (ComboRecipeDefinition recipe in db.ComboRecipes.Values)
        {
            ValidateSkillRef($"skills.json:combo_recipes.{recipe.Id}.tier2_skill_id", recipe.Tier2SkillId, db, errors);
            ValidateSkillRef($"skills.json:combo_recipes.{recipe.Id}.tier3_skill_id", recipe.Tier3SkillId, db, errors);
            ValidateSkillRef($"skills.json:combo_recipes.{recipe.Id}.catastrophe_skill_id", recipe.CatastropheSkillId, db, errors);

            if (!db.Affinities.ContainsKey(recipe.CatastropheAffinity))
            {
                errors.Add($"skills.json:combo_recipes.{recipe.Id}.catastrophe_affinity references unknown affinity '{recipe.CatastropheAffinity}'.");
            }
        }

        foreach (FinisherRecipeDefinition finisher in db.FinisherRecipes.Values)
        {
            ValidateSkillRef($"skills.json:finisher_recipes.{finisher.Id}.closing_skill_id", finisher.ClosingSkillId, db, errors);
            ValidateSkillRef($"skills.json:finisher_recipes.{finisher.Id}.finisher_skill_id", finisher.FinisherSkillId, db, errors);
        }

        foreach (BuffBroadcastRuleDefinition rule in db.SkillsFile.BuffBroadcastRules)
        {
            if (!CanonicalStatusIds.All.Contains(rule.SourceStatusId))
            {
                errors.Add($"skills.json:buff_broadcast_rules references unknown source_status_id '{rule.SourceStatusId}'.");
            }

            if (!CanonicalStatusIds.All.Contains(rule.BroadcastStatusId))
            {
                errors.Add($"skills.json:buff_broadcast_rules references unknown broadcast_status_id '{rule.BroadcastStatusId}'.");
            }
        }

        // 4. Aspects validation
        for (int slots = 1; slots <= 3; slots++)
        {
            if (!db.ApCostBySlots.ContainsKey(slots))
            {
                errors.Add($"aspects.json:ap_cost_by_slots is missing required slot key '{slots}'.");
            }
        }

        foreach (ChassisDefinition chassis in db.Chassis.Values)
        {
            foreach (string skillId in chassis.SkillIds)
            {
                ValidateSkillRef($"aspects.json:chassis.{chassis.Id}.skill_ids", skillId, db, errors);
            }
        }

        foreach (AllyHybridDefinition hybrid in db.AllyHybrids.Values)
        {
            if (!db.Heroes.ContainsKey(hybrid.PartnerHeroId))
            {
                errors.Add($"aspects.json:ally_hybrids.{hybrid.Id}.partner_hero_id references unknown hero '{hybrid.PartnerHeroId}'.");
            }

            foreach (string skillId in hybrid.SkillIds)
            {
                ValidateSkillRef($"aspects.json:ally_hybrids.{hybrid.Id}.skill_ids", skillId, db, errors);
            }
        }

        foreach (AffinityDefinition affinity in db.Affinities.Values)
        {
            ValidateSkillRef($"aspects.json:affinities.{affinity.Id}.skill_id", affinity.SkillId, db, errors);
        }

        // 5. Enemies & Encounter Packs validation
        foreach (EnemyDefinition enemy in db.Enemies.Values)
        {
            foreach (string skillId in enemy.SkillIds)
            {
                ValidateSkillRef($"enemies.json:{enemy.Id}.skill_ids", skillId, db, errors);
            }

            foreach (string azureSkillId in enemy.AzureRuneSkillIds)
            {
                if (!db.Skills.TryGetValue(azureSkillId, out SkillDefinition? azureSkill))
                {
                    errors.Add($"enemies.json:{enemy.Id}.azure_rune_skill_ids references unknown skill '{azureSkillId}'.");
                }
                else if (!azureSkill.AzureRune)
                {
                    errors.Add($"enemies.json:{enemy.Id}.azure_rune_skill_ids references '{azureSkillId}', which does not have azure_rune=true in skills.json.");
                }
            }

            foreach (DropTableEntry drop in enemy.DropTable)
            {
                ValidateItemRef($"enemies.json:{enemy.Id}.drop_table", drop.ItemId, db, errors);
            }

            if (!string.IsNullOrWhiteSpace(enemy.SummonEnemyId) && !db.Enemies.ContainsKey(enemy.SummonEnemyId))
            {
                errors.Add($"enemies.json:{enemy.Id}.summon_enemy_id references unknown enemy '{enemy.SummonEnemyId}'.");
            }

            ValidateOptionalSkillRef($"enemies.json:{enemy.Id}.charge_skill_id", enemy.ChargeSkillId, db, errors);
        }

        foreach (EncounterPackDefinition pack in db.EncounterPacks.Values)
        {
            if (!db.Zones.ContainsKey(pack.ZoneId))
            {
                errors.Add($"enemies.json:encounter_packs.{pack.Id}.zone_id references unknown zone '{pack.ZoneId}'.");
            }

            if (pack.EnemyIds.Count == 0)
            {
                errors.Add($"enemies.json:encounter_packs.{pack.Id} must contain at least one enemy_id.");
            }

            foreach (string enemyId in pack.EnemyIds)
            {
                if (!db.Enemies.ContainsKey(enemyId))
                {
                    errors.Add($"enemies.json:encounter_packs.{pack.Id}.enemy_ids references unknown enemy '{enemyId}'.");
                }
            }
        }

        // 6. Mentors validation
        foreach (MentorDefinition mentor in db.Mentors.Values)
        {
            if (!db.Zones.ContainsKey(mentor.LocationZoneId))
            {
                errors.Add($"mentors.json:{mentor.Id}.location_zone_id references unknown zone '{mentor.LocationZoneId}'.");
            }

            if (!CanonicalCreedIds.All.Contains(mentor.CreedId))
            {
                errors.Add($"mentors.json:{mentor.Id}.creed_id '{mentor.CreedId}' is not a canonical creed_id.");
            }

            foreach (MentorFeatDefinition feat in mentor.Feats)
            {
                if (!CanonicalFeatMetrics.All.Contains(feat.Metric))
                {
                    errors.Add($"mentors.json:{mentor.Id}.feats.{feat.FeatId}.metric '{feat.Metric}' is not one of the 9 canonical feat metrics.");
                }

                ValidateSkillRef($"mentors.json:{mentor.Id}.feats.{feat.FeatId}.unlock_skill_id", feat.UnlockSkillId, db, errors);
            }
        }

        // 7. Items & Crafting validation (including Charter Anti-Pattern guardrails)
        foreach (string itemId in db.AllItemIds)
        {
            foreach (string forbidden in ForbiddenCharterItemTokens)
            {
                if (itemId.Contains(forbidden, StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add($"items_and_crafting.json contains charter-forbidden item ID '{itemId}' (matched '{forbidden}').");
                }
            }
        }

        foreach (MealDefinition meal in db.Meals.Values)
        {
            if (meal.IngredientIds.Count == 0)
            {
                errors.Add($"items_and_crafting.json:meals.{meal.Id} must have at least one ingredient.");
            }

            foreach (string ingredientId in meal.IngredientIds)
            {
                if (!db.Reagents.ContainsKey(ingredientId) && !db.FishSpecies.ContainsKey(ingredientId))
                {
                    errors.Add($"items_and_crafting.json:meals.{meal.Id}.ingredient_ids references unknown reagent/fish '{ingredientId}'.");
                }
            }

            foreach (string heroId in meal.FavoriteHeroIds)
            {
                if (!db.Heroes.ContainsKey(heroId))
                {
                    errors.Add($"items_and_crafting.json:meals.{meal.Id}.favorite_hero_ids references unknown hero '{heroId}'.");
                }
            }
        }

        foreach (EquipmentDefinition equip in db.Equipment.Values)
        {
            foreach (string heroId in equip.EquipByHeroIds)
            {
                if (!db.Heroes.ContainsKey(heroId))
                {
                    errors.Add($"items_and_crafting.json:equipment.{equip.Id}.equip_by_hero_ids references unknown hero '{heroId}'.");
                }
            }
        }

        foreach (FishingLureDefinition lure in db.FishingLures.Values)
        {
            if (!string.IsNullOrWhiteSpace(lure.BonusTargetSpeciesId) &&
                !db.FishSpecies.ContainsKey(lure.BonusTargetSpeciesId))
            {
                errors.Add($"items_and_crafting.json:fishing_lures.{lure.Id}.bonus_target_species_id references unknown species '{lure.BonusTargetSpeciesId}'.");
            }
        }

        foreach (BarterOfferDefinition offer in db.BarterOffers.Values)
        {
            ValidateItemRef($"items_and_crafting.json:barter_offers.{offer.Id}.item_id", offer.ItemId, db, errors);
        }

        foreach (StampCardRewardDefinition reward in db.StampCardRewards)
        {
            foreach (string rewardItemId in reward.RewardItemIds)
            {
                ValidateItemRef($"items_and_crafting.json:stamp_card_rewards({reward.StampsRequired})", rewardItemId, db, errors);
            }
        }

        // 8. Haven validation
        foreach (HavenPlotDefinition plot in db.HavenPlots.Values)
        {
            if (!db.HavenResidents.ContainsKey(plot.SpecialtyResidentId))
            {
                errors.Add($"haven.json:plots.{plot.Id}.specialty_resident_id references unknown resident '{plot.SpecialtyResidentId}'.");
            }

            foreach (string itemId in plot.Tier1StockIds)
            {
                ValidateItemRef($"haven.json:plots.{plot.Id}.tier1_stock_ids", itemId, db, errors);
            }

            foreach (string itemId in plot.Tier2StockIds)
            {
                ValidateItemRef($"haven.json:plots.{plot.Id}.tier2_stock_ids", itemId, db, errors);
            }
        }

        foreach (HavenResidentDefinition resident in db.HavenResidents.Values)
        {
            if (!db.HavenPlots.ContainsKey(resident.SpecialtyPlotId))
            {
                errors.Add($"haven.json:residents.{resident.Id}.specialty_plot_id references unknown plot '{resident.SpecialtyPlotId}'.");
            }

            if (!string.IsNullOrWhiteSpace(resident.DefaultPlotId) && !db.HavenPlots.ContainsKey(resident.DefaultPlotId))
            {
                errors.Add($"haven.json:residents.{resident.Id}.default_plot_id references unknown plot '{resident.DefaultPlotId}'.");
            }
        }

        foreach (ArenaChallengeDefinition challenge in db.ArenaChallenges.Values)
        {
            foreach (string packId in challenge.EncounterPackIds)
            {
                if (!db.EncounterPacks.ContainsKey(packId))
                {
                    errors.Add($"haven.json:arena_challenges.{challenge.Id}.encounter_pack_ids references unknown pack '{packId}'.");
                }
            }

            foreach (string itemId in challenge.RewardItemIds)
            {
                ValidateItemRef($"haven.json:arena_challenges.{challenge.Id}.reward_item_ids", itemId, db, errors);
            }
        }

        foreach (ForgeRecipeDefinition recipe in db.ForgeRecipes.Values)
        {
            ValidateItemRef($"haven.json:forge_recipes.{recipe.Id}.output_item_id", recipe.OutputItemId, db, errors);
            foreach (string ingredientId in recipe.IngredientIds)
            {
                ValidateItemRef($"haven.json:forge_recipes.{recipe.Id}.ingredient_ids", ingredientId, db, errors);
            }
        }

        if (db.PracticeGolemConfig is not null)
        {
            if (!db.Enemies.ContainsKey(db.PracticeGolemConfig.EnemyId))
            {
                errors.Add($"haven.json:practice_golem_config.enemy_id references unknown enemy '{db.PracticeGolemConfig.EnemyId}'.");
            }

            if (!db.EncounterPacks.ContainsKey(db.PracticeGolemConfig.EncounterPackId))
            {
                errors.Add($"haven.json:practice_golem_config.encounter_pack_id references unknown pack '{db.PracticeGolemConfig.EncounterPackId}'.");
            }
        }

        // 9. World Slice validation
        foreach (string requiredDifficultyId in CanonicalDifficultyIds.All)
        {
            if (!db.DifficultyPresets.ContainsKey(requiredDifficultyId))
            {
                errors.Add($"world_slice.json:difficulty_presets is missing required preset '{requiredDifficultyId}'.");
            }
        }

        foreach (ZoneDefinition zone in db.Zones.Values)
        {
            foreach (string connectedId in zone.ConnectedZoneIds)
            {
                if (!db.Zones.ContainsKey(connectedId))
                {
                    errors.Add($"world_slice.json:zones.{zone.Id}.connected_zone_ids references unknown zone '{connectedId}'.");
                }
            }

            foreach (string packId in zone.RoamingPackIds)
            {
                if (!db.EncounterPacks.ContainsKey(packId))
                {
                    errors.Add($"world_slice.json:zones.{zone.Id}.roaming_pack_ids references unknown pack '{packId}'.");
                }
            }
        }

        foreach (FieldObstacleDefinition obstacle in db.FieldObstacles.Values)
        {
            if (!db.Zones.ContainsKey(obstacle.ZoneId))
            {
                errors.Add($"world_slice.json:field_obstacles.{obstacle.Id}.zone_id references unknown zone '{obstacle.ZoneId}'.");
            }

            foreach (string verbId in obstacle.RequiredVerbIds)
            {
                if (!db.AllFieldVerbIds.Contains(verbId))
                {
                    errors.Add($"world_slice.json:field_obstacles.{obstacle.Id}.required_verb_ids references unknown field verb '{verbId}'.");
                }
            }

            foreach (string itemId in obstacle.RewardItemIds)
            {
                ValidateItemRef($"world_slice.json:field_obstacles.{obstacle.Id}.reward_item_ids", itemId, db, errors);
            }
        }

        foreach (ForageNodeDefinition node in db.ForageNodes.Values)
        {
            if (!db.Zones.ContainsKey(node.ZoneId))
            {
                errors.Add($"world_slice.json:forage_nodes.{node.Id}.zone_id references unknown zone '{node.ZoneId}'.");
            }

            if (!db.AllFieldVerbIds.Contains(node.RequiredVerbId))
            {
                errors.Add($"world_slice.json:forage_nodes.{node.Id}.required_verb_id references unknown field verb '{node.RequiredVerbId}'.");
            }

            if (!db.Reagents.ContainsKey(node.ReagentId))
            {
                errors.Add($"world_slice.json:forage_nodes.{node.Id}.reagent_id references unknown reagent '{node.ReagentId}'.");
            }
        }

        foreach (AspectShrineDefinition shrine in db.AspectShrines.Values)
        {
            if (!db.Zones.ContainsKey(shrine.ZoneId))
            {
                errors.Add($"world_slice.json:aspect_shrines.{shrine.Id}.zone_id references unknown zone '{shrine.ZoneId}'.");
            }

            if (!db.AllFieldVerbIds.Contains(shrine.RequiredVerbId))
            {
                errors.Add($"world_slice.json:aspect_shrines.{shrine.Id}.required_verb_id references unknown field verb '{shrine.RequiredVerbId}'.");
            }

            foreach (string aspectId in shrine.UnlockAspectIds)
            {
                if (!db.HasAspect(aspectId))
                {
                    errors.Add($"world_slice.json:aspect_shrines.{shrine.Id}.unlock_aspect_ids references unknown aspect '{aspectId}'.");
                }
            }
        }

        foreach (BondVignetteDefinition vignette in db.BondVignettes.Values)
        {
            if (!db.Heroes.ContainsKey(vignette.HeroId))
            {
                errors.Add($"world_slice.json:bond_vignettes.{vignette.Id}.hero_id references unknown hero '{vignette.HeroId}'.");
            }
        }

        foreach (MoralChoiceDefinition choice in db.MoralChoices.Values)
        {
            if (!db.Zones.ContainsKey(choice.ZoneId))
            {
                errors.Add($"world_slice.json:moral_choices.{choice.Id}.zone_id references unknown zone '{choice.ZoneId}'.");
            }

            foreach (MoralChoiceOptionDefinition option in choice.Options)
            {
                foreach (string heroId in option.AffirmingHeroIds)
                {
                    if (!db.Heroes.ContainsKey(heroId))
                    {
                        errors.Add($"world_slice.json:moral_choices.{choice.Id}.{option.Id}.affirming_hero_ids references unknown hero '{heroId}'.");
                    }
                }

                if (!string.IsNullOrWhiteSpace(option.RewardItemId))
                {
                    ValidateItemRef($"world_slice.json:moral_choices.{choice.Id}.{option.Id}.reward_item_id", option.RewardItemId, db, errors);
                }
            }
        }

        foreach (NgPlusVaultDefinition vault in db.NgPlusVaults.Values)
        {
            if (!db.Zones.ContainsKey(vault.ZoneId))
            {
                errors.Add($"world_slice.json:ng_plus_vaults.{vault.Id}.zone_id references unknown zone '{vault.ZoneId}'.");
            }

            if (!string.IsNullOrWhiteSpace(vault.RewardItemId))
            {
                ValidateItemRef($"world_slice.json:ng_plus_vaults.{vault.Id}.reward_item_id", vault.RewardItemId, db, errors);
            }
        }

        foreach (NpcDefinition npc in db.Npcs.Values)
        {
            if (!db.Zones.ContainsKey(npc.ZoneId))
            {
                errors.Add($"world_slice.json:npcs.{npc.Id}.zone_id references unknown zone '{npc.ZoneId}'.");
            }
        }

        foreach (CampfireBanterDefinition banter in db.CampfireBanter.Values)
        {
            foreach (string heroId in banter.ParticipantHeroIds)
            {
                if (!db.Heroes.ContainsKey(heroId))
                {
                    errors.Add($"world_slice.json:campfire_banter.{banter.Id}.participant_hero_ids references unknown hero '{heroId}'.");
                }
            }
        }

        foreach (StoryBeatDefinition beat in db.StoryBeats.Values)
        {
            if (beat.StageIndex < 0)
            {
                errors.Add($"world_slice.json:story_beats.{beat.Id}.stage_index must be >= 0 (got {beat.StageIndex}).");
            }

            if (string.IsNullOrWhiteSpace(beat.Title))
            {
                errors.Add($"world_slice.json:story_beats.{beat.Id}.title cannot be empty or whitespace.");
            }

            if (string.IsNullOrWhiteSpace(beat.ZoneId) || !db.Zones.ContainsKey(beat.ZoneId))
            {
                errors.Add($"world_slice.json:story_beats.{beat.Id}.zone_id references unknown zone '{beat.ZoneId}'.");
            }

            if (!string.IsNullOrWhiteSpace(beat.RecruitHeroId) && !db.Heroes.ContainsKey(beat.RecruitHeroId))
            {
                errors.Add($"world_slice.json:story_beats.{beat.Id}.recruit_hero_id references unknown hero '{beat.RecruitHeroId}'.");
            }

            if (beat.UnlocksFeatureFlags is null)
            {
                errors.Add($"world_slice.json:story_beats.{beat.Id}.unlocks_feature_flags cannot be null.");
            }
            else
            {
                foreach (string flag in beat.UnlocksFeatureFlags)
                {
                    if (string.IsNullOrWhiteSpace(flag) || !CanonicalFeatureFlags.All.Contains(flag))
                    {
                        errors.Add($"world_slice.json:story_beats.{beat.Id}.unlocks_feature_flags references unknown feature flag '{flag}'.");
                    }
                }
            }

            if (beat.UnlocksZoneIds is null)
            {
                errors.Add($"world_slice.json:story_beats.{beat.Id}.unlocks_zone_ids cannot be null.");
            }
            else
            {
                foreach (string zoneId in beat.UnlocksZoneIds)
                {
                    if (string.IsNullOrWhiteSpace(zoneId) || !db.Zones.ContainsKey(zoneId))
                    {
                        errors.Add($"world_slice.json:story_beats.{beat.Id}.unlocks_zone_ids references unknown zone '{zoneId}'.");
                    }
                }
            }

            if (beat.UnlocksAspectIds is null)
            {
                errors.Add($"world_slice.json:story_beats.{beat.Id}.unlocks_aspect_ids cannot be null.");
            }
            else
            {
                foreach (string aspectId in beat.UnlocksAspectIds)
                {
                    if (!db.HasAspect(aspectId))
                    {
                        errors.Add($"world_slice.json:story_beats.{beat.Id}.unlocks_aspect_ids references unknown aspect '{aspectId}'.");
                    }
                }
            }

            if (beat.UnlocksMentorIds is null)
            {
                errors.Add($"world_slice.json:story_beats.{beat.Id}.unlocks_mentor_ids cannot be null.");
            }
            else
            {
                foreach (string mentorId in beat.UnlocksMentorIds)
                {
                    if (string.IsNullOrWhiteSpace(mentorId) || !db.Mentors.ContainsKey(mentorId))
                    {
                        errors.Add($"world_slice.json:story_beats.{beat.Id}.unlocks_mentor_ids references unknown mentor '{mentorId}'.");
                    }
                }
            }

            if (beat.DialogueLines is null || beat.DialogueLines.Count == 0)
            {
                errors.Add($"world_slice.json:story_beats.{beat.Id}.dialogue_lines must contain at least one dialogue line.");
            }
            else
            {
                for (int i = 0; i < beat.DialogueLines.Count; i++)
                {
                    DialogueLine? line = beat.DialogueLines[i];
                    if (line is null || string.IsNullOrWhiteSpace(line.Text))
                    {
                        errors.Add($"world_slice.json:story_beats.{beat.Id}.dialogue_lines[{i}].text cannot be empty or whitespace.");
                    }
                }
            }

            if (beat.PrerequisiteBeatIds is null)
            {
                errors.Add($"world_slice.json:story_beats.{beat.Id}.prerequisite_beat_ids cannot be null.");
            }
            else
            {
                foreach (string prereqId in beat.PrerequisiteBeatIds)
                {
                    if (string.IsNullOrWhiteSpace(prereqId))
                    {
                        errors.Add($"world_slice.json:story_beats.{beat.Id}.prerequisite_beat_ids contains an empty or null story beat ID.");
                    }
                    else if (string.Equals(prereqId, beat.Id, StringComparison.Ordinal))
                    {
                        errors.Add($"world_slice.json:story_beats.{beat.Id}.prerequisite_beat_ids contains a self-referencing cycle '{prereqId}'.");
                    }
                    else if (!db.StoryBeats.ContainsKey(prereqId))
                    {
                        errors.Add($"world_slice.json:story_beats.{beat.Id}.prerequisite_beat_ids references unknown story beat '{prereqId}'.");
                    }
                }
            }

            ValidateStoryBeatTriggerTarget(
                $"world_slice.json:story_beats.{beat.Id}.trigger_target_id",
                beat.TriggerType,
                beat.TriggerTargetId,
                db,
                errors);

            if (beat.AlternateTriggerType is { } altType)
            {
                ValidateStoryBeatTriggerTarget(
                    $"world_slice.json:story_beats.{beat.Id}.alternate_trigger_target_id",
                    altType,
                    beat.AlternateTriggerTargetId,
                    db,
                    errors);
            }
        }

        ValidateStoryBeatPrerequisiteCycles(db, errors);

        return errors.Count == 0
            ? BalanceValidationResult.Valid
            : new BalanceValidationResult(false, errors);
    }

    private static T? TryDeserializeFile<T>(string dataDir, string fileName, List<string> errors)
        where T : class
    {
        string path = Path.Combine(dataDir, fileName);
        if (!File.Exists(path))
        {
            errors.Add($"Missing required data file: '{fileName}' (expected at '{path}').");
            return null;
        }

        try
        {
            string json = File.ReadAllText(path);
            T? parsed = JsonSerializer.Deserialize<T>(json, ReadOptions);
            if (parsed is null)
            {
                errors.Add($"File '{fileName}' deserialized to null.");
            }
            return parsed;
        }
        catch (JsonException ex)
        {
            errors.Add($"JSON syntax/schema error in '{fileName}' (line {ex.LineNumber}, byte {ex.BytePositionInLine}): {ex.Message}");
            return null;
        }
        catch (IOException ex)
        {
            errors.Add($"I/O error reading '{fileName}': {ex.Message}");
            return null;
        }
    }

    private static void ValidateSchemaVersion(string fileName, int version, List<string> errors)
    {
        if (version < 1)
        {
            errors.Add($"{fileName} has invalid schema_version ({version}); expected >= 1.");
        }
    }

    private static void ValidateHeroLv10Invariant(HeroDefinition hero, List<string> errors)
    {
        StatBlock expected = hero.BaseStatsLv1 + hero.GrowthPerLevel.Scale(9);
        if (expected != hero.SliceLv10Stats)
        {
            errors.Add(
                $"heroes.json:{hero.Id} violates Lv1 + 9*Growth == SliceLv10 invariant. " +
                $"Expected {expected}, got {hero.SliceLv10Stats}.");
        }
    }

    private static void ValidateSkillRef(string context, string skillId, BalanceDatabase db, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(skillId) || !db.Skills.ContainsKey(skillId))
        {
            errors.Add($"{context} references unknown skill '{skillId}'.");
        }
    }

    private static void ValidateOptionalSkillRef(string context, string? skillId, BalanceDatabase db, List<string> errors)
    {
        if (!string.IsNullOrWhiteSpace(skillId) && !db.Skills.ContainsKey(skillId))
        {
            errors.Add($"{context} references unknown skill '{skillId}'.");
        }
    }

    private static void ValidateOptionalEquipmentRef(string context, string? equipId, BalanceDatabase db, List<string> errors)
    {
        if (!string.IsNullOrWhiteSpace(equipId) && !db.Equipment.ContainsKey(equipId))
        {
            errors.Add($"{context} references unknown equipment '{equipId}'.");
        }
    }

    private static void ValidateItemRef(string context, string itemId, BalanceDatabase db, List<string> errors)
    {
        if (!db.HasItem(itemId))
        {
            errors.Add($"{context} references unknown item '{itemId}'.");
        }
    }

    private static void ValidateStoryBeatTriggerTarget(
        string context,
        StoryBeatTriggerType triggerType,
        string? targetId,
        BalanceDatabase db,
        List<string> errors)
    {
        switch (triggerType)
        {
            case StoryBeatTriggerType.OnZoneEnter:
                if (string.IsNullOrWhiteSpace(targetId) || !db.Zones.ContainsKey(targetId))
                {
                    errors.Add($"{context} (OnZoneEnter) references unknown zone '{targetId}'.");
                }
                break;
            case StoryBeatTriggerType.OnPackDefeated:
                if (string.IsNullOrWhiteSpace(targetId) || !db.EncounterPacks.ContainsKey(targetId))
                {
                    errors.Add($"{context} (OnPackDefeated) references unknown encounter pack '{targetId}'.");
                }
                break;
            case StoryBeatTriggerType.OnObstacleCleared:
                if (string.IsNullOrWhiteSpace(targetId) || !db.FieldObstacles.ContainsKey(targetId))
                {
                    errors.Add($"{context} (OnObstacleCleared) references unknown field obstacle '{targetId}'.");
                }
                break;
            case StoryBeatTriggerType.OnShrineLooted:
                if (string.IsNullOrWhiteSpace(targetId) || !db.AspectShrines.ContainsKey(targetId))
                {
                    errors.Add($"{context} (OnShrineLooted) references unknown aspect shrine '{targetId}'.");
                }
                break;
        }
    }

    private static void ValidateStoryBeatPrerequisiteCycles(BalanceDatabase db, List<string> errors)
    {
        // 0 = Unvisited, 1 = Visiting (on current DFS stack), 2 = Visited
        var color = new Dictionary<string, int>(StringComparer.Ordinal);
        var reportedCycles = new HashSet<string>(StringComparer.Ordinal);

        void Dfs(string beatId, List<string> stack)
        {
            color[beatId] = 1;
            stack.Add(beatId);

            if (db.StoryBeats.TryGetValue(beatId, out StoryBeatDefinition? beat) &&
                beat.PrerequisiteBeatIds is not null)
            {
                foreach (string prereqId in beat.PrerequisiteBeatIds)
                {
                    if (string.IsNullOrWhiteSpace(prereqId) ||
                        !db.StoryBeats.ContainsKey(prereqId) ||
                        string.Equals(prereqId, beatId, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    int nextColor = color.TryGetValue(prereqId, out int c) ? c : 0;
                    if (nextColor == 1)
                    {
                        int cycleStart = stack.IndexOf(prereqId);
                        string cyclePath = string.Join(" -> ", stack.Skip(cycleStart).Append(prereqId));
                        if (reportedCycles.Add(cyclePath))
                        {
                            errors.Add($"world_slice.json:story_beats contains prerequisite cycle: {cyclePath}.");
                        }
                    }
                    else if (nextColor == 0)
                    {
                        Dfs(prereqId, stack);
                    }
                }
            }

            stack.RemoveAt(stack.Count - 1);
            color[beatId] = 2;
        }

        foreach (string beatId in db.StoryBeats.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            if (!color.TryGetValue(beatId, out int c) || c == 0)
            {
                Dfs(beatId, []);
            }
        }
    }
}
