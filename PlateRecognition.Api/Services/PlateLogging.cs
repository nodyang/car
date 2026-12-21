using System.Globalization;
using Serilog;
using Serilog.Events;
using PlateRecognition.Api.Options;

namespace PlateRecognition.Api.Services;

public static class PlateLogging
{
    public const string OutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] [{SourceContext}] {Message:lj}{NewLine}{Exception}";

    public static string ResolveLogDirectory(IHostEnvironment environment, ProtocolOptions options)
    {
        var configured = string.IsNullOrWhiteSpace(options.LogDirectory) ? "logs" : options.LogDirectory.Trim();
        return Path.GetFullPath(Path.IsPathRooted(configured)
            ? configured
            : Path.Combine(environment.ContentRootPath, configured));
    }

    public static LoggerConfiguration ConfigurePlateLogging(
        this LoggerConfiguration configuration,
        IHostEnvironment environment,
        ProtocolOptions options)
    {
        var directory = ResolveLogDirectory(environment, options);
        Directory.CreateDirectory(directory);
        return configuration
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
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
