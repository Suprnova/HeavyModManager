using HeavyModManager.App.Lang;
using HeavyModManager.App.Onboarding;
using HeavyModManager.Core.Settings;
using HeavyModManager.Core.Tests;

namespace HeavyModManager.App.Tests.Onboarding;

public sealed class OnboardingViewModelTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly SettingsFile settings;
    private readonly List<string> finished = [];

    public OnboardingViewModelTests() => settings = new(Path.Combine(folder.FullPath, "settings", "settings.json"));

    private string DataFolder => Path.Combine(folder.FullPath, "data");

    public void Dispose() => folder.Dispose();

    [Fact]
    public void Continue_ChosenFolder_CreatesAndSavesIt()
    {
        OnboardingViewModel onboarding = Create(missing: null);
        onboarding.Choose(DataFolder);

        onboarding.ContinueCommand.Execute(null);

        Assert.True(Directory.Exists(DataFolder));
        Assert.Equal(DataFolder, settings.Load().DataFolder);
        Assert.Equal([DataFolder], finished);
    }

    [Fact]
    public void Continue_FolderThatCannotBeMade_ExplainsAndStaysOpen()
    {
        string missingDrive = OperatingSystem.IsWindows() ? @"\\?\Volume{00000000-0000-0000-0000-000000000000}\data" : "/proc/data";
        OnboardingViewModel onboarding = Create(missingDrive);

        Assert.Equal(Strings.OnboardingMissing, onboarding.Notice);
        onboarding.ContinueCommand.Execute(null);

        Assert.Equal(Strings.OnboardingNotWritable, onboarding.Notice);
        Assert.Empty(finished);
        Assert.Null(settings.Load().DataFolder);
    }

    [Fact]
    public void Continue_SettingsThatCannotBeSaved_ExplainsAndStaysOpen()
    {
        File.WriteAllText(Path.Combine(folder.FullPath, "settings"), "a file where the folder belongs");
        OnboardingViewModel onboarding = Create(missing: null);
        onboarding.Choose(DataFolder);

        onboarding.ContinueCommand.Execute(null);

        Assert.NotNull(onboarding.Notice);
        Assert.Empty(finished);
    }

    private OnboardingViewModel Create(string? missing) => new(new(), settings, missing, finished.Add);
}
