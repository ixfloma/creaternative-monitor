namespace CreaternativeMonitor.Core;

/// A target the report is written to: the WPF mock now, the real cooler later.
public interface IDisplayDevice : IDisposable
{
    void Open();
    void Write(byte[] report);
}

/// A source of live system sensor data.
public interface ISensorMonitor : IDisposable
{
    /// Refresh underlying hardware readings.
    void Update();

    /// Snapshot the current readings.
    SensorSnapshot Read();
}
