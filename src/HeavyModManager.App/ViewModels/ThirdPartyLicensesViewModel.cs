using HeavyModManager.App.Lang;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace HeavyModManager.App.ViewModels;

/// <summary>
/// The packages bundled with Heavy Mod Manager and their licenses, as the build generates them.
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

        Dictionary<string, string> texts = packages
            .Select(static p => p.License)
            .Distinct()
            .ToDictionary(static id => id, static id => Tidy(EmbeddedResource.ReadText($"Licenses/{id}.txt")));

        return [.. packages.Select(p => new ThirdPartyPackage(p.PackageId, p.PackageVersion, p.License, p.Copyright, texts[p.License]))];
    }
}

internal sealed record ThirdPartyPackage(string Name, string Version, string License, string? Copyright, string LicenseText);

internal sealed record PackageLicense(string PackageId, string PackageVersion, string License, string? Copyright);

[JsonSerializable(typeof(PackageLicense[]))]
internal sealed partial class PackageLicenseContext : JsonSerializerContext;
