namespace TiToolbox.Core.Platform;

/// <summary>Append-only log at %LOCALAPPDATA%\TiToolbox\toolbox.log. Logging never throws.</summary>
public static class Log
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private static readonly Lock Gate = new();

    public static string FilePath { get; set; } = Path.Combine(AppPaths.Data, "toolbox.log");

    public static void Info(string message) => Write("INFO", message);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", ex is null ? message : $"{message}: {ex}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > MaxBytes)
                    File.Move(FilePath, FilePath + ".old", overwrite: true);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

public static class AppPaths
{
    public static string Data { get; } =
#if DEBUG
        // Lets accounts be tried without touching the real ones; see README.
        Environment.GetEnvironmentVariable("TITOOLBOX_DATA") ??
#endif
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TiToolbox");
}
