using Avalonia;
using Avalonia.Headless;
using HeavyModManager.App.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

// The behaviors register static class handlers when the app starts, so start it once for every test.
[assembly: AvaloniaTestIsolation(AvaloniaTestIsolationLevel.PerAssembly)]

namespace HeavyModManager.App.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
