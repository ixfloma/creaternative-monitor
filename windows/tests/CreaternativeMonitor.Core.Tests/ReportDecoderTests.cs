using CreaternativeMonitor.Core;
using Xunit;

namespace CreaternativeMonitor.Core.Tests;

public class ReportDecoderTests
{
    [Fact]
    public void Decode_RoundTripsCpuFreqReport()
    {
        var snap = new SensorSnapshot(65f, 45f, 50f, 3200f, 0f, 0f, 0f, 0f, 0f);
        var report = ReportBuilder.Build(Mode.CpuFrequency, snap, fahrenheit: false);

        var d = ReportDecoder.Decode(report);

        Assert.Equal(Mode.CpuFrequency, d.Mode);
        Assert.False(d.Fahrenheit);
        Assert.Equal(65, d.CpuPower);
        Assert.Equal(45f, d.CpuTemp);
        Assert.Equal(50, d.CpuUsage);
        Assert.Equal(3200, d.CpuFrequency);
        Assert.True(d.ChecksumValid);
    }

    [Fact]
    public void Decode_DetectsCorruptedChecksum()
    {
        var snap = new SensorSnapshot(65f, 45f, 50f, 3200f, 0f, 0f, 0f, 0f, 0f);
        var report = ReportBuilder.Build(Mode.CpuFrequency, snap, fahrenheit: false);
        report[14] ^= 0xFF; // mutate a payload byte, checksum no longer matches

        var d = ReportDecoder.Decode(report);

        Assert.False(d.ChecksumValid);
    }
}
