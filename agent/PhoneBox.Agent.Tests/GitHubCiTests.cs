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
            {"workflow_id":12,"id":34,"name":"Build","head_branch":null,"status":"in_progress",
             "conclusion":{{conclusion}},"created_at":"2025-01-01T00:00:00Z"}
            """);
        Assert.Equal(new GitHubCi.Run("org/app", 12, 34, "Build", "", expected, 1735689600000),
            GitHubCi.Parse("org/app", doc.RootElement));
        Assert.True(Lan.AllowedOverLan(new PathString("/api/github-ci")));
    }

    [Fact]
    public void KeepsQuietWorkflowsBeyondTheLatestHundredRuns()
    {
        var busy = Enumerable.Range(1, 101).Select(i => new GitHubCi.Run("org/app", 1, i, "Build", "main", "success", i));
        var quiet = new GitHubCi.Run("org/app", 2, 102, "Deploy", "main", "failure", 0);
        var feed = GitHubCi.Summarize(busy.Prepend(quiet), 1);
        Assert.Equal(101, feed.Runs.Length);
        Assert.Equal(101, feed.Runs[0].Id);
        Assert.Equal(quiet, feed.Runs[^1]);
        Assert.Equal(1, feed.Unreadable);
    }
}
