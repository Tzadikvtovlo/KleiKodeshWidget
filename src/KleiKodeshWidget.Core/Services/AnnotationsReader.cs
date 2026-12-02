using Microsoft.Data.Sqlite;
using KleiKodeshWidget.Core.Models;

namespace KleiKodeshWidget.Core.Services;

/// <summary>
/// Reads the shared user_settings.db (used by both Standalone App & Word Add-in)
/// for user_bookmarks, user_notes, and user_highlights.
/// </summary>
public static class AnnotationsReader
{
    public static (List<AnnotationEntry> Bookmarks, List<AnnotationEntry> Notes, DataHealth Health) Read(
        string? userSettingsDbPath,
        SeforimCatalogService catalog)
    {
        var bookmarks = new List<AnnotationEntry>();
        var notes = new List<AnnotationEntry>();

        if (string.IsNullOrWhiteSpace(userSettingsDbPath) || !File.Exists(userSettingsDbPath))
            return (bookmarks, notes, DataHealth.NotFound);

        try
        {
            var cs = new SqliteConnectionStringBuilder
            {
                DataSource = userSettingsDbPath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false,
            }.ToString();
            using var conn = new SqliteConnection(cs);
            conn.Open();

            var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var tblCmd = conn.CreateCommand())
            {
                tblCmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table'";
                using var r = tblCmd.ExecuteReader();
                while (r.Read()) tables.Add(r.GetString(0));
            }

            if (tables.Contains("user_bookmarks"))
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT owner, lineIndex, label, createdAt FROM user_bookmarks ORDER BY createdAt DESC LIMIT 20";
                try
                {
                    using var r = cmd.ExecuteReader();
                    while (r.Read())
                    {
                        var owner = r.IsDBNull(0) ? "" : r.GetString(0);
                        int lineIndex = r.IsDBNull(1) ? 0 : r.GetInt32(1);
                        var label = r.IsDBNull(2) ? "" : r.GetString(2);
                        long ts = r.IsDBNull(3) ? 0 : r.GetInt64(3);
                        int bookId = int.TryParse(owner, out int bid) ? bid : 0;
                        string bookTitle = bookId > 0 ? (catalog.GetBookTitle(bookId) ?? $"ספר #{bookId}") : owner;
                        bookmarks.Add(new AnnotationEntry
                        {
                            Kind = "bookmark",
                            BookId = bookId,
                            BookTitle = bookTitle,
                            TitleOrQuote = string.IsNullOrWhiteSpace(label) ? bookTitle : label,
                            LineIndex = lineIndex,
                            TimestampMs = ts,
                            DeepLink = bookId > 0 ? $"kitveihakodeshapp://book/{bookId}?index={lineIndex}" : "kitveihakodeshapp://open",
                        });
                    }
                }
                catch { }
            }

            if (tables.Contains("user_notes"))
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT bookId, lineId, note, quote, updatedAt FROM user_notes ORDER BY updatedAt DESC LIMIT 20";
                try
                {
                    using var r = cmd.ExecuteReader();
                    while (r.Read())
                    {
                        int bookId = r.GetInt32(0);
                        int lineId = r.GetInt32(1);
                        var note = r.GetString(2);
                        var quote = r.GetString(3);
                        long ts = r.GetInt64(4);
                        string bookTitle = catalog.GetBookTitle(bookId) ?? $"ספר #{bookId}";
                        notes.Add(new AnnotationEntry
                        {
                            Kind = "note",
                            BookId = bookId,
                            BookTitle = bookTitle,
                            TitleOrQuote = quote,
                            NoteText = note,
                            LineIndex = 0,
                            TimestampMs = ts,
                            DeepLink = $"kitveihakodeshapp://book/{bookId}",
                        });
                    }
                }
                catch { }
            }

            return (bookmarks, notes, DataHealth.Ok);
        }
        catch
        {
            return (bookmarks, notes, DataHealth.Unreadable);
        }
    }
}
