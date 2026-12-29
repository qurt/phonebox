using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net.Http;
using System.Security.Principal;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PhoneBox.Agent;

public static class ClashMonitor
{
    public record Group(string Name, string Now);
    public record Snapshot(bool Online, bool Tun, string Mode, Group[] Groups);

    static readonly Snapshot Offline = new(false, false, "", []);
    static readonly SemaphoreSlim Gate = new(1);
    static Snapshot cached = Offline;
    static long until;

    public static async Task<Snapshot> ReadAsync(CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) return Offline;
        await Gate.WaitAsync(ct);
        try
        {
            if (Environment.TickCount64 < until) return cached;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(2000);
            cached = await QueryAsync(timeout.Token);
            until = Environment.TickCount64 + 1500;
            return cached;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is IOException or UnauthorizedAccessException or HttpRequestException or
                JsonException or OperationCanceledException or InvalidOperationException or TimeoutException)
        {
            until = Environment.TickCount64 + 1500;
            return cached = Offline;
        }
        finally { Gate.Release(); }
    }

    static async Task<Snapshot> QueryAsync(CancellationToken ct)
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "io.github.clash-verge-rev.clash-verge-rev", "clash-verge.yaml");
        var yaml = await File.ReadAllTextAsync(path, ct);
        var match = Regex.Match(yaml, @"(?m)^external-controller-pipe: +[^\r\n]*?verge-mihomo-(?:production|sidecar-release)-([a-fA-F0-9]{64})");
        if (!match.Success) return Offline;

        // Only local, fixed Mihomo endpoints. Never forward a pipe name or the raw config to the panel.
        using var client = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false, AllowAutoRedirect = false,
            ConnectCallback = async (_, token) =>
            {
                foreach (var kind in new[] { "production", "sidecar-release" })
                {
                    var pipe = new NamedPipeClientStream(".", $"verge-mihomo-{kind}-{match.Groups[1].Value}",
                        PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
                    try { await pipe.ConnectAsync(250, token); return pipe; }
                    catch (TimeoutException) { pipe.Dispose(); }
                    catch (IOException) { pipe.Dispose(); }
                    catch { pipe.Dispose(); throw; }
                }
                throw new IOException("Mihomo unavailable");
            }
        }) { MaxResponseContentBufferSize = 16 << 20 };
        using var config = JsonDocument.Parse(await client.GetByteArrayAsync("http://localhost/configs", ct));
        using var proxies = JsonDocument.Parse(await client.GetByteArrayAsync("http://localhost/proxies", ct));
        return Parse(config.RootElement, proxies.RootElement);
    }

    public static Snapshot Parse(JsonElement config, JsonElement data)
    {
        if (!config.TryGetProperty("mode", out var mode) || string.IsNullOrEmpty(mode.GetString()) ||
            !data.TryGetProperty("proxies", out var proxies)) return Offline;
        var tun = config.TryGetProperty("tun", out var t) && t.ValueKind == JsonValueKind.Object &&
            t.TryGetProperty("enable", out var enabled) && enabled.ValueKind == JsonValueKind.True;
        var groups = proxies.EnumerateObject()
            .Where(p => p.Value.TryGetProperty("type", out var type) &&
                string.Equals(type.GetString(), "Selector", StringComparison.OrdinalIgnoreCase) &&
                p.Value.TryGetProperty("all", out var all) && all.GetArrayLength() > 0)
            .Select(p => new Group(p.Name, p.Value.TryGetProperty("now", out var now) ? now.GetString() ?? "" : ""))
            .OrderBy(g => g.Name, StringComparer.Ordinal).ToArray();
        return new(true, tun, mode.GetString()!.ToLowerInvariant(), groups);
    }
}
