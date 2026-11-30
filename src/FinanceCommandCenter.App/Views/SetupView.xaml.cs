using System.Windows;
using System.Windows.Controls;
using FinanceCommandCenter.Presentation.ViewModels;

namespace FinanceCommandCenter.App.Views;

public partial class SetupView : UserControl
{
    public SetupView()
    {
        InitializeComponent();
        Loaded += (_, _) => PasswordInput.Focus();
    }

    // PasswordBox cannot be data-bound (by WPF design), so the text is passed on here.
    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is SetupViewModel vm) vm.Password = PasswordInput.Password;
    }

    private void OnConfirmChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is SetupViewModel vm) vm.ConfirmPassword = ConfirmInput.Password;
    }
}
