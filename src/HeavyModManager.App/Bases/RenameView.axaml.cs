using Avalonia.Controls;
using Avalonia.Data.Converters;

namespace HeavyModManager.App.Bases;

internal sealed partial class RenameView : UserControl
{
    public RenameView() => InitializeComponent();

    public static FuncValueConverter<bool, double> ErrorOpacity { get; } = new(isShown => isShown ? 1 : 0);
}
