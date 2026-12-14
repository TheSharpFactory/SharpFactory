#region Usings
using SF.Engine;
using SF.Engine.Sync;
using SF.Models;
using SF.Sqlite;
using SF.Utils;
using System;
using System.Collections.Generic;
#endregion

namespace SF.Cli;

/// <summary>
/// The commands that show and change what the app's pages show: objects and show (the Models page), settings (the
/// Settings page and the Sync page's .NET version) and layers (the Layers page).
/// </summary>
internal static class FileCommands
{
    private const string _yes = "yes";
    private const string _no = "no";
    private const string _indent = "   ";

    /// <summary>
    /// sharpfactory objects &lt;model.edmj&gt; [--model &lt;name&gt;] [--available]: each model's objects; with --available,
    /// every object of the database, marked [x] when the model has it, as the Update wizard's Choose objects step.
    /// sharpfactory objects &lt;connection&gt;: a database's objects, before there is a model, as the Add wizard's.
    /// </summary>
    public static int Objects(string[] args)
    {
        var parsed = CommandArgs.Parse(args, 0, 1, new[] { "--available", Output.JsonFlag }, Join(ModelCommands.ConnectionOptions, "--model"));
        if(parsed.Error != null)
            return Program.ArgumentError(parsed.Error);

        if(parsed.Positional.Count == 0)
            return DatabaseObjects(parsed);

        foreach(var option in ModelCommands.ConnectionOptions)
        {
            if(parsed.HasValue(option))
                return Program.ArgumentError($"{option} is for a database without a model file: the model has its connection.");
        }

        var modelFile = parsed.At(0);
        var container = Program.LoadModel(modelFile);
        if(container == null)
            return Program.LoadFailedCode(modelFile);

        var models = SelectModels(container, parsed.Value("--model"), modelFile);
        if(models == null)
            return 2;

        using(var output = Output.Create(parsed))
        {
            output.Json?.Writer.WriteStartArray("models");
            foreach(var model in models)
            {
                var problem = WriteModelObjects(model, parsed.Has("--available"), output);
                if(problem != 0)
                    return problem;
            }

            output.Json?.Writer.WriteEndArray();
            output.End();
            return 0;
        }
    }

    /// <summary>
    /// The objects of a database given by its connection: none is in a model yet.
    /// </summary>
    private static int DatabaseObjects(CommandArgs parsed)
    {
        if(parsed.HasValue("--model") || parsed.Has("--available"))
            return Program.ArgumentError("--model and --available need a model file.");

        var conInfo = ModelCommands.ReadConnection(parsed, out var error);
        if(conInfo == null)
            return Program.ArgumentError(error);

        var source = (IModelSource)ModelReaders.Instance;
        if(!source.ValidateConnection(conInfo, out var reason))
        {
            Console.Error.WriteLine($"Database not found or failed to connect: {reason}");
            return 1;
        }

        using(var output = Output.Create(parsed))
        {
            output.Text.WriteLine(Program.DescribeSource(conInfo));
            output.Json?.WriteDatabase(conInfo);
            WriteDatabaseObjects(source.Read(conInfo), output, false);
            output.End();
            return 0;
        }
    }

    /// <summary>
    /// One model's objects, or with <paramref name="available"/> every object of its database. Returns 0, or 1 when
    /// the database cannot be reached.
    /// </summary>
    private static int WriteModelObjects(Model model, bool available, Output output)
    {
        output.Text.WriteLine($"{model.Name} ({Program.DescribeSource(model.ConInfo)})");
        if(!available)
        {
            var names = ModelUpdater.ObjectNames(model);
            foreach(var name in names)
                output.Text.WriteLine(_indent + name);

            if(output.Json != null)
            {
                output.Json.Writer.WriteStartObject();
                output.Json.Writer.WriteString("name", model.Name);
                output.Json.WriteObjectNames("objects", names);
                output.Json.Writer.WriteEndObject();
            }

            return 0;
        }

        var source = (IModelSource)ModelReaders.Instance;
        if(!source.ValidateConnection(model.ConInfo, out var reason))
        {
            Console.Error.WriteLine($"Database not found or failed to connect: {reason}");
            return 1;
        }

        output.Json?.Writer.WriteStartObject();
        output.Json?.Writer.WriteString("name", model.Name);
        WriteDatabaseObjects(source.ReadForUpdate(model), output, true);
        output.Json?.Writer.WriteEndObject();
        return 0;
    }

    /// <summary>
    /// The database's objects: "[x] Tables: Main.Region" when selected (in the model); in JSON, "objects" with
    /// "inModel" when <paramref name="withModel"/>, and "notSupported".
    /// </summary>
    private static void WriteDatabaseObjects(DBObjectCategoryCollection categories, Output output, bool withModel)
    {
        output.Json?.Writer.WriteStartArray("objects");
        foreach(var category in categories)
        {
            foreach(var schema in category.Schemas)
            {
                foreach(var dbObject in schema.Objects)
                {
                    var isSelected = dbObject.IsSelected.HasValue && dbObject.IsSelected.Value;
                    var label = Label(category.CategoryType);
                    var mark = withModel ? (isSelected ? "[x] " : "[ ] ") : "";
                    output.Text.WriteLine($"{_indent}{mark}{label}: {schema.Name}.{dbObject.Name}");
                    if(output.Json == null)
                        continue;

                    output.Json.Writer.WriteStartObject();
                    output.Json.Writer.WriteString("type", JsonOutput.TypeName(label));
                    output.Json.Writer.WriteString("name", $"{schema.Name}.{dbObject.Name}");
                    if(withModel)
                        output.Json.Writer.WriteBoolean("inModel", isSelected);

                    output.Json.Writer.WriteEndObject();
                }
            }
        }

        output.Json?.Writer.WriteEndArray();
        foreach(var record in categories.NotSupported)
            output.Text.WriteLine($"{_indent}not supported: {record}");

        output.Json?.WriteStrings("notSupported", categories.NotSupported);
    }

    /// <summary>
    /// sharpfactory show &lt;model.edmj&gt; &lt;Schema.Name&gt; [--model &lt;name&gt;]: an object's details, as the Models page
    /// shows them: its C# name, keys, columns, parameters and what it returns.
    /// </summary>
    public static int Show(string[] args)
    {
        var parsed = CommandArgs.Parse(args, 2, 2, new[] { Output.JsonFlag }, new[] { "--model" });
        if(parsed.Error != null)
            return Program.ArgumentError(parsed.Error);

        var modelFile = parsed.At(0);
        var container = Program.LoadModel(modelFile);
        if(container == null)
            return Program.LoadFailedCode(modelFile);

        var models = SelectModels(container, parsed.Value("--model"), modelFile);
        if(models == null)
            return 2;

        var name = parsed.At(1);
        var found = new List<ObjectDetails>();
        foreach(var model in models)
            found.AddRange(ObjectDetails.Find(model, name));

        if(found.Count == 0)
        {
            Console.Error.WriteLine($"No object {name} in {modelFile}. The objects command lists them.");
            return 1;
        }

        using(var output = Output.Create(parsed))
        {
            output.Json?.Writer.WriteStartArray("objects");
            foreach(var details in found)
            {
                details.WriteText(output.Text);
                if(output.Json != null)
                    details.WriteJson(output.Json);
            }

            output.Json?.Writer.WriteEndArray();
            output.End();
            return 0;
        }
    }

    /// <summary>
    /// sharpfactory settings &lt;model.edmj&gt; [options]: the settings every model of the file shares; with options, sets
    /// them and saves the file.
    /// </summary>
    public static int Settings(string[] args)
    {
        var valueOptions = ModelCommands.Join(new[] { "--root-namespace", "--dependencies-folder", "--root-namespace-in-project-names", "--indent" }, OutputOptions);
        var parsed = CommandArgs.Parse(args, 1, 1, new[] { Output.JsonFlag }, valueOptions);
        if(parsed.Error != null)
            return Program.ArgumentError(parsed.Error);

        var modelFile = parsed.At(0);
        var container = Program.LoadModel(modelFile);
        if(container == null)
            return Program.LoadFailedCode(modelFile);

        var settings = container.CommonSettings;
        var problem = ApplySettings(container, parsed);
        if(problem != null)
            return problem.Value;

        var changed = false;
        foreach(var option in valueOptions)
            changed |= parsed.HasValue(option);

        if(changed)
            ModelUtils.Save(container, modelFile);

        using(var output = Output.Create(parsed))
        {
            if(changed)
                output.Progress.WriteLine($"Saved {modelFile}");

            var text = output.Text;
            text.WriteLine($"root namespace: {settings.RootNamespace}");
            text.WriteLine($"dependencies folder: {settings.DependenciesFolder}");
            text.WriteLine($"root namespace in project names: {YesNo(settings.UseRootNSInProjectName)}");
            text.WriteLine($"indent: {settings.IndentSize}");
            text.WriteLine($"System.Text.Json: {YesNo(settings.EnableSystemTextJson)}");
            text.WriteLine($"optimize JSON: {YesNo(settings.OptimizeJson)}");
            text.WriteLine($"TypeScript: {YesNo(settings.GenerateTypeScript)}");
            text.WriteLine($"TypeScript folder: {DescribeTypeScriptFolder(settings)}");
            text.WriteLine($".NET version: {ProjectFileTemplate.GetDisplayName(settings.TargetFramework ?? TargetFrameworks.NET10)}");
            if(output.Json != null)
            {
                output.Json.Writer.WriteBoolean("saved", changed);
                output.Json.WriteSettings(settings);
            }

            output.End();
            return 0;
        }
    }

    /// <summary>
    /// sharpfactory layers &lt;model.edmj&gt; [--model &lt;name&gt;] [--layer &lt;key&gt; --project &lt;name&gt; --namespace &lt;name&gt;]:
    /// the project and namespace of every layer, as the Layers page shows them; with --layer, sets them and saves the
    /// file.
    /// </summary>
    public static int Layers(string[] args)
    {
        var parsed = CommandArgs.Parse(args, 1, 1, new[] { Output.JsonFlag }, new[] { "--model", "--layer", "--project", "--namespace" });
        if(parsed.Error != null)
            return Program.ArgumentError(parsed.Error);

        var modelFile = parsed.At(0);
        var container = Program.LoadModel(modelFile);
        if(container == null)
            return Program.LoadFailedCode(modelFile);

        var models = SelectModels(container, parsed.Value("--model"), modelFile);
        if(models == null)
            return 2;

        var key = parsed.Value("--layer");
        var project = parsed.Value("--project");
        var ns = parsed.Value("--namespace");
        if(key == null && (project != null || ns != null))
            return Program.ArgumentError("--project and --namespace need --layer <key>.");

        if(key != null)
        {
            var problem = SetLayer(container, models, key, project, ns);
            if(problem != 0)
                return problem;

            ModelUtils.Save(container, modelFile);
        }

        using(var output = Output.Create(parsed))
        {
            if(key != null)
                output.Progress.WriteLine($"Saved {modelFile}");

            var settings = container.CommonSettings;
            output.Json?.Writer.WriteBoolean("saved", key != null);
            output.Text.WriteLine("Common layers");
            WriteLayers(LayerCatalog.GetCommonLayers(container.CommonLayers), settings, output, "common");
            output.Json?.Writer.WriteStartArray("models");
            foreach(var model in models)
            {
                output.Text.WriteLine($"Model {model.Name} layers");
                output.Json?.Writer.WriteStartObject();
                output.Json?.Writer.WriteString("name", model.Name);
                WriteLayers(LayerCatalog.GetModelLayers(model.Layers), settings, output, "layers");
                output.Json?.Writer.WriteEndObject();
            }

            output.Json?.Writer.WriteEndArray();
            output.End();
            return 0;
        }
    }

    /// <summary>
    /// Sets the settings the options give. Returns the exit code of a wrong value, or null when every value is fine.
    /// </summary>
    private static int? ApplySettings(ModelContainer container, CommandArgs parsed)
    {
        var settings = container.CommonSettings;
        if(parsed.HasValue("--root-namespace"))
        {
            var root = ModelValidation.CleanName(parsed.Value("--root-namespace"));
            if(string.IsNullOrEmpty(root))
                return Program.ArgumentError(ModelCommands.MissingRootNamespace);

            foreach(var model in container.Models)
            {
                if(string.CompareOrdinal(model.Name, root) == 0)
                {
                    Console.Error.WriteLine($"{ModelValidation.ModelNameIsRootNamespace} Model {model.Name} has this name.");
                    return 1;
                }
            }

            settings.RootNamespace = root;
        }

        if(parsed.HasValue("--dependencies-folder"))
        {
            var folder = ModelValidation.CleanName(parsed.Value("--dependencies-folder"));
            if(string.IsNullOrEmpty(folder))
                return Program.ArgumentError("--dependencies-folder needs a name.");

            settings.DependenciesFolder = folder;
        }

        if(parsed.HasValue("--indent"))
        {
            var problem = ModelValidation.ValidateIndentSize(parsed.Value("--indent"), out var indent);
            if(problem != null)
                return Program.ArgumentError($"--indent: {problem}");

            settings.IndentSize = indent;
        }

        var useRootNamespace = parsed.Value("--root-namespace-in-project-names");
        if(useRootNamespace != null)
        {
            var value = ReadYesNo(useRootNamespace);
            if(value == null)
                return Program.ArgumentError("--root-namespace-in-project-names takes yes or no.");

            settings.UseRootNSInProjectName = value.Value;
        }

        return ApplyOutputSettings(settings, parsed);
    }

    /// <summary>
    /// The options of what is generated (settings and new take them): JSON, TypeScript and the .NET version.
    /// </summary>
    internal static readonly string[] OutputOptions = { "--system-text-json", "--optimize-json", "--typescript", "--dotnet" };

    /// <summary>
    /// Sets what the output options give. Returns the exit code of a wrong value, or null when every value is fine.
    /// </summary>
    internal static int? ApplyOutputSettings(CommonSettings settings, CommandArgs parsed)
    {
        if(parsed.HasValue("--dotnet"))
        {
            var framework = ReadFramework(parsed.Value("--dotnet"));
            if(framework == null)
                return Program.ArgumentError("--dotnet takes 10 or 11.");

            settings.TargetFramework = framework.Value;
        }

        var systemTextJson = parsed.Value("--system-text-json");
        if(systemTextJson != null)
        {
            var value = ReadYesNo(systemTextJson);
            if(value == null)
                return Program.ArgumentError("--system-text-json takes yes or no.");

            settings.EnableSystemTextJson = value.Value;
        }

        var optimizeJson = parsed.Value("--optimize-json");
        if(optimizeJson != null)
        {
            var value = ReadYesNo(optimizeJson);
            if(value == null)
                return Program.ArgumentError("--optimize-json takes yes or no.");

            settings.OptimizeJson = value.Value;
        }

        var typeScript = parsed.Value("--typescript");
        if(typeScript != null && !SetTypeScript(settings, typeScript))
            return Program.ArgumentError(TypeScriptTakes);

        return null;
    }

    public const string TypeScriptTakes = "--typescript takes a folder (from the solution's folder, like the dependencies folder): --typescript web/src/models. yes uses the folder set before (or one beside the projects), no turns it off.";

    /// <summary>
    /// --typescript: a folder turns TypeScript on and writes it there; yes and no turn it on and off and keep the
    /// folder. False when the value is empty.
    /// </summary>
    private static bool SetTypeScript(CommonSettings settings, string text)
    {
        var value = ReadYesNo(text);
        if(value != null)
        {
            settings.GenerateTypeScript = value.Value;
            return true;
        }

        //forward slashes, like the project references: the model file is shared between Windows, Linux and macOS
        var folder = text.Trim().Replace('\\', '/').TrimEnd('/');
        if(folder.Length == 0)
            return false;

        settings.TypeScriptFolder = folder;
        settings.GenerateTypeScript = YesOrNo.Yes;
        return true;
    }

    /// <summary>
    /// The TypeScript folder as settings shows it: the folder set, or the one beside the projects.
    /// </summary>
    private static string DescribeTypeScriptFolder(CommonSettings settings)
    {
        if(!string.IsNullOrWhiteSpace(settings.TypeScriptFolder))
            return settings.TypeScriptFolder;

        return SF.CodeGeneration.TypeScriptEntityGenerator.GenerateFolderName(settings) + " (in the dependencies folder)";
    }

    /// <summary>
    /// Sets the project and namespace of the layer with the key: a common layer, or a model layer of the one model
    /// <paramref name="models"/> holds. Returns 0, or the exit code of the problem.
    /// </summary>
    private static int SetLayer(ModelContainer container, List<Model> models, string key, string project, string ns)
    {
        if(project == null && ns == null)
            return Program.ArgumentError("--layer needs --project <name>, --namespace <name> or both.");

        var entry = LayerCatalog.Find(LayerCatalog.GetCommonLayers(container.CommonLayers), key);
        if(entry == null && models.Count > 0 && LayerCatalog.Find(LayerCatalog.GetModelLayers(models[0].Layers), key) != null)
        {
            if(models.Count > 1)
                return Program.ArgumentError($"{key} is a model layer: give --model <name>.");

            entry = LayerCatalog.Find(LayerCatalog.GetModelLayers(models[0].Layers), key);
        }

        if(entry == null)
            return Program.ArgumentError($"No layer {key}. The layers command lists the keys.");

        if(project != null)
        {
            if(string.IsNullOrWhiteSpace(project))
                return Program.ArgumentError("--project needs a name.");

            entry.Layer.Project = project.Trim();
        }

        if(ns != null)
        {
            if(string.IsNullOrWhiteSpace(ns))
                return Program.ArgumentError("--namespace needs a name.");

            entry.Layer.Namespace = ns.Trim();
        }

        return 0;
    }

    private static void WriteLayers(List<LayerEntry> entries, CommonSettings settings, Output output, string jsonName)
    {
        output.Json?.Writer.WriteStartArray(jsonName);
        foreach(var entry in entries)
        {
            var fullProject = entry.Layer.FullProjectName(settings);
            var fullNamespace = entry.Layer.FullNamespace(settings);
            output.Text.WriteLine($"{_indent}{entry.Key}: project {entry.Layer.Project}, namespace {entry.Layer.Namespace} ({fullProject}, {fullNamespace})");
            if(output.Json == null)
                continue;

            var writer = output.Json.Writer;
            writer.WriteStartObject();
            writer.WriteString("key", entry.Key);
            writer.WriteString("title", entry.Title);
            writer.WriteString("project", entry.Layer.Project);
            writer.WriteString("namespace", entry.Layer.Namespace);
            writer.WriteString("fullProject", fullProject);
            writer.WriteString("fullNamespace", fullNamespace);
            writer.WriteEndObject();
        }

        output.Json?.Writer.WriteEndArray();
    }

    /// <summary>
    /// The models the command works on: every model of the file, or the one named; null (after saying so) when the
    /// file has no model of that name.
    /// </summary>
    private static List<Model> SelectModels(ModelContainer container, string name, string modelFile)
    {
        var result = new List<Model>();
        if(name == null)
        {
            result.AddRange(container.Models);
            return result;
        }

        var model = Program.FindModel(container, name);
        if(model == null)
        {
            Console.Error.WriteLine($"No model named {name} in {modelFile}");
            return null;
        }

        result.Add(model);
        return result;
    }

    private static string[] Join(string[] first, string second)
    {
        var result = new string[first.Length + 1];
        first.CopyTo(result, 0);
        result[first.Length] = second;
        return result;
    }

    /// <summary>
    /// The category's word in the object names: "Tables", "Views", "Procedures", "Functions", "Sequences" (the same as
    /// <see cref="ModelUpdater.ObjectNames"/>).
    /// </summary>
    private static string Label(DbObjectType type)
    {
        switch(type)
        {
            case DbObjectType.Table:
                return "Tables";
            case DbObjectType.View:
                return "Views";
            case DbObjectType.Proc:
                return "Procedures";
            case DbObjectType.Func:
                return "Functions";
            default:
                return "Sequences";
        }
    }

    private static string YesNo(YesOrNo value)
    {
        return value == YesOrNo.Yes ? _yes : _no;
    }

    private static YesOrNo? ReadYesNo(string text)
    {
        if(string.Equals(text, _yes, StringComparison.OrdinalIgnoreCase))
            return YesOrNo.Yes;

        if(string.Equals(text, _no, StringComparison.OrdinalIgnoreCase))
            return YesOrNo.No;

        return null;
    }

    private static TargetFrameworks? ReadFramework(string text)
    {
        var trimmed = text.Trim();
        if(string.Equals(trimmed, "10", StringComparison.Ordinal) || string.Equals(trimmed, "net10.0", StringComparison.OrdinalIgnoreCase))
            return TargetFrameworks.NET10;

        if(string.Equals(trimmed, "11", StringComparison.Ordinal) || string.Equals(trimmed, "net11.0", StringComparison.OrdinalIgnoreCase))
            return TargetFrameworks.NET11;

        return null;
    }
}
