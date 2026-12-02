using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using KleiKodeshWidget.Core.Models;

namespace KleiKodeshWidget.Core.Services;

/// <summary>
/// Reads Microsoft Word recent documents across User MRU + File MRU registry hives
/// and inspects Klei Kodesh VSTO Word Add-in ribbon configuration.
/// </summary>
public static partial class WordIntegrationService
{
    [GeneratedRegex(@"^\[F([0-9A-Fa-f]{8})\]\[T([0-9A-Fa-f]{16})\](?:\[O[0-9A-Fa-f]+\])?\*(.+)$")]
    private static partial Regex MruRegex();

    public static List<WordDocumentEntry> ReadRecentWordDocs(int maxCount = 15)
    {
        var byPath = new Dictionary<string, WordDocumentEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var officeVer in new[] { "16.0", "15.0" })
        {
            ReadMruKey(Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Office\{officeVer}\Word\File MRU"), byPath);
            using var userMru = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Office\{officeVer}\Word\User MRU");
            if (userMru is null) continue;
            foreach (var accountKeyName in userMru.GetSubKeyNames())
            {
                ReadMruKey(userMru.OpenSubKey($@"{accountKeyName}\File MRU"), byPath);
            }
        }

        return byPath.Values
            .OrderByDescending(x => x.Pinned)
            .ThenByDescending(x => x.LastAccessed)
            .Take(maxCount)
            .ToList();
    }

    private static void ReadMruKey(RegistryKey? key, Dictionary<string, WordDocumentEntry> byPath)
    {
        if (key is null) return;
        using (key)
        {
            foreach (var name in key.GetValueNames())
            {
                if (!name.StartsWith("Item ", StringComparison.OrdinalIgnoreCase)) continue;
                if (key.GetValue(name) is not string raw) continue;

                var m = MruRegex().Match(raw.Trim());
                if (!m.Success) continue;

                bool pinned = uint.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint flags) && (flags & 1) != 0;
                DateTimeOffset ts = DateTimeOffset.MinValue;
                if (long.TryParse(m.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long ft) && ft > 0)
                {
                    try { ts = DateTimeOffset.FromFileTime(ft); } catch { }
                }

                var path = m.Groups[3].Value.Trim();
                if (string.IsNullOrWhiteSpace(path) || path.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;

                bool exists = false;
                try { exists = File.Exists(path); } catch { }

                var entry = new WordDocumentEntry
                {
                    FilePath = path,
                    FileName = Path.GetFileName(path),
                    DirectoryName = Path.GetDirectoryName(path) ?? "",
                    Pinned = pinned,
                    LastAccessed = ts,
                    ExistsOnDisk = exists,
                };

                if (byPath.TryGetValue(path, out var prev))
                {
                    if (entry.LastAccessed >= prev.LastAccessed)
                        byPath[path] = entry with { Pinned = entry.Pinned || prev.Pinned };
                    else if (entry.Pinned && !prev.Pinned)
                        byPath[path] = prev with { Pinned = true };
                }
                else
                {
                    byPath[path] = entry;
                }
            }
        }
    }

    public static IReadOnlyList<RibbonToolStatus> ReadRibbonTools()
    {
        using var ribbonKey = Registry.CurrentUser.OpenSubKey(@"Software\VB and VBA Program Settings\KleiKodesh\Ribbon");
        bool IsVis(string valName)
        {
            if (ribbonKey?.GetValue(valName) is string s)
                return !string.Equals(s, "False", StringComparison.OrdinalIgnoreCase) && s != "0";
            return true;
        }

        return
        [
            new RibbonToolStatus("KitveiHakodesh", "כתבי הקודש", "ספריית ספרי קודש משולבת בתוך Word", IsVis("RibbonKitveiHakodesh_Visible")),
            new RibbonToolStatus("HebrewBooks", "היברו בוקס", "חיפוש והורדת ספרים מ־HebrewBooks", IsVis("HebrewBooks_Visible")),
            new RibbonToolStatus("Nakdan", "נקדן", "ניקוד אוטומטי לטקסט תורני במסמך", IsVis("Nakdan_Visible")),
            new RibbonToolStatus("DocDesign", "עיצוב מסמכים", "סגנונות כותרת, תיבות והגדרות עמוד תורניות", IsVis("DocDesign_Visible")),
            new RibbonToolStatus("RegexFind", "חיפוש מתקדם", "חיפוש והחלפה מתקדמים (Regex) במסמך", IsVis("RegexFind_Visible")),
            new RibbonToolStatus("Kiwix", "אוצר המכלול (Kiwix)", "חיפוש אופליין במכלול / ויקיפדיה", IsVis("Kiwix_Visible")),
            new RibbonToolStatus("WebSites", "אתרי קודש", "קישורים וכלים תורניים ברשת", IsVis("WebSites_Visible")),
        ];
    }

    public static string? FindWinWordExe()
    {
        try
        {
            using var appPath = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Winword.exe");
            var p = appPath?.GetValue(null)?.ToString();
            if (!string.IsNullOrWhiteSpace(p) && File.Exists(p)) return p;
        }
        catch { }

        string[] candidates =
        [
            @"C:\Program Files\Microsoft Office\root\Office16\WINWORD.EXE",
            @"C:\Program Files (x86)\Microsoft Office\root\Office16\WINWORD.EXE",
            @"C:\Program Files\Microsoft Office\Office16\WINWORD.EXE",
        ];
        return candidates.FirstOrDefault(File.Exists);
    }
}
