using Avalonia;

namespace HeavyModManager.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .WithInterFont() // placeholder, pending real font choices
        .LogToTrace(); // placeholder, pending a real logging solution (i.e. log file)
}
