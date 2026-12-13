using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Glacier.Notebook.App.Services;
using Microsoft.Extensions.DependencyInjection;
using Photino.Blazor;

namespace Glacier.Notebook.App;

public static class Program
{
    private static int _servicesDisposed;

    [STAThread]
    public static void Main(string[] args)
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        IServiceProvider? rootServices = null;

        AppDomain.CurrentDomain.UnhandledException += (_, error) =>
        {
            WriteCrashLogSafe(baseDir, "notebook_unhandled.log", error.ExceptionObject?.ToString() ?? "Unknown unhandled exception");
        };

        TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
        {
            Trace.TraceWarning($"[Glacier.Notebook] UnobservedTaskException: {eventArgs.Exception}");
            eventArgs.SetObserved();
        };

        AppDomain.CurrentDomain.ProcessExit += (_, _) => DisposeServicesOnce(rootServices);

        var appBuilder = BuildAppBuilder(args);

        var app = appBuilder.Build();
        rootServices = app.Services;

        app.MainWindow
            .SetTitle("Glacier Notebook")
            .SetUseOsDefaultSize(false)
            .SetSize(1440, 920)
            .SetMinSize(1024, 680)
            .Center()
            .RegisterWindowClosingHandler((_, _) =>
            {
                DisposeServicesOnce(rootServices);
                return false;
            });

        string iconPath = Path.Combine(baseDir, "wwwroot", OperatingSystem.IsWindows() ? "app.ico" : "app-icon.png");
        if (File.Exists(iconPath))
        {
            app.MainWindow.SetIconFile(iconPath);
        }

        app.Run();
        DisposeServicesOnce(rootServices);
    }

    internal static PhotinoBlazorAppBuilder BuildAppBuilder(string[] args)
    {
        var appBuilder = PhotinoBlazorAppBuilder.CreateDefault(args);
        appBuilder.Services.AddSingleton<NotebookWorkspaceService>();
        appBuilder.RootComponents.Add<App>("#app");
        return appBuilder;
    }

    internal static void DisposeServicesOnce(IServiceProvider? services) => DisposeServicesOnceCore(services, ref _servicesDisposed);

    internal static void DisposeServicesOnceCore(IServiceProvider? services, ref int disposedFlag)
    {
        if (services is null || Interlocked.Exchange(ref disposedFlag, 1) != 0)
            return;

        try
        {
            if (services is IDisposable disposable)
                disposable.Dispose();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[Glacier.Notebook] Service disposal warning: {ex.Message}");
        }
    }

    internal static void WriteCrashLogSafe(string baseDir, string fileName, string details)
    {
        try
        {
            string localLogs = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GlacierNotebook",
                "logs");
            Directory.CreateDirectory(localLogs);
            File.AppendAllText(Path.Combine(localLogs, fileName), $"[{DateTime.UtcNow:O}]{Environment.NewLine}{details}{Environment.NewLine}");
        }
        catch
        {
            try { File.AppendAllText(Path.Combine(baseDir, fileName), details); } catch { }
        }
    }
}
