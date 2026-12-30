using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.DiscordPresence.Discord;

/// <summary>Discord activity types used by the plugin.</summary>
public enum ActivityType
{
    /// <summary>"Listening to ...".</summary>
    Listening = 2,

    /// <summary>"Watching ...".</summary>
    Watching = 3,
}

/// <summary>Start and end of the progress bar, in Unix milliseconds.</summary>
public sealed record ActivityTimestamps
{
    /// <summary>Gets the start.</summary>
    [JsonPropertyName("start")]
    public long Start { get; init; }

    /// <summary>Gets the end, or null to count up from the start.</summary>
    [JsonPropertyName("end")]
    public long? End { get; init; }
}

/// <summary>Images of the card.</summary>
public sealed record ActivityAssets
{
    /// <summary>Gets the poster URL.</summary>
    [JsonPropertyName("large_image")]
    public string? LargeImage { get; init; }

    /// <summary>Gets the poster hover text.</summary>
    [JsonPropertyName("large_text")]
    public string? LargeText { get; init; }

    /// <summary>Gets the link opened by the poster.</summary>
    [JsonPropertyName("large_url")]
    public string? LargeUrl { get; init; }

    /// <summary>Gets the badge URL.</summary>
    [JsonPropertyName("small_image")]
    public string? SmallImage { get; init; }

    /// <summary>Gets the badge hover text.</summary>
    [JsonPropertyName("small_text")]
    public string? SmallText { get; init; }
}

/// <summary>A link button below the card.</summary>
/// <param name="Label">Button text.</param>
/// <param name="Url">Link target.</param>
public sealed record ActivityButton(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("url")] string Url);

/// <summary>The activity sent to Discord.</summary>
public sealed record Activity
{
    /// <summary>Serializer options for Discord payloads.</summary>
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Gets the application ID.</summary>
    [JsonPropertyName("application_id")]
    public required string ApplicationId { get; init; }

    /// <summary>Gets the platform. Discord requires it for headless sessions.</summary>
    [JsonPropertyName("platform")]
    public string Platform { get; init; } = "desktop";

    /// <summary>Gets the activity name.</summary>
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>Gets the type.</summary>
    [JsonPropertyName("type")]
    [JsonConverter(typeof(JsonNumberEnumConverter<ActivityType>))]
    public ActivityType Type { get; init; }

    /// <summary>Gets the member list line.</summary>
    [JsonPropertyName("status_display_type")]
    public int StatusDisplayType { get; init; }

    /// <summary>Gets the first line.</summary>
    [JsonPropertyName("details")]
    public string? Details { get; init; }

    /// <summary>Gets the first line's link.</summary>
    [JsonPropertyName("details_url")]
    public string? DetailsUrl { get; init; }

    /// <summary>Gets the second line.</summary>
    [JsonPropertyName("state")]
    public string? State { get; init; }

    /// <summary>Gets the second line's link.</summary>
    [JsonPropertyName("state_url")]
    public string? StateUrl { get; init; }

    /// <summary>Gets the timestamps.</summary>
    [JsonPropertyName("timestamps")]
    public ActivityTimestamps? Timestamps { get; init; }

    /// <summary>Gets the images.</summary>
    [JsonPropertyName("assets")]
    public ActivityAssets? Assets { get; init; }

    /// <summary>Gets the buttons.</summary>
    [JsonPropertyName("buttons")]
    public IReadOnlyList<ActivityButton>? Buttons { get; init; }

    /// <summary>
    /// Compares two activities as a viewer would. Clients report positions with some jitter,
    /// so timestamps only count as different once they drift past the tolerance.
    /// </summary>
    /// <param name="a">First activity.</param>
    /// <param name="b">Second activity.</param>
    /// <param name="tolerance">Accepted drift.</param>
    /// <returns>True when no update is needed.</returns>
    public static bool LooksSame(Activity? a, Activity? b, TimeSpan tolerance)
    {
        if (a is null || b is null)
        {
            return a is null && b is null;
        }

        return Close(a.Timestamps?.Start, b.Timestamps?.Start, tolerance)
            && Close(a.Timestamps?.End, b.Timestamps?.End, tolerance)
            && a with { Timestamps = null, Buttons = null } == b with { Timestamps = null, Buttons = null }
            && (a.Buttons ?? []).SequenceEqual(b.Buttons ?? []);
    }

    private static bool Close(long? a, long? b, TimeSpan tolerance) =>
        a.HasValue == b.HasValue && (!a.HasValue || Math.Abs(a.Value - b!.Value) <= tolerance.TotalMilliseconds);
}
