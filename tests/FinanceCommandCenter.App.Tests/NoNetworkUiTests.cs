using FinanceCommandCenter.Tests.Shared;

namespace FinanceCommandCenter.App.Tests;

public class NoNetworkUiTests
{
    [Fact]
    public void Desktop_app_and_ui_libraries_do_not_reference_networking_assemblies()
    {
        var assemblies = NetworkReferenceInspector.AssembliesToCheck(AppContext.BaseDirectory);
        Assert.Contains(assemblies, p => Path.GetFileName(p) == "FinanceCommandCenter.dll");      // the Windows app
        Assert.Contains(assemblies, p => Path.GetFileName(p) == "FinanceCommandCenter.App.dll");  // shared screens
        Assert.Contains(assemblies, p => Path.GetFileName(p) == "Avalonia.Base.dll");
        Assert.Contains(assemblies, p => Path.GetFileName(p) == "Avalonia.Win32.dll");

        Assert.Empty(NetworkReferenceInspector.FindViolations(assemblies));
    }

    [Fact]
    public void Our_code_never_uses_the_previewer_or_remote_control_assemblies()
    {
        var ours = Directory.EnumerateFiles(AppContext.BaseDirectory, "FinanceCommandCenter*.dll")
            .Where(p => !Path.GetFileNameWithoutExtension(p).EndsWith(".Tests", StringComparison.Ordinal))
            .ToList();
        Assert.True(ours.Count >= 5);
        Assert.Empty(ours.SelectMany(NetworkReferenceInspector.FindReferencesToReviewedExceptions));
    }
}
