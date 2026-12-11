#region Usings
using SF.Engine;
using System;
using System.IO;
#endregion

namespace SF.Cli;

/// <summary>
/// Prints progress messages: information to the output's progress writer, errors to standard error.
/// </summary>
internal sealed class ConsoleProgressLog : IProgressLog
{
    private readonly TextWriter _progress;

    public ConsoleProgressLog(TextWriter progress)
    {
        _progress = progress;
    }

    /// <summary>
    /// The errors logged so far, for example objects the database could not describe.
    /// </summary>
    public int ErrorCount { get; private set; }

    public void Info(string message)
    {
        _progress.WriteLine(message);
    }

    public void Error(string message, string userMessage)
    {
        ErrorCount++;
        Console.Error.WriteLine($"ERROR: {message}");
        if(!string.IsNullOrWhiteSpace(userMessage))
            Console.Error.WriteLine($"       {userMessage}");
    }
}
