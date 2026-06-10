; Inno Setup script for Creaternative Monitor.
; Build with: installer\build-installer.ps1 (publishes the app, then runs ISCC).
;
; The installer — not the app — places the binaries in Program Files, installs
; the PawnIO kernel driver, and registers the Windows service. The app copying
; itself + creating a service at runtime is the behavior pattern antivirus
; heuristics flag as a dropper; a signed-framework installer doing the same
; steps is the pattern they expect from legitimate software.

#define MyAppName "Creaternative Monitor"
#define MyAppVersion "0.1.0"
#define MyAppExeName "CreaternativeMonitor.App.exe"
#define SvcName "CreaternativeMonitor"
#define PublishDir "..\publish"

[Setup]
AppId={{9C1B7A52-3F0E-4D7B-9B6A-2D54C8E1F0A3}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=ixfloma
AppContact=erzapahlawan@gmail.com
DefaultDirName={autopf}\{#MyAppName}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
DisableProgramGroupPage=yes
WizardStyle=modern
SolidCompression=yes
Compression=lzma2
OutputDir=output
OutputBaseFilename=CreaternativeMonitor-Setup-{#MyAppVersion}
UninstallDisplayIcon={app}\{#MyAppExeName}
CloseApplications=yes

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"

[Run]
; Signed kernel driver LibreHardwareMonitor needs for CPU MSR sensors. Skipped
; if the publish output was built without tools\PawnIO_setup.exe dropped in.
Filename: "{app}\tools\PawnIO_setup.exe"; Parameters: "-install -silent"; \
    StatusMsg: "Installing PawnIO sensor driver..."; \
    Flags: runhidden waituntilterminated; Check: PawnIoBundled
; (Re)register the background service. sc failures (e.g. "service does not
; exist" on first install) are ignored by [Run], which is what we want for the
; stop/delete cleanup pair.
Filename: "{sys}\sc.exe"; Parameters: "stop {#SvcName}"; Flags: runhidden
Filename: "{sys}\sc.exe"; Parameters: "delete {#SvcName}"; Flags: runhidden
Filename: "{sys}\sc.exe"; Parameters: "create {#SvcName} binPath= ""\""{app}\{#MyAppExeName}\"" --service"" start= auto obj= LocalSystem DisplayName= ""{#MyAppName}"""; Flags: runhidden
Filename: "{sys}\sc.exe"; Parameters: "description {#SvcName} ""Feeds live sensor data to the cooler display."""; Flags: runhidden
Filename: "{sys}\sc.exe"; Parameters: "start {#SvcName}"; Flags: runhidden
Filename: "{app}\{#MyAppExeName}"; Description: "Open {#MyAppName} configuration"; Flags: postinstall nowait skipifsilent

[UninstallRun]
Filename: "{sys}\sc.exe"; Parameters: "stop {#SvcName}"; Flags: runhidden; RunOnceId: "StopSvc"
Filename: "{sys}\sc.exe"; Parameters: "delete {#SvcName}"; Flags: runhidden; RunOnceId: "DelSvc"
; PawnIO is left installed: it is a shared component other monitoring tools
; (Fan Control, HWiNFO setups) may rely on. config.json in ProgramData is also
; kept so settings survive a reinstall.

[Code]
function PawnIoBundled: Boolean;
begin
  Result := FileExists(ExpandConstant('{app}\tools\PawnIO_setup.exe'));
end;
