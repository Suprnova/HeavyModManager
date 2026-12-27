using System.Globalization;

namespace HeavyModManager.Core.Diagnostics;

/// <summary>
/// The log of one run of the app. Writing to it never throws, because a full drive is one of the things it has to survive.
/// </summary>
public sealed class LogFile : IDisposable
{
    private const string Extension = ".log";
    private const int KeptFiles = 10;

    private static readonly string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private readonly Lock gate = new();
    private readonly long maxLength;
    private StreamWriter? writer;

    private LogFile(StreamWriter writer, long maxLength)
    {
        this.writer = writer;
        this.maxLength = maxLength;
    }

    /// <summary>
    /// Starts a new file, and deletes all but the newest ones.
    /// </summary>
    /// <param name="folder">The full path of the folder for it, which doesn't have to exist yet.</param>
    /// <param name="maxLength">The length in bytes after which nothing more is written.</param>
    /// <returns>The file, or <see langword="null"/> if it can't be created.</returns>
    public static LogFile? TryCreate(string folder, long maxLength = 10 * 1024 * 1024)
    {
        try
        {
            Directory.CreateDirectory(folder);
            foreach (string old in Directory.GetFiles(folder, $"*{Extension}").OrderDescending(StringComparer.Ordinal).Skip(KeptFiles - 1))
                File.Delete(old);

            // The process ID tells apart two copies of the app that start at the same time.
            string name = string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{Environment.ProcessId}{Extension}");
            FileStream file = new(Path.Combine(folder, name), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            return new(new(file) { AutoFlush = true }, maxLength);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Adds an entry. The path of the player's home folder is shortened to <c>~</c>, because it holds their name and logs get shared.
    /// </summary>
    /// <param name="level">How serious it is.</param>
    /// <param name="message">What happened.</param>
    /// <param name="exception">The exception behind it, if any.</param>
    public void Write(string level, string message, Exception? exception = null)
    {
        // The code identifies an error whose message is in the player's language.
        string details = exception is null ? "" : $"{Environment.NewLine}(0x{exception.HResult:X8}) {exception}";
        string text = string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:HH:mm:ss.fff} {level} {message}{details}");
        if (home is not "")
            text = text.Replace(home, "~", OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

        lock (gate)
        {
            try
            {
                if (writer is null)
                    return;

                writer.WriteLine(text);
                if (writer.BaseStream.Length > maxLength)
                {
                    writer.WriteLine("The log is full.");
                    Close();
                }
            }
            catch (IOException)
            {
                // There is nowhere left to report this.
            }
        }
    }

    /// <summary>
    /// Closes the file. Later entries are dropped.
    /// </summary>
    public void Dispose()
    {
        lock (gate)
            Close();
    }

    private void Close()
    {
        try
        {
            writer?.Dispose();
        }
        catch (IOException)
        {
            // Whatever couldn't be written still can't be.
        }

        writer = null;
    }
}
