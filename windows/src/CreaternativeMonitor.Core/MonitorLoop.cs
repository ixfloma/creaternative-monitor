using System;
using System.Threading;
using System.Threading.Tasks;

namespace CreaternativeMonitor.Core;

/// Orchestrates: read sensors -> build report -> write to device, on an interval.
/// In Auto mode it cycles cpu_freq -> cpu_fan -> gpu every AutoIntervalMs.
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

    /// Auto rotation: CPU(freq) -> CPU(fan) -> GPU -> repeat.
    public static Mode NextAutoMode(Mode current) => current switch
    {
        Mode.CpuFrequency => Mode.CpuFan,
        Mode.CpuFan => Mode.Gpu,
        Mode.Gpu => Mode.CpuFrequency,
        _ => Mode.CpuFrequency,
    };

    /// Toggles the CPU screen's bottom field between frequency and fan speed.
    public static Mode NextCpuToggle(Mode current) => current switch
    {
        Mode.CpuFrequency => Mode.CpuFan,
        Mode.CpuFan => Mode.CpuFrequency,
        _ => Mode.CpuFrequency,
    };

    /// Runs until cancelled. Caller catches OperationCanceledException.
    public async Task RunAsync(CancellationToken token)
    {
        _device.Open();

        // Default mirrors the real device: the CPU screen whose bottom field
        // alternates frequency <-> fan speed.
        var effectiveMode = _options.Mode == Mode.Default ? Mode.Cpu : _options.Mode;

        switch (effectiveMode)
        {
            case Mode.Auto:
                await CycleAsync(Mode.CpuFrequency, NextAutoMode, AutoIntervalMs, token).ConfigureAwait(false);
                break;

            case Mode.Cpu:
                await CycleAsync(Mode.CpuFrequency, NextCpuToggle, _options.SwitchIntervalMs, token).ConfigureAwait(false);
                break;

            default:
                while (!token.IsCancellationRequested)
                {
                    WriteOnce(effectiveMode);
                    await Task.Delay(_options.UpdateMs, token).ConfigureAwait(false);
                }
                break;
        }
    }

    /// Shows a screen for dwellMs (refreshing every UpdateMs), then advances to
    /// the next screen via next(), repeating until cancelled.
    private async Task CycleAsync(Mode start, Func<Mode, Mode> next, int dwellMs, CancellationToken token)
    {
        var mode = start;
        while (!token.IsCancellationRequested)
        {
            var deadline = Environment.TickCount64 + dwellMs;
            while (Environment.TickCount64 < deadline && !token.IsCancellationRequested)
            {
                WriteOnce(mode);
                await Task.Delay(_options.UpdateMs, token).ConfigureAwait(false);
            }
            mode = next(mode);
        }
    }
}
