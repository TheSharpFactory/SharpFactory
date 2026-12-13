#region Usings
using SF.Common.Logging;
using SF.Engine;
using SF.Engine.Settings;
using SF.Engine.Sync;
using SF.Models;
using SF.Sqlite;
using SF.Utils;
using System;
using System.Collections.Generic;
using System.IO;
#endregion

namespace SF.Cli;

/// <summary>
/// The Sharp Factory from the command line: everything the app does, for scripts, builds and agents. The commands
/// and their options are in <see cref="CommandHelp"/> ("sharpfactory help", "sharpfactory help &lt;command&gt;").
/// Exit code: 0 success, 1 failure (or, for update --check, a model that would change), 2 usage error (an unknown
/// command or argument, a missing model file).
/// Results and progress go to standard output (with --json: the result as JSON, the progress on standard error);
/// errors and the usage go to standard error.
/// </summary>
internal static class Program
{
    public static int Main(string[] args)
    {
        LogManager.Enable(AppPaths.LogsFolder);
        IOUtils.LogFolder = AppPaths.LogsFolder;
        //the first run after self-update deletes what the update left (the old program could not be deleted while it ran)
        SelfUpdate.CleanUpAfterUpdate(Environment.ProcessPath);

        try
        {
            return Run(args);
        }
        catch(Exception ex)
        {
            //for example a model file that is read-only when update saves it
            LogManager.WriteErrorLog(ex, "The command failed", string.Join(" ", args));
            Console.Error.WriteLine($"ERROR: {ex.Message}");
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        if(args.Length < 1)
            return Usage();

        var command = args[0].ToLowerInvariant();
        var json = HasFlag(args, Output.JsonFlag);
        if(command == "help" || command == "--help" || command == "-h")
            return Help(args, json);

        //"sharpfactory add --help": the command's help, whatever else is on the line
        if(CommandHelp.Find(command) != null && (HasFlag(args, "--help") || HasFlag(args, "-h")))
            return WriteHelp(new List<CommandHelp> { CommandHelp.Find(command) }, json);

        switch(command)
        {
            case "new":
                return ModelCommands.New(args);
            case "add":
                return ModelCommands.Add(args);
            case "remove":
                return ModelCommands.Remove(args);
            case "databases":
                return ModelCommands.Databases(args);
            case "objects":
                return FileCommands.Objects(args);
            case "show":
                return FileCommands.Show(args);
            case "settings":
                return FileCommands.Settings(args);
            case "layers":
                return FileCommands.Layers(args);
            case "sync":
                return Sync(args);
            case "generate":
                return Generate(args);
            case "update":
                return Update(args);
            case "info":
                return Info(args);
            case "self-update":
                return SelfUpdate.Run(args);
            case "version":
            case "--version":
                if(!json)
                {
                    Console.Out.WriteLine($"sharpfactory {Version()}");
                    return 0;
                }

                using(var output = new JsonOutput())
                {
                    output.Writer.WriteString("version", Version());
                    output.End();
                }

                return 0;
            default:
                Console.Error.WriteLine($"Unknown command: {args[0]}");
                return Usage();
        }
    }

    /// <summary>
    /// sharpfactory help [&lt;command&gt;] [--json]: the usage on standard output, or everything about one command.
    /// </summary>
    private static int Help(string[] args, bool json)
    {
        var name = (string)null;
        for(var i = 1; i < args.Length; i++)
        {
            if(!string.Equals(args[i], Output.JsonFlag, StringComparison.OrdinalIgnoreCase))
                name ??= args[i];
        }

        if(name == null)
        {
            if(json)
                return WriteHelp(CommandHelp.GetAll(), true);

            CommandHelp.WriteUsage(Console.Out, Version());
            return 0;
        }

        var help = CommandHelp.Find(name);
        if(help == null)
        {
            Console.Error.WriteLine($"Unknown command: {name}");
            return Usage();
        }

        return WriteHelp(new List<CommandHelp> { help }, json);
    }

    /// <summary>
    /// The commands' help as text, or with <paramref name="json"/> as { "version", "commands": [...] }.
    /// </summary>
    private static int WriteHelp(List<CommandHelp> commands, bool json)
    {
        if(!json)
        {
            foreach(var help in commands)
                help.Write(Console.Out);

            return 0;
        }

        using(var output = new JsonOutput())
        {
            output.Writer.WriteString("version", Version());
            output.Writer.WriteStartArray("commands");
            foreach(var help in commands)
                help.WriteJson(output);

            output.Writer.WriteEndArray();
            output.End();
        }

        return 0;
    }

    private static bool HasFlag(string[] args, string flag)
    {
        for(var i = 1; i < args.Length; i++)
        {
            if(string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static int Sync(string[] args)
    {
        var parsed = CommandArgs.Parse(args, 2, 2, new[] { "--preview", "--files", Output.JsonFlag }, Array.Empty<string>());
        if(parsed.Error != null)
            return ArgumentError(parsed.Error);

        var modelFile = parsed.At(0);
        var solutionPath = parsed.At(1);
        var preview = parsed.Has("--preview");

        if(!SolutionFile.IsSupported(solutionPath))
        {
            Console.Error.WriteLine($"Not a .sln or .slnx file: {solutionPath}");
            return 2;
        }

        var modelContainer = LoadModel(modelFile);
        if(modelContainer == null)
            return LoadFailedCode(modelFile);

        var blocked = ModelFileCheck.SyncBlockText(modelContainer);
        if(blocked != null)
        {
            Console.Error.WriteLine(blocked);
            return 1;
        }

        using(var output = Output.Create(parsed))
        {
            //Optimize JSON: names given now are saved below, so they stay the same on the next run
            var jsonNamesGiven = JsonNames.Assign(modelContainer);
            var report = SolutionSync.Run(new SyncRequest { ModelContainer = modelContainer, SolutionPath = solutionPath, Preview = preview }, new ConsoleProgressLog(output.Progress));
            if(!report.Success)
                return 1;

            PrintSummary(report, output.Text, parsed.Has("--files"));

            if(!preview)
            {
                SaveJsonNames(modelContainer, modelFile, jsonNamesGiven, output.Progress);
                var settings = AppSettingsStore.Load();
                AppSettingsStore.RecordSyncTarget(settings, modelFile, solutionPath);
                AppSettingsStore.Save(settings);
            }

            if(output.Json != null)
                WriteSyncJson(report, output.Json);

            output.End();
            return 0;
        }
    }

    private static int Generate(string[] args)
    {
        var parsed = CommandArgs.Parse(args, 2, 2, new[] { Output.JsonFlag }, Array.Empty<string>());
        if(parsed.Error != null)
            return ArgumentError(parsed.Error);

        var modelFile = parsed.At(0);
        var modelContainer = LoadModel(modelFile);
        if(modelContainer == null)
            return LoadFailedCode(modelFile);

        var unsupported = ModelNameCheck.Find(modelContainer);
        if(unsupported.Count > 0)
        {
            Console.Error.WriteLine("Nothing was written. These objects are not supported: " + string.Join("; ", unsupported) + ". Update the model to remove them.");
            return 1;
        }

        var badNames = ModelValidation.ValidatePathNames(modelContainer);
        if(badNames.Count > 0)
        {
            Console.Error.WriteLine("Nothing was written. These names cannot be used in file paths: " + string.Join("; ", badNames));
            return 1;
        }

        using(var output = Output.Create(parsed))
        {
            var jsonNamesGiven = JsonNames.Assign(modelContainer);
            var outputFolder = Path.GetFullPath(parsed.At(1));
            var host = new FolderProjectHost(outputFolder);
            try
            {
                GenerationRunner.Run(modelContainer, host, new ConsoleProgressLog(output.Progress));
            }
            catch(Exception ex)
            {
                LogManager.WriteErrorLog(ex, "Unable to generate", outputFolder);
                Console.Error.WriteLine($"ERROR: generation stopped after {host.FilesWritten} files: {ex.Message}");
                return 1;
            }

            output.Text.WriteLine($"Generated {host.FilesWritten} files into {outputFolder}");
            SaveJsonNames(modelContainer, modelFile, jsonNamesGiven, output.Progress);
            if(output.Json != null)
            {
                output.Json.Writer.WriteString("folder", outputFolder);
                output.Json.Writer.WriteNumber("files", host.FilesWritten);
            }

            output.End();
            return 0;
        }
    }

    /// <summary>
    /// Optimize JSON gave short names to new properties: the model file keeps them, so a property's name never changes.
    /// </summary>
    private static void SaveJsonNames(ModelContainer modelContainer, string modelFile, int jsonNamesGiven, TextWriter progress)
    {
        if(jsonNamesGiven < 1)
            return;

        ModelUtils.Save(modelContainer, modelFile);
        progress.WriteLine($"Saved {modelFile} with {jsonNamesGiven} new JSON names");
    }

    /// <summary>
    /// Reads each model (or the one named with --model) again from its database and saves the file. --add and --remove
    /// name objects to bring into the model or take out of it, as the Update wizard's Choose objects step (one model).
    /// With --check nothing is saved: the exit code is 1 when a model would change, for a build that wants to know.
    /// </summary>
    private static int Update(string[] args)
    {
        var parsed = CommandArgs.Parse(args, 1, 1, new[] { "--check", Output.JsonFlag }, new[] { "--model", "--add", "--remove" });
        if(parsed.Error != null)
            return ArgumentError(parsed.Error);

        var modelFile = parsed.At(0);
        var check = parsed.Has("--check");
        var onlyModel = parsed.Value("--model");
        var modelContainer = LoadModel(modelFile);
        if(modelContainer == null)
            return LoadFailedCode(modelFile);

        var models = new List<Model>();
        foreach(var model in modelContainer.Models)
        {
            if(onlyModel == null || string.Equals(model.Name, onlyModel, StringComparison.OrdinalIgnoreCase))
                models.Add(model);
        }

        if(models.Count == 0)
        {
            Console.Error.WriteLine(onlyModel == null ? $"The file has no models: {modelFile}" : $"No model named {onlyModel} in {modelFile}");
            return 2;
        }

        var add = parsed.HasValue("--add") ? ModelCommands.SplitNames(parsed.Value("--add")) : new List<string>();
        var remove = parsed.HasValue("--remove") ? ModelCommands.SplitNames(parsed.Value("--remove")) : new List<string>();
        if((parsed.HasValue("--add") && add.Count == 0) || (parsed.HasValue("--remove") && remove.Count == 0))
            return ArgumentError("Give the objects' names: --add Sales.Customer,Sales.Order or --remove Sales.Customer.");

        if(add.Count + remove.Count > 0 && models.Count > 1)
            return ArgumentError("--add and --remove change one model: give --model <name>.");

        using(var output = Output.Create(parsed))
        {
            var log = new ConsoleProgressLog(output.Progress);
            var changes = new List<ModelChange>();
            foreach(var model in models)
            {
                var errorsBefore = log.ErrorCount;
                output.Progress.WriteLine($"Updating {model.Name} from {DescribeSource(model.ConInfo)}");
                var namesBefore = ModelUpdater.ObjectNames(model);
                var result = (ModelUpdateResult)null;
                try
                {
                    result = ModelUpdater.Update(modelContainer, model, log, ModelReaders.Instance, add, remove);
                }
                catch(Exception ex)
                {
                    LogManager.WriteErrorLog(ex, "Unable to update the model", model.Name);
                    Console.Error.WriteLine($"ERROR: unable to read {model.Name} from {DescribeSource(model.ConInfo)}: {ex.Message}");
                    return 1;
                }

                if(result.NotFound.Count > 0)
                {
                    Console.Error.WriteLine("Not in the database: " + string.Join(", ", result.NotFound) + ". Nothing was saved. The objects command with --available lists what it has.");
                    return 1;
                }

                //the app's Choose objects step needs one object: a model is not emptied
                if(remove.Count > 0 && ModelUpdater.ObjectNames(result.Model).Count == 0)
                {
                    Console.Error.WriteLine($"That would leave {model.Name} with no objects. Nothing was saved; the remove command takes a whole model out.");
                    return 1;
                }

                var change = ModelChange.Create(result, namesBefore, remove, log.ErrorCount > errorsBefore);
                change.WriteText(output.Text, Describe(result.Model));
                changes.Add(change);
            }

            if(log.ErrorCount > 0)
            {
                Console.Error.WriteLine("ERROR: some objects could not be read, so the model file was not saved. The details are in the error log.");
                return 1;
            }

            var changed = 0;
            foreach(var change in changes)
                changed += change.Result.IsChanged ? 1 : 0;

            var saved = !check && changed > 0;
            if(saved)
            {
                ModelUtils.Save(modelContainer, modelFile);
                output.Text.WriteLine($"Saved {modelFile}");
            }
            else if(check && changed > 0)
            {
                output.Text.WriteLine($"{changed} of {models.Count} models would change (nothing was saved).");
            }
            else
            {
                output.Text.WriteLine("The model file is up to date.");
            }

            if(output.Json != null)
            {
                output.Json.Writer.WriteBoolean("saved", saved);
                output.Json.Writer.WriteBoolean("upToDate", changed == 0);
                output.Json.Writer.WriteStartArray("models");
                foreach(var change in changes)
                    change.WriteJson(output.Json);

                output.Json.Writer.WriteEndArray();
            }

            output.End();
            return check && changed > 0 ? 1 : 0;
        }
    }

    /// <summary>
    /// The file's common settings and, for each model, its connection and object counts.
    /// </summary>
    private static int Info(string[] args)
    {
        var parsed = CommandArgs.Parse(args, 1, 1, new[] { Output.JsonFlag }, Array.Empty<string>());
        if(parsed.Error != null)
            return ArgumentError(parsed.Error);

        var modelFile = parsed.At(0);
        var modelContainer = LoadModel(modelFile);
        if(modelContainer == null)
            return LoadFailedCode(modelFile);

        using(var output = Output.Create(parsed))
        {
            var text = output.Text;
            var settings = modelContainer.CommonSettings;
            text.WriteLine(Path.GetFullPath(modelFile));
            text.WriteLine($"   root namespace: {settings?.RootNamespace}, dependencies folder: {settings?.DependenciesFolder}, indent: {settings?.IndentSize}");
            text.WriteLine($"   {modelContainer.Models.Count} {(modelContainer.Models.Count == 1 ? "model" : "models")}");
            foreach(var model in modelContainer.Models)
            {
                var conInfo = model.ConInfo;
                text.WriteLine();
                text.WriteLine($"   {model.Name}");
                if(conInfo?.Kind == DatabaseKind.Sqlite)
                {
                    text.WriteLine($"      {DescribeSource(conInfo)}");
                }
                else
                {
                    var signIn = conInfo?.DisableIntegratedSecurity == true ? $"SQL login {conInfo.User}" : "Windows authentication";
                    text.WriteLine($"      {conInfo?.Server} / {conInfo?.Database} ({signIn})");
                }

                text.WriteLine($"      {Describe(model)}");
            }

            if(output.Json != null)
            {
                output.Json.Writer.WriteString("file", Path.GetFullPath(modelFile));
                output.Json.WriteSettings(settings);
                output.Json.Writer.WriteStartArray("models");
                foreach(var model in modelContainer.Models)
                    output.Json.WriteModel(model);

                output.Json.Writer.WriteEndArray();
            }

            output.End();
            return 0;
        }
    }

    /// <summary>
    /// Where a model reads from: "SQLite file D:\x.db", or "server / database" for SQL Server.
    /// </summary>
    internal static string DescribeSource(ConnectionInfo conInfo)
    {
        if(conInfo?.Kind == DatabaseKind.Sqlite)
            return $"SQLite file {conInfo.Server}";

        return $"{conInfo?.Server} / {conInfo?.Database}";
    }

    /// <summary>
    /// "14 tables, 2 views, 5 procedures, 4 functions, 2 sequences".
    /// </summary>
    internal static string Describe(Model model)
    {
        return $"{Count(model, CategoryNames.Entities, "table")}, {Count(model, CategoryNames.Views, "view")}, " +
            $"{Count(model, CategoryNames.Procs, "procedure")}, {Count(model, CategoryNames.Funcs, "function")}, {Count(model, CategoryNames.Seqs, "sequence")}";
    }

    private static string Count(Model model, string category, string word)
    {
        var found = model.Categories?.GetByName(category);
        var count = found == null ? 0 : found.Count;
        return count == 1 ? $"1 {word}" : $"{count} {word}s";
    }

    /// <summary>
    /// A wrong command line: the problem (when there is one to say) and the usage on standard error, exit code 2.
    /// </summary>
    internal static int ArgumentError(string error)
    {
        if(!string.IsNullOrEmpty(error))
            Console.Error.WriteLine(error);

        return Usage();
    }

    /// <summary>
    /// The model of the file named <paramref name="name"/> (without regard to case), or null.
    /// </summary>
    internal static Model FindModel(ModelContainer modelContainer, string name)
    {
        foreach(var model in modelContainer.Models)
        {
            if(string.Equals(model.Name, name, StringComparison.OrdinalIgnoreCase))
                return model;
        }

        return null;
    }

    internal static ModelContainer LoadModel(string modelFile)
    {
        if(!File.Exists(modelFile))
        {
            Console.Error.WriteLine($"Model file not found: {modelFile}");
            return null;
        }

        var modelContainer = ModelFileCheck.Load(modelFile, out var problem);
        if(modelContainer == null)
            Console.Error.WriteLine($"Unable to load the model {modelFile}: {problem}");

        return modelContainer;
    }

    /// <summary>
    /// A model file that is not there is a wrong argument (2); one that is there but cannot be read is a failure (1).
    /// </summary>
    internal static int LoadFailedCode(string modelFile)
    {
        return File.Exists(modelFile) ? 1 : 2;
    }

    private static void PrintSummary(SyncReport report, TextWriter text, bool files)
    {
        text.WriteLine();
        text.WriteLine(report.IsPreview ? "Preview (nothing was written):" : "Done:");
        text.WriteLine($"   solution: {report.SolutionPath}{(report.SolutionCreated ? " (new)" : "")}");
        text.WriteLine($"   projects created: {report.ProjectsCreated.Count}, existing added: {report.ExistingProjectsAdded.Count}, moved: {report.ProjectsMoved.Count}, references added: {report.ReferencesAdded.Count}, updated: {report.ReferencesUpdated.Count}");
        text.WriteLine($"   files added: {report.CountFiles(SyncFileChangeKind.Added)}, changed: {report.CountFiles(SyncFileChangeKind.Changed)}, deleted: {report.CountFiles(SyncFileChangeKind.Deleted)}, unchanged: {report.UnchangedFileCount}");

        foreach(var outside in report.ProjectsOutsideSolution)
            text.WriteLine($"   outside the solution's folder, used where it is: {outside}");

        foreach(var moved in report.ProjectsMoved)
            text.WriteLine($"   moved: {moved}");

        foreach(var framework in report.TargetFrameworksChanged)
            text.WriteLine($"   .NET version: {framework}");

        foreach(var package in report.PackagesAdded)
            text.WriteLine($"   package added: {package}");

        foreach(var unmarked in report.UnmarkedFiles)
            text.WriteLine($"   not a Sharp Factory file (Sync will stop): {unmarked}");

        if(!files)
            return;

        foreach(var change in report.FileChanges)
            text.WriteLine($"   {ChangeWord(change.Kind)}: {change.RelativePath}");
    }

    private static void WriteSyncJson(SyncReport report, JsonOutput json)
    {
        var writer = json.Writer;
        writer.WriteBoolean("preview", report.IsPreview);
        writer.WriteString("solution", report.SolutionPath);
        writer.WriteBoolean("solutionCreated", report.SolutionCreated);
        json.WriteStrings("projectsCreated", report.ProjectsCreated);
        json.WriteStrings("existingProjectsAdded", report.ExistingProjectsAdded);
        json.WriteStrings("projectsMoved", report.ProjectsMoved);
        json.WriteStrings("projectsOutsideSolution", report.ProjectsOutsideSolution);
        json.WriteStrings("referencesAdded", report.ReferencesAdded);
        json.WriteStrings("referencesUpdated", report.ReferencesUpdated);
        json.WriteStrings("targetFrameworksChanged", report.TargetFrameworksChanged);
        json.WriteStrings("packagesAdded", report.PackagesAdded);
        json.WriteStrings("unmarkedFiles", report.UnmarkedFiles);
        writer.WriteNumber("unchangedFiles", report.UnchangedFileCount);
        writer.WriteStartArray("files");
        foreach(var change in report.FileChanges)
        {
            writer.WriteStartObject();
            writer.WriteString("path", change.RelativePath);
            writer.WriteString("change", ChangeWord(change.Kind));
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static string ChangeWord(SyncFileChangeKind kind)
    {
        switch(kind)
        {
            case SyncFileChangeKind.Added:
                return "added";
            case SyncFileChangeKind.Deleted:
                return "deleted";
            default:
                return "changed";
        }
    }

    /// <summary>
    /// A usage error: the usage on standard error, exit code 2.
    /// </summary>
    private static int Usage()
    {
        CommandHelp.WriteUsage(Console.Error, Version());
        return 2;
    }

    /// <summary>
    /// The version the build stamps into the assembly from the VERSION file, e.g. 1.1.9.2.
    /// </summary>
    private static string Version()
    {
        return typeof(Program).Assembly.GetName().Version.ToString();
    }
}
