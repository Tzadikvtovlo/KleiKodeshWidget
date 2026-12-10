using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using KleiKodeshWidget.App.Provider;

namespace KleiKodeshWidget.App.SettingsUi;

internal static class SettingsApplication
{
    public static int Run(string[] args)
    {
        int port = FindFreePort();
        var backend = new DashboardBackend();
        using var listener = new HttpListener();
        var prefix = $"http://127.0.0.1:{port}/";
        listener.Prefixes.Add(prefix);
        listener.Start();

        var url = $"{prefix}?settings=1";
        var appProc = LaunchUi(url);

        long lastHitTicks = DateTimeOffset.UtcNow.Ticks;
        using var cts = new CancellationTokenSource();

        _ = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), cts.Token).ConfigureAwait(false);
                var idle = TimeSpan.FromTicks(DateTimeOffset.UtcNow.Ticks - Interlocked.Read(ref lastHitTicks));
                if (idle > TimeSpan.FromMinutes(10))
                {
                    cts.Cancel();
                    try { listener.Stop(); } catch { }
                    break;
                }
            }
        });

        try
        {
            while (!cts.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = listener.GetContext();
                }
                catch
                {
                    break;
                }

                Interlocked.Exchange(ref lastHitTicks, DateTimeOffset.UtcNow.Ticks);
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
                    ProviderLog.Error("SettingsApplication.Request", ex);
                }
                finally
                {
                    try { ctx.Response.Close(); } catch { }
                }
            }
        }
        finally
        {
            cts.Cancel();
            appProc?.Dispose();
        }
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

    private static int FindFreePort()
    {
        using var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        int port = ((IPEndPoint)tcp.LocalEndpoint).Port;
        tcp.Stop();
        return port;
    }

    private static Process? LaunchUi(string url)
    {
        string[] edgeCandidates =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft", "Edge", "Application", "msedge.exe"),
        ];

        foreach (var edge in edgeCandidates)
        {
            if (File.Exists(edge))
            {
                try
                {
                    return Process.Start(new ProcessStartInfo(edge, $"--app=\"{url}\" --window-size=980,760")
                    {
                        UseShellExecute = false,
                    });
                }
                catch { }
            }
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { }
        return null;
    }
}
