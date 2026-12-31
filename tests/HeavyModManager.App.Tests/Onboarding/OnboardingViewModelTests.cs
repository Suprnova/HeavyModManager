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
    public async Task Continue_ChosenFolder_CreatesAndSavesIt()
    {
        OnboardingViewModel onboarding = Create();
        await onboarding.ChooseAsync(DataFolder);

        await onboarding.ContinueCommand.ExecuteAsync(null);

        Assert.True(Directory.Exists(DataFolder));
        Assert.Equal(DataFolder, settings.Load().DataFolder);
        Assert.Equal([DataFolder], finished);
    }

    [Fact]
    public async Task Continue_FolderThatCannotBeMade_ExplainsAndStaysOpen()
    {
        string missingDrive = OperatingSystem.IsWindows() ? @"\\?\Volume{00000000-0000-0000-0000-000000000000}\data" : "/proc/data";
        OnboardingViewModel onboarding = Create();
        await onboarding.ChooseAsync(missingDrive);

        await onboarding.ContinueCommand.ExecuteAsync(null);

        Assert.Equal(Strings.OnboardingNotWritable, onboarding.Notice);
        Assert.Empty(finished);
        Assert.Null(settings.Load().DataFolder);
    }

    [Fact]
    public async Task Continue_SettingsThatCannotBeSaved_ExplainsAndStaysOpen()
    {
        await File.WriteAllTextAsync(Path.Combine(folder.FullPath, "settings"), "a file where the folder belongs", TestContext.Current.CancellationToken);
        OnboardingViewModel onboarding = Create();
        await onboarding.ChooseAsync(DataFolder);

        await onboarding.ContinueCommand.ExecuteAsync(null);

        Assert.NotNull(onboarding.Notice);
        Assert.Empty(finished);
    }

    [Fact]
    public async Task ChooseAsync_SlowDrive_DoesNotBlock()
    {
        using SlowDrive drive = new();
        OnboardingViewModel onboarding = new(new(null, DataFolder, drive), settings, finished.Add);

        Task choosing = onboarding.ChooseAsync(DataFolder);

        Assert.False(choosing.IsCompleted);
        Assert.False(onboarding.ContinueCommand.CanExecute(null));
        drive.Respond();
        await choosing;
        Assert.True(onboarding.ContinueCommand.CanExecute(null));
    }

    [Fact]
    public async Task Continue_SlowDrive_DoesNotBlock()
    {
        using SlowDrive drive = new();
        OnboardingViewModel onboarding = new(new(null, DataFolder, drive), settings, finished.Add);

        Task continuing = onboarding.ContinueCommand.ExecuteAsync(null);

        Assert.False(continuing.IsCompleted);
        Assert.False(onboarding.IsIdle);
        drive.Respond();
        await continuing;
        Assert.Equal([DataFolder], finished);
    }

    private OnboardingViewModel Create() => new(new(), settings, finished.Add);
}
