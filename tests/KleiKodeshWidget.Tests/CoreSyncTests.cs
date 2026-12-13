using System.Text;
using KleiKodeshWidget.Core.ChromeData;
using KleiKodeshWidget.Core.Models;
using KleiKodeshWidget.Core.Services;
using Microsoft.Data.Sqlite;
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

    [Fact]
    public void ResolveBookLocationLabels_ResolvesTocAltTocSlottedDbAndHeRef()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"kk-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var mainDb = Path.Combine(tempDir, "seforim.db");
            var extraDb = Path.Combine(tempDir, "unofficial.db");

            using (var conn = new SqliteConnection($"Data Source={mainDb};Pooling=False"))
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE book (id INTEGER PRIMARY KEY, title TEXT, categoryId INTEGER, heShortDesc TEXT, orderIndex INTEGER);
                    CREATE TABLE category (id INTEGER PRIMARY KEY, title TEXT, parentId INTEGER);
                    CREATE TABLE line (id INTEGER PRIMARY KEY, bookId INTEGER, lineIndex INTEGER, heRef TEXT);
                    CREATE TABLE tocText (id INTEGER PRIMARY KEY, text TEXT);
                    CREATE TABLE tocEntry (id INTEGER PRIMARY KEY, bookId INTEGER, parentId INTEGER, textId INTEGER, level INTEGER, lineId INTEGER);
                    CREATE TABLE alt_toc_entry (id INTEGER PRIMARY KEY, textId INTEGER, level INTEGER, lineId INTEGER);

                    INSERT INTO book VALUES (10, 'שו"ת מהרי״א', NULL, NULL, 1);
                    INSERT INTO book VALUES (20, 'משנה ברורה', NULL, NULL, 2);

                    -- Book 10: duplicated root title without gershayim -> should strip, plus siman + alt ot
                    INSERT INTO line VALUES (101, 10, 0, NULL);
                    INSERT INTO line VALUES (102, 10, 100, NULL);
                    INSERT INTO line VALUES (103, 10, 120, '904');
                    INSERT INTO line VALUES (104, 10, 125, NULL);

                    INSERT INTO tocText VALUES (1, 'שות מהריא');
                    INSERT INTO tocText VALUES (2, 'סימן קס');
                    INSERT INTO tocText VALUES (3, 'אות ל');

                    INSERT INTO tocEntry VALUES (1, 10, NULL, 1, 1, 101);
                    INSERT INTO tocEntry VALUES (2, 10, 1, 2, 2, 102);
                    INSERT INTO alt_toc_entry VALUES (1, 3, 1, 103);

                    -- Book 20: no tocEntry, only heRef fallback (Hebrew vs numeric)
                    INSERT INTO line VALUES (201, 20, 50, '904');
                    INSERT INTO line VALUES (202, 20, 60, 'משנה ברורה, סימן א סעיף ב');
                    """;
                cmd.ExecuteNonQuery();
            }

            // Extra slotted DB WITHOUT alt_toc_entry table (mirrors otzarya-unofficial-books.db)
            using (var conn = new SqliteConnection($"Data Source={extraDb};Pooling=False"))
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE book (id INTEGER PRIMARY KEY, title TEXT, categoryId INTEGER, heShortDesc TEXT, orderIndex INTEGER);
                    CREATE TABLE category (id INTEGER PRIMARY KEY, title TEXT, parentId INTEGER);
                    CREATE TABLE line (id INTEGER PRIMARY KEY, bookId INTEGER, lineIndex INTEGER, heRef TEXT);
                    CREATE TABLE tocText (id INTEGER PRIMARY KEY, text TEXT);
                    CREATE TABLE tocEntry (id INTEGER PRIMARY KEY, bookId INTEGER, parentId INTEGER, textId INTEGER, level INTEGER, lineId INTEGER);

                    INSERT INTO book VALUES (7424, 'שיח שרפי קודש', NULL, NULL, 1);
                    INSERT INTO line VALUES (1, 7424, 4700, NULL);
                    INSERT INTO tocText VALUES (1, 'חלק ג');
                    INSERT INTO tocEntry VALUES (1, 7424, NULL, 1, 1, 1);
                    """;
                cmd.ExecuteNonQuery();
            }

            var service = new SeforimCatalogService(
                mainDb,
                new Dictionary<int, string> { [1] = extraDb });

            var slottedBookId = SeforimCatalogService.ToGlobalBookId(1, 7424);
            Assert.Equal(50_007_424, slottedBookId);

            var resolved = service.ResolveBookLocationLabels(
            [
                (10, 125, "שו\"ת מהרי״א"),
                (20, 50, "משנה ברורה"),
                (20, 60, "משנה ברורה"),
                (slottedBookId, 4736, "שיח שרפי קודש"),
            ]);

            Assert.Equal("סימן קס · אות ל", resolved[(10, 125)]);
            Assert.False(resolved.ContainsKey((20, 50)));
            Assert.Equal("סימן א סעיף ב", resolved[(20, 60)]);
            Assert.Equal("חלק ג", resolved[(slottedBookId, 4736)]);

            Assert.Equal(
                "סימן א · סעיף ב · ס״ק ג",
                SeforimCatalogService.CleanExistingTocPath(
                    "שולחן ערוך · שולחן ערוך · חלק א · סימן א · סעיף ב · ס״ק ג",
                    "שולחן ערוך"));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }
}
