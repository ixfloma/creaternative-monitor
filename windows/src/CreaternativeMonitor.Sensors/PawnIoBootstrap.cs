using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace CreaternativeMonitor.Sensors;

/// Ensures the PawnIO kernel driver is present so LibreHardwareMonitor can read
/// CPU MSR sensors (temperature, package power, effective clock). The signed
/// PawnIO installer is bundled under <c>tools/PawnIO_setup.exe</c> and run once,
/// silently, on first launch. The host process must already be elevated.
///
/// PawnIO is a signed, sandboxed replacement for WinRing0 (not flagged by AV).
/// Without it, CPU usage and GPU sensors still work; CPU temp/power/clock read 0.
public static class PawnIoBootstrap
{
    private const string SetupFileName = "PawnIO_setup.exe";
    private const string LibFileName = "PawnIOLib.dll";

    private static string MarkerPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CreaternativeMonitor", "pawnio-installed.marker");

    /// Installs PawnIO if it is not already present. Returns a human-readable
    /// status string for logging — never throws.
    public static string EnsureInstalled()
    {
        if (IsInstalled())
            return "PawnIO already present.";

        var setup = Path.Combine(AppContext.BaseDirectory, "tools", SetupFileName);
        if (!File.Exists(setup))
            return $"PawnIO not present and bundled installer missing at '{setup}'. " +
                   "CPU temperature/power/clock will read 0 until PawnIO is installed.";

        try
        {
            var psi = new ProcessStartInfo(setup, "-install -silent")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var proc = Process.Start(psi);
            if (proc is null)
                return "Failed to launch the bundled PawnIO installer.";

            proc.WaitForExit();
            if (proc.ExitCode != 0)
                return $"PawnIO installer exited with code {proc.ExitCode}.";

            Directory.CreateDirectory(Path.GetDirectoryName(MarkerPath)!);
            File.WriteAllText(MarkerPath, DateTime.UtcNow.ToString("o"));
            return "PawnIO installed (first run). Reboot once if CPU sensors still read 0.";
        }
        catch (Exception ex)
        {
            return $"PawnIO install failed: {ex.Message}";
        }
    }

    /// True if a prior run installed it (marker), or PawnIOLib.dll is on disk
    /// (installed by us, Fan Control, Chocolatey, etc.).
    private static bool IsInstalled()
        => File.Exists(MarkerPath) || FindLib() is not null;

    private static string? FindLib()
    {
        var dirs = new List<string>
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PawnIO"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "PawnIO"),
            Environment.GetFolderPath(Environment.SpecialFolder.System),
        };

        var pathVar = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrEmpty(pathVar))
            dirs.AddRange(pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));

        foreach (var dir in dirs)
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), LibFileName);
                if (File.Exists(candidate))
                    return candidate;
            }
            catch
            {
                // Ignore malformed PATH entries.
            }
        }

        return null;
    }
}
