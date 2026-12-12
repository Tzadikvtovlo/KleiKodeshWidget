using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace KleiKodeshWidget.App.Services;

public sealed record UpdateStatusSnapshot(
    string CurrentVersion,
    string? LatestVersion,
    bool HasUpdate,
    string State,
    string? Note,
    string? ReleaseUrl,
    string? PublishedAt);

public static class UpdateService
{
    private const string LatestReleaseApi = "https://api.github.com/repos/Tzadikvtovlo/KleiKodeshWidget/releases/latest";
    private const string ReleasesPageUrl = "https://github.com/Tzadikvtovlo/KleiKodeshWidget/releases";
    private const string ScheduledTaskName = "KleiKodeshWidgetUpdate";

    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly SemaphoreSlim CheckGate = new(1, 1);
    private static readonly object StateLock = new();

    private static string _state = "idle";
    private static string? _latestVersion;
    private static string? _msixUrl;
    private static string? _setupExeUrl;
    private static string? _releaseUrl = ReleasesPageUrl;
    private static string? _publishedAt;
    private static string? _note;
    private static DateTimeOffset _lastCheckedUtc = DateTimeOffset.MinValue;
    private static int _installing;

    public static string CurrentVersion { get; } = ResolveCurrentVersion();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("KleiKodeshWidget/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static void EnsureBackgroundCheck()
    {
        if ((DateTimeOffset.UtcNow - _lastCheckedUtc) < TimeSpan.FromHours(4))
            return;
        if (string.Equals(_state, "checking", StringComparison.Ordinal) || Volatile.Read(ref _installing) == 1)
            return;
        _ = Task.Run(() => CheckForUpdateAsync(force: false));
    }

    public static UpdateStatusSnapshot GetStatus()
    {
        lock (StateLock)
        {
            bool hasUpdate = !string.IsNullOrWhiteSpace(_latestVersion) && IsNewerVersion(_latestVersion!, CurrentVersion);
            string effectiveState = _state;
            if (effectiveState == "idle" && _lastCheckedUtc > DateTimeOffset.MinValue)
                effectiveState = hasUpdate ? "available" : "up_to_date";
            return new UpdateStatusSnapshot(
                CurrentVersion,
                _latestVersion,
                hasUpdate,
                effectiveState,
                _note,
                _releaseUrl,
                _publishedAt);
        }
    }

    public static async Task<UpdateStatusSnapshot> CheckForUpdateAsync(bool force = false)
    {
        if (!force && (DateTimeOffset.UtcNow - _lastCheckedUtc) < TimeSpan.FromHours(4))
            return GetStatus();

        await CheckGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!force && (DateTimeOffset.UtcNow - _lastCheckedUtc) < TimeSpan.FromHours(4))
                return GetStatus();

            lock (StateLock)
            {
                if (Volatile.Read(ref _installing) == 0)
                {
                    _state = "checking";
                    _note = null;
                }
            }

            using var resp = await Http.GetAsync(LatestReleaseApi).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                lock (StateLock)
                {
                    _state = "failed";
                    _note = $"GitHub API HTTP {(int)resp.StatusCode}";
                }
                return GetStatus();
            }

            var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var tag = (root.TryGetProperty("tag_name", out var tEl) ? tEl.GetString() : null) ?? "";
            var ver = NormalizeVersionTag(tag);
            var htmlUrl = root.TryGetProperty("html_url", out var hEl) ? hEl.GetString() : ReleasesPageUrl;
            var pubAt = root.TryGetProperty("published_at", out var pEl) ? pEl.GetString() : null;

            string? msixUrl = null;
            string? setupUrl = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "" : "";
                    var dl = asset.TryGetProperty("browser_download_url", out var uEl) ? uEl.GetString() : null;
                    if (string.IsNullOrWhiteSpace(dl)) continue;
                    if (name.EndsWith(".msix", StringComparison.OrdinalIgnoreCase))
                        msixUrl = dl;
                    else if (name.EndsWith("-setup.exe", StringComparison.OrdinalIgnoreCase))
                        setupUrl = dl;
                }
            }

            lock (StateLock)
            {
                _latestVersion = string.IsNullOrWhiteSpace(ver) ? _latestVersion : ver;
                _msixUrl = msixUrl;
                _setupExeUrl = setupUrl;
                _releaseUrl = htmlUrl ?? ReleasesPageUrl;
                _publishedAt = pubAt;
                _lastCheckedUtc = DateTimeOffset.UtcNow;
                if (Volatile.Read(ref _installing) == 0)
                {
                    bool hasUpdate = !string.IsNullOrWhiteSpace(_latestVersion) && IsNewerVersion(_latestVersion!, CurrentVersion);
                    _state = hasUpdate ? "available" : "up_to_date";
                    _note = null;
                }
            }
        }
        catch (Exception ex)
        {
            lock (StateLock)
            {
                if (Volatile.Read(ref _installing) == 0)
                {
                    _state = "failed";
                    _note = ex.Message;
                }
            }
        }
        finally
        {
            CheckGate.Release();
        }

        return GetStatus();
    }

    public static UpdateStatusSnapshot StartInstall()
    {
        if (Interlocked.CompareExchange(ref _installing, 1, 0) != 0)
            return GetStatus();

        lock (StateLock)
        {
            _state = "downloading";
            _note = "מכין הורדה...";
        }

        _ = Task.Run(RunInstallAsync);
        return GetStatus();
    }

    private static async Task RunInstallAsync()
    {
        var workDir = Path.Combine(Path.GetTempPath(), "KleiKodeshWidgetUpdate");
        Directory.CreateDirectory(workDir);
        var lockPath = Path.Combine(workDir, "update.lock");
        FileStream? lockStream = null;

        try
        {
            if (File.Exists(lockPath) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(lockPath)) > TimeSpan.FromMinutes(10))
            {
                try { File.Delete(lockPath); } catch { }
            }

            try
            {
                lockStream = new FileStream(lockPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            catch
            {
                SetFailed("עדכון אחר כבר רץ כרגע");
                return;
            }

            await CheckForUpdateAsync(force: true).ConfigureAwait(false);

            string? msixUrl;
            string? setupUrl;
            string? targetVer;
            lock (StateLock)
            {
                msixUrl = _msixUrl;
                setupUrl = _setupExeUrl;
                targetVer = _latestVersion;
            }

            if (string.IsNullOrWhiteSpace(targetVer) || !IsNewerVersion(targetVer, CurrentVersion))
            {
                lock (StateLock) { _state = "up_to_date"; _note = "כבר מותקנת הגרסה העדכנית ביותר"; }
                ReleaseLock(lockStream, lockPath);
                return;
            }

            if (string.IsNullOrWhiteSpace(msixUrl))
            {
                SetFailed("לא נמצאה חבילת MSIX בגרסה החדשה");
                ReleaseLock(lockStream, lockPath);
                return;
            }

            lock (StateLock) { _state = "downloading"; _note = $"מוריד גרסה {targetVer}..."; }
            var msixPath = Path.Combine(workDir, "KleiKodeshWidget-update.msix");
            using (var dlClient = new HttpClient { Timeout = TimeSpan.FromMinutes(4) })
            {
                dlClient.DefaultRequestHeaders.UserAgent.ParseAdd("KleiKodeshWidget/1.0");
                using var dlResp = await dlClient.GetAsync(msixUrl).ConfigureAwait(false);
                dlResp.EnsureSuccessStatusCode();
                await using var fs = new FileStream(msixPath, FileMode.Create, FileAccess.Write, FileShare.None);
                await dlResp.Content.CopyToAsync(fs).ConfigureAwait(false);
            }

            if (!IsPackageCertificateTrusted(msixPath))
            {
                try { File.Delete(msixPath); } catch { }
                if (!string.IsNullOrWhiteSpace(setupUrl))
                {
                    lock (StateLock) { _state = "downloading"; _note = "מוריד אשף התקנה לעדכון התעודה..."; }
                    var setupPath = Path.Combine(workDir, "KleiKodeshWidget-update-setup.exe");
                    using (var dlClient = new HttpClient { Timeout = TimeSpan.FromMinutes(4) })
                    {
                        dlClient.DefaultRequestHeaders.UserAgent.ParseAdd("KleiKodeshWidget/1.0");
                        using var dlResp = await dlClient.GetAsync(setupUrl).ConfigureAwait(false);
                        dlResp.EnsureSuccessStatusCode();
                        await using var fs = new FileStream(setupPath, FileMode.Create, FileAccess.Write, FileShare.None);
                        await dlResp.Content.CopyToAsync(fs).ConfigureAwait(false);
                    }
                    ReleaseLock(lockStream, lockPath);
                    lockStream = null;
                    Process.Start(new ProcessStartInfo(setupPath) { UseShellExecute = true });
                    lock (StateLock) { _state = "installing"; _note = "נפתח אשף ההתקנה לעדכון הגרסה"; }
                    return;
                }
            }

            lock (StateLock) { _state = "installing"; _note = $"מתקין גרסה {targetVer} ומרענן את הלוח..."; }
            var errFile = Path.Combine(workDir, "update-error.txt");
            try { File.Delete(errFile); } catch { }

            var ps1Path = Path.Combine(workDir, "run-update.ps1");
            var scriptLines = new[]
            {
                "$ProgressPreference = 'SilentlyContinue'",
                $"$msix = '{msixPath.Replace("'", "''")}'",
                $"$err = '{errFile.Replace("'", "''")}'",
                "try {",
                "    Start-Sleep -Milliseconds 400",
                "    if (!(Test-Path $msix)) {",
                "        $alt = Get-ChildItem \"$env:LOCALAPPDATA\\Packages\\KleiKodesh.Widget*\\LocalCache\\Local\" -Recurse -Filter 'KleiKodeshWidget-update.msix' -ErrorAction SilentlyContinue | Select-Object -First 1",
                "        if ($alt) { $msix = $alt.FullName }",
                "    }",
                "    Get-Process -Name 'KleiKodeshWidget' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue",
                "    Add-AppxPackage -Path $msix -ForceApplicationShutdown -ForceUpdateFromAnyVersion -ErrorAction Stop",
                "    Get-Process -Name 'Widgets', 'WidgetBoard', 'WidgetService' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue",
                "}",
                "catch {",
                "    $_.Exception.Message | Out-File -FilePath $err -Encoding utf8",
                "}",
                "finally {",
                "    Remove-Item $msix -Force -ErrorAction SilentlyContinue",
                $"    schtasks.exe /delete /tn {ScheduledTaskName} /f 2>&1 | Out-Null",
                "}",
            };
            File.WriteAllText(ps1Path, string.Join("\r\n", scriptLines), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            var tr = $"conhost.exe --headless powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{ps1Path}\"";
            bool created = RunSchtasks("/create", "/tn", ScheduledTaskName, "/sc", "once", "/st", "00:00", "/f", "/tr", tr);
            bool started = created && RunSchtasks("/run", "/tn", ScheduledTaskName);
            if (!started)
            {
                SetFailed("לא ניתן להפעיל את משימת העדכון");
                ReleaseLock(lockStream, lockPath);
                return;
            }

            // Release handle before Add-AppxPackage terminates this process; file stays until error or timeout.
            lockStream.Dispose();
            lockStream = null;

            for (int i = 0; i < 45; i++)
            {
                await Task.Delay(2000).ConfigureAwait(false);
                if (File.Exists(errFile))
                {
                    var errText = File.ReadAllText(errFile).Trim();
                    SetFailed(string.IsNullOrWhiteSpace(errText) ? "שגיאה בהתקנת החבילה" : errText);
                    try { File.Delete(lockPath); } catch { }
                    return;
                }
            }
            try { File.Delete(lockPath); } catch { }
        }
        catch (Exception ex)
        {
            SetFailed(ex.Message);
            ReleaseLock(lockStream, lockPath);
        }
        finally
        {
            Interlocked.Exchange(ref _installing, 0);
        }
    }

    private static bool IsPackageCertificateTrusted(string msixPath)
    {
        try
        {
#pragma warning disable SYSLIB0057
            using var baseCert = X509Certificate.CreateFromSignedFile(msixPath);
#pragma warning restore SYSLIB0057
            using var cert = new X509Certificate2(baseCert);
            using var store = new X509Store("TrustedPeople", StoreLocation.LocalMachine);
            store.Open(OpenFlags.ReadOnly);
            return store.Certificates.Find(X509FindType.FindByThumbprint, cert.Thumbprint, validOnly: false).Count > 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool RunSchtasks(params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe") { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            p?.WaitForExit(10000);
            return p is not null && p.ExitCode == 0;
        }
        catch { return false; }
    }

    private static void ReleaseLock(FileStream? fs, string lockPath)
    {
        try { fs?.Dispose(); } catch { }
        try { if (File.Exists(lockPath)) File.Delete(lockPath); } catch { }
    }

    private static void SetFailed(string message)
    {
        lock (StateLock) { _state = "failed"; _note = message; }
    }

    private static string ResolveCurrentVersion()
    {
        try
        {
            var manifest = Path.Combine(AppContext.BaseDirectory, "AppxManifest.xml");
            if (File.Exists(manifest))
            {
                var doc = XDocument.Load(manifest);
                var ver = doc.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "Identity")?.Attribute("Version")?.Value;
                var norm = NormalizeVersionTag(ver);
                if (!string.IsNullOrWhiteSpace(norm)) return norm;
            }
        }
        catch { }

        var info = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            var clean = NormalizeVersionTag(info.Split('+')[0]);
            if (!string.IsNullOrWhiteSpace(clean)) return clean;
        }
        return Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "2026.1.0";
    }

    public static string NormalizeVersionTag(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var v = raw.Trim().TrimStart('v', 'V').Split('-')[0];
        var parts = v.Split('.');
        if (parts.Length == 4 && parts[3] == "0")
            return string.Join('.', parts[0], parts[1], parts[2]);
        return v;
    }

    public static bool IsNewerVersion(string candidate, string current)
    {
        var a = ParseParts(candidate);
        var b = ParseParts(current);
        int len = Math.Max(a.Length, b.Length);
        for (int i = 0; i < len; i++)
        {
            int av = i < a.Length ? a[i] : 0;
            int bv = i < b.Length ? b[i] : 0;
            if (av != bv) return av > bv;
        }
        return false;
    }

    private static int[] ParseParts(string raw) =>
        NormalizeVersionTag(raw).Split('.').Select(s => int.TryParse(s, out int n) ? n : 0).ToArray();
}
