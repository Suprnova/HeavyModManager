using HeavyModManager.Core.Storage;

namespace HeavyModManager.Core.Tests.Storage;

public sealed class DataFolderLockTests : IDisposable
{
    private readonly TempFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void TryAcquire_AlreadyHeld_ReturnsNull()
    {
        using DataFolderLock? held = DataFolderLock.TryAcquire(folder.FullPath);

        using DataFolderLock? second = DataFolderLock.TryAcquire(folder.FullPath);

        Assert.NotNull(held);
        Assert.Null(second);
    }

    [Fact]
    public void TryAcquire_AfterRelease_ReturnsTheLock()
    {
        DataFolderLock.TryAcquire(folder.FullPath)!.Dispose();

        using DataFolderLock? second = DataFolderLock.TryAcquire(folder.FullPath);

        Assert.NotNull(second);
    }

    [Fact]
    public void TryAcquire_AnotherDataFolderHeld_ReturnsTheLock()
    {
        using TempFolder other = new();
        using DataFolderLock? held = DataFolderLock.TryAcquire(other.FullPath);

        using DataFolderLock? acquired = DataFolderLock.TryAcquire(folder.FullPath);

        Assert.NotNull(acquired);
    }

    [Fact]
    public async Task AcquireAsync_AlreadyHeld_WaitsForTheRelease()
    {
        DataFolderLock held = DataFolderLock.TryAcquire(folder.FullPath)!;

        Task<DataFolderLock> waiting = DataFolderLock.AcquireAsync(folder.FullPath, TestContext.Current.CancellationToken);
        Assert.False(waiting.IsCompleted);
        held.Dispose();

        using DataFolderLock acquired = await waiting.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Null(DataFolderLock.TryAcquire(folder.FullPath));
    }

    [Fact]
    public async Task AcquireAsync_CancelledWhileWaiting_Throws()
    {
        using DataFolderLock? held = DataFolderLock.TryAcquire(folder.FullPath);
        using CancellationTokenSource cancellation = new();

        Task<DataFolderLock> waiting = DataFolderLock.AcquireAsync(folder.FullPath, cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }
}
