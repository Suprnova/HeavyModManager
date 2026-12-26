using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Lang;

namespace HeavyModManager.App.About;

/// <summary>
/// Heavy Mod Manager's own license.
/// </summary>
internal sealed class LicenseViewModel() : DialogViewModel(Strings.AboutLicenseName)
{
    public string Text { get; } = EmbeddedResource.ReadText("LICENSE");
}
