using Avalonia.Controls;
using EternitiesMap.App.Layout;

namespace EternitiesMap.App.Views;

public partial class StartMenuView : UserControl
{
    public StartMenuView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => UiScale.Apply(Scaler, e.NewSize);
    }
}
