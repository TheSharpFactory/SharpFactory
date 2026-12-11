#region Usings
using System;
using System.Collections.Generic;
#endregion

namespace SF.Cli;

/// <summary>
/// One command's arguments: the positional ones (a model file, a name) and the options, "--name" alone (a flag) or
/// "--name value". Options can come anywhere after the command and are compared without regard to case. An option
/// the command does not take, a value option without its value or given twice, or one positional argument too many is
/// an error: a misspelled option must never run the command without it. A flag given twice is the flag.
/// </summary>
internal sealed class CommandArgs
{
    private readonly List<string> _flags = new List<string>();
    private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private CommandArgs()
    {
    }

    /// <summary>
    /// The arguments after the command that are not options, in order.
    /// </summary>
    public List<string> Positional { get; } = new List<string>();

    /// <summary>
    /// What is wrong with the arguments, for standard error; null when they are fine.
    /// </summary>
    public string Error { get; private set; }

    /// <summary>
    /// Reads <paramref name="args"/> after the command (args[0]). <paramref name="minPositional"/> to
    /// <paramref name="maxPositional"/> positional arguments are expected.
    /// </summary>
    public static CommandArgs Parse(string[] args, int minPositional, int maxPositional, string[] flags, string[] valueOptions)
    {
        var result = new CommandArgs();
        for(var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            if(!arg.StartsWith("--", StringComparison.Ordinal))
            {
                if(result.Positional.Count == maxPositional)
                    return result.Fail($"Unexpected argument: {arg}");

                result.Positional.Add(arg);
                continue;
            }

            if(Contains(flags, arg))
            {
                result._flags.Add(arg);
                continue;
            }

            if(!Contains(valueOptions, arg))
                return result.Fail($"Unexpected argument: {arg}");

            if(i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                return result.Fail($"{arg} needs a value.");

            if(result._values.ContainsKey(arg))
                return result.Fail($"{arg} is given twice.");

            result._values[arg] = args[i + 1];
            i++;
        }

        if(result.Positional.Count < minPositional)
            return result.Fail(null);

        return result;
    }

    /// <summary>
    /// True when the flag was given.
    /// </summary>
    public bool Has(string flag)
    {
        foreach(var given in _flags)
        {
            if(string.Equals(given, flag, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>
    /// The option's value, or null when it was not given.
    /// </summary>
    public string Value(string option)
    {
        return _values.TryGetValue(option, out var value) ? value : null;
    }

    /// <summary>
    /// True when the value option was given.
    /// </summary>
    public bool HasValue(string option)
    {
        return _values.ContainsKey(option);
    }

    /// <summary>
    /// The positional argument at <paramref name="index"/>, or null when there are fewer.
    /// </summary>
    public string At(int index)
    {
        return index < Positional.Count ? Positional[index] : null;
    }

    private CommandArgs Fail(string error)
    {
        //an empty error is "arguments are missing": the usage says which
        Error = error ?? "";
        return this;
    }

    private static bool Contains(string[] names, string arg)
    {
        foreach(var name in names)
        {
            if(string.Equals(name, arg, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
