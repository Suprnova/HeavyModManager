using HeavyModManager.Core.Settings;

namespace HeavyModManager.Core.Diagnostics;

/// <summary>
/// Records what the app does and every exception it catches, so that a problem on another computer can be understood from the file.
/// </summary>
/// <remarks>
/// Every <see langword="catch"/> block writes here, except one that throws again: whoever catches that exception writes it.
/// A check that refuses a file without an exception writes why.
/// </remarks>
public static class Log
{
    /// <summary>
    /// The full path of the folder that holds the log files. It doesn't depend on the data folder, which can be what's broken.
    /// </summary>
    public static string Folder { get; } = Path.Combine(DataFolderLocator.LocalFolder, "logs");

    /// <summary>
    /// The file to write to, or <see langword="null"/> to write nothing.
    /// </summary>
    public static LogFile? File { get; set; }

    /// <summary>
    /// Records something that happened as it should.
    /// </summary>
    /// <param name="message">What happened.</param>
    public static void Info(string message) => File?.Write("INFO ", message);

    /// <summary>
    /// Records a problem that the app can carry on after, such as a file it can't use.
    /// </summary>
    /// <param name="message">What didn't work, and which check failed if there is no exception to tell.</param>
    /// <param name="exception">The exception behind it, if any.</param>
    public static void Warn(string message, Exception? exception = null) => File?.Write("WARN ", message, exception);

    /// <summary>
    /// Records an exception that stopped what the player wanted to do.
    /// </summary>
    /// <param name="message">What didn't work.</param>
    /// <param name="exception">Why.</param>
    public static void Error(string message, Exception exception) => File?.Write("ERROR", message, exception);
}
