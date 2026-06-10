# Creaternative Monitor — Configurator + Background Service (Phase 1.5)

**Date:** 2026-06-10
**Status:** Approved design
**Branch:** windows-port-ch-gen2
**Builds on:** `2026-06-10-deepcool-windows-ch-gen2-design.md` (the solution has since been
renamed `DeepCool.*` → `CreaternativeMonitor.*`).

## 1. Goal

Turn the foreground app into a control app + a headless background service:

- **No CLI args → a configuration UI** to pick the display mode and settings.
- The actual sensor → report → device **feeding runs as a Windows service** that
  **auto-starts at boot**.
- On each launch, the control app **installs the service if missing, or updates its
  config if present**, then restarts it.
- A **Preview** path still drives the in-process mock LCD for development without
  hardware.

## 2. Key decisions

| Decision | Choice |
|----------|--------|
| One app for config + preview + service mgmt | Yes (`CreaternativeMonitor.App`) |
| Feeding runs as | Windows service (`CreaternativeMonitor.Service`), LocalSystem, auto-start |
| Config store | JSON at `%ProgramData%\CreaternativeMonitor\config.json` |
| Config reload | Restart service on Apply |
| Service controls in UI | Apply, Remove, status |
| No cooler at boot | Service waits + retries forever, logs |
| Selectable modes | `cpu` (default), `auto`, `gpu`. `psu` disabled. |
| Switch/dwell interval | Preset 3s / 5s / 7s, default 5s |
| Service management | `sc.exe` (create/config/delete) + `ServiceController` (status/start/stop) |

## 3. Architecture

Projects (existing unless marked NEW):

- **`CreaternativeMonitor.Core`** — add:
  - `AppConfig` — persisted settings record: `Mode`, `UpdateMs`, `Fahrenheit`,
    `SwitchIntervalMs`, `FanId`, `Pid`.
  - `ConfigStore` — `Load()` (returns defaults if file missing or unreadable),
    `Save(AppConfig)`, and `ConfigPath` (`%ProgramData%\CreaternativeMonitor\config.json`).
    `System.Text.Json`, indented.
  - `MonitorLoop` is refactored to consume `AppConfig` instead of `CliOptions`
    (it already only uses Mode/UpdateMs/Fahrenheit/SwitchIntervalMs). `CliParser`
    produces an `AppConfig`; the preview-vs-service choice is a separate App-level
    flag, not persisted.
- **`CreaternativeMonitor.Service`** (NEW) — .NET Worker Service exe
  (`net10.0-windows`, `Microsoft.Extensions.Hosting.WindowsServices`, `UseWindowsService()`).
  `Worker : BackgroundService` loads `AppConfig`, opens a real `HidCoolerDevice` with
  wait-and-retry, runs `MonitorLoop`. Logs via `ILogger` to the Windows Event Log.
- **`CreaternativeMonitor.App`** (was Emulator) — gains:
  - `ConfigWindow` — the no-args startup UI.
  - `ServiceController` wrapper (`ServiceManager`) for install/update/remove/status.
  - Preview path reuses existing `MockDevice` + `LcdWindow`.
- **`CreaternativeMonitor.Core.Tests`** — `ConfigStore` + `AppConfig` tests.

Reused unchanged: `ReportBuilder`, `ReportDecoder`, `ByteEncoding`, `Mode`,
`LhmSensorMonitor`, `HidCoolerDevice`, `MockDevice`, `PawnIoBootstrap`.

## 4. Config model & store

`AppConfig` defaults: `Mode=Cpu`, `UpdateMs=1000`, `Fahrenheit=false`,
`SwitchIntervalMs=5000`, `FanId=null`, `Pid=0`.

`ConfigStore.Load()` is fault-tolerant: missing file or parse error → defaults
(the service must never crash on bad config). `Save()` creates the
`%ProgramData%\CreaternativeMonitor` directory if needed and writes indented JSON.

`Mode.Psu` is not selectable in the UI; if it appears in a hand-edited config the
loop coerces it to `Mode.Cpu`.

## 5. Modes

| Mode | In UI? | Behavior |
|------|--------|----------|
| `cpu` (default) | Yes | CPU screen; bottom field switches **freq ⇄ fan** continuously every `SwitchIntervalMs` |
| `auto` | Yes | Cycles **cpu_freq → cpu_fan → gpu**, dwell `SwitchIntervalMs` |
| `gpu` | Yes | GPU-only screen |
| `cpu_freq` / `cpu_fan` | No (CLI only) | Static single CPU screen |
| `psu` | No (disabled) | No usable PSU data source |

`SwitchIntervalMs` is chosen from presets **3000 / 5000 / 7000** (default 5000) and
drives both the `cpu` switch cadence and the `auto` dwell.

## 6. ConfigWindow (UI)

A WPF window shown when the app starts with no args (app is `requireAdministrator`).

- **Mode** dropdown: CPU (freq⇄fan), Auto (freq→fan→gpu), GPU.
- **Switch interval** dropdown: 3s / 5s / 7s.
- **Update interval** (ms) and **°C/°F** toggle.
- **Fan** dropdown (from `LhmSensorMonitor.ListFans()`; empty on this laptop — fine).
- **Service status** line: Not installed / Running / Stopped.
- Buttons:
  - **Preview** — run `MonitorLoop` in-process with the current UI settings,
    feeding `MockDevice` + `LcdWindow`. Foreground, no service touched.
  - **Apply** — `ConfigStore.Save(...)` → install service if missing (set Automatic
    start, LocalSystem) → restart it. Updates the status line.
  - **Remove** — stop + uninstall the service.

CLI flags (`--mode --update --switch-interval --fahrenheit --fan --pid`) still work
for headless preview/automation; the service itself takes no args (reads config.json).

## 7. Service behavior

- Entry point uses `Host.CreateApplicationBuilder` + `UseWindowsService()` +
  `AddWindowsEventLog()`; registers the `Worker`.
- `Worker.ExecuteAsync`:
  1. `PawnIoBootstrap`-installed driver is assumed present (the configurator installs
     it). Create `LhmSensorMonitor` (+ selected `FanId` from config).
  2. Device acquisition with retry: loop trying `HidCoolerDevice.Open()`; on failure,
     log once and wait (e.g. 5s) then retry — forever, honoring the stop token.
  3. Once open, run `MonitorLoop.RunAsync(config, sensors, device, token)`.
  4. On device I/O error (disconnect), dispose the device and return to step 2.
- All operations honor the service stop `CancellationToken` for clean shutdown.
- Logs: start/stop, "waiting for device", device found, errors → Event Log
  (source `CreaternativeMonitor`).

## 8. Service management (`ServiceManager` in the App)

- Service name: `CreaternativeMonitor`. Display name: `Creaternative Monitor`.
- **Status / Start / Stop**: `System.ServiceProcess.ServiceController`
  (NuGet `System.ServiceProcess.ServiceController`).
- **Install**: `sc.exe create CreaternativeMonitor binPath= "<service exe>" start= auto obj= LocalSystem`
  then `sc.exe description ...`. **Uninstall**: stop, then `sc.exe delete`.
- **Service exe path resolution**: resolve `CreaternativeMonitor.Service.exe` relative
  to the running app (same publish folder in production; for dev, the App computes the
  sibling project's build output path). If not found, Apply shows a clear error.
- Apply = if not installed → install; always → `Save` config, ensure Automatic, then
  stop+start (restart) so the new config is read.

## 9. Data flow

```
ConfigWindow (UI settings)
  ├─ Preview → MonitorLoop(AppConfig) → MockDevice → LcdWindow   (foreground, dev)
  └─ Apply   → ConfigStore.Save → ServiceManager.InstallOrUpdate → restart
                                                   │
Service (boot)                                     ▼
  ConfigStore.Load → wait/retry HidCoolerDevice → MonitorLoop(AppConfig) → real cooler
```

## 10. Testing

- **Unit (`CreaternativeMonitor.Core.Tests`)**: `ConfigStore` round-trip (save→load
  equality), missing-file → defaults, corrupt-file → defaults, `ConfigPath` shape;
  `MonitorLoop` accepts `AppConfig` (existing loop tests updated to construct
  `AppConfig`). `Mode.Psu` coercion to `Cpu`.
- **Manual (needs admin)**: Apply → `sc query CreaternativeMonitor` shows `RUNNING`
  and `START_TYPE = AUTO_START`; reboot persists; service Event Log shows "waiting for
  device" on this laptop (no cooler); Remove deletes the service; Preview shows the
  mock LCD.

## 11. Constraints

- App + service both require elevation (sc.exe, LHM ring0). App keeps its
  `requireAdministrator` manifest; the service runs as **LocalSystem**.
- CPU temp/power/clock and fan need **PawnIO** (already bundled/installed by the App).
  The service relies on it being installed system-wide.
- A Windows service has **no GUI** (session 0); it drives only the real cooler. The
  mock LCD is exclusively the App's Preview path.
- This laptop has no readable fan (EC-controlled) and no physical cooler, so the
  service will idle on "waiting for device" — expected; the install/auto-start
  lifecycle is still fully verifiable.

## 12. Out of scope

Hot-reload (file-watch), tray/status app, per-user service, MSIX packaging / code
signing, CLI-driven service install, multi-device selection beyond `--pid`.

## 13. Phasing

- **P1.5a:** Core `AppConfig` + `ConfigStore` + `MonitorLoop` refactor + tests.
- **P1.5b:** `CreaternativeMonitor.Service` worker (build + install + run; idles
  without a cooler).
- **P1.5c:** `ConfigWindow` + `ServiceManager` in the App (Preview / Apply / Remove,
  status), replacing the current startup fan-only dialog.
