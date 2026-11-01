using System.Security.Cryptography;
using System.Text;
using MinePortal.Helpers;

namespace MinePortal.Services.Auth;

public interface ISecureTokenStore
{
    Task<byte[]?> ReadAsync(string key, CancellationToken cancellationToken = default);

    Task WriteAsync(string key, byte[] data, CancellationToken cancellationToken = default);

    Task DeleteAsync(string key, CancellationToken cancellationToken = default);
}

/// <summary>
/// DPAPI-backed token store on Windows, with a portable AES-GCM fallback.
/// Set <c>MINEPORTAL_FORCE_PORTABLE_TOKEN_STORE=1</c> to skip DPAPI (CI, portable installs,
/// and non-Windows). That switch is documented by <see cref="ForcePortableProtection"/>.
/// </summary>
public sealed class SecureTokenStore(IAppDataPaths appDataPaths) : ISecureTokenStore
{
    /// <summary>Magic + version for portable AES-GCM payloads (avoids colliding with DPAPI blobs).</summary>
    private static readonly byte[] PortableMagic = [(byte)'M', (byte)'P', (byte)'S', (byte)'T', 1];

    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<byte[]?> ReadAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = GetStorePath(key);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var protectedBytes = await File.ReadAllBytesAsync(path, cancellationToken);
            try
            {
                return Unprotect(protectedBytes);
            }
            catch (CryptographicException)
            {
                // Corrupt, wrong machine/user key, or mis-tagged blob — drop it so login can start fresh.
                try
                {
                    File.Delete(path);
                }
                catch
                {
                    // Best-effort cleanup.
                }

                return null;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task WriteAsync(string key, byte[] data, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        var path = GetStorePath(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var protectedBytes = Protect(data);
            var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllBytesAsync(temporaryPath, protectedBytes, cancellationToken);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = GetStorePath(key);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private string GetStorePath(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("Secure store key is required.", nameof(key));
        }

        var safeKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.Trim().ToLowerInvariant())))[..32];
        return Path.Combine(appDataPaths.ConfigDirectory, "secure", $"{safeKey}.bin");
    }

    private static byte[] Protect(byte[] data)
    {
        if (OperatingSystem.IsWindows() && !ForcePortableProtection())
        {
            return ProtectedData.Protect(data, optionalEntropy: null, scope: DataProtectionScope.CurrentUser);
        }

        return ProtectPortable(data);
    }

    private static byte[] Unprotect(byte[] data)
    {
        if (IsPortablePayload(data))
        {
            return UnprotectPortable(data);
        }

        // Prefer DPAPI on Windows so random DPAPI leading bytes are never treated as AES-GCM.
        if (OperatingSystem.IsWindows() && !ForcePortableProtection())
        {
            try
            {
                return ProtectedData.Unprotect(data, optionalEntropy: null, scope: DataProtectionScope.CurrentUser);
            }
            catch (CryptographicException) when (IsLegacyPortablePayload(data))
            {
                return UnprotectLegacyPortable(data);
            }
        }

        if (IsLegacyPortablePayload(data))
        {
            return UnprotectLegacyPortable(data);
        }

        throw new CryptographicException("Secure token payload is invalid.");
    }

    private static bool IsPortablePayload(byte[] data) =>
        data.Length >= PortableMagic.Length + 12 + 16
        && data.AsSpan(0, PortableMagic.Length).SequenceEqual(PortableMagic);

    /// <summary>
    /// Pre-magic portable format used a single leading 0x01, which can collide with DPAPI blobs.
    /// Still accepted as a last resort after DPAPI fails.
    /// </summary>
    private static bool IsLegacyPortablePayload(byte[] data) =>
        data.Length >= 1 + 12 + 16 && data[0] == 1 && !IsPortablePayload(data);

    /// <summary>
    /// When true, tokens are protected with the portable AES-GCM scheme instead of Windows DPAPI.
    /// Enable with environment variable <c>MINEPORTAL_FORCE_PORTABLE_TOKEN_STORE=1</c>.
    /// </summary>
    public static bool ForcePortableProtection() =>
        string.Equals(
            Environment.GetEnvironmentVariable("MINEPORTAL_FORCE_PORTABLE_TOKEN_STORE"),
            "1",
            StringComparison.Ordinal);

    private static byte[] ProtectPortable(byte[] data)
    {
        var key = DerivePortableKey();
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[data.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(key, tag.Length);
        aes.Encrypt(nonce, data, cipher, tag);

        var payload = new byte[PortableMagic.Length + nonce.Length + tag.Length + cipher.Length];
        PortableMagic.CopyTo(payload, 0);
        Buffer.BlockCopy(nonce, 0, payload, PortableMagic.Length, nonce.Length);
        Buffer.BlockCopy(tag, 0, payload, PortableMagic.Length + nonce.Length, tag.Length);
        Buffer.BlockCopy(cipher, 0, payload, PortableMagic.Length + nonce.Length + tag.Length, cipher.Length);
        return payload;
    }

    private static byte[] UnprotectPortable(byte[] data)
    {
        if (!IsPortablePayload(data))
        {
            throw new CryptographicException("Secure token payload is invalid.");
        }

        var key = DerivePortableKey();
        var offset = PortableMagic.Length;
        var nonce = data.AsSpan(offset, 12);
        var tag = data.AsSpan(offset + 12, 16);
        var cipher = data.AsSpan(offset + 12 + 16);
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(nonce, cipher, tag, plain);
        return plain;
    }

    private static byte[] UnprotectLegacyPortable(byte[] data)
    {
        if (data.Length < 1 + 12 + 16 || data[0] != 1)
        {
            throw new CryptographicException("Secure token payload is invalid.");
        }

        var key = DerivePortableKey();
        var nonce = data.AsSpan(1, 12);
        var tag = data.AsSpan(13, 16);
        var cipher = data.AsSpan(29);
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(nonce, cipher, tag, plain);
        return plain;
    }

    private static byte[] DerivePortableKey()
    {
        var material = Encoding.UTF8.GetBytes(
            $"{Constants.ApplicationName}|{Environment.UserName}|{Environment.MachineName}|mineportal-secure-v1");
        return SHA256.HashData(material);
    }
}
