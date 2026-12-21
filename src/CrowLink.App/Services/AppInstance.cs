namespace CrowLink.Services;

// A session-local auto-reset event also retains a second launch during startup.
internal sealed class AppInstance : IDisposable
{
    private readonly EventWaitHandle _signal;
    private readonly RegisteredWaitHandle? _wait;
    public bool IsPrimary { get; }

    public AppInstance(Action activate, string name = @"Local\CrowScienceLab.CrowLink.Activate")
    {
        _signal = new EventWaitHandle(false, EventResetMode.AutoReset, name, out var primary);
        IsPrimary = primary;
        if (!primary)
        {
            _signal.Set();
            return;
        }
        _wait = ThreadPool.RegisterWaitForSingleObject(_signal, (_, _) => activate(), null, Timeout.Infinite, false);
    }

    public void Dispose()
    {
        _wait?.Unregister(null);
        _signal.Dispose();
    }
}
