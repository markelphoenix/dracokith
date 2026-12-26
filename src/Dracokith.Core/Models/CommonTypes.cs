using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dracokith.Core.Models;

/// <summary>
/// Pure .NET serializable 3D position struct (zero Godot <c>Vector3</c> dependency).
/// </summary>
public readonly record struct Vec3(
    [property: JsonPropertyName("x")] float X,
    [property: JsonPropertyName("y")] float Y,
    [property: JsonPropertyName("z")] float Z)
{
    public static Vec3 Zero => new(0f, 0f, 0f);
}

/// <summary>
/// Protected integer stat block used across hero Lv1 baselines, per-level growth,
/// mentor deltas, equipment bonuses, and enemy stats (§1.3, §2.1).
/// </summary>
public sealed record StatBlock
{
    [JsonPropertyName("hp")]
    public int Hp { get; init; }

    [JsonPropertyName("ap")]
    public int Ap { get; init; }

    [JsonPropertyName("pwr")]
    public int Pwr { get; init; }

    [JsonPropertyName("def")]
    public int Def { get; init; }

    [JsonPropertyName("int")]
    public int Int { get; init; }

    [JsonPropertyName("mdef")]
    public int Mdef { get; init; }

    [JsonPropertyName("agl")]
    public int Agl { get; init; }

    [JsonPropertyName("lck")]
    public int Lck { get; init; }

    public static StatBlock Zero { get; } = new();

    public static StatBlock operator +(StatBlock a, StatBlock b) => new()
    {
        Hp = a.Hp + b.Hp,
        Ap = a.Ap + b.Ap,
        Pwr = a.Pwr + b.Pwr,
        Def = a.Def + b.Def,
        Int = a.Int + b.Int,
        Mdef = a.Mdef + b.Mdef,
        Agl = a.Agl + b.Agl,
        Lck = a.Lck + b.Lck
    };

    public static StatBlock operator -(StatBlock a, StatBlock b) => new()
    {
        Hp = a.Hp - b.Hp,
        Ap = a.Ap - b.Ap,
        Pwr = a.Pwr - b.Pwr,
        Def = a.Def - b.Def,
        Int = a.Int - b.Int,
        Mdef = a.Mdef - b.Mdef,
        Agl = a.Agl - b.Agl,
        Lck = a.Lck - b.Lck
    };

    public StatBlock Scale(int factor) => new()
    {
        Hp = Hp * factor,
        Ap = Ap * factor,
        Pwr = Pwr * factor,
        Def = Def * factor,
        Int = Int * factor,
        Mdef = Mdef * factor,
        Agl = Agl * factor,
        Lck = Lck * factor
    };

    /// <summary>
    /// Enforces §1.3 protected hero stat floors: MaxHP &gt;= 30, MaxAP &gt;= 15, others &gt;= 5.
    /// </summary>
    public StatBlock WithHeroFloors() => new()
    {
        Hp = Math.Max(30, Hp),
        Ap = Math.Max(15, Ap),
        Pwr = Math.Max(5, Pwr),
        Def = Math.Max(5, Def),
        Int = Math.Max(5, Int),
        Mdef = Math.Max(5, Mdef),
        Agl = Math.Max(5, Agl),
        Lck = Math.Max(5, Lck)
    };
}

/// <summary>
/// 2.5D greybox / pixel-shader tri-tone color palette for heroes and aspect forms.
/// </summary>
public sealed record HeroPalette
{
    [JsonPropertyName("primary")]
    public string Primary { get; init; } = string.Empty;

    [JsonPropertyName("secondary")]
    public string Secondary { get; init; } = string.Empty;

    [JsonPropertyName("accent")]
    public string Accent { get; init; } = string.Empty;
}

/// <summary>
/// Structured dialogue line supporting either plain string entries or
/// <c>{ "speaker": "...", "text": "..." }</c> objects in JSON data.
/// </summary>
[JsonConverter(typeof(DialogueLineJsonConverter))]
public sealed record DialogueLine
{
    [JsonPropertyName("speaker")]
    public string? Speaker { get; init; }

    [JsonPropertyName("text")]
    public string Text { get; init; } = string.Empty;

    [JsonPropertyName("expression")]
    public string Expression { get; init; } = "neutral";
}

/// <summary>
/// Tolerant JSON converter allowing <see cref="DialogueLine"/> arrays to contain
/// either simple strings or objects with <c>speaker</c>/<c>speaker_id</c>, <c>text</c>/<c>line</c>,
/// and optional <c>expression</c> (defaulting to <c>"neutral"</c>).
/// </summary>
public sealed class DialogueLineJsonConverter : JsonConverter<DialogueLine>
{
    public override DialogueLine Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return new DialogueLine { Text = reader.GetString() ?? string.Empty, Expression = "neutral" };
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException($"Expected string or object for DialogueLine, got {reader.TokenType}.");
        }

        string? speaker = null;
        string text = string.Empty;
        string expression = "neutral";

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                return new DialogueLine { Speaker = speaker, Text = text, Expression = expression };
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                throw new JsonException("Expected property name in DialogueLine object.");
            }

            string prop = reader.GetString() ?? string.Empty;
            reader.Read();

            switch (prop.ToLowerInvariant())
            {
                case "speaker":
                case "speaker_id":
                case "actor":
                    speaker = reader.TokenType == JsonTokenType.Null ? null : reader.GetString();
                    break;
                case "text":
                case "line":
                case "content":
                    text = reader.TokenType == JsonTokenType.Null ? string.Empty : (reader.GetString() ?? string.Empty);
                    break;
                case "expression":
                case "mood":
                case "emotion":
                    string? rawExpression = reader.TokenType == JsonTokenType.Null ? null : reader.GetString();
                    expression = string.IsNullOrWhiteSpace(rawExpression)
                        ? "neutral"
                        : rawExpression.Trim().ToLowerInvariant();
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        throw new JsonException("Unexpected end of JSON while reading DialogueLine.");
    }

    public override void Write(Utf8JsonWriter writer, DialogueLine value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        if (value.Speaker is not null)
        {
            writer.WriteString("speaker", value.Speaker);
        }
        writer.WriteString("text", value.Text);
        string normalizedExpression = value.Expression?.Trim().ToLowerInvariant() ?? string.Empty;
        if (normalizedExpression.Length > 0 &&
            !string.Equals(normalizedExpression, "neutral", StringComparison.Ordinal))
        {
            writer.WriteString("expression", normalizedExpression);
        }
        writer.WriteEndObject();
    }
}
