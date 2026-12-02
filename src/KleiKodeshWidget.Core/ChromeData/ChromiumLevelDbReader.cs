using System.Buffers.Binary;

namespace KleiKodeshWidget.Core.ChromeData;

/// <summary>
/// Pure-C# read-only Chromium LevelDB reader (.ldb SSTables + .log write-ahead logs + inline Snappy).
/// Opens files with FileShare.ReadWrite | FileShare.Delete so live WebView2 profiles can be read safely without locking.
/// </summary>
public static class ChromiumLevelDbReader
{
    private const ulong TableMagic = 0xdb4775248b80fb57UL;
    private const int WalBlockSize = 32768;

    public sealed record Entry(byte[] Key, byte[] Value);

    public static Dictionary<string, Entry> ReadLiveEntries(string directoryPath)
    {
        var raw = new List<(byte[] Key, byte[] Val, ulong Seq, byte Type)>();
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
            return new Dictionary<string, Entry>(StringComparer.Ordinal);

        IEnumerable<string> files;
        try { files = Directory.GetFiles(directoryPath).OrderBy(x => x, StringComparer.OrdinalIgnoreCase); }
        catch { return new Dictionary<string, Entry>(StringComparer.Ordinal); }

        foreach (var file in files)
        {
            if (file.EndsWith(".ldb", StringComparison.OrdinalIgnoreCase))
            {
                try { ReadSstFile(file, raw); } catch { /* partial/compacted file: skip gracefully */ }
            }
            else if (file.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
            {
                try { ReadLogFile(file, raw); } catch { /* partial WAL tail while app writes */ }
            }
        }

        var live = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var item in raw.OrderBy(x => x.Seq))
        {
            var hexKey = Convert.ToHexString(item.Key);
            if (item.Type == 1)
                live[hexKey] = new Entry(item.Key, item.Val);
            else
                live.Remove(hexKey);
        }
        return live;
    }

    private static byte[] ReadSharedBytes(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var buf = new byte[fs.Length];
        int total = 0;
        while (total < buf.Length)
        {
            int read = fs.Read(buf, total, buf.Length - total);
            if (read == 0) break;
            total += read;
        }
        return total == buf.Length ? buf : buf[..total];
    }

    private static void ReadSstFile(string filePath, List<(byte[] Key, byte[] Val, ulong Seq, byte Type)> output)
    {
        var data = ReadSharedBytes(filePath);
        if (data.Length < 48 || BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(data.Length - 8, 8)) != TableMagic)
            return;

        int footerPos = data.Length - 48;
        ReadVarint64(data, ref footerPos, out _); // metaindex offset
        ReadVarint64(data, ref footerPos, out _); // metaindex size
        ReadVarint64(data, ref footerPos, out ulong indexOffset);
        ReadVarint64(data, ref footerPos, out ulong indexSize);

        var indexBlock = ReadBlock(data, (int)indexOffset, (int)indexSize);
        foreach (var (_, handleBytes) in ParseBlock(indexBlock))
        {
            int hp = 0;
            ReadVarint64(handleBytes, ref hp, out ulong blockOffset);
            ReadVarint64(handleBytes, ref hp, out ulong blockSize);
            var dataBlock = ReadBlock(data, (int)blockOffset, (int)blockSize);
            foreach (var (k, v) in ParseBlock(dataBlock))
            {
                if (k.Length < 8) continue;
                ulong tag = BinaryPrimitives.ReadUInt64LittleEndian(k.AsSpan(k.Length - 8, 8));
                output.Add((k[..^8], v, tag >> 8, (byte)(tag & 0xFF)));
            }
        }
    }

    private static void ReadLogFile(string filePath, List<(byte[] Key, byte[] Val, ulong Seq, byte Type)> output)
    {
        var data = ReadSharedBytes(filePath);
        using var batchBuffer = new MemoryStream();
        int blockOffset = 0;
        while (blockOffset < data.Length)
        {
            int blockEnd = Math.Min(data.Length, blockOffset + WalBlockSize);
            int p = blockOffset;
            while (p + 7 <= blockEnd)
            {
                ushort length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(p + 4, 2));
                byte recordType = data[p + 6];
                p += 7;
                if (recordType == 0 || p + length > blockEnd) break;

                if (recordType == 1)
                {
                    batchBuffer.SetLength(0);
                    batchBuffer.Write(data, p, length);
                    ParseWriteBatch(batchBuffer.ToArray(), output);
                }
                else if (recordType == 2)
                {
                    batchBuffer.SetLength(0);
                    batchBuffer.Write(data, p, length);
                }
                else if (recordType == 3)
                {
                    batchBuffer.Write(data, p, length);
                }
                else if (recordType == 4)
                {
                    batchBuffer.Write(data, p, length);
                    ParseWriteBatch(batchBuffer.ToArray(), output);
                }
                p += length;
            }
            blockOffset += WalBlockSize;
        }
    }

    private static void ParseWriteBatch(byte[] wb, List<(byte[] Key, byte[] Val, ulong Seq, byte Type)> output)
    {
        if (wb.Length < 12) return;
        ulong seq = BinaryPrimitives.ReadUInt64LittleEndian(wb.AsSpan(0, 8));
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(wb.AsSpan(8, 4));
        int p = 12;
        for (uint i = 0; i < count && p < wb.Length; i++)
        {
            byte valueType = wb[p++];
            ReadVarint32(wb, ref p, out uint keyLen);
            if (p + keyLen > wb.Length) break;
            var key = wb.AsSpan(p, (int)keyLen).ToArray();
            p += (int)keyLen;

            var val = Array.Empty<byte>();
            if (valueType == 1)
            {
                ReadVarint32(wb, ref p, out uint valLen);
                if (p + valLen > wb.Length) break;
                val = wb.AsSpan(p, (int)valLen).ToArray();
                p += (int)valLen;
            }
            output.Add((key, val, seq + i, valueType));
        }
    }

    private static byte[] ReadBlock(byte[] file, int offset, int size)
    {
        if (offset < 0 || size < 0 || offset + size >= file.Length)
            return [];
        return file[offset + size] == 1
            ? DecompressSnappy(file.AsSpan(offset, size))
            : file.AsSpan(offset, size).ToArray();
    }

    private static List<(byte[] K, byte[] V)> ParseBlock(byte[] block)
    {
        var result = new List<(byte[], byte[])>();
        if (block.Length < 4) return result;
        uint numRestarts = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(block.Length - 4, 4));
        int limit = block.Length - 4 - (int)numRestarts * 4;
        if (limit <= 0) return result;

        int p = 0;
        byte[] prevKey = [];
        while (p < limit)
        {
            ReadVarint32(block, ref p, out uint shared);
            ReadVarint32(block, ref p, out uint nonShared);
            ReadVarint32(block, ref p, out uint valLen);
            if (shared > prevKey.Length || p + (int)nonShared + (int)valLen > limit) break;

            var key = new byte[shared + nonShared];
            if (shared > 0) prevKey.AsSpan(0, (int)shared).CopyTo(key);
            block.AsSpan(p, (int)nonShared).CopyTo(key.AsSpan((int)shared));
            p += (int)nonShared;

            var val = block.AsSpan(p, (int)valLen).ToArray();
            p += (int)valLen;
            result.Add((key, val));
            prevKey = key;
        }
        return result;
    }

    public static byte[] DecompressSnappy(ReadOnlySpan<byte> src)
    {
        int pos = 0;
        ReadVarint64(src, ref pos, out ulong uncompressedLen);
        if (uncompressedLen > 64 * 1024 * 1024) return [];

        var dst = new byte[(int)uncompressedLen];
        int outPos = 0;
        while (pos < src.Length && outPos < dst.Length)
        {
            byte tag = src[pos++];
            int type = tag & 0x03;
            if (type == 0)
            {
                int litLen = (tag >> 2) + 1;
                if (litLen > 60)
                {
                    int extraBytes = litLen - 60;
                    if (pos + extraBytes > src.Length) break;
                    litLen = 0;
                    for (int i = 0; i < extraBytes; i++)
                        litLen |= src[pos++] << (8 * i);
                    litLen += 1;
                }
                if (pos + litLen > src.Length || outPos + litLen > dst.Length) break;
                src.Slice(pos, litLen).CopyTo(dst.AsSpan(outPos));
                pos += litLen;
                outPos += litLen;
            }
            else
            {
                int copyLen, offset;
                if (type == 1)
                {
                    if (pos >= src.Length) break;
                    copyLen = ((tag >> 2) & 0x07) + 4;
                    offset = ((tag & 0xE0) << 3) | src[pos++];
                }
                else if (type == 2)
                {
                    if (pos + 2 > src.Length) break;
                    copyLen = (tag >> 2) + 1;
                    offset = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(pos, 2));
                    pos += 2;
                }
                else
                {
                    if (pos + 4 > src.Length) break;
                    copyLen = (tag >> 2) + 1;
                    offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(pos, 4));
                    pos += 4;
                }
                if (offset <= 0 || offset > outPos || outPos + copyLen > dst.Length) break;
                for (int i = 0; i < copyLen; i++)
                    dst[outPos + i] = dst[outPos - offset + i];
                outPos += copyLen;
            }
        }
        return outPos == dst.Length ? dst : dst[..outPos];
    }

    public static void ReadVarint32(ReadOnlySpan<byte> data, ref int pos, out uint value)
    {
        value = 0;
        int shift = 0;
        while (pos < data.Length && shift < 35)
        {
            byte b = data[pos++];
            value |= (uint)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) return;
            shift += 7;
        }
    }

    public static void ReadVarint64(ReadOnlySpan<byte> data, ref int pos, out ulong value)
    {
        value = 0;
        int shift = 0;
        while (pos < data.Length && shift < 70)
        {
            byte b = data[pos++];
            value |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) return;
            shift += 7;
        }
    }
}
