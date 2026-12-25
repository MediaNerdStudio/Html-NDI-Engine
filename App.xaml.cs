using CefSharp;
using CefSharp.OffScreen;
using HtmlNdiEngine.Engine;
using Serilog;
using System.IO;
using System.Windows;

namespace HtmlNdiEngine;

public partial class App : Application
{
    private string _cachePath = string.Empty;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        Log.Logger = new LoggerConfiguration()
            .WriteTo.File(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "HtmlNdiEngine_log.txt"), rollingInterval: RollingInterval.Day)
            .CreateLogger();

        Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
        NdiRuntime.AddInstalledRuntimeToPath();

        _cachePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache", Guid.NewGuid().ToString());
        Directory.CreateDirectory(_cachePath);

        var settings = new CefSettings
        {
            RootCachePath = _cachePath,
        };
        settings.CefCommandLineArgs.Add("autoplay-policy", "no-user-gesture-required");
        settings.EnableAudio();

        if (!Cef.Initialize(settings))
        {
            MessageBox.Show("Failed to initialize Chromium (CEF).", "HTML-NDI Engine",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var window = new MainWindow();
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Cef.Shutdown();

        try
        {
            if (Directory.Exists(_cachePath))
            {
                Directory.Delete(_cachePath, true);
            }
        }
        catch { }

        base.OnExit(e);
    }
}
