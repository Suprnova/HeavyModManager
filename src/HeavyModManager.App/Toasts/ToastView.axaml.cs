using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media.Transformation;
using Avalonia.Threading;

namespace HeavyModManager.App.Toasts;

/// <summary>
/// Shows a <see cref="Toast"/> while it's enabled, and fades out when it isn't.
/// </summary>
internal sealed partial class ToastView : UserControl
{
    private static readonly TransformOperations full = TransformOperations.Parse("scaleX(1)");
    private static readonly TransformOperations empty = TransformOperations.Parse("scaleX(0)");

    private readonly DispatcherTimer timer = new();

    public ToastView()
    {
        InitializeComponent();
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            CloseButton.Command?.Execute(null);
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Restart();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPointerOverProperty || change.Property == IsEnabledProperty)
            Restart();
    }

    // It stays for as long as the player points at it, and then gets its full time again.
    private void Restart()
    {
        timer.Stop();
        if (DataContext is not Toast toast || !IsEnabled)
            return;

        TimeLeft.Transitions = null;
        TimeLeft.RenderTransform = full;
        if (IsPointerOver)
            return;

        TimeLeft.Transitions = [new TransformOperationsTransition { Property = RenderTransformProperty, Duration = toast.Duration }];
        TimeLeft.RenderTransform = empty;
        timer.Interval = toast.Duration;
        timer.Start();
    }
}
