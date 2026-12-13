#region Usings
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using SF.App.ViewModels;
using SF.Engine;
using SF.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Xunit;
#endregion

namespace SF.App.Tests;

/// <summary>
/// The SQLite behaviour of the wizards, driven headless: the state a wizard starts in, the error mapping, the
/// toggle between the two database types, the rendered SQL Server and SQLite controls, the full create/add/update/save
/// flow, the Update summary and a Ctrl+click on the selected database type.
/// </summary>
public sealed class SqliteWizardTests
{
    #region Constructor state
    [AvaloniaFact]
    public async Task ANewFileStartsOnSqlServerWithTheTypeChoice()
    {
        using(var app = new AppHarness())
        {
            var wizard = await OpenConnectStepAsync(app);

            Assert.True(wizard.IsNewContainer);
            Assert.False(wizard.IsSqlite);
            Assert.True(wizard.ShowKindChoice);
            AssertKindControls(app, true, false, false);
        }
    }

    [AvaloniaFact]
    public async Task AnEmptyContainerShowsTheTypeChoice()
    {
        using(var app = new AppHarness())
        {
            app.ViewModel.OpenFile(app.CopyFixture());
            await DeleteAllModelsAsync(app);
            Assert.Empty(app.ViewModel.Document.Container.Models);

            app.ViewModel.StartAddModel();
            var wizard = Assert.IsType<AddModelWizardViewModel>(app.ViewModel.Overlay);
            app.Pump();

            Assert.False(wizard.IsNewContainer);
            Assert.True(wizard.IsConnectionStep);
            Assert.False(wizard.IsSqlite);
            Assert.True(wizard.ShowKindChoice);
            AssertKindControls(app, true, false, false);
        }
    }

    [AvaloniaFact]
    public void ASqlServerFileKeepsItsTypeWithoutTheChoice()
    {
        using(var app = new AppHarness())
        {
            app.ViewModel.OpenFile(app.CopyFixture());
            app.ViewModel.StartAddModel();
            var wizard = Assert.IsType<AddModelWizardViewModel>(app.ViewModel.Overlay);
            app.Pump();

            Assert.False(wizard.IsSqlite);
            Assert.False(wizard.ShowKindChoice);
            AssertKindControls(app, false, false, true);
        }
    }

    [AvaloniaFact]
    public async Task ASqliteFileKeepsItsTypeWithoutTheChoice()
    {
        using(var app = new AppHarness())
        {
            var file = CreateSqliteFile(app.Folder, "Shop.db");
            await CreateSqliteModelFileAsync(app, file, "Shop");

            app.ViewModel.StartAddModel();
            var wizard = Assert.IsType<AddModelWizardViewModel>(app.ViewModel.Overlay);
            app.Pump();

            Assert.True(wizard.IsSqlite);
            Assert.False(wizard.ShowKindChoice);
            AssertKindControls(app, false, true, false);
        }
    }

    [AvaloniaFact]
    public void AddingToASqlServerFileShowsTheServerFieldsAndNotTheChoice()
    {
        using(var app = new AppHarness())
        {
            app.ViewModel.OpenFile(app.CopyFixture());
            app.ViewModel.StartAddModel();
            app.Pump();

            Assert.True(app.Find<StackPanel>("KindTextSqlServer").IsEffectivelyVisible);
            Assert.False(app.Find<ListBox>("KindChoice").IsEffectivelyVisible);
            Assert.True(app.Find<TextBox>("ServerBox").IsEffectivelyVisible);
            Assert.False(app.Find<TextBox>("SqliteFileBox").IsEffectivelyVisible);
            Assert.False(app.Find<Button>("BrowseSqliteButton").IsEffectivelyVisible);
        }
    }
    #endregion

    #region Error mapping
    [AvaloniaFact]
    public async Task ABlankFileGivesTheFileFieldError()
    {
        using(var app = new AppHarness())
        {
            var wizard = await OpenSqliteConnectStepAsync(app);
            wizard.SqliteFile = "";

            await wizard.NextCommand.ExecuteAsync(null);
            app.Pump();

            Assert.True(wizard.IsConnectionStep);
            Assert.Equal(ModelValidation.SqliteFileRequired, wizard.SqliteFileError);
            Assert.Null(wizard.DatabaseError);
            Assert.Null(wizard.Error);
            Assert.True(app.Find<TextBlock>("SqliteFileError").IsEffectivelyVisible);
        }
    }

    [AvaloniaFact]
    public async Task AMissingFileGivesTheNotFoundError()
    {
        using(var app = new AppHarness())
        {
            var wizard = await OpenSqliteConnectStepAsync(app);
            wizard.SqliteFile = Path.Combine(app.Folder, "nope.db");

            await wizard.NextCommand.ExecuteAsync(null);
            app.Pump();

            Assert.True(wizard.IsConnectionStep);
            Assert.Equal(ModelValidation.SqliteFileNotFound, wizard.SqliteFileError);
            Assert.Null(wizard.DatabaseError);
            Assert.Null(wizard.Error);
            Assert.False(File.Exists(Path.Combine(app.Folder, "nope.db")));
        }
    }

    [AvaloniaFact]
    public async Task AQuotedPathFromExplorerIsAccepted()
    {
        using(var app = new AppHarness())
        {
            var file = CreateSqliteFile(app.Folder, "Shop.db");
            var wizard = await OpenSqliteConnectStepAsync(app);
            wizard.SqliteFile = "\"" + file + "\"";

            await wizard.NextCommand.ExecuteAsync(null);
            app.Pump();

            Assert.Null(wizard.SqliteFileError);
            Assert.Null(wizard.Error);
            Assert.True(wizard.IsObjectsStep);
            Assert.Equal(file, wizard.SqliteFile);
        }
    }

    [AvaloniaFact]
    public async Task AJunkFileGivesTheFooterErrorAndStaysOnConnect()
    {
        using(var app = new AppHarness())
        {
            var junk = Path.Combine(app.Folder, "junk.db");
            File.WriteAllText(junk, "this is not a database file at all, just text, long enough to look like something");
            var wizard = await OpenSqliteConnectStepAsync(app);
            wizard.SqliteFile = junk;

            await wizard.NextCommand.ExecuteAsync(null);
            app.Pump();

            Assert.True(wizard.IsConnectionStep);
            Assert.NotNull(wizard.Error);
            Assert.Contains("not a database", wizard.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Null(wizard.SqliteFileError);
            Assert.True(app.Find<TextBlock>("WizardError").IsEffectivelyVisible);
        }
    }
    #endregion

    #region Toggling
    [AvaloniaFact]
    public async Task SwitchingTheTypeClearsEveryFieldError()
    {
        using(var app = new AppHarness())
        {
            var wizard = await OpenConnectStepAsync(app);

            //SQL Server errors: server, database, user and password
            wizard.ModelName = "Shop";
            wizard.Server = "";
            wizard.IntegratedSecurity = false;
            wizard.User = "";
            wizard.Password = "";
            await wizard.NextCommand.ExecuteAsync(null);
            Assert.NotNull(wizard.ServerError);
            Assert.NotNull(wizard.DatabaseError);
            Assert.NotNull(wizard.UserError);
            Assert.NotNull(wizard.PasswordError);

            wizard.IsSqlite = true;
            AssertNoFieldErrors(wizard);

            //the file error
            wizard.SqliteFile = "";
            await wizard.NextCommand.ExecuteAsync(null);
            Assert.Equal(ModelValidation.SqliteFileRequired, wizard.SqliteFileError);

            wizard.IsSqlite = false;
            AssertNoFieldErrors(wizard);

            //the footer error
            wizard.IsSqlite = true;
            var junk = Path.Combine(app.Folder, "junk.db");
            File.WriteAllText(junk, "this is not a database file at all, just text, long enough to look like something");
            wizard.SqliteFile = junk;
            await wizard.NextCommand.ExecuteAsync(null);
            Assert.NotNull(wizard.Error);

            wizard.IsSqlite = false;
            AssertNoFieldErrors(wizard);
        }
    }

    [AvaloniaFact]
    public async Task LoadDatabasesDoesNothingInSqliteMode()
    {
        using(var app = new AppHarness())
        {
            var wizard = await OpenSqliteConnectStepAsync(app);
            //in SQL Server mode a blank server would be refused with a server error
            wizard.Server = "";

            await wizard.LoadDatabasesCommand.ExecuteAsync(null);
            app.Pump();

            Assert.False(wizard.IsWorking);
            Assert.Empty(wizard.Databases);
            Assert.Null(wizard.ConnectedText);
            Assert.Null(wizard.ServerError);
            Assert.Null(wizard.Error);
        }
    }

    [AvaloniaFact]
    public async Task SwitchingBackToSqlServerShowsItsControlsWithTheirValues()
    {
        using(var app = new AppHarness())
        {
            var wizard = await OpenConnectStepAsync(app);
            wizard.Server = "SQL01";
            wizard.IntegratedSecurity = false;
            wizard.User = "sa";
            wizard.Password = "secret";
            wizard.Databases.Add("Shop");
            wizard.SelectedDatabase = "Shop";
            app.Pump();

            wizard.IsSqlite = true;
            app.Pump();
            Assert.False(app.Find<TextBox>("ServerBox").IsEffectivelyVisible);
            Assert.True(app.Find<TextBox>("SqliteFileBox").IsEffectivelyVisible);

            wizard.IsSqlite = false;
            app.Pump();

            Assert.True(app.Find<TextBox>("ServerBox").IsEffectivelyVisible);
            Assert.True(app.Find<TextBox>("UserBox").IsEffectivelyVisible);
            Assert.True(app.Find<TextBox>("PasswordBox").IsEffectivelyVisible);
            Assert.True(app.Find<ComboBox>("DatabaseBox").IsEffectivelyVisible);
            Assert.False(app.Find<TextBox>("SqliteFileBox").IsEffectivelyVisible);
            Assert.Equal("SQL01", app.Find<TextBox>("ServerBox").Text);
            Assert.Equal("sa", app.Find<TextBox>("UserBox").Text);
            Assert.Equal("secret", app.Find<TextBox>("PasswordBox").Text);
            Assert.Equal("Shop", app.Find<ComboBox>("DatabaseBox").SelectedItem);
            Assert.Equal("SQL01", wizard.Server);
            Assert.Equal("sa", wizard.User);
            Assert.Equal("Shop", wizard.SelectedDatabase);
            Assert.False(wizard.IntegratedSecurity);
        }
    }
    #endregion

    #region Browse
    [AvaloniaFact]
    public async Task BrowseSetsTheFileAndACancelKeepsIt()
    {
        using(var app = new AppHarness())
        {
            var file = CreateSqliteFile(app.Folder, "Shop.db");
            var wizard = await OpenSqliteConnectStepAsync(app);

            app.Dialogs.SqliteFileToOpen = file;
            await wizard.BrowseSqliteFileCommand.ExecuteAsync(null);
            app.Pump();
            Assert.Equal(file, wizard.SqliteFile);
            Assert.Equal(file, app.Find<TextBox>("SqliteFileBox").Text);

            //the dialog is cancelled
            app.Dialogs.SqliteFileToOpen = null;
            await wizard.BrowseSqliteFileCommand.ExecuteAsync(null);
            app.Pump();
            Assert.Equal(file, wizard.SqliteFile);
            Assert.Equal(file, app.Find<TextBox>("SqliteFileBox").Text);
        }
    }
    #endregion

    #region The rendered Connect step
    [AvaloniaFact]
    public async Task TheSqlServerConnectStepShowsOnlySqlServerControls()
    {
        using(var app = new AppHarness())
        {
            var wizard = await OpenConnectStepAsync(app);

            Assert.True(app.Find<CheckBox>("IntegratedSecurityBox").IsEffectivelyVisible);
            Assert.True(app.Find<TextBox>("ServerBox").IsEffectivelyVisible);
            Assert.True(app.Find<ComboBox>("DatabaseBox").IsEffectivelyVisible);
            Assert.True(app.Find<Button>("LoadDatabasesButton").IsEffectivelyVisible);

            //Windows authentication: no user and password, and nothing connected yet
            Assert.False(app.Find<TextBox>("UserBox").IsEffectivelyVisible);
            Assert.False(app.Find<TextBox>("PasswordBox").IsEffectivelyVisible);
            Assert.False(app.Find<Grid>("ConnectedLine").IsEffectivelyVisible);

            wizard.IntegratedSecurity = false;
            app.Pump();
            Assert.True(app.Find<TextBox>("UserBox").IsEffectivelyVisible);
            Assert.True(app.Find<TextBox>("PasswordBox").IsEffectivelyVisible);

            wizard.ConnectedText = "Connected to SQL01 as sa · 3 databases";
            app.Pump();
            Assert.True(app.Find<Grid>("ConnectedLine").IsEffectivelyVisible);
            Assert.Equal("Connected to SQL01 as sa · 3 databases", app.Find<TextBlock>("ConnectedText").Text);

            Assert.False(app.Find<TextBox>("SqliteFileBox").IsEffectivelyVisible);
            Assert.False(app.Find<Button>("BrowseSqliteButton").IsEffectivelyVisible);
            Assert.False(app.Find<Border>("SqliteNote").IsEffectivelyVisible);
        }
    }

    [AvaloniaFact]
    public async Task TheSqliteConnectStepShowsOnlySqliteControls()
    {
        using(var app = new AppHarness())
        {
            var wizard = await OpenConnectStepAsync(app);
            wizard.IntegratedSecurity = false;
            wizard.ConnectedText = "Connected to SQL01 as sa · 3 databases";
            wizard.IsSqlite = true;
            app.Pump();

            Assert.True(app.Find<TextBox>("SqliteFileBox").IsEffectivelyVisible);
            Assert.True(app.Find<Button>("BrowseSqliteButton").IsEffectivelyVisible);
            Assert.True(app.Find<Border>("SqliteNote").IsEffectivelyVisible);

            Assert.False(app.Find<CheckBox>("IntegratedSecurityBox").IsEffectivelyVisible);
            Assert.False(app.Find<TextBox>("ServerBox").IsEffectivelyVisible);
            Assert.False(app.Find<TextBox>("UserBox").IsEffectivelyVisible);
            Assert.False(app.Find<TextBox>("PasswordBox").IsEffectivelyVisible);
            Assert.False(app.Find<ComboBox>("DatabaseBox").IsEffectivelyVisible);
            Assert.False(app.Find<Button>("LoadDatabasesButton").IsEffectivelyVisible);
            Assert.False(app.Find<Grid>("ConnectedLine").IsEffectivelyVisible);
        }
    }
    #endregion

    #region The full flow
    [AvaloniaFact]
    public async Task CreateAddUpdateAndSaveASqliteModelFile()
    {
        using(var app = new AppHarness())
        {
            var file = CreateSqliteFile(app.Folder, "Shop.db");

            //create the model file on SQLite
            await CreateSqliteModelFileAsync(app, file, "Shop");
            Assert.Single(app.ViewModel.Document.Container.Models);

            //add a second model to the same file: the type is the file's, no choice
            app.ViewModel.StartAddModel();
            var second = Assert.IsType<AddModelWizardViewModel>(app.ViewModel.Overlay);
            app.Pump();
            Assert.True(second.IsSqlite);
            Assert.False(second.ShowKindChoice);
            await FinishModelAsync(app, second, "ShopTwo", file);

            var models = app.ViewModel.Document.Container.Models;
            Assert.Equal(2, models.Count);
            foreach(var model in models)
            {
                Assert.Equal(DatabaseKind.Sqlite, model.ConInfo.Kind);
                AssertSameNames(new List<string> { "Employee", "Region", "Store" }, ReadObjectNames(model, CategoryNames.Entities));
                AssertSameNames(new List<string> { "StoreCount" }, ReadObjectNames(model, CategoryNames.Views));
                Assert.False(HasProperty(model, "Region", "Notes"));
            }

            //the database gets a column, and the second model is updated
            RunSql(file, "ALTER TABLE Region ADD COLUMN Notes TEXT;");
            Assert.Equal("ShopTwo", app.ViewModel.SelectedModel.Name);
            app.ViewModel.StartUpdateModel();
            var update = Assert.IsType<UpdateModelWizardViewModel>(app.ViewModel.Overlay);
            app.Pump();
            await update.NextCommand.ExecuteAsync(null);
            app.Pump();
            Assert.Null(update.Error);
            Assert.True(update.IsObjectsStep);
            await update.NextCommand.ExecuteAsync(null);
            app.Pump();
            Assert.True(update.Succeeded, update.Progress.ErrorText);
            update.DoneCommand.Execute(null);
            app.Pump();

            var updated = app.ViewModel.SelectedModel;
            Assert.Equal("ShopTwo", updated.Name);
            Assert.Equal(DatabaseKind.Sqlite, updated.ConInfo.Kind);
            Assert.True(HasProperty(updated, "Region", "Notes"));
            Assert.False(HasProperty(app.ViewModel.Document.Container.Models[0], "Region", "Notes"));
            Assert.Equal(2, app.ViewModel.Document.Container.Models.Count);

            //save with the app's save path and load it back with the file check
            var saved = Path.Combine(app.Folder, "Shop.edmj");
            app.Dialogs.ModelFileToSave = saved;
            await app.ViewModel.SaveCommand.ExecuteAsync(null);
            Assert.True(File.Exists(saved));

            var loaded = ModelFileCheck.Load(saved, out var problem);
            Assert.Null(problem);
            Assert.NotNull(loaded);
            Assert.Equal(2, loaded.Models.Count);
            foreach(var model in loaded.Models)
            {
                Assert.Equal(DatabaseKind.Sqlite, model.ConInfo.Kind);
                Assert.Equal(file, model.ConInfo.Server);
            }

            Assert.True(HasProperty(loaded.Models[1], "Region", "Notes"));
        }
    }
    #endregion

    #region Update summary
    [AvaloniaFact]
    public async Task TheUpdateSummaryOfASqliteModelShowsTheFileAndNoSignIn()
    {
        using(var app = new AppHarness())
        {
            var file = CreateSqliteFile(app.Folder, "Shop.db");
            await CreateSqliteModelFileAsync(app, file, "Shop");

            app.ViewModel.StartUpdateModel();
            var update = Assert.IsType<UpdateModelWizardViewModel>(app.ViewModel.Overlay);
            app.Pump();

            Assert.True(update.IsSummaryStep);
            var summaryFile = app.Find<TextBlock>("SummarySqliteFile");
            Assert.True(summaryFile.IsEffectivelyVisible);
            Assert.Equal(file, summaryFile.Text);
            Assert.False(app.Find<TextBlock>("SummarySignIn").IsEffectivelyVisible);
            Assert.False(app.Find<TextBlock>("SummaryServer").IsEffectivelyVisible);
            Assert.False(app.Find<TextBlock>("SummaryServerLabel").IsEffectivelyVisible);
            Assert.False(app.Find<TextBlock>("SummaryDatabase").IsEffectivelyVisible);
            update.CancelCommand.Execute(null);
        }
    }

    [AvaloniaFact]
    public void TheUpdateSummaryOfASqlServerModelShowsTheServerDatabaseAndSignIn()
    {
        using(var app = new AppHarness())
        {
            app.ViewModel.OpenFile(app.CopyFixture());
            var conInfo = app.ViewModel.SelectedModel.ConInfo;
            Assert.False(string.IsNullOrEmpty(conInfo.Server));
            Assert.False(string.IsNullOrEmpty(conInfo.Database));

            app.ViewModel.StartUpdateModel();
            var update = Assert.IsType<UpdateModelWizardViewModel>(app.ViewModel.Overlay);
            app.Pump();

            Assert.True(update.IsSummaryStep);
            Assert.Equal(conInfo.Server, app.Find<TextBlock>("SummaryServer").Text);
            Assert.Equal(conInfo.Database, app.Find<TextBlock>("SummaryDatabase").Text);
            var signIn = app.Find<TextBlock>("SummarySignIn");
            Assert.True(signIn.IsEffectivelyVisible);
            Assert.False(string.IsNullOrEmpty(signIn.Text));
            Assert.Equal(update.SignInText, signIn.Text);
            //the fixture signs in with Windows authentication
            Assert.Equal("Windows authentication", signIn.Text);
            Assert.False(app.Find<TextBlock>("SummarySqliteFile").IsEffectivelyVisible);
            update.CancelCommand.Execute(null);
        }
    }
    #endregion

    #region Ctrl+click on the type
    [AvaloniaFact]
    public async Task ACtrlClickOnTheSelectedSqlServerTypeKeepsIt()
    {
        using(var app = new AppHarness())
        {
            var wizard = await OpenConnectStepAsync(app);
            var choice = app.Find<ListBox>("KindChoice");
            var sqlServer = app.Find<ListBoxItem>("SqlServerChoice");

            ClickControl(app, sqlServer, RawInputModifiers.Control);

            Assert.False(wizard.IsSqlite);
            Assert.Equal(0, wizard.DatabaseKindIndex);
            Assert.Equal(0, choice.SelectedIndex);
            Assert.True(sqlServer.IsSelected);
            Assert.True(app.Find<TextBox>("ServerBox").IsEffectivelyVisible);
        }
    }

    [AvaloniaFact]
    public async Task ACtrlClickOnTheSelectedSqliteTypeKeepsIt()
    {
        using(var app = new AppHarness())
        {
            var wizard = await OpenConnectStepAsync(app);
            var choice = app.Find<ListBox>("KindChoice");
            var sqlite = app.Find<ListBoxItem>("SqliteChoice");

            ClickControl(app, sqlite, RawInputModifiers.None);
            Assert.True(wizard.IsSqlite);

            ClickControl(app, sqlite, RawInputModifiers.Control);

            Assert.True(wizard.IsSqlite);
            Assert.Equal(1, wizard.DatabaseKindIndex);
            Assert.Equal(1, choice.SelectedIndex);
            Assert.True(sqlite.IsSelected);
            Assert.False(app.Find<ListBoxItem>("SqlServerChoice").IsSelected);
            Assert.True(app.Find<TextBox>("SqliteFileBox").IsEffectivelyVisible);
        }
    }

    [AvaloniaFact]
    public async Task APlainClickSwitchesTheType()
    {
        using(var app = new AppHarness())
        {
            var wizard = await OpenConnectStepAsync(app);
            var choice = app.Find<ListBox>("KindChoice");
            var sqlServer = app.Find<ListBoxItem>("SqlServerChoice");
            var sqlite = app.Find<ListBoxItem>("SqliteChoice");

            ClickControl(app, sqlite, RawInputModifiers.None);
            Assert.True(wizard.IsSqlite);
            Assert.Equal(1, choice.SelectedIndex);
            Assert.True(sqlite.IsSelected);

            ClickControl(app, sqlServer, RawInputModifiers.None);
            Assert.False(wizard.IsSqlite);
            Assert.Equal(0, choice.SelectedIndex);
            Assert.True(sqlServer.IsSelected);
        }
    }
    #endregion

    #region Helpers
    /// <summary>
    /// A new model file's wizard, moved on to the Connect step (SQL Server mode).
    /// </summary>
    private static async Task<AddModelWizardViewModel> OpenConnectStepAsync(AppHarness app)
    {
        await app.ViewModel.NewCommand.ExecuteAsync(null);
        var wizard = Assert.IsType<AddModelWizardViewModel>(app.ViewModel.Overlay);
        wizard.RootNamespace = "MyApp";
        await wizard.NextCommand.ExecuteAsync(null);
        app.Pump();
        Assert.True(wizard.IsConnectionStep);
        return wizard;
    }

    private static async Task<AddModelWizardViewModel> OpenSqliteConnectStepAsync(AppHarness app)
    {
        var wizard = await OpenConnectStepAsync(app);
        wizard.IsSqlite = true;
        wizard.ModelName = "Shop";
        app.Pump();
        return wizard;
    }

    /// <summary>
    /// Creates a model file on SQLite from the file: the same steps a user takes, ending on the Models page.
    /// </summary>
    private static async Task CreateSqliteModelFileAsync(AppHarness app, string file, string name)
    {
        var wizard = await OpenSqliteConnectStepAsync(app);
        await FinishModelAsync(app, wizard, name, file);
    }

    /// <summary>
    /// From the Connect step: name and file, all objects, build, Done.
    /// </summary>
    private static async Task FinishModelAsync(AppHarness app, AddModelWizardViewModel wizard, string name, string file)
    {
        wizard.ModelName = name;
        wizard.SqliteFile = file;
        await wizard.NextCommand.ExecuteAsync(null);
        app.Pump();
        Assert.Null(wizard.Error);
        Assert.True(wizard.IsObjectsStep);

        wizard.Chooser.SelectAllCommand.Execute(null);
        await wizard.NextCommand.ExecuteAsync(null);
        app.Pump();
        Assert.True(wizard.Succeeded, wizard.Progress.ErrorText);
        wizard.DoneCommand.Execute(null);
        app.Pump();
        Assert.Null(app.ViewModel.Overlay);
    }

    private static async Task DeleteAllModelsAsync(AppHarness app)
    {
        while(app.ViewModel.Document.Container.Models.Count > 0)
        {
            var deleting = app.ViewModel.DeleteSelectedModelAsync();
            app.Pump();
            var dialog = app.ViewModel.Dialog;
            dialog.ChooseCommand.Execute(dialog.Buttons[1]);
            await deleting;
            app.Pump();
        }
    }

    private static void AssertKindControls(AppHarness app, bool choiceVisible, bool sqliteTextVisible, bool sqlServerTextVisible)
    {
        Assert.Equal(choiceVisible, app.Find<ListBox>("KindChoice").IsEffectivelyVisible);
        Assert.Equal(sqliteTextVisible, app.Find<StackPanel>("KindTextSqlite").IsEffectivelyVisible);
        Assert.Equal(sqlServerTextVisible, app.Find<StackPanel>("KindTextSqlServer").IsEffectivelyVisible);
    }

    private static void AssertNoFieldErrors(AddModelWizardViewModel wizard)
    {
        Assert.Null(wizard.ServerError);
        Assert.Null(wizard.DatabaseError);
        Assert.Null(wizard.UserError);
        Assert.Null(wizard.PasswordError);
        Assert.Null(wizard.SqliteFileError);
        Assert.Null(wizard.Error);
    }

    /// <summary>
    /// A real mouse click on the middle of the control, with the given modifier keys held.
    /// </summary>
    private static void ClickControl(AppHarness app, Control control, RawInputModifiers modifiers)
    {
        var middle = new Point(control.Bounds.Width / 2, control.Bounds.Height / 2);
        var point = control.TranslatePoint(middle, app.Window).Value;
        app.Window.MouseMove(point, modifiers);
        app.Window.MouseDown(point, MouseButton.Left, modifiers);
        app.Window.MouseUp(point, MouseButton.Left, modifiers);
        app.Pump();
    }

    private static List<string> ReadObjectNames(Model model, string category)
    {
        var names = new List<string>();
        foreach(var schema in model.Categories.GetByName(category).Schemas)
        {
            var entities = category == CategoryNames.Views ? schema.Views : schema.Entities;
            foreach(var entity in entities)
                names.Add(entity.SN);
        }

        return names;
    }

    private static bool HasProperty(Model model, string table, string column)
    {
        foreach(var schema in model.Categories.GetByName(CategoryNames.Entities).Schemas)
        {
            foreach(var entity in schema.Entities)
            {
                if(entity.SN != table)
                    continue;

                foreach(var property in entity.Ps)
                {
                    if(property.SN == column)
                        return true;
                }
            }
        }

        return false;
    }

    private static void AssertSameNames(List<string> expected, List<string> actual)
    {
        expected.Sort(StringComparer.Ordinal);
        actual.Sort(StringComparer.Ordinal);
        Assert.Equal(expected, actual);
    }

    private static string CreateSqliteFile(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        RunSql(path,
            "CREATE TABLE Region (RegionId INTEGER NOT NULL PRIMARY KEY, Name TEXT NOT NULL);" +
            "CREATE TABLE Store (StoreId INTEGER NOT NULL PRIMARY KEY, RegionId INTEGER NOT NULL REFERENCES Region (RegionId), Name TEXT NOT NULL);" +
            "CREATE TABLE Employee (EmployeeId INTEGER NOT NULL PRIMARY KEY, StoreId INTEGER NOT NULL REFERENCES Store (StoreId), FullName TEXT NOT NULL, HiredOn TEXT);" +
            "CREATE VIEW StoreCount AS SELECT RegionId, COUNT(*) AS Stores FROM Store GROUP BY RegionId;");
        return path;
    }

    private static void RunSql(string path, string sql)
    {
        var connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();
        using(var connection = new SqliteConnection(connectionString))
        {
            connection.Open();
            using(var command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }
        }
    }
    #endregion
}
