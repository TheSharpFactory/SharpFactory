#region Usings
using SF.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
#endregion

namespace SF.Cli;

/// <summary>
/// The --json output of a command: one JSON object on standard output, written with <see cref="Utf8JsonWriter"/> (no
/// reflection), for a script or an agent to read. Progress goes to standard error while it is on.
/// </summary>
internal sealed class JsonOutput : IDisposable
{
    private readonly MemoryStream _stream = new MemoryStream();
    private bool _ended;

    public JsonOutput()
    {
        //the default encoder writes every character outside ASCII as \uXXXX: standard output uses the console's code
        //page on Windows, and ASCII reads the same in every code page
        var options = new JsonWriterOptions
        {
            Indented = true,
            Encoder = JavaScriptEncoder.Default,
        };

        Writer = new Utf8JsonWriter(_stream, options);
        Writer.WriteStartObject();
    }

    public Utf8JsonWriter Writer { get; }

    /// <summary>
    /// Closes the object and writes it to standard output.
    /// </summary>
    public void End()
    {
        if(_ended)
            return;

        _ended = true;
        Writer.WriteEndObject();
        Writer.Flush();
        Console.Out.WriteLine(Encoding.UTF8.GetString(_stream.ToArray()));
    }

    public void WriteStrings(string name, IEnumerable<string> values)
    {
        Writer.WriteStartArray(name);
        foreach(var value in values)
            Writer.WriteStringValue(value);

        Writer.WriteEndArray();
    }

    /// <summary>
    /// "settings": the settings every model of the file shares.
    /// </summary>
    public void WriteSettings(CommonSettings settings)
    {
        Writer.WriteStartObject("settings");
        Writer.WriteString("rootNamespace", settings.RootNamespace);
        Writer.WriteString("dependenciesFolder", settings.DependenciesFolder);
        Writer.WriteBoolean("rootNamespaceInProjectNames", settings.UseRootNSInProjectName == YesOrNo.Yes);
        Writer.WriteNumber("indent", settings.IndentSize);
        Writer.WriteBoolean("systemTextJson", settings.EnableSystemTextJson == YesOrNo.Yes);
        Writer.WriteBoolean("optimizeJson", settings.OptimizeJson == YesOrNo.Yes);
        Writer.WriteBoolean("typescript", settings.GenerateTypeScript == YesOrNo.Yes);
        Writer.WriteString("typescriptFolder", settings.TypeScriptFolder ?? "");
        Writer.WriteString("dotnet", (settings.TargetFramework ?? TargetFrameworks.NET10) == TargetFrameworks.NET11 ? "11" : "10");
        Writer.WriteEndObject();
    }

    /// <summary>
    /// One model, as an object in an array: its name, its database and its object counts.
    /// </summary>
    public void WriteModel(Model model)
    {
        Writer.WriteStartObject();
        Writer.WriteString("name", model.Name);
        WriteDatabase(model.ConInfo);
        WriteCounts(model);
        Writer.WriteEndObject();
    }

    /// <summary>
    /// "database": SQLite with its file, or SQL Server with the server, the database and the sign-in.
    /// </summary>
    public void WriteDatabase(ConnectionInfo conInfo)
    {
        Writer.WriteStartObject("database");
        if(conInfo != null && conInfo.Kind == DatabaseKind.Sqlite)
        {
            Writer.WriteString("kind", "sqlite");
            Writer.WriteString("file", conInfo.Server);
        }
        else
        {
            var isLogin = conInfo?.DisableIntegratedSecurity == true;
            Writer.WriteString("kind", "sqlserver");
            Writer.WriteString("server", conInfo?.Server);
            Writer.WriteString("database", conInfo?.Database);
            Writer.WriteString("signIn", isLogin ? "login" : "windows");
            if(isLogin)
                Writer.WriteString("user", conInfo.User);
        }

        Writer.WriteEndObject();
    }

    /// <summary>
    /// "counts": the model's tables, views, procedures, functions and sequences.
    /// </summary>
    public void WriteCounts(Model model)
    {
        Writer.WriteStartObject("counts");
        Writer.WriteNumber("tables", Count(model, CategoryNames.Entities));
        Writer.WriteNumber("views", Count(model, CategoryNames.Views));
        Writer.WriteNumber("procedures", Count(model, CategoryNames.Procs));
        Writer.WriteNumber("functions", Count(model, CategoryNames.Funcs));
        Writer.WriteNumber("sequences", Count(model, CategoryNames.Seqs));
        Writer.WriteEndObject();
    }

    /// <summary>
    /// An array of objects from names like "Tables: Sales.Order": [{ "type": "table", "name": "Sales.Order" }].
    /// </summary>
    public void WriteObjectNames(string name, List<string> objectNames)
    {
        Writer.WriteStartArray(name);
        foreach(var objectName in objectNames)
        {
            var colon = objectName.IndexOf(": ", StringComparison.Ordinal);
            Writer.WriteStartObject();
            Writer.WriteString("type", colon < 0 ? "" : TypeName(objectName.Substring(0, colon)));
            Writer.WriteString("name", colon < 0 ? objectName : objectName.Substring(colon + 2));
            Writer.WriteEndObject();
        }

        Writer.WriteEndArray();
    }

    /// <summary>
    /// "Tables" becomes "table", "Procedures" "procedure": the type of an object, as the JSON names it.
    /// </summary>
    public static string TypeName(string label)
    {
        switch(label)
        {
            case "Tables":
                return "table";
            case "Views":
                return "view";
            case "Procedures":
            case "Stored procedures":
                return "procedure";
            case "Functions":
                return "function";
            case "Sequences":
                return "sequence";
            default:
                return label.ToLowerInvariant();
        }
    }

    private static int Count(Model model, string category)
    {
        var found = model.Categories?.GetByName(category);
        return found == null ? 0 : found.Count;
    }

    public void Dispose()
    {
        Writer.Dispose();
        _stream.Dispose();
    }
}
