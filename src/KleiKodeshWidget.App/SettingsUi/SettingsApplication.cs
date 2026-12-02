using System.Diagnostics;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KleiKodeshWidget.App.Provider;
using KleiKodeshWidget.Calendar;
using KleiKodeshWidget.Core.Contracts;
using KleiKodeshWidget.Core.Services;

namespace KleiKodeshWidget.App.SettingsUi;

internal static class SettingsApplication
{
    public static int Run(string[] args)
    {
        var store = new SettingsStore();
        var dataService = new KleiKodeshDataService();
        var calendar = new CalendarService();

        var app = new Application();
        var win = BuildWindow(store, dataService, calendar);
        app.Run(win);
        return 0;
    }

    public static int RunPreviewServer(int port = 5187)
    {
        var backend = new DashboardBackend();
        using var listener = new HttpListener();
        var prefix = $"http://127.0.0.1:{port}/";
        listener.Prefixes.Add(prefix);
        listener.Start();
        Console.WriteLine($"KleiKodesh Dashboard preview listening on {prefix}");

        while (true)
        {
            var ctx = listener.GetContext();
            try
            {
                var rawUrl = ctx.Request.RawUrl ?? "/";
                var (body, contentType, status) = backend.HandleRequest(rawUrl);
                ctx.Response.StatusCode = status;
                ctx.Response.ContentType = contentType;
                ctx.Response.ContentLength64 = body.Length;
                ctx.Response.OutputStream.Write(body, 0, body.Length);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
            }
            finally
            {
                ctx.Response.Close();
            }
        }
    }

    private static Window BuildWindow(SettingsStore store, KleiKodeshDataService dataService, CalendarService calendar)
    {
        var settings = store.Load();
        var snap = dataService.ReadSnapshot(settings);

        var win = new Window
        {
            Title = "כלי קודש · הגדרות לוח ווידג׳טים",
            Width = 720,
            Height = 640,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            FlowDirection = FlowDirection.RightToLeft,
            Background = new SolidColorBrush(Color.FromRgb(244, 245, 248)),
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI, Tahoma"),
        };

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var root = new StackPanel { Margin = new Thickness(20) };
        scroll.Content = root;
        win.Content = scroll;

        // Header
        var header = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(115, 51, 255)),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(18, 14, 18, 14),
            Margin = new Thickness(0, 0, 0, 14),
        };
        var headerStack = new StackPanel();
        headerStack.Children.Add(new TextBlock
        {
            Text = "כלי קודש · כתבי הקודש — מרכז הבקרה והסנכרון",
            Foreground = Brushes.White,
            FontSize = 18,
            FontWeight = FontWeights.Bold,
        });
        headerStack.Children.Add(new TextBlock
        {
            Text = $"{snap.TotalBooksInCatalog:N0} ספרים במאגר · {snap.RecentBooks.Count} ספרים אחרונים (תוכנה + וורד) · {snap.WordRecentDocs.Count} מסמכי Word",
            Foreground = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)),
            FontSize = 12.5,
            Margin = new Thickness(0, 4, 0, 0),
        });
        header.Child = headerStack;
        root.Children.Add(header);

        // Quick Action Bar
        var quickRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        Button MakeBtn(string text, Action onClick, bool primary = false)
        {
            var b = new Button
            {
                Content = text,
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 8, 6),
                Background = primary ? new SolidColorBrush(Color.FromRgb(115, 51, 255)) : Brushes.White,
                Foreground = primary ? Brushes.White : Brushes.Black,
                BorderBrush = new SolidColorBrush(Color.FromRgb(210, 214, 222)),
                FontWeight = FontWeights.SemiBold,
            };
            b.Click += (_, _) => onClick();
            return b;
        }

        quickRow.Children.Add(MakeBtn("פתח את לוח הווידג׳טים (Win+W)", () =>
        {
            try { Process.Start(new ProcessStartInfo("ms-widgets:") { UseShellExecute = true }); } catch { }
        }, primary: true));
        quickRow.Children.Add(MakeBtn("פתח כתבי הקודש", () =>
            LauncherService.Launch("kitveihakodeshapp://open", snap.DesktopExePath, snap.WordExePath)));
        quickRow.Children.Add(MakeBtn("פתח Microsoft Word", () =>
            LauncherService.Launch("word", snap.DesktopExePath, snap.WordExePath)));
        root.Children.Add(quickRow);

        // Settings Card
        var card = new Border
        {
            Background = Brushes.White,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16),
            BorderBrush = new SolidColorBrush(Color.FromRgb(226, 229, 235)),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 14),
        };
        var cardPanel = new StackPanel();
        card.Child = cardPanel;

        cardPanel.Children.Add(new TextBlock
        {
            Text = "העדפות תצוגה וסנכרון",
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 10),
        });

        var cityCombo = new ComboBox { Margin = new Thickness(0, 4, 0, 10), Padding = new Thickness(8, 5, 8, 5) };
        cityCombo.Items.Add("(אוטומטי — לפי הגדרת כתבי הקודש)");
        foreach (var c in calendar.Cities) cityCombo.Items.Add(c.Name);
        if (!string.IsNullOrWhiteSpace(settings.CityOverride) && cityCombo.Items.Contains(settings.CityOverride))
            cityCombo.SelectedItem = settings.CityOverride;
        else
            cityCombo.SelectedIndex = 0;

        cardPanel.Children.Add(new TextBlock { Text = "עיר לזמני היום:", FontWeight = FontWeights.SemiBold });
        cardPanel.Children.Add(cityCombo);

        var themeCombo = new ComboBox { Margin = new Thickness(0, 4, 0, 10), Padding = new Thickness(8, 5, 8, 5) };
        themeCombo.Items.Add("לפי הלוח / כתבי הקודש (FollowBoard)");
        themeCombo.Items.Add("בהיר (Light)");
        themeCombo.Items.Add("כהה (Dark)");
        themeCombo.SelectedIndex = (int)settings.Theme;
        cardPanel.Children.Add(new TextBlock { Text = "ערכת נושא:", FontWeight = FontWeights.SemiBold });
        cardPanel.Children.Add(themeCombo);

        var chk12 = new CheckBox { Content = "שעון 12 שעות (AM/PM)", IsChecked = settings.TwelveHourClock, Margin = new Thickness(0, 4, 0, 4) };
        var chkApp = new CheckBox { Content = "סנכרון ספרים אחרונים מתוכנת כתבי הקודש", IsChecked = settings.SyncStandaloneBooks, Margin = new Thickness(0, 4, 0, 4) };
        var chkWordBooks = new CheckBox { Content = "סנכרון ספרים אחרונים מחלונית התוסף ב־Word", IsChecked = settings.SyncWordKitveiBooks, Margin = new Thickness(0, 4, 0, 4) };
        var chkWordDocs = new CheckBox { Content = "סנכרון מסמכי Word אחרונים (File MRU)", IsChecked = settings.SyncWordRecentDocs, Margin = new Thickness(0, 4, 0, 4) };
        var chkHideSearch = new CheckBox { Content = "הסתר חיפושים אחרונים", IsChecked = settings.HideSearches, Margin = new Thickness(0, 4, 0, 10) };

        cardPanel.Children.Add(chk12);
        cardPanel.Children.Add(chkApp);
        cardPanel.Children.Add(chkWordBooks);
        cardPanel.Children.Add(chkWordDocs);
        cardPanel.Children.Add(chkHideSearch);

        var saveStatus = new TextBlock { Foreground = Brushes.DarkGreen, FontSize = 12.5, Margin = new Thickness(0, 6, 0, 0) };
        var saveBtn = MakeBtn("שמור הגדרות ורענן ווידג׳טים", () =>
        {
            settings.CityOverride = cityCombo.SelectedIndex <= 0 ? null : cityCombo.SelectedItem?.ToString();
            settings.Theme = (KleiKodeshWidget.Core.Contracts.ThemeMode)Math.Clamp(themeCombo.SelectedIndex, 0, 2);
            settings.TwelveHourClock = chk12.IsChecked == true;
            settings.SyncStandaloneBooks = chkApp.IsChecked == true;
            settings.SyncWordKitveiBooks = chkWordBooks.IsChecked == true;
            settings.SyncWordRecentDocs = chkWordDocs.IsChecked == true;
            settings.HideSearches = chkHideSearch.IsChecked == true;
            store.Save(settings);
            WidgetProvider.RefreshAllWidgets();
            saveStatus.Text = "נשמר בהצלחה! הלוח יתעדכן מיד.";
        }, primary: true);
        cardPanel.Children.Add(saveBtn);
        cardPanel.Children.Add(saveStatus);
        root.Children.Add(card);

        // Diagnostics Card
        var diagCard = new Border
        {
            Background = Brushes.White,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16),
            BorderBrush = new SolidColorBrush(Color.FromRgb(226, 229, 235)),
            BorderThickness = new Thickness(1),
        };
        var diagStack = new StackPanel();
        diagCard.Child = diagStack;
        diagStack.Children.Add(new TextBlock
        {
            Text = "מצב סנכרון מקורות מידע במחשב",
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 8),
        });

        foreach (var d in snap.Diagnostics)
        {
            var badge = d.Health == KleiKodeshWidget.Core.Models.DataHealth.Ok ? "✓ מחובר" : "✕ לא נמצא";
            diagStack.Children.Add(new TextBlock
            {
                Text = $"{badge}  |  {d.HebrewLabel}: {d.Details}",
                FontSize = 12.5,
                Margin = new Thickness(0, 3, 0, 3),
                Foreground = d.Health == KleiKodeshWidget.Core.Models.DataHealth.Ok ? Brushes.DarkGreen : Brushes.DarkGoldenrod,
                TextWrapping = TextWrapping.Wrap,
            });
            if (!string.IsNullOrWhiteSpace(d.Path))
            {
                diagStack.Children.Add(new TextBlock
                {
                    Text = d.Path,
                    FontSize = 11,
                    Foreground = Brushes.Gray,
                    FlowDirection = FlowDirection.LeftToRight,
                    Margin = new Thickness(0, 0, 0, 4),
                });
            }
        }
        root.Children.Add(diagCard);

        return win;
    }
}
