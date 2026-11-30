using System.Security.Cryptography;

namespace FinanceCommandCenter.Core.Security;

/// <summary>Holds key material and wipes it from memory when disposed.</summary>
public sealed class SensitiveBytes : IDisposable
{
    private readonly byte[] _bytes;
    private bool _disposed;

    public SensitiveBytes(int length) => _bytes = new byte[length];

    /// <summary>Takes ownership of <paramref name="bytes"/> (it will be wiped on dispose).</summary>
    public SensitiveBytes(byte[] bytes) => _bytes = bytes;

    public int Length => _bytes.Length;

    public Span<byte> Span
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _bytes;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        CryptographicOperations.ZeroMemory(_bytes);
        _disposed = true;
    }
}
