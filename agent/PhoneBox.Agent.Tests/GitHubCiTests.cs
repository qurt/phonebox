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
}
