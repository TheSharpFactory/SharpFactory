#region Usings
using System;
using System.Text.Json.Serialization;
#endregion

namespace SF.Models;

public sealed class CommonSettings : ModelBase
{
    private string _dependenciesFolder = "";
    private string _rootNamespace = "";
    private int _indentSize = 0;
    private YesOrNo _useRootNSInProjectName = YesOrNo.Yes;
    private TargetFrameworks? _targetFramework = null;
    private YesOrNo _enableSystemTextJson = YesOrNo.No;
    private YesOrNo _optimizeJson = YesOrNo.No;
    private YesOrNo _generateTypeScript = YesOrNo.No;
    private string _typeScriptFolder;//null when not set: model files without one stay as they are

    //its default is Yes (1): No (0) must be written too, or it reads back as Yes
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public YesOrNo UseRootNSInProjectName
    {
        get
        {
            return _useRootNSInProjectName;
        }
        set
        {
            if(_useRootNSInProjectName != value)
            {
                _useRootNSInProjectName = value;
                OnPropertyChanged(nameof(UseRootNSInProjectName));
            }
        }
    }
    public string RootNamespace
    {
        get
        {
            return _rootNamespace;
        }
        set
        {
            if(_rootNamespace != value)
            {
                _rootNamespace = value;
                OnPropertyChanged(nameof(RootNamespace));
            }
        }
    }
    public string DependenciesFolder
    {
        get
        {
            return _dependenciesFolder;
        }
        set
        {
            if(_dependenciesFolder != value)
            {
                _dependenciesFolder = value;
                OnPropertyChanged(nameof(DependenciesFolder));
            }
        }
    }
    public int IndentSize
    {
        get
        {
            return _indentSize;
        }
        set
        {
            if(_indentSize != value)
            {
                _indentSize = value;

                OnPropertyChanged(nameof(IndentSize));
            }
        }
    }
    public TargetFrameworks? TargetFramework
    {
        get
        {
            //models that never picked a target framework default to .NET 10
            return _targetFramework ?? TargetFrameworks.NET10;
        }
        set
        {
            //models saved with a framework that is no longer supported load as .NET 10
            if(value.HasValue && !Enum.IsDefined(typeof(TargetFrameworks), value.Value))
                value = TargetFrameworks.NET10;

            if(_targetFramework != value)
            {
                _targetFramework = value;
                OnPropertyChanged(nameof(TargetFramework));
            }
        }
    }

    /// <summary>
    /// Enable System.Text.Json: the Entities project gets a System.Text.Json source generation context for each database, so its classes serialize and deserialize fast
    /// </summary>
    public YesOrNo EnableSystemTextJson
    {
        get
        {
            return _enableSystemTextJson;
        }
        set
        {
            if(_enableSystemTextJson != value)
            {
                _enableSystemTextJson = value;
                OnPropertyChanged(nameof(EnableSystemTextJson));
            }
        }
    }
    /// <summary>
    /// Optimize JSON: each property of the Entities project's classes gets a short JSON name (A..Z, A0..A9, AA..) with [JsonPropertyName]
    /// </summary>
    public YesOrNo OptimizeJson
    {
        get
        {
            return _optimizeJson;
        }
        set
        {
            if(_optimizeJson != value)
            {
                _optimizeJson = value;
                OnPropertyChanged(nameof(OptimizeJson));
            }
        }
    }

    /// <summary>
    /// Generate TypeScript: a folder (TypeScriptFolder, or one beside the projects) with a TypeScript interface for each table and view, a mirror of
    /// the Entities project (with converters from and to Optimize JSON's short names when that is on)
    /// </summary>
    public YesOrNo GenerateTypeScript
    {
        get
        {
            return _generateTypeScript;
        }
        set
        {
            if(_generateTypeScript != value)
            {
                _generateTypeScript = value;
                OnPropertyChanged(nameof(GenerateTypeScript));
            }
        }
    }

    /// <summary>
    /// TypeScript Folder: where Generate TypeScript writes its files, relative to the solution's folder like the
    /// dependencies folder ("web/src/models"). Null or empty: a folder named like a project beside the projects
    /// </summary>
    public string TypeScriptFolder
    {
        get
        {
            return _typeScriptFolder;
        }
        set
        {
            if(_typeScriptFolder != value)
            {
                _typeScriptFolder = value;
                OnPropertyChanged(nameof(TypeScriptFolder));
            }
        }
    }

    public CommonSettings Clone()
    {
        var result = new CommonSettings
        {
            DependenciesFolder = _dependenciesFolder,
            IndentSize = _indentSize,
            RootNamespace = _rootNamespace,
            UseRootNSInProjectName = _useRootNSInProjectName,
            TargetFramework = _targetFramework,
            EnableSystemTextJson = _enableSystemTextJson,
            OptimizeJson = _optimizeJson,
            GenerateTypeScript = _generateTypeScript,
            TypeScriptFolder = _typeScriptFolder,
        };
        return result;
    }
}
