namespace CreaternativeMonitor.Core;

public enum Mode
{
    Default,
    Auto,
    CpuFrequency,
    CpuFan,
    Gpu,
    Psu,
    Cpu,
}

public static class ModeParser
{
    /// Parses the CLI mode token. Returns null for unknown tokens.
    /// Tokens match the Rust implementation (devices/mod.rs Mode::get).
    public static Mode? Parse(string symbol) => symbol switch
    {
        "auto" => Mode.Auto,
        "cpu_freq" => Mode.CpuFrequency,
        "cpu_fan" => Mode.CpuFan,
        "cpu" => Mode.Cpu,
        "gpu" => Mode.Gpu,
        "psu" => Mode.Psu,
        _ => null,
    };
}
