using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.Lang;
using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Settings;

namespace HeavyModManager.App.Onboarding;

/// <summary>
/// Says that the saved data folder can't be found, and helps the player get it back.
/// </summary>
/// <param name="locator">Finds data folders.</param>
/// <param name="settings">Where the data folder is saved.</param>
/// <param name="folder">The data folder that can't be found.</param>
/// <param name="finish">Called with the data folder once it's found.</param>
/// <param name="startOver">Asks for a new data folder instead.</param>
internal sealed partial class MissingFolderViewModel(
    DataFolderLocator locator, SettingsFile settings, string folder, Action<string> finish, Action startOver) : ObservableObject
{
    public string Folder { get; } = folder;

    /// <summary>
    /// Why the last attempt didn't work, or <see langword="null"/> before the first one.
    /// </summary>
    [ObservableProperty]
    public partial string? Notice { get; private set; }

    /// <summary>
    /// Whether no folder is being checked, which can take long if its drive doesn't respond.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand), nameof(StartOverCommand))]
    public partial bool IsIdle { get; private set; } = true;

    /// <summary>
    /// Says that something went wrong that nothing in the app expected.
    /// </summary>
    public void ShowUnexpectedError() => Notice = DisplayNames.Format(Strings.OnboardingUnexpectedError, Log.Folder);

    /// <summary>
    /// Uses the folder that the player chose, if it's a data folder.
    /// </summary>
    public async Task ChooseAsync(string chosen)
    {
        IsIdle = false;
        try
        {
            if (await Task.Run(() => TryUse(chosen)) is { } found)
                finish(found);
            else
                Notice = DisplayNames.Format(Strings.MissingFolderNoData, chosen);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Couldn't use \"{chosen}\" as the data folder.", exception);
            Notice = exception.Message;
        }
        finally
        {
            IsIdle = true;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task RetryAsync()
    {
        IsIdle = false;
        try
        {
            if (await Task.Run(() => locator.Find(Folder)) is { } found)
                finish(found);
            else
                Notice = Strings.MissingFolderStillMissing;
        }
        finally
        {
            IsIdle = true;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void StartOver() => startOver();

    private string? TryUse(string chosen)
    {
        string found = locator.Resolve(chosen);
        if (!DataFolderLocator.IsDataFolder(found))
            return null;

        settings.Save(settings.Load() with { DataFolder = found });
        return found;
    }
}
