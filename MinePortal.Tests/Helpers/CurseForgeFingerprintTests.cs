using System.Text;
using MinePortal.Helpers;

namespace MinePortal.Tests.Helpers;

public sealed class CurseForgeFingerprintTests
{
    [Fact]
    public void Compute_EmptyInput_MatchesMurmur2Seed1()
    {
        Assert.Equal(0x5BD15E36u, CurseForgeFingerprint.Compute([]));
    }

    [Fact]
    public void Compute_IgnoresWhitespaceBytes()
    {
        var plain = Encoding.ASCII.GetBytes("abcdefghij");
        var spaced = Encoding.ASCII.GetBytes("a b\tc\r\nd e f\ng h i j ");

        Assert.Equal(CurseForgeFingerprint.Compute(plain), CurseForgeFingerprint.Compute(spaced));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(300_001)] // spans several 128 KiB read buffers with a partial tail
    public void Compute_MatchesReferenceImplementation(int length)
    {
        var data = new byte[length];
        new Random(length).NextBytes(data);

        Assert.Equal(ReferenceFingerprint(data), CurseForgeFingerprint.Compute(data));
    }

    [Fact]
    public async Task ComputeAsync_FromFile_MatchesInMemory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"mineportal-fp-{Guid.NewGuid():N}.jar");
        var data = new byte[200_003];
        new Random(42).NextBytes(data);
        await File.WriteAllBytesAsync(path, data);
        try
        {
            Assert.Equal(CurseForgeFingerprint.Compute(data), await CurseForgeFingerprint.ComputeAsync(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Straight transcription of the reference MurmurHash2 over the whitespace-stripped buffer.
    private static uint ReferenceFingerprint(byte[] input)
    {
        var data = input.Where(b => b is not (9 or 10 or 13 or 32)).ToArray();
        const uint m = 0x5bd1e995;
        var length = data.Length;
        var h = 1u ^ (uint)length;
        var i = 0;
        while (length >= 4)
        {
            var k = BitConverter.ToUInt32(data, i);
            k *= m;
            k ^= k >> 24;
            k *= m;
            h *= m;
            h ^= k;
            i += 4;
            length -= 4;
        }

        switch (length)
        {
            case 3:
                h ^= (uint)data[i + 2] << 16;
                goto case 2;
            case 2:
                h ^= (uint)data[i + 1] << 8;
                goto case 1;
            case 1:
                h ^= data[i];
                h *= m;
                break;
        }

        h ^= h >> 13;
        h *= m;
        h ^= h >> 15;
        return h;
    }
}
