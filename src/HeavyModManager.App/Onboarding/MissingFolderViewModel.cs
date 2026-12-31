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
    // A folder on a drive that works is found long before this, so the window doesn't flicker.
    private static readonly TimeSpan patience = TimeSpan.FromSeconds(0.5);

    private readonly string missing = folder;

    /// <summary>
    /// The data folder that can't be found, or the folder that's being checked while <see cref="IsLooking"/>.
    /// </summary>
    [ObservableProperty]
    public partial string Folder { get; private set; } = folder;

    /// <summary>
    /// Why the last attempt didn't work, or <see langword="null"/> before the first one.
    /// </summary>
    [ObservableProperty]
    public partial string? Notice { get; private set; }

    /// <summary>
    /// Whether a folder is being checked and it's taking long, as it does if its drive doesn't respond.
    /// </summary>
    [ObservableProperty]
    public partial bool IsLooking { get; private set; }

    /// <summary>
    /// Whether no folder is being checked.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand), nameof(StartOverCommand))]
    public partial bool IsIdle { get; private set; } = true;

    /// <summary>
    /// Says that something went wrong that nothing in the app expected.
    /// </summary>
    public void ShowUnexpectedError() => Notice = DisplayNames.Format(Strings.OnboardingUnexpectedError, Log.Folder);

    /// <summary>
    /// Uses the data folder if a search that has already taken long finds it.
    /// </summary>
    /// <param name="finding">The search, which returns <see langword="null"/> if it doesn't find the folder.</param>
    public async Task WaitForAsync(Task<string?> finding)
    {
        if (await LookAsync(missing, finding, TimeSpan.Zero) is { } found)
            finish(found);
    }

    /// <summary>
    /// Uses the folder that the player chose, if it's a data folder.
    /// </summary>
    public async Task ChooseAsync(string chosen)
    {
        try
        {
            if (await LookAsync(chosen, Task.Run(() => TryUse(chosen)), patience) is { } found)
                finish(found);
            else
                Notice = DisplayNames.Format(Strings.MissingFolderNoData, chosen);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Couldn't use \"{chosen}\" as the data folder.", exception);
            Notice = exception.Message;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task RetryAsync()
    {
        if (await LookAsync(missing, Task.Run(() => locator.Find(missing)), patience) is { } found)
            finish(found);
        else
            Notice = Strings.MissingFolderStillMissing;
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void StartOver() => startOver();

    private async Task<string?> LookAsync(string path, Task<string?> search, TimeSpan patience)
    {
        IsIdle = false;
        try
        {
            await ((Task)search).WaitAsync(patience).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
            if (!search.IsCompleted)
            {
                Notice = null;
                Folder = path;
                IsLooking = true;
            }

            return await search;
        }
        finally
        {
            IsLooking = false;
            Folder = missing;
            IsIdle = true;
        }
    }

    private string? TryUse(string chosen)
    {
        string found = locator.Resolve(chosen);
        if (!DataFolderLocator.IsDataFolder(found))
            return null;

        settings.Save(settings.Load() with { DataFolder = found });
        return found;
    }
}
