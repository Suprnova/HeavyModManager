using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace HeavyModManager.App.Pickers;

/// <summary>
/// Asks the player for a folder.
/// </summary>
internal static class FolderPicker
{
    /// <summary>
    /// Shows the system's folder dialog.
    /// </summary>
    /// <returns>The full path of the chosen folder, or <see langword="null"/> if the player cancelled.</returns>
    public static async Task<string?> PickAsync(TopLevel window, string title)
    {
        // Avalonia's dialog refuses Windows libraries, such as Documents.
        if (OperatingSystem.IsWindows())
            return await WindowsFolderDialog.ShowAsync(window.TryGetPlatformHandle()?.Handle ?? 0, title);

        IReadOnlyList<IStorageFolder> folders = await window.StorageProvider.OpenFolderPickerAsync(new() { Title = title });
        return folders is [var folder] ? folder.TryGetLocalPath() : null;
    }
}
