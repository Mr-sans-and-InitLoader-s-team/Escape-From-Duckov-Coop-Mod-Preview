using System.IO;
using System.IO.Compression;

namespace EscapeFromDuckovCoopMod;

internal static class AIPacketPacking
{
    // Advertised in the optional request trailer. A legacy snapshot starts with a 0/1 reset flag.
    internal const byte Version = 0xA2;

    internal static void CompressSnapshot(NetDataWriter writer) => Compress(writer, 512);

    internal static void Compress(NetDataWriter writer, int minimum)
    {
        var length = writer.Length - 1;
        if (length < minimum || length > ushort.MaxValue) return;
        using var packed = new MemoryStream(length);
        using (var deflate = new DeflateStream(packed, System.IO.Compression.CompressionLevel.Fastest, true))
            deflate.Write(writer.Data, 1, length);
        if (packed.Length + 3 >= length) return;
        writer.SetPosition(1);
        writer.Put(Version);
        writer.Put((ushort)length);
        writer.Put(packed.GetBuffer(), 0, (int)packed.Length);
    }

    internal static NetPacketReader ReadSnapshot(NetPacketReader reader)
    {
        var result = Read(reader, 512, ushort.MaxValue);
        if (result.AvailableBytes < 1 || result.RawData[result.Position] > 1)
            throw new InvalidDataException("Invalid AI snapshot reset flag.");
        return result;
    }

    internal static NetPacketReader Read(NetPacketReader reader, int minimum, int maximum)
    {
        if (reader.AvailableBytes == 0 || reader.RawData[reader.Position] != Version) return reader;
        reader.SkipBytes(1);
        var size = reader.GetUShort();
        if (size < minimum || size > maximum || reader.AvailableBytes < 1 || reader.AvailableBytes >= size)
            throw new InvalidDataException("Invalid compressed AI packet size.");
        var segment = reader.GetRemainingBytesSegment();
        using var source = new MemoryStream(segment.Array, segment.Offset, segment.Count, false);
        using var deflate = new DeflateStream(source, CompressionMode.Decompress);
        var data = new byte[size];
        for (var offset = 0; offset < size;)
        {
            var count = deflate.Read(data, offset, size - offset);
            if (count == 0) throw new EndOfStreamException("Incomplete AI packet.");
            offset += count;
        }
        if (deflate.ReadByte() != -1)
            throw new InvalidDataException("Invalid compressed AI packet.");
        return new NetPacketReader(data, 0, size);
    }
}
