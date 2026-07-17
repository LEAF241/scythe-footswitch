namespace ScytheFootswitch.Cli;

internal sealed class CommandLineOptions
{
    private readonly Dictionary<string, List<string>> _values =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _flags =
        new(StringComparer.OrdinalIgnoreCase);

    public List<string> Positionals { get; } = [];

    public static CommandLineOptions Parse(string[] args)
    {
        var parsed = new CommandLineOptions();

        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            if (!argument.StartsWith("--", StringComparison.Ordinal))
            {
                parsed.Positionals.Add(argument);
                continue;
            }

            var name = argument[2..];
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("空のオプションは指定できません。");
            }

            if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                parsed._flags.Add(name);
                continue;
            }

            if (!parsed._values.TryGetValue(name, out var values))
            {
                values = [];
                parsed._values.Add(name, values);
            }

            values.Add(args[++index]);
        }

        return parsed;
    }

    public bool HasFlag(string name) => _flags.Contains(name);

    public IReadOnlyList<string> GetValues(string name) =>
        _values.TryGetValue(name, out var values) ? values : [];

    public string? GetOptionalValue(string name)
    {
        var values = GetValues(name);
        if (values.Count > 1)
        {
            throw new ArgumentException($"--{name}は1回だけ指定してください。");
        }

        return values.Count == 1 ? values[0] : null;
    }

    public int GetRequiredInt(string name, int min, int max)
    {
        var value = GetOptionalValue(name)
            ?? throw new ArgumentException($"--{name}が必要です。");
        return ParseInt(name, value, min, max);
    }

    public int GetInt(string name, int defaultValue, int min, int max)
    {
        var value = GetOptionalValue(name);
        return value is null ? defaultValue : ParseInt(name, value, min, max);
    }

    public void RequireNoPositionals(string command)
    {
        if (Positionals.Count != 0)
        {
            throw new ArgumentException($"{command}に位置引数は指定できません。");
        }
    }

    public string RequireSinglePositional(string usage)
    {
        if (Positionals.Count != 1)
        {
            throw new ArgumentException($"使用方法: footswitchctl {usage}");
        }

        return Positionals[0];
    }

    private static int ParseInt(string name, string value, int min, int max)
    {
        if (!int.TryParse(value, out var parsed) || parsed < min || parsed > max)
        {
            throw new ArgumentException($"--{name}は{min}～{max}で指定してください。");
        }

        return parsed;
    }
}
