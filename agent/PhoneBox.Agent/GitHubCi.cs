using System.Net;
using System.Text.Json;

namespace PhoneBox.Agent;

public sealed class GitHubCi(ConfigStore config) : BackgroundService
{
    public sealed record Run(string Repo, long Workflow, long Id, string Name, string Branch, string State, long Created, long Number, long? JobId = null);
    public sealed record Feed(string State, Run[] Runs, int Unreadable = 0, Run[]? Jobs = null, int UnreadableJobs = 0);
    private volatile Feed _feed = new("loading", []);
    private bool Enabled => config.Get().Widgets(enabledPagesOnly: true).Any(w => w.Type == "github-ci");
    public Feed Snapshot() => Enabled ? _feed : new("off", []);

    internal static Run Parse(string repo, JsonElement r) => new(repo,
        r.GetProperty("workflow_id").GetInt64(), r.GetProperty("id").GetInt64(),
        r.GetProperty("name").GetString() ?? r.GetProperty("path").GetString() ?? "Workflow",
        r.GetProperty("head_branch").GetString() ?? "",
        r.GetProperty("conclusion").GetString() ?? r.GetProperty("status").GetString() ?? "unknown",
        r.GetProperty("created_at").GetDateTimeOffset().ToUnixTimeMilliseconds(), r.GetProperty("run_number").GetInt64());

    internal static Run ParseJob(Run run, JsonElement job) => run with
    {
        JobId = job.GetProperty("id").GetInt64(),
        Name = job.GetProperty("name").GetString() ?? run.Name,
        State = job.GetProperty("conclusion").GetString() ?? job.GetProperty("status").GetString() ?? "unknown",
        Created = job.TryGetProperty("created_at", out var time) && time.ValueKind == JsonValueKind.String
            ? time.GetDateTimeOffset().ToUnixTimeMilliseconds()
            : job.GetProperty("started_at").ValueKind == JsonValueKind.String
                ? job.GetProperty("started_at").GetDateTimeOffset().ToUnixTimeMilliseconds() : run.Created
    };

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
        var modes = config.Get().Widgets(enabledPagesOnly: true).Where(w => w.Type == "github-ci")
            .Select(w => w.Str("mode")).ToArray();
        bool overview = modes.Any(m => m is not ("activity" or "jobs"));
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
                    var recent = (await Read($"{path}/runs?per_page={(overview ? 100 : 10)}")).GetProperty("workflow_runs");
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
        var feed = Summarize(runs, unreadable, overview);
        if (modes.Contains("jobs"))
        {
            var jobs = new List<Run>();
            int missed = 0;
            // shortcut: inspect the ten latest runs, widen the window if older runs need late jobs.
            foreach (var run in feed.Runs.Take(10))
            {
                try
                {
                    for (int page = 1; ; page++)
                    {
                        var result = await Read($"repos/{run.Repo}/actions/runs/{run.Id}/jobs?per_page=100&page={page}");
                        var batch = result.GetProperty("jobs");
                        foreach (var job in batch.EnumerateArray()) jobs.Add(ParseJob(run, job));
                        if (batch.GetArrayLength() < 100) break;
                    }
                }
                catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
                {
                    missed++;
                }
            }
            feed = feed with { Jobs = jobs.OrderByDescending(j => j.Created).ThenByDescending(j => j.JobId).Take(10).ToArray(), UnreadableJobs = missed };
        }
        var active = feed.Runs.Any(r => r.State is "queued" or "in_progress" or "pending");
        // Leave room in the shared GitHub API quota for other widgets.
        return (feed, Math.Max(requests * 2, active ? 30 : 180));
    }

    internal static Feed Summarize(IEnumerable<Run> runs, int unreadable, bool includeOverview)
    {
        var sorted = runs.OrderByDescending(r => r.Created).ThenByDescending(r => r.Id).DistinctBy(r => r.Id).ToArray();
        var overview = includeOverview ? sorted.DistinctBy(r => (r.Repo, r.Workflow)) : [];
        return new("ok", sorted.Take(10).Union(overview).ToArray(), unreadable);
    }
}
