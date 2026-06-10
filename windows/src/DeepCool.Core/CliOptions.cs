namespace DeepCool.Core;

public sealed class CliOptions
{
    public Mode Mode { get; init; } = Mode.Default;
    public int UpdateMs { get; init; } = 1000;
    public bool Fahrenheit { get; init; }
    public ushort Pid { get; init; }
    public bool UseRealDevice { get; init; }
}

/// Parses a subset of the original CLI relevant to CH-gen2, plus --real.
public static class CliParser
{
    public static CliOptions Parse(string[] args)
    {
        var mode = Mode.Default;
        int update = 1000;
        bool fahrenheit = false;
        ushort pid = 0;
        bool real = false;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "-m":
                case "--mode":
                    Require(args, i);
                    mode = ModeParser.Parse(args[++i])
                           ?? throw new ArgumentException("Invalid display mode");
                    break;

                case "-u":
                case "--update":
                    Require(args, i);
                    if (!int.TryParse(args[++i], out update) || update < 100 || update > 2000)
                        throw new ArgumentException("Update interval must be between 100 and 2000");
                    break;

                case "-f":
                case "--fahrenheit":
                    fahrenheit = true;
                    break;

                case "--pid":
                    Require(args, i);
                    if (!ushort.TryParse(args[++i], out pid) || pid == 0)
                        throw new ArgumentException("Invalid PID");
                    break;

                case "--real":
                    real = true;
                    break;

                default:
                    throw new ArgumentException($"Invalid option {args[i]}");
            }
        }

        return new CliOptions
        {
            Mode = mode,
            UpdateMs = update,
            Fahrenheit = fahrenheit,
            Pid = pid,
            UseRealDevice = real,
        };
    }

    private static void Require(string[] args, int i)
    {
        if (i + 1 >= args.Length)
            throw new ArgumentException($"{args[i]} requires a value");
    }
}
