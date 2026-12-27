using CommunityToolkit.Mvvm.ComponentModel;
using HeavyModManager.App.Lang;
using HeavyModManager.Core.Bases;

namespace HeavyModManager.App.Launching;

/// <summary>
/// A game that can be played.
/// </summary>
internal sealed partial class GameCard(Base game) : ObservableObject
{
    public Base Game { get; } = game;

    public string Name => Game.Name;

    public bool HasAchievements { get; } = game.HasAchievements();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayLabel))]
    public partial bool IsStarting { get; set; }

    public string PlayLabel => IsStarting ? Strings.HomeStarting : Strings.HomePlay;
}
