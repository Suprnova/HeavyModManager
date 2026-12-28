using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Builds;
using HeavyModManager.Core.Emulators;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Launching;
using HeavyModManager.Core.Storage;
using HeavyModManager.Core.Tests.Discs.GameCube;
using System.Diagnostics;

namespace HeavyModManager.Core.Tests.Launching;

public sealed class GameLauncherTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly BaseRepository baseRepository;

    public GameLauncherTests() => baseRepository = new(DataFolder, "readme", (_, disc) => $"{disc.Game}");

    private string DataFolder => Path.Combine(folder.FullPath, "data");

    public void Dispose() => folder.Dispose();

    [Fact]
    public async Task LaunchAsync_RunningProcess_IsInUseUntilItExits()
    {
        Base imported = await ImportAsync(new(zeroDolPadding: true, ("a.bin", [1, 2, 3], 0)));
        GameSetup setup = GameSetup.FromBase(imported);
        GameLauncher launcher = new(DataFolder);
        BuildRepository builds = new(DataFolder);
        FakeEmulator emulator = new(BuildKind.Folder, CreateWaitCommand());

        Launched first = Assert.IsType<Launched>(await launcher.LaunchAsync(setup, emulator, cancellationToken: TestContext.Current.CancellationToken));
        try
        {
            Assert.True(builds.IsAnyInUse());
            Assert.True(Directory.Exists(Path.Combine(DataFolder, "saves", setup.Id, emulator.Id)));

            Assert.IsType<AlreadyRunning>(await launcher.LaunchAsync(setup, emulator, cancellationToken: TestContext.Current.CancellationToken));
        }
        finally
        {
            StopEmulators();
            await first.Exited;
        }

        Assert.False(builds.IsAnyInUse());
        Launched again = Assert.IsType<Launched>(await launcher.LaunchAsync(setup, emulator, cancellationToken: TestContext.Current.CancellationToken));
        await again.Exited;
    }

    [Fact]
    public async Task LaunchAsync_MissingObject_ReturnsFilesMissing()
    {
        Base imported = await ImportAsync(new(zeroDolPadding: true, ("a.bin", [1, 2, 3], 0)));
        File.Delete(new ObjectStore(DataFolder).GetPath(imported.Manifest.Entries["files/a.bin"].Hash));
        GameLauncher launcher = new(DataFolder);

        LaunchResult result = await launcher.LaunchAsync(GameSetup.FromBase(imported), new FakeEmulator(BuildKind.Folder, CreateWaitCommand()), cancellationToken: TestContext.Current.CancellationToken);

        Assert.IsType<FilesMissing>(result);
    }

    [Theory]
    [InlineData(BuildKind.Folder)]
    [InlineData(BuildKind.OriginalImage)]
    public async Task LaunchAsync_FileEditedWhileRunning_IsLeftAlone(BuildKind kind)
    {
        // Without this file, an original image can't be written, so both kinds run a folder build.
        Base imported = await ImportAsync(new(zeroDolPadding: true, ("a.bin", [1, 2, 3], 0)));
        Manifest manifest = new(imported.Manifest.Entries.Where(pair => pair.Key != "sys/bi2.bin"));
        GameSetup setup = new(imported.Id, imported.Disc, manifest, isOriginalDisc: true, hasOwnSaves: false);
        GameLauncher launcher = new(DataFolder);
        FakeEmulator emulator = new(kind, CreateWaitCommand());
        string edited = Path.Combine(DataFolder, "builds", $"{BuildRepository.GetKey(manifest, BuildKind.Folder)}", "files", "a.bin");
        Launched first = Assert.IsType<Launched>(await launcher.LaunchAsync(setup, emulator, cancellationToken: TestContext.Current.CancellationToken));
        try
        {
            File.Delete(edited);
            await File.WriteAllBytesAsync(edited, [4, 5], TestContext.Current.CancellationToken);

            LaunchResult result = await launcher.LaunchAsync(setup, emulator, cancellationToken: TestContext.Current.CancellationToken);

            Assert.IsType<AlreadyRunning>(result);
            Assert.Equal([4, 5], await File.ReadAllBytesAsync(edited, TestContext.Current.CancellationToken));
        }
        finally
        {
            StopEmulators();
            await first.Exited;
        }
    }

    [Fact]
    public async Task LaunchAsync_ObjectMissingWhileRunning_ReturnsAlreadyRunning()
    {
        Base imported = await ImportAsync(new(zeroDolPadding: true, ("a.bin", [1, 2, 3], 0)));
        GameSetup setup = GameSetup.FromBase(imported);
        GameLauncher launcher = new(DataFolder);
        FakeEmulator emulator = new(BuildKind.Folder, CreateWaitCommand());
        Launched first = Assert.IsType<Launched>(await launcher.LaunchAsync(setup, emulator, cancellationToken: TestContext.Current.CancellationToken));
        try
        {
            File.Delete(new ObjectStore(DataFolder).GetPath(imported.Manifest.Entries["files/a.bin"].Hash));

            LaunchResult result = await launcher.LaunchAsync(setup, emulator, cancellationToken: TestContext.Current.CancellationToken);

            Assert.IsType<AlreadyRunning>(result);
        }
        finally
        {
            StopEmulators();
            await first.Exited;
        }
    }

    [Fact]
    public async Task LaunchAsync_ProcessThatCannotStart_IsRefusedAndNotInUse()
    {
        Base imported = await ImportAsync(new(zeroDolPadding: true, ("a.bin", [1, 2, 3], 0)));
        GameLauncher launcher = new(DataFolder);
        BuildRepository builds = new(DataFolder);
        string missing = Path.Combine(folder.FullPath, "no-such-emulator.exe");

        LaunchResult result = await launcher.LaunchAsync(GameSetup.FromBase(imported), new FakeEmulator(BuildKind.Folder, new(missing)), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new LaunchRefused(LaunchProblem.EmulatorNotStarted), result);
        Assert.False(builds.IsAnyInUse());
    }

    [Fact]
    public async Task LaunchAsync_InvalidOriginalImage_FallsBackToFolderBuild()
    {
        Base imported = await ImportAsync(new(zeroDolPadding: true, ("a.bin", [1, 2, 3], 0)));
        Manifest broken = new(imported.Manifest.Entries.Where(pair => !pair.Key.Equals("sys/bi2.bin", StringComparison.OrdinalIgnoreCase)));
        GameSetup setup = new(imported.Id, imported.Disc, broken, isOriginalDisc: true, hasOwnSaves: false);
        GameLauncher launcher = new(DataFolder);
        FakeEmulator emulator = new(BuildKind.OriginalImage, CreateWaitCommand());
        StopEmulators();

        Launched launched = Assert.IsType<Launched>(await launcher.LaunchAsync(setup, emulator, cancellationToken: TestContext.Current.CancellationToken));
        await launched.Exited;

        Assert.Equal(BuildKind.Folder, emulator.LastBuildKind);
    }

    [Fact]
    public async Task LaunchAsync_PlatformTheEmulatorCannotRun_Throws()
    {
        GameSetup setup = new("bfbb-ps2-usa-12345678", new(Game.Bfbb, Platform.PlayStation2, Region.Usa, 0, "SLUS-20680"), new([]), isOriginalDisc: false, hasOwnSaves: false);
        GameLauncher launcher = new(DataFolder);

        await Assert.ThrowsAsync<ArgumentException>(() => launcher.LaunchAsync(setup, new FakeEmulator(BuildKind.Folder, CreateWaitCommand()), cancellationToken: TestContext.Current.CancellationToken));
    }

    private async Task<Base> ImportAsync(GameCubeImage image)
    {
        string path = Path.Combine(folder.FullPath, $"{Guid.NewGuid():N}.iso");
        await File.WriteAllBytesAsync(path, image.ToArray(), TestContext.Current.CancellationToken);
        return Assert.IsType<Imported>(await baseRepository.ImportAsync(path, cancellationToken: TestContext.Current.CancellationToken)).Base;
    }

    /// <summary>
    /// Creates a command that runs until <see cref="StopEmulators"/>, or exits at once after it.
    /// </summary>
    private ProcessStartInfo CreateWaitCommand()
    {
        ProcessStartInfo startInfo = OperatingSystem.IsWindows()
            ? new("cmd.exe") { ArgumentList = { "/c", "for /l %i in (0,0,1) do @if exist stop (exit) else (ping -n 2 127.0.0.1 >nul)" } }
            : new("sh") { ArgumentList = { "-c", "until [ -e stop ]; do sleep 0.05; done" } };
        startInfo.UseShellExecute = false;
        startInfo.WorkingDirectory = folder.FullPath;
        return startInfo;
    }

    private void StopEmulators() => File.WriteAllBytes(Path.Combine(folder.FullPath, "stop"), []);

    private sealed class FakeEmulator(BuildKind kind, ProcessStartInfo startInfo) : IEmulator
    {
        public string Id => "fake";

        public BuildKind? LastBuildKind { get; private set; }

        public bool Supports(Platform platform) => platform is Platform.GameCube;

        public BuildKind GetBuildKind(GameSetup setup) => kind;

        public PrepareResult Prepare(GameSetup setup, Build build, string? savesFolder)
        {
            LastBuildKind = build.Kind;
            return new Ready(startInfo, []);
        }
    }
}
