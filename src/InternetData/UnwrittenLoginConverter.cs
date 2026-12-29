using System.Text.Json;
using System.Text.Json.Serialization;

namespace InternetData;

/// <summary>
/// Reads a URL from JSON as any string, and writes it without its <c>user:password@</c>.
/// </summary>
/// <remarks>
/// The options use it on <c>BaseUrl</c>. A URL whose login cannot be told apart from the rest, which
/// the client refuses anyway, is written as null. It is public so that a source-generated serializer
/// in your app can use it.
/// </remarks>
public sealed class UnwrittenLoginConverter : JsonConverter<string>
{
    /// <inheritdoc/>
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.GetString();

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        var url = InternetDataClient.WithoutLogin(value);
        // With a login cut off, an @ that is left may be the rest of it.
        var hidden = url.Contains('@') && (url != value
            || !url.Contains("://", StringComparison.Ordinal) || InternetDataClient.HoldsStrayAt(url));
        writer.WriteStringValue(hidden ? null : url);
    }
}
