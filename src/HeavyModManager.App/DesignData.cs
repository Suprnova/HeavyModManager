using HeavyModManager.App.Shell;

namespace HeavyModManager.App;

/// <summary>
/// View models for the IDE previewer.
/// </summary>
internal static class DesignData
{
    private const string DataFolder = @"C:\HeavyModManager\data";

    public static MainViewModel Main { get; } = new(new(DataFolder, readme: "", DisplayNames.GetDefaultName), DataFolder);
}
