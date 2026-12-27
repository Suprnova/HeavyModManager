using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using HeavyModManager.App.Behaviors;
using HeavyModManager.App.Diagnostics;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Onboarding;
using HeavyModManager.App.Shell;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Diagnostics;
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
        {
            UnexpectedErrors errors = new(TimeProvider.System);
            Dispatcher.UIThread.UnhandledException += (_, e) => e.Handled = errors.CanContinue(e.Exception) && TryTellPlayer(desktop.MainWindow);
            desktop.MainWindow = CreateFirstWindow(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static bool TryTellPlayer(Window? window)
    {
        if (window is not { IsVisible: true })
            return false;

        if (window.DataContext is MainViewModel main)
            main.ShowUnexpectedError();
        else if (window.DataContext is OnboardingViewModel onboarding)
            onboarding.ShowUnexpectedError();

        return true;
    }

    private static Window CreateFirstWindow(IClassicDesktopStyleApplicationLifetime desktop)
    {
        DataFolderLocator locator = new();
        SettingsFile settings = SettingsFile.CreateDefault();
        string? saved = settings.Load().DataFolder;
        if (locator.Find(saved) is { } dataFolder)
            return CreateMainWindow(dataFolder, locator, settings);

        OnboardingWindow onboarding = new();
        onboarding.DataContext = new OnboardingViewModel(locator, settings, saved, chosen =>
        {
            // Shown first, because the app exits when its last window closes.
            desktop.MainWindow = CreateMainWindow(chosen, locator, settings);
            desktop.MainWindow.Show();
            onboarding.Close();
        });
        return onboarding;
    }

    private static MainWindow CreateMainWindow(string dataFolder, DataFolderLocator locator, SettingsFile settings)
    {
        MainWindow window = new();
        MainViewModel first = CreateViewModel(dataFolder);
        window.DataContext = first;
        window.Opened += async (_, _) => await first.StartAsync();
        return window;

        MainViewModel CreateViewModel(string folder)
        {
            Log.Info($"The data folder is \"{folder}\".");
            return new(new(folder, Strings.DataFolderReadme, DisplayNames.GetDefaultName), folder, locator, settings, Reopen);
        }

        async void Reopen(string folder, Toast moved)
        {
            MainViewModel next = CreateViewModel(folder);
            window.DataContext = next;
            await next.StartAsync(moved);
        }
    }
}
