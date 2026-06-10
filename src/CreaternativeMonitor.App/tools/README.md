# Bundled tools

## PawnIO_setup.exe

Place the official **PawnIO** installer here, named exactly `PawnIO_setup.exe`.

- Download: https://pawnio.eu/  (or `choco install pawnio`)
- Source / license (GPLv2): https://github.com/namazso/PawnIO

On first launch, `CreaternativeMonitor.App` (running elevated) checks whether PawnIO is
installed and, if not, runs this installer silently:

```
PawnIO_setup.exe -install -silent
```

PawnIO is the signed, sandboxed kernel driver that lets LibreHardwareMonitor read
CPU MSR sensors (temperature, package power, effective clock). Without it the app
still runs — CPU usage and all GPU sensors work — but CPU temp/power/clock read 0.

### Why it isn't committed

The installer is a multi-MB GPLv2 binary, so it is git-ignored
(`src/CreaternativeMonitor.App/tools/*.exe`). Drop your own copy here. If you choose to
commit it for offline/reproducible builds, also include PawnIO's license and a
link to its source to satisfy GPLv2 redistribution.

### Build wiring

`CreaternativeMonitor.App.csproj` copies `tools/PawnIO_setup.exe` to the output's
`tools/` folder when the file exists, so the running app finds it next to the exe.

### Shipping

The app is also the Windows service (`CreaternativeMonitor.App.exe --service`).
The product ships as an **Inno Setup installer** — build it with
`installer\build-installer.ps1`, which publishes a plain multi-file
self-contained build and packs it together with `tools/PawnIO_setup.exe`.

The installer (not the app) places the binaries under Program Files, installs
PawnIO, and registers + starts the service. Earlier builds did all of that from
inside the app at runtime (self-copy to ProgramData + `sc create` + silent
driver install) — exactly the dropper behavior pattern antivirus heuristics
flag, and Kaspersky did. Single-file self-extracting publish was dropped for
the same reason: it looks like a packer. Don't reintroduce either.

On **Apply**, the app only saves config.json and (re)points the service at the
running exe — the installed Program Files copy normally, or the build output
in place for dev runs. `PawnIoBootstrap` remains as a fallback for dev runs
without the installer; it no-ops when PawnIO is already present.
