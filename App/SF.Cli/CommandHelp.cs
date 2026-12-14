#region Usings
using System;
using System.Collections.Generic;
using System.IO;
#endregion

namespace SF.Cli;

/// <summary>
/// One command's help: the line that shows how to call it, a one-line summary for the usage, and the full text for
/// "sharpfactory help &lt;command&gt;" (or "&lt;command&gt; --help").
/// </summary>
internal sealed class CommandHelp
{
    public string Name { get; set; }
    public string Synopsis { get; set; }
    public string Summary { get; set; }
    public string[] Details { get; set; }

    private static readonly string[] _connection =
    {
        "Connection:",
        "  --sqlite <file>                 a SQLite database file",
        "  --server <name>                 a SQL Server (Windows authentication without --user)",
        "  --database <name>               the SQL Server database",
        "  --user <login>                  a SQL Server login; its password is read from the " + ModelCommands.PasswordVariable,
        "                                  environment variable, never from the command line",
    };

    private static readonly string[] _objects =
    {
        "Objects:",
        "  --all                           every table, view, procedure, function and sequence",
        "  --objects <Schema.Name,...>     the named ones (SQLite's schema is Main): --objects Sales.Customer,Sales.Order",
    };

    private static readonly string[] _settings =
    {
        "Settings:",
        "  --root-namespace <name>                      the namespace every generated one starts with",
        "  --dependencies-folder <name>                 the solution folder of the generated projects (Dependencies)",
        "  --root-namespace-in-project-names yes|no     project names start with the root namespace (yes)",
        "  --indent <n>                                 spaces per indent level (4)",
    };

    private static readonly string[] _outputSettings =
    {
        "  --system-text-json yes|no                    a System.Text.Json source generation context per database (no)",
        "  --optimize-json yes|no                       short JSON property names, kept in the model file (no)",
        "  --typescript <folder>|yes|no                 an interface per table and view, written in the folder (no). The folder",
        "                                               starts at the solution's folder, like the dependencies folder:",
        "                                               --typescript web/src/models. yes: the folder set before, or one beside",
        "                                               the projects",
        "  --dotnet 10|11                               the .NET version of the generated projects (10)",
    };

    private static readonly string[] _json =
    {
        "  --json                          the result as one JSON object on standard output (progress on standard error)",
    };

    /// <summary>
    /// Every command, in the order the usage shows them.
    /// </summary>
    public static List<CommandHelp> GetAll()
    {
        return new List<CommandHelp>
        {
            new CommandHelp
            {
                Name = "new",
                Synopsis = "sharpfactory new <model.edmj> <model name> <connection> <objects> --root-namespace <name> [settings] [--json]",
                Summary = "Creates a model file with its first model (the app's New).",
                Details = Join(_connection, _objects, _settings, _outputSettings, _json, new[]
                {
                    "--root-namespace is required: every generated namespace starts with it.",
                    "The file must not exist; its folder is created when missing. Nothing is written when a check fails.",
                    "Example: sharpfactory new shop.edmj Shop --sqlite shop.db --all --root-namespace ShopApp",
                    "Example: sharpfactory new shop.edmj Shop --server localhost --database Shop --all --root-namespace ShopApp",
                    "         --dependencies-folder DataAccess --system-text-json yes --typescript web/src/models",
                }),
            },
            new CommandHelp
            {
                Name = "add",
                Synopsis = "sharpfactory add <model.edmj> <model name> <connection> <objects> [--json]",
                Summary = "Adds a model to the file (the app's Add model). A file has one database type.",
                Details = Join(_connection, _objects, _json, new[]
                {
                    "Example: sharpfactory add shop.edmj Reports --server localhost --database Reports --objects dbo.Sales",
                }),
            },
            new CommandHelp
            {
                Name = "remove",
                Synopsis = "sharpfactory remove <model.edmj> <model name> [--json]",
                Summary = "Takes a model out of the file (the app's Delete model). The database is not changed.",
                Details = _json,
            },
            new CommandHelp
            {
                Name = "databases",
                Synopsis = "sharpfactory databases --server <name> [--user <login>] [--json]",
                Summary = "Lists a SQL Server's databases (the Connect step's list).",
                Details = Join(new[] { "The login's password is read from the " + ModelCommands.PasswordVariable + " environment variable." }, _json),
            },
            new CommandHelp
            {
                Name = "objects",
                Synopsis = "sharpfactory objects <model.edmj> [--model <name>] [--available] [--json]   or: objects <connection> [--json]",
                Summary = "Lists each model's objects, or a database's objects before there is a model.",
                Details = Join(new[]
                {
                    "  --model <name>                  only this model",
                    "  --available                     read the database: every object it has, and whether the model has it",
                    "                                  (the Update wizard's Choose objects); update --add brings one in",
                    "With a connection instead of a model file, the database's objects (the Add wizard's Choose objects):",
                }, _connection, _json),
            },
            new CommandHelp
            {
                Name = "show",
                Synopsis = "sharpfactory show <model.edmj> <Schema.Name> [--model <name>] [--json]",
                Summary = "Shows an object: its C# name, keys, columns, parameters and what it returns.",
                Details = Join(new[] { "  --model <name>                  only this model" }, _json),
            },
            new CommandHelp
            {
                Name = "settings",
                Synopsis = "sharpfactory settings <model.edmj> [settings] [--system-text-json yes|no] [--optimize-json yes|no] [--typescript <folder>|yes|no] [--dotnet 10|11] [--json]",
                Summary = "Shows the settings every model shares; options set them and save the file.",
                Details = Join(_settings, _outputSettings, _json, new[] { "Nothing is saved when a value is wrong." }),
            },
            new CommandHelp
            {
                Name = "layers",
                Synopsis = "sharpfactory layers <model.edmj> [--model <name>] [--layer <key> [--project <name>] [--namespace <name>]] [--json]",
                Summary = "Shows every layer's project and namespace; --layer sets one and saves the file.",
                Details = Join(new[]
                {
                    "  --model <name>                  only this model (needed to set a model layer when the file has more)",
                    "  --layer <key>                   the layer to set, by the key the list shows (entities, query, ...)",
                    "  --project <name>                its project",
                    "  --namespace <name>              its namespace",
                }, _json),
            },
            new CommandHelp
            {
                Name = "update",
                Synopsis = "sharpfactory update <model.edmj> [--model <name>] [--add <Schema.Name,...>] [--remove <Schema.Name,...>] [--check] [--json]",
                Summary = "Reads the models again from their databases and saves the file; --add/--remove change the objects.",
                Details = Join(new[]
                {
                    "Objects the database no longer has drop out of the model.",
                    "  --model <name>                  only this model (needed for --add and --remove when the file has more)",
                    "  --add <Schema.Name,...>         bring these database objects into the model",
                    "  --remove <Schema.Name,...>      take these objects out of the model",
                    "  --check                         save nothing; exit code 1 when a model would change (for builds)",
                }, _json),
            },
            new CommandHelp
            {
                Name = "sync",
                Synopsis = "sharpfactory sync <model.edmj> <solution.sln|.slnx> [--preview] [--files] [--json]",
                Summary = "Generates the code into the solution, created when missing (the app's Sync).",
                Details = Join(new[]
                {
                    "  --preview                       write nothing: say what the sync would do",
                    "  --files                         list each file added, changed or deleted",
                }, _json),
            },
            new CommandHelp
            {
                Name = "generate",
                Synopsis = "sharpfactory generate <model.edmj> <output folder> [--json]",
                Summary = "Generates every file into a folder, one subfolder per project, without project files.",
                Details = _json,
            },
            new CommandHelp
            {
                Name = "info",
                Synopsis = "sharpfactory info <model.edmj> [--json]",
                Summary = "Shows the file's settings and each model's database and object counts.",
                Details = _json,
            },
            new CommandHelp
            {
                Name = "self-update",
                Synopsis = "sharpfactory self-update [--check] [--json]",
                Summary = "Installs the newest release of the command line over this copy (a light copy stays light).",
                Details = Join(new[]
                {
                    "  --check                         install nothing; exit code 1 when a newer version is out",
                    "The download must match the release's checksums, signed with The Sharp Factory's key; a failure leaves",
                    "this copy as it was. The copy in the app's download is updated by the app.",
                }, _json),
            },
            new CommandHelp
            {
                Name = "help",
                Synopsis = "sharpfactory help [<command>] [--json]",
                Summary = "Shows this list, or everything about one command (also: <command> --help).",
                Details = Array.Empty<string>(),
            },
            new CommandHelp
            {
                Name = "--version",
                Synopsis = "sharpfactory --version [--json]",
                Summary = "Shows the version.",
                Details = Array.Empty<string>(),
            },
        };
    }

    /// <summary>
    /// The command named <paramref name="name"/>, or null.
    /// </summary>
    public static CommandHelp Find(string name)
    {
        foreach(var help in GetAll())
        {
            //"version" is also "--version"
            if(string.Equals(help.Name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(help.Name, "--" + name, StringComparison.OrdinalIgnoreCase))
                return help;
        }

        return null;
    }

    /// <summary>
    /// The command as an object in the "commands" array of help --json.
    /// </summary>
    public void WriteJson(JsonOutput json)
    {
        json.Writer.WriteStartObject();
        json.Writer.WriteString("name", Name);
        json.Writer.WriteString("synopsis", Synopsis);
        json.Writer.WriteString("summary", Summary);
        json.WriteStrings("details", Details);
        json.Writer.WriteEndObject();
    }

    /// <summary>
    /// The usage: every command's synopsis and summary, and the exit codes.
    /// </summary>
    public static void WriteUsage(TextWriter writer, string version)
    {
        writer.WriteLine($"The Sharp Factory {version}");
        foreach(var help in GetAll())
        {
            writer.WriteLine("  " + help.Synopsis);
            writer.WriteLine("      " + help.Summary);
        }

        writer.WriteLine("Exit codes: 0 done, 1 failed (or update --check: a model would change), 2 wrong command line.");
        writer.WriteLine("sharpfactory help <command> shows a command's options.");
    }

    /// <summary>
    /// Everything about one command.
    /// </summary>
    public void Write(TextWriter writer)
    {
        writer.WriteLine(Synopsis);
        writer.WriteLine(Summary);
        foreach(var line in Details)
            writer.WriteLine(line);
    }

    private static string[] Join(params string[][] parts)
    {
        var result = new List<string>();
        foreach(var part in parts)
            result.AddRange(part);

        return result.ToArray();
    }
}
