namespace MinePortal.Helpers;

/// <summary>
/// CurseForge file fingerprint: 32-bit MurmurHash2 (seed 1) over the file's bytes with
/// whitespace bytes (tab, LF, CR, space) removed. This is the value CurseForge's
/// <c>/v1/fingerprints</c> endpoint matches against.
/// </summary>
public static class CurseForgeFingerprint
{
    private const uint Multiplier = 0x5bd1e995;
    private const int Shift = 24;
    private const uint Seed = 1;
    private const int BufferSize = 128 * 1024;

    public static async Task<uint> ComputeAsync(string filePath, CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            BufferSize,
            useAsync: true);
        return await ComputeAsync(stream, cancellationToken);
    }

    /// <summary>
    /// Computes the fingerprint of a seekable stream. Murmur2 mixes the input length into the
    /// initial state, so the stream is read twice: once to count the non-whitespace bytes and
    /// once to hash them.
    /// </summary>
    public static async Task<uint> ComputeAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        if (!stream.CanSeek)
        {
            throw new ArgumentException("Fingerprinting needs a seekable stream.", nameof(stream));
        }

        var buffer = new byte[BufferSize];
        var start = stream.Position;

        uint normalizedLength = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            for (var i = 0; i < read; i++)
            {
                if (!IsWhitespace(buffer[i]))
                {
                    normalizedLength++;
                }
            }
        }

        stream.Position = start;

        var hash = Seed ^ normalizedLength;
        uint pending = 0;
        var pendingCount = 0;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            for (var i = 0; i < read; i++)
            {
                var value = buffer[i];
                if (IsWhitespace(value))
                {
                    continue;
                }

                pending |= (uint)value << (8 * pendingCount);
                pendingCount++;
                if (pendingCount < 4)
                {
                    continue;
                }

                var k = pending * Multiplier;
                k ^= k >> Shift;
                k *= Multiplier;
                hash *= Multiplier;
                hash ^= k;
                pending = 0;
                pendingCount = 0;
            }
        }

        if (pendingCount > 0)
        {
            // The remaining 1-3 bytes are already packed little-endian in `pending`,
            // which is what the reference tail switch XORs in.
            hash ^= pending;
            hash *= Multiplier;
        }

        hash ^= hash >> 13;
        hash *= Multiplier;
        hash ^= hash >> 15;
        return hash;
    }

    public static uint Compute(ReadOnlySpan<byte> data)
    {
        using var stream = new MemoryStream(data.ToArray(), writable: false);
        return ComputeAsync(stream).GetAwaiter().GetResult();
    }

    private static bool IsWhitespace(byte value) => value is 9 or 10 or 13 or 32;
}
