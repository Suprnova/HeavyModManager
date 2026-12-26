using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using HeavyModManager.App.Behaviors;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Onboarding;
using HeavyModManager.App.Shell;
using HeavyModManager.Core.Settings;

namespace HeavyModManager.App;

internal sealed partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        SmoothScrolling.Enable();
        DropDownDismissal.Enable();
        TextBoxDeselection.Enable();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = CreateFirstWindow(desktop);

        base.OnFrameworkInitializationCompleted();
    }

    private static Window CreateFirstWindow(IClassicDesktopStyleApplicationLifetime desktop)
    {
        DataFolderLocator locator = new();
        SettingsFile settings = SettingsFile.CreateDefault();
        string? saved = settings.Load().DataFolder;
        if (locator.Find(saved) is { } dataFolder)
            return CreateMainWindow(dataFolder);

        OnboardingWindow onboarding = new();
        onboarding.DataContext = new OnboardingViewModel(locator, settings, saved, chosen =>
        {
            // Shown first, because the app exits when its last window closes.
            desktop.MainWindow = CreateMainWindow(chosen);
            desktop.MainWindow.Show();
            onboarding.Close();
        });
        return onboarding;
    }

    private static MainWindow CreateMainWindow(string dataFolder)
    {
        MainViewModel viewModel = new(new(dataFolder, Strings.DataFolderReadme, DisplayNames.GetDefaultName), dataFolder);
        MainWindow window = new() { DataContext = viewModel };
        window.Opened += async (_, _) => await viewModel.StartAsync();
        return window;
    }
}
