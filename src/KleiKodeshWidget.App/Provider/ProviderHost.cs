using System.Runtime.InteropServices;
using Microsoft.Windows.Widgets.Feeds.Providers;
using Microsoft.Windows.Widgets.Providers;

namespace KleiKodeshWidget.App.Provider;

internal static class ProviderHost
{
    private const uint CLSCTX_LOCAL_SERVER = 0x4;
    private const uint REGCLS_MULTIPLEUSE = 0x1;

    private static readonly ManualResetEvent ShutdownEvent = new(false);
    private static long _lastActivityUtcTicks = DateTimeOffset.UtcNow.Ticks;

    [DllImport("ole32.dll")]
    private static extern int CoRegisterClassObject(
        [MarshalAs(UnmanagedType.LPStruct)] Guid rclsid,
        [MarshalAs(UnmanagedType.IUnknown)] object pUnk,
        uint dwClsContext,
        uint flags,
        out uint lpdwRegister);

    [DllImport("ole32.dll")]
    private static extern int CoRevokeClassObject(uint dwRegister);

    public static void RecordActivity() =>
        Interlocked.Exchange(ref _lastActivityUtcTicks, DateTimeOffset.UtcNow.Ticks);

    public static void EvaluateIdleShutdown()
    {
        if (!FeedProvider.IsFeedActive && WidgetProvider.CurrentWidgetCount == 0)
            ShutdownEvent.Set();
    }

    public static int Run(string[] args)
    {
        ProviderLog.Info($"ProviderHost starting (args: {string.Join(' ', args)})");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) ProviderLog.Error("UnhandledException", ex);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            ProviderLog.Error("UnobservedTask", e.Exception.GetBaseException());
            e.SetObserved();
        };

        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();

            var feedFactory = new ComProviderFactory<IFeedProvider>(() => FeedProvider.Instance);
            var widgetFactory = new ComProviderFactory<IWidgetProvider>(() => WidgetProvider.EnsureInstance());

            uint feedCookie = Register(ProviderIds.FeedClsid, feedFactory, "FeedProvider");
            uint widgetCookie = Register(ProviderIds.WidgetClsid, widgetFactory, "WidgetProvider");

            // Recover any already-pinned widgets cleanly
            WidgetProvider.EnsureInstance();

            while (true)
            {
                ShutdownEvent.WaitOne();
                Thread.Sleep(TimeSpan.FromSeconds(2));
                var elapsed = TimeSpan.FromTicks(DateTimeOffset.UtcNow.Ticks - Interlocked.Read(ref _lastActivityUtcTicks));
                if (FeedProvider.IsFeedActive || WidgetProvider.CurrentWidgetCount > 0 || elapsed < TimeSpan.FromSeconds(3))
                {
                    ShutdownEvent.Reset();
                    continue;
                }
                break;
            }

            CoRevokeClassObject(feedCookie);
            CoRevokeClassObject(widgetCookie);
            WidgetProvider.DisposeInstance();
            GC.KeepAlive(feedFactory);
            GC.KeepAlive(widgetFactory);
            return 0;
        }
        catch (Exception ex)
        {
            ProviderLog.Error("ProviderHost.Run", ex);
            return 1;
        }
    }

    private static uint Register(Guid clsid, object factory, string label)
    {
        int hr = CoRegisterClassObject(clsid, factory, CLSCTX_LOCAL_SERVER, REGCLS_MULTIPLEUSE, out uint cookie);
        Marshal.ThrowExceptionForHR(hr);
        ProviderLog.Info($"CoRegisterClassObject {label} ({clsid}) OK cookie={cookie}");
        return cookie;
    }
}
