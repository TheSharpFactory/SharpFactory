#region Usings
using SF.Engine;
using SF.Models;
using SF.Sqlite;
using SF.Utils;
using System;
using System.Collections.Generic;
using System.IO;
#endregion

namespace SF.Cli;

/// <summary>
/// The commands that make and change a model file, as the app's New and Add wizards and its Delete model do:
/// new, add, remove, and databases (the Connect step's list of a server's databases).
/// </summary>
internal static class ModelCommands
{
    /// <summary>
    /// The environment variable that holds the SQL Server login's password: a password on the command line would show
    /// in the process list and the shell's history.
    /// </summary>
    public const string PasswordVariable = "SHARPFACTORY_PASSWORD";

    private const string _yes = "yes";
    private const string _no = "no";

    internal static readonly string[] ConnectionOptions = { "--sqlite", "--server", "--database", "--user" };

    public const string MissingRootNamespace = "Missing root namespace (the default namespace of the generated code): add --root-namespace <name>, for example --root-namespace ShopApp.";

    /// <summary>
    /// sharpfactory new &lt;model.edmj&gt; &lt;model name&gt; &lt;connection&gt; &lt;objects&gt; [settings]: a new model file with its
    /// first model, as the app's New does.
    /// </summary>
    public static int New(string[] args)
    {
        var valueOptions = Join(Join(ConnectionOptions, new[] { "--objects", "--root-namespace", "--dependencies-folder", "--indent", "--root-namespace-in-project-names" }), FileCommands.OutputOptions);
        var parsed = CommandArgs.Parse(args, 2, 2, new[] { "--all", Output.JsonFlag }, valueOptions);
        if(parsed.Error != null)
            return Program.ArgumentError(parsed.Error);

        var modelFile = parsed.At(0);
        if(File.Exists(modelFile))
        {
            Console.Error.WriteLine($"The file already exists: {modelFile}. Use add to add a model to it.");
            return 1;
        }

        var indentProblem = ModelValidation.ValidateIndentSize(parsed.Value("--indent") ?? "4", out var indent);
        if(indentProblem != null)
            return Program.ArgumentError($"--indent: {indentProblem}");

        if(!ReadYesNo(parsed, "--root-namespace-in-project-names", true, out var useRootNamespace))
            return Program.ArgumentError("--root-namespace-in-project-names takes yes or no.");

        //every generated namespace starts with it (the app's New asks for it too)
        var rootNamespace = ModelValidation.CleanName(parsed.Value("--root-namespace"));
        if(string.IsNullOrEmpty(rootNamespace))
            return Program.ArgumentError(MissingRootNamespace);

        var container = ModelBuilder.CreateContainer(rootNamespace, parsed.Value("--dependencies-folder") ?? "Dependencies", indent, useRootNamespace);
        var outputProblem = FileCommands.ApplyOutputSettings(container.CommonSettings, parsed);
        if(outputProblem != null)
            return outputProblem.Value;

        return AddModel(container, modelFile, parsed);
    }

    /// <summary>
    /// sharpfactory add &lt;model.edmj&gt; &lt;model name&gt; &lt;connection&gt; &lt;objects&gt;: adds a model to the file, as the app's
    /// Add model does.
    /// </summary>
    public static int Add(string[] args)
    {
        var parsed = CommandArgs.Parse(args, 2, 2, new[] { "--all", Output.JsonFlag }, Join(ConnectionOptions, new[] { "--objects" }));
        if(parsed.Error != null)
            return Program.ArgumentError(parsed.Error);

        var modelFile = parsed.At(0);
        var container = Program.LoadModel(modelFile);
        if(container == null)
            return Program.LoadFailedCode(modelFile);

        return AddModel(container, modelFile, parsed);
    }

    /// <summary>
    /// sharpfactory remove &lt;model.edmj&gt; &lt;model name&gt;: takes the model out of the file, as the app's Delete model does.
    /// The database is not changed.
    /// </summary>
    public static int Remove(string[] args)
    {
        var parsed = CommandArgs.Parse(args, 2, 2, new[] { Output.JsonFlag }, Array.Empty<string>());
        if(parsed.Error != null)
            return Program.ArgumentError(parsed.Error);

        var modelFile = parsed.At(0);
        var container = Program.LoadModel(modelFile);
        if(container == null)
            return Program.LoadFailedCode(modelFile);

        var model = Program.FindModel(container, parsed.At(1));
        if(model == null)
        {
            Console.Error.WriteLine($"No model named {parsed.At(1)} in {modelFile}");
            return 2;
        }

        container.Models.Remove(model);
        ModelUtils.Save(container, modelFile);
        using(var output = Output.Create(parsed))
        {
            output.Text.WriteLine($"Removed model {model.Name} from {modelFile} (the database is not changed)");
            if(output.Json != null)
            {
                output.Json.Writer.WriteString("file", Path.GetFullPath(modelFile));
                output.Json.Writer.WriteString("removed", model.Name);
            }

            output.End();
        }

        return 0;
    }

    /// <summary>
    /// sharpfactory databases --server &lt;name&gt; [--user &lt;login&gt;]: the server's databases, one per line, as the app's
    /// Connect step lists them.
    /// </summary>
    public static int Databases(string[] args)
    {
        var parsed = CommandArgs.Parse(args, 0, 0, new[] { Output.JsonFlag }, new[] { "--server", "--user" });
        if(parsed.Error != null)
            return Program.ArgumentError(parsed.Error);

        if(parsed.Value("--server") == null)
            return Program.ArgumentError("Give --server <name>.");

        var conInfo = CreateSqlServerConnection(parsed);
        var problem = ModelValidation.ValidateServerInfo(conInfo);
        if(problem != null)
        {
            Console.Error.WriteLine(Explain(problem));
            return 1;
        }

        if(!DbModelUtils.ValidateConnectionInfo(conInfo, out var reason))
        {
            Console.Error.WriteLine($"Unable to connect to {conInfo.Server}: {reason}");
            return 1;
        }

        var databases = DbModelUtils.GetAvailableDatabases(conInfo);
        using(var output = Output.Create(parsed))
        {
            foreach(var database in databases)
                output.Text.WriteLine(database);

            if(output.Json != null)
            {
                output.Json.Writer.WriteString("server", conInfo.Server);
                output.Json.WriteStrings("databases", databases);
            }

            output.End();
        }

        return 0;
    }

    /// <summary>
    /// The steps of the wizards' Connect, Choose objects and Build: checks the name and the connection, reads the
    /// database, chooses the objects, builds the model and saves the file with it.
    /// </summary>
    private static int AddModel(ModelContainer container, string modelFile, CommandArgs parsed)
    {
        var all = parsed.Has("--all");
        var names = parsed.Value("--objects");
        if(all == (names != null) || (names != null && SplitNames(names).Count == 0))
            return Program.ArgumentError("Give --all, or --objects with the objects' names: --objects Sales.Customer,Sales.Order");

        var conInfo = ReadConnection(parsed, out var connectionError);
        if(conInfo == null)
            return Program.ArgumentError(connectionError);

        var modelName = ModelValidation.Trim(parsed.At(1));
        var errors = ModelValidation.ValidateNewModel(container, null, modelName, conInfo);
        if(errors.Count > 0)
        {
            foreach(var error in errors)
                Console.Error.WriteLine(Explain(error));

            return 1;
        }

        var source = (IModelSource)ModelReaders.Instance;
        if(!source.ValidateConnection(conInfo, out var reason))
        {
            Console.Error.WriteLine($"Database not found or failed to connect: {reason}");
            return 1;
        }

        using(var output = Output.Create(parsed))
        {
            return BuildModel(container, modelFile, parsed, conInfo, modelName, output);
        }
    }

    /// <summary>
    /// Reads the database, chooses the objects, builds the model and saves the file with it.
    /// </summary>
    private static int BuildModel(ModelContainer container, string modelFile, CommandArgs parsed, ConnectionInfo conInfo, string modelName, Output output)
    {
        var source = (IModelSource)ModelReaders.Instance;
        var all = parsed.Has("--all");
        var names = parsed.Value("--objects");
        output.Progress.WriteLine($"Reading {Program.DescribeSource(conInfo)}");
        var categories = source.Read(conInfo);
        //the records of the chosen objects left out because their names are not supported (with --all, every one)
        var notSupported = new List<string>();
        if(all)
        {
            ObjectSelection.SelectAll(categories);
        }
        else
        {
            var notFound = new List<string>();
            foreach(var name in ObjectSelection.Select(categories, SplitNames(names), true))
            {
                var record = ObjectSelection.FindRecordByName(categories.NotSupported, name);
                if(record == null)
                    notFound.Add(name);
                else if(!notSupported.Contains(record))
                    notSupported.Add(record);
            }

            if(notFound.Count > 0)
            {
                Console.Error.WriteLine("Not in the database: " + string.Join(", ", notFound) + ". The objects command with the same connection lists what it has.");
                return 1;
            }
        }

        var chosen = ObjectSelection.SelectedNames(categories);
        if(chosen.Count == 0)
        {
            //with --all, the database's objects are all not supported, or it has none
            if(all)
                notSupported.AddRange(categories.NotSupported);

            if(notSupported.Count == 0)
            {
                Console.Error.WriteLine("The database has no tables, views, procedures, functions or sequences to choose.");
                return 1;
            }

            WriteLeftOut(Console.Error, notSupported, new List<string>());
            Console.Error.WriteLine("None of the chosen objects can be used, so nothing was saved.");
            return 1;
        }

        //as the app's Build step: objects the database could not describe, or whose names are not supported, are left
        //out of the model, which is kept when it has any object
        var log = new ConsoleProgressLog(output.Progress);
        var records = new List<string>();
        var model = source.Populate(modelName, conInfo, Defaults.ModelLayers(), categories, log, records);
        var inModel = new HashSet<string>(ModelUpdater.ObjectNames(model), StringComparer.OrdinalIgnoreCase);
        var leftOut = new List<string>();
        foreach(var name in chosen)
        {
            if(inModel.Contains(name))
                continue;

            var record = ObjectSelection.FindRecord(records, name);
            if(record == null)
                leftOut.Add(name);
            else if(!all && !notSupported.Contains(record))
                notSupported.Add(record);
        }

        if(all)
            notSupported.AddRange(records);

        if(inModel.Count == 0)
        {
            WriteLeftOut(Console.Error, notSupported, leftOut);
            Console.Error.WriteLine("None of the chosen objects can be used, so nothing was saved.");
            return 1;
        }

        container.Models.Add(model);

        var folder = Path.GetDirectoryName(Path.GetFullPath(modelFile));
        Directory.CreateDirectory(folder);
        ModelUtils.Save(container, modelFile);
        output.Text.WriteLine($"Added model {model.Name} to {modelFile}: {Program.Describe(model)}");
        WriteLeftOut(output.Text, notSupported, leftOut);
        if(log.ErrorCount > 0)
            Console.Error.WriteLine("Some objects could not be read and are not in the model (the errors above; the details are in the error log).");

        if(output.Json != null)
        {
            output.Json.Writer.WriteString("file", Path.GetFullPath(modelFile));
            output.Json.Writer.WriteStartObject("model");
            output.Json.Writer.WriteString("name", model.Name);
            output.Json.WriteDatabase(model.ConInfo);
            output.Json.WriteCounts(model);
            output.Json.WriteObjectNames("objects", ModelUpdater.ObjectNames(model));
            output.Json.Writer.WriteEndObject();
            output.Json.WriteObjectNames("leftOut", leftOut);
            output.Json.WriteStrings("notSupported", notSupported);
            output.Json.Writer.WriteBoolean("allObjectsRead", log.ErrorCount == 0 && leftOut.Count == 0 && notSupported.Count == 0);
        }

        output.End();
        return 0;
    }

    /// <summary>
    /// The chosen objects that are not in the model, as update writes them: the ones whose names are not supported,
    /// and the ones left out because they could not be read.
    /// </summary>
    private static void WriteLeftOut(TextWriter text, List<string> notSupported, List<string> leftOut)
    {
        foreach(var name in leftOut)
            text.WriteLine($"   left out: {name}");

        foreach(var record in notSupported)
            text.WriteLine("   not supported: " + record);
    }

    /// <summary>
    /// The connection from --sqlite &lt;file&gt;, or --server, --database and --user (the password from
    /// <see cref="PasswordVariable"/>); null with <paramref name="error"/> set when the options do not make one.
    /// </summary>
    internal static ConnectionInfo ReadConnection(CommandArgs parsed, out string error)
    {
        error = null;
        var sqlite = parsed.Value("--sqlite");
        if(sqlite != null)
        {
            if(string.IsNullOrWhiteSpace(sqlite))
            {
                error = "Give the SQLite file: --sqlite <file>.";
                return null;
            }

            if(parsed.HasValue("--server") || parsed.HasValue("--database") || parsed.HasValue("--user"))
            {
                error = "--sqlite takes no --server, --database or --user.";
                return null;
            }

            return SqliteModelBuilder.CreateConnectionInfo(sqlite.Trim());
        }

        if(!parsed.HasValue("--server"))
        {
            error = "Give the database: --sqlite <file>, or --server <name> --database <name> [--user <login>].";
            return null;
        }

        var conInfo = CreateSqlServerConnection(parsed);
        conInfo.Database = ModelValidation.Trim(parsed.Value("--database"));
        return conInfo;
    }

    /// <summary>
    /// A SQL Server connection without a database: Windows authentication, or the --user login with the password from
    /// <see cref="PasswordVariable"/>.
    /// </summary>
    private static ConnectionInfo CreateSqlServerConnection(CommandArgs parsed)
    {
        var user = EmptyToNull(ModelValidation.Trim(parsed.Value("--user")));
        return new ConnectionInfo
        {
            Server = ModelValidation.Trim(parsed.Value("--server")),
            User = user,
            //a password is used as given: spaces at either end can be part of it
            Password = user == null ? null : EmptyToNull(Environment.GetEnvironmentVariable(PasswordVariable)),
            DisableIntegratedSecurity = user != null,
        };
    }

    /// <summary>
    /// The validation messages that name a field of the app: on the command line, the option or variable to set.
    /// </summary>
    private static string Explain(string message)
    {
        switch(message)
        {
            case ModelValidation.PasswordRequired:
                return $"Password is required: set the {PasswordVariable} environment variable.";
            case ModelValidation.DatabaseRequired:
                return "Database name is required: give --database <name>.";
            case ModelValidation.SqliteFileRequired:
                return "Give the SQLite file: --sqlite <file>.";
            default:
                return message;
        }
    }

    private static bool ReadYesNo(CommandArgs parsed, string option, bool defaultValue, out bool value)
    {
        var text = parsed.Value(option);
        value = defaultValue;
        if(text == null)
            return true;

        if(string.Equals(text, _yes, StringComparison.OrdinalIgnoreCase))
        {
            value = true;
            return true;
        }

        if(string.Equals(text, _no, StringComparison.OrdinalIgnoreCase))
        {
            value = false;
            return true;
        }

        return false;
    }

    /// <summary>
    /// The names in "Sales.Customer, Sales.Order", without blanks.
    /// </summary>
    internal static List<string> SplitNames(string names)
    {
        var result = new List<string>();
        foreach(var name in names.Split(','))
        {
            var trimmed = name.Trim();
            if(trimmed.Length > 0)
                result.Add(trimmed);
        }

        return result;
    }

    internal static string[] Join(string[] first, string[] second)
    {
        var result = new string[first.Length + second.Length];
        first.CopyTo(result, 0);
        second.CopyTo(result, first.Length);
        return result;
    }

    private static string EmptyToNull(string value)
    {
        return string.IsNullOrEmpty(value) ? null : value;
    }
}
