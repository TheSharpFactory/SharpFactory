#region Usings
using SF.Engine;
using SF.Models;
using Xunit;
#endregion

namespace SF.Tests;

/// <summary>
/// The rules for a new model, the ones the Add wizard's Connect step and the command line both apply.
/// </summary>
public sealed class NewModelValidationTests
{
    private static ConnectionInfo CreateSqlServer()
    {
        return new ConnectionInfo { Server = "localhost", Database = "Shop" };
    }

    [Fact]
    public void AValidNewModelHasNoErrors()
    {
        Assert.Empty(ModelValidation.ValidateNewModel(null, "ShopApp", "Shop", CreateSqlServer()));
    }

    //a new file: the root namespace typed for it is the one checked, and its message comes first
    [Fact]
    public void ANewFilesModelCannotBeNamedAfterItsRootNamespace()
    {
        var errors = ModelValidation.ValidateNewModel(null, "Shop", "Shop", new ConnectionInfo { Database = "Shop" });

        Assert.Equal(ModelValidation.ModelNameIsRootNamespace, errors[0]);
        Assert.Contains(ModelValidation.ServerRequired, errors);
    }

    //an existing file: its own root namespace is checked, whatever is passed
    [Fact]
    public void AnExistingFileChecksItsOwnRootNamespace()
    {
        var container = Fixtures.LoadCoverage();
        var root = container.CommonSettings.RootNamespace;

        Assert.Contains(ModelValidation.ModelNameIsRootNamespace, ModelValidation.ValidateNewModel(container, "Other", root, CreateSqlServer()));
        Assert.Empty(ModelValidation.ValidateNewModel(container, root, "Other", CreateSqlServer()));
    }

    //no root namespace: nothing to compare with, even for a blank model name
    [Fact]
    public void ABlankRootNamespaceMatchesNoName()
    {
        var errors = ModelValidation.ValidateNewModel(null, "", "", CreateSqlServer());

        Assert.DoesNotContain(ModelValidation.ModelNameIsRootNamespace, errors);
        Assert.Contains(ModelValidation.ModelNameRequired, errors);
    }

    [Fact]
    public void AModelNameTheFileHasIsRefused()
    {
        var container = Fixtures.LoadCoverage();

        Assert.Contains(ModelValidation.ModelNameExists, ModelValidation.ValidateNewModel(container, null, container.Models[0].Name, CreateSqlServer()));
    }
}
