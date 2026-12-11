#region Usings
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using SF.Models;
#endregion

namespace SF.CodeGeneration;

public static partial class RepoGenerator
{
    public static Dictionary<string, string> GenerateSQLEngine(ModelContainer modelContainer)
    {
        return SqlEngine.Generate(modelContainer);
    }

    private static class SqlEngine
    {
        private static readonly string[] _fileNames = new string[]
        {
            "Database.cs",
            "DatabaseDelete.cs",
            "DatabaseFunction.cs",
            "DatabaseInsert.cs",
            "DatabaseSelect.cs",
            "DatabaseSequence.cs",
            "DatabaseStoredProc.cs",
            "DatabaseUpdate.cs"
        };

        private static readonly string[] _sqliteFileNames = new string[]
        {
            "Database.cs",
            "DatabaseDelete.cs",
            "DatabaseFunction.cs",
            "DatabaseInsert.cs",
            "DatabaseSelect.cs",
            "DatabaseSelectWhere.cs",
            "DatabaseSequence.cs",
            "DatabaseStoredProc.cs",
            "DatabaseUpdate.cs"
        };

        private static readonly Dictionary<string, string> _fileContents = new Dictionary<string, string>(8);

        private static readonly Dictionary<string, string> _sqliteFileContents = new Dictionary<string, string>(9);

        public static Dictionary<string, string> Generate(ModelContainer modelContainer)
        {
            if(Common.IsSqlite(modelContainer))
            {
                LoadFileContents(_sqliteFileNames, _sqliteFileContents, "SF.CodeGeneration.Sqlite.");

                return PrepareFiles(modelContainer, _sqliteFileNames, _sqliteFileContents);
            }

            LoadFileContents(_fileNames, _fileContents, "SF.CodeGeneration.");

            return PrepareFiles(modelContainer, _fileNames, _fileContents);
        }

        private static void LoadFileContents(string[] fileNames, Dictionary<string, string> fileContents, string resourcePrefix)
        {
            var count = fileNames.Length;

            //all files have been loaded
            if(fileContents.Count == count)
                return;

            //get the assembly
            var assembly = Assembly.GetExecutingAssembly();

            for(var i = 0; i < count; i++)
            {
                var fileName = fileNames[i];

                //skip the ones that have already been added
                if(fileContents.ContainsKey(fileName))
                    continue;

                //component name plus the file name
                using(var stream = assembly.GetManifestResourceStream(resourcePrefix + fileName))
                {
                    using(var reader = new StreamReader(stream))
                    {
                        var content = reader.ReadToEnd();

                        fileContents.Add(fileName, content);
                    }
                }
            }
        }

        private static Dictionary<string, string> PrepareFiles(ModelContainer modelContainer, string[] fileNames, Dictionary<string, string> fileContents)
        {
            var count = fileNames.Length;

            var result = new Dictionary<string, string>(count);

            for(var i = 0; i < count; i++)
            {
                var name = fileNames[i];

                result.Add(name, PrepareFile(modelContainer, fileContents[name]));
            }

            return result;
        }

        private static string PrepareFile(ModelContainer modelContainer, string content)
        {
            var commonSettings = modelContainer.CommonSettings;

            CSharpFile.Start(commonSettings.IndentSize);

            var commonLayers = modelContainer.CommonLayers;

            var rootNamespace = commonSettings.RootNamespace;
            var commonRepoNamespace = rootNamespace + "." + commonLayers.Repository.Namespace;

            if(!content.StartsWith(Common.SharpFactoryFileMarker, StringComparison.Ordinal))//add the header only if it is not already present
            {
                var type = new ClassDeclaration
                {
                    IsPartial = true,
                    Name = "Database",
                    Namespace = commonRepoNamespace
                };

                CSharpFile.Header(type, Common.SharpFactoryFileMarker);
            }

            CSharpFile.LineNoEnding(content);

            CSharpFile.Replace("SF.Query", rootNamespace + "." + commonLayers.Query.Namespace);
            CSharpFile.Replace("SF.Repository.Common", commonRepoNamespace);

            var sqlClientNameSpace = Common.CalculateSqlClientNamespace(modelContainer);

            if(string.CompareOrdinal(sqlClientNameSpace, "System.Data.SqlClient") != 0)
                CSharpFile.Replace("System.Data.SqlClient", sqlClientNameSpace);

            CSharpFile.Footer();

            return CSharpFile.ToString();
        }
    }
}
