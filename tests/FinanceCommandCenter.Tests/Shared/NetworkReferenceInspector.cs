using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace FinanceCommandCenter.Tests.Shared;

/// <summary>
/// CLAUDE.md privacy rule 3: the app must make no network requests. This inspects compiled
/// assemblies (without loading them) and lists any reference to a networking assembly.
/// </summary>
public static class NetworkReferenceInspector
{
    public static readonly string[] ForbiddenAssemblies =
    [
        "System.Net.Http",
        "System.Net.Sockets",
        "System.Net.WebClient",
        "System.Net.Requests",
        "System.Net.WebSockets",
        "System.Net.WebSockets.Client",
        "System.Net.Quic",
        "System.Net.Mail",
        "System.Net.HttpListener",
    ];

    /// <summary>Third-party libraries the app ships with; they are checked too.</summary>
    public static readonly string[] ThirdPartyRuntimeAssemblies =
    [
        "Microsoft.Data.Sqlite",
        "SQLitePCLRaw.core",
        "SQLitePCLRaw.batteries_v2",
        "NSec.Cryptography",
        "CommunityToolkit.Mvvm",
    ];

    public static IReadOnlyList<string> FindForbiddenReferences(string assemblyPath)
    {
        using var stream = File.OpenRead(assemblyPath);
        using var pe = new PEReader(stream);
        var md = pe.GetMetadataReader();
        return md.AssemblyReferences
            .Select(h => md.GetString(md.GetAssemblyReference(h).Name))
            .Where(name => ForbiddenAssemblies.Contains(name, StringComparer.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>App assemblies (ours, excluding tests) plus the shipped third-party ones found in <paramref name="directory"/>.</summary>
    public static IReadOnlyList<string> AssembliesToCheck(string directory) =>
        Directory.EnumerateFiles(directory, "*.dll")
            .Where(p =>
            {
                var name = Path.GetFileNameWithoutExtension(p);
                var ours = name.StartsWith("FinanceCommandCenter", StringComparison.Ordinal) && !name.EndsWith(".Tests", StringComparison.Ordinal);
                return ours || ThirdPartyRuntimeAssemblies.Contains(name, StringComparer.OrdinalIgnoreCase);
            })
            .ToList();
}
