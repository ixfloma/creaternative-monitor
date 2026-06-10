using System;
using CreaternativeMonitor.Core;
using Xunit;

namespace CreaternativeMonitor.Core.Tests;

public class FanSwitchingTests
{
    [Fact]
    public void ModeParser_ParsesCpu()
        => Assert.Equal(Mode.Cpu, ModeParser.Parse("cpu"));

    [Fact]
    public void ReportBuilder_CpuFan_PacksFanSpeed()
    {
        var snap = new SensorSnapshot(
            CpuPowerWatts: 65f, CpuTempCelsius: 45f, CpuUsagePercent: 50f,
            CpuFrequencyMhz: 3200f, CpuFanRpm: 1234f,
            GpuPowerWatts: 0f, GpuTempCelsius: 0f, GpuUsagePercent: 0f, GpuFrequencyMhz: 0f);

        var d = ReportBuilder.Build(Mode.CpuFan, snap, fahrenheit: false);

        Assert.Equal(3, d[6]);                               // cpu_fan mode byte
        Assert.Equal(new byte[] { 0x04, 0xD2 }, d[17..19]);  // 1234 = 0x04D2 BE
        Assert.Equal(0, d[15]);                              // freq NOT written in fan mode
        Assert.Equal(0, d[16]);
    }

    [Theory]
    [InlineData(Mode.CpuFrequency, Mode.CpuFan)]
    [InlineData(Mode.CpuFan, Mode.CpuFrequency)]
    [InlineData(Mode.Gpu, Mode.CpuFrequency)]
    public void MonitorLoop_NextCpuToggle_AlternatesFreqAndFan(Mode current, Mode expected)
        => Assert.Equal(expected, MonitorLoop.NextCpuToggle(current));

    [Fact]
    public void CliParser_ParsesFanAndSwitchInterval()
    {
        var r = CliParser.Parse(new[] { "--fan", "CPU Fan", "--switch-interval", "4000" });
        Assert.Equal("CPU Fan", r.Config.FanId);
        Assert.Equal(4000, r.Config.SwitchIntervalMs);
    }

    [Fact]
    public void CliParser_DefaultSwitchInterval()
        => Assert.Equal(5000, CliParser.Parse(Array.Empty<string>()).Config.SwitchIntervalMs);

    [Theory]
    [InlineData("499")]
    [InlineData("60001")]
    [InlineData("xyz")]
    public void CliParser_InvalidSwitchInterval_Throws(string value)
        => Assert.Throws<ArgumentException>(() => CliParser.Parse(new[] { "--switch-interval", value }));
}
