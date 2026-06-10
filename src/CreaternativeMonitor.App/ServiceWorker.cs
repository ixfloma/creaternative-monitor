using System;
using System.Threading;
using System.Threading.Tasks;
using CreaternativeMonitor.Core;
using CreaternativeMonitor.Devices;
using CreaternativeMonitor.Sensors;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CreaternativeMonitor.App;

/// Reads AppConfig and feeds the real cooler, waiting + retrying forever until a
/// device is present. Runs when the exe is launched with --service.
public sealed class ServiceWorker : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);
    private readonly ILogger<ServiceWorker> _logger;

    public ServiceWorker(ILogger<ServiceWorker> logger) => _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var config = ConfigStore.Load();
        using var sensors = new LhmSensorMonitor { SelectedFanId = config.FanId };
        _logger.LogInformation("Creaternative Monitor service started (mode {Mode}).", config.Mode);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var device = new HidCoolerDevice(config.Pid);
                var loop = new MonitorLoop(sensors, device, config);
                _logger.LogInformation("Cooler connected; feeding started.");
                await loop.RunAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("No cooler or device error: {Message}. Retrying in {Seconds}s.",
                    ex.Message, RetryDelay.TotalSeconds);
                try { await Task.Delay(RetryDelay, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }

        _logger.LogInformation("Creaternative Monitor service stopping.");
    }
}
