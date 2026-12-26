using System.Text.Json.Serialization;

namespace Dracokith.Core.Models;

/// <summary>
/// Structured combat, DPS, combo, EX-turn, or Strain telemetry record displayed
/// in the F1 Playtest Overlay and Tactics Practice Golem HUD.
/// </summary>
public sealed record TelemetryEvent
{
    [JsonPropertyName("sequence_id")]
    public long SequenceId { get; init; }

    [JsonPropertyName("round_number")]
    public int RoundNumber { get; init; }

    [JsonPropertyName("phase")]
    public CombatPhase Phase { get; init; }

    [JsonPropertyName("event_type")]
    public TelemetryEventType EventType { get; init; }

    [JsonPropertyName("actor_id")]
    public string? ActorId { get; init; }

    [JsonPropertyName("target_id")]
    public string? TargetId { get; init; }

    [JsonPropertyName("skill_id")]
    public string? SkillId { get; init; }

    [JsonPropertyName("value")]
    public int Value { get; init; }

    [JsonPropertyName("strain_before")]
    public int StrainBefore { get; init; }

    [JsonPropertyName("strain_after")]
    public int StrainAfter { get; init; }

    [JsonPropertyName("combo_step")]
    public int ComboStep { get; init; }

    [JsonPropertyName("combo_name")]
    public string? ComboName { get; init; }

    [JsonPropertyName("summary")]
    public string Summary { get; init; } = string.Empty;

    [JsonPropertyName("metadata")]
    public Dictionary<string, string>? Metadata { get; init; }
}

/// <summary>
/// Serializable bounded ring buffer of structured <see cref="TelemetryEvent"/> records.
/// </summary>
public sealed class TelemetryLog
{
    public const int DefaultCapacity = 256;

    [JsonPropertyName("max_capacity")]
    public int MaxCapacity { get; set; } = DefaultCapacity;

    [JsonPropertyName("next_sequence_id")]
    public long NextSequenceId { get; set; } = 1;

    [JsonPropertyName("entries")]
    public List<TelemetryEvent> Entries { get; set; } = [];

    /// <summary>
    /// Coalesces a null <see cref="Entries"/> list after JSON deserialization and prunes null records.
    /// </summary>
    public void EnsureCollectionsNormalized()
    {
        Entries = Entries is null
            ? []
            : Entries.Where(e => e is not null).ToList();
    }

    /// <summary>
    /// Appends an event, assigning a monotonically increasing sequence ID and evicting
    /// the oldest entries when exceeding <see cref="MaxCapacity"/>.
    /// </summary>
    public TelemetryEvent Record(TelemetryEvent entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        int cap = Math.Max(1, MaxCapacity);
        TelemetryEvent stamped = entry with { SequenceId = NextSequenceId++ };
        Entries.Add(stamped);

        if (Entries.Count > cap)
        {
            Entries.RemoveRange(0, Entries.Count - cap);
        }

        return stamped;
    }

    /// <summary>
    /// Returns up to the most recent <paramref name="count"/> telemetry entries in chronological order.
    /// </summary>
    public IReadOnlyList<TelemetryEvent> GetRecent(int count)
    {
        if (count <= 0 || Entries.Count == 0)
        {
            return [];
        }

        if (count >= Entries.Count)
        {
            return Entries;
        }

        return Entries.GetRange(Entries.Count - count, count);
    }

    /// <summary>
    /// Clears all buffered entries while keeping <see cref="NextSequenceId"/> monotonic.
    /// </summary>
    public void Clear()
    {
        Entries.Clear();
    }
}
