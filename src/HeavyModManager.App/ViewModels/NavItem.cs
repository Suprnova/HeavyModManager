using CommunityToolkit.Mvvm.ComponentModel;

namespace HeavyModManager.App.ViewModels;

internal sealed partial class NavItem(string label, ObservableObject page) : ObservableObject
{
    public string Label { get; } = label;

    public ObservableObject Page { get; } = page;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}
