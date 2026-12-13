#region Usings
using SF.Models;
#endregion

namespace SF.CodeGeneration;

/// <summary>
/// What is done with each class of the Entities project.
/// </summary>
internal abstract class EntityClassVisitor
{
    public abstract void Visit(Schema schema, string className, PropertyCollection props);
}

/// <summary>
/// Every class the Entities project has for a database, in generation order: tables, views, then the request and
/// result classes of procedures and functions (the same conditions as their files).
/// </summary>
internal sealed class EntityClassWalker
{
    private readonly Model _model;

    public EntityClassWalker(Model model)
    {
        _model = model;
    }

    public void Walk(EntityClassVisitor visitor)
    {
        WalkEntities(visitor, CategoryNames.Entities, false);
        WalkEntities(visitor, CategoryNames.Views, true);
        WalkStoredProcs(visitor);
        WalkFunctions(visitor);
    }

    private void WalkEntities(EntityClassVisitor visitor, string categoryName, bool isView)
    {
        var category = FindCategory(categoryName);
        if(category?.Schemas == null)
            return;

        foreach(var schema in category.Schemas)
        {
            var entities = isView ? schema.Views : schema.Entities;
            if(entities == null)
                continue;

            foreach(var entity in entities)
                visitor.Visit(schema, Common.GenerateTypeName(entity), entity.Ps);
        }
    }

    private void WalkStoredProcs(EntityClassVisitor visitor)
    {
        var category = FindCategory(CategoryNames.Procs);
        if(category?.Schemas == null)
            return;

        foreach(var schema in category.Schemas)
        {
            if(schema.StoredProcs == null)
                continue;

            foreach(var proc in schema.StoredProcs)
            {
                if(!(proc.Par?.Count > 0) && proc.En == null)
                    continue;

                if(proc.HPar)
                    visitor.Visit(schema, Common.GenerateRequestTypeName(proc.N), proc.Par);

                if(proc.REn)
                    visitor.Visit(schema, proc.En.N, proc.En.Ps);
            }
        }
    }

    private void WalkFunctions(EntityClassVisitor visitor)
    {
        var category = FindCategory(CategoryNames.Funcs);
        if(category?.Schemas == null)
            return;

        foreach(var schema in category.Schemas)
        {
            if(schema.Functions == null)
                continue;

            foreach(var func in schema.Functions)
            {
                if(!(func.Par?.Count > 0) && func.En == null)
                    continue;

                if(func.Par?.Count > 0)
                    visitor.Visit(schema, Common.GenerateRequestTypeName(func.N), func.Par);

                if(func.En?.Ps?.Count > 0)
                    visitor.Visit(schema, func.En.N, func.En.Ps);
            }
        }
    }

    private Category FindCategory(string categoryName)
    {
        if(_model.Categories == null || !_model.Categories.Contains(categoryName))
            return null;

        return _model.Categories.GetByName(categoryName);
    }
}
