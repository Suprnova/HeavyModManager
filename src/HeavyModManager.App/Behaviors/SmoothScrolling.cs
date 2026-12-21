using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using System.Runtime.CompilerServices;

namespace HeavyModManager.App.Behaviors;

/// <summary>
/// Eases mouse-wheel scrolling in every <see cref="ScrollViewer"/>, instead of jumping a notch at a time.
/// </summary>
/// <remarks>
/// Only whole wheel notches are eased. Touchpads and high-resolution wheels already scroll in small steps,
/// so their input keeps the default handling, as does a wheel with a modifier key held.
/// </remarks>
internal static class SmoothScrolling
{
    // ScrollViewer's own distance per notch.
    private const double NotchDistance = 50;

    // How quickly the offset closes on its target: about 63% of the remaining distance each period.
    private const double TimeConstantMs = 60;

    private static readonly ConditionalWeakTable<ScrollViewer, Animation> Animations = [];

    /// <summary>
    /// Starts easing wheel scrolling in every <see cref="ScrollViewer"/> in the app.
    /// </summary>
    public static void Enable() =>
        InputElement.PointerWheelChangedEvent.AddClassHandler<ScrollViewer>(OnWheel, RoutingStrategies.Tunnel);

    private static void OnWheel(ScrollViewer viewer, PointerWheelEventArgs e)
    {
        // Tunnelling reaches outer viewers first, so leave the wheel to the innermost one.
        if (e.Delta is not { X: 0, Y: var notches }
            || notches != Math.Round(notches)
            || e.KeyModifiers is not KeyModifiers.None
            || (e.Source as Visual)?.FindAncestorOfType<ScrollViewer>(includeSelf: true) != viewer)
            return;

        if (Animations.GetValue(viewer, static v => new Animation(v)).ScrollBy(-notches * NotchDistance))
            e.Handled = true;
    }

    private sealed class Animation(ScrollViewer viewer)
    {
        private double target;
        private double current;
        private TimeSpan? lastFrame;
        private bool running;

        private double MaxOffset => Math.Max(0, viewer.Extent.Height - viewer.Viewport.Height);

        /// <returns><see langword="false"/> when already at the edge, so the wheel can pass to an outer viewer.</returns>
        public bool ScrollBy(double distance)
        {
            double from = running ? target : viewer.Offset.Y;
            double to = Math.Clamp(from + distance, 0, MaxOffset);
            if (!running && to == from)
                return false;

            target = to;
            if (!running)
            {
                running = true;
                current = viewer.Offset.Y;
                lastFrame = null;
                RequestFrame();
            }
            return true;
        }

        private void RequestFrame()
        {
            if (TopLevel.GetTopLevel(viewer) is { } topLevel)
                topLevel.RequestAnimationFrame(OnFrame);
            else
                running = false;
        }

        private void OnFrame(TimeSpan now)
        {
            // The scroll bar or keyboard moved it since the last frame: stop and leave it there.
            if (viewer.Offset.Y != current)
            {
                running = false;
                return;
            }

            double elapsedMs = lastFrame is { } previous ? (now - previous).TotalMilliseconds : 1000 / 60.0;
            lastFrame = now;
            target = Math.Min(target, MaxOffset);

            double next = current + (target - current) * (1 - Math.Exp(-elapsedMs / TimeConstantMs));
            if (Math.Abs(target - next) < 0.5)
                next = target;

            viewer.Offset = viewer.Offset.WithY(next);
            current = viewer.Offset.Y;

            if (next == target)
                running = false;
            else
                RequestFrame();
        }
    }
}
