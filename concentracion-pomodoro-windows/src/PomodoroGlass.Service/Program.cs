using PomodoroGlass.Core.IPC;
using PomodoroGlass.Service;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

builder.Services.AddWindowsService(options =>
{
    options.ServiceName = BlockerConstants.ServiceName;
});

builder.Services.AddHostedService<PipeServerWorker>();

IHost host = builder.Build();
host.Run();
