using CreaternativeMonitor.Core;
using Xunit;

namespace CreaternativeMonitor.Core.Tests;

public class ReportBuilderTests
{
    private static SensorSnapshot Sample() => new(
        CpuPowerWatts: 65f, CpuTempCelsius: 45f, CpuUsagePercent: 50f,
        CpuFrequencyMhz: 3200f, CpuFanRpm: 0f,
        GpuPowerWatts: 120f, GpuTempCelsius: 60f, GpuUsagePercent: 80f,
        GpuFrequencyMhz: 1800f);

    [Fact]
    public void Build_HasReportIdAndFixedHeader()
    {
        var d = ReportBuilder.Build(Mode.CpuFrequency, Sample(), fahrenheit: false);
        Assert.Equal(64, d.Length);
        Assert.Equal(16, d[0]);
        Assert.Equal(new byte[] { 104, 1, 6, 35, 1 }, d[1..6]);
        Assert.Equal(22, d[41]); // termination
    }

    [Fact]
    public void Build_CpuFreq_PacksCpuFields()
    {
        var d = ReportBuilder.Build(Mode.CpuFrequency, Sample(), fahrenheit: false);
        Assert.Equal(2, d[6]);                                   // mode byte
        Assert.Equal(new byte[] { 0x00, 0x41 }, d[7..9]);        // power 65 BE
        Assert.Equal(0, d[9]);                                   // unit °C
        Assert.Equal(new byte[] { 0x42, 0x34, 0x00, 0x00 }, d[10..14]); // temp 45.0f BE
        Assert.Equal(50, d[14]);                                 // usage
        Assert.Equal(new byte[] { 0x0C, 0x80 }, d[15..17]);      // freq 3200 BE
    }

    [Fact]
    public void Build_Gpu_PacksGpuFields()
    {
        var d = ReportBuilder.Build(Mode.Gpu, Sample(), fahrenheit: false);
        Assert.Equal(4, d[6]);
        Assert.Equal(new byte[] { 0x00, 0x78 }, d[19..21]);      // power 120 BE
        Assert.Equal(new byte[] { 0x42, 0x70, 0x00, 0x00 }, d[21..25]); // temp 60.0f BE
        Assert.Equal(80, d[25]);                                 // usage
        Assert.Equal(new byte[] { 0x07, 0x08 }, d[26..28]);      // freq 1800 BE
    }

    [Fact]
    public void Build_Fahrenheit_ConvertsTempAndSetsUnit()
    {
        var d = ReportBuilder.Build(Mode.CpuFrequency, Sample(), fahrenheit: true);
        Assert.Equal(1, d[9]);
        // 45°C -> 113°F -> 113.0f = 0x42E20000
        Assert.Equal(new byte[] { 0x42, 0xE2, 0x00, 0x00 }, d[10..14]);
    }

    [Fact]
    public void Build_Checksum_IsSumOfD1ThroughD39Mod256()
    {
        var d = ReportBuilder.Build(Mode.CpuFrequency, Sample(), fahrenheit: false);
        int sum = 0;
        for (int i = 1; i <= 39; i++) sum += d[i];
        Assert.Equal((byte)(sum % 256), d[40]);
    }
}
