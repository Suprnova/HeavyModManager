using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Lang;
using System.Globalization;
using System.Text;

namespace HeavyModManager.App.About;

internal sealed partial class AboutViewModel(Action<DialogViewModel> showDialog) : ObservableObject
{
    private const string Repository = "https://github.com/igorseabra4/HeavyModManager";

    private static readonly CompositeFormat VersionFormat = CompositeFormat.Parse(Strings.AboutVersion);

    public string Version { get; } = string.Format(CultureInfo.CurrentCulture, VersionFormat, BuildInfo.Version);

    public string? Date { get; } = BuildInfo.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public string? Commit { get; } = BuildInfo.Commit?[..Math.Min(7, BuildInfo.Commit.Length)];

    public Uri? CommitUri { get; } = BuildInfo.Commit is { } commit ? new($"{Repository}/commit/{commit}") : null;

    public bool HasBuildDetails => Date is not null && Commit is not null;

    /// <summary>
    /// The version line a player pastes into a bug report.
    /// </summary>
    public string VersionDetails => HasBuildDetails
        ? $"{Strings.AppTitle} {BuildInfo.Version} ({Commit}, {Date})"
        : $"{Strings.AppTitle} {BuildInfo.Version}";

    public IReadOnlyList<AboutLink> Links { get; } =
    [
        new(Strings.AboutGitHub, new(Repository)),
        new(Strings.AboutWiki, new("https://heavyironmodding.org/wiki/Heavy_Mod_Manager")),
        new(Strings.AboutDiscord, new("https://discord.gg/9eAE6UB")),
    ];

    [RelayCommand]
    private void ShowLicense() => showDialog(new LicenseViewModel());

    [RelayCommand]
    private void ShowThirdPartyLicenses() => showDialog(new ThirdPartyLicensesViewModel());
}

internal sealed record AboutLink(string Title, Uri Uri)
{
    public string Address => $"{Uri.Host}{Uri.AbsolutePath}".TrimEnd('/');
}
