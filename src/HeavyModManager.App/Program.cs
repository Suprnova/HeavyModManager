using Avalonia;
using HeavyModManager.App.About;
using HeavyModManager.App.Diagnostics;
using HeavyModManager.Core.Diagnostics;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HeavyModManager.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        using LogFile? log = LogFile.TryCreate(Log.Folder);
        Log.File = log;
        Log.Info($"Heavy Mod Manager {BuildInfo.Version} ({BuildInfo.Commit}) on {RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture}, {DateTimeOffset.Now:yyyy-MM-dd zzz}");
        AppDomain.CurrentDomain.UnhandledException += FatalError.Report;
        TaskScheduler.UnobservedTaskException += (_, e) => Log.Error("Nothing waited for a task that failed.", e.Exception);
        using TraceLog trace = new();
        Trace.Listeners.Add(trace);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        Log.Info("Closed.");
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .WithInterFont() // placeholder, pending real font choices
        .LogToTrace();
}
