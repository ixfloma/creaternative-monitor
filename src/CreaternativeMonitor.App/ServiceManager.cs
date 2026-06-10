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

    /// Pre-installer builds copied the running exe here and registered it as
    /// the service. ProgramData's default ACLs let non-admin users pre-create
    /// files/folders they then own (a SYSTEM binary-planting vector), and the
    /// self-copy + service-create pattern is what antivirus heuristics flag as
    /// a dropper. The setup program now owns binary placement (Program Files);
    /// here we only clean up any leftover from old versions.
    private static string LegacyExePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "CreaternativeMonitor", "CreaternativeMonitor.App.exe");

    /// Points the service at the running exe, wherever it is: the installer's
    /// Program Files location normally, or the build output for dev runs.
    public static void InstallOrUpdate()
    {
        var exe = Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot determine the running exe path.");
        TryStop();
        try { File.Delete(LegacyExePath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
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
        try { File.Delete(LegacyExePath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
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
