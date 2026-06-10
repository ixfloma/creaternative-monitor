using CreaternativeMonitor.Service;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = "CreaternativeMonitor");
builder.Services.AddHostedService<Worker>();
builder.Build().Run();
