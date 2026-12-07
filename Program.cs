using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using WalterJobs;
using WalterJobs.Components;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton<JobStore>();
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
builder.Services.AddHttpClient<JobSources>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
    client.MaxResponseContentBufferSize = 8 * 1024 * 1024;
    client.DefaultRequestHeaders.UserAgent.ParseAdd("WalterJobs/1.0");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false,
    AutomaticDecompression = DecompressionMethods.All
});

var app = builder.Build();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapGet("/export/jobs.json", async (JobStore store) =>
    Results.File(JsonSerializer.SerializeToUtf8Bytes(await store.ReadAll(), JobStore.Json),
        "application/json", "walter-jobs.json"));
app.MapGet("/export/{id}.json", async (string id, JobStore store) =>
{
    var entry = (await store.ReadAll()).FirstOrDefault(x => x.Job.Id == id);
    return entry is null ? Results.NotFound() : Results.File(
        JsonSerializer.SerializeToUtf8Bytes(entry, JobStore.Json), "application/json", "job-" + id + ".json");
});
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
