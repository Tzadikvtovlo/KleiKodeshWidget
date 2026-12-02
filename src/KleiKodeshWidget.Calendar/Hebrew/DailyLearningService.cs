using Kosher.Zmanim.HebrewCalendar;
using KleiKodeshWidget.Core.Contracts;
using KleiKodeshWidget.Core.Models;
using KleiKodeshWidget.Core.Services;

namespace KleiKodeshWidget.Calendar.Hebrew;

/// <summary>
/// Computes daily Torah learning schedules aligned with KitveiHakodesh's deep-link cycle keys
/// (kitveihakodeshapp://daily-learning/&lt;cycle&gt;?date=YYYY-MM-DD) and merges live progress from לימוד יומי.csv.
/// </summary>
public static class DailyLearningService
{
    private sealed record TractatePages(string Name, int StartPage, int PageCount);

    // 37 Bavli tractates in standard Shas order (page counts matching YomiCalculator / Amud Yomi)
    private static readonly TractatePages[] BavliTractates =
    [
        new("ברכות", 2, 63), new("שבת", 2, 156), new("עירובין", 2, 104), new("פסחים", 2, 120),
        new("שקלים", 2, 21), new("יומא", 2, 87), new("סוכה", 2, 55), new("ביצה", 2, 39),
        new("ראש השנה", 2, 34), new("תענית", 2, 30), new("מגילה", 2, 31), new("מועד קטן", 2, 28),
        new("חגיגה", 2, 26), new("יבמות", 2, 121), new("כתובות", 2, 111), new("נדרים", 2, 90),
        new("נזיר", 2, 65), new("סוטה", 2, 48), new("גיטין", 2, 89), new("קידושין", 2, 81),
        new("בבא קמא", 2, 118), new("בבא מציעא", 2, 118), new("בבא בתרא", 2, 175), new("סנהדרין", 2, 112),
        new("מכות", 2, 23), new("שבועות", 2, 48), new("עבודה זרה", 2, 75), new("הוריות", 2, 13),
        new("זבחים", 2, 119), new("מנחות", 2, 109), new("חולין", 2, 141), new("בכורות", 2, 60),
        new("ערכין", 2, 33), new("תמורה", 2, 33), new("כריתות", 2, 27), new("מעילה", 2, 21),
        new("קינים", 22, 4), new("תמיד", 25, 9), new("מידות", 34, 4), new("נדה", 2, 72)
    ];

    // Rambam Mishneh Torah sections & chapter counts (total = 1017 chapters including intro/mitzvot or 1000 halachot chapters; Hebcal uses 1017 days)
    private static readonly (string Book, int Chapters)[] RambamSections =
    [
        ("הקדמה / מניין המצוות", 17),
        ("הלכות יסודי התורה", 10), ("הלכות דעות", 7), ("הלכות תלמוד תורה", 7), ("הלכות עבודה זרה", 12), ("הלכות תשובה", 10),
        ("הלכות קריאת שמע", 4), ("הלכות תפילה", 15), ("הלכות תפילין ומזוזה", 10), ("הלכות ציצית", 3), ("הלכות ברכות", 11), ("הלכות מילה", 3),
        ("הלכות שבת", 30), ("הלכות עירובין", 8), ("הלכות שביתת עשור", 3), ("הלכות שביתת יום טוב", 8), ("הלכות חמץ ומצה", 8), ("הלכות שופר וסוכה ולולב", 8), ("הלכות שקלים", 4), ("הלכות קידוש החודש", 19), ("הלכות תעניות", 5), ("הלכות מגילה וחנוכה", 4),
        ("הלכות אישות", 25), ("הלכות גירושין", 13), ("הלכות יבום וחליצה", 8), ("הלכות נערה בתולה", 3), ("הלכות סוטה", 4),
        ("הלכות איסורי ביאה", 22), ("הלכות מאכלות אסורות", 17), ("הלכות שחיטה", 14),
        ("הלכות שבועות", 12), ("הלכות נדרים", 13), ("הלכות נזירות", 10), ("הלכות ערכין וחרמין", 8),
        ("הלכות כלאים", 10), ("הלכות מתנות עניים", 10), ("הלכות תרומות", 15), ("הלכות מעשר", 14), ("הלכות מעשר שני ונטע רבעי", 11), ("הלכות ביכורים", 12), ("הלכות שמיטה ויובל", 13),
        ("הלכות בית הבחירה", 8), ("הלכות כלי המקדש", 10), ("הלכות ביאת המקדש", 9), ("הלכות איסורי המזבח", 7), ("הלכות מעשה הקרבנות", 19), ("הלכות תמידין ומוספין", 10), ("הלכות פסולי המוקדשין", 19), ("הלכות עבודת יום הכפורים", 5), ("הלכות מעילה", 8),
        ("הלכות קרבן פסח", 10), ("הלכות חגיגה", 3), ("הלכות בכורות", 8), ("הלכות שגגות", 15), ("הלכות מחוסרי כפרה", 5), ("הלכות תמורה", 4),
        ("הלכות טומאת מת", 25), ("הלכות פרה אדומה", 15), ("הלכות טומאת צרעת", 16), ("הלכות מטמאי משכב ומושב", 13), ("הלכות שאר אבות הטומאות", 20), ("הלכות טומאת אוכלים", 16), ("הלכות כלים", 28), ("הלכות מקוואות", 11),
        ("הלכות נזקי ממון", 14), ("הלכות גניבה", 9), ("הלכות גזילה ואבידה", 18), ("הלכות חובל ומזיק", 8), ("הלכות רוצח ושמירת נפש", 13),
        ("הלכות מכירה", 30), ("הלכות זכייה ומתנה", 12), ("הלכות שכנים", 14), ("הלכות שלוחין ושותפין", 10), ("הלכות עבדים", 9),
        ("הלכות שכירות", 13), ("הלכות שאלה ופיקדון", 8), ("הלכות מלווה ולווה", 27), ("הלכות טוען ונטען", 16), ("הלכות נחלות", 11),
        ("הלכות סנהדרין", 26), ("הלכות עדות", 22), ("הלכות ממרים", 7), ("הלכות אבל", 14), ("הלכות מלכים ומלחמות", 12)
    ];

    // 24 Nach Yomi books (742 chapters total)
    private static readonly (string Book, int Chapters)[] NachBooks =
    [
        ("יהושע", 24), ("שופטים", 21), ("שמואל א", 31), ("שמואל ב", 24), ("מלכים א", 22), ("מלכים ב", 25),
        ("ישעיהו", 66), ("ירמיהו", 52), ("יחזקאל", 48),
        ("הושע", 14), ("יואל", 4), ("עמוס", 9), ("עובדיה", 1), ("יונה", 4), ("מיכה", 7), ("נחום", 3), ("חבקוק", 3), ("צפניה", 3), ("חגי", 2), ("זכריה", 14), ("מלאכי", 3),
        ("תהילים", 150), ("משלי", 31), ("איוב", 42), ("שיר השירים", 8), ("רות", 4), ("איכה", 5), ("קהלת", 12), ("אסתר", 10), ("דניאל", 12), ("עזרא", 10), ("נחמיה", 13), ("דברי הימים א", 29), ("דברי הימים ב", 36)
    ];

    // 63 Mishnah tractates (chapter counts, 525 chapters total)
    private static readonly (string Tractate, int Chapters)[] MishnahChapters =
    [
        ("ברכות", 9), ("פאה", 8), ("דמאי", 7), ("כלאים", 9), ("שביעית", 10), ("תרומות", 11), ("מעשרות", 5), ("מעשר שני", 5), ("חלה", 4), ("ערלה", 3), ("ביכורים", 4),
        ("שבת", 24), ("עירובין", 10), ("פסחים", 10), ("שקלים", 8), ("יומא", 8), ("סוכה", 5), ("ביצה", 5), ("ראש השנה", 4), ("תענית", 4), ("מגילה", 4), ("מועד קטן", 3), ("חגיגה", 3),
        ("יבמות", 16), ("כתובות", 13), ("נדרים", 11), ("נזיר", 9), ("סוטה", 9), ("גיטין", 9), ("קידושין", 4),
        ("בבא קמא", 10), ("בבא מציעא", 10), ("בבא בתרא", 10), ("סנהדרין", 11), ("מכות", 3), ("שבועות", 8), ("עדיות", 8), ("עבודה זרה", 5), ("אבות", 6), ("הוריות", 3),
        ("זבחים", 14), ("מנחות", 13), ("חולין", 12), ("בכורות", 9), ("ערכין", 9), ("תמורה", 7), ("כריתות", 6), ("מעילה", 6), ("תמיד", 7), ("מידות", 5), ("קינים", 3),
        ("כלים", 30), ("אהלות", 18), ("נגעים", 14), ("פרה", 12), ("טהרות", 10), ("מקוואות", 10), ("נידה", 10), ("מכשירין", 6), ("זבים", 5), ("טבול יום", 4), ("ידיים", 4), ("עוקצין", 3)
    ];

    private static readonly (int Start, int End)[] TehillimMonthRanges =
    [
        (1, 9), (10, 17), (18, 22), (23, 28), (29, 34), (35, 38), (39, 43), (44, 48), (49, 54), (55, 59),
        (60, 65), (66, 68), (69, 71), (72, 76), (77, 78), (79, 82), (83, 87), (88, 89), (90, 96), (97, 103),
        (104, 105), (106, 107), (108, 112), (113, 118), (119, 119), (119, 119), (120, 134), (135, 139), (140, 144), (145, 150)
    ];

    public static List<DailyLearningCardItem> ComputeAll(DateOnly date, CityInfo city, string? dailyLearningCsvPath = null)
    {
        var jc = new JewishCalendar(date) { InIsrael = city.IsInIsrael };
        string iso = date.ToString("yyyy-MM-dd");
        string hebrewDateStr = HebrewDateText.Format(jc);
        var logged = DailyLearningLogReader.ReadRowsForHebrewDate(dailyLearningCsvPath, hebrewDateStr);
        var logByCycle = logged.ToDictionary(x => x.Cycle, x => x, StringComparer.OrdinalIgnoreCase);

        DailyLearningCardItem Make(string key, string label, string location)
        {
            DailyLearningLogReader.LoggedRow? row = null;
            if (!logByCycle.TryGetValue(key, out row))
                logByCycle.TryGetValue(label, out row);

            return new DailyLearningCardItem
            {
                CycleKey = key,
                Label = label,
                Location = location,
                TimesLearned = row?.Times ?? 0,
                Reviews = row?.Reviews ?? [0, 0, 0, 0],
                DeepLink = $"kitveihakodeshapp://daily-learning/{key}?date={iso}",
            };
        }

        var items = new List<DailyLearningCardItem>();

        var parasha = HolidayLabels.Parasha(jc);
        if (!string.IsNullOrWhiteSpace(parasha))
            items.Add(Make("weekly-parsha", "פרשת השבוע", parasha));

        var bavli = DafYomiText.Bavli(jc);
        if (!string.IsNullOrWhiteSpace(bavli))
            items.Add(Make("daf-yomi", "דף היומי בבלי", bavli));

        items.Add(Make("amud-yomi", "עמוד יומי (דרשו)", ComputeAmudYomi(date)));
        items.Add(Make("rambam-1", "רמב״ם יומי (פרק א׳)", ComputeRambam1(date)));
        items.Add(Make("rambam-3", "רמב״ם יומי (ג׳ פרקים)", ComputeRambam3(date)));

        var yerushalmi = DafYomiText.Yerushalmi(jc);
        if (!string.IsNullOrWhiteSpace(yerushalmi))
            items.Add(Make("yerushalmi-yomi", "דף היומי ירושלמי", yerushalmi));

        items.Add(Make("perek-yomi", "משנה / פרק יומי", ComputePerekYomi(date)));
        items.Add(Make("nach-yomi", "נ״ך יומי", ComputeNachYomi(date)));
        items.Add(Make("daily-psalms", "תהילים יומי", ComputeDailyPsalms(jc)));
        items.Add(Make("kitzur-shulchan-aruch", "קיצור שולחן ערוך יומי", ComputeKitzurShulchanAruch(date)));
        items.Add(Make("daf-weekly", "דף השבוע", ComputeDafWeekly(date)));

        return items;
    }

    public static string ComputeRambam1(DateOnly date)
    {
        var epoch = new DateOnly(1984, 4, 29);
        int total = RambamSections.Sum(s => s.Chapters); // 1017
        int idx = Mod(date.DayNumber - epoch.DayNumber, total);
        return FormatSectionChapter(RambamSections, idx);
    }

    public static string ComputeRambam3(DateOnly date)
    {
        var epoch = new DateOnly(1984, 4, 29);
        int totalChapters = RambamSections.Sum(s => s.Chapters);
        int daysPerCycle = totalChapters / 3; // 339 days
        int dayIdx = Mod(date.DayNumber - epoch.DayNumber, daysPerCycle);
        int startChap = dayIdx * 3;
        string first = FormatSectionChapter(RambamSections, startChap);
        string last = FormatSectionChapter(RambamSections, startChap + 2);
        int sp = last.LastIndexOf(' ');
        return sp > 0 && last[..sp] == first[..Math.Min(sp, first.Length)]
            ? $"{first}–{last[(sp + 1)..]}"
            : $"{first} עד {last}";
    }

    public static string ComputeNachYomi(DateOnly date)
    {
        var epoch = new DateOnly(2007, 11, 1);
        int total = NachBooks.Sum(s => s.Chapters);
        int idx = Mod(date.DayNumber - epoch.DayNumber, total);
        return FormatSectionChapter(NachBooks, idx);
    }

    public static string ComputePerekYomi(DateOnly date)
    {
        var epoch = new DateOnly(1947, 5, 20);
        int total = MishnahChapters.Sum(s => s.Chapters);
        int idx = Mod(date.DayNumber - epoch.DayNumber, total);
        return FormatSectionChapter(MishnahChapters, idx);
    }

    public static string ComputeDailyPsalms(JewishCalendar jc)
    {
        int day = Math.Clamp(jc.JewishDayOfMonth, 1, 30);
        bool is29DayMonth = jc.GetDaysInJewishMonth() == 29;
        if (day == 29 && is29DayMonth)
            return "ק״מ–ק״נ";

        var (s, e) = TehillimMonthRanges[day - 1];
        if (day == 25) return "קי״ט (אשרי–נ״ר)";
        if (day == 26) return "קי״ט (שאר הפרק)";
        return s == e
            ? HebrewNumbers.Format(s)
            : $"{HebrewNumbers.Format(s)}–{HebrewNumbers.Format(e)}";
    }

    public static string ComputeAmudYomi(DateOnly date)
    {
        var epoch = new DateOnly(2023, 10, 16); // 1 Cheshvan 5784 (Dirshu Amud Yomi start)
        int totalAmudim = BavliTractates.Sum(t => t.PageCount) * 2;
        int idx = Mod(date.DayNumber - epoch.DayNumber, totalAmudim);
        int amudRemainder = idx % 2;
        int dafOffset = idx / 2;
        foreach (var t in BavliTractates)
        {
            if (dafOffset < t.PageCount)
            {
                int page = t.StartPage + dafOffset;
                string side = amudRemainder == 0 ? "א" : "ב";
                return $"{t.Name} {HebrewNumbers.Letters(page)} ע״{side}";
            }
            dafOffset -= t.PageCount;
        }
        return "ברכות ב ע״א";
    }

    public static string ComputeDafWeekly(DateOnly date)
    {
        var epoch = new DateOnly(2005, 3, 6);
        int totalDafim = BavliTractates.Sum(t => t.PageCount);
        int weeks = (date.DayNumber - epoch.DayNumber) / 7;
        int dafOffset = Mod(weeks, totalDafim);
        foreach (var t in BavliTractates)
        {
            if (dafOffset < t.PageCount)
                return $"{t.Name} {HebrewNumbers.Letters(t.StartPage + dafOffset)}";
            dafOffset -= t.PageCount;
        }
        return "ברכות ב";
    }

    public static string ComputeKitzurShulchanAruch(DateOnly date)
    {
        // 221 simanim over a ~365-day year (daily siman cycle)
        var epoch = new DateOnly(2024, 1, 1);
        int siman = Mod(date.DayNumber - epoch.DayNumber, 221) + 1;
        return $"סימן {HebrewNumbers.Format(siman)}";
    }

    private static string FormatSectionChapter((string Name, int Chapters)[] sections, int offset)
    {
        foreach (var s in sections)
        {
            if (offset < s.Chapters)
                return $"{s.Name} {HebrewNumbers.Format(offset + 1)}";
            offset -= s.Chapters;
        }
        return sections[0].Name;
    }

    private static int Mod(int a, int m)
    {
        int r = a % m;
        return r < 0 ? r + m : r;
    }
}
