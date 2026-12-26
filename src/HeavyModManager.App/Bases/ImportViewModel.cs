using HeavyModManager.App.Lang;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;

namespace HeavyModManager.App.Bases;

/// <summary>
/// The import of one disc image or extracted folder, or the repair of a base with it.
/// </summary>
/// <param name="source">The path of the image or folder.</param>
/// <param name="repairs">The base to repair with it, or <see langword="null"/> to import it.</param>
internal sealed class ImportViewModel(string source, BaseCard? repairs) : JobViewModel(repairs is null ? importText : repairText)
{
    private static readonly JobText importText = new(
        Strings.ImportRunning, Strings.ImportNotDone, Strings.ImportNotDoneFile, Strings.ImportAlreadyQueued, Strings.ImportCancelled, Strings.ImportFailed);

    private static readonly JobText repairText = new(
        Strings.RepairRunning, Strings.RepairNotDone, Strings.RepairNotDoneGame, Strings.RepairAlreadyQueued, Strings.RepairCancelled, Strings.RepairFailed);

    private readonly string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));

    public override string Name => repairs?.Name ?? Path.GetFileName(path);

    private string? RepairedId => repairs?.Id;

    public override bool IsSame(JobViewModel other) =>
        other is ImportViewModel import
        && import.RepairedId == RepairedId
        && (repairs is not null || string.Equals(path, import.path, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase));

    protected override async Task<Toast> RunAsync(BaseRepository repository, IProgress<FileProgress> progress, CancellationToken cancellationToken) =>
        Describe(repairs is null
            ? await repository.ImportAsync(path, progress, cancellationToken)
            : await repository.RepairAsync(repairs.Id, path, progress, cancellationToken));

    private Toast Describe(ImportResult result) => result switch
    {
        Imported imported => new(DisplayNames.Format(Strings.ImportSucceeded, imported.Base.Name), ToastKind.Success),
        Repaired repaired => new(DisplayNames.Format(Strings.ImportRepaired, repaired.Base.Name), ToastKind.Success),
        AlreadyImported existing => new(DisplayNames.Format(Strings.ImportAlreadyImported, existing.Base.Name), ToastKind.Info),
        WrongDisc => new(DisplayNames.Format(Strings.RepairWrongDisc, Name), ToastKind.Error),
        UnsupportedFormat => new(Strings.ImportUnsupportedFormat, ToastKind.Error),
        OwnFolder => new(Strings.ImportOwnFolder, ToastKind.Error),
        NotAGame => new(Strings.ImportNotAGame, ToastKind.Error),
        Damaged => new(Strings.ImportDamaged, ToastKind.Error),
        NewerFormat => new(Strings.ImportNewerFormat, ToastKind.Error),
        NotEnoughSpace space => new(DisplayNames.Format(Strings.ImportNotEnoughSpace, DisplayNames.FormatSize(space.MissingBytes)), ToastKind.Error),
    };
}
