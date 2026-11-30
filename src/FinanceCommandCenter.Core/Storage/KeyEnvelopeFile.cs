using System.Text.Json;
using FinanceCommandCenter.Core.Security;

namespace FinanceCommandCenter.Core.Storage;

/// <summary>Reads and atomically writes the vault file (the wrapped database key).</summary>
public static class KeyEnvelopeFile
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static KeyEnvelope Read(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<KeyEnvelope>(json, Options)
               ?? throw new InvalidDataException("The vault file is empty or damaged.");
    }

    /// <summary>
    /// Writes to a temporary file in the same folder, flushes it to disk, then replaces the old file,
    /// so a crash never leaves a half-written vault.
    /// </summary>
    public static void Write(string path, KeyEnvelope envelope)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, Path.GetFileName(path) + ".tmp");
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, envelope, Options);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, path, overwrite: true);
    }
}
