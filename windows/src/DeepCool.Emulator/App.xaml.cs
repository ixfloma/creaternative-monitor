using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using DeepCool.Core;
using DeepCool.Devices;
using DeepCool.Sensors;

namespace DeepCool.Emulator;

public partial class App : Application
{
    private readonly CancellationTokenSource _cts = new();
    private ISensorMonitor? _sensors;
    private IDisplayDevice? _device;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Ensure the PawnIO kernel driver is installed (bundled, silent, first run
        // only) so CPU MSR sensors are readable. Safe no-op if already present.
        System.Diagnostics.Debug.WriteLine($"[PawnIO] {PawnIoBootstrap.EnsureInstalled()}");

        // Diagnostic mode: dump sensors and exit.
        if (Array.IndexOf(e.Args, "--list-sensors") >= 0)
        {
            using var probe = new LhmSensorMonitor();
            MessageBox.Show(probe.DumpSensors(), "LHM Sensors");
            Shutdown();
            return;
        }

        CliOptions options;
        try
        {
            options = CliParser.Parse(e.Args);
        }
        catch (ArgumentException ex)
        {
            MessageBox.Show(ex.Message, "Invalid arguments", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        _sensors = new LhmSensorMonitor();

        if (options.UseRealDevice)
        {
            _device = new HidCoolerDevice(options.Pid);
        }
        else
        {
            var mock = new MockDevice();
            var window = new LcdWindow();
            mock.ReportReceived += window.Render;
            window.Show();
            _device = mock;
        }

        var loop = new MonitorLoop(_sensors, _device, options);
        _ = RunLoopAsync(loop, _cts.Token);
    }

    private static async Task RunLoopAsync(MonitorLoop loop, CancellationToken token)
    {
        try
        {
            await loop.RunAsync(token);
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Monitor error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _cts.Cancel();
        _device?.Dispose();
        _sensors?.Dispose();
        base.OnExit(e);
    }
}
