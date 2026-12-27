using HeavyModManager.Core.Builds;
using HeavyModManager.Core.Emulators;
using HeavyModManager.Core.Emulators.Dolphin;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;

namespace HeavyModManager.Core.Tests.Emulators.Dolphin;

public sealed class DolphinEmulatorTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly DiscId disc = new(Game.Bfbb, Platform.GameCube, Region.Usa, 0, "GQPE78");
    private readonly Manifest manifest = new([]);

    private string ExePath => Path.Combine(folder.FullPath, "Dolphin.exe");

    private string UserFolder => Path.Combine(folder.FullPath, "User");

    public void Dispose() => folder.Dispose();

    [Fact]
    public void FindExecutable_MacAppBundle_ReturnsTheExecutableInside() =>
        Assert.Equal(Path.Combine("Dolphin.app", "Contents", "MacOS", "Dolphin"), DolphinEmulator.FindExecutable("Dolphin.app/"));

    [Fact]
    public void FindExecutable_File_ReturnsIt() => Assert.Equal(ExePath, DolphinEmulator.FindExecutable(ExePath));

    [Fact]
    public void Prepare_FolderBuildWithOwnSavesAndUserFolder_ProducesExpectedArguments()
    {
        CreateExe();
        DolphinEmulator dolphin = new(ExePath, UserFolder);
        GameSetup setup = new("bfbb-gc-usa-12345678", disc, manifest, isOriginalDisc: false, hasOwnSaves: true);
        Build build = CreateBuild(BuildKind.Folder, Path.Combine(folder.FullPath, "sys", "main.dol"));
        string saves = Path.Combine(folder.FullPath, "saves");

        Ready ready = Assert.IsType<Ready>(dolphin.Prepare(setup, build, saves));

        Assert.Equal(
            ["-b", "-u", UserFolder, "-C", "Achievements.Achievements.Enabled=False", "-C", "Dolphin.Core.SlotA=8", "-C", $"Dolphin.Core.GCIFolderAPathOverride={saves}", "-e", build.LaunchPath],
            ready.StartInfo.ArgumentList);
        Assert.Empty(ready.Warnings);
    }

    [Fact]
    public void Prepare_ImageBuildWithoutOwnSaves_ProducesExpectedArguments()
    {
        CreateExe();
        DolphinEmulator dolphin = new(ExePath);
        GameSetup setup = new("bfbb-gc-usa-12345678", disc, manifest, isOriginalDisc: true, hasOwnSaves: false);
        Build build = CreateBuild(BuildKind.OriginalImage, Path.Combine(folder.FullPath, "game.iso"));

        Ready ready = Assert.IsType<Ready>(dolphin.Prepare(setup, build, savesFolder: null));

        Assert.Equal(["-b", "-e", build.LaunchPath], ready.StartInfo.ArgumentList);
        Assert.Empty(ready.Warnings);
    }

    [Fact]
    public void Prepare_WithMainWindow_OnlyLeavesOutBatchMode()
    {
        CreateExe();
        DolphinEmulator dolphin = new(ExePath) { ShowsMainWindow = true };
        GameSetup setup = new("bfbb-gc-usa-12345678", disc, manifest, isOriginalDisc: false, hasOwnSaves: false);
        Build build = CreateBuild(BuildKind.Folder, Path.Combine(folder.FullPath, "sys", "main.dol"));

        Ready ready = Assert.IsType<Ready>(dolphin.Prepare(setup, build, savesFolder: null));

        Assert.Equal(["-C", "Achievements.Achievements.Enabled=False", "-e", build.LaunchPath], ready.StartInfo.ArgumentList);
    }

    [Fact]
    public void Prepare_FolderBuildWhenAchievementsOn_AlwaysTurnsAchievementsOff()
    {
        CreateExe();
        WriteIni(Path.Combine(UserFolder, "Config", "RetroAchievements.ini"), "[Achievements]\nEnabled = True\n");
        DolphinEmulator dolphin = new(ExePath, UserFolder);
        GameSetup setup = new("bfbb-gc-usa-12345678", disc, manifest, isOriginalDisc: true, hasOwnSaves: false);
        Build build = CreateBuild(BuildKind.Folder, Path.Combine(folder.FullPath, "sys", "main.dol"));

        Ready ready = Assert.IsType<Ready>(dolphin.Prepare(setup, build, savesFolder: null));

        Assert.Equal(["-b", "-u", UserFolder, "-C", "Achievements.Achievements.Enabled=False", "-e", build.LaunchPath], ready.StartInfo.ArgumentList);
    }

    [Fact]
    public void GetBuildKind_RespectsOriginalDiscAndAchievementsSetting()
    {
        CreateExe();
        WriteIni(Path.Combine(UserFolder, "Config", "RetroAchievements.ini"), "[Achievements]\nEnabled = True\n");
        DolphinEmulator dolphin = new(ExePath, UserFolder);

        Assert.Equal(BuildKind.OriginalImage, dolphin.GetBuildKind(new("bfbb-gc-usa-12345678", disc, manifest, isOriginalDisc: true, hasOwnSaves: false)));
        Assert.Equal(BuildKind.Folder, dolphin.GetBuildKind(new("bfbb-gc-usa-12345678", disc, manifest, isOriginalDisc: false, hasOwnSaves: false)));

        WriteIni(Path.Combine(UserFolder, "Config", "RetroAchievements.ini"), "[Achievements]\nEnabled = False\n");
        Assert.Equal(BuildKind.Folder, dolphin.GetBuildKind(new("bfbb-gc-usa-12345678", disc, manifest, isOriginalDisc: true, hasOwnSaves: false)));
    }

    [Theory]
    [InlineData(true, true, BuildKind.OriginalImage)]
    [InlineData(true, false, BuildKind.Folder)]
    [InlineData(false, true, BuildKind.Folder)]
    public void GetBuildKind_AchievementsOff_UsesAnImageIfTheyCanBeTurnedOn(bool showsMainWindow, bool hasAchievements, BuildKind expected)
    {
        DolphinEmulator dolphin = new(ExePath, UserFolder) { ShowsMainWindow = showsMainWindow };
        GameSetup setup = new("bfbb-gc-usa-12345678", disc, manifest, isOriginalDisc: true, hasOwnSaves: false) { HasAchievements = hasAchievements };

        Assert.Equal(expected, dolphin.GetBuildKind(setup));
    }

    [Fact]
    public void Prepare_ImageBuildWithMainWindow_LeavesAchievementsToThePlayer()
    {
        CreateExe();
        DolphinEmulator dolphin = new(ExePath) { ShowsMainWindow = true };
        GameSetup setup = new("bfbb-gc-usa-12345678", disc, manifest, isOriginalDisc: true, hasOwnSaves: false) { HasAchievements = true };
        Build build = CreateBuild(BuildKind.OriginalImage, Path.Combine(folder.FullPath, "game.iso"));

        Ready ready = Assert.IsType<Ready>(dolphin.Prepare(setup, build, savesFolder: null));

        Assert.Equal(["-e", build.LaunchPath], ready.StartInfo.ArgumentList);
    }

    [Fact]
    public void Prepare_SavesPathWithEquals_RefusesWithUnsupportedSavesPath()
    {
        CreateExe();
        DolphinEmulator dolphin = new(ExePath, UserFolder);
        GameSetup setup = new("bfbb-gc-usa-12345678", disc, manifest, isOriginalDisc: false, hasOwnSaves: true);
        Build build = CreateBuild(BuildKind.Folder, Path.Combine(folder.FullPath, "sys", "main.dol"));

        Refused refused = Assert.IsType<Refused>(dolphin.Prepare(setup, build, Path.Combine(folder.FullPath, "a=b")));

        Assert.Equal(LaunchProblem.UnsupportedSavesPath, refused.Problem);
    }

    [Fact]
    public void Prepare_MissingExecutable_RefusesWithEmulatorMissing()
    {
        DolphinEmulator dolphin = new(ExePath, UserFolder);
        GameSetup setup = new("bfbb-gc-usa-12345678", disc, manifest, isOriginalDisc: false, hasOwnSaves: false);
        Build build = CreateBuild(BuildKind.Folder, Path.Combine(folder.FullPath, "sys", "main.dol"));

        Refused refused = Assert.IsType<Refused>(dolphin.Prepare(setup, build, savesFolder: null));

        Assert.Equal(LaunchProblem.EmulatorMissing, refused.Problem);
    }

    [Theory]
    [InlineData("G.ini", "[Core]", "SlotA")]
    [InlineData("GQP.ini", "[dolphin.core]", "slota")]
    [InlineData("GQPE78.ini", "[Core] ; mine", "GCIFolderAPathOverride")]
    [InlineData("GQPE78r0.ini", "[Dolphin.Core]", "gcifolderapathoverride")]
    public void Prepare_ConflictingGameSettingsIni_WarnsSavesNotSeparate(string fileName, string header, string key)
    {
        CreateExe();
        WriteIni(Path.Combine(UserFolder, "GameSettings", fileName), $"# comment\n{header}\n; comment\n{key} = 1\n");
        DolphinEmulator dolphin = new(ExePath, UserFolder);
        GameSetup setup = new("bfbb-gc-usa-12345678", disc, manifest, isOriginalDisc: false, hasOwnSaves: true);
        Build build = CreateBuild(BuildKind.Folder, Path.Combine(folder.FullPath, "sys", "main.dol"));

        Ready ready = Assert.IsType<Ready>(dolphin.Prepare(setup, build, Path.Combine(folder.FullPath, "saves")));

        Assert.Equal([LaunchWarning.SavesNotSeparate], ready.Warnings);
    }

    [Fact]
    public void DolphinPaths_WindowsOrder_FollowsSpecification()
    {
        string exe = @"C:\Apps\Dolphin.exe";
        string portable = Path.Combine(Path.GetDirectoryName(exe)!, "User");
        string regPath = @"D:\CustomDolphin";
        string docs = @"C:\Users\Player\Documents";
        string appData = @"C:\Users\Player\AppData\Roaming";

        DolphinEnvironment withPortable = new() { IsWindows = true, FileExists = path => path.EndsWith("portable.txt", StringComparison.OrdinalIgnoreCase), DocumentsFolder = docs, AppDataFolder = appData };
        Assert.Equal(portable, DolphinPaths.Resolve(exe, null, withPortable).UserFolder);

        DolphinEnvironment withLocalConfig = new() { IsWindows = true, FileExists = _ => false, GetLocalUserConfig = () => 1, DocumentsFolder = docs, AppDataFolder = appData };
        Assert.Equal(portable, DolphinPaths.Resolve(exe, null, withLocalConfig).UserFolder);

        DolphinEnvironment withRegistryPath = new() { IsWindows = true, FileExists = _ => false, GetLocalUserConfig = () => 0, GetUserConfigPath = () => regPath, DocumentsFolder = docs, AppDataFolder = appData };
        Assert.Equal(regPath, DolphinPaths.Resolve(exe, null, withRegistryPath).UserFolder);

        DolphinEnvironment withDocuments = new() { IsWindows = true, FileExists = _ => false, GetLocalUserConfig = () => 0, GetUserConfigPath = () => null, DocumentsFolder = docs, AppDataFolder = appData, DirectoryExists = path => path == Path.Combine(docs, "Dolphin Emulator") };
        Assert.Equal(Path.Combine(docs, "Dolphin Emulator"), DolphinPaths.Resolve(exe, null, withDocuments).UserFolder);

        DolphinEnvironment fallback = new() { IsWindows = true, FileExists = _ => false, GetLocalUserConfig = () => 0, GetUserConfigPath = () => null, DocumentsFolder = docs, AppDataFolder = appData, DirectoryExists = _ => false };
        Assert.Equal(Path.Combine(appData, "Dolphin Emulator"), DolphinPaths.Resolve(exe, null, fallback).UserFolder);
    }

    [Fact]
    public void DolphinPaths_LinuxAndMacOrder_FollowsSpecification()
    {
        string exe = Path.Combine(folder.FullPath, "dolphin-emu");
        string home = Path.Combine(folder.FullPath, "home");

        DolphinEnvironment macPortable = new() { IsWindows = false, IsMacOS = true, HomeFolder = home, FileExists = path => path.EndsWith("portable.txt", StringComparison.Ordinal) };
        Assert.Equal(Path.Combine(folder.FullPath, "User"), DolphinPaths.Resolve(exe, null, macPortable).UserFolder);

        DolphinEnvironment macEnv = new() { IsWindows = false, IsMacOS = true, HomeFolder = home, FileExists = _ => false, GetEnvironmentVariable = name => name == "DOLPHIN_EMU_USERPATH" ? "/custom" : null };
        Assert.Equal("/custom", DolphinPaths.Resolve(exe, null, macEnv).UserFolder);

        DolphinEnvironment macDefault = new() { IsWindows = false, IsMacOS = true, HomeFolder = home, FileExists = _ => false, GetEnvironmentVariable = _ => null };
        Assert.Equal(Path.Combine(home, "Library", "Application Support", "Dolphin"), DolphinPaths.Resolve(exe, null, macDefault).UserFolder);

        DolphinEnvironment linuxLegacy = new() { IsWindows = false, IsMacOS = false, HomeFolder = home, FileExists = _ => false, GetEnvironmentVariable = _ => null, DirectoryExists = path => path == Path.Combine(home, ".dolphin-emu") };
        Assert.Equal(Path.Combine(home, ".dolphin-emu"), DolphinPaths.Resolve(exe, null, linuxLegacy).UserFolder);

        string xdgData = Path.Combine(folder.FullPath, "xdg-data");
        string xdgConfig = Path.Combine(folder.FullPath, "xdg-config");
        DolphinEnvironment linuxXdg = new()
        {
            IsWindows = false,
            IsMacOS = false,
            HomeFolder = home,
            FileExists = _ => false,
            DirectoryExists = _ => false,
            GetEnvironmentVariable = name => name switch
            {
                "XDG_DATA_HOME" => xdgData,
                "XDG_CONFIG_HOME" => xdgConfig,
                _ => null,
            },
        };
        DolphinPaths resolved = DolphinPaths.Resolve(exe, null, linuxXdg);
        Assert.Equal(Path.Combine(xdgData, "dolphin-emu"), resolved.UserFolder);
        Assert.Equal(Path.Combine(xdgConfig, "dolphin-emu"), resolved.ConfigFolder);

        DolphinEnvironment linuxRelativeXdg = new()
        {
            IsWindows = false,
            IsMacOS = false,
            HomeFolder = home,
            FileExists = _ => false,
            DirectoryExists = _ => false,
            GetEnvironmentVariable = name => name is "XDG_DATA_HOME" or "XDG_CONFIG_HOME" ? "relative/path" : null,
        };
        DolphinPaths defaults = DolphinPaths.Resolve(exe, null, linuxRelativeXdg);
        Assert.Equal(Path.Combine(home, ".local", "share", "dolphin-emu"), defaults.UserFolder);
        Assert.Equal(Path.Combine(home, ".config", "dolphin-emu"), defaults.ConfigFolder);
    }

    private void CreateExe() => File.WriteAllBytes(ExePath, []);

    private static void WriteIni(string path, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents);
    }

    private Build CreateBuild(BuildKind kind, string launchPath) => new(default, kind, folder.FullPath, launchPath, Path.Combine(folder.FullPath, "build.lock"));
}
