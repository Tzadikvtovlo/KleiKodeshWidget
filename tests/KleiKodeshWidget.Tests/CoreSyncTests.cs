using System.Text;
using KleiKodeshWidget.Core.ChromeData;
using KleiKodeshWidget.Core.Models;
using KleiKodeshWidget.Core.Services;
using Xunit;

namespace KleiKodeshWidget.Tests;

public sealed class CoreSyncTests
{
    [Fact]
    public void MergeRecentBooks_CombinesStandaloneAndWordSources()
    {
        var appBooks = new[]
        {
            new SyncedBookEntry
            {
                Key = "book:3860",
                Title = "משנה ברורה",
                BookId = 3860,
                Pinned = false,
                TimestampMs = 1000,
                Source = SyncSourceKind.StandaloneApp,
                DeepLink = "kitveihakodeshapp://book/3860",
            },
            new SyncedBookEntry
            {
                Key = "book:104",
                Title = "שבת",
                BookId = 104,
                Pinned = true,
                TimestampMs = 900,
                Source = SyncSourceKind.StandaloneApp,
                DeepLink = "kitveihakodeshapp://book/104",
            },
        };

        var wordBooks = new[]
        {
            new SyncedBookEntry
            {
                Key = "book:3860",
                Title = "משנה ברורה",
                BookId = 3860,
                Pinned = true,
                TimestampMs = 2000,
                LineIndex = 42,
                Source = SyncSourceKind.WordAddin,
                DeepLink = "kitveihakodeshapp://book/3860?index=42",
            },
        };

        var merged = KitveiStateReader.MergeRecentBooks(appBooks, wordBooks);
        Assert.Equal(2, merged.Count);

        var mb = merged.First(b => b.BookId == 3860);
        Assert.Equal(SyncSourceKind.Both, mb.Source);
        Assert.True(mb.Pinned);
        Assert.Equal(42, mb.LineIndex);
        Assert.Equal(2000, mb.TimestampMs);
        Assert.Contains("משותף", mb.SourceBadge);
    }

    [Fact]
    public void SnappyDecompress_HandlesLiteralsAndBackReferences()
    {
        // Uncompressed len = 10 ("ABCDEABCDE")
        // Tag 0 lit len 5 -> (4 << 2) | 0 = 0x10, "ABCDE"
        // Tag 1 copy len 5 (5-4=1 -> bits 2..4 = 0b001), offset 5 -> (1 << 2) | 1 = 0x05, 0x05
        byte[] compressed = [10, 0x10, (byte)'A', (byte)'B', (byte)'C', (byte)'D', (byte)'E', 0x05, 0x05];
        var raw = ChromiumLevelDbReader.DecompressSnappy(compressed);
        Assert.Equal("ABCDEABCDE", Encoding.ASCII.GetString(raw));
    }

    [Fact]
    public void V8ValueDecoder_DecodesObjectWithArrayAndStrings()
    {
        // IDB version 0x01, Blink 0xFF 0x15, V8 0xFF 0x10, Object 'o', key "title", val "שבת", key "id", val I 104, End '{' 2
        var bytes = new List<byte>
        {
            0x01, 0xFF, 0x15, 0xFF, 0x10,
            (byte)'o',
            (byte)'"', 5, (byte)'t', (byte)'i', (byte)'t', (byte)'l', (byte)'e',
            (byte)'S', 6, 0xD7, 0xA9, 0xD7, 0x91, 0xD7, 0xAA,
            (byte)'"', 2, (byte)'i', (byte)'d',
            (byte)'I', 0xD0, 0x01, // zigzag(104) = 208 = 0xD0 0x01
            (byte)'{', 2
        };

        var obj = V8ValueDecoder.DecodeIndexedDbValue(bytes.ToArray()) as Dictionary<string, object?>;
        Assert.NotNull(obj);
        Assert.Equal("שבת", obj!["title"]);
        Assert.Equal(104, obj["id"]);
    }
}
