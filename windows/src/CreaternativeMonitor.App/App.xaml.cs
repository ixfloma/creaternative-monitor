using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CreaternativeMonitor.Core;
using CreaternativeMonitor.Devices;
using CreaternativeMonitor.Sensors;

namespace CreaternativeMonitor.App;

public partial class App : Application
{
    private readonly CancellationTokenSource _cts = new();
    private ISensorMonitor? _sensors;
    private IDisplayDevice? _device;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // We show a setup dialog before the main window, so don't let the app exit
        // when transient windows close — shut down explicitly instead.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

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

        var sensors = new LhmSensorMonitor();
        _sensors = sensors;

        // Pick the CPU fan + switch interval. --fan skips the prompt; otherwise
        // ask via a small startup dialog.
        int switchMs = options.SwitchIntervalMs;
        if (options.Fan is not null)
        {
            sensors.SelectedFanId = sensors.ListFans()
                .FirstOrDefault(f => f.Label.Contains(options.Fan, StringComparison.OrdinalIgnoreCase))
                .Id;
        }
        else
        {
            var dialog = new FanConfigWindow(sensors.ListFans(), options.SwitchIntervalMs);
            if (dialog.ShowDialog() != true)
            {
                Shutdown();
                return;
            }
            sensors.SelectedFanId = dialog.SelectedFan?.Id;
            switchMs = dialog.SwitchIntervalMs;
        }

        var runOptions = new CliOptions
        {
            Mode = options.Mode,
            UpdateMs = options.UpdateMs,
            Fahrenheit = options.Fahrenheit,
            Pid = options.Pid,
            UseRealDevice = options.UseRealDevice,
            Fan = options.Fan,
            SwitchIntervalMs = switchMs,
        };

        if (runOptions.UseRealDevice)
        {
            _device = new HidCoolerDevice(runOptions.Pid);
        }
        else
        {
            var mock = new MockDevice();
            var window = new LcdWindow();
            mock.ReportReceived += window.Render;
            window.Closed += (_, _) => Shutdown();
            window.Show();
            _device = mock;
        }

        var loop = new MonitorLoop(_sensors, _device, runOptions);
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
