using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using HeavyModManager.App.Behaviors;
using HeavyModManager.App.Diagnostics;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Onboarding;
using HeavyModManager.App.Pickers;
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
        else if (window.DataContext is MissingFolderViewModel missing)
            missing.ShowUnexpectedError();

        return true;
    }

    private static Window CreateFirstWindow(IClassicDesktopStyleApplicationLifetime desktop)
    {
        DataFolderLocator locator = new();
        SettingsFile settings = SettingsFile.CreateDefault();
        string? saved = settings.Load().DataFolder;
        Task<string?> finding = Task.Run(() => locator.Find(saved));

        // Blocking is fine for a moment, because there's no window yet. A network drive that doesn't respond can take much longer.
        if (saved is not null && !finding.Wait(TimeSpan.FromSeconds(1)))
        {
            MissingFolderViewModel looking = CreateMissingFolder(saved);
            MissingFolderWindow window = new() { DataContext = looking };
            window.Opened += async (_, _) => await looking.WaitForAsync(finding);
            return window;
        }

        return finding.GetAwaiter().GetResult() is { } dataFolder ? CreateMainWindow(dataFolder, locator, settings)
            : saved is null ? CreateOnboarding()
            : new MissingFolderWindow { DataContext = CreateMissingFolder(saved) };

        MissingFolderViewModel CreateMissingFolder(string folder) => new(locator, settings, folder, Open, () => Replace(CreateOnboarding()));

        OnboardingWindow CreateOnboarding() => new() { DataContext = new OnboardingViewModel(locator, settings, Open) };

        void Open(string chosen) => Replace(CreateMainWindow(chosen, locator, settings));

        void Replace(Window next)
        {
            // Shown first, because the app exits when its last window closes.
            Window? current = desktop.MainWindow;
            desktop.MainWindow = next;
            next.Show();
            current?.Close();
        }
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
            return new(new(folder, Strings.DataFolderReadme, DisplayNames.GetDefaultName), folder, locator, settings, Reopen, () => DolphinPicker.PickAsync(window));
        }

        async void Reopen(string folder, Toast moved)
        {
            MainViewModel next = CreateViewModel(folder);
            window.DataContext = next;
            await next.StartAsync(moved);
        }
    }
}
