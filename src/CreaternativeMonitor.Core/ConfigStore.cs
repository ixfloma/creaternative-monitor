using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CreaternativeMonitor.Core;

/// Loads/saves AppConfig as JSON. Fault-tolerant: missing or corrupt file -> defaults.
public static class ConfigStore
{
    public static string ConfigPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "CreaternativeMonitor", "config.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AppConfig Load() => Load(ConfigPath);

    public static AppConfig Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new AppConfig();
            var cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), Options) ?? new AppConfig();
            return Clamp(cfg);
        }
        catch
        {
            return new AppConfig();
        }
    }

    /// The service runs as LocalSystem off this file, and the file lives in a
    /// directory ordinary users may be able to write to — never trust intervals
    /// that would make MonitorLoop spin without awaiting.
    private static AppConfig Clamp(AppConfig cfg) => cfg with
    {
        UpdateMs = Math.Clamp(cfg.UpdateMs, 100, 2000),
        SwitchIntervalMs = Math.Clamp(cfg.SwitchIntervalMs, 1000, 60000),
    };

    public static void Save(AppConfig config) => Save(config, ConfigPath);

    public static void Save(AppConfig config, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(config, Options));
    }
}
