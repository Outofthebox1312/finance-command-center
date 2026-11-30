using System.Windows;
using System.Windows.Controls;
using FinanceCommandCenter.Presentation.ViewModels;

namespace FinanceCommandCenter.App.Views;

public partial class UnlockView : UserControl
{
    public UnlockView()
    {
        InitializeComponent();
        Loaded += (_, _) => PasswordInput.Focus();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is UnlockViewModel oldVm) oldVm.PasswordRejected -= OnRejected;
            if (e.NewValue is UnlockViewModel newVm) newVm.PasswordRejected += OnRejected;
        };
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is UnlockViewModel vm) vm.Password = PasswordInput.Password;
    }

    private void OnRejected(object? sender, EventArgs e)
    {
        PasswordInput.Clear();
        PasswordInput.Focus();
    }
}
