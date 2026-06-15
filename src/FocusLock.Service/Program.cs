using FocusLock.Service;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<EnforcementWorker>();
builder.Services.AddWindowsService(o => o.ServiceName = "FocusLock");
var host = builder.Build();
host.Run();
