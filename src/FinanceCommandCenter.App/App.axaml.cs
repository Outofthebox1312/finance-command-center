using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using FinanceCommandCenter.Presentation.ViewModels;

namespace FinanceCommandCenter.App;

/// <summary>
/// Shared Avalonia application. The host (Windows desktop app or browser demo) decides which
/// store is used by setting <see cref="CreateMainViewModel"/> before start-up.
/// </summary>
public partial class App : Application
{
    /// <summary>Set by the host. The argument opens a file dialog on the main window (null in the demo).</summary>
    public static Func<IWorkbookPicker, MainViewModel>? CreateMainViewModel { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (CreateMainViewModel is { } create)
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var window = new MainWindow();
                var vm = create(new AvaloniaWorkbookPicker(() => window));
                window.DataContext = vm;
                desktop.MainWindow = window;
                desktop.Exit += (_, _) => vm.Dispose(); // closes the database and wipes the key
            }
            else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
            {
                var view = new MainView();
                view.DataContext = create(new AvaloniaWorkbookPicker(() => TopLevel.GetTopLevel(view)));
                singleView.MainView = view;
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
