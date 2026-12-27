using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.Lang;
using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Settings;

namespace HeavyModManager.App.Onboarding;

/// <summary>
/// Asks where the data folder should be, on the first launch or when the saved one can't be found.
/// </summary>
internal sealed partial class OnboardingViewModel : ObservableObject
{
    private readonly DataFolderLocator locator;
    private readonly SettingsFile settings;
    private readonly Action<string> finish;

    /// <param name="locator">Suggests and checks folders.</param>
    /// <param name="settings">Where the choice is saved.</param>
    /// <param name="missing">The saved data folder that can't be found, or <see langword="null"/> on the first launch.</param>
    /// <param name="finish">Called with the data folder once it exists and is saved.</param>
    public OnboardingViewModel(DataFolderLocator locator, SettingsFile settings, string? missing, Action<string> finish)
    {
        this.locator = locator;
        this.settings = settings;
        this.finish = finish;
        if (missing is not null)
        {
            Folder = missing;
            Notice = Strings.OnboardingMissing;
            return;
        }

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
    /// Says that something went wrong that nothing in the app expected.
    /// </summary>
    public void ShowUnexpectedError() => Notice = DisplayNames.Format(Strings.OnboardingUnexpectedError, Log.Folder);

    public void Choose(string chosen)
    {
        try
        {
            Folder = locator.Resolve(chosen);
            Notice = locator.Check(Folder) switch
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
    }

    [RelayCommand]
    private void Continue()
    {
        if (locator.Check(Folder) is DataFolderProblem.NotWritable)
        {
            Notice = Strings.OnboardingNotWritable;
            return;
        }

        try
        {
            Directory.CreateDirectory(Folder);
            settings.Save(settings.Load() with { DataFolder = Folder });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Couldn't set up \"{Folder}\" as the data folder.", exception);
            Notice = exception.Message;
            return;
        }

        finish(Folder);
    }
}
