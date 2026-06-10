using System;

namespace CreaternativeMonitor.Core;

/// Result of parsing CLI args: the persisted settings plus the runtime-only
/// choice of driving the real cooler (not persisted).
public sealed record CliResult(AppConfig Config, bool UseRealDevice);

/// Parses the CH-gen2 CLI flags into an AppConfig (+ --real).
public static class CliParser
{
    public static CliResult Parse(string[] args)
    {
        var cfg = new AppConfig();
        bool real = false;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "-m":
                case "--mode":
                    Require(args, i);
                    var mode = ModeParser.Parse(args[++i])
                               ?? throw new ArgumentException("Invalid display mode");
                    cfg = cfg with { Mode = mode };
                    break;

                case "-u":
                case "--update":
                    Require(args, i);
                    if (!int.TryParse(args[++i], out var update) || update < 100 || update > 2000)
                        throw new ArgumentException("Update interval must be between 100 and 2000");
                    cfg = cfg with { UpdateMs = update };
                    break;

                case "--switch-interval":
                    Require(args, i);
                    if (!int.TryParse(args[++i], out var sw) || sw < 500 || sw > 60000)
                        throw new ArgumentException("Switch interval must be between 500 and 60000");
                    cfg = cfg with { SwitchIntervalMs = sw };
                    break;

                case "-f":
                case "--fahrenheit":
                    cfg = cfg with { Fahrenheit = true };
                    break;

                case "--pid":
                    Require(args, i);
                    if (!ushort.TryParse(args[++i], out var pid) || pid == 0)
                        throw new ArgumentException("Invalid PID");
                    cfg = cfg with { Pid = pid };
                    break;

                case "--fan":
                    Require(args, i);
                    cfg = cfg with { FanId = args[++i] };
                    break;

                case "--real":
                    real = true;
                    break;

                default:
                    throw new ArgumentException($"Invalid option {args[i]}");
            }
        }

        return new CliResult(cfg, real);
    }

    private static void Require(string[] args, int i)
    {
        if (i + 1 >= args.Length)
            throw new ArgumentException($"{args[i]} requires a value");
    }
}
