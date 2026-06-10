using System;
using System.Threading;
using System.Threading.Tasks;

namespace DeepCool.Core;

/// Orchestrates: read sensors -> build report -> write to device, on an interval.
/// In Auto mode it cycles cpu_freq <-> gpu every AutoIntervalMs (matches Rust).
public sealed class MonitorLoop
{
    public const int AutoIntervalMs = 5000;

    private readonly ISensorMonitor _sensors;
    private readonly IDisplayDevice _device;
    private readonly CliOptions _options;

    public MonitorLoop(ISensorMonitor sensors, IDisplayDevice device, CliOptions options)
    {
        _sensors = sensors;
        _device = device;
        _options = options;
    }

    /// Reads sensors once and writes a single report for the given mode.
    public byte[] WriteOnce(Mode mode)
    {
        _sensors.Update();
        var snapshot = _sensors.Read();
        var report = ReportBuilder.Build(mode, snapshot, _options.Fahrenheit);
        _device.Write(report);
        return report;
    }

    public static Mode NextAutoMode(Mode current) => current switch
    {
        Mode.CpuFrequency => Mode.Gpu,
        Mode.Gpu => Mode.CpuFrequency,
        _ => Mode.CpuFrequency,
    };

    /// Runs until cancelled. Caller catches OperationCanceledException.
    public async Task RunAsync(CancellationToken token)
    {
        _device.Open();

        var effectiveMode = _options.Mode == Mode.Default ? Mode.CpuFrequency : _options.Mode;

        if (effectiveMode == Mode.Auto)
        {
            var mode = Mode.CpuFrequency;
            while (!token.IsCancellationRequested)
            {
                var deadline = Environment.TickCount64 + AutoIntervalMs;
                while (Environment.TickCount64 < deadline && !token.IsCancellationRequested)
                {
                    WriteOnce(mode);
                    await Task.Delay(_options.UpdateMs, token).ConfigureAwait(false);
                }
                mode = NextAutoMode(mode);
            }
        }
        else
        {
            while (!token.IsCancellationRequested)
            {
                WriteOnce(effectiveMode);
                await Task.Delay(_options.UpdateMs, token).ConfigureAwait(false);
            }
        }
    }
}
