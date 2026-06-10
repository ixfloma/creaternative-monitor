using System.Collections.Generic;
using CreaternativeMonitor.Core;
using Xunit;

namespace CreaternativeMonitor.Core.Tests;

public class MonitorLoopTests
{
    private sealed class FakeSensors : ISensorMonitor
    {
        public int Updates;
        private readonly SensorSnapshot _snap;
        public FakeSensors(SensorSnapshot snap) => _snap = snap;
        public void Update() => Updates++;
        public SensorSnapshot Read() => _snap;
        public void Dispose() { }
    }

    private sealed class FakeDevice : IDisplayDevice
    {
        public readonly List<byte[]> Writes = new();
        public bool Opened;
        public void Open() => Opened = true;
        public void Write(byte[] report) => Writes.Add(report);
        public void Dispose() { }
    }

    [Fact]
    public void WriteOnce_ReadsSensorsAndWritesReport()
    {
        var snap = new SensorSnapshot(65f, 45f, 50f, 3200f, 0f, 0f, 0f, 0f, 0f);
        var sensors = new FakeSensors(snap);
        var device = new FakeDevice();
        var loop = new MonitorLoop(sensors, device, new AppConfig { Fahrenheit = false });

        var report = loop.WriteOnce(Mode.CpuFrequency);

        Assert.Equal(1, sensors.Updates);
        Assert.Single(device.Writes);
        Assert.Same(report, device.Writes[0]);
        Assert.Equal(2, report[6]);
        Assert.Equal(50, report[14]);
    }

    [Theory]
    [InlineData(Mode.CpuFrequency, Mode.CpuFan)]
    [InlineData(Mode.CpuFan, Mode.Gpu)]
    [InlineData(Mode.Gpu, Mode.CpuFrequency)]
    [InlineData(Mode.Psu, Mode.CpuFrequency)]
    public void NextAutoMode_CyclesFreqFanGpu(Mode current, Mode expected)
        => Assert.Equal(expected, MonitorLoop.NextAutoMode(current));

    [Theory]
    [InlineData(Mode.Default, Mode.Cpu)]
    [InlineData(Mode.Psu, Mode.Cpu)]
    [InlineData(Mode.Gpu, Mode.Gpu)]
    [InlineData(Mode.Auto, Mode.Auto)]
    [InlineData(Mode.Cpu, Mode.Cpu)]
    public void EffectiveMode_CoercesDefaultAndPsuToCpu(Mode configured, Mode expected)
        => Assert.Equal(expected, MonitorLoop.EffectiveMode(configured));
}
