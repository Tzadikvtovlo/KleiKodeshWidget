using System.Text;
using System.Text.Json;
using KleiKodeshWidget.Core.ChromeData;
using KleiKodeshWidget.Core.Models;

namespace KleiKodeshWidget.Core.Services;

/// <summary>
/// Reads WebView2 IndexedDB + LocalStorage for BOTH KitveiHakodesh Standalone ("webcache-standalone")
/// and Klei Kodesh Word Add-in ("webcache"), merging and labeling entries with their origin.
/// </summary>
public static class KitveiStateReader
{
    public sealed record ProfileResult(
        List<SyncedBookEntry> RecentBooks,
        List<SyncedBookEntry> OpenTabs,
        List<RecentSearchEntry> Searches,
        List<HebrewBooksHistoryItem> HbHistory,
        string? CityName,
        int? CityId,
        bool Found,
        string? ThemePreset = null);

    public static ProfileResult ReadProfile(string installRoot, string profileFolderName, SyncSourceKind sourceKind)
    {
        var baseDefault = Path.Combine(installRoot, "KitveiHakodesh", profileFolderName, "EBWebView", "Default");
        var idbDir = Path.Combine(baseDefault, "IndexedDB", "http_kitveihakodesh-app_0.indexeddb.leveldb");
        var lsDir = Path.Combine(baseDefault, "Local Storage", "leveldb");

        bool idbExists = Directory.Exists(idbDir);
        bool lsExists = Directory.Exists(lsDir);
        if (!idbExists && !lsExists)
            return new ProfileResult([], [], [], [], null, null, false);

        var recent = new Dictionary<string, SyncedBookEntry>(StringComparer.OrdinalIgnoreCase);
        var openTabs = new List<SyncedBookEntry>();
        var searches = new List<RecentSearchEntry>();
        var hbHistory = new List<HebrewBooksHistoryItem>();
        string? cityName = null;
        int? cityId = null;
        string? themePreset = null;

        if (idbExists)
        {
            var idbEntries = ChromiumLevelDbReader.ReadLiveEntries(idbDir);
            var dbIds = V8ValueDecoder.ReadDatabaseIds(idbEntries);

            if (dbIds.TryGetValue("app-recent-tabs", out ulong recentTabsDbId))
            {
                foreach (var raw in V8ValueDecoder.GetObjectStoreValues(idbEntries, recentTabsDbId))
                {
                    if (V8ValueDecoder.DecodeIndexedDbValue(raw) is Dictionary<string, object?> root &&
                        root.TryGetValue("tabs", out var tabsObj) &&
                        tabsObj is IEnumerable<object?> tabs)
                    {
                        foreach (var item in tabs.OfType<Dictionary<string, object?>>())
                        {
                            var entry = ParseRecentLocation(item, sourceKind);
                            if (entry is not null) UpsertRecent(recent, entry);
                        }
                    }
                }
            }

            if (dbIds.TryGetValue("app-recently-opened", out ulong recentlyOpenedDbId))
            {
                foreach (var raw in V8ValueDecoder.GetObjectStoreValues(idbEntries, recentlyOpenedDbId))
                {
                    var decoded = V8ValueDecoder.DecodeIndexedDbValue(raw);
                    IEnumerable<Dictionary<string, object?>> items = decoded switch
                    {
                        IEnumerable<object?> arr => arr.OfType<Dictionary<string, object?>>(),
                        Dictionary<string, object?> d when d.TryGetValue("items", out var inner) && inner is IEnumerable<object?> arr2 => arr2.OfType<Dictionary<string, object?>>(),
                        Dictionary<string, object?> single => [single],
                        _ => []
                    };
                    foreach (var item in items)
                    {
                        var entry = ParseRecentLocation(item, sourceKind);
                        if (entry is not null) UpsertRecent(recent, entry);
                    }
                }
            }

            if (dbIds.TryGetValue("app-tabs", out ulong openTabsDbId))
            {
                foreach (var raw in V8ValueDecoder.GetObjectStoreValues(idbEntries, openTabsDbId))
                {
                    if (V8ValueDecoder.DecodeIndexedDbValue(raw) is Dictionary<string, object?> root &&
                        root.TryGetValue("tabs", out var tabsObj) &&
                        tabsObj is IEnumerable<object?> tabs)
                    {
                        foreach (var item in tabs.OfType<Dictionary<string, object?>>())
                        {
                            var entry = ParseRecentLocation(item, sourceKind);
                            if (entry is not null) openTabs.Add(entry);
                        }
                    }
                }
            }

            if (dbIds.TryGetValue("app-hb-history", out ulong hbDbId))
            {
                foreach (var raw in V8ValueDecoder.GetObjectStoreValues(idbEntries, hbDbId))
                {
                    var decoded = V8ValueDecoder.DecodeIndexedDbValue(raw);
                    IEnumerable<Dictionary<string, object?>> items = decoded switch
                    {
                        IEnumerable<object?> arr => arr.OfType<Dictionary<string, object?>>(),
                        Dictionary<string, object?> d when d.TryGetValue("items", out var inner) && inner is IEnumerable<object?> arr2 => arr2.OfType<Dictionary<string, object?>>(),
                        Dictionary<string, object?> single => [single],
                        _ => []
                    };
                    foreach (var item in items)
                    {
                        var id = Str(item, "id") ?? Str(item, "hbId") ?? Str(item, "bookId") ?? "";
                        var title = Str(item, "title") ?? Str(item, "heTitle") ?? "";
                        if (string.IsNullOrWhiteSpace(title)) continue;
                        hbHistory.Add(new HebrewBooksHistoryItem(
                            id,
                            title,
                            Str(item, "author"),
                            Str(item, "filePath") ?? Str(item, "localPath"),
                            Num(item, "lastAccessedAt") ?? Num(item, "timestamp") ?? 0,
                            sourceKind));
                    }
                }
            }
        }

        if (lsExists)
        {
            var ls = ChromiumLevelDbReader.ReadLiveEntries(lsDir);
            foreach (var entry in ls.Values)
            {
                if (entry.Key.Length < 4 || entry.Key[0] != (byte)'_') continue;
                var fullKey = Encoding.UTF8.GetString(entry.Key);
                var val = DecodeLocalStorageValue(entry.Value);
                if (string.IsNullOrEmpty(val)) continue;

                if (fullKey.EndsWith("kitvei-hakodesh.zmanim.cityName", StringComparison.Ordinal))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(val);
                        if (doc.RootElement.TryGetProperty("he", out var heEl))
                            cityName = heEl.GetString();
                        if (doc.RootElement.TryGetProperty("id", out var idEl) && idEl.TryGetInt32(out int cid))
                            cityId = cid;
                    }
                    catch { }
                }
                else if (fullKey.EndsWith("kitvei-hakodesh.zmanim.city", StringComparison.Ordinal))
                {
                    if (int.TryParse(val, out int cid)) cityId ??= cid;
                }
                else if (fullKey.EndsWith("kitvei-hakodesh.recent-searches.fts-search", StringComparison.Ordinal))
                {
                    ParseSearchArray(val, "fts", sourceKind, searches);
                }
                else if (fullKey.EndsWith("kitvei-hakodesh.recent-searches.book-view-search", StringComparison.Ordinal))
                {
                    ParseSearchArray(val, "book", sourceKind, searches);
                }
                else if (openTabs.Count == 0 && fullKey.Contains("kitvei-hakodesh.tabs:", StringComparison.Ordinal))
                {
                    ParseOpenTabsJson(val, sourceKind, openTabs);
                }
                else if (fullKey.EndsWith("app.theme", StringComparison.Ordinal))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(val);
                        if (doc.RootElement.TryGetProperty("themePreset", out var tpEl))
                            themePreset = tpEl.GetString();
                    }
                    catch { }
                }
            }
        }

        return new ProfileResult(
            recent.Values.OrderByDescending(x => x.Pinned).ThenByDescending(x => x.TimestampMs).ToList(),
            openTabs,
            searches,
            hbHistory.OrderByDescending(x => x.TimestampMs).ToList(),
            cityName,
            cityId,
            true,
            themePreset);
    }

    public static List<SyncedBookEntry> MergeRecentBooks(
        IEnumerable<SyncedBookEntry> standalone,
        IEnumerable<SyncedBookEntry> wordAddin)
    {
        var merged = new Dictionary<string, SyncedBookEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in standalone.Concat(wordAddin))
            UpsertRecent(merged, item);

        return merged.Values
            .OrderByDescending(x => x.Pinned)
            .ThenByDescending(x => x.TimestampMs)
            .ToList();
    }

    private static void UpsertRecent(Dictionary<string, SyncedBookEntry> target, SyncedBookEntry item)
    {
        if (target.TryGetValue(item.Key, out var existing))
        {
            var latest = item.TimestampMs >= existing.TimestampMs ? item : existing;
            target[item.Key] = latest with
            {
                Pinned = existing.Pinned || item.Pinned,
                Source = existing.Source | item.Source,
                TimestampMs = Math.Max(existing.TimestampMs, item.TimestampMs),
            };
        }
        else
        {
            target[item.Key] = item;
        }
    }

    private static SyncedBookEntry? ParseRecentLocation(Dictionary<string, object?> dict, SyncSourceKind sourceKind)
    {
        var route = Str(dict, "route") ?? "/book-view";
        var title = Str(dict, "title");
        if (string.IsNullOrWhiteSpace(title)) return null;

        // Skip transient/home/search pseudo-tabs unless backed by a book or file
        int? bookId = Int(dict, "bookId");
        var localFilePath = Str(dict, "localFilePath");
        var localFileName = Str(dict, "localFileName");
        if (route == "/" && bookId is null && string.IsNullOrEmpty(localFilePath)) return null;
        if (route == "/search" && bookId is null && string.IsNullOrEmpty(localFilePath)) return null;

        int? lineIndex = null;
        if (dict.TryGetValue("position", out var posObj) && posObj is Dictionary<string, object?> pos)
            lineIndex = Int(pos, "scrollIndex") ?? Int(pos, "pdfPage");

        var rawKey = Str(dict, "key");
        string canonicalKey = bookId is int id
            ? $"book:{id}"
            : !string.IsNullOrWhiteSpace(localFilePath)
                ? $"file:{localFilePath.ToLowerInvariant()}"
                : !string.IsNullOrWhiteSpace(rawKey)
                    ? rawKey
                    : $"title:{title}";

        long ts = Num(dict, "lastAccessedAt")
            ?? Num(dict, "lastVisitedAt")
            ?? Num(dict, "recentStamp")
            ?? Num(dict, "scoredAt")
            ?? 0;

        string deepLink = bookId is int bid
            ? (lineIndex is > 0 ? $"kitveihakodeshapp://book/{bid}?index={lineIndex.Value}" : $"kitveihakodeshapp://book/{bid}")
            : !string.IsNullOrWhiteSpace(localFilePath)
                ? localFilePath
                : $"kitveihakodeshapp://book/{Uri.EscapeDataString(title.Trim())}";

        return new SyncedBookEntry
        {
            Key = canonicalKey,
            Title = title.Trim(),
            BookId = bookId,
            Route = route,
            TocPath = Str(dict, "tocPath"),
            CategoryPath = Str(dict, "categoryPath"),
            LocalFilePath = localFilePath,
            LocalFileName = localFileName,
            LineIndex = lineIndex,
            Pinned = Bool(dict, "pinned"),
            TimestampMs = ts,
            Source = sourceKind,
            DeepLink = deepLink,
        };
    }

    private static void ParseSearchArray(string json, string kind, SyncSourceKind source, List<RecentSearchEntry> dest)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var q = el.GetString();
                if (!string.IsNullOrWhiteSpace(q))
                    dest.Add(new RecentSearchEntry(q.Trim(), kind, source));
            }
        }
        catch { }
    }

    private static void ParseOpenTabsJson(string json, SyncSourceKind source, List<SyncedBookEntry> dest)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("tabs", out var tabs) || tabs.ValueKind != JsonValueKind.Array) return;
            foreach (var el in tabs.EnumerateArray())
            {
                var title = el.TryGetProperty("title", out var tEl) ? tEl.GetString() : null;
                var route = el.TryGetProperty("route", out var rEl) ? rEl.GetString() ?? "/book-view" : "/book-view";
                int? bookId = el.TryGetProperty("bookId", out var bEl) && bEl.TryGetInt32(out int bid) ? bid : null;
                if (string.IsNullOrWhiteSpace(title) || route == "/") continue;
                dest.Add(new SyncedBookEntry
                {
                    Key = bookId is int id ? $"book:{id}" : $"tab:{title}",
                    Title = title,
                    BookId = bookId,
                    Route = route,
                    Source = source,
                    DeepLink = bookId is int bid2 ? $"kitveihakodeshapp://book/{bid2}" : $"kitveihakodeshapp://book/{Uri.EscapeDataString(title.Trim())}",
                });
            }
        }
        catch { }
    }

    private static string DecodeLocalStorageValue(byte[] v)
    {
        if (v.Length <= 1) return "";
        return v[0] switch
        {
            1 => Encoding.UTF8.GetString(v, 1, v.Length - 1),
            0 => Encoding.Unicode.GetString(v, 1, v.Length - 1),
            _ => ""
        };
    }

    private static string? Str(Dictionary<string, object?> d, string key)
    {
        if (!d.TryGetValue(key, out var v) || v is null) return null;
        if (v is string s) return s;
        if (v is IEnumerable<object?> list)
        {
            var parts = list.Select(x => x?.ToString()?.Trim()).Where(x => !string.IsNullOrEmpty(x));
            var joined = string.Join(" / ", parts);
            return string.IsNullOrEmpty(joined) ? null : joined;
        }
        return v.ToString();
    }

    private static int? Int(Dictionary<string, object?> d, string key)
    {
        if (!d.TryGetValue(key, out var v) || v is null) return null;
        return v switch
        {
            int i => i,
            long l => (int)l,
            double db => (int)db,
            _ => int.TryParse(v.ToString(), out int parsed) ? parsed : null
        };
    }

    private static long? Num(Dictionary<string, object?> d, string key)
    {
        if (!d.TryGetValue(key, out var v) || v is null) return null;
        return v switch
        {
            long l => l,
            int i => i,
            double db => (long)db,
            _ => long.TryParse(v.ToString(), out long parsed) ? parsed : null
        };
    }

    private static bool Bool(Dictionary<string, object?> d, string key) =>
        d.TryGetValue(key, out var v) && v is bool b && b;
}
