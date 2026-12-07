using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WalterJobs;

public record Job(string Title, string Source, string Url)
{
    public string Id => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Url))).ToLowerInvariant();
    public string? Company { get; init; }
    public string? Location { get; init; }
    public string? Type { get; init; }
    public string? WorkMode { get; init; }
    public string? Posted { get; init; }
    public string? Rate { get; init; }
    public string? Description { get; init; }
    public string[] Skills { get; init; } = [];
    public JsonElement? SourceFields { get; init; }
}

public record SavedJob(Job Job, DateTimeOffset SavedAt, DateTimeOffset? AppliedAt = null);

public sealed class JobStore(IWebHostEnvironment environment, IConfiguration settings)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string directory = Path.GetFullPath(settings["Jobs:DataDirectory"] ?? "App_Data/jobs", environment.ContentRootPath);
    private readonly SemaphoreSlim gate = new(1);

    public async Task<IReadOnlyList<SavedJob>> ReadAll()
    {
        await gate.WaitAsync();
        try
        {
            Directory.CreateDirectory(directory);
            var results = new List<SavedJob>();
            foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
            {
                await using var stream = File.OpenRead(file);
                if (await JsonSerializer.DeserializeAsync<SavedJob>(stream, Json) is { } saved)
                    results.Add(saved);
            }
            return results.OrderByDescending(x => x.SavedAt).ToArray();
        }
        finally { gate.Release(); }
    }

    public async Task<SavedJob> Save(Job job, bool? applied = null)
    {
        await gate.WaitAsync();
        try
        {
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, job.Id + ".json");
            var previous = File.Exists(path)
                ? JsonSerializer.Deserialize<SavedJob>(await File.ReadAllTextAsync(path), Json)
                : null;
            var saved = new SavedJob(job, previous?.SavedAt ?? DateTimeOffset.UtcNow, applied switch
            {
                true => previous?.AppliedAt ?? DateTimeOffset.UtcNow,
                false => null,
                _ => previous?.AppliedAt
            });
            var temporary = path + ".tmp";
            try
            {
                await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(saved, Json));
                File.Move(temporary, path, overwrite: true);
            }
            finally { File.Delete(temporary); }
            return saved;
        }
        finally { gate.Release(); }
    }
}
