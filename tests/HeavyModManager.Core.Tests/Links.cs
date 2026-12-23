using System.Diagnostics;

namespace HeavyModManager.Core.Tests;

internal static class Links
{
    // Windows needs special rights for a symbolic link, but not for a junction.
    public static async Task CreateAsync(string path, string target)
    {
        if (OperatingSystem.IsWindows())
            await Process.RunAndCaptureTextAsync("cmd", ["/c", "mklink", "/J", path, target], cancellationToken: TestContext.Current.CancellationToken);
        else
            Directory.CreateSymbolicLink(path, target);

        Assert.True(Directory.Exists(path));
    }
}
