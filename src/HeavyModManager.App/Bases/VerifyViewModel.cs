using HeavyModManager.App.Lang;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;

namespace HeavyModManager.App.Bases;

/// <summary>
/// The check of every file of a base.
/// </summary>
internal sealed class VerifyViewModel(BaseCard card) : JobViewModel(text)
{
    private static readonly JobText text = new(
        Strings.VerifyRunning, Strings.VerifyProblem, Strings.VerifyProblemToast, Strings.VerifyAlreadyQueued, Strings.VerifyCancelled, Strings.VerifyFailed);

    public override string Name => card.Name;

    public override bool IsSame(JobViewModel other) => other is VerifyViewModel verify && verify.Id == Id;

    private string Id => card.Id;

    protected override async Task<Toast> RunAsync(BaseRepository repository, IProgress<FileProgress> progress, CancellationToken cancellationToken) =>
        card.DescribeProblem(await repository.VerifyAsync(Id, restoreFolder: true, progress, cancellationToken))
            ?? new(DisplayNames.Format(Strings.VerifySucceeded, Name), ToastKind.Success);
}
