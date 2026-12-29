using System.Text.Json;
using Microsoft.AspNetCore.Http;
using PhoneBox.Agent;
using Xunit;

public class GitHubCiTests
{
    [Theory]
    [InlineData("null", "in_progress")]
    [InlineData("\"failure\"", "failure")]
    public void ReadsConclusionOrLiveState(string conclusion, string expected)
    {
        using var doc = JsonDocument.Parse($$"""
            {"run_number":7,"workflow_id":12,"id":34,"name":"Build","head_branch":null,"status":"in_progress",
             "conclusion":{{conclusion}},"created_at":"2025-01-01T00:00:00Z"}
            """);
        Assert.Equal(new GitHubCi.Run("org/app", 12, 34, "Build", "", expected, 1735689600000, 7),
            GitHubCi.Parse("org/app", doc.RootElement));
        Assert.True(Lan.AllowedOverLan(new PathString("/api/github-ci")));
    }

    [Fact]
    public void QueuedJobKeepsParentLinkAndNumber()
    {
        var run = new GitHubCi.Run("org/app", 1, 23, "Build", "main", "in_progress", 123, 7);
        using var doc = JsonDocument.Parse("""{"id":42,"name":"android","status":"queued","conclusion":null,"started_at":null}""");
        Assert.Equal(run with { JobId = 42, Name = "android", State = "queued" }, GitHubCi.ParseJob(run, doc.RootElement));
    }

    [Fact]
    public void KeepsQuietWorkflowsBeyondTheLatestTenRuns()
    {
        var busy = Enumerable.Range(1, 101).Select(i => new GitHubCi.Run("org/app", 1, i, "Build", "main", "success", i, i));
        var quiet = new GitHubCi.Run("org/app", 2, 102, "Deploy", "main", "failure", 0, 1);
        var feed = GitHubCi.Summarize(busy.Prepend(quiet), 1, true);
        Assert.Equal(11, feed.Runs.Length);
        Assert.Equal(10, GitHubCi.Summarize(busy.Prepend(quiet), 0, false).Runs.Length);
        Assert.Equal(101, feed.Runs[0].Id);
        Assert.Equal(quiet, feed.Runs[^1]);
        Assert.Equal(1, feed.Unreadable);
    }
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(respond(request));
    }

    [Theory]
    [InlineData(false, 201)]
    [InlineData(true, 211)]
    public async Task HourOfIdlePollingReusesCompletedJobsAndRepoList(bool jobs, int expected)
    {
        var now = DateTimeOffset.UnixEpoch;
        int calls = 0, conditional = 0, attempt = 1;
        using var http = new HttpClient(new Handler(req =>
        {
            calls++;
            var path = req.RequestUri!.AbsolutePath;
            if (path == "/user/repos")
                return Json(Enumerable.Range(1, 10).Select(i => new { full_name = $"org/r{i}" }));
            int id = int.Parse(path.Split('/')[3][1..]);
            if (path.EndsWith("/jobs"))
                return Json(new { jobs = new[] { new { id = id * 100 + attempt, name = "test", conclusion = "success", created_at = now } } });
            Assert.EndsWith("/runs", path);
            if (req.Headers.IfNoneMatch.Any())
            {
                conditional++;
                if (attempt == 1 || id != 10) return new(System.Net.HttpStatusCode.NotModified);
            }
            var response = Json(new { workflow_runs = new[] { new { id, workflow_id = id, name = "Build", head_branch = "main",
                run_number = 1, run_attempt = attempt, conclusion = "success", created_at = now } } });
            response.Headers.ETag = new("\"runs\"");
            return response;
        })) { BaseAddress = new("https://api.github.com/") };
        var cache = new GitHubCi.Cache();
        for (int i = 0; i < 20; i++)
        {
            var (feed, next) = await cache.Poll(http, now, false, jobs, default);
            Assert.Equal(10, feed.Runs.Length);
            Assert.Equal(jobs ? 10 : 0, feed.Jobs?.Length ?? 0);
            Assert.Equal(now.AddMinutes(3), next);
            now = next;
        }
        Assert.Equal(expected, calls);
        Assert.Equal(190, conditional);
        attempt++;
        var (updated, _) = await cache.Poll(http, now, false, jobs, default);
        Assert.Equal(expected + 11 + (jobs ? 1 : 0), calls);
        if (jobs) Assert.Equal(1002, updated.Jobs![0].JobId);
    }

    [Fact]
    public async Task FastPollOnlyRefreshesActiveRepo()
    {
        int calls = 0;
        var now = DateTimeOffset.UnixEpoch;
        using var http = new HttpClient(new Handler(req =>
        {
            calls++;
            var path = req.RequestUri!.AbsolutePath;
            if (path == "/user/repos") return Json(new[] { new { full_name = "org/a" }, new { full_name = "org/b" } });
            if (path.Contains("org/b")) return Json(new { workflow_runs = Array.Empty<object>() });
            return Json(new { workflow_runs = new[] { new { id = 1, workflow_id = 1, name = "CI", head_branch = "main",
                run_number = 1, status = "in_progress", conclusion = calls == 4 ? "success" : null, created_at = now } } });
        })) { BaseAddress = new("https://api.github.com/") };
        var cache = new GitHubCi.Cache();
        var (_, next) = await cache.Poll(http, now, true, false, default);
        Assert.Equal(now.AddSeconds(30), next);
        var (feed, later) = await cache.Poll(http, next, true, false, default);
        Assert.Equal(4, calls);
        Assert.Equal("success", Assert.Single(feed.Runs).State);
        Assert.Equal(now.AddMinutes(3), later);
    }

    [Fact]
    public async Task BusyOverviewSkipsCatalogAndQuietRunsUntilRediscovery()
    {
        int calls = 0;
        var now = DateTimeOffset.UnixEpoch;
        object Run(int id) => new { id, workflow_id = id > 100 ? 2 : 1, name = "Build", head_branch = "main",
            run_number = id, conclusion = "success", created_at = now.AddSeconds(-id) };
        using var http = new HttpClient(new Handler(req =>
        {
            calls++;
            var path = req.RequestUri!.AbsolutePath;
            if (path == "/user/repos") return Json(new[] { new { full_name = "org/app" } });
            if (path.EndsWith("/workflows")) return Json(new { workflows = new[] { new { id = 1 }, new { id = 2 } } });
            if (path.EndsWith("/workflows/2/runs")) return Json(new { workflow_runs = new[] { Run(101) } });
            if (req.Headers.IfNoneMatch.Any()) return new(System.Net.HttpStatusCode.NotModified);
            var response = Json(new { workflow_runs = Enumerable.Range(1, 100).Select(Run) });
            response.Headers.ETag = new("\"busy\"");
            return response;
        })) { BaseAddress = new("https://api.github.com/") };
        var cache = new GitHubCi.Cache();
        await cache.Poll(http, now, true, false, default);
        Assert.Equal(4, calls);
        var (feed, _) = await cache.Poll(http, now.AddMinutes(3), true, false, default);
        Assert.Equal(5, calls);
        Assert.Equal(101, feed.Runs[^1].Id);
        await cache.Poll(http, now.AddHours(1), true, false, default);
        Assert.Equal(9, calls);
    }

    [Fact]
    public async Task OnlyLiveBuildRefreshesJobsThenStopsAfterFinalResult()
    {
        var now = DateTimeOffset.UnixEpoch;
        var paths = new List<string>();
        var done = false;
        using var http = new HttpClient(new Handler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            paths.Add(path);
            if (path == "/user/repos") return Json(new[] { new { full_name = "org/a" }, new { full_name = "org/b" } });
            int id = path.Contains("/org/a/") ? 1 : 2;
            var conclusion = id == 2 || done ? "success" : null;
            if (path.EndsWith("/jobs"))
                return Json(new { jobs = new[] { new { id, name = "test", conclusion, status = "in_progress", created_at = now } } });
            return Json(new { workflow_runs = new[] { new { id, workflow_id = id, name = "CI", head_branch = "main",
                run_number = 1, status = "in_progress", conclusion, created_at = now } } });
        })) { BaseAddress = new("https://api.github.com/") };
        var cache = new GitHubCi.Cache();
        await cache.Poll(http, now, false, true, default);
        paths.Clear();
        done = true;
        var (feed, _) = await cache.Poll(http, now.AddSeconds(30), false, true, default);
        Assert.Equal(["/repos/org/a/actions/runs", "/repos/org/a/actions/runs/1/jobs"], paths);
        Assert.All(feed.Jobs!, j => Assert.Equal("success", j.State));
        paths.Clear();
        await cache.Poll(http, now.AddMinutes(3), false, true, default);
        Assert.Equal("/repos/org/b/actions/runs", Assert.Single(paths));
        paths.Clear();
        await cache.Poll(http, now.AddSeconds(210), false, true, default);
        Assert.Equal("/repos/org/a/actions/runs", Assert.Single(paths));
    }

    private static HttpResponseMessage Json(object body) => new() { Content = new StringContent(JsonSerializer.Serialize(body)) };
}
