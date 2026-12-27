using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Discs.GameCube;

namespace HeavyModManager.Core.Tests.Diagnostics;

public sealed class RefusalLogTests : IDisposable
{
    private readonly TempFolder folder = new();

    public void Dispose()
    {
        Log.File?.Dispose();
        Log.File = null;
        folder.Dispose();
    }

    [Fact]
    public void TryOpen_NotADisc_LogsTheCheckThatFailed()
    {
        string path = Path.Combine(folder.FullPath, "model.blend");
        File.WriteAllBytes(path, [.. "BLENDER-v300"u8, .. new byte[100]]);
        string logs = Path.Combine(folder.FullPath, "logs");
        Log.File = LogFile.TryCreate(logs);

        Assert.Null(GameCubeDisc.TryOpen(path));

        Log.File!.Dispose();
        string text = File.ReadAllText(Assert.Single(Directory.GetFiles(logs)));
        Assert.Contains("isn't a GameCube disc image: it starts with 424C454E4445522D, and has 00000000 at 0x1C instead of C2339F3D.", text, StringComparison.Ordinal);
    }
}
