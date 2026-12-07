using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WalterJobs;

public record BoardResult(string Board, IReadOnlyList<Job> Jobs, string? Message = null);

public sealed class JobSources(HttpClient http, IConfiguration settings)
{
    private static readonly Uri ProjectMatch = new("https://projectmatch.io/contracts/csharp-dotnet-developer");
    private static readonly Uri DevsAnywhere = new("https://devsanywhere.com/remote-net-jobs/");
    private static readonly string[] ListingHosts =
        ["gulp.de", "freelancermap.de", "freelancermap.com", "freelance.de", "devsanywhere.com", "aplitrak.com",
         "interlance.de", "nemensis.de", "projekt-pool.de", "solcom.de", "westhouse-group.com", "mund-consulting.de",
         "yer.de", "darize.com", "etengo.de", "freelancer.at"];

    public Task<BoardResult[]> Refresh() => Task.WhenAll(
        ReadBoard("ProjectMatch", ProjectMatch, ParseProjectMatch),
        ReadBoard("DevsAnywhere", DevsAnywhere, ParseDevsAnywhere),
        ReadUpwork());

    private async Task<BoardResult> ReadBoard(string name, Uri url, Func<string, IReadOnlyList<Job>> parse)
    {
        try
        {
            var jobs = parse(await ReadPage(url));
            return new(name, jobs, jobs.Count == 0 ? "No listings recognized. The board may have changed its layout." : null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or RegexMatchTimeoutException)
        {
            return new(name, [], ex.Message);
        }
    }

    public static bool IsWebUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.UserInfo.Length == 0;

    private static bool CanRead(Uri uri) => uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        ListingHosts.Any(host => uri.IdnHost == host || uri.IdnHost.EndsWith("." + host, StringComparison.Ordinal));

    private async Task<string> ReadPage(Uri uri)
    {
        for (var hop = 0; hop < 4; hop++)
        {
            using var response = await http.GetAsync(uri);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                var next = new Uri(uri, location);
                if (!CanRead(next) && next.Host != uri.Host)
                    throw new HttpRequestException("The board redirected to an unsupported domain.");
                if (next.Scheme != "https" || !next.IsDefaultPort || next.UserInfo.Length != 0)
                    throw new HttpRequestException("Unsupported redirect URL.");
                uri = next;
                continue;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync();
        }

        throw new HttpRequestException("The listing redirected too many times.");
    }

    private static IReadOnlyList<Job> ParseProjectMatch(string html)
    {
        const string pattern = """<h3\b[^>]*>\s*<a\b[^>]*href\s*=\s*["'](?<url>[^"']+)["'][^>]*>(?<title>.*?)</a>\s*</h3>(?<body>.*?)(?=<h[23]\b|</section>|$)""";
        var jobs = new List<Job>();
        foreach (Match match in Matches(html, pattern))
        {
            if (!TryLink(ProjectMatch, match.Groups["url"].Value, out var url) || !CanRead(url))
                continue;
            var host = url.Host.StartsWith("www.") ? url.Host[4..] : url.Host;
            var body = match.Groups["body"].Value;
            var metadata = Matches(body, @"<p\b[^>]*>(.*?)</p>").FirstOrDefault();
            var parts = Clean(metadata?.Groups[1].Value).Split('·', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var tags = Matches(body, @"<li\b[^>]*>(.*?)</li>").Select(x => Clean(x.Groups[1].Value))
                .Where(x => x.Length > 0).Distinct().ToArray();
            var type = parts.FirstOrDefault(x => x is "Freelance contract" or "Employee leasing (ANÜ)" or "Permanent employment");
            var mode = parts.FirstOrDefault(x => Regex.IsMatch(x, @"\d+%\s+remote|^on-site$|^hybrid$", RegexOptions.IgnoreCase));
            var date = parts.Select(x => DateOnly.TryParse(x, CultureInfo.GetCultureInfo("en-GB"), out var parsed)
                ? parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null).FirstOrDefault(x => x is not null);
            jobs.Add(new Job(Clean(match.Groups["title"].Value), host, url.AbsoluteUri)
            {
                Posted = date,
                WorkMode = mode,
                Type = type,
                Location = parts.Skip(2).FirstOrDefault(x => x != type && x != mode),
                Skills = tags,
                SourceFields = JsonSerializer.SerializeToElement(new { discoveredVia = "ProjectMatch", boardMetadata = parts })
            });
        }
        return jobs.DistinctBy(x => x.Id).ToArray();
    }

    private static IReadOnlyList<Job> ParseDevsAnywhere(string html)
    {
        const string pattern = """<a\b[^>]*href\s*=\s*["'](?<url>(?:https://devsanywhere\.com)?/jobs/[^"'?#]+)["'][^>]*>(?<title>.*?)</a>""";
        return Matches(html, pattern).Select(match =>
        {
            TryLink(DevsAnywhere, match.Groups["url"].Value, out var url);
            return new Job(Clean(match.Groups["title"].Value), "DevsAnywhere", url.AbsoluteUri);
        }).Where(x => x.Title.Length > 0).DistinctBy(x => x.Id).ToArray();
    }

    public async Task<Job> Import(string value)
    {
        if (!IsWebUrl(value) || !CanRead(new Uri(value)))
            throw new InvalidOperationException("Use a supported listing URL, or enter the job manually.");
        var uri = new Uri(value);
        return await Enrich(new Job("", uri.Host, uri.AbsoluteUri));
    }

    public async Task<Job> Enrich(Job job)
    {
        var url = new Uri(job.Url);
        if (!CanRead(url))
            throw new InvalidOperationException("This board does not support direct page imports.");
        var html = await ReadPage(url);
        var structured = FindPosting(html);
        var data = structured.GetValueOrDefault();
        var title = First(Clean(Get(data, "title")), Clean(Meta(html, "og:title")), job.Title);
        if (title is null || (structured is null && job.Title.Length == 0 && Meta(html, "og:title") is null))
            throw new InvalidOperationException("No listing metadata was found. You can enter the job manually.");
        return job with
        {
            Title = title,
            Company = First(Clean(Get(Property(data, "hiringOrganization"), "name")), job.Company),
            Location = First(ReadLocation(Property(data, "jobLocation")), job.Location),
            Type = First(Get(data, "employmentType"), job.Type),
            Posted = First(Get(data, "datePosted"), job.Posted),
            WorkMode = First(Get(data, "jobLocationType"), job.WorkMode),
            Rate = First(ReadRate(Property(data, "baseSalary")), job.Rate),
            Description = First(Clean(Get(data, "description")), Clean(Meta(html, "og:description")),
                Clean(Meta(html, "description")), job.Description),
            SourceFields = structured is null ? job.SourceFields :
                JsonSerializer.SerializeToElement(new { discovery = job.SourceFields, jobPosting = structured })
        };
    }

    private async Task<BoardResult> ReadUpwork()
    {
        const string name = "Upwork";
        var token = settings["Jobs:UpworkAccessToken"];
        if (string.IsNullOrWhiteSpace(token))
            return new(name, [], "Requires an Upwork API access token. Manual entry is available.");
        const string query = """
            query SearchJobs($filter: MarketplaceJobPostingsSearchFilter) {
              marketplaceJobPostingsSearch(marketPlaceJobFilter: $filter, searchType: USER_JOBS_SEARCH,
                sortAttributes: [{ field: RECENCY }]) {
                edges { node { id title description ciphertext amount { displayValue currency } skills { name } } }
              }
            }
            """;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.upwork.com/graphql");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (settings["Jobs:UpworkTenantId"] is { Length: > 0 } tenant)
                request.Headers.Add("X-Upwork-API-TenantId", tenant);
            request.Content = JsonContent.Create(new { query, variables = new { filter = new { searchTerm_eq = "C# .NET" } } });
            using var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (Property(document.RootElement, "errors").ValueKind == JsonValueKind.Array)
                return new(name, [], "Upwork rejected the search. Check API permissions and tenant configuration.");
            var search = Property(Property(document.RootElement, "data"), "marketplaceJobPostingsSearch");
            var jobs = Items(Property(search, "edges")).Select(edge => Property(edge, "node"))
                .Where(node => Get(node, "ciphertext") is { Length: > 0 } && Get(node, "title") is { Length: > 0 })
                .Select(node => new Job(Clean(Get(node, "title")), name,
                    "https://www.upwork.com/jobs/" + Uri.EscapeDataString(Get(node, "ciphertext")!))
                {
                    Description = Clean(Get(node, "description")),
                    Rate = First(string.Join(" ", new[] { Get(Property(node, "amount"), "displayValue"),
                        Get(Property(node, "amount"), "currency") }.Where(x => x is not null))),
                    Skills = Items(Property(node, "skills")).Select(skill => Get(skill, "name")).OfType<string>().ToArray(),
                    SourceFields = node.Clone()
                }).ToArray();
            return new(name, jobs);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new(name, [], "Could not read the Upwork API. Check access and try again.");
        }
    }

    private static JsonElement? FindPosting(string html)
    {
        foreach (var script in Matches(html, """<script\b[^>]*type\s*=\s*["']application/ld\+json["'][^>]*>(.*?)</script>"""))
        {
            try
            {
                using var document = JsonDocument.Parse(script.Groups[1].Value.Trim());
                if (Posting(document.RootElement) is { } posting) return posting.Clone();
            }
            catch (JsonException) { }
        }
        return null;
    }

    private static JsonElement? Posting(JsonElement element)
    {
        if (Get(element, "@type") == "JobPosting" ||
            Items(Property(element, "@type")).Any(x => x.ValueKind == JsonValueKind.String && x.GetString() == "JobPosting"))
            return element;
        foreach (var item in Items(element).Concat(Items(Property(element, "@graph"))))
            if (Posting(item) is { } job) return job;
        return null;
    }

    private static string? ReadLocation(JsonElement location)
    {
        var locations = location.ValueKind == JsonValueKind.Array ? Items(location) : new[] { location };
        return First(string.Join("; ", locations.Select(x => Property(x, "address"))
            .Select(x => string.Join(", ", new[] { Get(x, "addressLocality"), Get(x, "addressRegion"),
                Get(x, "addressCountry") ?? Get(Property(x, "addressCountry"), "name") }.OfType<string>()))
            .Where(x => x.Length > 0).Distinct()));
    }

    private static string? ReadRate(JsonElement salary)
    {
        var value = Property(salary, "value");
        var amount = Get(value, "value") ?? Get(salary, "value");
        if (amount is null && (Get(value, "minValue") ?? Get(value, "maxValue")) is not null)
            amount = string.Join("–", new[] { Get(value, "minValue"), Get(value, "maxValue") }.OfType<string>());
        return amount is null ? null : string.Join(" ", new[] { Get(salary, "currency"), amount, Get(value, "unitText") }.OfType<string>());
    }

    private static JsonElement Property(JsonElement element, string key) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) ? value : default;

    private static string? Get(JsonElement element, string key) => Property(element, key) switch
    {
        { ValueKind: JsonValueKind.String } value => value.GetString(),
        { ValueKind: JsonValueKind.Number } value => value.GetRawText(),
        { ValueKind: JsonValueKind.Array } array => First(string.Join(", ", Items(array)
            .Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()))),
        _ => null
    };

    private static IEnumerable<JsonElement> Items(JsonElement element) =>
        element.ValueKind == JsonValueKind.Array ? element.EnumerateArray().ToArray() : [];

    private static string? Meta(string html, string name)
    {
        foreach (var tag in Matches(html, @"<meta\b[^>]*>"))
        {
            var attrs = Matches(tag.Value, """(?<key>[\w:-]+)\s*=\s*(?:"(?<value>[^"]*)"|'(?<value>[^']*)')""");
            if (attrs.Any(a => a.Groups["key"].Value is "property" or "name" && a.Groups["value"].Value == name))
                return attrs.FirstOrDefault(a => a.Groups["key"].Value == "content")?.Groups["value"].Value;
        }
        return null;
    }

    private static Match[] Matches(string text, string pattern) => Regex.Matches(text, pattern,
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)).ToArray();

    private static string Clean(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var text = WebUtility.HtmlDecode(html);
        text = Regex.Replace(text, @"<\s*(?:br\s*/?|/p|/li|/div|/h[1-6])\s*>", "\n", RegexOptions.IgnoreCase);
        text = WebUtility.HtmlDecode(Regex.Replace(text, @"<[^>]+>", ""));
        return string.Join("\n", text.Split('\n').Select(x => Regex.Replace(x, @"\s+", " ").Trim())
            .Where(x => x.Length > 0));
    }

    private static string? First(params string?[] values) => values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

    private static bool TryLink(Uri origin, string value, out Uri uri)
    {
        if (Uri.TryCreate(origin, WebUtility.HtmlDecode(value), out var parsed) && parsed.Scheme == "https" &&
            parsed.IsDefaultPort && parsed.UserInfo.Length == 0)
        {
            uri = new UriBuilder(parsed) { Fragment = "" }.Uri;
            return true;
        }
        uri = origin;
        return false;
    }
}
