using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using HeavyModManager.App.Lang;
using HeavyModManager.App.ViewModels;

namespace HeavyModManager.App.Views;

internal sealed partial class AboutView : UserControl
{
    public AboutView() => InitializeComponent();

    private async void CopyVersionDetails(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not AboutViewModel about || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return;

        await clipboard.SetTextAsync(about.VersionDetails);
        CopyButton.Content = Strings.AboutCopied;
        DispatcherTimer.RunOnce(() => CopyButton.Content = Strings.AboutCopy, TimeSpan.FromSeconds(2));
    }
}
