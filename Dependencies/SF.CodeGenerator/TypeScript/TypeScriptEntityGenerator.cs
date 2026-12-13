#region Usings
using System;
using System.Collections.Generic;
using System.Text;
using SF.Models;
#endregion

namespace SF.CodeGeneration;

/// <summary>
/// Generate TypeScript: one TypeScript file per table and view, a mirror of the Entities project's class. The interface
/// has the C# property names, the names the generated JSON context writes. With Optimize JSON the JSON has short names
/// instead, so the file also has the JSON's own interface (CustomerJson) and converters between the two
/// (customerFromJson, customerToJson), so front-end code keeps the readable names.
/// </summary>
public static class TypeScriptEntityGenerator
{
    private const string _folderProject = "TypeScript";
    private const string _unknown = "unknown";

    /// <summary>
    /// The TypeScript folder's name, given like a project's: "MyApp.TypeScript", or "TypeScript" without the root
    /// namespace in project names.
    /// </summary>
    public static string GenerateFolderName(CommonSettings commonSettings)
    {
        if(string.IsNullOrWhiteSpace(commonSettings.RootNamespace) || commonSettings.UseRootNSInProjectName == YesOrNo.No)
            return _folderProject;

        return commonSettings.RootNamespace + "." + _folderProject;
    }

    /// <summary>
    /// The file's name: the entity's C# name with .ts.
    /// </summary>
    public static string GenerateFileName(Entity entity)
    {
        return Common.GenerateTypeName(entity) + ".ts";
    }

    public static string Generate(CommonSettings commonSettings, Model model, Entity entity, Schema schema, bool isView)
    {
        var indent = new string(' ', commonSettings.IndentSize > 0 ? commonSettings.IndentSize : 4);
        var optimized = commonSettings.OptimizeJson == YesOrNo.Yes;
        var typeName = Common.GenerateTypeName(entity);
        var targets = CollectTargets(model, entity, schema.Name);

        var b = new StringBuilder(2048);
        b.Append(Common.SharpFactoryFileMarker).Append('\n');
        b.Append("/************************************************\n");
        b.Append("This file has been generated dynamically.\n");
        b.Append("Any changes you make here will be overwritten.\n");
        b.Append("************************************************/\n");
        b.Append('\n');

        WriteImports(b, targets, optimized);

        b.Append("/** ").Append(isView ? "View " : "Table ").Append(schema.Name).Append('.').Append(entity.SN).Append(" of ").Append(model.Name).Append(". */\n");
        b.Append("export interface ").Append(typeName).Append(" {\n");
        WriteMembers(b, indent, entity, targets, false);
        b.Append("}\n");

        if(optimized)
        {
            b.Append('\n');
            b.Append("/** ").Append(typeName).Append(" as its JSON has it: Optimize JSON's short names. */\n");
            b.Append("export interface ").Append(typeName).Append("Json {\n");
            WriteMembers(b, indent, entity, targets, true);
            b.Append("}\n");
            b.Append('\n');
            WriteConverter(b, indent, entity, targets, true);
            b.Append('\n');
            WriteConverter(b, indent, entity, targets, false);
        }

        return b.ToString();
    }

    /// <summary>
    /// The interface's members: the columns, then the navigation properties, optional because they are filled only when
    /// a query loads them. <paramref name="json"/>: the JSON's short names and the related entities' JSON interfaces.
    /// </summary>
    private static void WriteMembers(StringBuilder b, string indent, Entity entity, List<NavTarget> targets, bool json)
    {
        foreach(var p in entity.Ps)
        {
            var type = MapType(p);
            b.Append(indent).Append(json ? JsonName(p.JN, p.N) : p.N).Append(": ").Append(type);
            if(p.Nul == YesOrNo.Yes && type != _unknown)//unknown takes null already
                b.Append(" | null");

            b.Append(";\n");
        }

        foreach(var target in targets)
        {
            var np = target.NavProp;
            var type = json ? target.LocalName + "Json" : target.LocalName;
            b.Append(indent).Append(json ? JsonName(np.JN, np.N) : np.N).Append("?: ").Append(type).Append(target.IsList ? "[]" : "").Append(" | null;\n");
        }
    }

    /// <summary>
    /// fromJson: the short-name JSON to the readable interface; toJson: back.
    /// </summary>
    private static void WriteConverter(StringBuilder b, string indent, Entity entity, List<NavTarget> targets, bool fromJson)
    {
        var typeName = Common.GenerateTypeName(entity);
        var functionName = ToFunctionPrefix(typeName) + (fromJson ? "FromJson" : "ToJson");
        var parameter = fromJson ? "json" : "value";
        var parameterType = fromJson ? typeName + "Json" : typeName;
        var resultType = fromJson ? typeName : typeName + "Json";

        b.Append("export function ").Append(functionName).Append('(').Append(parameter).Append(": ").Append(parameterType).Append("): ").Append(resultType).Append(" {\n");
        b.Append(indent).Append("return {\n");
        foreach(var p in entity.Ps)
        {
            var from = fromJson ? JsonName(p.JN, p.N) : p.N;
            var to = fromJson ? p.N : JsonName(p.JN, p.N);
            b.Append(indent).Append(indent).Append(to).Append(": ").Append(parameter).Append('.').Append(from).Append(",\n");
        }

        foreach(var target in targets)
        {
            var np = target.NavProp;
            var from = fromJson ? JsonName(np.JN, np.N) : np.N;
            var to = fromJson ? np.N : JsonName(np.JN, np.N);
            var convert = ToFunctionPrefix(target.LocalName) + (fromJson ? "FromJson" : "ToJson");
            var source = parameter + "." + from;
            b.Append(indent).Append(indent).Append(to).Append(": ").Append(source).Append(" == null ? null : ");
            if(target.IsList)
                b.Append(source).Append(".map(").Append(convert).Append(')');
            else
                b.Append(convert).Append('(').Append(source).Append(')');

            b.Append(",\n");
        }

        b.Append(indent).Append("};\n");
        b.Append("}\n");
    }

    /// <summary>
    /// One import per related entity in another file: its interface (and with Optimize JSON its JSON interface and
    /// converters), renamed when its name is taken (the same name in another schema).
    /// </summary>
    private static void WriteImports(StringBuilder b, List<NavTarget> targets, bool optimized)
    {
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach(var target in targets)
        {
            if(target.IsSelf || !written.Add(target.LocalName))
                continue;

            b.Append("import type { ").Append(ImportName(target.TypeName, target.LocalName));
            if(optimized)
                b.Append(", ").Append(ImportName(target.TypeName + "Json", target.LocalName + "Json"));

            b.Append(" } from '").Append(target.ImportPath).Append("';\n");
            if(optimized)
            {
                b.Append("import { ").Append(ImportName(ToFunctionPrefix(target.TypeName) + "FromJson", ToFunctionPrefix(target.LocalName) + "FromJson"));
                b.Append(", ").Append(ImportName(ToFunctionPrefix(target.TypeName) + "ToJson", ToFunctionPrefix(target.LocalName) + "ToJson"));
                b.Append(" } from '").Append(target.ImportPath).Append("';\n");
            }
        }

        if(written.Count > 0)
            b.Append('\n');
    }

    /// <summary>
    /// The name in the JSON with Optimize JSON: the short name, or the C# name when the member has none.
    /// </summary>
    private static string JsonName(string jsonName, string name)
    {
        return string.IsNullOrEmpty(jsonName) ? name : jsonName;
    }

    private static string ImportName(string name, string localName)
    {
        return string.Equals(name, localName, StringComparison.Ordinal) ? name : name + " as " + localName;
    }

    /// <summary>
    /// The entity each navigation property leads to (as the C# entity generator finds it): its file, and the name it has
    /// here. Only an entity of another schema can clash (with this entity, or with an entity of the same name
    /// in yet another schema): it gets its schema in front.
    /// </summary>
    private static List<NavTarget> CollectTargets(Model model, Entity entity, string schemaName)
    {
        var targets = new List<NavTarget>();
        if(!(entity.NPs?.Count > 0))
            return targets;

        var ownName = Common.GenerateTypeName(entity);
        foreach(var np in entity.NPs)
        {
            var fk = model.FKeys.GetById(np.FKId);
            if(!(fk?.FKParts?.Count > 0))
                continue;

            var target = new NavTarget { NavProp = np, IsList = np.Mul[0] != '1' };
            if(np.End == NavPropertyEnd.Child)
            {
                target.SchemaName = fk.CSc;
                target.TypeName = Common.GenerateTypeName(fk.CEn);
            }
            else
            {
                target.SchemaName = fk.PSc;
                target.TypeName = Common.GenerateTypeName(fk.PEn);
            }

            var sameSchema = string.Equals(target.SchemaName, schemaName, StringComparison.Ordinal);
            target.IsSelf = sameSchema && string.Equals(target.TypeName, ownName, StringComparison.Ordinal);
            target.ImportPath = sameSchema ? "./" + target.TypeName : "../" + target.SchemaName + "/" + target.TypeName;
            targets.Add(target);
        }

        foreach(var target in targets)
        {
            var sameSchema = string.Equals(target.SchemaName, schemaName, StringComparison.Ordinal);
            var renamed = !sameSchema && (string.Equals(target.TypeName, ownName, StringComparison.Ordinal) || IsNameTaken(targets, target));
            target.LocalName = renamed ? target.SchemaName + target.TypeName : target.TypeName;
        }

        return targets;
    }

    /// <summary>
    /// True when another target with the same type name comes from another schema: the one not from this entity's
    /// schema is renamed.
    /// </summary>
    private static bool IsNameTaken(List<NavTarget> targets, NavTarget target)
    {
        foreach(var other in targets)
        {
            if(string.Equals(other.TypeName, target.TypeName, StringComparison.Ordinal) && !string.Equals(other.SchemaName, target.SchemaName, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary>
    /// "Customer" to "customer": the start of the converters' names.
    /// </summary>
    private static string ToFunctionPrefix(string typeName)
    {
        if(string.IsNullOrEmpty(typeName))
            return typeName;

        return char.ToLowerInvariant(typeName[0]) + typeName.Substring(1);
    }

    /// <summary>
    /// A column's TypeScript type: the type its value has in the JSON System.Text.Json writes. Numbers are numbers,
    /// dates, times, Guids and byte arrays (base64) are strings, xml is its text; spatial types have no JSON form.
    /// </summary>
    public static string MapType(Property p)
    {
        if(p.Geog || p.Geom)
            return _unknown;

        switch(p.T)
        {
            case "int":
            case "long":
            case "short":
            case "byte":
            case "float":
            case "double":
            case "decimal":
                return "number";
            case "bool":
                return "boolean";
            case "string":
            case "DateTime":
            case "DateTimeOffset":
            case "TimeSpan":
            case "Guid":
            case "byte[]":
            case "XDocument":
                return "string";
            default:
                return _unknown;
        }
    }

    /// <summary>
    /// A navigation property's entity: where its file is and the name it is known by in this file.
    /// </summary>
    private sealed class NavTarget
    {
        public NavProperty NavProp { get; set; }
        public string SchemaName { get; set; }
        public string TypeName { get; set; }
        public string LocalName { get; set; }
        public string ImportPath { get; set; }
        public bool IsList { get; set; }
        public bool IsSelf { get; set; }
    }
}
