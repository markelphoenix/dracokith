using System.Text.Json.Serialization;

namespace Dracokith.Core.Models;

/// <summary>
/// Root schema for <c>data/world_slice.json</c> (§10.8).
/// </summary>
public sealed record WorldSliceFile
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("region_id")]
    public string RegionId { get; init; } = string.Empty;

    [JsonPropertyName("difficulty_presets")]
    public IReadOnlyList<DifficultyPresetDefinition> DifficultyPresets { get; init; } = [];

    [JsonPropertyName("zones")]
    public IReadOnlyList<ZoneDefinition> Zones { get; init; } = [];

    [JsonPropertyName("field_obstacles")]
    public IReadOnlyList<FieldObstacleDefinition> FieldObstacles { get; init; } = [];

    [JsonPropertyName("forage_nodes")]
    public IReadOnlyList<ForageNodeDefinition> ForageNodes { get; init; } = [];

    [JsonPropertyName("aspect_shrines")]
    public IReadOnlyList<AspectShrineDefinition> AspectShrines { get; init; } = [];

    [JsonPropertyName("bond_vignettes")]
    public IReadOnlyList<BondVignetteDefinition> BondVignettes { get; init; } = [];

    [JsonPropertyName("moral_choices")]
    public IReadOnlyList<MoralChoiceDefinition> MoralChoices { get; init; } = [];

    [JsonPropertyName("ng_plus_vaults")]
    public IReadOnlyList<NgPlusVaultDefinition> NgPlusVaults { get; init; } = [];

    [JsonPropertyName("campfire_banter")]
    public IReadOnlyList<CampfireBanterDefinition> CampfireBanter { get; init; } = [];

    [JsonPropertyName("npcs")]
    public IReadOnlyList<NpcDefinition> Npcs { get; init; } = [];

    [JsonPropertyName("story_beats")]
    public IReadOnlyList<StoryBeatDefinition> StoryBeats { get; init; } = [];
}

/// <summary>
/// Difficulty scaling preset matching <c>data/world_slice.json</c> (§1.4, §10.8).
/// </summary>
public sealed record DifficultyPresetDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("enemy_hp_mult")]
    public double EnemyHpMult { get; init; } = 1.0;

    [JsonPropertyName("enemy_atk_mult")]
    public double EnemyAtkMult { get; init; } = 1.0;

    [JsonPropertyName("player_dmg_mult")]
    public double PlayerDmgMult { get; init; } = 1.0;

    [JsonPropertyName("strain_gain_mult")]
    public double StrainGainMult { get; init; } = 1.0;

    [JsonPropertyName("ironbound_overburn_defeat")]
    public bool IronboundOverburnDefeat { get; init; }

    [JsonIgnore]
    public DifficultyPreset? ParsedPreset => CanonicalDifficultyIds.TryParse(Id, out DifficultyPreset p) ? p : null;
}

/// <summary>
/// Playable zone node in Sunspire Reach (§10.8).
/// </summary>
public sealed record ZoneDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("visual_register")]
    public int VisualRegister { get; init; } = 1;

    [JsonPropertyName("connected_zone_ids")]
    public IReadOnlyList<string> ConnectedZoneIds { get; init; } = [];

    [JsonPropertyName("roaming_pack_ids")]
    public IReadOnlyList<string> RoamingPackIds { get; init; } = [];

    [JsonPropertyName("hub_ids")]
    public IReadOnlyList<string> HubIds { get; init; } = [];
}

/// <summary>
/// Zero-backtrack companion field-verb obstacle or puzzle (§10.8).
/// </summary>
public sealed record FieldObstacleDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("zone_id")]
    public string ZoneId { get; init; } = string.Empty;

    [JsonPropertyName("required_verb_ids")]
    public IReadOnlyList<string> RequiredVerbIds { get; init; } = [];

    [JsonPropertyName("grants_haven_tick")]
    public bool GrantsHavenTick { get; init; }

    [JsonPropertyName("unlocks_target_id")]
    public string? UnlocksTargetId { get; init; }

    [JsonPropertyName("reward_item_ids")]
    public IReadOnlyList<string> RewardItemIds { get; init; } = [];
}

/// <summary>
/// Respawning hunting/foraging node in <c>grove_alder_glade</c> (§10.8).
/// </summary>
public sealed record ForageNodeDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("hub_id")]
    public string HubId { get; init; } = string.Empty;

    [JsonPropertyName("zone_id")]
    public string ZoneId { get; init; } = string.Empty;

    [JsonPropertyName("required_verb_id")]
    public string RequiredVerbId { get; init; } = string.Empty;

    [JsonPropertyName("reagent_id")]
    public string ReagentId { get; init; } = string.Empty;

    [JsonPropertyName("quantity")]
    public int Quantity { get; init; } = 1;
}

/// <summary>
/// Hidden Aspect Shrine unlocking Aspect Loom components (§10.8).
/// </summary>
public sealed record AspectShrineDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("zone_id")]
    public string ZoneId { get; init; } = string.Empty;

    [JsonPropertyName("required_verb_id")]
    public string RequiredVerbId { get; init; } = string.Empty;

    [JsonPropertyName("grants_haven_tick")]
    public bool GrantsHavenTick { get; init; }

    [JsonPropertyName("unlock_aspect_ids")]
    public IReadOnlyList<string> UnlockAspectIds { get; init; } = [];
}

/// <summary>
/// Campfire companion bond/romance/bro-bond vignette (§10.8).
/// </summary>
public sealed record BondVignetteDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("hero_id")]
    public string HeroId { get; init; } = string.Empty;

    [JsonPropertyName("hub_id")]
    public string HubId { get; init; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [JsonPropertyName("bond_type")]
    public string BondType { get; init; } = string.Empty;

    [JsonPropertyName("bond_xp_reward")]
    public int BondXpReward { get; init; } = 15;

    [JsonPropertyName("summary")]
    public string? Summary { get; init; }

    [JsonPropertyName("lines")]
    public IReadOnlyList<DialogueLine> Lines { get; init; } = [];
}

/// <summary>
/// Single telegraphed option on a moral choice node (§10.8).
/// </summary>
public sealed record MoralChoiceOptionDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("label")]
    public string Label { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("ending_flag")]
    public string EndingFlag { get; init; } = string.Empty;

    [JsonPropertyName("affirming_hero_ids")]
    public IReadOnlyList<string> AffirmingHeroIds { get; init; } = [];

    [JsonPropertyName("reward_item_id")]
    public string? RewardItemId { get; init; }

    [JsonPropertyName("reaction_lines")]
    public IReadOnlyList<DialogueLine> ReactionLines { get; init; } = [];
}

/// <summary>
/// Telegraphed moral choice node (§10.8).
/// </summary>
public sealed record MoralChoiceDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("title")]
    public string? Title { get; init; }

    [JsonPropertyName("prompt")]
    public string? Prompt { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("zone_id")]
    public string ZoneId { get; init; } = string.Empty;

    [JsonPropertyName("options")]
    public IReadOnlyList<MoralChoiceOptionDefinition> Options { get; init; } = [];
}

/// <summary>
/// Replay-rewarded NG+ antagonist perspective vault stub (§10.8).
/// </summary>
public sealed record NgPlusVaultDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("zone_id")]
    public string ZoneId { get; init; } = string.Empty;

    [JsonPropertyName("requires_flag")]
    public string RequiresFlag { get; init; } = "ng_plus_unlocked";

    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [JsonPropertyName("locked_hint")]
    public string? LockedHint { get; init; }

    [JsonPropertyName("log_text")]
    public string? LogText { get; init; }

    [JsonPropertyName("lines")]
    public IReadOnlyList<DialogueLine> Lines { get; init; } = [];

    [JsonPropertyName("reward_item_id")]
    public string? RewardItemId { get; init; }

    [JsonPropertyName("reward_banner_id")]
    public string? RewardBannerId { get; init; }
}

/// <summary>
/// Optional reactive campfire banter scene definition.
/// </summary>
public sealed record CampfireBanterDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("title")]
    public string? Title { get; init; }

    [JsonPropertyName("trigger_condition")]
    public string? TriggerCondition { get; init; }

    [JsonPropertyName("participant_hero_ids")]
    public IReadOnlyList<string> ParticipantHeroIds { get; init; } = [];

    [JsonPropertyName("lines")]
    public IReadOnlyList<DialogueLine> Lines { get; init; } = [];
}

/// <summary>
/// Optional world NPC metadata entry (e.g. <c>npc_kipp_barter</c>, <c>npc_respec_keeper</c>).
/// </summary>
public sealed record NpcDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("role")]
    public string? Role { get; init; }

    [JsonPropertyName("zone_id")]
    public string ZoneId { get; init; } = string.Empty;

    [JsonPropertyName("hub_id")]
    public string? HubId { get; init; }
}

/// <summary>
/// Data-driven organic recruitment &amp; mechanic onboarding beat in <c>data/world_slice.json</c>.
/// </summary>
public sealed record StoryBeatDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("stage_index")]
    public int StageIndex { get; init; }

    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [JsonPropertyName("zone_id")]
    public string ZoneId { get; init; } = string.Empty;

    [JsonPropertyName("trigger_type")]
    public StoryBeatTriggerType TriggerType { get; init; } = StoryBeatTriggerType.Manual;

    [JsonPropertyName("trigger_target_id")]
    public string? TriggerTargetId { get; init; }

    [JsonPropertyName("alternate_trigger_type")]
    public StoryBeatTriggerType? AlternateTriggerType { get; init; }

    [JsonPropertyName("alternate_trigger_target_id")]
    public string? AlternateTriggerTargetId { get; init; }

    [JsonPropertyName("prerequisite_beat_ids")]
    public IReadOnlyList<string> PrerequisiteBeatIds { get; init; } = [];

    [JsonPropertyName("recruit_hero_id")]
    public string? RecruitHeroId { get; init; }

    [JsonPropertyName("unlocks_feature_flags")]
    public IReadOnlyList<string> UnlocksFeatureFlags { get; init; } = [];

    [JsonPropertyName("unlocks_zone_ids")]
    public IReadOnlyList<string> UnlocksZoneIds { get; init; } = [];

    [JsonPropertyName("unlocks_aspect_ids")]
    public IReadOnlyList<string> UnlocksAspectIds { get; init; } = [];

    [JsonPropertyName("unlocks_mentor_ids")]
    public IReadOnlyList<string> UnlocksMentorIds { get; init; } = [];

    [JsonPropertyName("next_objective_text")]
    public string NextObjectiveText { get; init; } = string.Empty;

    [JsonPropertyName("mechanic_spotlight_title")]
    public string? MechanicSpotlightTitle { get; init; }

    [JsonPropertyName("mechanic_spotlight_body")]
    public string? MechanicSpotlightBody { get; init; }

    [JsonPropertyName("dialogue_lines")]
    public IReadOnlyList<DialogueLine> DialogueLines { get; init; } = [];
}
