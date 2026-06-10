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
