namespace SoundSwitcher;

/// <summary>Appends unexpected errors to %APPDATA%\SoundSwitcher\error.log.</summary>
internal static class ErrorLog
{
    public static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SoundSwitcher",
        "error.log");

    /// <summary>Raised after an error is logged so the UI can tell the user.</summary>
    public static event Action<Exception>? Logged;

    public static void Write(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.AppendAllText(FilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Logging must never throw.
        }

        try
        {
            Logged?.Invoke(ex);
        }
        catch
        {
            // Ditto.
        }
    }
}
