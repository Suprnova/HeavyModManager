using HeavyModManager.Core.Diagnostics;
using System.Diagnostics;

namespace HeavyModManager.App.Diagnostics;

/// <summary>
/// Copies what libraries write to <see cref="Trace"/> into the log. Avalonia reports its warnings there.
/// </summary>
internal sealed class TraceLog : TraceListener
{
    public override void Write(string? message) => WriteLine(message);

    public override void WriteLine(string? message)
    {
        // Bindings are checked by the compiler, and only warn here about values that aren't set yet.
        if (message?.StartsWith("[Binding]", StringComparison.Ordinal) is false)
            Log.Info($"Trace: {message}");
    }
}
