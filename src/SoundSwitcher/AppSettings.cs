using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoundSwitcher;

/// <summary>User configuration, stored in %APPDATA%\SoundSwitcher\settings.json.</summary>
internal sealed class AppSettings
{
    public string? DeviceAId { get; set; }
    public string? DeviceAName { get; set; }
    public string? DeviceBId { get; set; }
    public string? DeviceBName { get; set; }

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SoundSwitcher",
        "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    [JsonIgnore]
    public bool IsConfigured => !string.IsNullOrEmpty(DeviceAId) && !string.IsNullOrEmpty(DeviceBId);

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Corrupt or unreadable settings: start fresh rather than crash.
        }
        return new AppSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
    }
}
