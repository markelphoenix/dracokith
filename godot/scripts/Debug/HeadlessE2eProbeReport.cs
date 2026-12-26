using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dracokith.Debug;

/// <summary>
/// Canonical 21-key deterministic JSON report emitted by
/// <c>godot4 --headless --path godot -- --e2e-probe=&lt;scenario&gt; --e2e-out=&lt;json_path&gt;</c>.
/// Serializes all 21 keys unconditionally (<see cref="JsonIgnoreCondition.Never"/>) with live
/// telemetry sampled directly from active Godot 4.8 runtime scenes and HUD widgets.
/// </summary>
public sealed class HeadlessE2eProbeReport
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    [JsonPropertyName("scenario")]
    public string Scenario { get; set; } = string.Empty;

    [JsonPropertyName("passed")]
    public bool Passed { get; set; }

    [JsonPropertyName("errors")]
    public List<string> Errors { get; set; } = [];

    [JsonPropertyName("party_count")]
    public int PartyCount { get; set; }

    [JsonPropertyName("stage_index")]
    public int StageIndex { get; set; }

    [JsonPropertyName("ui_state_root")]
    public string? UiStateRoot { get; set; }

    [JsonPropertyName("primary_root_buttons")]
    public int? PrimaryRootButtons { get; set; }

    [JsonPropertyName("total_root_buttons")]
    public int? TotalRootButtons { get; set; }

    [JsonPropertyName("open_stage_ratio_root")]
    public double? OpenStageRatioRoot { get; set; }

    [JsonPropertyName("open_stage_ratio_executing")]
    public double? OpenStageRatioExecuting { get; set; }

    [JsonPropertyName("top_chrome_px")]
    public double? TopChromePx { get; set; }

    [JsonPropertyName("bottom_chrome_px")]
    public double? BottomChromePx { get; set; }

    [JsonPropertyName("has_permanent_sidebars")]
    public bool? HasPermanentSidebars { get; set; }

    [JsonPropertyName("back_row_visible")]
    public bool? BackRowVisible { get; set; }

    [JsonPropertyName("reserve_vent_pill_visible")]
    public bool? ReserveVentPillVisible { get; set; }

    [JsonPropertyName("strain_pill_visible")]
    public bool? StrainPillVisible { get; set; }

    [JsonPropertyName("dragon_cmd_visible")]
    public bool? DragonCmdVisible { get; set; }

    [JsonPropertyName("completed_beats")]
    public List<string> CompletedBeats { get; set; } = [];

    [JsonPropertyName("unlocked_features")]
    public List<string> UnlockedFeatures { get; set; } = [];

    [JsonPropertyName("unlocked_zones")]
    public List<string> UnlockedZones { get; set; } = [];

    [JsonPropertyName("details")]
    public Dictionary<string, object?> Details { get; set; } = new(StringComparer.Ordinal);

    public string ToJson() => JsonSerializer.Serialize(this, SerializerOptions);

    public void WriteToFile(string outputPath)
    {
        string fullPath = System.IO.Path.GetFullPath(outputPath);
        string? dir = System.IO.Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            System.IO.Directory.CreateDirectory(dir);
        }

        System.IO.File.WriteAllText(fullPath, ToJson(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
