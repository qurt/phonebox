using System.Text.Json.Serialization;

namespace PhoneBox.Agent;

/// <summary>Settings › Display › Kiosk › "Follow the computer lock, sleep and resume" (Windows).</summary>
public sealed class WindowsSessionConfig
{
    /// <summary>
    /// Off by default. Windows lock shows the night screen. Only suspend sends the sleep key.
    /// </summary>
    [JsonConverter(typeof(OptInBoolJsonConverter))]
    public bool Follow { get; set; }
}

/// <summary>What happened to the Windows session or to the computer's power.</summary>
internal enum SessionSignal { Lock, Unlock, Suspend, Resume }

/// <summary>Where the signals come from: Windows' own events in the Windows build, nothing anywhere else (and in tests, a fake).</summary>
internal interface ISessionEventSource : IDisposable
{
    event Action<SessionSignal>? Signal;
}

/// <summary>The phone the user chose in "Phone to use" (over adb), as far as the session follower may touch it.</summary>
internal interface IChosenPhones
{
    string[] Targets { get; }
    Task SleepAsync(IReadOnlyCollection<string> targets, CancellationToken ct);

    /// <summary>
    /// Wakes these phones where they are connected and still the chosen one: wake key, step over a swipe-only lock screen,
    /// panel in front. Returns the ids that need no further try (woken, or no phone is chosen any more); a phone that is not
    /// connected right now (a USB phone is often still re-enumerating after a resume) or did not answer stays pending.
    /// </summary>
    Task<string[]> WakeAsync(IReadOnlyCollection<string> serials, CancellationToken ct);
}

/// <summary>
/// Lock controls the panel's night screen. Only suspend puts the chosen phone to sleep. Keep the target
/// even if USB disappears before adb answers. A locked session defers the wake until unlock.
/// </summary>
internal sealed class WindowsSessionPolicy(Func<bool> enabled, Func<bool> ending, IChosenPhones phones, ILogger log)
{
    private readonly object _state = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<string> _pending = [];
    private bool _locked, _suspended, _resuming;
    private int _home;
    private int _retrying;

    /// <summary>How long a resume waits for a lock that Windows raises right after it, before waking the phone.</summary>
    public TimeSpan ResumeSettle { get; init; } = TimeSpan.FromSeconds(2);
    /// <summary>How long the suspend's sleep key may take: Windows goes to sleep without waiting for the agent.</summary>
    public TimeSpan SuspendBudget { get; init; } = TimeSpan.FromSeconds(2);
    /// <summary>
    /// When a wake did not reach every phone (a USB phone still re-enumerating after a resume, an adb call that failed), it is
    /// tried again after each of these waits, while the session stays unlocked and awake; the next unlock or resume tries
    /// again too, as does a later reconnect.
    /// </summary>
    public TimeSpan[] RetryDelays { get; init; } = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30)];

    public (bool Locked, bool Sleeping, int Home) Panel
    {
        get
        {
            if (!enabled()) return default;
            lock (_state) return (_locked, _suspended || (_locked && _pending.Count > 0), _home);
        }
    }
    public string[] Pending { get { lock (_state) return [.. _pending]; } }

    private bool Active => enabled() && !ending();

    public async Task HandleAsync(SessionSignal signal, CancellationToken ct = default)
    {
        // the state moves on at once; the phone calls below follow it, one at a time, and each one asks again what is
        // wanted by then: a sleep that was queued must not run after the unlock that came behind it
        lock (_state)
        {
            switch (signal)
            {
                case SessionSignal.Lock: _locked = true; break;
                case SessionSignal.Unlock:
                    if (_locked && !_suspended && Active) _home++;
                    _locked = false;
                    break;
                case SessionSignal.Suspend: _suspended = true; break;
                case SessionSignal.Resume:
                    if (_suspended && !_locked && Active) _home++;
                    _suspended = false;
                    _resuming = true;
                    break;
            }
        }
        try
        {
            if (signal == SessionSignal.Resume)
            {
                if (ResumeSettle > TimeSpan.Zero) await Task.Delay(ResumeSettle, ct);
                lock (_state) _resuming = false;
            }
            if (!Active) return;
            await _gate.WaitAsync(ct);
            try
            {
                if (!Active) return;
                switch (signal)
                {
                    case SessionSignal.Suspend when Suspended():
                        await SleepAsync(ct);
                        break;
                    case SessionSignal.Unlock or SessionSignal.Resume when Awake():
                        await WakePendingAsync(ct);
                        break;
                }
            }
            finally { _gate.Release(); }
        }
        catch (OperationCanceledException) { }  // the session is ending, or the follower stops: nothing more to do
    }

    // The usual open-on-connect path must not light the phone before Windows finishes resuming.
    public async Task<bool> PhoneConnectedAsync(string serial, CancellationToken ct = default)
    {
        if (!Active) return false;
        lock (_state) if (!_pending.Contains(serial)) return false;
        await _gate.WaitAsync(ct);
        try
        {
            if (Active && Awake()) await WakePendingAsync(ct);
            return true;
        }
        finally { _gate.Release(); }
    }

    private bool Suspended() { lock (_state) return _suspended; }
    private bool Awake() { lock (_state) return !_locked && !_suspended && !_resuming; }

    private async Task SleepAsync(CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(SuspendBudget);
        try
        {
            var targets = phones.Targets;
            if (targets.Length == 0) return;
            lock (_state) _pending.UnionWith(targets);
            await phones.SleepAsync(targets, limit.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            log.LogInformation("The phone did not take the sleep key in time; the computer goes to sleep without it");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Could not put the phone to sleep before computer suspend");
        }
    }

    private async Task WakePendingAsync(CancellationToken ct)
    {
        await TryWakeAsync(ct);
        if (Pending.Length > 0) StartRetries(ct);
    }

    private async Task TryWakeAsync(CancellationToken ct)
    {
        var pending = Pending;
        if (pending.Length == 0) return;
        try
        {
            var done = await phones.WakeAsync(pending, ct);
            lock (_state) foreach (var s in done) _pending.Remove(s);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Could not wake the phone after the computer's unlock");
        }
    }

    /// <summary>Tries the phones that are still pending again, a few times and then no more (the next signal starts over).</summary>
    private void StartRetries(CancellationToken ct)
    {
        if (RetryDelays.Length == 0 || Interlocked.CompareExchange(ref _retrying, 1, 0) != 0) return;
        _ = Task.Run(async () =>
        {
            try
            {
                foreach (var delay in RetryDelays)
                {
                    await Task.Delay(delay, ct);
                    await _gate.WaitAsync(ct);
                    try
                    {
                        if (!Active || !Awake() || Pending.Length == 0) return;
                        await TryWakeAsync(ct);
                        if (Pending.Length == 0) return;
                    }
                    finally { _gate.Release(); }
                }
            }
            catch (OperationCanceledException) { }
            finally { Interlocked.Exchange(ref _retrying, 0); }
        }, CancellationToken.None);
    }
}

/// <summary>The session follower's state for the rest of the agent: the panel's state frame and the adb rounds read it.</summary>
internal static class WindowsSessionState
{
    private static volatile WindowsSessionPolicy? _active;
    internal static WindowsSessionPolicy? Active { get => _active; set => _active = value; }

    /// <summary>True while the option is on and the Windows session is locked (always false elsewhere).</summary>
    public static bool Locked => _active?.Panel.Locked == true;
}

/// <summary>Runs <see cref="WindowsSessionPolicy"/> on the signals of <see cref="ISessionEventSource"/> for as long as the agent runs.</summary>
internal sealed class WindowsSessionFollower : IDisposable
{
    private readonly ISessionEventSource _source;
    private readonly WindowsSessionPolicy _policy;
    private readonly CancellationTokenSource _stop = new();

    public WindowsSessionFollower(ISessionEventSource source, WindowsSessionPolicy policy)
    {
        _source = source;
        _policy = policy;
        WindowsSessionState.Active = policy;
        _source.Signal += OnSignal;
    }

    private void OnSignal(SessionSignal signal)
    {
        var task = _policy.HandleAsync(signal, _stop.Token);
        // Windows does not wait for the agent when it goes to sleep: the sleep key gets a moment, then the handler returns
        if (signal == SessionSignal.Suspend) task.Wait(_policy.SuspendBudget + TimeSpan.FromMilliseconds(500));
    }

    public void Dispose()
    {
        _source.Signal -= OnSignal;
        if (ReferenceEquals(WindowsSessionState.Active, _policy)) WindowsSessionState.Active = null;
        try { _stop.Cancel(); } catch (ObjectDisposedException) { }
        _source.Dispose();
    }
}

#if WINDOWS
/// <summary>Windows' own session and power events (lock and unlock, suspend and resume).</summary>
internal sealed class WindowsSessionEvents : ISessionEventSource
{
    public event Action<SessionSignal>? Signal;

    public WindowsSessionEvents()
    {
        Microsoft.Win32.SystemEvents.SessionSwitch += OnSwitch;
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnPower;
    }

    // only the lock screen: a console or remote connect does not mean that the person has signed in again
    private void OnSwitch(object? sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        switch (e.Reason)
        {
            case Microsoft.Win32.SessionSwitchReason.SessionLock: Signal?.Invoke(SessionSignal.Lock); break;
            case Microsoft.Win32.SessionSwitchReason.SessionUnlock: Signal?.Invoke(SessionSignal.Unlock); break;
        }
    }

    private void OnPower(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        switch (e.Mode)
        {
            case Microsoft.Win32.PowerModes.Suspend: Signal?.Invoke(SessionSignal.Suspend); break;
            case Microsoft.Win32.PowerModes.Resume: Signal?.Invoke(SessionSignal.Resume); break;
        }
    }

    public void Dispose()
    {
        Microsoft.Win32.SystemEvents.SessionSwitch -= OnSwitch;
        Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPower;
    }
}
#endif
