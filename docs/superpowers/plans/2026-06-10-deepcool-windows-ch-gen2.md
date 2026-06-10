# DeepCool Digital Windows (CH-series-gen2) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Port `deepcool-digital-linux` to Windows in C#/.NET 10, Phase 1: drive CH-series-gen2 coolers (CH170/CH270/CH690) with live CPU/GPU sensor data, validated against a userspace WPF mock of the LCD (no hardware required).

**Architecture:** Pure-logic core library (`DeepCool.Core`) builds a byte-exact 64-byte HID report from a sensor snapshot and writes it to an `IDisplayDevice`. Two backends implement that interface: `MockDevice` (decodes the report and renders it in a WPF window) for development now, and `HidCoolerDevice` (HidSharp → real cooler) for Phase 2. Sensors come from LibreHardwareMonitorLib behind an `ISensorMonitor` interface.

**Tech Stack:** .NET 10, C#; LibreHardwareMonitorLib (sensors); HidSharp (HID); WPF (mock LCD); xUnit (tests).

---

## Spec reference

`docs/superpowers/specs/2026-06-10-deepcool-windows-ch-gen2-design.md`

## File structure

```
windows/
  DeepCoolDigital.sln
  .gitignore
  src/
    DeepCool.Core/                 (net10.0 — pure, testable, no Windows/HW deps)
      DeepCool.Core.csproj
      Mode.cs                      Mode enum + ModeParser
      ByteEncoding.cs              big-endian read/write helpers
      SensorSnapshot.cs           raw sensor values (floats)
      Interfaces.cs               IDisplayDevice, ISensorMonitor
      ReportBuilder.cs            snapshot+mode -> byte[64]
      ReportDecoder.cs            byte[64] -> DecodedReport
      CliOptions.cs               CliOptions + CliParser
      MonitorLoop.cs              read->build->write loop + auto cycle
    DeepCool.Sensors/              (net10.0-windows)
      DeepCool.Sensors.csproj
      LhmSensorMonitor.cs         ISensorMonitor via LibreHardwareMonitorLib
    DeepCool.Devices/              (net10.0-windows)
      DeepCool.Devices.csproj
      HidCoolerDevice.cs          IDisplayDevice via HidSharp (Phase 2)
    DeepCool.Emulator/             (net10.0-windows, WPF, WinExe — entry point)
      DeepCool.Emulator.csproj
      MockDevice.cs               IDisplayDevice -> decode -> event
      App.xaml / App.xaml.cs      CLI parse + wiring + run loop
      LcdWindow.xaml / .xaml.cs   mock LCD UI
  tests/
    DeepCool.Core.Tests/           (net10.0)
      DeepCool.Core.Tests.csproj
      ByteEncodingTests.cs
      ModeParserTests.cs
      ReportBuilderTests.cs
      ReportDecoderTests.cs
      CliParserTests.cs
      MonitorLoopTests.cs
```

> **Note (refinement vs spec §3):** the spec listed `SensorMonitor` inside `DeepCool.Core`. To keep `Core` pure (net10.0, no Windows/driver deps) and fully unit-testable, the concrete LHM implementation lives in a separate `DeepCool.Sensors` project; `Core` holds only the `ISensorMonitor` interface. Same responsibilities, cleaner dependency graph.

> **Working directory:** all `dotnet` commands below are run from `windows/` unless a path says otherwise. Create that folder first (Task 0).

---

### Task 0: Scaffold solution and projects

**Files:**
- Create: `windows/DeepCoolDigital.sln`
- Create: `windows/.gitignore`
- Create: all `.csproj` files (via templates)

- [ ] **Step 1: Create folder + solution + .gitignore**

Run from repo root:
```powershell
New-Item -ItemType Directory -Force windows | Out-Null
New-Item -ItemType Directory -Force windows/src,windows/tests | Out-Null
```
Create `windows/.gitignore`:
```gitignore
bin/
obj/
*.user
```
Run from `windows/`:
```powershell
dotnet new sln -n DeepCoolDigital
```
Expected: `The template "Solution File" was created successfully.`

- [ ] **Step 2: Create the five projects**

Run from `windows/`:
```powershell
dotnet new classlib -n DeepCool.Core      -o src/DeepCool.Core      -f net10.0
dotnet new classlib -n DeepCool.Sensors   -o src/DeepCool.Sensors   -f net10.0-windows
dotnet new classlib -n DeepCool.Devices   -o src/DeepCool.Devices   -f net10.0-windows
dotnet new wpf      -n DeepCool.Emulator  -o src/DeepCool.Emulator  -f net10.0-windows
dotnet new xunit    -n DeepCool.Core.Tests -o tests/DeepCool.Core.Tests -f net10.0
```
Delete the template placeholder files:
```powershell
Remove-Item src/DeepCool.Core/Class1.cs, src/DeepCool.Sensors/Class1.cs, src/DeepCool.Devices/Class1.cs -ErrorAction SilentlyContinue
Remove-Item tests/DeepCool.Core.Tests/UnitTest1.cs -ErrorAction SilentlyContinue
Remove-Item src/DeepCool.Emulator/MainWindow.xaml, src/DeepCool.Emulator/MainWindow.xaml.cs -ErrorAction SilentlyContinue
```

- [ ] **Step 3: Add projects to solution + wire references + packages**

Run from `windows/`:
```powershell
dotnet sln add src/DeepCool.Core src/DeepCool.Sensors src/DeepCool.Devices src/DeepCool.Emulator tests/DeepCool.Core.Tests

dotnet add src/DeepCool.Sensors  reference src/DeepCool.Core
dotnet add src/DeepCool.Devices  reference src/DeepCool.Core
dotnet add src/DeepCool.Emulator reference src/DeepCool.Core src/DeepCool.Sensors src/DeepCool.Devices
dotnet add tests/DeepCool.Core.Tests reference src/DeepCool.Core

dotnet add src/DeepCool.Sensors  package LibreHardwareMonitorLib
dotnet add src/DeepCool.Devices  package HidSharp
```

- [ ] **Step 4: Make Emulator the WinExe entry + enable admin manifest later**

Edit `src/DeepCool.Emulator/DeepCool.Emulator.csproj` — ensure the `<PropertyGroup>` contains:
```xml
<OutputType>WinExe</OutputType>
<TargetFramework>net10.0-windows</TargetFramework>
<UseWPF>true</UseWPF>
<Nullable>enable</Nullable>
<ImplicitUsings>enable</ImplicitUsings>
```
Add `<Nullable>enable</Nullable>` and `<ImplicitUsings>enable</ImplicitUsings>` to the other four `.csproj` files' `<PropertyGroup>` as well (the templates may already include them — leave as-is if present).

- [ ] **Step 5: Build the empty solution**

Run from `windows/`:
```powershell
dotnet build
```
Expected: `Build succeeded.` with 0 errors. (Warnings about empty projects are fine.)

- [ ] **Step 6: Commit**

```powershell
git add windows/.gitignore windows/DeepCoolDigital.sln windows/src windows/tests
git commit -m "scaffold: .NET 8 solution for Windows CH-gen2 port"
```

---

### Task 1: Mode enum + parser

**Files:**
- Create: `windows/src/DeepCool.Core/Mode.cs`
- Test: `windows/tests/DeepCool.Core.Tests/ModeParserTests.cs`

- [ ] **Step 1: Write the failing test**

`windows/tests/DeepCool.Core.Tests/ModeParserTests.cs`:
```csharp
using DeepCool.Core;
using Xunit;

namespace DeepCool.Core.Tests;

public class ModeParserTests
{
    [Theory]
    [InlineData("auto", Mode.Auto)]
    [InlineData("cpu_freq", Mode.CpuFrequency)]
    [InlineData("cpu_fan", Mode.CpuFan)]
    [InlineData("gpu", Mode.Gpu)]
    [InlineData("psu", Mode.Psu)]
    public void Parse_KnownStrings_ReturnsMode(string input, Mode expected)
    {
        Assert.Equal(expected, ModeParser.Parse(input));
    }

    [Fact]
    public void Parse_Unknown_ReturnsNull()
    {
        Assert.Null(ModeParser.Parse("nonsense"));
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run from `windows/`: `dotnet test tests/DeepCool.Core.Tests`
Expected: FAIL — compile error, `Mode` / `ModeParser` do not exist.

- [ ] **Step 3: Write minimal implementation**

`windows/src/DeepCool.Core/Mode.cs`:
```csharp
namespace DeepCool.Core;

public enum Mode
{
    Default,
    Auto,
    CpuFrequency,
    CpuFan,
    Gpu,
    Psu,
}

public static class ModeParser
{
    /// Parses the CLI mode token. Returns null for unknown tokens.
    /// Tokens match the Rust implementation (devices/mod.rs Mode::get).
    public static Mode? Parse(string symbol) => symbol switch
    {
        "auto" => Mode.Auto,
        "cpu_freq" => Mode.CpuFrequency,
        "cpu_fan" => Mode.CpuFan,
        "gpu" => Mode.Gpu,
        "psu" => Mode.Psu,
        _ => null,
    };
}
```

- [ ] **Step 4: Run test to verify it passes**

Run from `windows/`: `dotnet test tests/DeepCool.Core.Tests`
Expected: PASS (6 passed).

- [ ] **Step 5: Commit**

```powershell
git add windows/src/DeepCool.Core/Mode.cs windows/tests/DeepCool.Core.Tests/ModeParserTests.cs
git commit -m "feat(core): Mode enum + CLI parser"
```

---

### Task 2: Big-endian encoding helpers

**Files:**
- Create: `windows/src/DeepCool.Core/ByteEncoding.cs`
- Test: `windows/tests/DeepCool.Core.Tests/ByteEncodingTests.cs`

- [ ] **Step 1: Write the failing test**

`windows/tests/DeepCool.Core.Tests/ByteEncodingTests.cs`:
```csharp
using DeepCool.Core;
using Xunit;

namespace DeepCool.Core.Tests;

public class ByteEncodingTests
{
    [Fact]
    public void WriteU16BigEndian_SplitsHighThenLow()
    {
        var buf = new byte[4];
        ByteEncoding.WriteU16BigEndian(buf, 1, 300); // 300 = 0x012C
        Assert.Equal(new byte[] { 0, 0x01, 0x2C, 0 }, buf);
    }

    [Fact]
    public void WriteF32BigEndian_Writes45AsIeee754BigEndian()
    {
        var buf = new byte[4];
        ByteEncoding.WriteF32BigEndian(buf, 0, 45f); // 45.0f = 0x42340000
        Assert.Equal(new byte[] { 0x42, 0x34, 0x00, 0x00 }, buf);
    }

    [Fact]
    public void ReadU16BigEndian_RoundTrips()
    {
        var buf = new byte[2];
        ByteEncoding.WriteU16BigEndian(buf, 0, 64000);
        Assert.Equal((ushort)64000, ByteEncoding.ReadU16BigEndian(buf, 0));
    }

    [Fact]
    public void ReadF32BigEndian_RoundTrips()
    {
        var buf = new byte[4];
        ByteEncoding.WriteF32BigEndian(buf, 0, 73f);
        Assert.Equal(73f, ByteEncoding.ReadF32BigEndian(buf, 0));
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run from `windows/`: `dotnet test tests/DeepCool.Core.Tests`
Expected: FAIL — `ByteEncoding` does not exist.

- [ ] **Step 3: Write minimal implementation**

`windows/src/DeepCool.Core/ByteEncoding.cs`:
```csharp
namespace DeepCool.Core;

/// Big-endian helpers. The DeepCool report stores U16 and F32 fields
/// most-significant-byte first (matches the Rust to_be_bytes() calls).
public static class ByteEncoding
{
    public static void WriteU16BigEndian(byte[] buffer, int offset, ushort value)
    {
        buffer[offset] = (byte)(value >> 8);
        buffer[offset + 1] = (byte)(value & 0xFF);
    }

    public static void WriteF32BigEndian(byte[] buffer, int offset, float value)
    {
        var bytes = BitConverter.GetBytes(value);
        if (BitConverter.IsLittleEndian)
            Array.Reverse(bytes);
        buffer[offset] = bytes[0];
        buffer[offset + 1] = bytes[1];
        buffer[offset + 2] = bytes[2];
        buffer[offset + 3] = bytes[3];
    }

    public static ushort ReadU16BigEndian(byte[] buffer, int offset)
        => (ushort)((buffer[offset] << 8) | buffer[offset + 1]);

    public static float ReadF32BigEndian(byte[] buffer, int offset)
    {
        Span<byte> tmp = stackalloc byte[4];
        tmp[0] = buffer[offset];
        tmp[1] = buffer[offset + 1];
        tmp[2] = buffer[offset + 2];
        tmp[3] = buffer[offset + 3];
        if (BitConverter.IsLittleEndian)
            tmp.Reverse();
        return BitConverter.ToSingle(tmp);
    }
}
```

- [ ] **Step 4: Run test to verify it passes**

Run from `windows/`: `dotnet test tests/DeepCool.Core.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add windows/src/DeepCool.Core/ByteEncoding.cs windows/tests/DeepCool.Core.Tests/ByteEncodingTests.cs
git commit -m "feat(core): big-endian U16/F32 encoding helpers"
```

---

### Task 3: SensorSnapshot + interfaces

**Files:**
- Create: `windows/src/DeepCool.Core/SensorSnapshot.cs`
- Create: `windows/src/DeepCool.Core/Interfaces.cs`

(No test — these are pure declarations consumed by later tested code.)

- [ ] **Step 1: Create SensorSnapshot**

`windows/src/DeepCool.Core/SensorSnapshot.cs`:
```csharp
namespace DeepCool.Core;

/// Raw sensor values as read from hardware (floats, unrounded, always °C).
/// ReportBuilder is responsible for rounding and °C→°F conversion.
public readonly record struct SensorSnapshot(
    float CpuPowerWatts,
    float CpuTempCelsius,
    float CpuUsagePercent,
    float CpuFrequencyMhz,
    float CpuFanRpm,
    float GpuPowerWatts,
    float GpuTempCelsius,
    float GpuUsagePercent,
    float GpuFrequencyMhz);
```

- [ ] **Step 2: Create interfaces**

`windows/src/DeepCool.Core/Interfaces.cs`:
```csharp
namespace DeepCool.Core;

/// A target the report is written to: the WPF mock now, the real cooler later.
public interface IDisplayDevice : IDisposable
{
    void Open();
    void Write(byte[] report);
}

/// A source of live system sensor data.
public interface ISensorMonitor : IDisposable
{
    /// Refresh underlying hardware readings.
    void Update();

    /// Snapshot the current readings.
    SensorSnapshot Read();
}
```

- [ ] **Step 3: Build**

Run from `windows/`: `dotnet build src/DeepCool.Core`
Expected: `Build succeeded.`

- [ ] **Step 4: Commit**

```powershell
git add windows/src/DeepCool.Core/SensorSnapshot.cs windows/src/DeepCool.Core/Interfaces.cs
git commit -m "feat(core): SensorSnapshot + IDisplayDevice/ISensorMonitor"
```

---

### Task 4: ReportBuilder (byte-exact)

**Files:**
- Create: `windows/src/DeepCool.Core/ReportBuilder.cs`
- Test: `windows/tests/DeepCool.Core.Tests/ReportBuilderTests.cs`

- [ ] **Step 1: Write the failing test**

`windows/tests/DeepCool.Core.Tests/ReportBuilderTests.cs`:
```csharp
using DeepCool.Core;
using Xunit;

namespace DeepCool.Core.Tests;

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
```

- [ ] **Step 2: Run test to verify it fails**

Run from `windows/`: `dotnet test tests/DeepCool.Core.Tests`
Expected: FAIL — `ReportBuilder` does not exist.

- [ ] **Step 3: Write minimal implementation**

`windows/src/DeepCool.Core/ReportBuilder.cs`:
```csharp
namespace DeepCool.Core;

/// Packs a SensorSnapshot into the 64-byte CH-series-gen2 HID report.
/// Byte layout matches Rust src/devices/ch_series_gen2.rs::status_message
/// so the same report drives the real device unchanged in Phase 2.
public static class ReportBuilder
{
    public const int ReportLength = 64;

    public static byte[] Build(Mode mode, SensorSnapshot s, bool fahrenheit)
    {
        var data = new byte[ReportLength];

        // Report ID + fixed header (D0..D5)
        data[0] = 16;
        data[1] = 104;
        data[2] = 1;
        data[3] = 6;
        data[4] = 35;
        data[5] = 1;

        // Mode byte (D6)
        data[6] = mode switch
        {
            Mode.CpuFrequency => 2,
            Mode.CpuFan => 3,
            Mode.Gpu => 4,
            Mode.Psu => 5,
            _ => 0,
        };

        // Temperature unit (D9)
        data[9] = (byte)(fahrenheit ? 1 : 0);

        switch (mode)
        {
            case Mode.CpuFrequency:
            case Mode.CpuFan:
                ByteEncoding.WriteU16BigEndian(data, 7, RoundU16(s.CpuPowerWatts));
                ByteEncoding.WriteF32BigEndian(data, 10, ConvertTemp(s.CpuTempCelsius, fahrenheit));
                data[14] = RoundByte(s.CpuUsagePercent);
                if (mode == Mode.CpuFrequency)
                    ByteEncoding.WriteU16BigEndian(data, 15, RoundU16(s.CpuFrequencyMhz));
                break;

            case Mode.Gpu:
                ByteEncoding.WriteU16BigEndian(data, 19, RoundU16(s.GpuPowerWatts));
                ByteEncoding.WriteF32BigEndian(data, 21, ConvertTemp(s.GpuTempCelsius, fahrenheit));
                data[25] = RoundByte(s.GpuUsagePercent);
                ByteEncoding.WriteU16BigEndian(data, 26, RoundU16(s.GpuFrequencyMhz));
                break;
        }

        // Checksum (D40) = sum(D1..D39) % 256, then termination (D41)
        int sum = 0;
        for (int i = 1; i <= 39; i++) sum += data[i];
        data[40] = (byte)(sum % 256);
        data[41] = 22;

        return data;
    }

    /// Rust stores temperature as an integer (u8) cast to f32. Round to a
    /// whole degree in the chosen unit and clamp to the 0..255 u8 range.
    private static float ConvertTemp(float celsius, bool fahrenheit)
    {
        float t = fahrenheit ? celsius * 9f / 5f + 32f : celsius;
        double r = Math.Round(t, MidpointRounding.AwayFromZero);
        if (r < 0) r = 0;
        if (r > 255) r = 255;
        return (float)r;
    }

    private static ushort RoundU16(float v)
    {
        double r = Math.Round(v, MidpointRounding.AwayFromZero);
        if (r < 0) r = 0;
        if (r > ushort.MaxValue) r = ushort.MaxValue;
        return (ushort)r;
    }

    private static byte RoundByte(float v)
    {
        double r = Math.Round(v, MidpointRounding.AwayFromZero);
        if (r < 0) r = 0;
        if (r > 255) r = 255;
        return (byte)r;
    }
}
```

- [ ] **Step 4: Run test to verify it passes**

Run from `windows/`: `dotnet test tests/DeepCool.Core.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add windows/src/DeepCool.Core/ReportBuilder.cs windows/tests/DeepCool.Core.Tests/ReportBuilderTests.cs
git commit -m "feat(core): byte-exact CH-gen2 ReportBuilder"
```

---

### Task 5: ReportDecoder

**Files:**
- Create: `windows/src/DeepCool.Core/ReportDecoder.cs`
- Test: `windows/tests/DeepCool.Core.Tests/ReportDecoderTests.cs`

- [ ] **Step 1: Write the failing test**

`windows/tests/DeepCool.Core.Tests/ReportDecoderTests.cs`:
```csharp
using DeepCool.Core;
using Xunit;

namespace DeepCool.Core.Tests;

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
```

- [ ] **Step 2: Run test to verify it fails**

Run from `windows/`: `dotnet test tests/DeepCool.Core.Tests`
Expected: FAIL — `ReportDecoder` / `DecodedReport` do not exist.

- [ ] **Step 3: Write minimal implementation**

`windows/src/DeepCool.Core/ReportDecoder.cs`:
```csharp
namespace DeepCool.Core;

public readonly record struct DecodedReport(
    Mode Mode,
    bool Fahrenheit,
    ushort CpuPower,
    float CpuTemp,
    byte CpuUsage,
    ushort CpuFrequency,
    ushort CpuFan,
    ushort GpuPower,
    float GpuTemp,
    byte GpuUsage,
    ushort GpuFrequency,
    bool ChecksumValid);

/// Inverse of ReportBuilder — used by the mock device to render reports.
public static class ReportDecoder
{
    public static DecodedReport Decode(byte[] data)
    {
        var mode = data[6] switch
        {
            2 => Mode.CpuFrequency,
            3 => Mode.CpuFan,
            4 => Mode.Gpu,
            5 => Mode.Psu,
            _ => Mode.Default,
        };

        int sum = 0;
        for (int i = 1; i <= 39; i++) sum += data[i];
        bool checksumValid = data[40] == (byte)(sum % 256) && data[41] == 22;

        return new DecodedReport(
            Mode: mode,
            Fahrenheit: data[9] == 1,
            CpuPower: ByteEncoding.ReadU16BigEndian(data, 7),
            CpuTemp: ByteEncoding.ReadF32BigEndian(data, 10),
            CpuUsage: data[14],
            CpuFrequency: ByteEncoding.ReadU16BigEndian(data, 15),
            CpuFan: ByteEncoding.ReadU16BigEndian(data, 17),
            GpuPower: ByteEncoding.ReadU16BigEndian(data, 19),
            GpuTemp: ByteEncoding.ReadF32BigEndian(data, 21),
            GpuUsage: data[25],
            GpuFrequency: ByteEncoding.ReadU16BigEndian(data, 26),
            ChecksumValid: checksumValid);
    }
}
```

- [ ] **Step 4: Run test to verify it passes**

Run from `windows/`: `dotnet test tests/DeepCool.Core.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add windows/src/DeepCool.Core/ReportDecoder.cs windows/tests/DeepCool.Core.Tests/ReportDecoderTests.cs
git commit -m "feat(core): ReportDecoder for mock rendering"
```

---

### Task 6: CLI options + parser

**Files:**
- Create: `windows/src/DeepCool.Core/CliOptions.cs`
- Test: `windows/tests/DeepCool.Core.Tests/CliParserTests.cs`

- [ ] **Step 1: Write the failing test**

`windows/tests/DeepCool.Core.Tests/CliParserTests.cs`:
```csharp
using System;
using DeepCool.Core;
using Xunit;

namespace DeepCool.Core.Tests;

public class CliParserTests
{
    [Fact]
    public void Parse_Defaults()
    {
        var o = CliParser.Parse(Array.Empty<string>());
        Assert.Equal(Mode.Default, o.Mode);
        Assert.Equal(1000, o.UpdateMs);
        Assert.False(o.Fahrenheit);
        Assert.Equal(0, o.Pid);
        Assert.False(o.UseRealDevice);
    }

    [Fact]
    public void Parse_AllFlags()
    {
        var o = CliParser.Parse(new[] { "--mode", "gpu", "-u", "500", "-f", "--pid", "19", "--real" });
        Assert.Equal(Mode.Gpu, o.Mode);
        Assert.Equal(500, o.UpdateMs);
        Assert.True(o.Fahrenheit);
        Assert.Equal((ushort)19, o.Pid);
        Assert.True(o.UseRealDevice);
    }

    [Theory]
    [InlineData("99")]
    [InlineData("2001")]
    [InlineData("abc")]
    public void Parse_InvalidUpdate_Throws(string value)
    {
        Assert.Throws<ArgumentException>(() => CliParser.Parse(new[] { "--update", value }));
    }

    [Fact]
    public void Parse_InvalidMode_Throws()
    {
        Assert.Throws<ArgumentException>(() => CliParser.Parse(new[] { "--mode", "bogus" }));
    }

    [Fact]
    public void Parse_UnknownOption_Throws()
    {
        Assert.Throws<ArgumentException>(() => CliParser.Parse(new[] { "--wat" }));
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run from `windows/`: `dotnet test tests/DeepCool.Core.Tests`
Expected: FAIL — `CliOptions` / `CliParser` do not exist.

- [ ] **Step 3: Write minimal implementation**

`windows/src/DeepCool.Core/CliOptions.cs`:
```csharp
namespace DeepCool.Core;

public sealed class CliOptions
{
    public Mode Mode { get; init; } = Mode.Default;
    public int UpdateMs { get; init; } = 1000;
    public bool Fahrenheit { get; init; }
    public ushort Pid { get; init; }
    public bool UseRealDevice { get; init; }
}

/// Parses a subset of the original CLI relevant to CH-gen2, plus --real.
public static class CliParser
{
    public static CliOptions Parse(string[] args)
    {
        var mode = Mode.Default;
        int update = 1000;
        bool fahrenheit = false;
        ushort pid = 0;
        bool real = false;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "-m":
                case "--mode":
                    Require(args, i);
                    mode = ModeParser.Parse(args[++i])
                           ?? throw new ArgumentException("Invalid display mode");
                    break;

                case "-u":
                case "--update":
                    Require(args, i);
                    if (!int.TryParse(args[++i], out update) || update < 100 || update > 2000)
                        throw new ArgumentException("Update interval must be between 100 and 2000");
                    break;

                case "-f":
                case "--fahrenheit":
                    fahrenheit = true;
                    break;

                case "--pid":
                    Require(args, i);
                    if (!ushort.TryParse(args[++i], out pid) || pid == 0)
                        throw new ArgumentException("Invalid PID");
                    break;

                case "--real":
                    real = true;
                    break;

                default:
                    throw new ArgumentException($"Invalid option {args[i]}");
            }
        }

        return new CliOptions
        {
            Mode = mode,
            UpdateMs = update,
            Fahrenheit = fahrenheit,
            Pid = pid,
            UseRealDevice = real,
        };
    }

    private static void Require(string[] args, int i)
    {
        if (i + 1 >= args.Length)
            throw new ArgumentException($"{args[i]} requires a value");
    }
}
```

- [ ] **Step 4: Run test to verify it passes**

Run from `windows/`: `dotnet test tests/DeepCool.Core.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add windows/src/DeepCool.Core/CliOptions.cs windows/tests/DeepCool.Core.Tests/CliParserTests.cs
git commit -m "feat(core): CLI options + parser"
```

---

### Task 7: MonitorLoop

**Files:**
- Create: `windows/src/DeepCool.Core/MonitorLoop.cs`
- Test: `windows/tests/DeepCool.Core.Tests/MonitorLoopTests.cs`

- [ ] **Step 1: Write the failing test**

`windows/tests/DeepCool.Core.Tests/MonitorLoopTests.cs`:
```csharp
using System.Collections.Generic;
using DeepCool.Core;
using Xunit;

namespace DeepCool.Core.Tests;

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
        var loop = new MonitorLoop(sensors, device, new CliOptions { Fahrenheit = false });

        var report = loop.WriteOnce(Mode.CpuFrequency);

        Assert.Equal(1, sensors.Updates);
        Assert.Single(device.Writes);
        Assert.Same(report, device.Writes[0]);
        Assert.Equal(2, report[6]);          // cpu_freq mode byte
        Assert.Equal(50, report[14]);        // usage from snapshot
    }

    [Theory]
    [InlineData(Mode.CpuFrequency, Mode.Gpu)]
    [InlineData(Mode.Gpu, Mode.CpuFrequency)]
    [InlineData(Mode.Psu, Mode.CpuFrequency)]
    public void NextAutoMode_CyclesFreqAndGpu(Mode current, Mode expected)
    {
        Assert.Equal(expected, MonitorLoop.NextAutoMode(current));
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run from `windows/`: `dotnet test tests/DeepCool.Core.Tests`
Expected: FAIL — `MonitorLoop` does not exist.

- [ ] **Step 3: Write minimal implementation**

`windows/src/DeepCool.Core/MonitorLoop.cs`:
```csharp
using System;
using System.Threading;
using System.Threading.Tasks;

namespace DeepCool.Core;

/// Orchestrates: read sensors -> build report -> write to device, on an interval.
/// In Auto mode it cycles cpu_freq <-> gpu every AutoIntervalMs (matches Rust).
public sealed class MonitorLoop
{
    public const int AutoIntervalMs = 5000;

    private readonly ISensorMonitor _sensors;
    private readonly IDisplayDevice _device;
    private readonly CliOptions _options;

    public MonitorLoop(ISensorMonitor sensors, IDisplayDevice device, CliOptions options)
    {
        _sensors = sensors;
        _device = device;
        _options = options;
    }

    /// Reads sensors once and writes a single report for the given mode.
    public byte[] WriteOnce(Mode mode)
    {
        _sensors.Update();
        var snapshot = _sensors.Read();
        var report = ReportBuilder.Build(mode, snapshot, _options.Fahrenheit);
        _device.Write(report);
        return report;
    }

    public static Mode NextAutoMode(Mode current) => current switch
    {
        Mode.CpuFrequency => Mode.Gpu,
        Mode.Gpu => Mode.CpuFrequency,
        _ => Mode.CpuFrequency,
    };

    /// Runs until cancelled. Caller catches OperationCanceledException.
    public async Task RunAsync(CancellationToken token)
    {
        _device.Open();

        var effectiveMode = _options.Mode == Mode.Default ? Mode.CpuFrequency : _options.Mode;

        if (effectiveMode == Mode.Auto)
        {
            var mode = Mode.CpuFrequency;
            while (!token.IsCancellationRequested)
            {
                var deadline = Environment.TickCount64 + AutoIntervalMs;
                while (Environment.TickCount64 < deadline && !token.IsCancellationRequested)
                {
                    WriteOnce(mode);
                    await Task.Delay(_options.UpdateMs, token).ConfigureAwait(false);
                }
                mode = NextAutoMode(mode);
            }
        }
        else
        {
            while (!token.IsCancellationRequested)
            {
                WriteOnce(effectiveMode);
                await Task.Delay(_options.UpdateMs, token).ConfigureAwait(false);
            }
        }
    }
}
```

- [ ] **Step 4: Run test to verify it passes**

Run from `windows/`: `dotnet test tests/DeepCool.Core.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add windows/src/DeepCool.Core/MonitorLoop.cs windows/tests/DeepCool.Core.Tests/MonitorLoopTests.cs
git commit -m "feat(core): MonitorLoop with auto-mode cycling"
```

---

### Task 8: LhmSensorMonitor (LibreHardwareMonitor)

**Files:**
- Create: `windows/src/DeepCool.Sensors/LhmSensorMonitor.cs`

This wraps LibreHardwareMonitorLib. Sensor *names* vary by hardware, so this task includes a one-time discovery step (dump all sensors) to confirm the names used below. Requires running **as administrator**.

- [ ] **Step 1: Implement LhmSensorMonitor**

`windows/src/DeepCool.Sensors/LhmSensorMonitor.cs`:
```csharp
using System;
using System.Linq;
using DeepCool.Core;
using LibreHardwareMonitor.Hardware;

namespace DeepCool.Sensors;

public sealed class LhmSensorMonitor : ISensorMonitor
{
    private readonly Computer _computer;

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
            CpuFanRpm: 0f,
            GpuPowerWatts: First(gpu, SensorType.Power, "GPU Package", "GPU Power"),
            GpuTempCelsius: First(gpu, SensorType.Temperature, "GPU Core", "GPU Hot Spot"),
            GpuUsagePercent: First(gpu, SensorType.Load, "GPU Core"),
            GpuFrequencyMhz: First(gpu, SensorType.Clock, "GPU Core"));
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
    private static float Max(IHardware? hw, SensorType type, string namePrefix)
    {
        if (hw is null) return 0f;
        var values = hw.Sensors
            .Where(x => x.SensorType == type && x.Name.StartsWith(namePrefix) && x.Value.HasValue)
            .Select(x => x.Value!.Value);
        return values.Any() ? values.Max() : 0f;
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
```

- [ ] **Step 2: Build**

Run from `windows/`: `dotnet build src/DeepCool.Sensors`
Expected: `Build succeeded.`

- [ ] **Step 3: Verify sensor names against real hardware (manual, run as admin)**

This is wired into the emulator in Task 10 via a `--list-sensors` flag. After Task 10 is done, run (in an **Administrator** terminal) from `windows/`:
```powershell
dotnet run --project src/DeepCool.Emulator -- --list-sensors
```
Expected: a printed tree of `[Cpu]`, `[GpuNvidia/Amd/Intel]` etc. with sensor names + values. Confirm the names in `First(...)`/`Max(...)` above appear. If your CPU/GPU uses different names (e.g. Intel CPU package temp is `CPU Package`), adjust the name lists in `LhmSensorMonitor.Read()` accordingly and rebuild. (This step is expected to require one round of name-tuning; it is not a failure.)

- [ ] **Step 4: Commit**

```powershell
git add windows/src/DeepCool.Sensors/LhmSensorMonitor.cs
git commit -m "feat(sensors): LibreHardwareMonitor ISensorMonitor"
```

---

### Task 9: HidCoolerDevice (HidSharp, Phase 2 transport)

**Files:**
- Create: `windows/src/DeepCool.Devices/HidCoolerDevice.cs`

Built now so the wiring is complete; only exercised against real hardware in Phase 2.

- [ ] **Step 1: Implement HidCoolerDevice**

`windows/src/DeepCool.Devices/HidCoolerDevice.cs`:
```csharp
using System;
using System.Linq;
using DeepCool.Core;
using HidSharp;

namespace DeepCool.Devices;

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
            throw new InvalidOperationException("No supported DeepCool CH device found");

        if (!device.TryOpen(out _stream))
            throw new InvalidOperationException(
                "Failed to open DeepCool device. Try running as administrator.");
    }

    public void Write(byte[] report)
    {
        if (_stream is null)
            throw new InvalidOperationException("Device not open");
        _stream.Write(report);
    }

    public void Dispose() => _stream?.Dispose();
}
```

- [ ] **Step 2: Build**

Run from `windows/`: `dotnet build src/DeepCool.Devices`
Expected: `Build succeeded.`

- [ ] **Step 3: Commit**

```powershell
git add windows/src/DeepCool.Devices/HidCoolerDevice.cs
git commit -m "feat(devices): HidSharp HidCoolerDevice (phase 2 transport)"
```

---

### Task 10: Emulator — MockDevice + WPF LCD + wiring

**Files:**
- Create: `windows/src/DeepCool.Emulator/MockDevice.cs`
- Create: `windows/src/DeepCool.Emulator/LcdWindow.xaml`
- Create: `windows/src/DeepCool.Emulator/LcdWindow.xaml.cs`
- Modify: `windows/src/DeepCool.Emulator/App.xaml`
- Modify: `windows/src/DeepCool.Emulator/App.xaml.cs`

- [ ] **Step 1: MockDevice**

`windows/src/DeepCool.Emulator/MockDevice.cs`:
```csharp
using System;
using DeepCool.Core;

namespace DeepCool.Emulator;

/// IDisplayDevice that decodes each report and raises an event for the UI.
public sealed class MockDevice : IDisplayDevice
{
    public event Action<DecodedReport>? ReportReceived;

    public void Open() { }

    public void Write(byte[] report)
    {
        var decoded = ReportDecoder.Decode(report);
        ReportReceived?.Invoke(decoded);
    }

    public void Dispose() { }
}
```

- [ ] **Step 2: LcdWindow XAML**

`windows/src/DeepCool.Emulator/LcdWindow.xaml`:
```xml
<Window x:Class="DeepCool.Emulator.LcdWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="DeepCool CH-gen2 (Mock LCD)" Height="320" Width="360"
        Background="#101418" ResizeMode="CanMinimize">
    <Grid Margin="16">
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <TextBlock x:Name="HeaderText" Grid.Row="0" Foreground="#3FE0C0"
                   FontFamily="Consolas" FontSize="20" FontWeight="Bold"
                   HorizontalAlignment="Center" Text="CPU"/>

        <StackPanel Grid.Row="1" VerticalAlignment="Center">
            <TextBlock x:Name="Line1" Foreground="#E8F0F0" FontFamily="Consolas" FontSize="22" Margin="0,4"/>
            <TextBlock x:Name="Line2" Foreground="#E8F0F0" FontFamily="Consolas" FontSize="22" Margin="0,4"/>
            <TextBlock x:Name="Line3" Foreground="#E8F0F0" FontFamily="Consolas" FontSize="22" Margin="0,4"/>
            <TextBlock x:Name="Line4" Foreground="#E8F0F0" FontFamily="Consolas" FontSize="22" Margin="0,4"/>
        </StackPanel>

        <TextBlock x:Name="StatusText" Grid.Row="2" Foreground="#7A8A8A"
                   FontFamily="Consolas" FontSize="12" Text="waiting..."/>
    </Grid>
</Window>
```

- [ ] **Step 3: LcdWindow code-behind**

`windows/src/DeepCool.Emulator/LcdWindow.xaml.cs`:
```csharp
using System.Windows;
using DeepCool.Core;

namespace DeepCool.Emulator;

public partial class LcdWindow : Window
{
    public LcdWindow() => InitializeComponent();

    /// Marshals onto the UI thread and renders the decoded report.
    public void Render(DecodedReport r)
    {
        Dispatcher.Invoke(() =>
        {
            string unit = r.Fahrenheit ? "F" : "C";
            switch (r.Mode)
            {
                case Mode.CpuFrequency:
                case Mode.CpuFan:
                    HeaderText.Text = "CPU";
                    Line1.Text = $"TEMP   {r.CpuTemp,5:0} °{unit}";
                    Line2.Text = $"POWER  {r.CpuPower,5} W";
                    Line3.Text = $"USAGE  {r.CpuUsage,5} %";
                    Line4.Text = r.Mode == Mode.CpuFrequency
                        ? $"FREQ   {r.CpuFrequency,5} MHz"
                        : $"FAN    {r.CpuFan,5} RPM";
                    break;
                case Mode.Gpu:
                    HeaderText.Text = "GPU";
                    Line1.Text = $"TEMP   {r.GpuTemp,5:0} °{unit}";
                    Line2.Text = $"POWER  {r.GpuPower,5} W";
                    Line3.Text = $"USAGE  {r.GpuUsage,5} %";
                    Line4.Text = $"FREQ   {r.GpuFrequency,5} MHz";
                    break;
                default:
                    HeaderText.Text = r.Mode.ToString();
                    Line1.Text = Line2.Text = Line3.Text = Line4.Text = "";
                    break;
            }
            StatusText.Text = $"checksum: {(r.ChecksumValid ? "OK" : "BAD")}   mode: {r.Mode}";
        });
    }
}
```

- [ ] **Step 4: App.xaml — remove StartupUri**

`windows/src/DeepCool.Emulator/App.xaml` (no `StartupUri`, we start manually):
```xml
<Application x:Class="DeepCool.Emulator.App"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    <Application.Resources/>
</Application>
```

- [ ] **Step 5: App.xaml.cs — parse args, wire backend, run loop**

`windows/src/DeepCool.Emulator/App.xaml.cs`:
```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using DeepCool.Core;
using DeepCool.Devices;
using DeepCool.Sensors;

namespace DeepCool.Emulator;

public partial class App : Application
{
    private readonly CancellationTokenSource _cts = new();
    private ISensorMonitor? _sensors;
    private IDisplayDevice? _device;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Diagnostic mode: dump sensors and exit.
        if (Array.IndexOf(e.Args, "--list-sensors") >= 0)
        {
            using var probe = new LhmSensorMonitor();
            MessageBox.Show(probe.DumpSensors(), "LHM Sensors");
            Shutdown();
            return;
        }

        CliOptions options;
        try
        {
            options = CliParser.Parse(e.Args);
        }
        catch (ArgumentException ex)
        {
            MessageBox.Show(ex.Message, "Invalid arguments", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        _sensors = new LhmSensorMonitor();

        if (options.UseRealDevice)
        {
            _device = new HidCoolerDevice(options.Pid);
        }
        else
        {
            var mock = new MockDevice();
            var window = new LcdWindow();
            mock.ReportReceived += window.Render;
            window.Show();
            _device = mock;
        }

        var loop = new MonitorLoop(_sensors, _device, options);
        _ = RunLoopAsync(loop, _cts.Token);
    }

    private static async Task RunLoopAsync(MonitorLoop loop, CancellationToken token)
    {
        try
        {
            await loop.RunAsync(token);
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Monitor error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _cts.Cancel();
        _device?.Dispose();
        _sensors?.Dispose();
        base.OnExit(e);
    }
}
```

- [ ] **Step 6: Build**

Run from `windows/`: `dotnet build`
Expected: `Build succeeded.` across all projects.

- [ ] **Step 7: Commit**

```powershell
git add windows/src/DeepCool.Emulator
git commit -m "feat(emulator): MockDevice + WPF LCD + app wiring"
```

---

### Task 11: End-to-end emulator run + verification

**Files:** none (verification + admin manifest).

- [ ] **Step 1: Add an admin manifest so LHM can load its driver**

Create `windows/src/DeepCool.Emulator/app.manifest`:
```xml
<?xml version="1.0" encoding="utf-8"?>
<assembly manifestVersion="1.0" xmlns="urn:schemas-microsoft-com:asm.v1">
  <trustInfo xmlns="urn:schemas-microsoft-com:asm.v3">
    <security>
      <requestedPrivileges>
        <requestedExecutionLevel level="requireAdministrator" uiAccess="false" />
      </requestedPrivileges>
    </security>
  </trustInfo>
</assembly>
```
Add to `windows/src/DeepCool.Emulator/DeepCool.Emulator.csproj` `<PropertyGroup>`:
```xml
<ApplicationManifest>app.manifest</ApplicationManifest>
```

- [ ] **Step 2: Run the full test suite**

Run from `windows/`: `dotnet test`
Expected: PASS, all Core tests green.

- [ ] **Step 3: Launch the emulator (Administrator terminal)**

From `windows/`:
```powershell
dotnet run --project src/DeepCool.Emulator
```
Expected: a window titled "DeepCool CH-gen2 (Mock LCD)" appears showing live CPU TEMP/POWER/USAGE/FREQ, updating ~once per second, with status line `checksum: OK   mode: CpuFrequency`. Values should track real CPU load.

- [ ] **Step 4: Verify modes**

```powershell
dotnet run --project src/DeepCool.Emulator -- --mode gpu
dotnet run --project src/DeepCool.Emulator -- --mode auto -u 500
```
Expected: `gpu` shows the GPU screen; `auto` alternates CPU↔GPU every ~5s. Checksum stays `OK`.

- [ ] **Step 5: Commit**

```powershell
git add windows/src/DeepCool.Emulator/app.manifest windows/src/DeepCool.Emulator/DeepCool.Emulator.csproj
git commit -m "chore(emulator): require-admin manifest for LHM driver"
```

---

## Self-review

**Spec coverage:**
- §3 projects — Tasks 0,3,8,9,10 (Core/Sensors/Devices/Emulator/Tests). ✅ (SensorMonitor relocated to DeepCool.Sensors — noted refinement.)
- §3 data flow — Task 7 (MonitorLoop) + Task 10 (Mock→LcdWindow). ✅
- §4 report format byte-exact — Task 4 + tests. ✅
- §5 sensors via LHM — Task 8. ✅
- §6 modes (default/auto/gpu, fan/psu) — Mode (T1), ReportBuilder mode byte (T4), MonitorLoop auto cycle (T7). ✅
- §7 emulator GUI — Task 10. ✅
- §8 CLI — Task 6. ✅
- §9 testing — Tasks 1,2,4,5,6,7. ✅
- §10 admin/signing — Task 11 manifest; HidCoolerDevice built T9, exercised in Phase 2. ✅

**Placeholder scan:** no TBD/TODO; all code blocks complete; all referenced types (`Mode`, `SensorSnapshot`, `IDisplayDevice`, `ISensorMonitor`, `ReportBuilder`, `ReportDecoder`, `DecodedReport`, `CliOptions`, `CliParser`, `MonitorLoop`) are defined in earlier tasks before use.

**Type consistency:** `IDisplayDevice.Open()/Write(byte[])` used consistently by FakeDevice, MockDevice, HidCoolerDevice. `ISensorMonitor.Update()/Read()` consistent across FakeSensors + LhmSensorMonitor. `ReportBuilder.Build(Mode, SensorSnapshot, bool)` signature matches all call sites. `DecodedReport` fields match `LcdWindow.Render` usage.

**cpu_fan/psu note:** accepted by CLI/Mode and produce valid reports (fan→mode byte 3 with empty fan field = 0; psu→mode byte 5 empty), matching the original's "accepted but data not populated" behavior. Full fan/psu data is out of scope per spec §6.
