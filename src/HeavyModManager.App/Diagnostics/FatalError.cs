using HeavyModManager.App.Lang;
using HeavyModManager.Core.Diagnostics;
using System.Runtime.InteropServices;

namespace HeavyModManager.App.Diagnostics;

/// <summary>
/// Records the exception that is about to close the app, and tells the player where to find it.
/// </summary>
internal static partial class FatalError
{
    private const uint ErrorIcon = 0x10;

    public static void Report(object? sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
            Log.Error("The app has to close.", exception);

        // The app's own windows may be what's broken. Other systems have no message box that is always there.
        if (OperatingSystem.IsWindows())
            _ = MessageBox(0, DisplayNames.Format(Strings.FatalError, Log.Folder), Strings.AppTitle, ErrorIcon);
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint owner, string text, string caption, uint type);
}
