# Creaternative Monitor — Configurator + Background Service Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a no-args config UI and a headless Windows service so the cooler is fed at boot, with the UI installing/updating/removing the service and a foreground mock Preview.

**Architecture:** Introduce a persisted `AppConfig` + `ConfigStore` in Core and refactor `MonitorLoop`/`CliParser` onto it. A new `CreaternativeMonitor.Service` worker reads the config and feeds the real cooler with wait-and-retry. The `CreaternativeMonitor.App` gains a `ConfigWindow` (Preview / Apply / Remove) and a `ServiceManager` (sc.exe + ServiceController) that replaces the current fan-only startup dialog.

**Tech Stack:** .NET 10, C#, WPF; `Microsoft.Extensions.Hosting.WindowsServices`; `System.ServiceProcess.ServiceController`; `System.Text.Json`; xUnit.

---

## Spec reference

`docs/superpowers/specs/2026-06-10-creaternative-service-configurator-design.md`

## Conventions

- Branch: `windows-port-ch-gen2` (already checked out). .NET SDK 10 only (`net10.0` / `net10.0-windows`).
- All `dotnet` commands run from `C:\Personal\Experimental\deepcool-digital-linux\windows`.
- Solution: `CreaternativeMonitor.slnx`. Core tests project: `tests/CreaternativeMonitor.Core.Tests`.
- Every commit message ends with the trailer:
  `Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>`
- Build check: `dotnet build CreaternativeMonitor.slnx -v quiet --nologo` → 0 errors.
- Test check: `dotnet test tests/CreaternativeMonitor.Core.Tests/CreaternativeMonitor.Core.Tests.csproj -v quiet --nologo`.

## File structure (this plan)

```
windows/src/CreaternativeMonitor.Core/
  AppConfig.cs                 NEW  persisted settings record
  ConfigStore.cs               NEW  JSON load/save at %ProgramData%
  Mode.cs                      (unchanged)
  MonitorLoop.cs               MODIFY  take AppConfig; EffectiveMode(); Psu->Cpu
  CliOptions.cs                REPLACE -> CliResult + AppConfig-based CliParser
windows/src/CreaternativeMonitor.Service/   NEW project
  CreaternativeMonitor.Service.csproj
  Program.cs
  Worker.cs
windows/src/CreaternativeMonitor.App/
  ServiceManager.cs            NEW  sc.exe + ServiceController wrapper
  ConfigWindow.xaml(.cs)       NEW  no-args config UI
  App.xaml.cs                  MODIFY  no-args -> ConfigWindow; AppConfig types
  FanConfigWindow.xaml(.cs)    DELETE (superseded by ConfigWindow)
windows/tests/CreaternativeMonitor.Core.Tests/
  ConfigStoreTests.cs          NEW
  MonitorLoopTests.cs          MODIFY  AppConfig + EffectiveMode
  CliParserTests.cs            MODIFY  CliResult/AppConfig
  FanSwitchingTests.cs         MODIFY  CliResult/AppConfig, default 5000
```

---

### Task 1: AppConfig record (Core)

**Files:**
- Create: `windows/src/CreaternativeMonitor.Core/AppConfig.cs`

(No test — pure declaration consumed by tested code in later tasks. Additive, solution stays green.)

- [ ] **Step 1: Create AppConfig**

`windows/src/CreaternativeMonitor.Core/AppConfig.cs`:
```csharp
namespace CreaternativeMonitor.Core;

/// Persisted user settings (config.json). Shared by the App, the service, and CLI.
public sealed record AppConfig
{
    public Mode Mode { get; init; } = Mode.Cpu;
    public int UpdateMs { get; init; } = 1000;
    public bool Fahrenheit { get; init; }
    public int SwitchIntervalMs { get; init; } = 5000;
    public string? FanId { get; init; }
    public ushort Pid { get; init; }
}
```

- [ ] **Step 2: Build**

Run: `dotnet build src/CreaternativeMonitor.Core -v quiet --nologo`
Expected: Build succeeded, 0 errors.

- [ ] **Step 3: Commit**

```powershell
git add windows/src/CreaternativeMonitor.Core/AppConfig.cs
git commit -m "feat(core): AppConfig persisted settings record"
```

---

### Task 2: ConfigStore (Core) + tests

**Files:**
- Create: `windows/src/CreaternativeMonitor.Core/ConfigStore.cs`
- Test: `windows/tests/CreaternativeMonitor.Core.Tests/ConfigStoreTests.cs`

- [ ] **Step 1: Write the failing test**

`windows/tests/CreaternativeMonitor.Core.Tests/ConfigStoreTests.cs`:
```csharp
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
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/CreaternativeMonitor.Core.Tests -v quiet --nologo`
Expected: FAIL — `ConfigStore` does not exist.

- [ ] **Step 3: Write minimal implementation**

`windows/src/CreaternativeMonitor.Core/ConfigStore.cs`:
```csharp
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
            return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), Options) ?? new AppConfig();
        }
        catch
        {
            return new AppConfig();
        }
    }

    public static void Save(AppConfig config) => Save(config, ConfigPath);

    public static void Save(AppConfig config, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(config, Options));
    }
}
```

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test tests/CreaternativeMonitor.Core.Tests -v quiet --nologo`
Expected: PASS (all green, 39 prior + 4 new = 43).

- [ ] **Step 5: Commit**

```powershell
git add windows/src/CreaternativeMonitor.Core/ConfigStore.cs windows/tests/CreaternativeMonitor.Core.Tests/ConfigStoreTests.cs
git commit -m "feat(core): ConfigStore JSON load/save with defaults"
```

---

### Task 3: Refactor MonitorLoop + CliParser onto AppConfig (Core + App + tests)

This is an atomic refactor: `CliOptions` is replaced, `MonitorLoop` takes `AppConfig`, and the App + tests are updated together so the whole solution compiles.

**Files:**
- Modify: `windows/src/CreaternativeMonitor.Core/MonitorLoop.cs`
- Replace: `windows/src/CreaternativeMonitor.Core/CliOptions.cs`
- Modify: `windows/src/CreaternativeMonitor.App/App.xaml.cs`
- Modify: `windows/tests/CreaternativeMonitor.Core.Tests/MonitorLoopTests.cs`
- Modify: `windows/tests/CreaternativeMonitor.Core.Tests/CliParserTests.cs`
- Modify: `windows/tests/CreaternativeMonitor.Core.Tests/FanSwitchingTests.cs`

- [ ] **Step 1: Update MonitorLoop tests (red)**

Replace the body of `windows/tests/CreaternativeMonitor.Core.Tests/MonitorLoopTests.cs` with:
```csharp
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
```

- [ ] **Step 2: Run to verify it fails**

Run: `dotnet test tests/CreaternativeMonitor.Core.Tests -v quiet --nologo`
Expected: FAIL — `AppConfig` ctor for MonitorLoop not accepted yet / `EffectiveMode` missing.

- [ ] **Step 3: Refactor MonitorLoop**

Replace `windows/src/CreaternativeMonitor.Core/MonitorLoop.cs` with:
```csharp
using System;
using System.Threading;
using System.Threading.Tasks;

namespace CreaternativeMonitor.Core;

/// Orchestrates: read sensors -> build report -> write to device, on an interval.
/// cpu = freq<->fan switch; auto = cpu_freq -> cpu_fan -> gpu.
public sealed class MonitorLoop
{
    public const int AutoIntervalMs = 5000;

    private readonly ISensorMonitor _sensors;
    private readonly IDisplayDevice _device;
    private readonly AppConfig _config;

    public MonitorLoop(ISensorMonitor sensors, IDisplayDevice device, AppConfig config)
    {
        _sensors = sensors;
        _device = device;
        _config = config;
    }

    /// Reads sensors once and writes a single report for the given mode.
    public byte[] WriteOnce(Mode mode)
    {
        _sensors.Update();
        var snapshot = _sensors.Read();
        var report = ReportBuilder.Build(mode, snapshot, _config.Fahrenheit);
        _device.Write(report);
        return report;
    }

    /// Auto rotation: CPU(freq) -> CPU(fan) -> GPU -> repeat.
    public static Mode NextAutoMode(Mode current) => current switch
    {
        Mode.CpuFrequency => Mode.CpuFan,
        Mode.CpuFan => Mode.Gpu,
        Mode.Gpu => Mode.CpuFrequency,
        _ => Mode.CpuFrequency,
    };

    /// Toggles the CPU screen's bottom field between frequency and fan speed.
    public static Mode NextCpuToggle(Mode current) => current switch
    {
        Mode.CpuFrequency => Mode.CpuFan,
        Mode.CpuFan => Mode.CpuFrequency,
        _ => Mode.CpuFrequency,
    };

    /// Resolves the runnable mode: Default and the unsupported Psu both fall back
    /// to the cpu freq<->fan screen.
    public static Mode EffectiveMode(Mode configured) => configured switch
    {
        Mode.Default => Mode.Cpu,
        Mode.Psu => Mode.Cpu,
        var m => m,
    };

    /// Runs until cancelled. Caller catches OperationCanceledException.
    public async Task RunAsync(CancellationToken token)
    {
        _device.Open();

        switch (EffectiveMode(_config.Mode))
        {
            case Mode.Auto:
                await CycleAsync(Mode.CpuFrequency, NextAutoMode, _config.SwitchIntervalMs, token).ConfigureAwait(false);
                break;

            case Mode.Cpu:
                await CycleAsync(Mode.CpuFrequency, NextCpuToggle, _config.SwitchIntervalMs, token).ConfigureAwait(false);
                break;

            case var fixedMode:
                while (!token.IsCancellationRequested)
                {
                    WriteOnce(fixedMode);
                    await Task.Delay(_config.UpdateMs, token).ConfigureAwait(false);
                }
                break;
        }
    }

    private async Task CycleAsync(Mode start, Func<Mode, Mode> next, int dwellMs, CancellationToken token)
    {
        var mode = start;
        while (!token.IsCancellationRequested)
        {
            var deadline = Environment.TickCount64 + dwellMs;
            while (Environment.TickCount64 < deadline && !token.IsCancellationRequested)
            {
                WriteOnce(mode);
                await Task.Delay(_config.UpdateMs, token).ConfigureAwait(false);
            }
            mode = next(mode);
        }
    }
}
```
Note: `auto` now uses `_config.SwitchIntervalMs` (was the fixed `AutoIntervalMs`); the const is kept for reference. The `case var fixedMode:` arm handles CpuFrequency/CpuFan/Gpu.

- [ ] **Step 4: Replace CliOptions.cs with CliResult + AppConfig-based parser**

Replace `windows/src/CreaternativeMonitor.Core/CliOptions.cs` with:
```csharp
using System;

namespace CreaternativeMonitor.Core;

/// Result of parsing CLI args: the persisted settings plus the runtime-only
/// choice of driving the real cooler (not persisted).
public sealed record CliResult(AppConfig Config, bool UseRealDevice);

/// Parses the CH-gen2 CLI flags into an AppConfig (+ --real).
public static class CliParser
{
    public static CliResult Parse(string[] args)
    {
        var cfg = new AppConfig();
        bool real = false;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "-m":
                case "--mode":
                    Require(args, i);
                    var mode = ModeParser.Parse(args[++i])
                               ?? throw new ArgumentException("Invalid display mode");
                    cfg = cfg with { Mode = mode };
                    break;

                case "-u":
                case "--update":
                    Require(args, i);
                    if (!int.TryParse(args[++i], out var update) || update < 100 || update > 2000)
                        throw new ArgumentException("Update interval must be between 100 and 2000");
                    cfg = cfg with { UpdateMs = update };
                    break;

                case "--switch-interval":
                    Require(args, i);
                    if (!int.TryParse(args[++i], out var sw) || sw < 500 || sw > 60000)
                        throw new ArgumentException("Switch interval must be between 500 and 60000");
                    cfg = cfg with { SwitchIntervalMs = sw };
                    break;

                case "-f":
                case "--fahrenheit":
                    cfg = cfg with { Fahrenheit = true };
                    break;

                case "--pid":
                    Require(args, i);
                    if (!ushort.TryParse(args[++i], out var pid) || pid == 0)
                        throw new ArgumentException("Invalid PID");
                    cfg = cfg with { Pid = pid };
                    break;

                case "--fan":
                    Require(args, i);
                    cfg = cfg with { FanId = args[++i] };
                    break;

                case "--real":
                    real = true;
                    break;

                default:
                    throw new ArgumentException($"Invalid option {args[i]}");
            }
        }

        return new CliResult(cfg, real);
    }

    private static void Require(string[] args, int i)
    {
        if (i + 1 >= args.Length)
            throw new ArgumentException($"{args[i]} requires a value");
    }
}
```

- [ ] **Step 5: Update App.xaml.cs to the new types (keep current behavior)**

In `windows/src/CreaternativeMonitor.App/App.xaml.cs`, replace the block from `CliOptions options;` down to the `var loop = new MonitorLoop(...)` line with:
```csharp
        CliResult cli;
        try
        {
            cli = CliParser.Parse(e.Args);
        }
        catch (ArgumentException ex)
        {
            MessageBox.Show(ex.Message, "Invalid arguments", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        var sensors = new LhmSensorMonitor();
        _sensors = sensors;

        int switchMs = cli.Config.SwitchIntervalMs;
        string? fanId = cli.Config.FanId;
        if (fanId is null)
        {
            var dialog = new FanConfigWindow(sensors.ListFans(), cli.Config.SwitchIntervalMs);
            if (dialog.ShowDialog() != true)
            {
                Shutdown();
                return;
            }
            fanId = dialog.SelectedFan?.Id;
            switchMs = dialog.SwitchIntervalMs;
        }
        sensors.SelectedFanId = fanId;

        var runConfig = cli.Config with { SwitchIntervalMs = switchMs, FanId = fanId };

        if (cli.UseRealDevice)
        {
            _device = new HidCoolerDevice(runConfig.Pid);
        }
        else
        {
            var mock = new MockDevice();
            var window = new LcdWindow();
            mock.ReportReceived += window.Render;
            window.Closed += (_, _) => Shutdown();
            window.Show();
            _device = mock;
        }

        var loop = new MonitorLoop(_sensors, _device, runConfig);
        _ = RunLoopAsync(loop, _cts.Token);
```
(This keeps the existing fan-dialog startup behavior compiling against the new types; Task 6 replaces it with `ConfigWindow`.)

- [ ] **Step 6: Update CliParserTests**

Replace `windows/tests/CreaternativeMonitor.Core.Tests/CliParserTests.cs` with:
```csharp
using System;
using CreaternativeMonitor.Core;
using Xunit;

namespace CreaternativeMonitor.Core.Tests;

public class CliParserTests
{
    [Fact]
    public void Parse_Defaults()
    {
        var r = CliParser.Parse(Array.Empty<string>());
        Assert.Equal(Mode.Cpu, r.Config.Mode);
        Assert.Equal(1000, r.Config.UpdateMs);
        Assert.False(r.Config.Fahrenheit);
        Assert.Equal(0, r.Config.Pid);
        Assert.False(r.UseRealDevice);
    }

    [Fact]
    public void Parse_AllFlags()
    {
        var r = CliParser.Parse(new[] { "--mode", "gpu", "-u", "500", "-f", "--pid", "19", "--real" });
        Assert.Equal(Mode.Gpu, r.Config.Mode);
        Assert.Equal(500, r.Config.UpdateMs);
        Assert.True(r.Config.Fahrenheit);
        Assert.Equal((ushort)19, r.Config.Pid);
        Assert.True(r.UseRealDevice);
    }

    [Theory]
    [InlineData("99")]
    [InlineData("2001")]
    [InlineData("abc")]
    public void Parse_InvalidUpdate_Throws(string value)
        => Assert.Throws<ArgumentException>(() => CliParser.Parse(new[] { "--update", value }));

    [Fact]
    public void Parse_InvalidMode_Throws()
        => Assert.Throws<ArgumentException>(() => CliParser.Parse(new[] { "--mode", "bogus" }));

    [Fact]
    public void Parse_UnknownOption_Throws()
        => Assert.Throws<ArgumentException>(() => CliParser.Parse(new[] { "--wat" }));
}
```

- [ ] **Step 7: Update FanSwitchingTests**

In `windows/tests/CreaternativeMonitor.Core.Tests/FanSwitchingTests.cs`, replace the three `CliParser_*` test methods with:
```csharp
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
```
(The `ModeParser_ParsesCpu`, `ReportBuilder_CpuFan_PacksFanSpeed`, and `MonitorLoop_NextCpuToggle_*` tests in this file are unchanged.)

- [ ] **Step 8: Build + test**

Run: `dotnet build CreaternativeMonitor.slnx -v quiet --nologo` → 0 errors.
Run: `dotnet test tests/CreaternativeMonitor.Core.Tests -v quiet --nologo` → all pass.
Expected: green (43 + 1 new EffectiveMode theory rows).

- [ ] **Step 9: Commit**

```powershell
git add windows/src/CreaternativeMonitor.Core windows/src/CreaternativeMonitor.App/App.xaml.cs windows/tests/CreaternativeMonitor.Core.Tests
git commit -m "refactor(core): MonitorLoop/CliParser onto AppConfig + EffectiveMode"
```

---

### Task 4: CreaternativeMonitor.Service worker project

**Files:**
- Create: `windows/src/CreaternativeMonitor.Service/CreaternativeMonitor.Service.csproj`
- Create: `windows/src/CreaternativeMonitor.Service/Program.cs`
- Create: `windows/src/CreaternativeMonitor.Service/Worker.cs`
- Modify: `windows/CreaternativeMonitor.slnx` (add project)

(No unit tests — worker is integration/hardware; verified manually in Task 7.)

- [ ] **Step 1: Create the project**

Run from `windows/`:
```powershell
dotnet new worker -n CreaternativeMonitor.Service -o src/CreaternativeMonitor.Service -f net10.0
Remove-Item src/CreaternativeMonitor.Service/Worker.cs -ErrorAction SilentlyContinue
```

- [ ] **Step 2: Set the csproj contents**

Overwrite `windows/src/CreaternativeMonitor.Service/CreaternativeMonitor.Service.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk.Worker">

  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0-windows</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\CreaternativeMonitor.Core\CreaternativeMonitor.Core.csproj" />
    <ProjectReference Include="..\CreaternativeMonitor.Sensors\CreaternativeMonitor.Sensors.csproj" />
    <ProjectReference Include="..\CreaternativeMonitor.Devices\CreaternativeMonitor.Devices.csproj" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.Extensions.Hosting" Version="9.0.0" />
    <PackageReference Include="Microsoft.Extensions.Hosting.WindowsServices" Version="9.0.0" />
  </ItemGroup>

</Project>
```
(If the `worker` template already added a `Microsoft.Extensions.Hosting` reference, keep a single copy. Use the latest 9.x/10.x available from restore if 9.0.0 is unavailable.)

- [ ] **Step 3: Program.cs**

`windows/src/CreaternativeMonitor.Service/Program.cs`:
```csharp
using CreaternativeMonitor.Service;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = "CreaternativeMonitor");
builder.Services.AddHostedService<Worker>();
builder.Build().Run();
```

- [ ] **Step 4: Worker.cs**

`windows/src/CreaternativeMonitor.Service/Worker.cs`:
```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using CreaternativeMonitor.Core;
using CreaternativeMonitor.Devices;
using CreaternativeMonitor.Sensors;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CreaternativeMonitor.Service;

/// Reads AppConfig and feeds the real cooler, waiting + retrying forever until a
/// device is present. Relies on PawnIO being installed (the App installs it).
public sealed class Worker : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);
    private readonly ILogger<Worker> _logger;

    public Worker(ILogger<Worker> logger) => _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var config = ConfigStore.Load();
        using var sensors = new LhmSensorMonitor { SelectedFanId = config.FanId };
        _logger.LogInformation("Creaternative Monitor service started (mode {Mode}).", config.Mode);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var device = new HidCoolerDevice(config.Pid);
                var loop = new MonitorLoop(sensors, device, config);
                _logger.LogInformation("Cooler connected; feeding started.");
                await loop.RunAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("No cooler or device error: {Message}. Retrying in {Seconds}s.",
                    ex.Message, RetryDelay.TotalSeconds);
                try { await Task.Delay(RetryDelay, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }

        _logger.LogInformation("Creaternative Monitor service stopping.");
    }
}
```

- [ ] **Step 5: Add to solution + build**

Run from `windows/`:
```powershell
dotnet sln CreaternativeMonitor.slnx add src/CreaternativeMonitor.Service/CreaternativeMonitor.Service.csproj
dotnet build src/CreaternativeMonitor.Service -v quiet --nologo
```
Expected: Build succeeded, 0 errors.

- [ ] **Step 6: Commit**

```powershell
git add windows/src/CreaternativeMonitor.Service windows/CreaternativeMonitor.slnx
git commit -m "feat(service): headless worker feeds cooler with wait-and-retry"
```

---

### Task 5: ServiceManager (App)

**Files:**
- Create: `windows/src/CreaternativeMonitor.App/ServiceManager.cs`
- Modify: `windows/src/CreaternativeMonitor.App/CreaternativeMonitor.App.csproj` (add package)

(No unit tests — needs the Windows SCM + admin; verified manually in Task 7.)

- [ ] **Step 1: Add the ServiceController package**

Run from `windows/`:
```powershell
dotnet add src/CreaternativeMonitor.App package System.ServiceProcess.ServiceController
```

- [ ] **Step 2: Create ServiceManager**

`windows/src/CreaternativeMonitor.App/ServiceManager.cs`:
```csharp
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ServiceProcess;

namespace CreaternativeMonitor.App;

/// Installs/updates/removes and queries the CreaternativeMonitor Windows service.
/// The host process must be elevated (the app's manifest requires admin).
public static class ServiceManager
{
    public const string ServiceName = "CreaternativeMonitor";
    public const string DisplayName = "Creaternative Monitor";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    public static string Status()
    {
        try
        {
            using var sc = new ServiceController(ServiceName);
            return sc.Status switch
            {
                ServiceControllerStatus.Running => "Running",
                ServiceControllerStatus.Stopped => "Stopped",
                var s => s.ToString(),
            };
        }
        catch (InvalidOperationException)
        {
            return "Not installed";
        }
    }

    public static bool IsInstalled()
        => ServiceController.GetServices().Any(s => s.ServiceName == ServiceName);

    /// Locates CreaternativeMonitor.Service.exe next to the app (published) or in
    /// the sibling project's build output (dev).
    public static string ResolveServiceExe()
    {
        var local = Path.Combine(AppContext.BaseDirectory, "CreaternativeMonitor.Service.exe");
        if (File.Exists(local)) return local;

        var baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        var net = Path.GetFileName(baseDir);                                  // net10.0-windows
        var cfg = Path.GetFileName(Path.GetDirectoryName(baseDir)!);          // Debug | Release
        var srcRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", ".."));  // ...\src
        var dev = Path.Combine(srcRoot, "CreaternativeMonitor.Service", "bin", cfg, net,
            "CreaternativeMonitor.Service.exe");
        if (File.Exists(dev)) return dev;

        throw new FileNotFoundException(
            "CreaternativeMonitor.Service.exe not found. Build the service project first.\n" +
            $"Looked in:\n{local}\n{dev}");
    }

    public static void InstallOrUpdate()
    {
        var exe = ResolveServiceExe();
        if (!IsInstalled())
        {
            RunSc($"create {ServiceName} binPath= \"{exe}\" start= auto obj= LocalSystem DisplayName= \"{DisplayName}\"");
            RunSc($"description {ServiceName} \"Feeds live sensor data to the cooler display.\"");
        }
        else
        {
            RunSc($"config {ServiceName} binPath= \"{exe}\" start= auto obj= LocalSystem");
        }
        Restart();
    }

    public static void Remove()
    {
        if (!IsInstalled()) return;
        TryStop();
        RunSc($"delete {ServiceName}");
    }

    public static void Restart()
    {
        TryStop();
        using var sc = new ServiceController(ServiceName);
        sc.Start();
        sc.WaitForStatus(ServiceControllerStatus.Running, Wait);
    }

    private static void TryStop()
    {
        try
        {
            using var sc = new ServiceController(ServiceName);
            if (sc.Status != ServiceControllerStatus.Stopped)
            {
                sc.Stop();
                sc.WaitForStatus(ServiceControllerStatus.Stopped, Wait);
            }
        }
        catch (InvalidOperationException)
        {
            // not installed — nothing to stop
        }
    }

    private static void RunSc(string args)
    {
        var psi = new ProcessStartInfo("sc.exe", args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEnd();
        var stderr = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0)
            throw new InvalidOperationException($"sc.exe failed (exit {p.ExitCode}): {stderr}{stdout}");
    }
}
```

- [ ] **Step 3: Build**

Run: `dotnet build src/CreaternativeMonitor.App -v quiet --nologo`
Expected: Build succeeded, 0 errors.

- [ ] **Step 4: Commit**

```powershell
git add windows/src/CreaternativeMonitor.App/ServiceManager.cs windows/src/CreaternativeMonitor.App/CreaternativeMonitor.App.csproj
git commit -m "feat(app): ServiceManager (sc.exe + ServiceController)"
```

---

### Task 6: ConfigWindow + rewire App no-args flow

**Files:**
- Create: `windows/src/CreaternativeMonitor.App/ConfigWindow.xaml`
- Create: `windows/src/CreaternativeMonitor.App/ConfigWindow.xaml.cs`
- Modify: `windows/src/CreaternativeMonitor.App/App.xaml.cs`
- Delete: `windows/src/CreaternativeMonitor.App/FanConfigWindow.xaml`, `FanConfigWindow.xaml.cs`

(UI — verified manually in Task 7. `dotnet build` is the automated gate.)

- [ ] **Step 1: ConfigWindow XAML**

`windows/src/CreaternativeMonitor.App/ConfigWindow.xaml`:
```xml
<Window x:Class="CreaternativeMonitor.App.ConfigWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Creaternative Monitor" Height="360" Width="420"
        WindowStartupLocation="CenterScreen" ResizeMode="NoResize" Background="#101418">
    <Grid Margin="16">
        <Grid.ColumnDefinitions>
            <ColumnDefinition Width="Auto"/>
            <ColumnDefinition Width="*"/>
        </Grid.ColumnDefinitions>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <TextBlock Grid.Row="0" Grid.Column="0" Foreground="#E8F0F0" FontFamily="Consolas" Text="Mode" VerticalAlignment="Center" Margin="0,6"/>
        <ComboBox  Grid.Row="0" Grid.Column="1" x:Name="ModeCombo" Margin="8,6"/>

        <TextBlock Grid.Row="1" Grid.Column="0" Foreground="#E8F0F0" FontFamily="Consolas" Text="Switch every" VerticalAlignment="Center" Margin="0,6"/>
        <ComboBox  Grid.Row="1" Grid.Column="1" x:Name="IntervalCombo" Margin="8,6"/>

        <TextBlock Grid.Row="2" Grid.Column="0" Foreground="#E8F0F0" FontFamily="Consolas" Text="Update (ms)" VerticalAlignment="Center" Margin="0,6"/>
        <TextBox   Grid.Row="2" Grid.Column="1" x:Name="UpdateBox" Margin="8,6"/>

        <TextBlock Grid.Row="3" Grid.Column="0" Foreground="#E8F0F0" FontFamily="Consolas" Text="Fan" VerticalAlignment="Center" Margin="0,6"/>
        <ComboBox  Grid.Row="3" Grid.Column="1" x:Name="FanCombo" Margin="8,6"/>

        <CheckBox  Grid.Row="4" Grid.Column="1" x:Name="FahrenheitCheck" Content="Show °F" Foreground="#E8F0F0" Margin="8,6"/>

        <TextBlock Grid.Row="6" Grid.ColumnSpan="2" x:Name="StatusText" Foreground="#7A8A8A" FontFamily="Consolas" Margin="0,8" Text="Service: ?"/>

        <StackPanel Grid.Row="7" Grid.ColumnSpan="2" Orientation="Horizontal" HorizontalAlignment="Right">
            <Button x:Name="PreviewButton" Content="Preview" Width="90" Height="28" Margin="6,0" Click="Preview_Click"/>
            <Button x:Name="ApplyButton"   Content="Apply"   Width="90" Height="28" Margin="6,0" Click="Apply_Click"/>
            <Button x:Name="RemoveButton"  Content="Remove"  Width="90" Height="28" Margin="6,0" Click="Remove_Click"/>
        </StackPanel>
    </Grid>
</Window>
```

- [ ] **Step 2: ConfigWindow code-behind**

`windows/src/CreaternativeMonitor.App/ConfigWindow.xaml.cs`:
```csharp
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CreaternativeMonitor.Core;
using CreaternativeMonitor.Sensors;

namespace CreaternativeMonitor.App;

public partial class ConfigWindow : Window
{
    private sealed record ModeItem(string Label, Mode Mode);
    private sealed record IntervalItem(string Label, int Ms);

    private readonly LhmSensorMonitor _sensors = new();

    public ConfigWindow()
    {
        InitializeComponent();

        ModeCombo.ItemsSource = new[]
        {
            new ModeItem("CPU (freq ⇄ fan)", Mode.Cpu),
            new ModeItem("Auto (freq → fan → gpu)", Mode.Auto),
            new ModeItem("GPU", Mode.Gpu),
        };
        ModeCombo.DisplayMemberPath = nameof(ModeItem.Label);

        IntervalCombo.ItemsSource = new[]
        {
            new IntervalItem("3 s", 3000),
            new IntervalItem("5 s", 5000),
            new IntervalItem("7 s", 7000),
        };
        IntervalCombo.DisplayMemberPath = nameof(IntervalItem.Label);

        FanCombo.ItemsSource = _sensors.ListFans();
        FanCombo.DisplayMemberPath = nameof(FanSensor.Label);

        LoadConfig(ConfigStore.Load());
        RefreshStatus();
    }

    private void LoadConfig(AppConfig c)
    {
        ModeCombo.SelectedItem =
            ((ModeItem[])ModeCombo.ItemsSource).FirstOrDefault(m => m.Mode == c.Mode)
            ?? ((ModeItem[])ModeCombo.ItemsSource)[0];
        IntervalCombo.SelectedItem =
            ((IntervalItem[])IntervalCombo.ItemsSource).FirstOrDefault(i => i.Ms == c.SwitchIntervalMs)
            ?? ((IntervalItem[])IntervalCombo.ItemsSource)[1];
        UpdateBox.Text = c.UpdateMs.ToString();
        FahrenheitCheck.IsChecked = c.Fahrenheit;
        if (c.FanId is not null)
            FanCombo.SelectedItem = _sensors.ListFans().FirstOrDefault(f => f.Id == c.FanId);
    }

    private AppConfig? BuildConfig()
    {
        if (!int.TryParse(UpdateBox.Text, out var update) || update < 100 || update > 2000)
        {
            MessageBox.Show("Update interval must be 100–2000 ms.", "Invalid value");
            return null;
        }
        var mode = ((ModeItem)ModeCombo.SelectedItem).Mode;
        var ms = ((IntervalItem)IntervalCombo.SelectedItem).Ms;
        string? fanId = FanCombo.SelectedItem is FanSensor f ? f.Id : null;
        return new AppConfig
        {
            Mode = mode,
            UpdateMs = update,
            SwitchIntervalMs = ms,
            Fahrenheit = FahrenheitCheck.IsChecked == true,
            FanId = fanId,
        };
    }

    private void Preview_Click(object sender, RoutedEventArgs e)
    {
        var cfg = BuildConfig();
        if (cfg is null) return;

        _sensors.SelectedFanId = cfg.FanId;
        var mock = new MockDevice();
        var lcd = new LcdWindow();
        mock.ReportReceived += lcd.Render;
        var cts = new CancellationTokenSource();
        lcd.Closed += (_, _) => cts.Cancel();
        lcd.Show();

        var loop = new MonitorLoop(_sensors, mock, cfg);
        _ = PreviewLoopAsync(loop, cts.Token);
    }

    private static async Task PreviewLoopAsync(MonitorLoop loop, CancellationToken token)
    {
        try { await loop.RunAsync(token); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Preview error"); }
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        var cfg = BuildConfig();
        if (cfg is null) return;
        try
        {
            ConfigStore.Save(cfg);
            ServiceManager.InstallOrUpdate();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Apply failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        RefreshStatus();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        try { ServiceManager.Remove(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Remove failed", MessageBoxButton.OK, MessageBoxImage.Error); }
        RefreshStatus();
    }

    private void RefreshStatus() => StatusText.Text = $"Service: {ServiceManager.Status()}";

    protected override void OnClosed(EventArgs e)
    {
        _sensors.Dispose();
        base.OnClosed(e);
        System.Windows.Application.Current.Shutdown();
    }
}
```

- [ ] **Step 3: Rewire App.xaml.cs (no-args → ConfigWindow)**

Replace the block in `windows/src/CreaternativeMonitor.App/App.xaml.cs` that begins at `CliResult cli;` and ends at `_ = RunLoopAsync(loop, _cts.Token);` (the block added in Task 3 Step 5) with:
```csharp
        // No args -> the configuration UI.
        if (e.Args.Length == 0)
        {
            new ConfigWindow().Show();
            return;
        }

        // With args -> foreground run (preview mock, or --real cooler).
        CliResult cli;
        try
        {
            cli = CliParser.Parse(e.Args);
        }
        catch (ArgumentException ex)
        {
            MessageBox.Show(ex.Message, "Invalid arguments", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        var sensors = new LhmSensorMonitor { SelectedFanId = cli.Config.FanId };
        _sensors = sensors;

        if (cli.UseRealDevice)
        {
            _device = new HidCoolerDevice(cli.Config.Pid);
        }
        else
        {
            var mock = new MockDevice();
            var window = new LcdWindow();
            mock.ReportReceived += window.Render;
            window.Closed += (_, _) => Shutdown();
            window.Show();
            _device = mock;
        }

        var loop = new MonitorLoop(_sensors, _device, cli.Config);
        _ = RunLoopAsync(loop, _cts.Token);
```

- [ ] **Step 4: Delete FanConfigWindow**

Run from `windows/`:
```powershell
git rm src/CreaternativeMonitor.App/FanConfigWindow.xaml src/CreaternativeMonitor.App/FanConfigWindow.xaml.cs
```

- [ ] **Step 5: Build**

Run: `dotnet build CreaternativeMonitor.slnx -v quiet --nologo`
Expected: Build succeeded, 0 errors (all projects). If the `FanConfigWindow` deletion leaves a dangling reference, it was only referenced by the Task-3 App block which Step 3 replaced.

- [ ] **Step 6: Commit**

```powershell
git add windows/src/CreaternativeMonitor.App
git commit -m "feat(app): ConfigWindow (Preview/Apply/Remove); no-args opens it"
```

---

### Task 7: End-to-end verification

**Files:** none (manual verification; final commit if any tweak needed).

- [ ] **Step 1: Full build + Core tests**

Run from `windows/`:
```powershell
dotnet build CreaternativeMonitor.slnx -v quiet --nologo
dotnet test tests/CreaternativeMonitor.Core.Tests -v quiet --nologo
```
Expected: Build 0 errors; all Core tests pass.

- [ ] **Step 2: Manual — config UI + Preview (Administrator terminal)**

```powershell
dotnet run --project src/CreaternativeMonitor.App
```
Expected: the **Creaternative Monitor** window opens (Mode/Switch/Update/Fan/°F + status line + Preview/Apply/Remove). Click **Preview** → the mock LCD appears and updates (CPU temp/power live; freq⇄fan flipping on the chosen interval). Close the mock; the config window stays.

- [ ] **Step 3: Manual — Apply / status / Remove**

Build the service first so `ResolveServiceExe` finds it:
```powershell
dotnet build src/CreaternativeMonitor.Service -v quiet --nologo
```
In the running config window click **Apply**. Then in the terminal:
```powershell
sc query CreaternativeMonitor
sc qc CreaternativeMonitor
```
Expected: `STATE: 4 RUNNING`; `START_TYPE: 2 AUTO_START`; `SERVICE_START_NAME: LocalSystem`. Status line shows `Service: Running`. Check Event Viewer → Windows Logs → Application for source `CreaternativeMonitor` logging "waiting for device" (no cooler on this laptop).

Click **Remove** → `sc query CreaternativeMonitor` reports the service does not exist; status line shows `Service: Not installed`.

- [ ] **Step 4: Commit any final tweak**

If Steps 2–3 required a code fix, commit it:
```powershell
git add windows/
git commit -m "fix(app): address end-to-end service/UI verification findings"
```
Otherwise nothing to commit.

---

## Self-review

**Spec coverage:**
- No-args → config UI — Task 6 (ConfigWindow) + App rewire. ✅
- Feeding as a Windows service, auto-start, LocalSystem — Task 4 (worker) + Task 5 (sc create start=auto obj=LocalSystem). ✅
- Install if missing / update config if present, restart on Apply — Task 5 `InstallOrUpdate` + Task 6 Apply. ✅
- Wait + retry forever, no device — Task 4 Worker loop. ✅
- Config at %ProgramData%\CreaternativeMonitor\config.json, defaults/corrupt-tolerant — Task 2. ✅
- Modes cpu(default)/auto/gpu; psu disabled (coerced); cpu_freq/cpu_fan CLI-only — Task 3 `EffectiveMode` + Task 6 ModeCombo (only Cpu/Auto/Gpu). ✅
- Switch interval presets 3/5/7s default 5s — Task 1 default 5000 + Task 6 IntervalCombo. ✅
- Preview (foreground mock) — Task 6 Preview_Click. ✅
- Apply/Remove/status controls — Task 5 + Task 6. ✅
- Reuse MonitorLoop/ReportBuilder/LhmSensorMonitor/HidCoolerDevice/MockDevice — Tasks 4, 6. ✅
- Tests: ConfigStore + MonitorLoop(AppConfig)/EffectiveMode + CliParser — Tasks 2, 3. ✅

**Placeholder scan:** none — all steps contain complete code/commands. Package versions noted with a fallback-to-latest instruction.

**Type consistency:** `AppConfig` (Mode/UpdateMs/Fahrenheit/SwitchIntervalMs/FanId/Pid) used identically in ConfigStore, MonitorLoop, CliParser, Worker, ConfigWindow. `CliResult(AppConfig Config, bool UseRealDevice)` consumed consistently in App. `MonitorLoop(ISensorMonitor, IDisplayDevice, AppConfig)` matches all call sites (tests, App CLI path, ConfigWindow Preview, Worker). `ServiceManager` method names (`Status`/`IsInstalled`/`InstallOrUpdate`/`Remove`/`Restart`/`ResolveServiceExe`) match ConfigWindow usage. `LhmSensorMonitor.SelectedFanId` + `ListFans()` + `FanSensor(Label, Id)` match ConfigWindow + Worker + App.
