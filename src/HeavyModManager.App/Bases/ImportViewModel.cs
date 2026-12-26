using HeavyModManager.App.Lang;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;

namespace HeavyModManager.App.Bases;

/// <summary>
/// The import of one disc image or extracted folder.
/// </summary>
/// <param name="source">The path of the image or folder.</param>
/// <param name="repairs">The base the player wants to repair with it, if any.</param>
internal sealed class ImportViewModel(string source, BaseCard? repairs) : JobViewModel(text)
{
    private static readonly JobText text = new(
        Strings.ImportRunning, Strings.ImportNotDone, Strings.ImportNotDoneFile, Strings.ImportAlreadyQueued, Strings.ImportCancelled, Strings.ImportFailed);

    private readonly string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));

    public override string Name => Path.GetFileName(path);

    public override bool IsSame(JobViewModel other) =>
        other is ImportViewModel import
        && string.Equals(path, import.path, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    protected override async Task<Toast> RunAsync(BaseRepository repository, IProgress<FileProgress> progress, CancellationToken cancellationToken) =>
        Describe(await repository.ImportAsync(path, progress, cancellationToken));

    private Toast Describe(ImportResult result) => result switch
    {
        Imported imported when repairs is not null && repairs.Id != imported.Base.Id => new(DisplayNames.Format(Strings.ImportNotTheRepair, repairs.Name), ToastKind.Info),
        Imported imported => new(DisplayNames.Format(Strings.ImportSucceeded, imported.Base.Name), ToastKind.Success),
        Repaired repaired => new(DisplayNames.Format(Strings.ImportRepaired, repaired.Base.Name), ToastKind.Success),
        AlreadyImported existing => new(DisplayNames.Format(Strings.ImportAlreadyImported, existing.Base.Name), ToastKind.Info),
        UnsupportedFormat => new(Strings.ImportUnsupportedFormat, ToastKind.Error),
        OwnFolder => new(Strings.ImportOwnFolder, ToastKind.Error),
        NotAGame => new(Strings.ImportNotAGame, ToastKind.Error),
        Damaged => new(Strings.ImportDamaged, ToastKind.Error),
        NewerFormat => new(Strings.ImportNewerFormat, ToastKind.Error),
        NotEnoughSpace space => new(DisplayNames.Format(Strings.ImportNotEnoughSpace, DisplayNames.FormatSize(space.MissingBytes)), ToastKind.Error),
    };
}
