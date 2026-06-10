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

        // No args -> the configuration UI.
        if (e.Args.Length == 0)
        {
            new ConfigWindow().Show();
            return;
        }

        // With args -> foreground run (preview mock, or --real cooler).
        CliResult cli;
        try
        {
            cli = CliParser.Parse(e.Args);
        }
        catch (ArgumentException ex)
        {
            MessageBox.Show(ex.Message, "Invalid arguments", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        var sensors = new LhmSensorMonitor { SelectedFanId = cli.Config.FanId };
        _sensors = sensors;

        if (cli.UseRealDevice)
        {
            _device = new HidCoolerDevice(cli.Config.Pid);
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

        var loop = new MonitorLoop(_sensors, _device, cli.Config);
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
