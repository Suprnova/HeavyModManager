using System.Globalization;
using System.Reflection;

namespace HeavyModManager.App;

/// <summary>
/// Version information the build stamps into the assembly.
/// </summary>
internal static class BuildInfo
{
    private static readonly Assembly Assembly = typeof(BuildInfo).Assembly;

    private static readonly string[] InformationalVersion =
        (Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty).Split('+');

    /// <summary>
    /// The release version, a date such as <c>2027.03.14</c>, or <c>0.0.0-dev</c> for a local build.
    /// </summary>
    public static string Version { get; } = InformationalVersion[0];

    /// <summary>
    /// The first seven characters of the built commit's hash, or <see langword="null"/> when built outside a git repository.
    /// </summary>
    public static string? Commit { get; } = InformationalVersion is [_, { Length: >= 7 } hash] ? hash[..7] : null;

    /// <summary>
    /// The built commit's date, or <see langword="null"/> when built outside a git repository.
    /// </summary>
    public static DateTimeOffset? Date { get; } =
        Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(static a => a.Key == "CommitDate")?.Value is { } value
        && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, out DateTimeOffset date)
            ? date
            : null;
}
