using Avalonia.Controls;
using Avalonia.Interactivity;

namespace FinanceCommandCenter.App.Views;

public partial class ShellView : UserControl
{
    public ShellView() => InitializeComponent();

    // Give the navigation keyboard focus, so arrow keys and Ctrl+L work straight after unlocking.
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        NavList.Focus();
    }
}
