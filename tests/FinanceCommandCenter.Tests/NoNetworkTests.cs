using FinanceCommandCenter.Tests.Shared;

namespace FinanceCommandCenter.Tests;

public class NoNetworkTests
{
    [Fact]
    public void App_assemblies_do_not_reference_networking_assemblies()
    {
        var assemblies = NetworkReferenceInspector.AssembliesToCheck(AppContext.BaseDirectory);

        // Make sure the test actually inspects something (Core, Data, Presentation and dependencies).
        Assert.Contains(assemblies, p => p.EndsWith("FinanceCommandCenter.Core.dll"));
        Assert.Contains(assemblies, p => p.EndsWith("FinanceCommandCenter.Data.dll"));
        Assert.Contains(assemblies, p => p.EndsWith("FinanceCommandCenter.Presentation.dll"));
        Assert.Contains(assemblies, p => p.EndsWith("NSec.Cryptography.dll"));
        Assert.Contains(assemblies, p => p.EndsWith("Microsoft.Data.Sqlite.dll"));
        Assert.Contains(assemblies, p => p.EndsWith("ClosedXML.dll"));
        Assert.Contains(assemblies, p => p.EndsWith("DocumentFormat.OpenXml.dll"));

        Assert.Empty(NetworkReferenceInspector.FindViolations(assemblies));
    }

    [Fact]
    public void Inspector_detects_a_networking_reference()
    {
        // The xUnit test framework itself uses sockets in some assemblies; find any assembly in the
        // test folder that references a forbidden one to prove the detector works.
        var anyNetworkUser = Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll")
            .Any(p => { try { return NetworkReferenceInspector.FindForbiddenReferences(p).Count > 0; } catch (BadImageFormatException) { return false; } });
        var self = typeof(System.Net.Http.HttpClient).Assembly.Location; // System.Net.Http itself references System.Net.Sockets
        Assert.True(anyNetworkUser || NetworkReferenceInspector.FindForbiddenReferences(self).Count > 0);
    }
}
