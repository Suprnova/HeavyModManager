using CommunityToolkit.Mvvm.ComponentModel;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Lang;
using HeavyModManager.Core.Games;

namespace HeavyModManager.App.Shell;

/// <summary>
/// The top bar's drop-downs, which choose whose mods, setups and saves the pages show.
/// </summary>
/// <remarks>
/// Nothing is selected while there are no bases. Choosing something that there's no base for offers to import it instead, and changes nothing.
/// </remarks>
/// <param name="showDialog">Shows a dialog over the window.</param>
/// <param name="showBases">Goes to the page for importing bases.</param>
internal sealed class GamePickerViewModel(Action<DialogViewModel> showDialog, Action showBases) : ObservableObject
{
    private IReadOnlySet<(Game Game, Platform Platform)>? owned;

    public IReadOnlyList<Choice<Game>> Games { get; } =
        [.. Enum.GetValues<Game>().Where(game => game is not Game.Unknown).Select(game => new Choice<Game>(game, DisplayNames.GetName(game)))];

    public IReadOnlyList<Choice<Platform>> Platforms { get; } =
        [.. Enum.GetValues<Platform>().Where(platform => platform is not Platform.Unknown).Select(platform => new Choice<Platform>(platform, DisplayNames.GetName(platform)))];

    /// <summary>
    /// The game, or <see langword="null"/> if there are no bases or they haven't been read yet.
    /// </summary>
    public Choice<Game>? SelectedGame
    {
        get;
        set
        {
            if (value is { IsMissing: true })
                OfferImport(value, SelectedPlatform);
            else if (SetProperty(ref field, value))
                UpdatePlatforms();
        }
    }

    /// <summary>
    /// The platform of <see cref="SelectedGame"/>, or <see langword="null"/> if there's no game.
    /// </summary>
    public Choice<Platform>? SelectedPlatform
    {
        get;
        set
        {
            if (value is { IsMissing: true })
                OfferImport(SelectedGame, value);
            else
                SetProperty(ref field, value);
        }
    }

    /// <summary>
    /// Marks what there's no base for, and moves the selection off it.
    /// </summary>
    /// <param name="owned">The games and platforms there are bases for.</param>
    public void Update(IReadOnlySet<(Game Game, Platform Platform)> owned)
    {
        this.owned = owned;
        foreach (Choice<Game> game in Games)
            game.IsMissing = !owned.Any(found => found.Game == game.Value);

        if (SelectedGame is null or { IsMissing: true })
            SelectedGame = Games.Where(game => !game.IsMissing).OrderByDescending(game => game.Value is Game.Bfbb).FirstOrDefault();

        UpdatePlatforms();
    }

    private void UpdatePlatforms()
    {
        foreach (Choice<Platform> platform in Platforms)
            platform.IsMissing = owned?.Any(found => found.Game == SelectedGame?.Value && found.Platform == platform.Value) is false;

        if (SelectedPlatform is null or { IsMissing: true })
            SelectedPlatform = Platforms.FirstOrDefault(platform => !platform.IsMissing);
    }

    private void OfferImport(Choice<Game>? game, Choice<Platform>? platform)
    {
        platform ??= Platforms.First(choice => choice.Value is Platform.GameCube);
        showDialog(platform.Value is Platform.GameCube
            ? new MessageViewModel(
                DisplayNames.Format(Strings.MissingGameTitle, game?.Name ?? DisplayNames.Format(Strings.MissingGameAny, platform.Name)),
                game is null ? Strings.MissingGameAnyDescription : DisplayNames.Format(Strings.MissingGameDescription, platform.Name),
                Strings.MissingGameConfirm,
                showBases)
            : new MessageViewModel(DisplayNames.Format(Strings.UnsupportedPlatformTitle, platform.Name), Strings.UnsupportedPlatformDescription));
    }
}
