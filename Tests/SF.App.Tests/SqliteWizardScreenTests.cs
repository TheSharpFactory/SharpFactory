#region Usings
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using SF.App.ViewModels;
using SF.Engine;
using SF.Models;
using System.IO;
using System.Threading.Tasks;
using Xunit;
#endregion

namespace SF.App.Tests;

/// <summary>
/// The SQLite parts of the wizards, screen by screen: the database type choice, the SQLite connection step,
/// a second model in a SQLite file, and the Update summary for both database types.
/// </summary>
public sealed class SqliteWizardScreenTests
{
    [AvaloniaFact]
    public async Task TheWizardsShowTheSqliteScreens()
    {
        using(var app = new AppHarness())
        {
            var file = CreateSqliteFile(app.Folder);

            //the Connect step of a new model file, in SQL Server mode
            await app.ViewModel.NewCommand.ExecuteAsync(null);
            var wizard = Assert.IsType<AddModelWizardViewModel>(app.ViewModel.Overlay);
            wizard.RootNamespace = "MyApp";
            await wizard.NextCommand.ExecuteAsync(null);
            app.Pump();

            Assert.True(wizard.IsConnectionStep);
            var choice = app.Find<ListBox>("KindChoice");
            Assert.True(choice.IsEffectivelyVisible);
            Assert.True(app.Find<ListBoxItem>("SqlServerChoice").IsSelected);
            Assert.False(app.Find<ListBoxItem>("SqliteChoice").IsSelected);
            Assert.True(app.Find<TextBox>("ServerBox").IsEffectivelyVisible);
            Assert.False(app.Find<TextBox>("SqliteFileBox").IsEffectivelyVisible);
            app.Screenshot("sqlite_01_connect_sqlserver");

            //switch to SQLite through the choice
            choice.SelectedIndex = 1;
            app.Pump();

            Assert.True(wizard.IsSqlite);
            Assert.True(app.Find<ListBoxItem>("SqliteChoice").IsSelected);
            Assert.True(app.Find<TextBox>("SqliteFileBox").IsEffectivelyVisible);
            Assert.True(app.Find<Button>("BrowseSqliteButton").IsEffectivelyVisible);
            Assert.False(app.Find<TextBox>("ServerBox").IsEffectivelyVisible);
            Assert.False(app.Find<ComboBox>("DatabaseBox").IsEffectivelyVisible);
            Assert.False(app.Find<Button>("LoadDatabasesButton").IsEffectivelyVisible);
            app.Screenshot("sqlite_02_connect_sqlite_empty");

            //Next with a blank file
            wizard.ModelName = "Shop";
            await wizard.NextCommand.ExecuteAsync(null);
            app.Pump();

            Assert.True(wizard.IsConnectionStep);
            var error = app.Find<TextBlock>("SqliteFileError");
            Assert.True(error.IsEffectivelyVisible);
            Assert.Equal(ModelValidation.SqliteFileRequired, error.Text);
            app.Screenshot("sqlite_03_connect_sqlite_error");

            //Browse
            app.Dialogs.SqliteFileToOpen = file;
            await wizard.BrowseSqliteFileCommand.ExecuteAsync(null);
            app.Pump();

            Assert.Equal(file, wizard.SqliteFile);
            Assert.Null(wizard.SqliteFileError);
            Assert.False(app.Find<TextBlock>("SqliteFileError").IsEffectivelyVisible);
            Assert.Equal(file, app.Find<TextBox>("SqliteFileBox").Text);
            app.Screenshot("sqlite_04_connect_sqlite_file");

            //Next reads the file; all objects; the model builds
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
            Assert.Single(app.ViewModel.Document.Container.Models);
            Assert.Equal(DatabaseKind.Sqlite, app.ViewModel.Document.Container.Models[0].ConInfo.Kind);

            //a second model in that file: no choice, a line about the type
            app.ViewModel.StartAddModel();
            var second = Assert.IsType<AddModelWizardViewModel>(app.ViewModel.Overlay);
            app.Pump();

            Assert.False(second.ShowKindChoice);
            Assert.True(second.IsSqlite);
            Assert.False(app.Find<ListBox>("KindChoice").IsEffectivelyVisible);
            Assert.True(app.Find<StackPanel>("KindTextSqlite").IsEffectivelyVisible);
            Assert.False(app.Find<StackPanel>("KindTextSqlServer").IsEffectivelyVisible);
            Assert.True(app.Find<TextBox>("SqliteFileBox").IsEffectivelyVisible);
            app.Screenshot("sqlite_05_second_model");
            second.CancelCommand.Execute(null);
            app.Pump();

            //the Update wizard of the SQLite model
            app.ViewModel.StartUpdateModel();
            var update = Assert.IsType<UpdateModelWizardViewModel>(app.ViewModel.Overlay);
            app.Pump();

            Assert.True(update.IsSummaryStep);
            var summaryFile = app.Find<TextBlock>("SummarySqliteFile");
            Assert.True(summaryFile.IsEffectivelyVisible);
            Assert.Equal(file, summaryFile.Text);
            Assert.False(app.Find<TextBlock>("SummaryServer").IsEffectivelyVisible);
            Assert.False(app.Find<TextBlock>("SummaryDatabase").IsEffectivelyVisible);
            app.Screenshot("sqlite_06_update_summary_sqlite");
            update.CancelCommand.Execute(null);
        }
    }

    [AvaloniaFact]
    public void TheUpdateSummaryOfASqlServerModelShowsTheServer()
    {
        using(var app = new AppHarness())
        {
            app.ViewModel.OpenFile(app.CopyFixture());
            app.ViewModel.StartUpdateModel();
            var update = Assert.IsType<UpdateModelWizardViewModel>(app.ViewModel.Overlay);
            app.Pump();

            Assert.True(update.IsSummaryStep);
            Assert.True(app.Find<TextBlock>("SummaryServer").IsEffectivelyVisible);
            Assert.True(app.Find<TextBlock>("SummaryDatabase").IsEffectivelyVisible);
            Assert.False(app.Find<TextBlock>("SummarySqliteFile").IsEffectivelyVisible);
            app.Screenshot("sqlite_07_update_summary_sqlserver");
            update.CancelCommand.Execute(null);
        }
    }

    [AvaloniaFact]
    public void TheWelcomePageMentionsSqlite()
    {
        using(var app = new AppHarness())
        {
            app.ViewModel.Navigate(app.ViewModel.Welcome);
            app.Pump();

            Assert.True(app.Find<Button>("WelcomeNewButton").IsEffectivelyVisible);
            var mentioned = false;
            foreach(var text in app.FindAll<TextBlock>())
            {
                if(text.IsEffectivelyVisible && text.Text != null && text.Text.Contains("SQLite"))
                    mentioned = true;
            }

            Assert.True(mentioned, "No text on the Welcome page mentions SQLite.");
            app.Screenshot("sqlite_08_welcome");
        }
    }

    private static string CreateSqliteFile(string folder)
    {
        var path = Path.Combine(folder, "Shop.db");
        var connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();
        using(var connection = new SqliteConnection(connectionString))
        {
            connection.Open();
            using(var command = connection.CreateCommand())
            {
                command.CommandText =
                    "CREATE TABLE Region (RegionId INTEGER NOT NULL PRIMARY KEY, Name TEXT NOT NULL);" +
                    "CREATE TABLE Store (StoreId INTEGER NOT NULL PRIMARY KEY, RegionId INTEGER NOT NULL REFERENCES Region (RegionId), Name TEXT NOT NULL);" +
                    "CREATE TABLE Employee (EmployeeId INTEGER NOT NULL PRIMARY KEY, StoreId INTEGER NOT NULL REFERENCES Store (StoreId), FullName TEXT NOT NULL, HiredOn TEXT);" +
                    "CREATE VIEW StoreCount AS SELECT RegionId, COUNT(*) AS Stores FROM Store GROUP BY RegionId;";
                command.ExecuteNonQuery();
            }
        }

        return path;
    }
}
