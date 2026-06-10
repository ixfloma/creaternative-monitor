namespace CreaternativeMonitor.Core;

/// Raw sensor values as read from hardware (floats, unrounded, always °C).
/// ReportBuilder is responsible for rounding and °C→°F conversion.
public readonly record struct SensorSnapshot(
    float CpuPowerWatts,
    float CpuTempCelsius,
    float CpuUsagePercent,
    float CpuFrequencyMhz,
    float CpuFanRpm,
    float GpuPowerWatts,
    float GpuTempCelsius,
    float GpuUsagePercent,
    float GpuFrequencyMhz);
