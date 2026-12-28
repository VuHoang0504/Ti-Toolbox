using System.Text.Json;
using System.Text.Json.Serialization;
using TiToolbox.Core.Platform;

namespace TiToolbox.Core.Accounts;

/// <summary>A small document in a JSON file. One change happens at a time and is written completely or not at all.</summary>
internal sealed class JsonFile<TDocument>(string filePath) where TDocument : new()
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly SemaphoreSlim _gate = new(1, 1);

    public Task<T> ReadAsync<T>(Func<TDocument, T> read) => RunAsync(read, save: false);
    public Task<T> ChangeAsync<T>(Func<TDocument, T> change) => RunAsync(change, save: true);

    private async Task<T> RunAsync<T>(Func<TDocument, T> action, bool save)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            // Password hashing is slow on purpose, so it stays off the interface thread.
            return await Task.Run(() =>
            {
                TDocument document = Load();
                T result = action(document);
                if (save) Save(document);
                return result;
            }).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    private TDocument Load()
    {
        if (!File.Exists(filePath)) return new TDocument();
        try
        {
            return JsonSerializer.Deserialize<TDocument>(File.ReadAllText(filePath), Options) ?? new TDocument();
        }
        catch (JsonException ex)
        {
            // Keep the damaged file for recovery instead of overwriting it.
            string backup = $"{filePath}.damaged-{DateTime.Now:yyyyMMddHHmmss}";
            File.Move(filePath, backup, overwrite: true);
            Log.Error($"Accounts file was damaged and moved to {backup}", ex);
            return new TDocument();
        }
    }

    private void Save(TDocument document)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        string temporary = filePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(document, Options));
        File.Move(temporary, filePath, overwrite: true);
    }
}
