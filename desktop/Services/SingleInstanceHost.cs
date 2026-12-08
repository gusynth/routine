namespace RoutineDesktop.Services;

/// <summary>
/// Garante instância única via Mutex nomeado e escuta sinais do sistema/instalador
/// via EventWaitHandle usando ThreadPool.RegisterWaitForSingleObject (0% CPU em repouso).
/// </summary>
public sealed class SingleInstanceHost : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _openEvent;
    private readonly EventWaitHandle _phoneEvent;
    private readonly EventWaitHandle _stopEvent;
    private readonly List<RegisteredWaitHandle> _waits = [];

    public bool IsPrimary { get; }
    public event Action? OpenRequested;
    public event Action? PhoneOnlyRequested;
    public event Action? StopRequested;

    public SingleInstanceHost(string projectId)
    {
        _mutex = new Mutex(true, $@"Local\RoutineLauncher-{projectId}", out var createdNew);
        IsPrimary = createdNew;
        _openEvent = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\RoutineOpen-{projectId}");
        _phoneEvent = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\RoutinePhone-{projectId}");
        _stopEvent = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\RoutineStop-{projectId}");

        if (IsPrimary)
        {
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(_openEvent, (_, _) => OpenRequested?.Invoke(), null, -1, false));
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(_phoneEvent, (_, _) => PhoneOnlyRequested?.Invoke(), null, -1, false));
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(_stopEvent, (_, _) => StopRequested?.Invoke(), null, -1, false));
        }
    }

    public void SignalExistingOpen() => _openEvent.Set();

    public void Dispose()
    {
        foreach (var w in _waits) w.Unregister(null);
        _openEvent.Dispose();
        _phoneEvent.Dispose();
        _stopEvent.Dispose();
        if (IsPrimary)
        {
            try { _mutex.ReleaseMutex(); } catch { }
        }
        _mutex.Dispose();
    }
}
