using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Transfers;

namespace HeavyModManager.App.Settings;

/// <summary>
/// Shows how far the move of the data folder is. It stays open until the move ends, because nothing else can use the folder.
/// </summary>
internal sealed partial class MoveViewModel() : DialogViewModel(Strings.MoveRunning), IDisposable
{
    private readonly CancellationTokenSource cancellation = new();

    public override bool CanClose => false;

    public TransferProgress Transfer { get; } = new();

    public CancellationToken CancellationToken => cancellation.Token;

    [RelayCommand]
    private void Cancel() => cancellation.Cancel();

    public void Dispose() => cancellation.Dispose();
}
