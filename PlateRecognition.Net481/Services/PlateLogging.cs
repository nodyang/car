using Serilog;
using Serilog.Events;
using PlateRecognition.Net481.Options;

namespace PlateRecognition.Net481.Services;

public static class PlateLogging
{
    public const string OutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] [{SourceContext}] {Message:lj}{NewLine}{Exception}";

    public static string ResolveLogDirectory(string baseDirectory, ProtocolOptions options)
    {
        var configured = string.IsNullOrWhiteSpace(options.LogDirectory) ? "logs" : options.LogDirectory.Trim();
        return Path.GetFullPath(Path.IsPathRooted(configured)
            ? configured
            : Path.Combine(baseDirectory, configured));
    }

    public static LoggerConfiguration ConfigurePlateLogging(
        this LoggerConfiguration configuration,
        string baseDirectory,
        ProtocolOptions options)
    {
        var directory = ResolveLogDirectory(baseDirectory, options);
        Directory.CreateDirectory(directory);
        return configuration
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.Owin", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .WriteTo.File(
                Path.Combine(directory, "plate-api-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 31,
                fileSizeLimitBytes: 100L * 1024 * 1024,
                rollOnFileSizeLimit: true,
                shared: true,
                outputTemplate: OutputTemplate);
    }
}
