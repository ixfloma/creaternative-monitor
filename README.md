# Creaternative Monitor

Windows companion app for DeepCool CH-series Gen2 cases (CH170 DIGITAL, CH270
DIGITAL, CH690 DIGITAL): feeds live CPU/GPU sensor data to the case's LCD
status display, replacing DeepCool's own software.

- **Config app (WPF)** — pick the display mode, update interval, temperature
  unit, and which fan's RPM to show; preview the LCD output on screen before
  applying.
- **Windows service** — a background worker (the same exe with `--service`)
  keeps feeding the display from boot, no login required. It waits and retries
  while the cooler is disconnected.
- **Sensors** via [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)
  with the signed [PawnIO](https://pawnio.eu/) kernel driver for CPU MSR
  readings (temperature, package power, effective clock).

## Install

Build or download `CreaternativeMonitor-Setup-<version>.exe` and run it. The
installer places the app under Program Files, installs the PawnIO driver, and
registers + starts the `CreaternativeMonitor` service. Launch *Creaternative
Monitor* from the Start menu to configure; **Apply** saves
`%ProgramData%\CreaternativeMonitor\config.json` and restarts the service.

## Build

Requires the .NET 10 SDK; the installer additionally needs
[Inno Setup 6](https://jrsoftware.org/isinfo.php).

```powershell
dotnet test                          # core protocol/config unit tests
dotnet build CreaternativeMonitor.slnx
installer\build-installer.ps1        # publish + build the setup exe
```

Drop the PawnIO installer into `src\CreaternativeMonitor.App\tools\` first —
see the README there for why it is not committed.

## Project layout

| Path | What |
|------|------|
| `src/CreaternativeMonitor.Core` | Protocol (report building/decoding), config, monitor loop — platform-agnostic, fully unit-tested |
| `src/CreaternativeMonitor.Sensors` | LibreHardwareMonitor adapter + PawnIO bootstrap |
| `src/CreaternativeMonitor.Devices` | HID transport to the cooler |
| `src/CreaternativeMonitor.App` | WPF config UI, LCD preview, service worker + service manager |
| `installer/` | Inno Setup script and build script |
| `device-list/` | DeepCool device/PID reference tables |
| `docs/` | Design specs and implementation plans |

## Credits and license

GPL-3.0, like the project this grew from:
[Nortank12/deepcool-digital-linux](https://github.com/Nortank12/deepcool-digital-linux),
whose reverse-engineered HID protocol made this port possible. The Rust/Linux
sources were removed from this tree — this repository is Windows/C# only.
