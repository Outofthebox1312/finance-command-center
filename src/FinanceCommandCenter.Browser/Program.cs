using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Browser;
using FinanceCommandCenter.Presentation.Demo;
using FinanceCommandCenter.Presentation.ViewModels;

[assembly: SupportedOSPlatform("browser")]

namespace FinanceCommandCenter.Browser;

internal static class Program
{
    private static Task Main(string[] args)
    {
        // Demo: no file picker; only generated sample workbooks can be analysed.
        FinanceCommandCenter.App.App.CreateMainViewModel = _ => new MainViewModel(new DemoVault(), isDemo: true);
        return AppBuilder.Configure<FinanceCommandCenter.App.App>()
            .WithInterFont()
            .StartBrowserAppAsync("out");
    }
}
