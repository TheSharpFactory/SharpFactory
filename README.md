<p align="center">
  <img src="docs/images/logo.png" alt="The Sharp Factory logo" width="96">
</p>

<h1 align="center">The Sharp Factory</h1>

<p align="center">
  <a href="https://github.com/TheSharpFactory/SharpFactory/actions/workflows/ci.yml"><img src="https://github.com/TheSharpFactory/SharpFactory/actions/workflows/ci.yml/badge.svg?branch=main" alt="CI on Windows and Linux"></a>
  <a href="https://github.com/TheSharpFactory/SharpFactory/actions/workflows/ci-macos.yml"><img src="https://github.com/TheSharpFactory/SharpFactory/actions/workflows/ci-macos.yml/badge.svg?branch=main" alt="CI on macOS"></a>
  <a href="https://github.com/TheSharpFactory/SharpFactory/releases/latest"><img src="https://img.shields.io/github/v/release/TheSharpFactory/SharpFactory" alt="Latest release"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/TheSharpFactory/SharpFactory" alt="MIT license"></a>
</p>

<p align="center">
  C# data access generated from your SQL Server or SQLite database.<br>
  Free and open source, forever. For Windows, macOS and Linux.
</p>

<p align="center">
  <a href="https://github.com/TheSharpFactory/SharpFactory/releases/latest"><strong>Download</strong></a> ·
  <a href="https://www.thesharpfactory.com/QuickStart"><strong>Quick Start</strong></a> ·
  <a href="https://www.thesharpfactory.com/Documentation/GettingStarted/Walkthroughs">Walkthroughs</a> ·
  <a href="https://www.thesharpfactory.com/Documentation">Documentation</a> ·
  <a href="https://github.com/TheSharpFactory/SharpFactory/discussions">Questions</a>
</p>

The Sharp Factory is a database-first tool for SQL Server and SQLite. It reverse engineers your tables and views (on
SQL Server also stored procedures, functions and sequences) into plain C# data access code in your solution: entities,
repositories, typed queries (filtering, sorting, paging, navigation properties) and a repository container. When the
database changes, Update reads it again, and Sync shows you a diff of the generated files and writes only the ones
that changed.

## Try it

1. **Download** the [latest release](https://github.com/TheSharpFactory/SharpFactory/releases/latest):
   `TheSharpFactory-win-x64.zip` (or `win-arm64`), `TheSharpFactory-osx-arm64.zip` (or `osx-x64` on Intel),
   `TheSharpFactory-linux-x64.tar.gz`. Unzip it and run it: it is self-contained, so you do not need .NET to run it.
2. **Follow the [Quick Start](https://www.thesharpfactory.com/QuickStart)**: from a database to working C# code in
   five steps.
3. **No database to try it on?** The [sample database](https://www.thesharpfactory.com/Documentation/GettingStarted/SampleDatabase)
   is a script for a small shop database (customers, orders, products), the one the documentation uses.

Prefer to watch first? The [walkthroughs](https://www.thesharpfactory.com/Documentation/GettingStarted/Walkthroughs)
play the real app and code that ran against a real database, with the SQL it sent.

## A quick look

**Pick what to generate.** Connect to your database and choose the tables and views you want (on SQL Server
also the procedures, functions and sequences).

![The New model file wizard, Choose objects step: the sample database's tables, views and stored procedures, all ticked](docs/images/choose-objects.png)

**Browse the model and the code it generates,** before anything is written to your solution.

![The Models page: the sample database's tables, views, procedures, functions and sequence on the left, and the generated Customer.cs on the right](docs/images/models.png)

**Sync.** Every file that would change, with a diff, then one click writes them. Here the database gained an
`Email` column, and only the files that change are written.

![The Sync page after an Email column was added to the Customer table: six generated files to write, and the diff of Customer.cs with the new Email property](docs/images/sync.png)

## The generated code in use

After Sync, a console app that references the generated Repository project reads the sample database like this:

```csharp
using MyApp.Entity.AppDb.Sales;
using MyApp.Query;
using MyApp.Repository.Common;
using MyApp.Repository.Container;

Database.RegisterModelConnectionString(RepoLookup.ModelId.AppDb,
    "Server=localhost;Database=SharpFactoryShop;Integrated Security=true;Encrypt=False");

var repo = new RepositoryContainer();

// customers with a balance over 300, the largest first
var query = new Query<CustomerProperty>()
    .BeginPredicate()
        .Where(CustomerProperty.Balance).GreaterThan(300m)
    .EndPredicate()
    .BeginSorting()
        .OrderByDescending(CustomerProperty.Balance)
    .EndSorting();

foreach (var customer in repo.AppDb.Sales.Customer.ToList(query))
{
    Console.WriteLine($"{customer.Name} {customer.LastName}: {customer.Balance}");
}
```

`MyApp` is the root namespace you choose, `AppDb` the model, `Sales` the schema and `Customer` the table. The query
is typed: a misspelled column or a value of the wrong type does not compile. It sends:

```sql
SELECT [B].[Id],[B].[Name],[B].[LastName],[B].[CityId],[B].[Balance],[B].[Status],[B].[CreatedDate] FROM [Sales].[Customer] AS [B] WHERE ([B].[Balance] > @B_Balance0) ORDER BY [B].[Balance] DESC
```

## Good to know

- **SQL Server and SQLite.** You pick one on the Connect step of a new model file; a model file holds one
  database type.
- **Database first:** it reads your database; it does not create or migrate it.
- The generated projects target **.NET 10 or .NET 11** (you choose on the Sync page). Sync adds the one package they
  need to the Repository project it creates: `Microsoft.Data.SqlClient` for SQL Server, `Microsoft.Data.Sqlite` for
  SQLite. When a model has `geography` or `geometry` columns, Sync also adds `Microsoft.SqlServer.Types` to its Entity
  project.
- Files you add to the generated projects are never touched: Sync rewrites and removes only files that start with
  the Sharp Factory marker.
- Point the app at development or test databases: to discover a stored procedure's result columns it may run the
  procedure when SQL Server cannot describe it.
- Documentation: https://www.thesharpfactory.com/Documentation

## SQLite

For SQLite you choose the database file in the app: there is no server, sign-in or database list. Both ordinary and
STRICT tables are read, and the schema in the generated code is `Main`:
`repo.AppDb.Main.Customer.ToList(query)`. SQLite has no stored procedures, functions or sequences, so only tables and
views are generated. Register the connection string as for SQL Server; `Mode=ReadWrite` makes a missing file an error
instead of creating an empty database:

```csharp
Database.RegisterModelConnectionString(RepoLookup.ModelId.AppDb, "Data Source=C:\\data\\shop.db;Mode=ReadWrite");
```

Always turn on WAL: run `PRAGMA journal_mode = WAL;` once on the database file (SQLite saves it in the file, so
every later connection uses it). Without it a read blocks other connections' commits, and a write that commits during
a read fails with "database is locked" (an insert or an update at once, a delete after the command timeout); in WAL
readers and the writer never block each other. The generated
code lets inserts, updates and deletes in one at a time, in turn.

The command line `update` and `info` work on SQLite model files too.

## Questions, ideas and bugs

Questions and ideas are welcome in [Discussions](https://github.com/TheSharpFactory/SharpFactory/discussions), and
bugs in [Issues](https://github.com/TheSharpFactory/SharpFactory/issues).

## The app

`App/SF.App` (Avalonia). Start a **new model file**, or open an `.edmj`:

- **Models**: add a model from a database (choose the objects), update it, browse it, and preview the code
  generated for any table, view, procedure or function.
- **Layers** and **Settings**: the project names and namespaces of the generated code.
- **Sync**: generate everything into a solution. Pick one you synced this model to before, one near the model
  file, any `.sln`/`.slnx`, or a new solution (`.slnx` by default).
  As soon as a solution is chosen, the page shows every file Sync would add, change or delete, with a diff, and
  works it out again when the model changes; **Sync N files** writes them.

Sync creates the projects (in the dependencies solution folder), adds the references between them, writes only
the files whose content changed, and removes generated files the model no longer produces. Files you add to the
generated projects are never touched: only files that start with the Sharp Factory marker are.

## The command line

`sharpfactory` does everything the app does, so a script, a build or an AI agent can make and keep a model file
without the window. `sharpfactory help` lists the commands and `sharpfactory help <command>` shows one's options.

It comes with the app, and on its own. The install scripts put the newest release in a folder of its own and check
it against the release's signed checksums:

```
curl -fsSL https://raw.githubusercontent.com/TheSharpFactory/SharpFactory/main/install.sh | sh
irm https://raw.githubusercontent.com/TheSharpFactory/SharpFactory/main/install.ps1 | iex
```

On a computer that has .NET 10 or later (any .NET SDK does), the light download is about 3 MB instead of about 34 MB:
`sh -s -- --lightweight` after `install.sh`, or
`& ([scriptblock]::Create((irm https://raw.githubusercontent.com/TheSharpFactory/SharpFactory/main/install.ps1))) -Lightweight`.
The downloads are also on the release page (`sharpfactory-cli-<os>`, `sharpfactory-cli-light-<os>`).
`sharpfactory self-update` installs the next release of the same kind: a light copy stays light.

```
sharpfactory new <model.edmj> <model name> <connection> <objects> --root-namespace <name> [settings]
sharpfactory add <model.edmj> <model name> <connection> <objects>
sharpfactory remove <model.edmj> <model name>
sharpfactory databases --server <name> [--user <login>]
sharpfactory objects <model.edmj> [--model <name>] [--available]     (or: objects <connection>)
sharpfactory show <model.edmj> <Schema.Name> [--model <name>]
sharpfactory settings <model.edmj> [settings]
sharpfactory layers <model.edmj> [--model <name>] [--layer <key> --project <name> --namespace <name>]
sharpfactory update <model.edmj> [--model <name>] [--add <Schema.Name,...>] [--remove <Schema.Name,...>] [--check]
sharpfactory sync <model.edmj> <solution.sln|.slnx> [--preview] [--files]
sharpfactory generate <model.edmj> <output folder>
sharpfactory info <model.edmj>
sharpfactory self-update [--check]
sharpfactory --version
```

- `<connection>` is `--sqlite <file>`, or `--server <name> --database <name>` with Windows authentication, plus
  `--user <login>` for a SQL Server login. The login's password is read from the `SHARPFACTORY_PASSWORD`
  environment variable, never from the command line.
- `<objects>` is `--all`, or `--objects Sales.Customer,Sales.Order` (SQLite's schema is `Main`). `objects` with a
  connection lists what a database has; `objects <model.edmj> --available` marks what the model has.
- `new` makes the file and its first model, with the settings of the app's first step: `--root-namespace`,
  `--dependencies-folder`, `--indent`, `--root-namespace-in-project-names yes|no`. `new` and `settings` also take
  `--system-text-json yes|no`, `--optimize-json yes|no`, `--typescript <folder>|yes|no` and `--dotnet 10|11`.
- `--typescript <folder>` writes an interface per table and view into that folder. Like the dependencies folder,
  the folder starts at the solution's folder: `--typescript web/src/models` gives `web/src/models/<Model>/<Schema>/`.
  `yes` uses the folder set before, or one beside the projects; `no` turns TypeScript off.
- `update` reads each model again from its database and saves the file: objects the database no longer has drop
  out, `--add` brings objects in and `--remove` takes them out. With `--check` it saves nothing and exits with 1
  when a model would change, so a build can tell that the model is behind the database.
- Every command takes `--json`: the result is one JSON object on standard output and the progress goes to standard
  error. Errors are text on standard error.

Exit codes: 0 success, 1 failure, 2 usage error (a wrong command line or a missing model file). A command that fails
does not save the model file (`generate` and `sync` can stop after writing some files). For example, from a SQLite
database to a solution that builds:

```
sharpfactory new shop.edmj Shop --sqlite shop.db --all --root-namespace ShopApp
sharpfactory sync shop.edmj ShopApp/ShopApp.slnx
```

With the generated projects in a `DataAccess` folder, a JSON context and TypeScript for a front-end in `web`:

```
sharpfactory new shop.edmj Shop --server localhost --database Shop --all --root-namespace ShopApp --dependencies-folder DataAccess --system-text-json yes --typescript web/src/models
sharpfactory sync shop.edmj App.slnx
```

## Building

```
dotnet build SF.slnx
dotnet test Tests/SF.Tests/SF.Tests.csproj
dotnet test Tests/SF.App.Tests/SF.App.Tests.csproj
dotnet test Tests/SF.Sqlite.Tests/SF.Sqlite.Tests.csproj
dotnet test Tests/SF.Cli.Tests/SF.Cli.Tests.csproj
dotnet run --project App/SF.App
```

The database tests need SQL Server: `python .github/scripts/setup_test_databases.py` starts one in Docker with the
test databases (see `TESTING.md`). CI does the same on Linux, so every push runs them. The SQLite tests
(`Tests/SF.Sqlite.Tests`) need no database server.

Requires the .NET 10 SDK. `TESTING.md` describes the regression checks (generated code must stay
byte-identical), `PLAN.md` the app's design, `BACKLOG.md` the open work, `RELEASE_NOTES.md` every change and
`CHANGELOG.md` what each published release brings.

## Repository

| Folder | What |
|---|---|
| `App/SF.App` | The desktop app (Avalonia) |
| `App/SF.Cli` | The command line (`sharpfactory`) |
| `Dependencies/SF.Engine` | Building models, the generation order, Sync, the Sync target list, settings |
| `Dependencies/SF.CodeGenerator`, `SF.CSharpGenerator` | The code generators |
| `Dependencies/SF.CSharpWriter` | The C# writer (`CSharpFile`) the generators write through, one file at a time |
| `Dependencies/SF.Db`, `SF.Utils`, `SF.Models` | The schema reader, the model and its `.edmj` file |
| `Dependencies/SF.Sqlite` | The SQLite schema reader and model update, and `ModelReaders`, which picks the SQL Server or SQLite reader |
| `Tools/` | Regression tools: `SF.GenCheck`, `SF.SchemaCheck` |
| `Tests/` | Engine tests, command line tests and headless UI tests |

The website, thesharpfactory.com, is a static site in its own repository, `TheSharpFactory/website` (private).

## Releases

Each release on GitHub has its notes and the downloads for Windows (x64, ARM64), Linux (x64) and macOS (x64, Apple
silicon): the app and the command line, self-contained, with `LICENSE`, `THIRD-PARTY-NOTICES.md` and a `licenses`
folder. The macOS app is not signed yet, so macOS blocks it the first time: open it once, then go to System Settings >
Privacy & Security and choose **Open Anyway**. On macOS 14 or earlier, right-click the app and choose **Open** instead.

To publish one: add the version's section to `CHANGELOG.md` (the heading `## <VERSION> — <date>`), commit, and push
the tag `v<VERSION>`. `.github/workflows/release.yml` checks that the tag matches `VERSION`, builds everything and
creates the release with that section as its text.

## License

The Sharp Factory is written by Jonathan Alfaro (JAM) and released under the [MIT License](LICENSE). It includes
third-party code and icons under their own licenses: see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

The code The Sharp Factory generates for you is yours: use it, change it and license it however you like.
