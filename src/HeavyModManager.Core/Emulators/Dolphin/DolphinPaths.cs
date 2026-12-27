using Microsoft.Win32;
using System.Runtime.Versioning;

namespace HeavyModManager.Core.Emulators.Dolphin;

/// <summary>
/// Resolved user and config folders for Dolphin.
/// </summary>
/// <param name="UserFolder">The root user folder (containing <c>GameSettings</c>, etc.).</param>
/// <param name="ConfigFolder">The folder containing configuration files such as <c>RetroAchievements.ini</c>.</param>
internal sealed record DolphinPaths(string UserFolder, string ConfigFolder)
{
    /// <summary>
    /// Resolves Dolphin's user and config folders, using <paramref name="explicitUserFolder"/> when supplied.
    /// </summary>
    public static DolphinPaths Resolve(string executable, string? explicitUserFolder, DolphinEnvironment? environment = null)
    {
        if (explicitUserFolder is not null)
            return new(explicitUserFolder, Path.Combine(explicitUserFolder, "Config"));

        DolphinEnvironment env = environment ?? DolphinEnvironment.Current;
        string? exeFolder = Path.GetDirectoryName(executable);
        string portableUser = Path.Combine(exeFolder ?? "", "User");
        bool hasPortable = exeFolder is not null && env.FileExists(Path.Combine(exeFolder, "portable.txt"));

        if (env.IsWindows)
        {
            if (hasPortable || env.GetLocalUserConfig() is not 0)
                return new(portableUser, Path.Combine(portableUser, "Config"));

            if (env.GetUserConfigPath() is { Length: > 0 } registryPath)
                return new(registryPath, Path.Combine(registryPath, "Config"));

            string documents = Path.Combine(env.DocumentsFolder, "Dolphin Emulator");
            if (env.DirectoryExists(documents))
                return new(documents, Path.Combine(documents, "Config"));

            string appData = Path.Combine(env.AppDataFolder, "Dolphin Emulator");
            return new(appData, Path.Combine(appData, "Config"));
        }

        if (hasPortable)
            return new(portableUser, Path.Combine(portableUser, "Config"));

        if (env.GetEnvironmentVariable("DOLPHIN_EMU_USERPATH") is { Length: > 0 } envUserPath)
            return new(envUserPath, Path.Combine(envUserPath, "Config"));

        if (env.IsMacOS)
        {
            string macUser = Path.Combine(env.HomeFolder, "Library", "Application Support", "Dolphin");
            return new(macUser, Path.Combine(macUser, "Config"));
        }

        string legacy = Path.Combine(env.HomeFolder, ".dolphin-emu");
        if (env.DirectoryExists(legacy))
            return new(legacy, Path.Combine(legacy, "Config"));

        string dataHome = AbsoluteOrDefault(env.GetEnvironmentVariable("XDG_DATA_HOME"), Path.Combine(env.HomeFolder, ".local", "share"));
        string configHome = AbsoluteOrDefault(env.GetEnvironmentVariable("XDG_CONFIG_HOME"), Path.Combine(env.HomeFolder, ".config"));
        return new(Path.Combine(dataHome, "dolphin-emu"), Path.Combine(configHome, "dolphin-emu"));
    }

    private static string AbsoluteOrDefault(string? value, string fallback) =>
        value is { Length: > 0 } && Path.IsPathFullyQualified(value) ? value : fallback;
}

/// <summary>
/// Environment queries needed to resolve Dolphin's folders without mutating the registry or filesystem.
/// </summary>
internal sealed class DolphinEnvironment
{
    public static DolphinEnvironment Current { get; } = new();

    public bool IsWindows { get; init; } = OperatingSystem.IsWindows();

    public bool IsMacOS { get; init; } = OperatingSystem.IsMacOS();

    public string HomeFolder { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public string DocumentsFolder { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    public string AppDataFolder { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    public Func<string, string?> GetEnvironmentVariable { get; init; } = Environment.GetEnvironmentVariable;

    public Func<string, bool> FileExists { get; init; } = File.Exists;

    public Func<string, bool> DirectoryExists { get; init; } = Directory.Exists;

    public Func<int> GetLocalUserConfig { get; init; } = () => OperatingSystem.IsWindows() ? ReadLocalUserConfig() : 0;

    public Func<string?> GetUserConfigPath { get; init; } = () => OperatingSystem.IsWindows() ? ReadUserConfigPath() : null;

    [SupportedOSPlatform("windows")]
    private static int ReadLocalUserConfig()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Dolphin Emulator", writable: false);
        return key?.GetValue("LocalUserConfig") is int value ? value : 0;
    }

    [SupportedOSPlatform("windows")]
    private static string? ReadUserConfigPath()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Dolphin Emulator", writable: false);
        return key?.GetValue("UserConfigPath") as string;
    }
}
