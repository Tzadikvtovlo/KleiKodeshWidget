using System.Runtime.InteropServices;
using Microsoft.Windows.Widgets.Feeds.Providers;
using Windows.Storage.Streams;

namespace KleiKodeshWidget.App.Provider;

[ComVisible(true)]
[Guid("A4E8D120-9F53-4B7A-8E11-7D20C45F1001")]
public sealed class FeedProvider : IFeedProvider, IFeedResourceProvider
{
    private static readonly Lazy<FeedProvider> LazyInstance = new(() => new FeedProvider());
    public static FeedProvider Instance => LazyInstance.Value;

    public static bool IsFeedActive { get; private set; }
    private readonly DashboardBackend _backend = new();

    private FeedProvider() { }

    public void OnFeedProviderEnabled(FeedProviderEnabledArgs args)
    {
        ProviderLog.Info($"OnFeedProviderEnabled: {args.FeedProviderDefinitionId}");
        IsFeedActive = true;
        ProviderHost.RecordActivity();
        SetEmptyQueryParameters(args.FeedProviderDefinitionId);
    }

    public void OnFeedProviderDisabled(FeedProviderDisabledArgs args)
    {
        ProviderLog.Info($"OnFeedProviderDisabled: {args.FeedProviderDefinitionId}");
        IsFeedActive = false;
        ProviderHost.EvaluateIdleShutdown();
    }

    public void OnFeedEnabled(FeedEnabledArgs args)
    {
        ProviderLog.Info($"OnFeedEnabled: {args.FeedDefinitionId}");
        IsFeedActive = true;
        ProviderHost.RecordActivity();
    }

    public void OnFeedDisabled(FeedDisabledArgs args)
    {
        ProviderLog.Info($"OnFeedDisabled: {args.FeedDefinitionId}");
        ProviderHost.EvaluateIdleShutdown();
    }

    public void OnCustomQueryParametersRequested(CustomQueryParametersRequestedArgs args)
    {
        ProviderLog.Info($"OnCustomQueryParametersRequested: {args.FeedProviderDefinitionId}");
        ProviderHost.RecordActivity();
        SetEmptyQueryParameters(args.FeedProviderDefinitionId);
    }

    public void OnResourceRequested(FeedResourceRequestedArgs args)
    {
        ProviderHost.RecordActivity();
        var uri = args.Request?.Uri ?? "";
        ProviderLog.Info($"OnResourceRequested: {args.Request?.Method ?? "GET"} {uri}");
        try
        {
            var (body, mime, status) = _backend.HandleRequest(uri);

            var ras = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(ras))
            {
                writer.WriteBytes(body);
                writer.StoreAsync().AsTask().GetAwaiter().GetResult();
                writer.DetachStream();
            }
            ras.Seek(0);

            var streamRef = RandomAccessStreamReference.CreateFromStream(ras);
            var response = new FeedResourceResponse(streamRef, status < 400 ? "OK" : "Error", status)
            {
                Headers = new Dictionary<string, string>
                {
                    ["Content-Type"] = mime,
                    ["Cache-Control"] = "no-store",
                }
            };
            args.Response = response;
        }
        catch (Exception ex)
        {
            ProviderLog.Error($"OnResourceRequested({uri})", ex);
        }
    }

    private static void SetEmptyQueryParameters(string providerDefinitionId)
    {
        try
        {
            var opts = new CustomQueryParametersUpdateOptions(providerDefinitionId, string.Empty);
            FeedManager.GetDefault().SetCustomQueryParameters(opts);
        }
        catch (Exception ex)
        {
            ProviderLog.Error("SetCustomQueryParameters", ex);
        }
    }
}
