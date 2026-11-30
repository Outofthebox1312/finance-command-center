using Avalonia.Controls;
using Avalonia.Interactivity;
using FinanceCommandCenter.Presentation.ViewModels;

namespace FinanceCommandCenter.App.Views;

public partial class UnlockView : UserControl
{
    private UnlockViewModel? _vm;

    public UnlockView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.PasswordRejected -= OnRejected;
        _vm = DataContext as UnlockViewModel;
        if (_vm is not null) _vm.PasswordRejected += OnRejected;
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        PasswordInput.Focus();
    }

    private void OnRejected(object? sender, EventArgs e) => PasswordInput.Focus();
}
