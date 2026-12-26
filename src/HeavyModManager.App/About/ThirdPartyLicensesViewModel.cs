using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Lang;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace HeavyModManager.App.About;

/// <summary>
/// Everything bundled with Heavy Mod Manager and its licenses: the packages the build lists, plus the
/// runtime, native libraries and font compiled in with them.
/// </summary>
internal sealed partial class ThirdPartyLicensesViewModel() : DialogViewModel(Strings.AboutThirdPartyLicenses)
{
    public IReadOnlyList<ThirdPartyPackage> Packages { get; } = Load();

    // A license's "Copyright (c) <year> <copyright holders>" line; each package shows its own copyright instead.
    [GeneratedRegex(@"^Copyright \(c\) <year> <[^>]+>\.?[ \t]*(\r?\n)+", RegexOptions.Multiline)]
    private static partial Regex CopyrightPlaceholder();

    // A line break inside a paragraph, which some license texts use to wrap at a fixed width.
    [GeneratedRegex(@"(?<=\S)[ \t]*\r?\n(?=\S)")]
    private static partial Regex HardWrap();

    private static string Tidy(string license) => HardWrap().Replace(CopyrightPlaceholder().Replace(license, string.Empty), " ");

    private static ThirdPartyPackage[] Load()
    {
        PackageLicense[] packages;
        using (Stream json = EmbeddedResource.Open("ThirdPartyLicenses.json"))
            packages = JsonSerializer.Deserialize(json, PackageLicenseContext.Default.PackageLicenseArray) ?? [];

        Dictionary<string, string> texts = [];
        string Text(string license) =>
            texts.TryGetValue(license, out string? text) ? text : texts[license] = Tidy(EmbeddedResource.ReadText($"Licenses/{license}.txt"));

        // Compiled in without a package of their own in the list. The build embeds their notices.
        ThirdPartyPackage[] bundled =
        [
            new(".NET runtime", Environment.Version.ToString(), "MIT", "Copyright (c) .NET Foundation and Contributors",
                $"{Text("MIT")}\n\n{EmbeddedResource.ReadText("Notices/DotNet.txt")}"),
            new("Skia and HarfBuzz native libraries", null, null, null, EmbeddedResource.ReadText("Notices/SkiaSharp.txt")),
            new("Inter font", null, "OFL-1.1", "Copyright 2020 The Inter Project Authors (https://github.com/rsms/inter)", Text("OFL-1.1")),
        ];

        return
        [
            .. packages
                .Select(p => new ThirdPartyPackage(p.PackageId, p.PackageVersion, p.License, p.Copyright, Text(p.License)))
                .Concat(bundled)
                .OrderBy(static p => p.Name, StringComparer.OrdinalIgnoreCase),
        ];
    }
}

internal sealed record ThirdPartyPackage(string Name, string? Version, string? License, string? Copyright, string LicenseText);

internal sealed record PackageLicense(string PackageId, string PackageVersion, string License, string? Copyright);

[JsonSerializable(typeof(PackageLicense[]))]
internal sealed partial class PackageLicenseContext : JsonSerializerContext;
