using System;
using System.Threading;
using System.Threading.Tasks;

namespace CreaternativeMonitor.Core;

/// Orchestrates: read sensors -> build report -> write to device, on an interval.
/// cpu = freq<->fan switch; auto = cpu_freq -> cpu_fan -> gpu.
public sealed class MonitorLoop
{
    public const int AutoIntervalMs = 5000;

    private readonly ISensorMonitor _sensors;
    private readonly IDisplayDevice _device;
    private readonly AppConfig _config;

    public MonitorLoop(ISensorMonitor sensors, IDisplayDevice device, AppConfig config)
    {
        _sensors = sensors;
        _device = device;
        _config = config;
    }

    /// Reads sensors once and writes a single report for the given mode.
    public byte[] WriteOnce(Mode mode)
    {
        _sensors.Update();
        var snapshot = _sensors.Read();
        var report = ReportBuilder.Build(mode, snapshot, _config.Fahrenheit);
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

    /// Resolves the runnable mode: Default and the unsupported Psu both fall back
    /// to the cpu freq<->fan screen.
    public static Mode EffectiveMode(Mode configured) => configured switch
    {
        Mode.Default => Mode.Cpu,
        Mode.Psu => Mode.Cpu,
        var m => m,
    };

    /// Runs until cancelled. Caller catches OperationCanceledException.
    public async Task RunAsync(CancellationToken token)
    {
        _device.Open();

        switch (EffectiveMode(_config.Mode))
        {
            case Mode.Auto:
                await CycleAsync(Mode.CpuFrequency, NextAutoMode, _config.SwitchIntervalMs, token).ConfigureAwait(false);
                break;

            case Mode.Cpu:
                await CycleAsync(Mode.CpuFrequency, NextCpuToggle, _config.SwitchIntervalMs, token).ConfigureAwait(false);
                break;

            case var fixedMode:
                while (!token.IsCancellationRequested)
                {
                    WriteOnce(fixedMode);
                    await Task.Delay(_config.UpdateMs, token).ConfigureAwait(false);
                }
                break;
        }
    }

    private async Task CycleAsync(Mode start, Func<Mode, Mode> next, int dwellMs, CancellationToken token)
    {
        var mode = start;
        while (!token.IsCancellationRequested)
        {
            var deadline = Environment.TickCount64 + dwellMs;
            while (Environment.TickCount64 < deadline && !token.IsCancellationRequested)
            {
                WriteOnce(mode);
                await Task.Delay(_config.UpdateMs, token).ConfigureAwait(false);
            }
            mode = next(mode);
        }
    }
}
