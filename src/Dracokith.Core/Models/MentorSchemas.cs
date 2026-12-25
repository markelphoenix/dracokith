using System.Text.Json.Serialization;

namespace Dracokith.Core.Models;

/// <summary>
/// Root schema for <c>data/mentors.json</c> (§7.2, §10.5).
/// </summary>
public sealed record MentorsFile
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("respec_gold_cost")]
    public int RespecGoldCost { get; init; } = 150;

    [JsonPropertyName("mentors")]
    public IReadOnlyList<MentorDefinition> Mentors { get; init; } = [];
}

/// <summary>
/// Tracked party feat threshold unlocking an open-codex mentor skill (§7.2, §10.5).
/// </summary>
public sealed record MentorFeatDefinition
{
    [JsonPropertyName("feat_id")]
    public string FeatId { get; init; } = string.Empty;

    [JsonPropertyName("metric")]
    public string Metric { get; init; } = string.Empty;

    [JsonPropertyName("threshold")]
    public int Threshold { get; init; }

    [JsonPropertyName("unlock_skill_id")]
    public string UnlockSkillId { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }
}

/// <summary>
/// Task-based mentor definition matching <c>data/mentors.json</c> (§7.2, §10.5).
/// </summary>
public sealed record MentorDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("role_title")]
    public string RoleTitle { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("location_zone_id")]
    public string LocationZoneId { get; init; } = string.Empty;

    [JsonPropertyName("unlocked_by_default")]
    public bool UnlockedByDefault { get; init; }

    [JsonPropertyName("growth_deltas")]
    public StatBlock GrowthDeltas { get; init; } = StatBlock.Zero;

    [JsonPropertyName("creed_id")]
    public string CreedId { get; init; } = string.Empty;

    [JsonPropertyName("creed_name")]
    public string? CreedName { get; init; }

    [JsonPropertyName("creed_description")]
    public string CreedDescription { get; init; } = string.Empty;

    [JsonPropertyName("feats")]
    public IReadOnlyList<MentorFeatDefinition> Feats { get; init; } = [];
}
