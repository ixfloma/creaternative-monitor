namespace CreaternativeMonitor.Core;

/// Persisted user settings (config.json). Shared by the App, the service, and CLI.
public sealed record AppConfig
{
    public Mode Mode { get; init; } = Mode.Cpu;
    public int UpdateMs { get; init; } = 1000;
    public bool Fahrenheit { get; init; }
    public int SwitchIntervalMs { get; init; } = 5000;
    public string? FanId { get; init; }
    public ushort Pid { get; init; }
}
