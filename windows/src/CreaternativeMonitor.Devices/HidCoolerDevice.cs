using System;
using System.Linq;
using CreaternativeMonitor.Core;
using HidSharp;

namespace CreaternativeMonitor.Devices;

public sealed class HidCoolerDevice : IDisplayDevice
{
    private const int VendorId = 13875;                 // DeepCool default VID
    private static readonly int[] SupportedPids = { 19, 22, 27 }; // CH170/CH270/CH690

    private readonly ushort _pidFilter;
    private HidStream? _stream;

    public HidCoolerDevice(ushort pidFilter = 0) => _pidFilter = pidFilter;

    public void Open()
    {
        HidDevice? device = DeviceList.Local
            .GetHidDevices(VendorId)
            .FirstOrDefault(d => _pidFilter != 0
                ? d.ProductID == _pidFilter
                : SupportedPids.Contains(d.ProductID));

        if (device is null)
            throw new InvalidOperationException("No supported cooler found");

        if (!device.TryOpen(out _stream))
            throw new InvalidOperationException(
                "Failed to open the cooler. Try running as administrator.");
    }

    public void Write(byte[] report)
    {
        if (_stream is null)
            throw new InvalidOperationException("Device not open");
        _stream.Write(report);
    }

    public void Dispose() => _stream?.Dispose();
}
