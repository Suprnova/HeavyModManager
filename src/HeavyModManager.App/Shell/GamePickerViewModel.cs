using CommunityToolkit.Mvvm.ComponentModel;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Lang;
using HeavyModManager.Core.Games;

namespace HeavyModManager.App.Shell;

/// <summary>
/// The top bar's drop-downs, which choose whose mods, setups and saves the pages show.
/// </summary>
/// <remarks>
/// Choosing something that there's no base for offers to import it instead, and changes nothing.
/// </remarks>
internal sealed class GamePickerViewModel : ObservableObject
{
    private readonly Action<DialogViewModel> showDialog;
    private readonly Action showBases;
    private IReadOnlySet<(Game Game, Platform Platform)>? owned;

    /// <param name="showDialog">Shows a dialog over the window.</param>
    /// <param name="showBases">Goes to the page for importing bases.</param>
    public GamePickerViewModel(Action<DialogViewModel> showDialog, Action showBases)
    {
        this.showDialog = showDialog;
        this.showBases = showBases;
        SelectedPlatform = Platforms.First(choice => choice.Value is Platform.GameCube);
        SelectedGame = Games.First(choice => choice.Value is Game.Bfbb);
    }

    public IReadOnlyList<Choice<Game>> Games { get; } =
        [.. Enum.GetValues<Game>().Where(game => game is not Game.Unknown).Select(game => new Choice<Game>(game, DisplayNames.GetName(game)))];

    public IReadOnlyList<Choice<Platform>> Platforms { get; } =
        [.. Enum.GetValues<Platform>().Where(platform => platform is not Platform.Unknown).Select(platform => new Choice<Platform>(platform, DisplayNames.GetName(platform)))];

    public Choice<Game> SelectedGame
    {
        get;
        set
        {
            if (value.IsMissing)
                OfferImport(value.Name, SelectedPlatform);
            else if (SetProperty(ref field, value))
                UpdatePlatforms();
        }
    }

    /// <summary>
    /// The platform of <see cref="SelectedGame"/>.
    /// </summary>
    public Choice<Platform> SelectedPlatform
    {
        get;
        set
        {
            if (value.IsMissing)
                OfferImport(SelectedGame.Name, value);
            else
                SetProperty(ref field, value);
        }
    }

    /// <summary>
    /// Marks what there's no base for, and moves the selection off it if there's anything else to select.
    /// </summary>
    /// <param name="owned">The games and platforms there are bases for, or <see langword="null"/> if that isn't known yet.</param>
    public void Update(IReadOnlySet<(Game Game, Platform Platform)>? owned)
    {
        this.owned = owned;
        foreach (Choice<Game> game in Games)
            game.IsMissing = owned?.Any(found => found.Game == game.Value) is false;

        if (SelectedGame.IsMissing && Games.FirstOrDefault(game => !game.IsMissing) is { } other)
            SelectedGame = other;

        UpdatePlatforms();
    }

    private void UpdatePlatforms()
    {
        foreach (Choice<Platform> platform in Platforms)
            platform.IsMissing = owned?.Contains((SelectedGame.Value, platform.Value)) is false;

        if (SelectedPlatform.IsMissing && Platforms.FirstOrDefault(platform => !platform.IsMissing) is { } other)
            SelectedPlatform = other;
    }

    private void OfferImport(string game, Choice<Platform> platform) =>
        showDialog(platform.Value is Platform.GameCube
            ? new MessageViewModel(
                DisplayNames.Format(Strings.MissingGameTitle, game),
                DisplayNames.Format(Strings.MissingGameDescription, platform.Name),
                Strings.MissingGameConfirm,
                showBases)
            : new MessageViewModel(DisplayNames.Format(Strings.UnsupportedPlatformTitle, platform.Name), Strings.UnsupportedPlatformDescription));
}
