using HeavyModManager.Core.Settings;

namespace HeavyModManager.Core.Tests.Settings;

public sealed class SettingsFileTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly SettingsFile settings;

    public SettingsFileTests() => settings = new(FilePath);

    private string FilePath => Path.Combine(folder.FullPath, "app", "settings.json");

    public void Dispose() => folder.Dispose();

    [Fact]
    public void Load_NoFile_ReturnsTheDefaults() => Assert.Equal(new AppSettings(), settings.Load());

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"dataFolder\":")]
    public void Load_DamagedFile_ReturnsTheDefaults(string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, contents);

        Assert.Equal(new AppSettings(), settings.Load());
    }

    [Fact]
    public void Save_Twice_KeepsTheLatestAndNothingElse()
    {
        settings.Save(new() { DataFolder = "first" });
        settings.Save(new() { DataFolder = "second" });

        Assert.Equal("second", settings.Load().DataFolder);
        Assert.Equal([FilePath], Directory.GetFiles(Path.GetDirectoryName(FilePath)!));
    }
}
