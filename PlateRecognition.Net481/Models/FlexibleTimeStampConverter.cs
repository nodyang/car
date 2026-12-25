using System.Globalization;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PlateRecognition.Net481.Models;

/// <summary>
/// timeStamp 兼容转换器：
/// 读取协议 {"Timeval":{"sec":...,"usec":...}}、Unix 秒（10 位）、Unix 毫秒（13 位）
/// 以及日期时间字符串；写出统一为 13 位 Unix 毫秒。无时区日期按东八区（UTC+08:00）解释。
/// </summary>
public sealed class FlexibleTimeStampConverter : JsonConverter<TimeStampEnvelope?>
{
    private const long MillisecondUpperBound = 253_402_300_799_999L;
    private const long SecondsMillisecondsThreshold = 100_000_000_000L;
    private static readonly TimeSpan ChinaOffset = TimeSpan.FromHours(8);
    private static readonly string[] LocalDateTimeFormats =
    {
        "yyyy-MM-dd HH:mm:ss",
        "yyyy-MM-dd HH:mm:ss.FFFFFFF",
        "yyyy-MM-dd'T'HH:mm:ss",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
        "yyyy/MM/dd HH:mm:ss",
        "yyyy/MM/dd HH:mm:ss.FFFFFFF"
    };

    public override bool CanWrite => true;

    public override TimeStampEnvelope? ReadJson(JsonReader reader, Type objectType, TimeStampEnvelope? existingValue, bool hasExistingValue, JsonSerializer serializer)
    {
        switch (reader.TokenType)
        {
            case JsonToken.Null:
            case JsonToken.Undefined:
                return null;

            case JsonToken.Integer:
                if (reader.Value is BigInteger bigInteger)
                {
                    if (bigInteger < long.MinValue || bigInteger > long.MaxValue)
                        throw new JsonException("timeStamp 超出可表示范围。");
                    return new TimeStampEnvelope { UnixMilliseconds = NormalizeEpoch((long)bigInteger) };
                }
                return new TimeStampEnvelope { UnixMilliseconds = NormalizeEpoch(Convert.ToInt64(reader.Value, CultureInfo.InvariantCulture)) };

            case JsonToken.Float:
                throw new JsonException("timeStamp 应为整数 Unix 秒或毫秒。");

            case JsonToken.String:
                return new TimeStampEnvelope { UnixMilliseconds = ParseText((string?)reader.Value ?? string.Empty) };

            case JsonToken.StartObject:
                return ReadProtocolObject(JObject.Load(reader));

            default:
                throw new JsonException(
                    $"timeStamp 应为 Timeval 对象、Unix 秒/毫秒整数或日期时间字符串，实际为 {reader.TokenType}。");
        }
    }

    public override void WriteJson(JsonWriter writer, TimeStampEnvelope? value, JsonSerializer serializer)
    {
        if (value is null)
        {
            writer.WriteNull();
            return;
        }
        writer.WriteValue(value.UnixMilliseconds ?? FromTimeval(value.Timeval));
    }

    private static TimeStampEnvelope ReadProtocolObject(JObject root)
    {
        var timevalProperty = root.Properties()
            .FirstOrDefault(p => string.Equals(p.Name, "Timeval", StringComparison.OrdinalIgnoreCase));
        if (timevalProperty?.Value is not JObject element)
            throw new JsonException("timeStamp 对象必须包含 Timeval 对象。");

        var timeval = new Timeval();
        foreach (var property in element.Properties())
        {
            switch (property.Name.ToLowerInvariant())
            {
                case "decday":
                    timeval.Decday = ReadInt32(property);
                    break;
                case "dechour":
                    timeval.Dechour = ReadInt32(property);
                    break;
                case "decmin":
                    timeval.Decmin = ReadInt32(property);
                    break;
                case "decmon":
                    timeval.Decmon = ReadInt32(property);
                    break;
                case "decsec":
                    timeval.Decsec = ReadInt32(property);
                    break;
                case "decyear":
                    timeval.Decyear = ReadInt32(property);
                    break;
                case "sec":
                    timeval.Sec = ReadInt64(property);
                    break;
                case "usec":
                    timeval.Usec = ReadInt64(property);
                    break;
            }
        }

        return new TimeStampEnvelope
        {
            Timeval = timeval,
            UnixMilliseconds = FromTimeval(timeval)
        };
    }

    private static int? ReadInt32(JProperty property)
    {
        var value = ReadInt64(property);
        if (value is null) return null;
        if (value < int.MinValue || value > int.MaxValue)
            throw new JsonException($"timeStamp.Timeval.{property.Name} 超出 Int32 范围。");
        return (int)value.Value;
    }

    private static long? ReadInt64(JProperty property)
    {
        var token = property.Value;
        if (token.Type == JTokenType.Null) return null;
        if (token.Type == JTokenType.Integer)
        {
            // Newtonsoft 在 .NET Framework 上把普通整数存成 Int64；不能用 Value<BigInteger>() 强转。
            var raw = ((JValue)token).Value;
            if (raw is BigInteger bigInteger)
            {
                if (bigInteger < long.MinValue || bigInteger > long.MaxValue)
                    throw new JsonException($"timeStamp.Timeval.{property.Name} 超出 Int64 范围。");
                return (long)bigInteger;
            }
            try
            {
                return Convert.ToInt64(raw, CultureInfo.InvariantCulture);
            }
            catch (Exception ex) when (ex is InvalidCastException || ex is FormatException || ex is OverflowException)
            {
                throw new JsonException($"timeStamp.Timeval.{property.Name} 应为 Int64 范围内的整数。");
            }
        }
        if (token.Type == JTokenType.String
            && long.TryParse((string?)token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numeric))
            return numeric;
        throw new JsonException($"timeStamp.Timeval.{property.Name} 应为整数。");
    }

    private static long FromTimeval(Timeval? timeval)
    {
        if (timeval?.Sec is not { } seconds)
            throw new JsonException("timeStamp.Timeval.sec 不能为空。");
        if (seconds < 0)
            throw new JsonException("timeStamp.Timeval.sec 不能为负数。");
        var microseconds = timeval.Usec ?? 0;
        if (microseconds < 0)
            throw new JsonException("timeStamp.Timeval.usec 不能为负数。");

        long milliseconds;
        try
        {
            milliseconds = checked(seconds * 1000L + microseconds / 1000L);
        }
        catch (OverflowException)
        {
            throw new JsonException("timeStamp.Timeval 超出可表示范围。");
        }
        return ValidateMilliseconds(milliseconds);
    }

    private static long NormalizeEpoch(long value)
    {
        if (value < 0)
            throw new JsonException("timeStamp 不能为负数。");

        long milliseconds;
        try
        {
            milliseconds = value < SecondsMillisecondsThreshold
                ? checked(value * 1000L)
                : value;
        }
        catch (OverflowException)
        {
            throw new JsonException("timeStamp 超出可表示范围。");
        }
        return ValidateMilliseconds(milliseconds);
    }

    private static long ValidateMilliseconds(long milliseconds)
    {
        if (milliseconds < 0 || milliseconds > MillisecondUpperBound)
            throw new JsonException("timeStamp 超出可表示范围。");
        return milliseconds;
    }

    private static long ParseText(string text)
    {
        var value = text.Trim();
        if (value.Length == 0)
            throw new JsonException("timeStamp 字符串不能为空。");

        if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var epoch))
            return NormalizeEpoch(epoch);

        if (DateTime.TryParseExact(
                value,
                LocalDateTimeFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var localDateTime))
        {
            var local = new DateTimeOffset(DateTime.SpecifyKind(localDateTime, DateTimeKind.Unspecified), ChinaOffset);
            return ValidateMilliseconds(local.ToUnixTimeMilliseconds());
        }

        if (DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces,
                out var dateTimeOffset))
        {
            return ValidateMilliseconds(dateTimeOffset.ToUnixTimeMilliseconds());
        }

        throw new JsonException(
            $"timeStamp 无法解析为时间：\"{value}\"。支持 Unix 秒/毫秒、Timeval 对象、yyyy-MM-dd HH:mm:ss 或 ISO 8601。");
    }
}
