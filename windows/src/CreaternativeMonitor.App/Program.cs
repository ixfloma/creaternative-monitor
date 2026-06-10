using System;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CreaternativeMonitor.App;

/// Single-exe entry point: `--service` runs the headless feeding worker (what
/// the Windows service executes); anything else starts the WPF app.
public static class Program
{
    public const string ServiceArg = "--service";

    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Contains(ServiceArg))
        {
            var builder = Host.CreateApplicationBuilder(args);
            builder.Services.AddWindowsService(o => o.ServiceName = ServiceManager.ServiceName);
            builder.Services.AddHostedService<ServiceWorker>();
            builder.Build().Run();
            return;
        }

        // App.xaml has no StartupUri and empty resources, so WPF generates no
        // InitializeComponent for it; OnStartup does all the wiring.
        new App().Run();
    }
}
