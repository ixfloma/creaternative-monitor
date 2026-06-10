using System.IO;
using CreaternativeMonitor.Core;
using Xunit;

namespace CreaternativeMonitor.Core.Tests;

public class ConfigStoreTests
{
    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var cfg = ConfigStore.Load(path);
        Assert.Equal(Mode.Cpu, cfg.Mode);
        Assert.Equal(1000, cfg.UpdateMs);
        Assert.Equal(5000, cfg.SwitchIntervalMs);
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
        var original = new AppConfig
        {
            Mode = Mode.Gpu, UpdateMs = 1500, Fahrenheit = true,
            SwitchIntervalMs = 7000, FanId = "fan/1", Pid = 22,
        };
        try
        {
            ConfigStore.Save(original, path);
            var loaded = ConfigStore.Load(path);
            Assert.Equal(original, loaded);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Load_CorruptFile_ReturnsDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
        File.WriteAllText(path, "{ not valid json ");
        try
        {
            var cfg = ConfigStore.Load(path);
            Assert.Equal(new AppConfig(), cfg);
        }
        finally { File.Delete(path); }
    }

    // A tampered config.json must not be able to busy-loop the LocalSystem
    // service: UpdateMs drives Task.Delay between HID writes, SwitchIntervalMs
    // drives the mode-cycle dwell (<=0 would spin without ever awaiting).
    [Theory]
    [InlineData(0, 100)]
    [InlineData(-5, 100)]
    [InlineData(1, 100)]
    [InlineData(99999, 2000)]
    public void Load_OutOfRangeUpdateMs_IsClamped(int stored, int expected)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
        File.WriteAllText(path, $"{{ \"UpdateMs\": {stored} }}");
        try
        {
            Assert.Equal(expected, ConfigStore.Load(path).UpdateMs);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(0, 1000)]
    [InlineData(-1, 1000)]
    [InlineData(999999, 60000)]
    public void Load_OutOfRangeSwitchInterval_IsClamped(int stored, int expected)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
        File.WriteAllText(path, $"{{ \"SwitchIntervalMs\": {stored} }}");
        try
        {
            Assert.Equal(expected, ConfigStore.Load(path).SwitchIntervalMs);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Save_PersistsModeAsString()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
        try
        {
            ConfigStore.Save(new AppConfig { Mode = Mode.Auto }, path);
            Assert.Contains("\"Auto\"", File.ReadAllText(path));
        }
        finally { File.Delete(path); }
    }
}
