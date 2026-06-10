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

### Single-exe publish

The app is also the Windows service (`CreaternativeMonitor.App.exe --service`),
so the whole product — config UI + service + .NET 10 runtime + PawnIO — ships as
one self-contained file:

```
dotnet publish src/CreaternativeMonitor.App -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o publish
```

`IncludeAllContentForSelfExtract` embeds `tools/PawnIO_setup.exe` into the exe;
at runtime the bundle self-extracts and `PawnIoBootstrap` finds it under
`AppContext.BaseDirectory/tools` as usual.

On **Apply**, the app self-installs: it copies itself to
`%ProgramData%\CreaternativeMonitor\CreaternativeMonitor.App.exe` (next to
config.json) and points the service there, so the downloaded exe can be moved
or deleted afterwards. Dev (multi-file) builds skip the copy — they need their
sibling DLLs — and the service points at the build output in place.
