using CommunityToolkit.Mvvm.ComponentModel;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Emulators.Dolphin;
using HeavyModManager.Core.Settings;

namespace HeavyModManager.App.Emulators;

/// <summary>
/// Where the player's Dolphin is.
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
