using System;
using System.ServiceProcess;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<WatchdogWorker>();
builder.Services.AddWindowsService(o => o.ServiceName = "FocusLockWatchdog");
builder.Build().Run();

sealed class WatchdogWorker : BackgroundService
{
    private const string Target = "FocusLock";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var sc = new ServiceController(Target);
                if (sc.Status is ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending)
                    sc.Start();
            }
            catch { /* service missing or access denied; retry next tick */ }

            try { await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
