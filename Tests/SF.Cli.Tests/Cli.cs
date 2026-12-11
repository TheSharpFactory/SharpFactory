#region Usings
using Microsoft.Data.Sqlite;
using SF.Tests;
using System;
using System.IO;
#endregion

namespace SF.Cli.Tests;

/// <summary>
/// Runs the command line in this process, as "sharpfactory &lt;args&gt;" would, with its own home folder (settings and
/// logs) in the test folder, and returns what it wrote.
/// </summary>
internal static class Cli
{
    private const string _homeVariable = "SHARPFACTORY_HOME";

    public static CliResult Run(TestFolder folder, params string[] args)
    {
        return RunWithPassword(folder, null, args);
    }

    /// <summary>
    /// The run with <paramref name="password"/> in the password variable (null: not set).
    /// </summary>
    public static CliResult RunWithPassword(TestFolder folder, string password, params string[] args)
    {
        var previousOut = Console.Out;
        var previousError = Console.Error;
        var previousHome = Environment.GetEnvironmentVariable(_homeVariable);
        var previousPassword = Environment.GetEnvironmentVariable(ModelCommands.PasswordVariable);
        var output = new StringWriter();
        var error = new StringWriter();
        try
        {
            Console.SetOut(output);
            Console.SetError(error);
            Environment.SetEnvironmentVariable(_homeVariable, folder.Combine("home"));
            Environment.SetEnvironmentVariable(ModelCommands.PasswordVariable, password);
            var exitCode = Program.Main(args);
            return new CliResult { ExitCode = exitCode, Output = output.ToString(), Error = error.ToString() };
        }
        finally
        {
            Console.SetOut(previousOut);
            Console.SetError(previousError);
            Environment.SetEnvironmentVariable(_homeVariable, previousHome);
            Environment.SetEnvironmentVariable(ModelCommands.PasswordVariable, previousPassword);
        }
    }

    /// <summary>
    /// A SQLite file made from the script, closed and not pooled, so the command line can open it and the folder can
    /// be deleted.
    /// </summary>
    public static string CreateSqlite(TestFolder folder, string fileName, string sql)
    {
        var path = folder.Combine(fileName);
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        };

        using(var connection = new SqliteConnection(builder.ToString()))
        {
            connection.Open();
            using(var command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }
        }

        return path;
    }
}

/// <summary>
/// What one run of the command line returned and wrote.
/// </summary>
internal sealed class CliResult
{
    public int ExitCode { get; set; }
    public string Output { get; set; }
    public string Error { get; set; }
}
