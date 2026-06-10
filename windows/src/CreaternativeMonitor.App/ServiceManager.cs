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

    /// Stable home for the service binary, next to config.json.
    public static string InstalledExePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "CreaternativeMonitor", "CreaternativeMonitor.App.exe");

    /// Single-file published exe is self-sufficient -> install a copy at the
    /// stable ProgramData path so the original can be moved or deleted.
    /// Dev (multi-file) builds need their sibling DLLs, so the service points
    /// at the exe in place. Single-file detection: the bundle extracts to a
    /// temp dir, so BaseDirectory differs from the exe's own directory.
    private static string EnsureInstalledBinary()
    {
        var current = Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot determine the running exe path.");

        var exeDir = Path.GetFullPath(Path.GetDirectoryName(current)!);
        var baseDir = Path.GetFullPath(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        var isSingleFile = !string.Equals(exeDir, baseDir, StringComparison.OrdinalIgnoreCase);
        if (!isSingleFile)
            return current;

        if (string.Equals(Path.GetFullPath(current), InstalledExePath, StringComparison.OrdinalIgnoreCase))
            return current;

        Directory.CreateDirectory(Path.GetDirectoryName(InstalledExePath)!);
        File.Copy(current, InstalledExePath, overwrite: true);
        return InstalledExePath;
    }

    public static void InstallOrUpdate()
    {
        TryStop(); // release the installed copy's file lock before overwriting
        var exe = EnsureInstalledBinary();
        // sc.exe binPath with arguments: quote the exe path inside the value.
        var binPath = $"\\\"{exe}\\\" {Program.ServiceArg}";
        if (!IsInstalled())
        {
            RunSc($"create {ServiceName} binPath= \"{binPath}\" start= auto obj= LocalSystem DisplayName= \"{DisplayName}\"");
            RunSc($"description {ServiceName} \"Feeds live sensor data to the cooler display.\"");
        }
        else
        {
            RunSc($"config {ServiceName} binPath= \"{binPath}\" start= auto obj= LocalSystem");
        }
        Start();
    }

    public static void Remove()
    {
        if (!IsInstalled()) return;
        TryStop();
        RunSc($"delete {ServiceName}");
    }

    private static void Start()
    {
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
