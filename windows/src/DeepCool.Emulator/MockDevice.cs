using System;
using DeepCool.Core;

namespace DeepCool.Emulator;

/// IDisplayDevice that decodes each report and raises an event for the UI.
public sealed class MockDevice : IDisplayDevice
{
    public event Action<DecodedReport>? ReportReceived;

    public void Open() { }

    public void Write(byte[] report)
    {
        var decoded = ReportDecoder.Decode(report);
        ReportReceived?.Invoke(decoded);
    }

    public void Dispose() { }
}
