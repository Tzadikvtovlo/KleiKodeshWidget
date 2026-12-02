using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.Windows.Widgets.Providers;
using KleiKodeshWidget.App.Provider.Cards;

namespace KleiKodeshWidget.App.Provider;

[ComVisible(true)]
[Guid("A4E8D120-9F53-4B7A-8E11-7D20C45F1002")]
internal sealed class WidgetProvider : IWidgetProvider, IWidgetProvider2
{
    private static readonly Lazy<WidgetProvider> LazyInstance = new(() => new WidgetProvider());
    public static WidgetProvider EnsureInstance()
    {
        ProviderHost.RecordActivity();
        return LazyInstance.Value;
    }

    private sealed record TrackedWidget(string Id, string DefinitionId, string Size, bool Active, WidgetState State);

    private readonly ConcurrentDictionary<string, TrackedWidget> _widgets = new(StringComparer.Ordinal);
    private readonly CardDataBuilder _builder = new();
    private readonly Timer _refreshTimer;

    public static int CurrentWidgetCount => LazyInstance.IsValueCreated ? LazyInstance.Value._widgets.Count : 0;

    private WidgetProvider()
    {
        Task.Run(RecoverExistingWidgets);
        _refreshTimer = new Timer(_ =>
        {
            try { RefreshAll(); }
            catch (Exception ex) { ProviderLog.Error("WidgetRefreshTimer", ex); }
        }, null, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(2));
    }

    public static void DisposeInstance()
    {
        if (LazyInstance.IsValueCreated)
            LazyInstance.Value._refreshTimer.Dispose();
    }

    public static void RefreshAllWidgets()
    {
        if (LazyInstance.IsValueCreated)
            Task.Run(() => LazyInstance.Value.RefreshAll());
    }

    private void RecoverExistingWidgets()
    {
        foreach (var delaySec in new[] { 0, 2, 8 })
        {
            if (delaySec > 0) Thread.Sleep(TimeSpan.FromSeconds(delaySec));
            try
            {
                var infos = WidgetManager.GetDefault().GetWidgetInfos() ?? Array.Empty<WidgetInfo>();
                ProviderLog.Info($"RecoverExistingWidgets found {infos.Length}");
                foreach (var info in infos)
                {
                    if (info?.WidgetContext is not { } ctx) continue;
                    var state = _builder.ParseState(info.CustomState);
                    var tracked = new TrackedWidget(ctx.Id, ctx.DefinitionId, ctx.Size.ToString(), ctx.IsActive, state);
                    _widgets[ctx.Id] = tracked;
                    PushUpdate(tracked);
                }
                return;
            }
            catch (Exception ex)
            {
                ProviderLog.Warn($"RecoverExistingWidgets retry({delaySec}s): {ex.Message}");
            }
        }
    }

    public void CreateWidget(WidgetContext widgetContext)
    {
        Guard(nameof(CreateWidget), () =>
        {
            ProviderHost.RecordActivity();
            var tracked = new TrackedWidget(
                widgetContext.Id,
                widgetContext.DefinitionId,
                widgetContext.Size.ToString(),
                widgetContext.IsActive,
                new WidgetState());
            _widgets[widgetContext.Id] = tracked;
            PushUpdate(tracked);
        });
    }

    public void DeleteWidget(string widgetId, string customState)
    {
        Guard(nameof(DeleteWidget), () =>
        {
            _widgets.TryRemove(widgetId, out _);
            ProviderHost.EvaluateIdleShutdown();
        });
    }

    public void Activate(WidgetContext widgetContext)
    {
        Guard(nameof(Activate), () =>
        {
            ProviderHost.RecordActivity();
            var state = _widgets.TryGetValue(widgetContext.Id, out var prev)
                ? prev.State
                : LookupCustomState(widgetContext.Id);
            var tracked = new TrackedWidget(
                widgetContext.Id,
                widgetContext.DefinitionId,
                widgetContext.Size.ToString(),
                true,
                state);
            _widgets[widgetContext.Id] = tracked;
            PushUpdate(tracked);
        });
    }

    public void Deactivate(string widgetId)
    {
        Guard(nameof(Deactivate), () =>
        {
            if (_widgets.TryGetValue(widgetId, out var prev))
                _widgets[widgetId] = prev with { Active = false };
        });
    }

    public void OnWidgetContextChanged(WidgetContextChangedArgs contextChangedArgs)
    {
        var ctx = contextChangedArgs.WidgetContext;
        Guard(nameof(OnWidgetContextChanged), () =>
        {
            ProviderHost.RecordActivity();
            var state = _widgets.TryGetValue(ctx.Id, out var prev) ? prev.State : LookupCustomState(ctx.Id);
            var tracked = new TrackedWidget(ctx.Id, ctx.DefinitionId, ctx.Size.ToString(), ctx.IsActive, state);
            _widgets[ctx.Id] = tracked;
            PushUpdate(tracked);
        });
    }

    public void OnActionInvoked(WidgetActionInvokedArgs actionInvokedArgs)
    {
        var ctx = actionInvokedArgs.WidgetContext;
        var verb = actionInvokedArgs.Verb;
        var data = actionInvokedArgs.Data;
        Guard(nameof(OnActionInvoked), () =>
        {
            ProviderHost.RecordActivity();
            var tracked = _widgets.TryGetValue(ctx.Id, out var prev)
                ? prev
                : new TrackedWidget(ctx.Id, ctx.DefinitionId, ctx.Size.ToString(), ctx.IsActive, LookupCustomState(ctx.Id));

            var state = tracked.State;
            bool shouldUpdate = _builder.HandleAction(verb, data, ref state, out bool customizing);
            tracked = tracked with { State = state };
            _widgets[ctx.Id] = tracked;
            if (shouldUpdate) PushUpdate(tracked, customizing);
        });
    }

    public void OnCustomizationRequested(WidgetCustomizationRequestedArgs customizationRequestedArgs)
    {
        var ctx = customizationRequestedArgs.WidgetContext;
        Guard(nameof(OnCustomizationRequested), () =>
        {
            ProviderHost.RecordActivity();
            var tracked = _widgets.TryGetValue(ctx.Id, out var prev)
                ? prev
                : new TrackedWidget(ctx.Id, ctx.DefinitionId, ctx.Size.ToString(), ctx.IsActive, LookupCustomState(ctx.Id));
            PushUpdate(tracked, customizing: true);
        });
    }

    private void RefreshAll()
    {
        foreach (var w in _widgets.Values.Where(x => x.Active))
            PushUpdate(w);
    }

    private void PushUpdate(TrackedWidget w, bool customizing = false)
    {
        string template = _builder.LoadTemplate(w.DefinitionId, customizing);
        string data = _builder.BuildDataJson(w.DefinitionId, w.Size, w.State, customizing);
        string customState = _builder.SerializeState(w.State);
        var opts = new WidgetUpdateRequestOptions(w.Id)
        {
            Template = template,
            Data = data,
            CustomState = customState,
        };
        WidgetManager.GetDefault().UpdateWidget(opts);
    }

    private WidgetState LookupCustomState(string widgetId)
    {
        try
        {
            foreach (var info in WidgetManager.GetDefault().GetWidgetInfos() ?? Array.Empty<WidgetInfo>())
            {
                if (info?.WidgetContext?.Id == widgetId)
                    return _builder.ParseState(info.CustomState);
            }
        }
        catch { }
        return new WidgetState();
    }

    private static void Guard(string op, Action action)
    {
        try { action(); }
        catch (Exception ex) { ProviderLog.Error(op, ex); }
    }
}
