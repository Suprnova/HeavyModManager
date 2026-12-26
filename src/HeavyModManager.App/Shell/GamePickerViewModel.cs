using CommunityToolkit.Mvvm.ComponentModel;
using HeavyModManager.Core.Games;

namespace HeavyModManager.App.Shell;

/// <summary>
/// The top bar's drop-downs, which choose whose mods, setups and saves the pages show.
/// </summary>
internal sealed partial class GamePickerViewModel : ObservableObject
{
    public GamePickerViewModel()
    {
        SelectedGame = Games.First(choice => choice.Value is Game.Bfbb);
        SelectedPlatform = Platforms.First(choice => choice.Value is Platform.GameCube);
    }

    public IReadOnlyList<Choice<Game>> Games { get; } =
        [.. Enum.GetValues<Game>().Where(game => game is not Game.Unknown).Select(game => new Choice<Game>(game, DisplayNames.GetName(game)))];

    public IReadOnlyList<Choice<Platform>> Platforms { get; } =
        [.. Enum.GetValues<Platform>().Where(platform => platform is not Platform.Unknown).Select(platform => new Choice<Platform>(platform, DisplayNames.GetName(platform)))];

    [ObservableProperty]
    public partial Choice<Game> SelectedGame { get; set; }

    /// <summary>
    /// The platform of <see cref="SelectedGame"/>.
    /// </summary>
    [ObservableProperty]
    public partial Choice<Platform> SelectedPlatform { get; set; }
}
