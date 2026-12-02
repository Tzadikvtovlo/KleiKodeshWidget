using System.Text.Json;
using KleiKodeshWidget.Core.Contracts;

namespace KleiKodeshWidget.Core.Services;

public sealed class SettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _filePath;
    public string SettingsFilePath => _filePath;
    public event EventHandler? Changed;

    public SettingsStore(string? customPath = null)
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KleiKodeshWidget");
        _filePath = customPath ?? Path.Combine(dir, "settings.json");
    }

    public WidgetAppSettings Load()
    {
        try
        {
            if (!File.Exists(_filePath)) return new WidgetAppSettings();
            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<WidgetAppSettings>(json, JsonOpts) ?? new WidgetAppSettings();
        }
        catch
        {
            return new WidgetAppSettings();
        }
    }

    public void Save(WidgetAppSettings settings)
    {
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonOpts));
        File.Move(tmp, _filePath, overwrite: true);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
