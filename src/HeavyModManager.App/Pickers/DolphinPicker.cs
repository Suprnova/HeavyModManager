using Avalonia.Controls;
using Avalonia.Platform.Storage;
using HeavyModManager.App.Lang;

namespace HeavyModManager.App.Pickers;

/// <summary>
/// Asks the player for Dolphin.
/// </summary>
internal static class DolphinPicker
{
    /// <summary>
    /// Shows the system's file dialog.
    /// </summary>
    /// <returns>The full path of the chosen file, or <see langword="null"/> if the player cancelled.</returns>
    public static async Task<string?> PickAsync(TopLevel window)
    {
        IReadOnlyList<IStorageFile> files = await window.StorageProvider.OpenFilePickerAsync(new()
        {
            Title = Strings.ChooseDolphin,
            FileTypeFilter = OperatingSystem.IsWindows() ? [new("Dolphin") { Patterns = ["Dolphin.exe"] }, FilePickerFileTypes.All] : null,
        });
        return files is [var file] ? file.TryGetLocalPath() : null;
    }
}
