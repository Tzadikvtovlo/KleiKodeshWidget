using System.IO;
using System.Text;

namespace KleiKodeshWidget.App.Provider;

internal static class ProviderLog
{
    private static readonly object Gate = new();
    private static readonly string LogPath = Path.Combine(
        Path.GetTempPath(),
        "kleikodesh-widget.log");

    public static void Info(string msg) => Write("INF", msg);
    public static void Warn(string msg) => Write("WRN", msg);
    public static void Error(string context, Exception ex) =>
        Write("ERR", $"{context}: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string msg)
    {
        try
        {
            lock (Gate)
            {
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 512 * 1024)
                    File.WriteAllText(LogPath, "");
                File.AppendAllText(
                    LogPath,
                    $"{DateTime.Now:HH:mm:ss.fff} [{Environment.ProcessId}] {level} {msg}{Environment.NewLine}",
                    Encoding.UTF8);
            }
        }
        catch { }
    }
}
