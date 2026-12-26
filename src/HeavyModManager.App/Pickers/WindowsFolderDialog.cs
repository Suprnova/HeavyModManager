using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;

namespace HeavyModManager.App.Pickers;

/// <summary>
/// The Windows folder dialog, which also accepts a library and returns the folder that the library saves to.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class WindowsFolderDialog
{
    private const uint PickFolders = 0x20;
    private const uint DoNotAddToRecent = 0x02000000;
    private const uint FileSystemPath = 0x80058000;
    private const int DetectSaveFolder = 1;
    private const int InProcessServer = 1;
    private const int Cancelled = unchecked((int)0x800704C7);

    private static readonly Guid fileOpenDialogClass = new("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7");
    private static readonly Guid shellLibraryClass = new("D9B3211D-E57F-4426-AAEF-30A806ADD397");

    /// <summary>
    /// Shows the dialog on a thread of its own, so the window keeps drawing.
    /// </summary>
    /// <param name="owner">The handle of the window it belongs to.</param>
    /// <param name="title">The dialog's title.</param>
    /// <returns>The full path of the chosen folder, or <see langword="null"/> if the player cancelled.</returns>
    public static Task<string?> ShowAsync(nint owner, string title)
    {
        TaskCompletionSource<string?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Thread thread = new(() =>
        {
            try
            {
                result.SetResult(Show(owner, title));
            }
            catch (Exception exception) when (exception is COMException or UnauthorizedAccessException)
            {
                result.SetException(exception);
            }
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }

    private static string? Show(nint owner, string title)
    {
        IFileDialog dialog = Create<IFileDialog>(fileOpenDialogClass);
        try
        {
            dialog.SetOptions(dialog.GetOptions() | PickFolders | DoNotAddToRecent);
            dialog.SetTitle(title);

            // Asks again after a choice that has no path, such as a folder on a phone.
            while (true)
            {
                int outcome = dialog.Show(owner);
                if (outcome is Cancelled)
                    return null;

                Marshal.ThrowExceptionForHR(outcome);
                IShellItem chosen = dialog.GetResult();
                try
                {
                    if (GetPath(chosen) is { } path)
                        return path;
                }
                finally
                {
                    Release(chosen);
                }
            }
        }
        finally
        {
            Release(dialog);
        }
    }

    /// <summary>
    /// Finds the path of a folder, or of the folder that a library saves to.
    /// </summary>
    internal static string? GetPath(IShellItem item)
    {
        IShellLibrary library = Create<IShellLibrary>(shellLibraryClass);
        try
        {
            if (library.LoadLibraryFromItem(item, mode: 0) < 0)
                return GetFileSystemPath(item);

            if (library.GetDefaultSaveFolder(DetectSaveFolder, typeof(IShellItem).GUID, out IShellItem? folder) < 0 || folder is null)
                return null;

            try
            {
                return GetFileSystemPath(folder);
            }
            finally
            {
                Release(folder);
            }
        }
        finally
        {
            Release(library);
        }
    }

    private static string? GetFileSystemPath(IShellItem item) => item.GetDisplayName(FileSystemPath, out string? path) < 0 ? null : path;

    private static T Create<T>(in Guid classId) where T : class
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(classId, 0, InProcessServer, typeof(T).GUID, out object created));
        return (T)created;
    }

    // Shell objects have to be released on the thread that made them, which the garbage collector wouldn't do.
    private static void Release(object value) => ((ComObject)value).FinalRelease();

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(
        in Guid classId,
        nint outer,
        int context,
        in Guid interfaceId,
        [MarshalUsing(typeof(UniqueComInterfaceMarshaller<object>))] out object created);
}

// Methods the app doesn't call are placeholders that keep the others in their places.
[GeneratedComInterface]
[Guid("42F85136-DB7E-439C-85F1-E4075D135FC8")]
internal partial interface IFileDialog
{
    [PreserveSig]
    int Show(nint owner);

    void SetFileTypes();
    void SetFileTypeIndex();
    void GetFileTypeIndex();
    void Advise();
    void Unadvise();

    void SetOptions(uint options);

    uint GetOptions();

    void SetDefaultFolder();
    void SetFolder();
    void GetFolder();
    void GetCurrentSelection();
    void SetFileName();
    void GetFileName();

    void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);

    void SetOkButtonLabel();
    void SetFileNameLabel();

    [return: MarshalUsing(typeof(UniqueComInterfaceMarshaller<IShellItem>))]
    IShellItem GetResult();
}

[GeneratedComInterface]
[Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
internal partial interface IShellItem
{
    void BindToHandler();
    void GetParent();

    [PreserveSig]
    int GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string? name);
}

[GeneratedComInterface]
[Guid("11A66EFA-382E-451A-9234-1E0E12EF3085")]
internal partial interface IShellLibrary
{
    [PreserveSig]
    int LoadLibraryFromItem(IShellItem item, uint mode);

    void LoadLibraryFromKnownFolder();
    void AddFolder();
    void RemoveFolder();
    void GetFolders();
    void ResolveFolder();

    [PreserveSig]
    int GetDefaultSaveFolder(int type, in Guid interfaceId, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IShellItem>))] out IShellItem? folder);
}
