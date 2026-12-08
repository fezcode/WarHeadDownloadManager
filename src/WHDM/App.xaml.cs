using System.Text;
using System.Text.Json;
using Microsoft.UI.Xaml;
using WHDM.Core;
using WHDM.Views;

namespace WHDM;

public partial class App : Application
{
    static Mutex? _instance;
    MainWindow? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            // Keep the app alive for UI-level mistakes; downloads run independently.
            e.Handled = true;
            try { File.AppendAllText(Path.Combine(Store.DataDir, "errors.log"), $"{DateTime.Now:u} {e.Exception}\n"); } catch { }
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var argv = Environment.GetCommandLineArgs().Skip(1).ToArray();
        string? url = argv.FirstOrDefault(Util.IsHttpUrl);
        bool tray = argv.Contains("--tray");
        var settings = Store.LoadSettings();

        _instance = new Mutex(true, "fezcode.WHDM.SingleInstance", out bool first);
        if (!first)
        {
            SignalRunningInstance(settings.BridgePort, url);
            Exit();
            return;
        }

        _window = new MainWindow(settings, url, tray);
    }

    /// <summary>Another WHDM is already running: ask it to show itself (and open the URL, if any).</summary>
    static void SignalRunningInstance(int port, string? url)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            using var req = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/show");
            req.Headers.Add("X-WDM", "1");
            req.Content = new StringContent("{\"kind\":\"show\",\"url\":" + JsonSerializer.Serialize(url ?? "") + "}", Encoding.UTF8, "application/json");
            http.Send(req);
        }
        catch { /* not reachable */ }
    }
}
