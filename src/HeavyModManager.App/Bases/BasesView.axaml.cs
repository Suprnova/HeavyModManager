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
                FileTypeFilter = [new(Strings.BasesImageFileType) { Patterns = ["*.iso", "*.gcm"] }, FilePickerFileTypes.All],
            });
            await ImportAsync(files is [var file] ? file.TryGetLocalPath() : null, repairs);
        }
    }

    private async void ImportFolder(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } window)
            await ImportAsync(await FolderPicker.PickAsync(window, Strings.BasesImportFolder));
    }

    private async Task ImportAsync(string? path, BaseCard? repairs = null)
    {
        if (path is not null && DataContext is BasesViewModel bases)
            await bases.ImportAsync(path, repairs);
    }
}
