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

    /// Locates CreaternativeMonitor.Service.exe next to the app (published) or in
    /// the sibling project's build output (dev).
    public static string ResolveServiceExe()
    {
        var local = Path.Combine(AppContext.BaseDirectory, "CreaternativeMonitor.Service.exe");
        if (File.Exists(local)) return local;

        var baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        var net = Path.GetFileName(baseDir);                                  // net10.0-windows
        var cfg = Path.GetFileName(Path.GetDirectoryName(baseDir)!);          // Debug | Release
        var srcRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", ".."));  // ...\src
        var dev = Path.Combine(srcRoot, "CreaternativeMonitor.Service", "bin", cfg, net,
            "CreaternativeMonitor.Service.exe");
        if (File.Exists(dev)) return dev;

        throw new FileNotFoundException(
            "CreaternativeMonitor.Service.exe not found. Build the service project first.\n" +
            $"Looked in:\n{local}\n{dev}");
    }

    public static void InstallOrUpdate()
    {
        var exe = ResolveServiceExe();
        if (!IsInstalled())
        {
            RunSc($"create {ServiceName} binPath= \"{exe}\" start= auto obj= LocalSystem DisplayName= \"{DisplayName}\"");
            RunSc($"description {ServiceName} \"Feeds live sensor data to the cooler display.\"");
        }
        else
        {
            RunSc($"config {ServiceName} binPath= \"{exe}\" start= auto obj= LocalSystem");
        }
        Restart();
    }

    public static void Remove()
    {
        if (!IsInstalled()) return;
        TryStop();
        RunSc($"delete {ServiceName}");
    }

    public static void Restart()
    {
        TryStop();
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
