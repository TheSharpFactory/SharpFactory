#region Usings
using System;
using System.IO;
#endregion

namespace SF.Cli;

/// <summary>
/// Where a command writes. Without --json: its result and its progress on standard output. With --json: the result as
/// one JSON object on standard output, the progress on standard error, and no result text. Errors always go to standard
/// error as text.
/// </summary>
internal sealed class Output : IDisposable
{
    public const string JsonFlag = "--json";

    private Output()
    {
    }

    /// <summary>
    /// The result text; nothing is written with --json.
    /// </summary>
    public TextWriter Text { get; private set; }

    /// <summary>
    /// Progress: what the command is doing and what the engine says.
    /// </summary>
    public TextWriter Progress { get; private set; }

    /// <summary>
    /// The JSON result with --json, otherwise null.
    /// </summary>
    public JsonOutput Json { get; private set; }

    public static Output Create(CommandArgs parsed)
    {
        if(!parsed.Has(JsonFlag))
            return new Output { Text = Console.Out, Progress = Console.Out };

        return new Output { Text = TextWriter.Null, Progress = Console.Error, Json = new JsonOutput() };
    }

    /// <summary>
    /// Writes the JSON result, when there is one. Called once the command has succeeded: a failure writes no JSON.
    /// </summary>
    public void End()
    {
        Json?.End();
    }

    public void Dispose()
    {
        Json?.Dispose();
    }
}
