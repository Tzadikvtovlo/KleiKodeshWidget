using System.Text;
using Microsoft.Data.Sqlite;
using KleiKodeshWidget.Core.Models;

namespace KleiKodeshWidget.Core.Services;

public sealed class SeforimCatalogService
{
    public const int LibrarySlotBand = 50_000_000;

    private readonly Dictionary<int, string> _slotPaths;

    public IReadOnlyList<string> DatabasePaths { get; }

    public SeforimCatalogService(IEnumerable<string> dbPaths)
        : this(null, BuildSequentialSlotMap(dbPaths), null)
    {
    }

    public SeforimCatalogService(
        string? mainDbPath,
        IReadOnlyDictionary<int, string>? slottedExtraDbs,
        IEnumerable<string>? legacyExtraDbs = null)
    {
        var slots = new Dictionary<int, string>();
        if (!string.IsNullOrWhiteSpace(mainDbPath) && File.Exists(mainDbPath))
            slots[0] = mainDbPath;

        if (slottedExtraDbs is not null)
        {
            foreach (var (slot, path) in slottedExtraDbs)
            {
                if (slot >= 0 && !string.IsNullOrWhiteSpace(path) && File.Exists(path) && !slots.ContainsKey(slot))
                    slots[slot] = path;
            }
        }

        if (legacyExtraDbs is not null)
        {
            int nextSlot = slots.Keys.Where(k => k > 0).DefaultIfEmpty(0).Max() + 1;
            foreach (var path in legacyExtraDbs)
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;
                if (slots.Values.Contains(path, StringComparer.OrdinalIgnoreCase)) continue;
                slots[nextSlot++] = path;
            }
        }

        _slotPaths = slots;
        DatabasePaths = slots
            .OrderBy(kv => kv.Key)
            .Select(kv => kv.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static Dictionary<int, string> BuildSequentialSlotMap(IEnumerable<string> dbPaths)
    {
        var map = new Dictionary<int, string>();
        int idx = 0;
        foreach (var path in dbPaths)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;
            if (map.Values.Contains(path, StringComparer.OrdinalIgnoreCase)) continue;
            map[idx++] = path;
        }
        return map;
    }

    public static (int Slot, int LocalId) ResolveBookSlotAndId(int globalBookId)
    {
        if (globalBookId < LibrarySlotBand)
            return (0, globalBookId);
        int slot = globalBookId / LibrarySlotBand;
        return (slot, globalBookId - slot * LibrarySlotBand);
    }

    public static int ToGlobalBookId(int slot, int localId) =>
        slot <= 0 ? localId : slot * LibrarySlotBand + localId;

    public int GetTotalBookCount()
    {
        int total = 0;
        foreach (var path in DatabasePaths)
        {
            try
            {
                using var conn = OpenReadOnly(path);
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT COUNT(*) FROM book";
                total += Convert.ToInt32(cmd.ExecuteScalar());
            }
            catch { }
        }
        return total;
    }

    public string? GetBookTitle(int bookId)
    {
        var (slot, localId) = ResolveBookSlotAndId(bookId);
        if (_slotPaths.TryGetValue(slot, out var slotPath))
        {
            var title = QueryBookTitle(slotPath, localId);
            if (!string.IsNullOrWhiteSpace(title)) return title;
        }

        foreach (var path in DatabasePaths)
        {
            var title = QueryBookTitle(path, localId);
            if (!string.IsNullOrWhiteSpace(title)) return title;
        }
        return null;
    }

    private static string? QueryBookTitle(string dbPath, int localBookId)
    {
        try
        {
            using var conn = OpenReadOnly(dbPath);
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT title FROM book WHERE id = $id LIMIT 1";
            cmd.Parameters.AddWithValue("$id", localBookId);
            return cmd.ExecuteScalar()?.ToString();
        }
        catch
        {
            return null;
        }
    }

    public Dictionary<(int BookId, int LineIndex), string> ResolveBookLocationLabels(
        IEnumerable<(int BookId, int LineIndex, string? Title)> targets)
    {
        var result = new Dictionary<(int BookId, int LineIndex), string>();
        if (_slotPaths.Count == 0) return result;

        foreach (var slotGroup in targets
            .Where(t => t.BookId > 0 && t.LineIndex >= 0)
            .DistinctBy(t => (t.BookId, t.LineIndex))
            .GroupBy(t => ResolveBookSlotAndId(t.BookId).Slot))
        {
            if (!_slotPaths.TryGetValue(slotGroup.Key, out var dbPath)) continue;
            try
            {
                using var conn = OpenReadOnly(dbPath);
                foreach (var item in slotGroup)
                {
                    var (_, localId) = ResolveBookSlotAndId(item.BookId);
                    var label = ResolveLocationFromConnection(conn, localId, item.LineIndex, item.Title);
                    if (!string.IsNullOrWhiteSpace(label))
                        result[(item.BookId, item.LineIndex)] = label!;
                }
            }
            catch { }
        }

        return result;
    }

    internal static string? ResolveLocationFromConnection(
        SqliteConnection conn,
        int localBookId,
        int lineIndex,
        string? bookTitle)
    {
        var effectiveTitle = bookTitle;
        if (string.IsNullOrWhiteSpace(effectiveTitle))
        {
            try
            {
                using var tCmd = conn.CreateCommand();
                tCmd.CommandText = "SELECT title FROM book WHERE id = $b LIMIT 1";
                tCmd.Parameters.AddWithValue("$b", localBookId);
                effectiveTitle = tCmd.ExecuteScalar()?.ToString();
            }
            catch { }
        }

        var segments = new List<string>();
        int matchedMainLine = -1;

        try
        {
            int? entryId = null;
            using (var findCmd = conn.CreateCommand())
            {
                findCmd.CommandText = """
                    SELECT te.id, ln.lineIndex
                    FROM line ln
                    JOIN tocEntry te ON te.lineId = ln.id
                    WHERE ln.bookId = $b AND te.bookId = $b AND ln.lineIndex <= $l
                    ORDER BY ln.lineIndex DESC, te.level DESC, te.id DESC
                    LIMIT 1
                    """;
                findCmd.Parameters.AddWithValue("$b", localBookId);
                findCmd.Parameters.AddWithValue("$l", lineIndex);
                using var r = findCmd.ExecuteReader();
                if (r.Read())
                {
                    entryId = r.GetInt32(0);
                    matchedMainLine = r.IsDBNull(1) ? -1 : r.GetInt32(1);
                }
            }

            if (entryId is int eid)
            {
                using var ancCmd = conn.CreateCommand();
                ancCmd.CommandText = """
                    WITH RECURSIVE anc(id, parentId, text, depth) AS (
                        SELECT te.id, te.parentId, tt.text, 0
                        FROM tocEntry te
                        JOIN tocText tt ON tt.id = te.textId
                        WHERE te.id = $eid
                        UNION ALL
                        SELECT p.id, p.parentId, pt.text, a.depth + 1
                        FROM anc a
                        JOIN tocEntry p ON p.id = a.parentId
                        JOIN tocText pt ON pt.id = p.textId
                        WHERE a.depth < 12
                    )
                    SELECT text FROM anc ORDER BY depth DESC
                    """;
                ancCmd.Parameters.AddWithValue("$eid", eid);
                using var ar = ancCmd.ExecuteReader();
                while (ar.Read())
                {
                    var seg = ar.IsDBNull(0) ? "" : ar.GetString(0).Trim();
                    if (!string.IsNullOrWhiteSpace(seg))
                        segments.Add(seg);
                }
            }
        }
        catch { }

        StripRedundantTitleSegments(segments, effectiveTitle);

        // Append finer alternate TOC entry (e.g. Seif / Ot) when deeper than the main TOC match
        if (lineIndex > matchedMainLine)
        {
            try
            {
                using var altCmd = conn.CreateCommand();
                altCmd.CommandText = """
                    SELECT tt.text
                    FROM line ln
                    JOIN alt_toc_entry ae ON ae.lineId = ln.id
                    JOIN tocText tt ON tt.id = ae.textId
                    WHERE ln.bookId = $b AND ln.lineIndex <= $l AND ln.lineIndex > $after
                    ORDER BY ln.lineIndex DESC, ae.level DESC, ae.id DESC
                    LIMIT 1
                    """;
                altCmd.Parameters.AddWithValue("$b", localBookId);
                altCmd.Parameters.AddWithValue("$l", lineIndex);
                altCmd.Parameters.AddWithValue("$after", matchedMainLine);
                var altText = altCmd.ExecuteScalar()?.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(altText) &&
                    !SameNormalized(altText, effectiveTitle) &&
                    (segments.Count == 0 || !SameNormalized(altText, segments[^1])))
                {
                    segments.Add(altText);
                }
            }
            catch { }
        }

        if (segments.Count > 0)
        {
            var tail = segments.Count > 3 ? segments.Skip(segments.Count - 3) : segments;
            return string.Join(" · ", tail);
        }

        // Fallback to line.heRef if it carries a meaningful Hebrew heading (not a bare line number)
        try
        {
            using var refCmd = conn.CreateCommand();
            refCmd.CommandText = "SELECT heRef FROM line WHERE bookId = $b AND lineIndex = $l LIMIT 1";
            refCmd.Parameters.AddWithValue("$b", localBookId);
            refCmd.Parameters.AddWithValue("$l", lineIndex);
            var heRef = refCmd.ExecuteScalar()?.ToString()?.Trim();
            if (!string.IsNullOrWhiteSpace(heRef))
            {
                var cleaned = StripTitlePrefixFromRef(heRef, effectiveTitle);
                if (!string.IsNullOrWhiteSpace(cleaned) && ContainsHebrewLetter(cleaned))
                    return cleaned;
            }
        }
        catch { }

        return null;
    }

    public static string? CleanExistingTocPath(string? tocPath, string? bookTitle)
    {
        if (string.IsNullOrWhiteSpace(tocPath)) return null;
        var parts = tocPath
            .Split(new[] { " · ", " / ", " › " }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        StripRedundantTitleSegments(parts, bookTitle);
        if (parts.Count == 0) return null;
        var tail = parts.Count > 3 ? parts.Skip(parts.Count - 3) : parts;
        return string.Join(" · ", tail);
    }

    private static void StripRedundantTitleSegments(List<string> segments, string? bookTitle)
    {
        while (segments.Count > 0 && SameNormalized(segments[0], bookTitle))
            segments.RemoveAt(0);

        // Collapse consecutive identical segments (e.g. duplicated root nodes)
        for (int i = segments.Count - 1; i > 0; i--)
        {
            if (SameNormalized(segments[i], segments[i - 1]))
                segments.RemoveAt(i);
        }
    }

    private static string StripTitlePrefixFromRef(string heRef, string? bookTitle)
    {
        var trimmed = heRef.Trim();
        if (string.IsNullOrWhiteSpace(bookTitle)) return trimmed;
        var titleTrim = bookTitle.Trim();
        if (trimmed.StartsWith(titleTrim, StringComparison.Ordinal))
        {
            var rest = trimmed[titleTrim.Length..].TrimStart(' ', ',', ':', '-', '·');
            return rest.Trim();
        }
        return trimmed;
    }

    private static bool ContainsHebrewLetter(string text) =>
        text.Any(ch => ch >= '\u05D0' && ch <= '\u05EA');

    private static bool SameNormalized(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        return string.Equals(NormalizeForCompare(a), NormalizeForCompare(b), StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeForCompare(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char ch in s)
        {
            if (ch is '"' or '\'' or '״' or '׳' or '-' or '–' or ',' or '.' or ':' or ' ') continue;
            sb.Append(ch);
        }
        return sb.ToString();
    }

    public List<CatalogBookItem> SearchBooks(string query, int limit = 24)
    {
        var results = new List<CatalogBookItem>();
        if (string.IsNullOrWhiteSpace(query)) return results;
        var clean = query.Trim();
        foreach (var (slot, path) in _slotPaths.OrderBy(kv => kv.Key))
        {
            if (results.Count >= limit) break;
            try
            {
                using var conn = OpenReadOnly(path);
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    WITH RECURSIVE cat_path(id, title, path) AS (
                        SELECT id, title, title FROM category WHERE parentId IS NULL
                        UNION ALL
                        SELECT c.id, c.title, cp.path || ' / ' || c.title
                        FROM category c JOIN cat_path cp ON c.parentId = cp.id
                    )
                    SELECT b.id, b.title, COALESCE(cp.path, ''), b.heShortDesc
                    FROM book b
                    LEFT JOIN cat_path cp ON cp.id = b.categoryId
                    WHERE b.title LIKE $like
                    ORDER BY
                        CASE WHEN b.title = $exact THEN 0
                             WHEN b.title LIKE $prefix THEN 1
                             ELSE 2 END,
                        length(b.title),
                        b.orderIndex
                    LIMIT $lim
                    """;
                cmd.Parameters.AddWithValue("$like", $"%{clean}%");
                cmd.Parameters.AddWithValue("$exact", clean);
                cmd.Parameters.AddWithValue("$prefix", $"{clean}%");
                cmd.Parameters.AddWithValue("$lim", limit - results.Count);
                var tag = Path.GetFileName(path);
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    int localId = reader.GetInt32(0);
                    int globalId = ToGlobalBookId(slot, localId);
                    results.Add(new CatalogBookItem(
                        globalId,
                        reader.GetString(1),
                        reader.IsDBNull(2) ? "" : reader.GetString(2),
                        reader.IsDBNull(3) ? null : reader.GetString(3),
                        tag,
                        $"kitveihakodeshapp://book/{globalId}"));
                }
            }
            catch { }
        }
        return results;
    }

    private static SqliteConnection OpenReadOnly(string dbPath)
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString();
        var conn = new SqliteConnection(cs);
        conn.Open();
        return conn;
    }
}
