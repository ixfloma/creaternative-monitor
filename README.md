# Creaternative Monitor

Windows app + service for DeepCool CH-series Gen2 LCD displays (CH170 / CH270 /
CH690 DIGITAL) — live CPU/GPU stats on your case screen, no DeepCool software
needed.

The case's status display is just a USB HID device. This app reads your sensors
through [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)
and feeds the display directly: a small WPF configurator to set it up once, and
a Windows service that keeps the screen alive from boot — no login, no tray
icon, no background launcher suite.

## Supported devices

| Case | USB PID |
|------|---------|
| CH170 DIGITAL | 19 |
| CH270 DIGITAL | 22 |
| CH690 DIGITAL | 27 |

All on DeepCool's vendor ID `0x3633` (13875). Other DeepCool digital devices
use different report formats — see [`device-list/`](device-list/) for the
protocol reference tables inherited from the upstream project.

## Install

1. Run `CreaternativeMonitor-Setup-<version>.exe`. It installs the app under
   Program Files, installs the signed [PawnIO](https://pawnio.eu/) kernel
   driver (needed for CPU temperature/power/clock), and registers + starts the
   `CreaternativeMonitor` Windows service.
2. Open **Creaternative Monitor** from the Start menu, pick your settings,
   click **Preview** to see the LCD output mocked on screen, then **Apply**.

Settings live in `%ProgramData%\CreaternativeMonitor\config.json`; **Apply**
saves them and restarts the service. Uninstalling removes the service but
keeps your config and PawnIO (other monitoring tools may share the driver).

> [!NOTE]
> The binaries are not code-signed (yet), so SmartScreen and some antivirus
> products may warn on first run. If CPU temperature reads 0 right after the
> first install, reboot once so the PawnIO driver loads.

## Configuration

| Setting | Choices | What it does |
|---------|---------|--------------|
| Display mode | CPU / Auto / GPU | CPU toggles its bottom line between frequency and fan RPM; Auto rotates CPU-freq → CPU-fan → GPU |
| Switch interval | 3 / 5 / 7 s | Dwell time before the screen toggles/rotates |
| Update interval | 100–2000 ms | How often sensors are read and the display refreshed (default 1000; lower is not better — see note) |
| Fan | any detected fan | Which fan's RPM the CPU screen shows (motherboard headers via SuperIO, GPU fans) |
| Fahrenheit | on/off | Temperature unit |

The service polls all sensors once per update interval. At the 1 s default
this is negligible (~what HWiNFO does); there's no visual benefit below
~500 ms since the display shows integers that change about once a second.

## Command line

`CreaternativeMonitor.App.exe` with no arguments opens the configurator.
With arguments it runs a foreground session — against an on-screen LCD mock
by default, or the real cooler with `--real`:

```
CreaternativeMonitor.App.exe [options]

  -m, --mode <auto|cpu|cpu_freq|cpu_fan|gpu>   display mode (default: cpu)
  -u, --update <100-2000>                      update interval in ms
      --switch-interval <500-60000>            screen rotation dwell in ms
  -f, --fahrenheit                             show °F
      --fan <sensor-id>                        fan to show as CPU fan RPM
      --pid <n>                                only match this USB product ID
      --real                                   drive the actual cooler
      --list-sensors                           dump all detected sensors and exit
      --service                                run the headless service worker
```

## How it works

```
LibreHardwareMonitor ──> SensorSnapshot ──> ReportBuilder ──> 64-byte HID report ──> cooler LCD
      (PawnIO driver)        every UpdateMs        (mode, temp, power, usage, freq/rpm + checksum)
```

- `CreaternativeMonitor.Core` — report building/decoding, config, monitor
  loop. Platform-agnostic and fully unit-tested; the protocol matches the
  upstream Rust implementation's CH-gen2 device.
- `CreaternativeMonitor.Sensors` — LibreHardwareMonitor adapter. CPU MSR
  sensors (temp, package power, effective clock) need the PawnIO driver;
  CPU usage and GPU sensors work without it.
- `CreaternativeMonitor.Devices` — HID transport ([HidSharp](https://www.nuget.org/packages/HidSharp)).
- `CreaternativeMonitor.App` — one exe, three personalities: WPF configurator
  (no args), foreground CLI run (args), service worker (`--service`).

The service runs as LocalSystem, starts at boot, and waits/retries every 5 s
while no cooler is connected, so unplugging or resuming from sleep recovers
on its own.

## Troubleshooting

- **CPU temp/power/clock read 0** — PawnIO isn't loaded. Reboot once after
  first install; verify with `--list-sensors`.
- **A motherboard fan is missing from the dropdown** — its header is read via
  the board's SuperIO chip; very new chip revisions may not be supported by
  LibreHardwareMonitor yet. GPU fans always work.
- **Service shows "Stopped"** — check *Windows Logs → System* for Service
  Control Manager entries, and your antivirus quarantine: unsigned hardware
  tools are common false-positive targets. Restore + exclude, or build from
  source.
- **Display frozen** — restart the service: `sc stop CreaternativeMonitor`,
  `sc start CreaternativeMonitor` (elevated).

## Building from source

Requires the .NET 10 SDK; the installer additionally needs
[Inno Setup 6](https://jrsoftware.org/isinfo.php).

```powershell
dotnet test                          # 55 unit tests: protocol, config, loop
dotnet build CreaternativeMonitor.slnx
installer\build-installer.ps1        # publish + build the setup exe
```

Drop the PawnIO installer into `src\CreaternativeMonitor.App\tools\` first
(named `PawnIO_setup.exe`) — see the [README there](src/CreaternativeMonitor.App/tools/README.md)
for why it isn't committed. Without it the installer still builds; CPU MSR
sensors just won't work until PawnIO is installed separately.

## Project layout

| Path | What |
|------|------|
| `src/CreaternativeMonitor.Core` | Protocol, config, monitor loop (tested) |
| `src/CreaternativeMonitor.Sensors` | LibreHardwareMonitor adapter + PawnIO bootstrap |
| `src/CreaternativeMonitor.Devices` | HID transport to the cooler |
| `src/CreaternativeMonitor.App` | WPF configurator, LCD preview, service worker/manager |
| `tests/` | xUnit tests for Core |
| `installer/` | Inno Setup script + build script |
| `device-list/` | DeepCool device/PID reference tables |
| `docs/` | Design specs and implementation plans |

## Credits and license

Author: **ixfloma** ([erzapahlawan@gmail.com](mailto:erzapahlawan@gmail.com))

GPL-3.0, like the project this grew from:
[Nortank12/deepcool-digital-linux](https://github.com/Nortank12/deepcool-digital-linux),
whose reverse-engineered HID protocol made this port possible. This repository
is the Windows/C# descendant — the Rust/Linux sources were removed from the
tree but live on upstream.
