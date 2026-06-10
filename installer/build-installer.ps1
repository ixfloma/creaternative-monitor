# Publishes the app and builds the Inno Setup installer.
# Requires Inno Setup 6 (https://jrsoftware.org/isinfo.php or `winget install JRSoftware.InnoSetup`).
#
# Deliberately a plain multi-file publish: no PublishSingleFile, no
# IncludeAllContentForSelfExtract. A compressed self-extracting bundle that
# unpacks itself to temp at runtime looks like a packer to antivirus engines;
# the installer is the single downloadable file now.

$ErrorActionPreference = 'Stop'
$windows = Split-Path $PSScriptRoot -Parent

dotnet publish "$windows\src\CreaternativeMonitor.App" -c Release -r win-x64 `
    --self-contained true -o "$windows\publish"
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit $LASTEXITCODE)." }

if (-not (Test-Path "$windows\publish\tools\PawnIO_setup.exe")) {
    Write-Warning ("tools\PawnIO_setup.exe not in the publish output - the installer will skip the " +
        "PawnIO driver and CPU temp/power/clock will read 0. See src\CreaternativeMonitor.App\tools\README.md.")
}

$iscc = Get-Command iscc.exe -ErrorAction SilentlyContinue
if ($null -eq $iscc) {
    $candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
    )
    $isccPath = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if ($null -eq $isccPath) { throw 'ISCC.exe not found. Install Inno Setup 6.' }
} else {
    $isccPath = $iscc.Source
}

& $isccPath "$PSScriptRoot\CreaternativeMonitor.iss"
if ($LASTEXITCODE -ne 0) { throw "ISCC failed (exit $LASTEXITCODE)." }

Write-Host "Installer written to $PSScriptRoot\output\"
