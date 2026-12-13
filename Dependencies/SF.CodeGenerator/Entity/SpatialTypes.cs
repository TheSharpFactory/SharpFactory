#region Usings
using SF.Models;
#endregion

namespace SF.CodeGeneration;

/// <summary>
/// geography and geometry columns: their C# types (SqlGeography, SqlGeometry) come from the Microsoft.SqlServer.Types
/// package, which the database's Entities project needs to compile (the projects that use its classes get it through
/// their reference to it).
/// </summary>
public static class SpatialTypes
{
    public const string PackageName = "Microsoft.SqlServer.Types";
    public const string PackageVersion = "170.1000.7";

    /// <summary>
    /// True when a class of the database's Entities project has a geography or geometry property, or a scalar function
    /// returns one (its repository method's return type).
    /// </summary>
    public static bool IsUsedBy(Model model)
    {
        var finder = new SpatialFinder();
        new EntityClassWalker(model).Walk(finder);
        return finder.Found || HasSpatialScalarFunction(model);
    }

    private static bool HasSpatialScalarFunction(Model model)
    {
        if(model.Categories == null || !model.Categories.Contains(CategoryNames.Funcs))
            return false;

        foreach(var schema in model.Categories.GetByName(CategoryNames.Funcs).Schemas)
        {
            if(schema.Functions == null)
                continue;

            foreach(var func in schema.Functions)
            {
                if(func.Sc != null && (func.Sc.Geog || func.Sc.Geom))
                    return true;
            }
        }

        return false;
    }

    private sealed class SpatialFinder : EntityClassVisitor
    {
        public bool Found { get; private set; }

        public override void Visit(Schema schema, string className, PropertyCollection props)
        {
            if(Found || props == null)
                return;

            foreach(var p in props)
            {
                if(p.Geog || p.Geom)
                {
                    Found = true;
                    return;
                }
            }
        }
    }
}
