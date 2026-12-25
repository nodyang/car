using System.Text;
using Microsoft.Owin.Hosting;
using Newtonsoft.Json.Linq;
using PlateRecognition.Net481.Infrastructure;
using PlateRecognition.Net481.Options;
using PlateRecognition.Net481.Services;
using Serilog;

namespace PlateRecognition.Net481;

internal static class Program
{
    private static int Main(string[] args)
    {
        var baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
        try
        {
            var options = LoadOptions(baseDirectory, out var configuredUrls);
            var url = ResolveUrl(args, configuredUrls);
            Log.Logger = new LoggerConfiguration()
                .ConfigurePlateLogging(baseDirectory, options)
                .CreateLogger();
            var logDirectory = PlateLogging.ResolveLogDirectory(baseDirectory, options);

            using var host = WebApp.Start(new StartOptions(url), app => new Startup(options, baseDirectory).Configuration(app));
            using var exit = new ManualResetEventSlim(false);
            Console.CancelKeyPress += (_, eventArgs) =>
            {
                eventArgs.Cancel = true;
                exit.Set();
            };
            AppDomain.CurrentDomain.ProcessExit += (_, _) => exit.Set();

            Log.Information("车牌识别一体机 HTTP 推送 API 已启动 url={Url} logDirectory={LogDirectory} pid={Pid}", url, logDirectory, System.Diagnostics.Process.GetCurrentProcess().Id);
            Console.WriteLine($"车牌识别一体机 HTTP 推送 API 已启动: {url}");
            Console.WriteLine($"Swagger: {url.TrimEnd('/')}/swagger/ui/index");
            Console.WriteLine($"日志目录: {logDirectory}");
            Console.WriteLine("按 Ctrl+C 停止服务。");
            exit.Wait();
            Log.Information("正在停止车牌识别 API");
            return 0;
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "车牌识别 API 启动失败");
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    private static ProtocolOptions LoadOptions(string baseDirectory, out string configuredUrls)
    {
        configuredUrls = null;
        var path = Path.Combine(baseDirectory, "appsettings.json");
        if (!File.Exists(path)) return new ProtocolOptions();
        var root = JObject.Parse(File.ReadAllText(path, Encoding.UTF8));
        configuredUrls = root.Value<string>("Urls");
        return root[ProtocolOptions.SectionName]?.ToObject<ProtocolOptions>() ?? new ProtocolOptions();
    }

    private static string ResolveUrl(string[] args, string configuredUrls)
    {
        string url = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--urls", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                url = args[i + 1];
                break;
            }
            if (args[i].StartsWith("--urls=", StringComparison.OrdinalIgnoreCase))
            {
                url = args[i].Substring("--urls=".Length);
                break;
            }
        }
        if (string.IsNullOrWhiteSpace(url)) url = Environment.GetEnvironmentVariable("URLS");
        if (string.IsNullOrWhiteSpace(url)) url = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
        if (string.IsNullOrWhiteSpace(url)) url = configuredUrls;
        if (string.IsNullOrWhiteSpace(url)) url = "http://localhost:5003";
        url = url.Trim();
        var semicolon = url.IndexOf(';');
        return semicolon >= 0 ? url.Substring(0, semicolon) : url;
    }
}
