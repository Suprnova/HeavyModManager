using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.Launching;

namespace HeavyModManager.App.Home;

/// <summary>
/// Shows the mods that can be played.
/// </summary>
/// <param name="player">Starts games.</param>
/// <param name="showBases">Goes to the page for importing games.</param>
internal sealed partial class HomeViewModel(GamePlayer player, Action showBases) : ObservableObject
{
    public GamePlayer Player { get; } = player;

    /// <summary>
    /// The full-game mods for the selected game and platform, or <see langword="null"/> until the data folder has been read.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial IReadOnlyList<GameCard>? FullGames { get; set; }

    public bool IsEmpty => FullGames is [];

    [RelayCommand]
    private void ShowBases() => showBases();
}
