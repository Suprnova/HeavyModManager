using HeavyModManager.App.Launching;
using HeavyModManager.Core.Settings;

namespace HeavyModManager.App.Tests.Launching;

/// <summary>
/// Makes a player for tests that don't play anything.
/// </summary>
internal static class TestPlayer
{
    public static GamePlayer Create() => new(
        "",
        (_, _) => throw new NotSupportedException(),
        new(new SettingsFile(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())), () => Task.FromResult<string?>(null), _ => { }),
        _ => { },
        _ => { },
        () => { },
        () => { },
        () => { });
}
