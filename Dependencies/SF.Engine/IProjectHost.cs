#region Usings
using SF.Models;
using System.Collections.Generic;
#endregion

namespace SF.Engine;

/// <summary>
/// Where generated projects and files go. Sync writes into a solution; GenCheck writes into a plain folder.
/// </summary>
public interface IProjectHost
{
    /// <summary>
    /// Makes sure the project exists and returns its folder.
    /// </summary>
    string PrepareProject(string projectName);

    /// <summary>
    /// Where a folder of generated files that is not a project (the TypeScript folder) goes: where a project of that
    /// name would be. Nothing is created; it gets no project file and is not added to the solution.
    /// </summary>
    string GetFolder(string folderName);

    /// <summary>
    /// A path the settings give relative to the solution's folder (the TypeScript folder): from the solution's folder,
    /// or the output folder when there is no solution. An absolute path stays as it is. Nothing is created.
    /// </summary>
    string GetPath(string relativePath);

    /// <summary>
    /// Makes sure the references between the model's projects and the common projects exist.
    /// </summary>
    void PrepareReferences(ModelContainer modelContainer, Model model);

    /// <summary>
    /// Writes one generated file and adds it to <paramref name="filesInModel"/>.
    /// </summary>
    void WriteFile(List<CodeFile> filesInModel, string folder, string fileName, string content);
}
