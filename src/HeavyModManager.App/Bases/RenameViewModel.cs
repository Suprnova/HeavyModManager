using CommunityToolkit.Mvvm.ComponentModel;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Lang;

namespace HeavyModManager.App.Bases;

/// <summary>
/// The dialog that asks for a base's new name.
/// </summary>
/// <param name="current">The name it has now.</param>
/// <param name="taken">The names of the other bases.</param>
/// <param name="rename">Called with the new name.</param>
internal sealed partial class RenameViewModel(string current, IReadOnlyCollection<string> taken, Action<string> rename)
    : DialogViewModel(Strings.RenameBaseTitle, Strings.BasesRename)
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTaken), nameof(CanConfirm))]
    public partial string Name { get; set; } = current;

    public bool IsTaken => taken.Contains(Name.Trim(), StringComparer.OrdinalIgnoreCase);

    public override bool CanConfirm => !IsTaken && !string.IsNullOrWhiteSpace(Name);

    public override void Confirm() => rename(Name.Trim());
}
