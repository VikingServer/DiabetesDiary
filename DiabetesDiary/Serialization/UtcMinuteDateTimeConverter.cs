using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DiabetesDiary.Serialization;

public sealed class UtcMinuteDateTimeConverter : JsonConverter<DateTime>
{
    public const string ErrorMessage = "Укажите дату и время с часовым поясом: 2026-10-23T14:30Z или 2026-10-23T17:30+03:00.";
    private static readonly string[] Formats =
    [
        "yyyy-MM-dd'T'HH:mmzzz",
        "yyyy-MM-dd'T'HH:mm:sszzz",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz"
    ];

    public static bool TryParse(string? text, out DateTime value)
    {
        value = default;
        if (string.IsNullOrEmpty(text))
            return false;

        var input = text.EndsWith('Z') ? text[..^1] + "+00:00" : text;
        bool isDateTimeOffset = DateTimeOffset.TryParseExact(input, Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                                   || parsed.UtcDateTime == DateTime.MinValue;
        if (!isDateTimeOffset)
            return false;

        value = Truncate(parsed.UtcDateTime);
        return value != DateTime.MinValue;
    }

    public static DateTime Truncate(DateTime value) => new(value.Ticks - value.Ticks % TimeSpan.TicksPerMinute, value.Kind);

    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String || !TryParse(reader.GetString(), out var value))
            throw new JsonException(ErrorMessage);

        return value;
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        if (value.Kind != DateTimeKind.Utc)
            throw new JsonException("Дата и время ответа должны быть в UTC.");

        writer.WriteStringValue(value.ToString("yyyy-MM-dd'T'HH:mm'Z'", CultureInfo.InvariantCulture));
    }
}
