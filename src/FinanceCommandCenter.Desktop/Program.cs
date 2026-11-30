using System.Globalization;
using Avalonia;
using FinanceCommandCenter.Data;
using FinanceCommandCenter.Presentation.ViewModels;

namespace FinanceCommandCenter.Desktop;

internal static class Program
{
    private const string DataFolderName = "PersonalFinanceCommandCenter";

    /// <summary>%LOCALAPPDATA%\PersonalFinanceCommandCenter (D16).</summary>
    public static string DataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), DataFolderName);

    [STAThread]
    public static int Main(string[] args)
    {
        // D14: English UI text, Dutch number and date formatting.
        var nl = CultureInfo.GetCultureInfo("nl-NL");
        CultureInfo.DefaultThreadCurrentCulture = nl;
        CultureInfo.CurrentCulture = nl;

        // One running copy at a time, so two windows never work on the same database.
        using var singleInstance = new Mutex(initiallyOwned: true, @"Local\PersonalFinanceCommandCenter.SingleInstance", out var isFirst);
        if (!isFirst) return 0;

        FinanceCommandCenter.App.App.CreateMainViewModel = picker => new MainViewModel(new LocalVault(DataDirectory), picker: picker);
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Also used by design tools.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<FinanceCommandCenter.App.App>()
            .UseWin32()
            .UseSkia()
            .WithInterFont();
}
