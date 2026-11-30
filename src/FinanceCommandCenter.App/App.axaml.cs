using Avalonia;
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
    public static Func<MainViewModel>? CreateMainViewModel { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (CreateMainViewModel is { } create)
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var vm = create();
                desktop.MainWindow = new MainWindow { DataContext = vm };
                desktop.Exit += (_, _) => vm.Dispose(); // closes the database and wipes the key
            }
            else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
            {
                singleView.MainView = new MainView { DataContext = create() };
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
