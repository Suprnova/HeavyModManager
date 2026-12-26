using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Pickers;

namespace HeavyModManager.App.Bases;

internal sealed partial class BasesView : UserControl
{
    public BasesView() => InitializeComponent();

    private async void ImportImage(object? sender, RoutedEventArgs e) => await ImportImageAsync(Strings.BasesImportImage);

    private async void Repair(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: BaseCard card })
            await ImportImageAsync(DisplayNames.Format(Strings.BasesRepairPicker, card.Name), card);
    }

    private async Task ImportImageAsync(string title, BaseCard? repairs = null)
    {
        if (TopLevel.GetTopLevel(this) is { } window)
        {
            IReadOnlyList<IStorageFile> files = await window.StorageProvider.OpenFilePickerAsync(new()
            {
                Title = title,
                AllowMultiple = repairs is null,
                FileTypeFilter = [new(Strings.BasesImageFileType) { Patterns = ["*.iso", "*.gcm"] }, FilePickerFileTypes.All],
            });
            await ImportAsync(files.Select(file => file.TryGetLocalPath()), repairs);
        }
    }

    private async void ImportFolder(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } window)
            await ImportAsync([await FolderPicker.PickAsync(window, Strings.BasesImportFolder)]);
    }

    private async Task ImportAsync(IEnumerable<string?> paths, BaseCard? repairs = null)
    {
        if (paths.OfType<string>().ToArray() is { Length: > 0 } sources && DataContext is BasesViewModel bases)
            await bases.ImportAsync(sources, repairs);
    }
}
