using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.Lang;
using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Settings;

namespace HeavyModManager.App.Onboarding;

/// <summary>
/// Asks where the data folder should be, on the first launch or when the player starts over.
/// </summary>
internal sealed partial class OnboardingViewModel : ObservableObject
{
    private readonly DataFolderLocator locator;
    private readonly SettingsFile settings;
    private readonly Action<string> finish;

    /// <param name="locator">Suggests and checks folders.</param>
    /// <param name="settings">Where the choice is saved.</param>
    /// <param name="finish">Called with the data folder once it exists and is saved.</param>
    public OnboardingViewModel(DataFolderLocator locator, SettingsFile settings, Action<string> finish)
    {
        this.locator = locator;
        this.settings = settings;
        this.finish = finish;
        (Folder, DataFolderProblem? problem) = locator.Suggest();
        Notice = problem switch
        {
            DataFolderProblem.NotWritable => Strings.OnboardingAppFolderNotWritable,
            DataFolderProblem.Synced => Strings.OnboardingAppFolderSynced,
            _ => null,
        };
    }

    [ObservableProperty]
    public partial string Folder { get; private set; }

    /// <summary>
    /// What the player should know about <see cref="Folder"/>, or <see langword="null"/> if it's fine.
    /// </summary>
    [ObservableProperty]
    public partial string? Notice { get; private set; }

    /// <summary>
    /// Whether no folder is being checked, which can take long if its drive doesn't respond.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ContinueCommand))]
    public partial bool IsIdle { get; private set; } = true;

    /// <summary>
    /// Says that something went wrong that nothing in the app expected.
    /// </summary>
    public void ShowUnexpectedError() => Notice = DisplayNames.Format(Strings.OnboardingUnexpectedError, Log.Folder);

    public async Task ChooseAsync(string chosen)
    {
        IsIdle = false;
        try
        {
            (Folder, DataFolderProblem? problem) = await Task.Run(() =>
            {
                string resolved = locator.Resolve(chosen);
                return (resolved, locator.Check(resolved));
            });
            Notice = problem switch
            {
                DataFolderProblem.NotWritable => Strings.OnboardingNotWritable,
                DataFolderProblem.Synced => Strings.OnboardingSynced,
                _ => null,
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Couldn't use \"{chosen}\" as the data folder.", exception);
            Folder = chosen;
            Notice = Strings.OnboardingNotWritable;
        }
        finally
        {
            IsIdle = true;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ContinueAsync()
    {
        string folder = Folder;
        IsIdle = false;
        try
        {
            if (!await Task.Run(() => TrySetUp(folder)))
            {
                Notice = Strings.OnboardingNotWritable;
                return;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Couldn't set up \"{folder}\" as the data folder.", exception);
            Notice = exception.Message;
            return;
        }
        finally
        {
            IsIdle = true;
        }

        finish(folder);
    }

    private bool TrySetUp(string folder)
    {
        if (locator.Check(folder) is DataFolderProblem.NotWritable)
            return false;

        Directory.CreateDirectory(folder);
        settings.Save(settings.Load() with { DataFolder = folder });
        return true;
    }
}
