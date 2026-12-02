using Microsoft.Data.Sqlite;
using KleiKodeshWidget.Core.Models;

namespace KleiKodeshWidget.Core.Services;

public sealed class SeforimCatalogService
{
    public IReadOnlyList<string> DatabasePaths { get; }

    public SeforimCatalogService(IEnumerable<string> dbPaths)
    {
        DatabasePaths = dbPaths.Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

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
        foreach (var path in DatabasePaths)
        {
            try
            {
                using var conn = OpenReadOnly(path);
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT title FROM book WHERE id = $id LIMIT 1";
                cmd.Parameters.AddWithValue("$id", bookId);
                var result = cmd.ExecuteScalar()?.ToString();
                if (!string.IsNullOrWhiteSpace(result)) return result;
            }
            catch { }
        }
        return null;
    }

    public List<CatalogBookItem> SearchBooks(string query, int limit = 24)
    {
        var results = new List<CatalogBookItem>();
        if (string.IsNullOrWhiteSpace(query)) return results;
        var clean = query.Trim();

        foreach (var path in DatabasePaths)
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
                    int id = reader.GetInt32(0);
                    results.Add(new CatalogBookItem(
                        id,
                        reader.GetString(1),
                        reader.IsDBNull(2) ? "" : reader.GetString(2),
                        reader.IsDBNull(3) ? null : reader.GetString(3),
                        tag,
                        $"kitveihakodeshapp://book/{id}"));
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
