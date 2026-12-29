using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;

namespace PhoneBox.Agent;

public sealed class GitHubCi(ConfigStore config) : BackgroundService
{
    public sealed record Run(string Repo, long Workflow, long Id, string Name, string Branch, string State,
        long Created, long Number, long? JobId = null, [property: JsonIgnore] int Attempt = 1);
    public sealed record Feed(string State, Run[] Runs, int Unreadable = 0, Run[]? Jobs = null, int UnreadableJobs = 0);
    private volatile Feed _feed = new("loading", []);
    private readonly Channel<bool> _demand = Channel.CreateBounded<bool>(1);

    internal static Run Parse(string repo, JsonElement r) => new(repo,
        r.GetProperty("workflow_id").GetInt64(), r.GetProperty("id").GetInt64(),
        r.GetProperty("name").GetString() ?? r.GetProperty("path").GetString() ?? "Workflow",
        r.GetProperty("head_branch").GetString() ?? "",
        r.GetProperty("conclusion").GetString() ?? r.GetProperty("status").GetString() ?? "unknown",
        r.GetProperty("created_at").GetDateTimeOffset().ToUnixTimeMilliseconds(), r.GetProperty("run_number").GetInt64(),
        Attempt: r.TryGetProperty("run_attempt", out var attempt) ? attempt.GetInt32() : 1);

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

    public Feed Snapshot()
    {
        if (!config.Get().Widgets(enabledPagesOnly: true).Any(w => w.Type == "github-ci")) return new("off", []);
        _demand.Writer.TryWrite(true);
        return _feed;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var http = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.All
        }) { BaseAddress = new Uri("https://api.github.com/"), Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PhoneBox/" + AppPaths.Version);
        var cache = new Cache();
        var next = DateTimeOffset.MinValue;
        await foreach (var _ in _demand.Reader.ReadAllAsync(ct))
        {
            var now = DateTimeOffset.UtcNow;
            if (now < next) continue;
            var modes = config.Get().Widgets(enabledPagesOnly: true).Where(w => w.Type == "github-ci")
                .Select(w => w.Str("mode")).ToArray();
            if (modes.Length == 0) continue;
            var token = await UpdateService.GhTokenAsync(ct, "github.com");
            if (http.DefaultRequestHeaders.Authorization?.Parameter != token)
            {
                cache = new Cache();
                _feed = new("loading", []);
                http.DefaultRequestHeaders.Authorization = token is null ? null : new("Bearer", token);
            }
            next = now.AddMinutes(3);
            if (token is null) { _feed = new("signedOut", []); continue; }
            try
            {
                (_feed, next) = await cache.Poll(http, now, modes.Any(m => m is not ("activity" or "jobs")), modes.Contains("jobs"), ct);
            }
            catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or JsonException or TaskCanceledException or InvalidOperationException or KeyNotFoundException or FormatException or IOException)
            {
                if (e is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized })
                {
                    cache = new Cache();
                    _feed = new("signedOut", []);
                }
                else _feed = _feed with { State = "failed" };
                if (cache.RetryAt > next) next = cache.RetryAt;
            }
        }
    }

    // One writer, scoped to the current CLI token. Keep only parsed rows, never raw GitHub responses.
    internal sealed class Cache
    {
        private sealed record Repo(Run[] Runs, string? ETag, DateTimeOffset Due, bool Overview, long[]? Workflows);
        private readonly Dictionary<string, Repo> _repos = [];
        private readonly Dictionary<long, (Run Parent, Run[] Jobs)> _jobs = [];
        private string[] _names = [];
        private DateTimeOffset _discover;
        public DateTimeOffset RetryAt { get; private set; }

        private static bool Active(Run r) => r.State is "queued" or "in_progress" or "pending" or "waiting" or "requested";

        internal async Task<(Feed, DateTimeOffset)> Poll(HttpClient http, DateTimeOffset now, bool overview, bool wantJobs, CancellationToken ct)
        {
            int unreadable = 0, requests = 0;
            async Task<HttpResponseMessage> Get(string path, string? tag = null)
            {
                requests++;
                using var request = new HttpRequestMessage(HttpMethod.Get, path);
                if (tag != null) request.Headers.IfNoneMatch.ParseAdd(tag);
                var response = await http.SendAsync(request, ct);
                if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotModified) return response;
                using (response)
                {
                    var headers = response.Headers;
                    bool exhausted = headers.TryGetValues("X-RateLimit-Remaining", out var left) && left.Contains("0");
                    if (exhausted || response.StatusCode == HttpStatusCode.TooManyRequests || headers.RetryAfter != null)
                    {
                        RetryAt = headers.RetryAfter?.Date ?? DateTimeOffset.UtcNow + (headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(3));
                        if (exhausted && headers.TryGetValues("X-RateLimit-Reset", out var reset) &&
                            long.TryParse(reset.FirstOrDefault(), out var epoch) && epoch is > 0 and < 253402300799)
                            RetryAt = DateTimeOffset.FromUnixTimeSeconds(epoch).AddSeconds(1);
                        throw new HttpRequestException(null, null, HttpStatusCode.TooManyRequests);
                    }
                    throw new HttpRequestException(null, null, response.StatusCode);
                }
            }

            async Task<JsonDocument> Read(string path)
            {
                using var response = await Get(path);
                return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            }

            if (now >= _discover)
            {
                var names = new HashSet<string>();
                for (int page = 1; ; page++)
                {
                    using var repos = await Read($"user/repos?per_page=100&page={page}");
                    foreach (var item in repos.RootElement.EnumerateArray())
                        if (GitHubStars.Normalize(item.GetProperty("full_name").GetString()) is { } name) names.Add(name);
                    if (repos.RootElement.GetArrayLength() < 100) break;
                }
                _names = names.ToArray();
                foreach (var key in _repos.Keys.Except(names).ToArray()) _repos.Remove(key);
                foreach (var name in _repos.Keys)
                    _repos[name] = _repos[name] with { Workflows = null };
                _discover = now.AddHours(1);
            }

            async Task<Repo> Refresh(string repo, Repo? old)
            {
                var path = $"repos/{repo}/actions";
                var size = overview ? 100 : 10;
                using var response = await Get($"{path}/runs?per_page={size}&exclude_pull_requests=true", old?.ETag);
                List<Run> rows;
                string? tag;
                if (response.StatusCode == HttpStatusCode.NotModified && old != null)
                {
                    rows = old.Runs.Take(size).ToList();
                    tag = old.ETag;
                }
                else
                {
                    using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                    rows = doc.RootElement.GetProperty("workflow_runs").EnumerateArray().Select(r => Parse(repo, r)).ToList();
                    tag = response.Headers.ETag?.ToString();
                }
                var ids = old?.Workflows;
                if (rows.Count == 100 && ids == null)
                {
                    var workflows = new List<long>();
                    for (int page = 1; ; page++)
                    {
                        using var result = await Read($"{path}/workflows?per_page=100&page={page}");
                        var batch = result.RootElement.GetProperty("workflows");
                        workflows.AddRange(batch.EnumerateArray().Select(w => w.GetProperty("id").GetInt64()));
                        if (batch.GetArrayLength() < 100) break;
                    }
                    ids = workflows.ToArray();
                }
                // A 304 on the first page says nothing about older runs of quiet workflows.
                if (rows.Count == 100 && ids != null)
                {
                    var previous = old?.Runs.Skip(100).ToDictionary(r => r.Workflow);
                    foreach (var id in ids.Except(rows.Select(r => r.Workflow)).ToArray())
                    {
                        if (old?.Workflows != null && previous != null && previous.TryGetValue(id, out var saved) && !Active(saved))
                        {
                            rows.Add(saved);
                            continue;
                        }
                        if (old?.Workflows != null && response.StatusCode == HttpStatusCode.NotModified &&
                            previous?.ContainsKey(id) == false) continue;
                        try
                        {
                            using var last = await Read($"{path}/workflows/{id}/runs?per_page=1&exclude_pull_requests=true");
                            foreach (var r in last.RootElement.GetProperty("workflow_runs").EnumerateArray()) rows.Add(Parse(repo, r));
                        }
                        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.NotFound) { ids = null; }
                    }
                }
                return new(rows.ToArray(), tag, now.AddSeconds(rows.Any(Active) ? 30 : 180), overview, ids);
            }

            var next = _discover;
            var runs = new List<Run>();
            foreach (var repo in _names)
            {
                _repos.TryGetValue(repo, out var entry);
                if (entry == null || entry.Due <= now || entry.Overview != overview)
                {
                    try { _repos[repo] = entry = await Refresh(repo, entry?.Overview == overview ? entry : null); }
                    catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.Conflict)
                    {
                        _repos.Remove(repo);
                        unreadable++;
                        if (next > now.AddMinutes(3)) next = now.AddMinutes(3);
                        continue;
                    }
                }
                runs.AddRange(entry.Runs);
                if (entry.Due < next) next = entry.Due;
            }

            var feed = Summarize(runs, unreadable, overview);
            var parents = wantJobs ? feed.Runs.Take(10).ToArray() : [];
            foreach (var key in _jobs.Keys.Except(parents.Select(r => r.Id)).ToArray()) _jobs.Remove(key);
            if (wantJobs)
            {
                var jobs = new List<Run>();
                int missed = 0;
                foreach (var run in parents)
                {
                    if (_jobs.TryGetValue(run.Id, out var saved) && saved.Parent == run)
                    {
                        jobs.AddRange(saved.Jobs);
                        continue;
                    }
                    _jobs.Remove(run.Id);
                    try
                    {
                        var items = new List<Run>();
                        for (int page = 1; ; page++)
                        {
                            using var result = await Read($"repos/{run.Repo}/actions/runs/{run.Id}/jobs?per_page=100&page={page}");
                            var batch = result.RootElement.GetProperty("jobs");
                            foreach (var job in batch.EnumerateArray()) items.Add(ParseJob(run, job));
                            if (batch.GetArrayLength() < 100) break;
                        }
                        jobs.AddRange(items);
                        if (!Active(run) && !items.Any(Active))
                            _jobs[run.Id] = (run, LatestJobs(items));
                    }
                    catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
                    {
                        missed++;
                    }
                }
                feed = feed with { Jobs = LatestJobs(jobs), UnreadableJobs = missed };
            }
            // Leave room in the shared GitHub API quota for other widgets.
            return (feed, next < now.AddSeconds(requests * 2) ? now.AddSeconds(requests * 2) : next);
        }

        private static Run[] LatestJobs(List<Run> jobs) =>
            jobs.OrderByDescending(j => j.Created).ThenByDescending(j => j.JobId).Take(10).ToArray();
    }

    internal static Feed Summarize(IEnumerable<Run> runs, int unreadable, bool includeOverview)
    {
        var sorted = runs.OrderByDescending(r => r.Created).ThenByDescending(r => r.Id).DistinctBy(r => r.Id).ToArray();
        var overview = includeOverview ? sorted.DistinctBy(r => (r.Repo, r.Workflow)) : [];
        return new("ok", sorted.Take(10).Union(overview).ToArray(), unreadable);
    }
}
