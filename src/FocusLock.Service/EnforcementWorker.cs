using System;
using System.Threading;
using System.Threading.Tasks;
using FocusLock.Core.State;
using FocusLock.Core.Time;
using Microsoft.Extensions.Hosting;

namespace FocusLock.Service;

public sealed class EnforcementWorker : BackgroundService
{
    private readonly ServiceState _state;
    private readonly ProcessEnforcer _enforcer;
    private readonly PipeServer _pipe;
    private readonly IClock _clock;

    public EnforcementWorker()
    {
        _clock = new SystemClock();
        DataDirectorySecurity.EnsureLockedDown();
        var key = KeyProvider.GetOrCreate();
        var store = LockStoreMigrator.OpenWithOptionalLegacyMigration(
            Paths.StateFile,
            new StateSigner(key.Key),
            allowLegacyMigration: key.WasCreated,
            new StateSigner(Paths.LegacyDevSigningKey));
        _state = new ServiceState(store, _clock);
        _enforcer = new ProcessEnforcer();
        _pipe = new PipeServer(_state, _clock);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _ = Task.Run(() => _pipe.RunAsync(stoppingToken), stoppingToken);

        var watcher = _enforcer.StartWatching(() =>
        {
            var now = _state.CurrentEffectiveNow();
            var ev = _enforcer.EnforceOnce(_state.ActiveLocks, now);
            _state.EnqueueBlocks(ev);
        });

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var active = _state.Tick();
                var now = _state.CurrentEffectiveNow();
                var events = _enforcer.EnforceOnce(active, now);
                _state.EnqueueBlocks(events);
                RestartWatchdogIfStopped();
                try { await Task.Delay(TimeSpan.FromMilliseconds(750), stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }
        finally
        {
            watcher?.Stop();
            watcher?.Dispose();
        }
    }

    private static void RestartWatchdogIfStopped()
    {
        try
        {
            using var wd = new System.ServiceProcess.ServiceController("FocusLockWatchdog");
            if (wd.Status is System.ServiceProcess.ServiceControllerStatus.Stopped
                          or System.ServiceProcess.ServiceControllerStatus.StopPending)
                wd.Start();
        }
        catch { /* service missing or access denied; retry next tick */ }
    }
}
