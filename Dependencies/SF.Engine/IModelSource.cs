#region Usings
using SF.Models;
using SF.Utils;
using System.Collections.Generic;
#endregion

namespace SF.Engine;

/// <summary>
/// A database reader for the model update: reads a model's objects again and merges them into the model.
/// <see cref="ModelBuilder"/> is the SQL Server one.
/// </summary>
public interface IModelSource
{
    DBObjectCategoryCollection ReadForUpdate(Model model);

    Model Update(Model currentModel, DBObjectCategoryCollection dbCategories, IProgressLog log, List<string> notSupported);
}
