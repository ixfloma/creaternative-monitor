# DeepCool Digital — Windows Port (Phase 1: CH-series-gen2)

**Date:** 2026-06-10
**Status:** Approved design
**Scope:** Phase 1 — CH-series-gen2 devices (CH170 / CH270 / CH690) only.

## 1. Goal

Port `deepcool-digital-linux` (Rust) to Windows in C#. The app reads system
sensors (CPU/GPU temp, clock, power, usage, fan) and writes a 64-byte HID
report to a DeepCool cooler's LCD screen.

The user has no physical device on hand right now but will deploy on real
hardware later. Therefore Phase 1 delivers a **userspace mock** of the device
(a WPF window that mimics the LCD) so the full pipeline can be built and
validated without hardware. The real-device backend is built in Phase 1 but
only exercised in Phase 2.

### Non-goals / dropped ideas

- **Microsoft VHF (Virtual HID Framework).** VHF is a kernel-mode (KMDF) driver
  → must be C/C++, and an unsigned dev driver requires test-signing mode
  (`bcdedit`), which the user cannot enable. A userspace C# mock fully covers
  the "test without hardware" need, so VHF is dropped.
- No kernel driver of any kind.
- No tray app / Windows service (Phase 1 is CLI + emulator window).

## 2. Key decisions

| Decision | Choice | Reason |
|----------|--------|--------|
| Language (user-mode) | C# / .NET 10 | Best Windows sensor + HID ecosystem |
| Sensor library | LibreHardwareMonitorLib | One API for CPU/GPU temp/clock/power/fan; solves "APIs differ per library". Signed WinRing0 driver → admin only, **no bcdedit** |
| HID library | HidSharp | Mature cross-platform HID for .NET |
| Emulator | Userspace WPF mock window | No bcdedit access → no kernel VHF; mock is enough |
| First scope | CH-series-gen2 (CH170/270/690) | Matches `ch-series-gen2.md` focus |
| Mock view | WPF window mimicking the LCD | User choice |

## 3. Architecture

Single solution `DeepCoolDigital.sln`, .NET 10, Windows-only.

### Projects

- **`DeepCool.Core`** (class library) — pure logic, no UI, no HID transport:
  - `Mode` enum: `Auto`, `CpuFrequency`, `CpuFan`, `Gpu`, `Psu`, `Default`.
  - `SensorMonitor` — wraps LibreHardwareMonitorLib; exposes a `SensorSnapshot`
    (CPU temp/power/usage/freq, GPU temp/power/usage/freq).
  - `ReportBuilder` — packs a `SensorSnapshot` + `Mode` into the 64-byte
    ch-gen2 report incl. checksum + termination byte. Byte-exact to the Rust
    implementation.
  - `IDisplayDevice` — `Open()`, `Write(ReadOnlySpan<byte> report)`, `Close()`,
    `IDisposable`.
  - `MonitorLoop` — orchestrates: read sensors → build report → write to the
    chosen `IDisplayDevice`, honoring `--update` interval and `auto` cycling.

- **`DeepCool.Devices`** (class library) — real hardware transport:
  - `HidCoolerDevice : IDisplayDevice` using HidSharp. Enumerates DeepCool VID,
    matches PID, writes reports. Built in Phase 1; exercised in Phase 2.

- **`DeepCool.Emulator`** (WPF app) — entry point for Phase 1:
  - `MockDevice : IDisplayDevice` — decodes each incoming report (reverse of
    `ReportBuilder`), validates checksum/termination, raises an event with the
    decoded values.
  - `LcdWindow` — WPF window styled like the CH LCD; renders the active mode's
    five fields, live-updated per frame; status line shows checksum OK/bad,
    update interval, and current mode.
  - CLI host: parses args, builds `MonitorLoop`, selects backend (mock default,
    `--real` selects `HidCoolerDevice`), runs the loop on a background task.

- **`DeepCool.Tests`** (xUnit) — verifies `ReportBuilder` produces byte-exact
  output vs `ch-series-gen2.md`, checksum math, F32/U16 big-endian encoding,
  and `MockDevice` decode round-trips a built report back to the same values.

### Data flow

```
LHM sensors
  → SensorMonitor.Read() → SensorSnapshot
  → ReportBuilder.Build(mode, snapshot) → byte[64]
  → IDisplayDevice.Write(report)
       ├─ MockDevice.Decode() → LcdWindow renders   (Phase 1)
       └─ HidCoolerDevice → real cooler LCD          (Phase 2)
```

## 4. Report format (byte-exact)

64-byte buffer. Must match the Rust `ch_series_gen2::status_message` exactly so
the same `ReportBuilder` drives the real device unchanged in Phase 2.

| Byte | Value | Meaning |
|------|-------|---------|
| D0 | 16 | Report ID |
| D1..D5 | 104, 1, 6, 35, 1 | Fixed header |
| D6 | 2/3/4/5 | Mode: 2=cpu_freq, 3=cpu_fan, 4=gpu, 5=psu |
| D7-D8 | U16 BE | CPU power consumption |
| D9 | 0/1 | Temp unit (0=°C, 1=°F) |
| D10-D13 | F32 BE | CPU temperature |
| D14 | 0-100 | CPU utilization |
| D15-D16 | U16 BE | CPU frequency |
| D17-D18 | U16 BE | CPU fan speed |
| D19-D20 | U16 BE | GPU power |
| D21-D24 | F32 BE | GPU temperature |
| D25 | 0-100 | GPU utilization |
| D26-D27 | U16 BE | GPU frequency |
| D28-D38 | — | PSU block (unused in P1) |
| D39 | 0 | Not used |
| D40 | U8 | Checksum = `sum(D1..D39) % 256` |
| D41 | 22 | Termination byte |
| D42.. | 0 | Not used |

Field population follows the active mode (e.g. `cpu_freq` fills D7-D16;
`gpu` fills D19-D27), mirroring the Rust per-mode branches.

## 5. Sensors via LibreHardwareMonitor

Replaces the Linux RAPL energy reads, `/sys` parsing, and per-vendor PCI GPU
detection with LHM's unified hardware/sensor tree.

- **CPU:** package temperature, package power (W), total load (%), max core
  clock (MHz).
- **GPU:** auto-pick the dedicated GPU if present, else integrated, from LHM's
  hardware list; read temperature, power, load, core clock.
- **cpu_fan / psu:** emit "not supported" warning (matches original behavior).
  *Note: LHM can read motherboard fan sensors on Windows, so `cpu_fan` is a
  realistic future enhancement — out of scope for P1.*

LHM requires the process to run **as administrator** (UAC elevation) to load
its kernel sensor driver. That driver (WinRing0) is **properly signed**, so it
does **not** require test-signing / `bcdedit`. This fits the user's constraint.

## 6. Modes (CH-gen2)

- Default: `cpu_freq`.
- `auto`: cycle `cpu_freq` ↔ `gpu` on the auto-mode interval (matches Rust;
  cpu_fan/psu excluded from the cycle).
- `gpu`: GPU screen.
- `cpu_fan`, `psu`: accepted but warn "not yet supported" (matches Rust).

## 7. Emulator GUI (WPF)

- Window resembling the CH LCD layout.
- Renders the active mode's five fields (e.g. CPU: TEMP | POWER | USAGE | FREQ).
- Live-updates each frame from the decoded report.
- Status line: checksum OK/bad, update interval (ms), current mode.

## 8. CLI

Mirror the original arguments where they apply to CH-gen2:

- `--mode <auto|cpu_freq|cpu_fan|gpu|psu>` (default `cpu_freq`)
- `--update <ms>` update interval
- `--fahrenheit` display °F (sets D9)
- `--pid <id>` target product id (Phase 2 / real device)
- `--real` use `HidCoolerDevice` instead of the mock (Phase 2). Default = mock.

## 9. Testing

- `ReportBuilder` byte-exactness against `ch-series-gen2.md` fixed bytes and
  per-mode field placement.
- Checksum (`sum(D1..D39) % 256`) and termination byte.
- F32 / U16 big-endian encoding helpers.
- `MockDevice.Decode(ReportBuilder.Build(x)) == x` round-trip.

## 10. Phasing

- **Phase 1 (now):** `DeepCool.Core` + `DeepCool.Emulator` + `DeepCool.Tests`,
  runnable today against the mock LCD with live sensor data. `DeepCool.Devices`
  built but not exercised.
- **Phase 2 (hardware):** exercise `HidCoolerDevice` on a real CH cooler, flip
  `--real`, verify byte-exact report drives the physical LCD.
- **Later:** additional device families (AK/LS/AG/LD/LP/LQ/CH/CH510), tray/service,
  cpu_fan via LHM.
