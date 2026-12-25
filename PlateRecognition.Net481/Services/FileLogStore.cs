using System.Globalization;
using System.Text;
using PlateRecognition.Net481.Models;
using PlateRecognition.Net481.Options;

namespace PlateRecognition.Net481.Services;

/// <summary>读取 Serilog 日滚动文件，供 Swagger / 管理端按条件检索已落盘的文本日志。</summary>
public sealed class FileLogStore
{
    private static readonly string[] TimestampFormats =
    [
        "yyyy-MM-dd HH:mm:ss.fff zzz",
        "yyyy-MM-dd HH:mm:ss.fff zz"
    ];

    private readonly string _directory;

    public FileLogStore(string baseDirectory, ProtocolOptions options)
    {
        _directory = PlateLogging.ResolveLogDirectory(baseDirectory, options);
    }

    public string DirectoryPath => _directory;

    public LogSearchResult Search(DateTimeOffset? from, DateTimeOffset? to, string? level, string? contains, int limit)
    {
        limit = Math.Min(2000, Math.Max(1, limit));
        if (from.HasValue && to.HasValue && from > to)
            throw new ApiException("from 不能晚于 to。");

        System.IO.Directory.CreateDirectory(_directory);
        var files = new DirectoryInfo(_directory)
            .GetFiles("*.log", SearchOption.AllDirectories)
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .ToList();

        var wantedLevel = NormalizeLevel(level);
        var result = new LogSearchResult { Directory = _directory, ScannedFiles = files.Count };
        var queue = new Queue<string>(limit);

        foreach (var file in files)
        {
            foreach (var line in ReadSharedLines(file.FullName))
            {
                if (!LineMatches(line, from, to, wantedLevel, contains)) continue;
                result.MatchedLines++;
                if (queue.Count == limit) queue.Dequeue();
                queue.Enqueue($"{file.Name} | {line}");
            }
        }

        result.Lines = queue.Reverse().ToList();
        return result;
    }

    private static IEnumerable<string> ReadSharedLines(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        while (reader.ReadLine() is { } line)
            yield return line;
    }

    private static bool LineMatches(string line, DateTimeOffset? from, DateTimeOffset? to, string? wantedLevel, string? contains)
    {
        if (wantedLevel is not null)
        {
            var tag = $"[{wantedLevel}]";
            if (line.IndexOf(tag, StringComparison.OrdinalIgnoreCase) < 0) return false;
        }

        if (!string.IsNullOrWhiteSpace(contains)
            && line.IndexOf(contains.Trim(), StringComparison.OrdinalIgnoreCase) < 0)
            return false;

        if (from.HasValue || to.HasValue)
        {
            if (!TryReadTimestamp(line, out var timestamp)) return false;
            if (from.HasValue && timestamp < from.Value) return false;
            if (to.HasValue && timestamp > to.Value) return false;
        }
        return true;
    }

    private static bool TryReadTimestamp(string line, out DateTimeOffset timestamp)
    {
        timestamp = default;
        if (line.Length < 29) return false;
        return DateTimeOffset.TryParseExact(
            line.Substring(0, 29),
            TimestampFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out timestamp);
    }

    private static string? NormalizeLevel(string? level)
    {
        if (string.IsNullOrWhiteSpace(level)) return null;
        return level.Trim().ToUpperInvariant() switch
        {
            "VERBOSE" or "VRB" => "VRB",
            "DEBUG" or "DBG" => "DBG",
            "INFORMATION" or "INFO" or "INF" => "INF",
            "WARNING" or "WARN" or "WRN" => "WRN",
            "ERROR" or "ERR" => "ERR",
            "FATAL" or "FTL" => "FTL",
            _ => throw new ApiException("level 仅支持 Verbose、Debug、Information/Info、Warning、Error、Fatal。")
        };
    }
}
