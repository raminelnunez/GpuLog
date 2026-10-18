using GpuLog.Core;
using GpuLog.Service;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;

var handled = WindowsInstaller.Handle(args);
if (handled is int code)
    return code;

if (!WindowsServiceHelpers.IsWindowsService() && !args.Contains("--console"))
    return 0;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = GpuPaths.ServiceName);
builder.Logging.AddProvider(new RollingFileLoggerProvider(GpuPaths.LogPath));
builder.Services.AddHostedService<SamplerWorker>();
await builder.Build().RunAsync();
return 0;
