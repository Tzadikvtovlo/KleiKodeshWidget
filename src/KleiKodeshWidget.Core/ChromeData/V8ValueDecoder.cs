using System.Buffers.Binary;
using System.Text;

namespace KleiKodeshWidget.Core.ChromeData;

/// <summary>
/// Decodes Chromium IndexedDB keys, database metadata, and Blink-wrapped V8 ValueSerializer payloads.
/// </summary>
public static class V8ValueDecoder
{
    public static Dictionary<string, ulong> ReadDatabaseIds(IReadOnlyDictionary<string, ChromiumLevelDbReader.Entry> liveEntries)
    {
        var dbs = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in liveEntries.Values)
        {
            var k = entry.Key;
            var v = entry.Value;
            // DatabaseNameMetadata key prefix: [0x00, 0x00, 0x00, 0x00, 201 (0xC9)]
            if (k.Length < 7 || k[0] != 0 || k[1] != 0 || k[2] != 0 || k[3] != 0 || k[4] != 201)
                continue;

            int kp = 5;
            ChromiumLevelDbReader.ReadVarint64(k, ref kp, out ulong originLenChars);
            int originBytes = (int)originLenChars * 2;
            if (kp + originBytes >= k.Length) continue;
            kp += originBytes;

            ChromiumLevelDbReader.ReadVarint64(k, ref kp, out ulong dbNameLenChars);
            int dbBytes = (int)dbNameLenChars * 2;
            if (kp + dbBytes > k.Length) continue;
            var dbName = Encoding.BigEndianUnicode.GetString(k, kp, dbBytes);

            int vp = 0;
            ChromiumLevelDbReader.ReadVarint64(v, ref vp, out ulong dbId);
            if (!string.IsNullOrEmpty(dbName) && dbId > 0)
                dbs[dbName] = dbId;
        }
        return dbs;
    }

    public static IEnumerable<byte[]> GetObjectStoreValues(
        IReadOnlyDictionary<string, ChromiumLevelDbReader.Entry> liveEntries,
        ulong dbId,
        byte objectStoreId = 1)
    {
        foreach (var entry in liveEntries.Values)
        {
            var k = entry.Key;
            // IndexedDB KeyPrefix: [0x00, dbId, storeId, indexId=1 (ObjectStoreData)]
            if (k.Length > 5 && k[0] == 0 && k[1] == (byte)dbId && k[2] == objectStoreId && k[3] == 1)
                yield return entry.Value;
        }
    }

    public static object? DecodeIndexedDbValue(byte[] raw)
    {
        if (raw is null || raw.Length < 3) return null;
        int pos = 0;
        ChromiumLevelDbReader.ReadVarint64(raw, ref pos, out _); // IndexedDB record version

        // Blink header: 0xFF <blinkVersion> [optional 0xFE <8-byte trailer offset><4-byte trailer flags>]
        if (pos + 1 < raw.Length && raw[pos] == 0xFF)
        {
            pos += 2;
            if (pos < raw.Length && raw[pos] == 0xFE)
            {
                pos++;
                while (pos < raw.Length && raw[pos] != 0xFF)
                    pos++;
            }
        }
        // V8 ValueSerializer header: 0xFF <v8Version>
        if (pos + 1 < raw.Length && raw[pos] == 0xFF)
            pos += 2;

        return ReadValue(raw, ref pos);
    }

    private static object? ReadValue(byte[] buf, ref int pos)
    {
        while (pos < buf.Length && buf[pos] == 0x00) pos++; // Padding
        if (pos >= buf.Length) return null;

        byte tag = buf[pos++];
        switch ((char)tag)
        {
            case 'V': // Version tag
                ChromiumLevelDbReader.ReadVarint32(buf, ref pos, out _);
                return ReadValue(buf, ref pos);
            case '_': // Undefined
            case '0': // Null
                return null;
            case 'T': return true;
            case 'F': return false;
            case 'I':
            {
                ChromiumLevelDbReader.ReadVarint32(buf, ref pos, out uint zz);
                return (int)((zz >> 1) ^ (uint)-(int)(zz & 1));
            }
            case 'U':
            {
                ChromiumLevelDbReader.ReadVarint32(buf, ref pos, out uint u);
                return (long)u;
            }
            case 'N':
            {
                if (pos + 8 > buf.Length) return null;
                double d = BinaryPrimitives.ReadDoubleLittleEndian(buf.AsSpan(pos, 8));
                pos += 8;
                return d;
            }
            case '"': // One-byte Latin1 string
            {
                ChromiumLevelDbReader.ReadVarint32(buf, ref pos, out uint len);
                if (pos + len > buf.Length) return "";
                var s = Encoding.Latin1.GetString(buf, pos, (int)len);
                pos += (int)len;
                return s;
            }
            case 'S': // UTF-8 string
            {
                ChromiumLevelDbReader.ReadVarint32(buf, ref pos, out uint len);
                if (pos + len > buf.Length) return "";
                var s = Encoding.UTF8.GetString(buf, pos, (int)len);
                pos += (int)len;
                return s;
            }
            case 'c': // Two-byte UTF-16LE string
            {
                ChromiumLevelDbReader.ReadVarint32(buf, ref pos, out uint len);
                if (pos + len > buf.Length) return "";
                var s = Encoding.Unicode.GetString(buf, pos, (int)len);
                pos += (int)len;
                return s;
            }
            case 'D': // Date (IEEE-754 ms)
            {
                if (pos + 8 > buf.Length) return null;
                double ms = BinaryPrimitives.ReadDoubleLittleEndian(buf.AsSpan(pos, 8));
                pos += 8;
                return ms;
            }
            case 'o': // JSObject
            {
                var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
                while (pos < buf.Length)
                {
                    while (pos < buf.Length && buf[pos] == 0x00) pos++;
                    if (pos < buf.Length && buf[pos] == '{')
                    {
                        pos++;
                        ChromiumLevelDbReader.ReadVarint32(buf, ref pos, out _);
                        break;
                    }
                    int before = pos;
                    var key = ReadValue(buf, ref pos)?.ToString();
                    var val = ReadValue(buf, ref pos);
                    if (key is not null) dict[key] = val;
                    if (pos <= before) break;
                }
                return dict;
            }
            case 'A': // DenseJSArray
            {
                ChromiumLevelDbReader.ReadVarint32(buf, ref pos, out uint len);
                var list = new List<object?>((int)Math.Min(len, 4096));
                for (int i = 0; i < (int)len && pos < buf.Length; i++)
                {
                    if (buf[pos] == '-')
                    {
                        pos++;
                        list.Add(null);
                    }
                    else
                    {
                        list.Add(ReadValue(buf, ref pos));
                    }
                }
                while (pos < buf.Length)
                {
                    while (pos < buf.Length && buf[pos] == 0x00) pos++;
                    if (pos < buf.Length && buf[pos] == '$')
                    {
                        pos++;
                        ChromiumLevelDbReader.ReadVarint32(buf, ref pos, out _);
                        ChromiumLevelDbReader.ReadVarint32(buf, ref pos, out _);
                        break;
                    }
                    int before = pos;
                    _ = ReadValue(buf, ref pos);
                    _ = ReadValue(buf, ref pos);
                    if (pos <= before) break;
                }
                return list;
            }
            case 'a': // SparseJSArray
            {
                ChromiumLevelDbReader.ReadVarint32(buf, ref pos, out _);
                var map = new SortedDictionary<int, object?>();
                while (pos < buf.Length)
                {
                    while (pos < buf.Length && buf[pos] == 0x00) pos++;
                    if (pos < buf.Length && buf[pos] == '@')
                    {
                        pos++;
                        ChromiumLevelDbReader.ReadVarint32(buf, ref pos, out _);
                        ChromiumLevelDbReader.ReadVarint32(buf, ref pos, out _);
                        break;
                    }
                    int before = pos;
                    var k = ReadValue(buf, ref pos);
                    var v = ReadValue(buf, ref pos);
                    if (k is int idx) map[idx] = v;
                    if (pos <= before) break;
                }
                return map.Values.ToList();
            }
            default:
                return null;
        }
    }
}
