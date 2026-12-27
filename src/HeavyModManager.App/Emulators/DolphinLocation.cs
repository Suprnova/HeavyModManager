using CommunityToolkit.Mvvm.ComponentModel;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Emulators.Dolphin;
using HeavyModManager.Core.Settings;
using System.ComponentModel;
using System.Diagnostics;

namespace HeavyModManager.App.Emulators;

/// <summary>
/// Where the player's Dolphin is, and how it opens.
/// </summary>
/// <param name="settings">Where this is saved.</param>
/// <param name="pick">Asks the player for Dolphin, and returns <see langword="null"/> if they cancel.</param>
/// <param name="showToast">Shows a message.</param>
internal sealed partial class DolphinLocation(SettingsFile settings, Func<Task<string?>> pick, Action<Toast?> showToast) : ObservableObject
{
    /// <summary>
    /// The full path of the executable, or <see langword="null"/> if it hasn't been chosen yet.
    /// </summary>
    [ObservableProperty]
    public partial string? Path { get; private set; } = settings.Load().DolphinPath;

    /// <summary>
    /// Whether Dolphin's main window opens with a game, instead of only the game.
    /// </summary>
    [ObservableProperty]
    public partial bool ShowsMainWindow { get; set; } = settings.Load().ShowsDolphinWindow;

    /// <summary>
    /// Asks the player for Dolphin, and remembers it.
    /// </summary>
    /// <returns>Whether they chose one.</returns>
    public async Task<bool> ChooseAsync()
    {
        if (await pick() is not { } chosen)
            return false;

        Path = DolphinEmulator.FindExecutable(chosen);
        Save(settings => settings with { DolphinPath = Path });
        return true;
    }

    /// <summary>
    /// Opens Dolphin without a game.
    /// </summary>
    public void Open()
    {
        if (Path is null)
            return;

        try
        {
            Process.Start(new ProcessStartInfo(Path) { UseShellExecute = false })?.Dispose();
        }
        catch (Win32Exception exception)
        {
            Log.Error($"Couldn't open \"{Path}\".", exception);
            showToast(new(DisplayNames.Format(Strings.DolphinNotOpened, exception.Message), ToastKind.Error));
        }
    }

    partial void OnShowsMainWindowChanged(bool value) => Save(settings => settings with { ShowsDolphinWindow = value });

    private void Save(Func<AppSettings, AppSettings> change)
    {
        try
        {
            settings.Save(change(settings.Load()));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It still works until the app closes.
            Log.Error("Couldn't save the settings for Dolphin.", exception);
            showToast(new(DisplayNames.Format(Strings.DolphinNotSaved, exception.Message), ToastKind.Error));
        }
    }
}
