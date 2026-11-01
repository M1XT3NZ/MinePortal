using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using MinePortal.Models;

namespace MinePortal.Services;

/// <summary>
/// Stores multiplayer servers in mineportal-servers.json and mirrors a best-effort servers.dat on save.
/// </summary>
public sealed class InstanceServerListService : IInstanceServerListService
{
    private const string JsonFileName = "mineportal-servers.json";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public async Task<IReadOnlyList<InstanceServerEntry>> GetServersAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(instance.GameDirectory);
        var jsonPath = Path.Combine(instance.GameDirectory, JsonFileName);
        if (File.Exists(jsonPath))
        {
            await using var stream = File.OpenRead(jsonPath);
            var document = await JsonSerializer.DeserializeAsync<ServerListDocument>(stream, JsonOptions, cancellationToken)
                           ?? new ServerListDocument();
            return document.Servers
                .Where(server => !string.IsNullOrWhiteSpace(server.Address))
                .Select(server => new InstanceServerEntry(
                    string.IsNullOrWhiteSpace(server.Name) ? server.Address : server.Name,
                    server.Address.Trim(),
                    server.HiddenAddress))
                .ToList();
        }

        var datPath = Path.Combine(instance.GameDirectory, "servers.dat");
        if (File.Exists(datPath))
        {
            try
            {
                return await Task.Run(() => MinecraftServersDat.Read(datPath), cancellationToken);
            }
            catch
            {
                // Fall through to empty list when NBT parse fails.
            }
        }

        return [];
    }

    public async Task SaveServersAsync(
        MinecraftInstance instance,
        IReadOnlyList<InstanceServerEntry> servers,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(instance.GameDirectory);
        var normalized = servers
            .Where(server => !string.IsNullOrWhiteSpace(server.Address))
            .Select(server => new InstanceServerEntry(
                string.IsNullOrWhiteSpace(server.Name) ? server.Address.Trim() : server.Name.Trim(),
                server.Address.Trim(),
                server.HiddenAddress))
            .ToList();

        var jsonPath = Path.Combine(instance.GameDirectory, JsonFileName);
        await using (var stream = File.Create(jsonPath))
        {
            await JsonSerializer.SerializeAsync(
                stream,
                new ServerListDocument
                {
                    Servers = normalized
                        .Select(server => new ServerListItem
                        {
                            Name = server.Name,
                            Address = server.Address,
                            HiddenAddress = server.HiddenAddress
                        })
                        .ToList()
                },
                JsonOptions,
                cancellationToken);
        }

        var datPath = Path.Combine(instance.GameDirectory, "servers.dat");
        await Task.Run(() => MinecraftServersDat.Write(datPath, normalized), cancellationToken);
    }

    private sealed class ServerListDocument
    {
        public List<ServerListItem> Servers { get; set; } = [];
    }

    private sealed class ServerListItem
    {
        public string Name { get; set; } = string.Empty;

        public string Address { get; set; } = string.Empty;

        public bool HiddenAddress { get; set; }
    }
}

public static class MinecraftServersDat
{
    public static IReadOnlyList<InstanceServerEntry> Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        using var payload = OpenNbtPayload(bytes);
        using var reader = new BigEndianBinaryReader(payload);
        var root = ReadNamedTag(reader);
        if (root.Value is not Dictionary<string, object?> compound
            || !compound.TryGetValue("servers", out var serversTag)
            || serversTag is not List<object?> list)
        {
            return [];
        }

        var results = new List<InstanceServerEntry>();
        foreach (var entry in list)
        {
            if (entry is not Dictionary<string, object?> server)
            {
                continue;
            }

            var name = server.TryGetValue("name", out var nameValue) ? nameValue as string ?? string.Empty : string.Empty;
            var ip = server.TryGetValue("ip", out var ipValue) ? ipValue as string ?? string.Empty : string.Empty;
            var hidden = server.TryGetValue("hideAddress", out var hideValue) && hideValue is byte hideByte && hideByte != 0;
            if (!string.IsNullOrWhiteSpace(ip))
            {
                results.Add(new InstanceServerEntry(name, ip, hidden));
            }
        }

        return results;
    }

    private static Stream OpenNbtPayload(byte[] bytes)
    {
        // Gzip magic.
        if (bytes.Length >= 2 && bytes[0] == 0x1F && bytes[1] == 0x8B)
        {
            return new System.IO.Compression.GZipStream(
                new MemoryStream(bytes),
                System.IO.Compression.CompressionMode.Decompress);
        }

        // Zlib (RFC 1950) magic — used by some NBT tooling.
        if (bytes.Length >= 2 && bytes[0] == 0x78 && bytes[1] is 0x01 or 0x9C or 0xDA)
        {
            var zlib = new MemoryStream(bytes);
            // Skip 2-byte zlib header; DeflateStream expects raw deflate.
            zlib.Position = 2;
            return new System.IO.Compression.DeflateStream(
                zlib,
                System.IO.Compression.CompressionMode.Decompress);
        }

        // Uncompressed NBT (common for some launcher-written servers.dat files).
        return new MemoryStream(bytes);
    }

    public static void Write(string path, IReadOnlyList<InstanceServerEntry> servers)
    {
        using var memory = new MemoryStream();
        var writer = new BigEndianBinaryWriter(memory);
        writer.WriteByte(10);
        writer.WriteString(string.Empty);
        writer.WriteByte(9);
        writer.WriteString("servers");
        writer.WriteByte(10);
        writer.WriteInt32(servers.Count);
        foreach (var server in servers)
        {
            writer.WriteByte(8);
            writer.WriteString("name");
            writer.WriteString(server.Name);
            writer.WriteByte(8);
            writer.WriteString("ip");
            writer.WriteString(server.Address);
            writer.WriteByte(1);
            writer.WriteString("hideAddress");
            writer.WriteByte((byte)(server.HiddenAddress ? 1 : 0));
            writer.WriteByte(0);
        }

        writer.WriteByte(0);
        memory.Position = 0;
        using var file = File.Create(path);
        using var gzip = new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionLevel.Optimal);
        memory.CopyTo(gzip);
    }

    private static (string Name, object? Value) ReadNamedTag(BigEndianBinaryReader reader)
    {
        var type = reader.ReadByte();
        if (type == 0)
        {
            return (string.Empty, null);
        }

        var name = reader.ReadString();
        return (name, ReadPayload(reader, type));
    }

    private static object? ReadPayload(BigEndianBinaryReader reader, byte type) => type switch
    {
        1 => reader.ReadByte(),
        2 => reader.ReadInt16(),
        3 => reader.ReadInt32(),
        4 => reader.ReadInt64(),
        5 => reader.ReadSingle(),
        6 => reader.ReadDouble(),
        7 => reader.ReadBytes(reader.ReadInt32()),
        8 => reader.ReadString(),
        9 => ReadList(reader),
        10 => ReadCompound(reader),
        11 => ReadIntArray(reader),
        12 => ReadLongArray(reader),
        _ => throw new InvalidDataException($"Unsupported NBT tag type {type}.")
    };

    private static Dictionary<string, object?> ReadCompound(BigEndianBinaryReader reader)
    {
        var compound = new Dictionary<string, object?>(StringComparer.Ordinal);
        while (true)
        {
            var type = reader.ReadByte();
            if (type == 0)
            {
                break;
            }

            var name = reader.ReadString();
            compound[name] = ReadPayload(reader, type);
        }

        return compound;
    }

    private static List<object?> ReadList(BigEndianBinaryReader reader)
    {
        var elementType = reader.ReadByte();
        var count = reader.ReadInt32();
        var list = new List<object?>(count);
        for (var index = 0; index < count; index++)
        {
            list.Add(ReadPayload(reader, elementType));
        }

        return list;
    }

    private static int[] ReadIntArray(BigEndianBinaryReader reader)
    {
        var count = reader.ReadInt32();
        var values = new int[count];
        for (var index = 0; index < count; index++)
        {
            values[index] = reader.ReadInt32();
        }

        return values;
    }

    private static long[] ReadLongArray(BigEndianBinaryReader reader)
    {
        var count = reader.ReadInt32();
        var values = new long[count];
        for (var index = 0; index < count; index++)
        {
            values[index] = reader.ReadInt64();
        }

        return values;
    }

    private sealed class BigEndianBinaryReader(Stream stream) : IDisposable
    {
        private readonly byte[] _buffer = new byte[8];

        public byte ReadByte()
        {
            var value = stream.ReadByte();
            if (value < 0)
            {
                throw new EndOfStreamException();
            }

            return (byte)value;
        }

        public byte[] ReadBytes(int count)
        {
            var bytes = new byte[count];
            var offset = 0;
            while (offset < count)
            {
                var read = stream.Read(bytes, offset, count - offset);
                if (read == 0)
                {
                    throw new EndOfStreamException();
                }

                offset += read;
            }

            return bytes;
        }

        public short ReadInt16()
        {
            Fill(2);
            return BinaryPrimitives.ReadInt16BigEndian(_buffer);
        }

        public int ReadInt32()
        {
            Fill(4);
            return BinaryPrimitives.ReadInt32BigEndian(_buffer);
        }

        public long ReadInt64()
        {
            Fill(8);
            return BinaryPrimitives.ReadInt64BigEndian(_buffer);
        }

        public float ReadSingle()
        {
            Fill(4);
            return BinaryPrimitives.ReadSingleBigEndian(_buffer);
        }

        public double ReadDouble()
        {
            Fill(8);
            return BinaryPrimitives.ReadDoubleBigEndian(_buffer);
        }

        public string ReadString()
        {
            Fill(2);
            var length = BinaryPrimitives.ReadUInt16BigEndian(_buffer);
            return Encoding.UTF8.GetString(ReadBytes(length));
        }

        public void Dispose() => stream.Dispose();

        private void Fill(int count)
        {
            var offset = 0;
            while (offset < count)
            {
                var read = stream.Read(_buffer, offset, count - offset);
                if (read == 0)
                {
                    throw new EndOfStreamException();
                }

                offset += read;
            }
        }
    }

    private sealed class BigEndianBinaryWriter(Stream stream)
    {
        private readonly byte[] _buffer = new byte[8];

        public void WriteByte(byte value) => stream.WriteByte(value);

        public void WriteInt32(int value)
        {
            BinaryPrimitives.WriteInt32BigEndian(_buffer, value);
            stream.Write(_buffer, 0, 4);
        }

        public void WriteString(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            BinaryPrimitives.WriteUInt16BigEndian(_buffer, (ushort)bytes.Length);
            stream.Write(_buffer, 0, 2);
            stream.Write(bytes);
        }
    }
}
