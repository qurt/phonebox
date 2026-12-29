using System.Net;
using System.Text.Json;

namespace PhoneBox.Agent;

public sealed class GitHubCi(ConfigStore config) : BackgroundService
{
    public sealed record Run(string Repo, long Workflow, long Id, string Name, string Branch, string State, long Created);
    public sealed record Feed(string State, Run[] Runs, int Unreadable = 0);
    private volatile Feed _feed = new("loading", []);
    private bool Enabled => config.Get().Widgets(enabledPagesOnly: true).Any(w => w.Type == "github-ci");
    public Feed Snapshot() => Enabled ? _feed : new("off", []);

    internal static Run Parse(string repo, JsonElement r) => new(repo,
        r.GetProperty("workflow_id").GetInt64(), r.GetProperty("id").GetInt64(),
        r.GetProperty("name").GetString() ?? r.GetProperty("path").GetString() ?? "Workflow",
        r.GetProperty("head_branch").GetString() ?? "",
        r.GetProperty("conclusion").GetString() ?? r.GetProperty("status").GetString() ?? "unknown",
        r.GetProperty("created_at").GetDateTimeOffset().ToUnixTimeMilliseconds());

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri("https://api.github.com/"), Timeout = TimeSpan.FromSeconds(20)
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PhoneBox/" + AppPaths.Version);
        while (!ct.IsCancellationRequested)
        {
            var seconds = 10;
            if (!Enabled)
            {
                http.DefaultRequestHeaders.Authorization = null;
                _feed = new("loading", []);
            }
            else
            {
                seconds = 180;
                var token = await UpdateService.GhTokenAsync(ct, "github.com");
                if (token is null) _feed = new("signedOut", []);
                else
                {
                    if (http.DefaultRequestHeaders.Authorization?.Parameter != token) _feed = new("loading", []);
                    http.DefaultRequestHeaders.Authorization = new("Bearer", token);
                    try
                    {
                        (_feed, seconds) = await Poll(http, ct);
                    }
                    catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or JsonException or TaskCanceledException or InvalidOperationException or KeyNotFoundException or FormatException or IOException)
                    {
                        if (e is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests }) seconds = 3600;
                        _feed = e is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized }
                            ? new("signedOut", []) : _feed with { State = "failed" };
                    }
                }
            }
            await Task.Delay(TimeSpan.FromSeconds(seconds), ct);
        }
    }

    private async Task<(Feed, int)> Poll(HttpClient http, CancellationToken ct)
    {
        var runs = new List<Run>();
        int unreadable = 0, requests = 0;
        async Task<JsonElement> Read(string path)
        {
            requests++;
            using var response = await http.GetAsync(path, ct);
            if (response.StatusCode == HttpStatusCode.TooManyRequests ||
                response.Headers.TryGetValues("X-RateLimit-Remaining", out var left) && left.Contains("0"))
                throw new HttpRequestException(null, null, HttpStatusCode.TooManyRequests);
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
            return doc.RootElement.Clone();
        }

        for (int page = 1; Enabled; page++)
        {
            var repos = await Read($"user/repos?per_page=100&page={page}");
            foreach (var item in repos.EnumerateArray())
            {
                if (!Enabled) break;
                var repo = GitHubStars.Normalize(item.GetProperty("full_name").GetString());
                if (repo is null) continue;
                var path = $"repos/{repo}/actions";
                try
                {
                    var recent = (await Read($"{path}/runs?per_page=100")).GetProperty("workflow_runs");
                    var seen = new HashSet<long>();
                    foreach (var r in recent.EnumerateArray())
                    {
                        var run = Parse(repo, r);
                        runs.Add(run);
                        seen.Add(run.Workflow);
                    }
                    // A busy workflow can push a quieter one out of the recent activity window.
                    if (recent.GetArrayLength() < 100) continue;
                    for (int p = 1; ; p++)
                    {
                        var workflows = (await Read($"{path}/workflows?per_page=100&page={p}")).GetProperty("workflows");
                        foreach (var w in workflows.EnumerateArray())
                        {
                            var id = w.GetProperty("id").GetInt64();
                            if (seen.Contains(id)) continue;
                            var last = await Read($"{path}/workflows/{id}/runs?per_page=1");
                            foreach (var r in last.GetProperty("workflow_runs").EnumerateArray()) runs.Add(Parse(repo, r));
                        }
                        if (workflows.GetArrayLength() < 100) break;
                    }
                }
                catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.Conflict)
                {
                    unreadable++;
                }
            }
            if (repos.GetArrayLength() < 100) break;
        }
        var feed = Summarize(runs, unreadable);
        var active = feed.Runs.Any(r => r.State is "queued" or "in_progress" or "pending");
        // Leave room in the shared GitHub API quota for other widgets.
        return (feed, Math.Max(requests * 2, active ? 30 : 180));
    }

    internal static Feed Summarize(IEnumerable<Run> runs, int unreadable)
    {
        var sorted = runs.OrderByDescending(r => r.Created).ThenByDescending(r => r.Id).DistinctBy(r => r.Id).ToArray();
        var overview = sorted.DistinctBy(r => (r.Repo, r.Workflow));
        return new("ok", sorted.Take(100).Union(overview).ToArray(), unreadable);
    }
}
