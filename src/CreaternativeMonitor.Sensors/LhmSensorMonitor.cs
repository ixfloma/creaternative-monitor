using System;
using System.Collections.Generic;
using System.Linq;
using CreaternativeMonitor.Core;
using LibreHardwareMonitor.Hardware;

namespace CreaternativeMonitor.Sensors;

public sealed class LhmSensorMonitor : ISensorMonitor
{
    private readonly Computer _computer;

    /// Identifier of the fan sensor to report as CPU fan RPM (null = none).
    public string? SelectedFanId { get; set; }

    public LhmSensorMonitor()
    {
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMotherboardEnabled = true,
        };
        _computer.Open();
    }

    public void Update()
    {
        foreach (var hw in _computer.Hardware)
        {
            hw.Update();
            foreach (var sub in hw.SubHardware)
                sub.Update();
        }
    }

    public SensorSnapshot Read()
    {
        var cpu = _computer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);
        var gpu = _computer.Hardware.FirstOrDefault(h =>
            h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel);

        return new SensorSnapshot(
            CpuPowerWatts: First(cpu, SensorType.Power, "Package", "CPU Package"),
            CpuTempCelsius: First(cpu, SensorType.Temperature, "Core (Tctl/Tdie)", "CPU Package", "Core Average"),
            CpuUsagePercent: First(cpu, SensorType.Load, "CPU Total"),
            CpuFrequencyMhz: Max(cpu, SensorType.Clock, "CPU Core"),
            CpuFanRpm: ReadSelectedFan(),
            GpuPowerWatts: First(gpu, SensorType.Power, "GPU Package", "GPU Power"),
            GpuTempCelsius: First(gpu, SensorType.Temperature, "GPU Core", "GPU Hot Spot"),
            GpuUsagePercent: First(gpu, SensorType.Load, "GPU Core"),
            GpuFrequencyMhz: First(gpu, SensorType.Clock, "GPU Core"));
    }

    /// All fan-speed sensors across the CPU, GPU, and motherboard (SuperIO).
    public IReadOnlyList<FanSensor> ListFans()
    {
        Update();
        var fans = new List<FanSensor>();
        foreach (var hw in _computer.Hardware)
        {
            CollectFans(hw, fans);
            foreach (var sub in hw.SubHardware)
                CollectFans(sub, fans);
        }
        return fans;
    }

    private static void CollectFans(IHardware hw, List<FanSensor> fans)
    {
        foreach (var s in hw.Sensors)
            if (s.SensorType == SensorType.Fan)
                fans.Add(new FanSensor($"{hw.Name} / {s.Name}", s.Identifier.ToString()));
    }

    /// Current RPM of the selected fan (0 if none selected or not found).
    private float ReadSelectedFan()
    {
        if (string.IsNullOrEmpty(SelectedFanId))
            return 0f;

        foreach (var hw in _computer.Hardware)
        {
            var v = FanValue(hw);
            if (v.HasValue) return v.Value;
            foreach (var sub in hw.SubHardware)
            {
                v = FanValue(sub);
                if (v.HasValue) return v.Value;
            }
        }
        return 0f;
    }

    private float? FanValue(IHardware hw)
    {
        foreach (var s in hw.Sensors)
            if (s.SensorType == SensorType.Fan && s.Identifier.ToString() == SelectedFanId && s.Value.HasValue)
                return s.Value.Value;
        return null;
    }

    /// First matching sensor value by type, preferring names in order; 0 if none.
    private static float First(IHardware? hw, SensorType type, params string[] names)
    {
        if (hw is null) return 0f;
        foreach (var name in names)
        {
            var s = hw.Sensors.FirstOrDefault(x => x.SensorType == type && x.Name == name);
            if (s?.Value is float v) return v;
        }
        // Fallback: any sensor of the requested type.
        var any = hw.Sensors.FirstOrDefault(x => x.SensorType == type);
        return any?.Value ?? 0f;
    }

    /// Highest value among sensors of the given type whose name starts with prefix.
    /// Falls back to the highest value among ANY sensor of that type (handles
    /// vendor naming differences, e.g. AMD core clocks not prefixed "CPU Core").
    private static float Max(IHardware? hw, SensorType type, string namePrefix)
    {
        if (hw is null) return 0f;
        var prefixed = hw.Sensors
            .Where(x => x.SensorType == type && x.Name.StartsWith(namePrefix) && x.Value.HasValue)
            .Select(x => x.Value!.Value)
            .ToList();
        if (prefixed.Count > 0) return prefixed.Max();
        var any = hw.Sensors
            .Where(x => x.SensorType == type && x.Value.HasValue)
            .Select(x => x.Value!.Value)
            .ToList();
        return any.Count > 0 ? any.Max() : 0f;
    }

    /// Diagnostic: returns a human-readable dump of all hardware + sensors.
    public string DumpSensors()
    {
        Update();
        var lines = new System.Text.StringBuilder();
        foreach (var hw in _computer.Hardware)
        {
            lines.AppendLine($"[{hw.HardwareType}] {hw.Name}");
            foreach (var s in hw.Sensors)
                lines.AppendLine($"    {s.SensorType,-12} | {s.Name,-22} | {s.Value}");
        }
        return lines.ToString();
    }

    public void Dispose() => _computer.Close();
}
