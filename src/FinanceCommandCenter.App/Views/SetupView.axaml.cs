using Avalonia.Controls;
using Avalonia.Interactivity;

namespace FinanceCommandCenter.App.Views;

public partial class SetupView : UserControl
{
    public SetupView() => InitializeComponent();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        PasswordInput.Focus();
    }
}
