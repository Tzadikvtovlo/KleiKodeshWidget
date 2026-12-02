using System.Globalization;
using System.Text;
using Microsoft.Win32;

namespace KleiKodeshWidget.Core.Services;

/// <summary>
/// Reads KleiKodesh's daily-learning progress CSV ("לימוד יומי.csv") if the user enabled logging.
/// Format: HebrewDate, Cycle, Place, Times, Review1, Review2, Review3, Review4
/// </summary>
public static class DailyLearningLogReader
{
    public sealed record LoggedRow(string HebrewDate, string Cycle, string Place, int Times, int[] Reviews);

    public static string? ResolveCsvPath(string? folderOverride = null)
    {
        var folder = folderOverride;
        if (string.IsNullOrWhiteSpace(folder))
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\VB and VBA Program Settings\KitveiHakodesh\DailyLearning");
            folder = k?.GetValue("LogFolder")?.ToString();
        }
        if (string.IsNullOrWhiteSpace(folder)) return null;
        var path = Path.Combine(folder, "לימוד יומי.csv");
        return File.Exists(path) ? path : null;
    }

    public static List<LoggedRow> ReadRowsForHebrewDate(string? csvPath, string hebrewDateExact)
    {
        var rows = new List<LoggedRow>();
        if (string.IsNullOrWhiteSpace(csvPath) || !File.Exists(csvPath)) return rows;

        try
        {
            using var fs = new FileStream(csvPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            string? line;
            var targetNorm = NormalizeDate(hebrewDateExact);
            while ((line = sr.ReadLine()) is not null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var sep = line.Contains('\t') ? '\t' : line.Contains(';') ? ';' : ',';
                var cells = SplitCsvLine(line, sep);
                if (cells.Count < 3) continue;
                if (!string.Equals(NormalizeDate(cells[0]), targetNorm, StringComparison.Ordinal)) continue;

                int times = cells.Count > 3 && int.TryParse(cells[3].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int t)
                    ? Math.Max(0, t)
                    : 1;
                var reviews = new int[4];
                for (int i = 0; i < 4; i++)
                {
                    if (cells.Count > 4 + i && int.TryParse(cells[4 + i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int rv))
                        reviews[i] = Math.Max(0, rv);
                }
                rows.Add(new LoggedRow(cells[0].Trim(), cells[1].Trim(), cells[2].Trim(), times, reviews));
            }
        }
        catch { }
        return rows;
    }

    private static string NormalizeDate(string s) =>
        s.Replace("\"", "").Replace("'", "").Replace("׳", "").Replace("״", "").Replace("ב", "").Replace(" ", "").Trim();

    private static List<string> SplitCsvLine(string line, char sep)
    {
        var list = new List<string>();
        var cur = new StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                else if (c == '"') inQuotes = false;
                else cur.Append(c);
            }
            else if (c == '"') inQuotes = true;
            else if (c == sep) { list.Add(cur.ToString()); cur.Clear(); }
            else cur.Append(c);
        }
        list.Add(cur.ToString());
        return list;
    }
}
