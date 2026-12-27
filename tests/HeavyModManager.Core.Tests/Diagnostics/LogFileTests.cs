using HeavyModManager.Core.Diagnostics;

namespace HeavyModManager.Core.Tests.Diagnostics;

public sealed class LogFileTests : IDisposable
{
    private readonly TempFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void Write_Exception_AddsItsCodeAndDetails()
    {
        using LogFile log = LogFile.TryCreate(folder.FullPath)!;

        log.Write("ERROR", "The import failed.", new IOException("disk full", unchecked((int)0x80070070)));

        string text = ReadOnlyFile();
        Assert.Contains("ERROR The import failed.", text, StringComparison.Ordinal);
        Assert.Contains("(0x80070070) System.IO.IOException: disk full", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_PathInTheHomeFolder_HidesTheUserName()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        using LogFile log = LogFile.TryCreate(folder.FullPath)!;

        log.Write("INFO ", $"Opened \"{Path.Combine(home, "game.iso")}\".");

        Assert.Contains($"\"~{Path.DirectorySeparatorChar}game.iso\"", ReadOnlyFile(), StringComparison.Ordinal);
    }

    [Fact]
    public void Write_FullLog_StopsWriting()
    {
        using LogFile log = LogFile.TryCreate(folder.FullPath, maxLength: 10)!;

        log.Write("INFO ", "first");
        log.Write("INFO ", "second");

        string text = ReadOnlyFile();
        Assert.Contains("The log is full.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("second", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_AfterDispose_DoesNothing()
    {
        LogFile log = LogFile.TryCreate(folder.FullPath)!;
        log.Dispose();

        log.Write("INFO ", "late");

        Assert.Empty(ReadOnlyFile());
    }

    [Fact]
    public void TryCreate_ManyOldFiles_KeepsTheNewest()
    {
        for (int day = 10; day < 30; day++)
            File.WriteAllText(Path.Combine(folder.FullPath, $"2020-01-{day}_12-00-00_1.log"), "");

        using LogFile? log = LogFile.TryCreate(folder.FullPath);

        string[] names = [.. Directory.GetFiles(folder.FullPath).Select(file => Path.GetFileName(file)).Order(StringComparer.Ordinal)];
        Assert.Equal(10, names.Length);
        Assert.Equal("2020-01-21_12-00-00_1.log", names[0]);
    }

    [Fact]
    public void TryCreate_FolderCannotBeMade_ReturnsNull()
    {
        string file = Path.Combine(folder.FullPath, "file");
        File.WriteAllText(file, "");

        Assert.Null(LogFile.TryCreate(Path.Combine(file, "logs")));
    }

    private string ReadOnlyFile()
    {
        using FileStream file = new(Assert.Single(Directory.GetFiles(folder.FullPath)), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using StreamReader reader = new(file);
        return reader.ReadToEnd();
    }
}
