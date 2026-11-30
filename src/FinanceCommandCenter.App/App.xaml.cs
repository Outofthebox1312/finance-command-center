using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using FinanceCommandCenter.Data;
using FinanceCommandCenter.Presentation.ViewModels;

namespace FinanceCommandCenter.App;

public partial class App : Application
{
    private const string DataFolderName = "PersonalFinanceCommandCenter";
    private Mutex? _singleInstance;
    private MainViewModel? _main;

    /// <summary>%LOCALAPPDATA%\PersonalFinanceCommandCenter (D16).</summary>
    public static string DataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), DataFolderName);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // D14: English UI text, Dutch number and date formatting (€ 1.234,56 and 28-11-2026).
        var nl = CultureInfo.GetCultureInfo("nl-NL");
        CultureInfo.DefaultThreadCurrentCulture = nl;
        CultureInfo.CurrentCulture = nl;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(nl.IetfLanguageTag)));

        DispatcherUnhandledException += (_, args) =>
        {
            // Never show or log exception details that could contain financial data; only the error type.
            MessageBox.Show(
                $"Something went wrong and the app needs to close.\n\nError type: {args.Exception.GetType().Name}",
                "Personal Finance Command Center", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
            Shutdown(1);
        };

        _singleInstance = new Mutex(initiallyOwned: true, @"Local\PersonalFinanceCommandCenter.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("Personal Finance Command Center is already open.", "Personal Finance Command Center",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(0);
            return;
        }

        _main = new MainViewModel(new LocalVault(DataDirectory));
        MainWindow = new MainWindow { DataContext = _main };
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _main?.Dispose(); // closes the database and wipes the key
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
