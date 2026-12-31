using HeavyModManager.Core.Settings;
using System.Collections;

namespace HeavyModManager.App.Tests;

/// <summary>
/// Makes <see cref="DataFolderLocator.Check"/> wait, as it does for a drive that doesn't respond, when it's passed as the synced folders.
/// </summary>
internal sealed class SlowDrive : IReadOnlyList<string>, IDisposable
{
    private readonly ManualResetEventSlim response = new();

    public int Count => 0;

    public string this[int index] => throw new ArgumentOutOfRangeException(nameof(index));

    public void Respond() => response.Set();

    public void Dispose() => response.Dispose();

    // Gives up after a while, so that a caller that blocks fails its test instead of hanging it.
    public IEnumerator<string> GetEnumerator()
    {
        response.Wait(TimeSpan.FromSeconds(5));
        yield break;
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
