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
        "ClosedXML",
        "ClosedXML.Parser",
        "DocumentFormat.OpenXml",
        "DocumentFormat.OpenXml.Framework",
        "ExcelNumberFormat",
        "SixLabors.Fonts",
        "RBush",
        "System.IO.Packaging",
    ];

    /// <summary>Name prefixes of shipped UI libraries (Avalonia and its rendering engine); checked too.</summary>
    public static readonly string[] ThirdPartyRuntimePrefixes = ["Avalonia", "SkiaSharp", "HarfBuzzSharp", "MicroCom"];

    /// <summary>
    /// Avalonia Linux/macOS platform assemblies. They use sockets (D-Bus, accessibility) and are NOT shipped:
    /// the Windows app references only Avalonia.Win32, and its publish step fails if any of them is present.
    /// </summary>
    public static readonly string[] NotShippedAssemblies =
    [
        "Avalonia.FreeDesktop.AtSpi", "Avalonia.FreeDesktop", "Avalonia.X11", "Avalonia.Native",
    ];

    /// <summary>
    /// Reviewed exceptions (D36): Avalonia's IDE-previewer support. It opens a socket ONLY when a design tool
    /// starts the app in design mode; Avalonia.Controls links to the protocol assembly, so it cannot be removed.
    /// No assembly of ours may reference them (checked separately), and no other networking use is allowed.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> ReviewedExceptions = new Dictionary<string, string>
    {
        ["Avalonia.DesignerSupport"] = "System.Net.Sockets",
        ["Avalonia.Remote.Protocol"] = "System.Net.Sockets",
    };

    /// <summary>Forbidden references, minus the reviewed exceptions above.</summary>
    public static IReadOnlyList<string> FindViolations(IEnumerable<string> assemblyPaths) =>
        assemblyPaths
            .SelectMany(a => FindForbiddenReferences(a).Select(r => (Name: Path.GetFileNameWithoutExtension(a), Ref: r)))
            .Where(v => !(ReviewedExceptions.TryGetValue(v.Name, out var allowed) && allowed == v.Ref))
            .Select(v => $"{v.Name} -> {v.Ref}")
            .ToList();

    /// <summary>Our own assemblies must never reference the previewer/remote-control assemblies.</summary>
    public static IReadOnlyList<string> FindReferencesToReviewedExceptions(string assemblyPath)
    {
        using var stream = File.OpenRead(assemblyPath);
        using var pe = new PEReader(stream);
        var md = pe.GetMetadataReader();
        return md.AssemblyReferences
            .Select(h => md.GetString(md.GetAssemblyReference(h).Name))
            .Where(ReviewedExceptions.ContainsKey)
            .ToList();
    }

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
                if (NotShippedAssemblies.Contains(name, StringComparer.OrdinalIgnoreCase)) return false;
                var ours = name.StartsWith("FinanceCommandCenter", StringComparison.Ordinal) && !name.EndsWith(".Tests", StringComparison.Ordinal);
                return ours
                       || ThirdPartyRuntimeAssemblies.Contains(name, StringComparer.OrdinalIgnoreCase)
                       || ThirdPartyRuntimePrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));
            })
            .ToList();
}
