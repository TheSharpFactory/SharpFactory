# TheSharpFactory — Release Notes

Newest first. One entry per change set; the entries since the last release are under "Unreleased" until the next
release gives them its version. Version rules: see [BACKLOG.md](BACKLOG.md).

---

## 1.2.4.6 — 2026-12-31

### Filtered navigation paths three levels deep (SF-244)

Fixes
- A query with a filter and a navigation path of three levels or more failed on both engines (reported again on
  SQLite, 2026-12-31: `WorkSprint` filtered on `WorkEpicId`, `.Append(WorkWaves).Then(WorkTasks).Then(WorkTaskFiles)`
  gave "no such column: A.WorkEpicId"; SQL Server gives "The multi-part identifier \"A.WorkEpicId\" could not be
  bound").
- Cause: each level's statement wraps the one above it, and `ComposeNavProps` passed the main filter down to every
  level. The filter names the main table's alias, which only the first level's statements can see (the main select
  is a subquery right inside them); from the third level on it is two subqueries deep, out of scope.
- Fix (`DatabaseSelect.cs`, both engines): the filter goes only to the second level (`depth == 1 ? where :
  string.Empty`), where it is redundant but valid, so the SQL of every query that worked is byte-identical; the
  levels below already filter through the statement they wrap.
- Tests: the SQLite and SQL Server runners run the four-level path (one → many → one → many) with a filter, which
  failed before the fix; the comment that left the filter out of the four-level test is gone.

## 1.2.4.5 — 2026-12-30

### SQLite list insert in one transaction (SF-256)

Changes
- Inserting a list was slow on SQLite (the user, 2026-12-30). `Create(list)` looped over `Create(entity)`: one
  connection and one commit per row, and with SQLite's default `synchronous = FULL` every commit waits for the
  disk flush. Measured with plain Microsoft.Data.Sqlite, 1000 inserts on one connection: 2.2–3.5 s committing each
  (WAL), 20 ms with the flush off, 13 ms in one transaction; rollback journal 7.7–8.2 s, 0.5 s, 17–110 ms. The
  time is the commit, not the insert.
- SQLite only. `SqlExecute.WriteReaders`/`WriteReadersAsync` in the SQLite `Database` class take the write gate
  once, open one connection, `BeginTransaction()` (`BEGIN IMMEDIATE`), run each statement as its own command with
  its own reader and materializer, and commit; anything that throws disposes the transaction, which rolls it back.
  `Database.Insert(List<EntityQuery>, ...)`/`InsertAsync` build each row's statement and parameters with the same
  code as the single insert (`InsertQuery.ComposeRow`), so each row's SQL is unchanged.
- The SQLite `RepositoryBase`: `Create(list)`/`CreateAsync(list)` call `ComposeInsertQueries` (one `EntityQuery`
  per entity, as `InsertEntity` builds it), make one `Database.Insert` call and `MergeInserted` each returned row
  into its entity. A null entity in the list throws before anything is written; a failing row throws and leaves
  none of the list (before, the rows ahead of it stayed). An empty list does nothing.
- Measured through the generated code, 1000 inserts: one by one 2.3–2.8 s, one transaction 25–35 ms (WAL);
  8.3–9.5 s and 30–36 ms (rollback journal).
- Tests: the SQLite runner checks that every entity of a list gets its own Id, an async list, and that a list whose
  last row repeats a key throws and keeps none of its rows. The SQL Server templates are unchanged.

---

## 1.2.4.4 — 2026-12-29

### SQLite write gate (SF-255)

Changes
- SQLite writers waited unfairly, even with WAL (the user, 2026-12-29). Cause, from the SQLite source: one writer
  at a time (`walLockExclusive(WAL_WRITE_LOCK)`), the lock is tried without waiting (`LockFileEx` with
  `LOCKFILE_FAIL_IMMEDIATELY` on Windows, `F_SETLK` on unix; blocking locks need `SQLITE_ENABLE_SETLK_TIMEOUT`,
  which the NuGet builds 3.53.4 and 3.55.0 do not have), and a waiting writer sleeps and retries: SQLite's busy
  handler 1 to 100 ms, Microsoft.Data.Sqlite's own loop `Thread.Sleep(150)`. No queue: a writer that comes back
  right after its commit, or a newcomer, gets the lock before one that is asleep. Measured with 8 writers: one got
  98% of the commits and the others waited over 10 s. No newer SQLite release changes this.
- The generated SQLite `Database` class has a `SemaphoreSlim(1, 1)` per model, created in
  `RegisterModelConnectionString` beside the connection string and read like it (no lock: the registry does not
  change after startup). `SqlExecute.WriteReader`/`WriteReaderAsync` (inserts and updates) and
  `WriteNonQuery`/`WriteNonQueryAsync` (deletes) take it with `Wait`/`WaitAsync` just before the statement runs
  and release it in `finally`. Selects do not take it. A write before the connection string is registered gets the
  same "register it" error as a query.
- The SQL Server templates are unchanged (the SQL Server golden hashes still match).
- README: SQLite section says always turn on WAL (`PRAGMA journal_mode = WAL;` once on the file) and why (the user,
  2026-12-29).
- The Settings page's TypeScript folder box uses `PlaceholderText` (the obsolete `Watermark` was a build warning).

Tests
- The SQLite runner adds "writers at the same time, sync and async": 8 writers, half sync on their own threads and
  half async, each insert, update and delete 10 Warehouse rows at once, in WAL; every row is there and updated. In
  WAL because with the rollback journal a read blocks another connection's commit and the commit fails at once
  (`Update(entity)` reads the row first, outside the gate): the same with and without the gate.
- Measured outside the repo (8 writers, 10 s, WAL, Microsoft.Data.Sqlite 11.0.1): inserts only, before 4 writers got
  1 insert each and waited over 10 s, after every writer got 10 to 14% with at most 359 ms, about the same number of
  inserts; insert, update and delete, before 4 writers got 1 loop each, after 12 to 13% each with at most 145 ms and
  19% more loops.

---

## 1.2.4.3 — 2026-12-14

### TypeScript folder (SF-254)

Changes
- The TypeScript folder was always beside the generated projects (`<Dependencies>/<Root>.TypeScript`), so a
  front-end had to import across into the C# folder (the user, 2026-12-14: no one is going to do that; `--typescript
  "folder path"`, relative like the dependencies folder). New setting `CommonSettings.TypeScriptFolder` (null by
  default and then not written to the model file; copied by `Clone`): a path from the solution's folder (the output
  folder for `generate`). `IProjectHost.GetPath` resolves it (`SolutionProjectHost`: the solution's folder,
  `FolderProjectHost`: the output folder); an absolute path stays as it is. Empty keeps the folder beside the
  projects. Backslashes are read as forward slashes.
- `GenerationRunner` remembers only the model's own subfolder of the TypeScript folder (`<folder>/<Model>`), so Sync
  deletes stale generated files there and never in another model file's models when two share the folder. The
  report shows it as `<folder>/<Model>`.
- CLI: `--typescript` takes a folder, `yes` or `no`. A folder turns TypeScript on and is saved with forward slashes
  and no slash at the end; `yes` and `no` keep the folder. An empty value is a usage error (exit 2) and saves
  nothing. `settings` shows `TypeScript folder:`; `--json` has `typescriptFolder`. `new` takes the output options
  (`--system-text-json`, `--optimize-json`, `--typescript`, `--dotnet`) through `FileCommands.ApplyOutputSettings`,
  checked before the database is read. Help shows the options and an example with all of them.
- Settings page: a TypeScript folder box under Generate TypeScript (enabled while it is checked).

Tests
- `GeneratedTypeScriptTests`: Sync writes into `web/src/models` from the solution's folder, deletes a stale file
  there, keeps another model file's generated file and the user's file, and on turning off deletes only its own;
  generate writes from the output folder (a backslash path).
- `FileCommandsTests.TypeScriptTakesAFolder` (backslashes and a trailing slash, `no` and `yes` keep the folder, the
  JSON), an empty `--typescript` saves nothing, the settings text has the folder line.
  `ModelCommandsTests.NewTakesTheJsonAndTypeScriptSettings`, `NewWithAWrongTypeScriptValueWritesNothing`.
- `SyncFlowTests.TheTypeScriptFolderBoxPutsTheFilesThere` (SF.App.Tests).

---

## 1.2.4.2 — 2026-12-14

### Forward slashes in project references (SF-253)

Changes
- Sync wrote `ProjectReference Include` paths with backslashes (`Path.GetRelativePath(...).Replace('/', '\\')` in
  `SolutionProjectHost.EnsureReference` and `FixReferencesToMovedProjects`); a solution's application team had to
  correct 18 of them by hand (the user, 2026-12-13: we should always use forward slash). Both now go through
  `ProjectFileEditor.ToReferencePath`, which writes `/` on every system.
- `ProjectFileEditor.SetProjectReference` no longer treats a path that differs only in its separators as the same:
  an existing `..\B\B.csproj` becomes `../B/B.csproj` (still case-insensitive). `EnsureReference` reports such a fix
  under references updated, not added. A path already written with forward slashes is left as it is.

Tests
- `EngineUnitTests.AReferenceWithBackslashesGetsForwardSlashes`. `SolutionSyncTests`: the moved-project, BOM and
  application-project tests expect forward slashes.
- A solution synced before (two model files, `Director` and `HyperNova`, 9 references each): the next Sync reports
  `updated: 9` for each, no reference has a backslash, and the check after it has nothing to do.

---

## 1.2.4.1 — 2026-12-13

### A new model file needs a root namespace (SF-251)

Changes
- `sharpfactory new` without `--root-namespace` (or with an empty one) saved a model file with an empty root
  namespace; Sync then wrote `using .Query;` and `namespace .Repository.Common;` into the SQL engine files and the
  Repository project did not compile (16 CS1001). The user, 2026-12-13: new should fail without a namespace and tell
  the agent it is missing. `ModelCommands.New` now exits with 2 before anything is read or written, with
  `ModelCommands.MissingRootNamespace`: "Missing root namespace (the default namespace of the generated code): add
  --root-namespace <name>, for example --root-namespace ShopApp." `settings --root-namespace " "` gives the same error
  and saves nothing.
- `help new` and the README synopsis show `--root-namespace <name>` as required.
- The app's New wizard (the user: the app too): Common settings does not go on to Connect with an empty or blank root
  namespace; the field shows `ModelValidation.RootNamespaceRequired` ("Root namespace is required: every generated
  namespace starts with it.") until it is changed (`AddModelWizardViewModel.RootNamespaceError`, `AddModelWizard.axaml`).

Tests
- `ModelCommandsTests.NewWithoutARootNamespaceSaysItIsMissingAndWritesNothing` (no option, empty, blank);
  `NewWithoutSettingsUsesTheWizardsDefaults` now passes a root namespace and checks the other defaults;
  `FileCommandsTests.SettingsWithAWrongValueSavesNothing` with a blank root namespace. The other CLI tests that ran
  `new` without one pass `--root-namespace ShopApp`.
- `ParityTests.C1_C4_NewFileStartsWithCommonSettingsAndValidatesThem`: a blank root namespace keeps the wizard on
  Common settings with the error, typing clears it (screenshot `10b-new-settings-root-required`). The SQLite wizard
  tests fill in a root namespace before Connect.

### The JSON context in a JsonContext folder (SF-252)

Changes
- `CodeGenUtils.ProcessJsonContext` writes the context and the XDocument converter to
  `<Entity project>/<Database>/JsonContext/` instead of `<Entity project>/<Database>/` (the user, 2026-12-13). The
  namespace stays the database's (`<Root>.Entity.<Database>`), like the files in the PropertyEnums and StoredProcs
  folders, so code that uses the context does not change. The types in it keep their `global::` names (the user: leave
  the safest; a schema named like the root namespace's first part would otherwise hide it).
- Sync deletes the old files (they start with the marker) and writes the new ones.

Tests
- `GeneratedJsonTests.SyncWritesTheContextInTheJsonContextFolderAndDeletesTheOldFiles`: a Sync of a solution that has
  the context and converter in the database folder deletes both (2 deleted) and keeps the ones in JsonContext. The
  paths in `GeneratedJsonTests` and `SyncFlowTests` follow the folder; the generated round-trip program still builds
  and passes.
- The Coverage model with Enable System.Text.Json synced into a solution: the two files in `TestDb/JsonContext`, build
  0 errors.

---

## 1.2.4.0 — 2026-12-13

### Spatial columns get their package (SF-250)

Changes
- A model with `geography` or `geometry` columns generated code that did not compile until the user added
  `Microsoft.SqlServer.Types` (the user, 2026-12-13: when there are geography columns, provide what the projects need to
  compile). Sync now adds `<PackageReference Include="Microsoft.SqlServer.Types" Version="170.1000.7" />` (the version
  the generated-code tests compile with) to the model's Entity project when a class of that project has a geography
  or geometry property, or a scalar function returns one (its repository method returns `SqlGeography`; review
  finding) (`SpatialTypes.IsUsedBy`). The common Query project and the model's Repository use the types
  too and reference the Entity project, so the package reaches them through it.
- `ProjectFileEditor.AddPackageReference`: adds the reference next to the project's other packages, or in a new item
  group; a reference to the package the project already has (any version, any case, not in a comment) is kept.
- `SolutionProjectHost.EnsurePackage` (from `PrepareReferences`): a project that existed before shows its project file
  in the report's file changes with the diff (like a .NET version change), a project created in the run shows as
  new; `SyncReport.PackagesAdded` ("SFTest.Entity: Microsoft.SqlServer.Types 170.1000.7") counts in `IsUpToDate`.
  The CLI prints "package added: ..." and writes `packagesAdded` in `--json`; the Sync page's summary counts packages.
- The walk over the Entity project's classes (`EntityClassWalker`) moved out of `JsonContextGenerator` unchanged, so
  the spatial check uses the same list as the JSON context.
- README and TESTING.md no longer tell users to add the package.

Tests
- `EngineUnitTests.PackageReferencesAreAddedOnceAndKeepTheUsersVersion`.
- `SolutionSyncTests`: a new solution's Entity project gets the package and the next check is up to date; an existing
  Entity project without it gets it, the check listing the project file with its old and new content and writing
  nothing; without spatial columns no package; a scalar function returning geography counts.
  `SqliteProjectFileTests`: its Coverage model relabeled SQLite drops the spatial columns a SQLite database cannot
  have. `JsonAndHelpTests`: `packagesAdded` in the sync JSON.
- The Coverage model synced into a new solution builds with 0 errors (it failed with CS0234 on `Microsoft.SqlServer`
  before); a solution synced before the fix gets the package on the next Sync and then builds with 0 errors.

---

## 1.2.3.9 — 2026-12-13

### Generate TypeScript (SF-249)

Changes
- New setting `CommonSettings.GenerateTypeScript` (default No, not written to the model file while No; copied by
  `Clone`). On, generation writes `TypeScriptEntityGenerator` output for every table and view (not stored procedures:
  the user, 2026-12-13) into `<folder>/<Model>/<Schema>/<Entity>.ts`, the folder named like a project
  (`<Root>.TypeScript`, or `TypeScript` without the root namespace in project names) and placed where a project would
  go (`IProjectHost.GetFolder`: no project file, not in the solution).
- Each file starts with the `/*SFF*/` marker and has `export interface <Entity>` with the C# property names in C#
  order. Column types are what System.Text.Json writes: numbers `number`, `bool` `boolean`, strings, dates, times,
  Guids, byte arrays (base64) and xml `string`, spatial `unknown`; nullable columns `| null`. Navigation properties
  are optional (`City?: City | null`, `Orders?: Order[] | null`), with `import type` from the related file
  (`./X`, or `../<Schema>/X` aliased as `<Schema>X` when the name is taken).
- Optimize JSON on (the user, 2026-12-13: readable plus converter): the file also has `<Entity>Json` with the short
  names and `<entity>FromJson` / `<entity>ToJson`, navigation properties converted through the related file's
  converters.
- Sync: the folder is registered like a project, so its file count shows and its stale generated files (`.cs` or
  `.ts` with the marker; `RemoveStaleFilesInFolder` now looks at both) are deleted; files without the marker stay.
  With the setting off, an existing folder is still swept, so the generated files go at the next Sync.
- Settings page: "Generate TypeScript" box under a TypeScript heading. CLI: `settings --typescript yes|no`, shown in
  the text and in `--json` as `typescript`.

Tests
- `GeneratedTypeScriptTests` (SF.Tests, 7): off by default with nothing written and nothing in the model file; one
  file per table and view in the schema folder, none for stored procedures; the interface mirrors the entity (names,
  order, type map, self-reference without import); Optimize JSON's interface and converters; the folder name without
  the root namespace; a SQLite model gets the same files; Sync writes no project, deletes a stale generated file,
  keeps the user's, and removes the generated files once the setting is off.
- `SyncFlowTests.TheTypeScriptBoxGivesTheTypeScriptFolder` (SF.App.Tests): the box sets the setting and Sync writes
  the folder. `FileCommandsTests` and `JsonAndHelpTests` (SF.Cli.Tests): `--typescript` sets only its setting, shows
  in the text and the JSON.

### The JSON context states its naming (SF-248)

Changes
- `JsonContextGenerator`: the context always has `[JsonSourceGenerationOptions(PropertyNamingPolicy =
  JsonKnownNamingPolicy.Unspecified)]` (with the XDocument converter when the model has xml columns), and its summary
  says that options it is added to apply their own naming policy, ASP.NET Core's being camelCase unless
  `PropertyNamingPolicy` is null (the user, 2026-12-13: the option in the context only; the user of the generated
  code decides how their app uses it). The names written by the context itself do not change: no policy was the
  default before too.
- Why only the context: in an ASP.NET Core 10 app built on the generated SQLite sample, with the context added through
  `ConfigureHttpJsonOptions` and `AddJsonOptions`, a minimal API and an MVC controller both wrote camelCase, and
  stayed camelCase when the context was given an explicit snake_case policy (only `AppDbJsonContext.Default...` used
  it); `[JsonPropertyName]` on the entities (Optimize JSON) was the only thing that set the names in all three.

Tests
- `GeneratedJsonTests`: the context with an xml column has both options; the generated round-trip program still
  passes. `EndToEndTests` (SF.Cli.Tests): a SQLite model's context (no xml column) states the naming and builds.

---

## 1.2.3.8 — 2026-12-12

### Frozen lookups in the generated code (SF-246)

Changes
- Dictionaries the generated code fills once and never changes are `FrozenDictionary` (the user, 2026-12-12: only
  generated code reads them, and what they cost at startup does not matter):
  - `RepoLookup.Entities`, `StoredProcs`, `Functions`, `Sequences`: `FrozenDictionary<int, EntityInfo>`, written as
    `new Dictionary<int, EntityInfo>(n) { ... }.ToFrozenDictionary();` (`LookupClassGenerator.cs`);
  - `EntityInfo.Props`: `FrozenDictionary<int, PropertyInfo>`, `.ToFrozenDictionary()` or
    `FrozenDictionary<int, PropertyInfo>.Empty` (`EntityInfoClassGenerator.cs`);
  - each repository's `_navPropInfos`: `FrozenDictionary<XxxNavProp, NavPropertyInfo>`, with `using
    System.Collections.Frozen` only in repositories that have navigation properties (`EntityRepoGenerator.cs`).
  `Database._conStrings` stays a `Dictionary`: `RegisterModelConnectionString` adds to it.
- The three SQL writers that walk an entity's columns in order (SQL Server `WriteProjection`, SQLite
  `WriteProjection` and `WriteInsertReturningColumns`) read `Props[0]` to `Props[Count - 1]` instead of enumerating
  `Props.Values`: the keys are the property enum's values, written in column order without explicit numbers, while a
  `FrozenDictionary` does not define its enumeration order (in practice sparse keys come out scrambled). Same
  columns, same order, so the SQL text does not change.
- The generated SQL Server code changes in 11 files (the golden list): `RepoLookup.cs`, `EntityInfo.cs`,
  `SQLEngine/DatabaseSelect.cs` and the 8 repositories with navigation properties.

Tests
- The runtime runners run the regenerated code against SQL Server (`PagingRunner`) and SQLite (`SqliteRunner`):
  every case passes, so the projections, inserts and navigation properties read the right columns.
- A Sonnet 5.5 review found no bugs; its note on the enumeration order of `Props.Values` led to the change above.
- Building every lookup of a 5,000-table model (20 columns each) frozen took 5 to 21 ms against 1 to 13 ms for
  `Dictionary`; 2 million lookups took about 6 ms either way.

---

## 1.2.3.7 — 2026-12-12

### Light command line, install scripts, self-update (SF-245)

Changes
- release.yml publishes a light command line for every OS beside the full one: the same program framework-dependent
  (`--self-contained false`, single file, native libraries inside, `RollForward=Major` so it also runs on a newer
  .NET), `sharpfactory-cli-light-<rid>.zip` / `.tar.gz`, with its licenses. About 3 MB to download (4 MB on
  Windows; 9 to 11 MB unpacked) instead of about 34 MB; it needs .NET 10 or later. THIRD-PARTY-NOTICES says the light
  downloads leave out the .NET runtime.
- `sharpfactory self-update [--check] [--json]`: asks GitHub for the latest release and installs this copy's kind
  over it (`IsLightBuild`: the `SelfContained` assembly metadata, false for a light publish; the OS and processor
  from `OperatingSystem` and `ProcessArchitecture`, since a distribution's .NET names itself after the distribution).
  The app's update code does the work, compiled into the command line from `App/SF.App/Services/Updates` (the app is
  not changed): the signed SHA256SUMS.txt, the package's hash, the swap with `*.sf-old` and putting things back on a
  failure. The first run after an update deletes what it left. A build from the source, a copy run through dotnet
  and the copy in the app's download (which the app's update replaces) say why they cannot update themselves.
  `--check` exits with 1 when a newer version is out, as `update --check` does when a model would change.
- `install.sh` (Linux x64, macOS x64 and arm64; POSIX sh, curl or wget) and `install.ps1` (Windows x64 and arm64;
  Windows PowerShell 5.1 and PowerShell 7) at the repository's root: the newest release's command line, the light one
  with `--lightweight` / `-Lightweight` (a warning when no .NET 10 or later is found), checked against the signature
  of SHA256SUMS.txt (openssl in install.sh, when installed; Windows' CNG in install.ps1) and its SHA-256, installed in
  `~/.sharpfactory` or `%LOCALAPPDATA%\Programs\sharpfactory` (`--dir`, `-Dir`); install.ps1 adds the folder to the
  user's PATH (`-NoPath` leaves it), install.sh says what to add (`~/.zprofile` for zsh, macOS's shell). Both find
  the newest release through the `releases/latest` redirect (GitHub's API allows 60 calls an hour per address);
  install.ps1 runs in a scope of its own, so `irm | iex` leaves no settings or variables in the session.
  `.gitattributes` keeps `*.sh` on LF.

Tests
- SF.Cli.Tests `SelfUpdateTests` (14): the download names, which copies can update themselves, the newest version
  left as it is, `--check`, a light copy getting the light download and a full copy the full one (zip and tar.gz),
  a release not signed with the key, a release without this copy's download, the clean-up after an update, the
  build's kind, the release key built in. `InstallScriptTests` (3): the scripts' key is the release key, install.sh
  has LF only, release.yml and the scripts name every download self-update asks for. SF.Cli.Tests 110 + 4 skipped.
- Reviewed by Sonnet 5.5 twice (the command, then the release and the scripts); fixed from what held up: the OS and
  processor from the system rather than the runtime's name, a test of the build's kind, the zsh profile, the
  scope under `iex`, the API's rate limit.
- By hand: release.yml's two publishes for win-x64 (81 MB full, 11 MB light) each asked GitHub which download they
  take (`self-update --check --json`: `sharpfactory-cli-win-x64.zip`, `sharpfactory-cli-light-win-x64.zip`); the light
  linux-x64 build ran on the .NET 11 SDK image (only .NET 11 installed); install.ps1 installed the real 1.2.3.6 in
  Windows PowerShell 5.1 and PowerShell 7, and its signature check passed the real SHA256SUMS.txt and failed it with
  one byte changed; install.sh installed the real 1.2.3.6 in that image (openssl check passed, and failed on a changed
  file); `--lightweight` asked for `sharpfactory-cli-light-linux-x64.tar.gz`, which the first release with this
  change will have.

---

## 1.2.3.6 — 2026-12-11

### Navigation properties: Append after Then (SF-243)

Fix
- The generated `NavPropsBuilder.Append` compared the new navigation property's number with `_current`, the last step
  of the previous path. After a `Then` that step belongs to another entity, so the numbers come from different enums:
  when they matched, the `Append` was dropped without an error (`.Append(Orders).Then(Lines).Append(City)`, the
  Navigation Properties page's own example, loaded no City; an agent's `.Then(WorkEpicNavProperty.Project)
  .Append(WorkTaskNavProperty.AIVendor)` loaded no vendor); when they did not, appending the same navigation property
  again threw "already exists" from `NavProps.Add`, and a `Then` after a dropped `Append` went below the wrong step.
  `Append` now looks for the property among the root's own (`NavigationProperties.Contains`/`Get`), as
  `NavProp.SubNavProp` already does one level down: an `Append` always starts from the root, a `Then` goes one level
  deeper, and a step met again is the one already there (`NavPropsBuilderGenerator.cs`).
- Only `NavPropsBuilder.cs` changes in the generated code (the golden list `CoverageGenerated.sha256`, one line); the
  repositories and the SQL they send are byte-identical.

Tests
- Both runtime runners (SQL Server `PagingRunner`, SQLite `SqliteRunner`) check, on a shipment between two warehouses:
  four levels of `Then`; an `Append` after a `Then` whose number matches the step before it (failed before the fix:
  "Warehouse1, appended after the Then, was not loaded"); the same navigation property appended twice with a
  `Then` after each, two paths below one `Shipments`. The paging runner adds and deletes its own warehouses and
  shipment (`sf-paths`).
- SF.Tests 214 + 1 skipped (with the test database; 211 + 4 without), SF.Sqlite.Tests 267, SF.Cli.Tests 97,
  SF.CSharpWriter.Tests 242, SF.App.Tests 144 + 4 skipped.

---

## 1.2.3.5 — 2026-12-11

### Command line review fixes (SF-242)

Fixes, from a Sonnet 5.5 review of SF-241 (each reproduced first)
- `show`: a parameter's and a return column's store type no longer carries the size (`int(4)`, `bigint(8)`: the
  size of a return column is in bytes); the size is apart, `max length 4` in the text and `maxLength` in the JSON,
  as the Models page's details show it (-1 for a `max` type, as there). A table's or view's columns keep `nvarchar(50)`, as its column grid.
- `new`, `add`: a chosen object that is not supported is left out, as the app's Build step does, and is listed
  (`not supported:` lines, `notSupported` and `leftOut` in the JSON; `allObjectsRead` is true only when every
  chosen object is in the model). With `--all` every object of the database that is not supported is listed.
  When none of the chosen objects can be used, nothing is saved (exit 1); with `--all` on a database whose
  objects are all not supported, they are listed too. A named object the database has but
  whose name is not supported (`Main.Café`) is reported as not supported, not as "Not in the database".
- `update --add`: an object that is not supported is listed in the model's `notSupported`, once; before, nothing
  said it did not come in.
- `--sqlite ""` and `--sqlite " "`: "Give the SQLite file" (exit 2) instead of "The path is empty". `--objects ","`
  and `--add ","`/`--remove ","`: usage errors, instead of "The database has no tables..." or nothing.
- `IModelSource.Populate` takes the not-supported list, as `Update` does (the app passes null and keeps its log
  lines); `ObjectSelection` gains `SelectedNames`, `FindRecord` and `FindRecordByName` (moved from `ModelUpdater`).

Tests: SF.Cli.Tests 97 (4 on SQL Server): objects not supported in `new` (also with `--all`) and `update --add`
(listed once), nothing saved when none can be used, the empty values, and a procedure's return column in `show`.

---

## 1.2.3.4 — 2026-12-11

### The command line does everything the app does (SF-241)

Changes
- New commands, so a script or an AI agent can make and keep a model file without the window (the user,
  2026-12-11): `new` (the file and its first model, with the first step's settings), `add`, `remove`, `databases`,
  `objects` (a model's objects; `--available` marks them among the database's; with a connection instead of a file,
  a database's objects before there is a model), `show` (an object's C# name, keys, columns, parameters and
  returns, as the Models page), `settings` (every common setting and the .NET version), `layers` (keys such as
  `entities` and `repository-common`), and `update --add`/`--remove` (the Choose objects step; a model is never
  emptied).
- Every command takes `--json`: one JSON object on standard output, the progress on standard error, and on failure
  a text error and no JSON. `sync --files` lists each file added, changed or deleted. `sharpfactory help <command>`
  and `<command> --help` show a command's options; the usage comes from the same text.
- Options are read by one parser (`CommandArgs`): they may come anywhere after the command, an unknown option, a
  value option without its value or given twice, or an extra argument is a usage error (2) and runs nothing. A SQL
  Server login's password is read from `SHARPFACTORY_PASSWORD`, never from the command line.
- The engine gives the app and the command line the same steps: `IModelSource` has the five reader steps
  (`ModelReaders.Instance`), `ObjectSelection` chooses objects by "Schema.Name", `ModelUpdater.Update(..., add,
  remove)` reports the names it did not find, `ModelValidation.ValidateNewModel` holds the Add wizard's rules, and
  `LayerCatalog` moved from the app to `SF.Engine`. The app behaves as before.
- Tests: `Tests/SF.Cli.Tests` runs the command line in process against SQLite files and, where
  `SHARPFACTORY_DOCS_DB` is set (CI on Linux), against SQL Server; one test goes from a SQLite database to a
  solution that `dotnet build` builds, with the command line alone. Tests in CI: SF.Cli.Tests 89 (4 on SQL
  Server), SF.Tests 215, SF.Sqlite.Tests 267, SF.App.Tests 148.
- Plan and work: five waves, every line reviewed, and a Sonnet 5.5 review of each wave whose findings were fact
  checked before any was taken.

---

## 1.2.3.3 — 2026-12-11

### SQLite support (SF-240)

Changes
- The app and the command line work with SQLite. A new model file chooses SQL Server or SQLite on the Connect step
  (`ConnectionInfo.Kind`: `DatabaseKind.SqlServer = 0`, which is never written, so existing model files do not
  change; `Sqlite = 1`). A model file holds one type: `ModelValidation` refuses a model of the other type and
  `ModelFileCheck` refuses a file that mixes them. For SQLite the user picks the file (Browse, or a path pasted with
  the quotes Explorer's "Copy as path" adds); the Update wizard, the Models page and `sharpfactory info`/`update` show
  "SQLite file <path>".
- Generated code runs on SQLite. A SQLite model file generates the SQLite SQL engine (`SF.CodeGenerator/Sqlite`,
  copies of the SQL Server templates): name and value parameters, `LIMIT`/`OFFSET` paging with
  `COUNT(*) OVER() AS TRC_Internal`, `INSERT … RETURNING`, `DELETE FROM`, date compares through `date()` and
  `julianday()` (so dates another tool stored in another text form still match), `||` in LIKE, and case-insensitive
  StartsWith/EndsWith that treat `%` literally. RepositoryBase and the repositories use Microsoft.Data.Sqlite through
  aliases, and Sync adds `Microsoft.Data.Sqlite` 11.0.1 to the Repository project. SQL Server output is byte-identical:
  a golden test of the 174 generated files guards it.
- SQLite's schema is written `Main` in the model (`AppDb.Main.Customer`), PascalCase like the rest of the generated C#
  (the user, 2026-12-11).
- `SF.Engine.IModelSource` and `ModelUpdater.Update(..., source)`; in `SF.Sqlite`, `SqliteModelUpdater` and
  `ModelReaders`, which validates, reads, builds and updates by type. The SQLite connection check needs the file to
  exist and open as a SQLite database, and creates nothing.
- Release: the command line's single-file publish now includes its native libraries
  (`IncludeNativeLibrariesForSelfExtract`, as the app's already did). Without it the copy of the command line in the
  app download had neither SQLite's native library nor `Microsoft.Data.SqlClient.SNI.dll`, which SqlClient needs on
  Windows. THIRD-PARTY-NOTICES lists Microsoft.Data.Sqlite (MIT), SQLitePCLRaw (Apache 2.0) and SQLite (public
  domain).
- Tests: `SqliteRuntimeTests` compiles the generated SQLite code with warnings as errors and runs a 67-case program
  against a real SQLite file (inserts, every column type, filters, dates, paging, navigation properties, views);
  `SqliteWizardTests` and `SqliteWizardScreenTests` drive the wizards headless. SF.Tests 205, SF.Sqlite.Tests 262,
  SF.App.Tests 144, all in CI.
- The SQLite screens were sketched by a designer agent and graded by three judge agents on one scorecard until all
  three signed off (means 8.8, 8.9 and 8.0).
- Plan and work: eight waves of small tasks on disjoint files, every line reviewed, and a Sonnet 5.5 review of each
  wave whose findings were fact checked before any was taken.

### SQLite schema reader (SF-239)

Changes
- New projects `Dependencies/SF.Sqlite` (Microsoft.Data.Sqlite 11.0.1) and `Tests/SF.Sqlite.Tests`; no existing
  project references them and no existing file changed apart from `SF.slnx` and the two CI workflows, which now build
  and run the new tests (the user, 2026-12-10).
- `SqliteModelBuilder` (`CreateConnectionInfo`, `ReadDatabaseObjects`, `Populate`) builds tables and views the way
  `ModelBuilder` does. `Server` holds the file path and `Database` the cleaned file name, so the model file checks pass.
  The file is opened read-only and without pooling.
- The reader translates to what the SQL Server reader gives: SQLite declared types to the existing type ids and sizes
  (STRICT INT/INTEGER as bigint, ANY not supported, an empty type as nvarchar(max), TEXT as nvarchar(max), REAL as
  float, TIMESTAMP as datetime, rowversion as timestamp), defaults in SQL Server's form (`((0))`, `('abc')`,
  `(getdate())` for the 'now' forms), made-up key names (`PK_`, `UK_`, `FK_`, numbered in declaration order),
  identity for the rowid alias, generated columns as computed.
- The entity, foreign key and navigation property code is copied from `ModelUtils` (each copy names its source),
  because the SQL Server reader is wired to SQL Server; the parity test guards the copies.
- `SqliteModelParityTests`: the model of the SQLite Coverage fixture equals `Coverage.edmj` except 22 listed
  differences; the STRICT fixture gives the same structure; the generator writes the same 153 files, and only 48
  listed files may differ in content. 246 tests.
- Plan and work: six waves of small tasks on disjoint files (Sonnet 5.5 and Haiku 5.5 coders), every line reviewed,
  and a Sonnet 5.5 review of each wave whose findings were fact checked before any was taken.

---

## 1.2.3.2 — 2026-12-09

### Model file and settings on System.Text.Json (SF-049)

Changes
- `SF.Utils.ModelJsonContext` (source-generated) lists every model class (32 types); options: collections filled in
  place (`PropertyCollection` needs its owner, as Newtonsoft's reuse did), defaults and read-only properties left out,
  no indentation (the user, 2026-11-30: the model file is saved on one line). `CommonSettings.UseRootNSInProjectName`
  is always written (`[JsonIgnore(Condition = Never)]`): its default is Yes, so No must be written.
- `JsonUtils` has three typed methods through the context; `ModelUtils.Load` still returns null for a missing or
  empty file, and a file that is not JSON is still reported as "It is not a model file".
- The settings file uses `AppSettingsJsonContext`: one line, every value written (`CheckForUpdates` defaults to true,
  so false must be written).
- Reflection-based System.Text.Json is off in the app, the command line and both test projects
  (`JsonSerializerIsReflectionEnabledByDefault`), so every call goes through a generated context. The three
  reflection-based calls inside Microsoft.Data.SqlClient (vector values and parameters, enclave attestation) are never
  reached: the schema reader reads catalog rows and result metadata only, passes no vector parameter and never turns
  on attestation.
- Removed: the Newtonsoft.Json package and its notice; dead code with no callers (the user, 2026-11-30, after a fact
  check): `JsonUtils.AreDifferent`/`AreEqual`, the error-list overload, the four `Compare` wrapper classes and the
  Newtonsoft-only `ShouldSerializePar`.
- Plan, review and work split: a corpus of 47 model files, a trial, a review by Fable 5.2, then three coders on
  disjoint files (Opus 5.5 the model file, Fable 5.2 the settings and the switch, Sonnet 5.5 the tests), every line
  reviewed.

Verification
- The trial read the 45 valid files of the corpus to exactly the same model as Newtonsoft (the 2 others are an empty
  and a garbage file); each saved on one line reads back the same in System.Text.Json and in Newtonsoft (1.2.3.1).
- New `ModelFileJsonTests` (8): every model class in the context; five old model files (one in the older indented
  format) save exactly the expected text made with the previous version's load; one line and stable; No kept for
  the root namespace setting; empty and broken files reported as before; the previous version's settings file loads
  with every value; new settings write every value; reflection is off in the tests.
- With reflection off, the command line generates byte-identical code to 1.2.3.1 for the full test model (1424
  files); a model file it saved on one line was opened by the released 1.2.3.1 and generated the same 174 files.
- `DatabaseParityTests` compared the saved file's text with the reference file built by an older version (indented);
  they now compare it with the reference loaded and saved the way the app saves today, so they still check the model,
  not the layout. All suites pass with the database tests on: engine 181, C# writer 242, app 124.

Commit message
```
Model file and settings on System.Text.Json with source generation (SF-049)
```

---

## 1.2.3.1 — 2026-11-30

### The release without a third-party action (SF-209)

Changes
- `release.yml` published the release with `softprops/action-gh-release@v3`, a third-party action pinned to a tag,
  in the job that has the `UPDATE_SIGNING_KEY` secret. A tag can be moved to other code: in March 2025 the tags of
  `tj-actions/changed-files` were moved to code that printed the runner's secrets into the logs. A leaked signing key
  would let anyone sign updates the app installs.
- The step is now `gh release create <tag> dist/* --verify-tag --latest --title ... --notes-file ...`, with the
  GitHub command line that is on the runner and the job's own token: same title, notes, files and Latest mark.
- `actions/checkout` and `actions/setup-dotnet` stay: they are GitHub's own. A tag is still pushed only after CI
  passes on its commit (the release process), so the item's second point needs no change (user, 2026-11-29).

Verification
- The workflow parses as YAML; the flags are those of `gh release create` 2.105. The step runs for real on the next
  release, which is checked as every release is: Latest, 12 files, the downloaded command line's checksum.

Commit message
```
Publish the release with gh instead of a third-party action (SF-209)
```

---

## 1.2.3.0 — 2026-11-24

### Enable System.Text.Json and Optimize JSON (SF-238)

Changes
- Two settings of the model file (`CommonSettings.EnableSystemTextJson`, `CommonSettings.OptimizeJson`, both
  `YesOrNo`, default No, so a file without them reads as before and is saved without them), two checkboxes on the
  Settings page. They change only the Entities project.
- Enable System.Text.Json: `JsonContextGenerator` writes `<Model>JsonContext.cs` in the database folder of the
  Entities project, one context per database (the user chose it over one per class or one for the whole project:
  navigation properties connect the classes, so a context per class would generate nearly the whole database for every
  class). It has a `[JsonSerializable]` for each class and its List, named with the schema (`dboCustomer`,
  `ListdboCustomer`) so two tables with the same name in different schemas both get one. When the database has xml
  columns it also writes `XDocumentJsonConverter.cs` (the XML text as a JSON string) and lists it in the context's
  options; System.Text.Json cannot serialize `XDocument` by itself.
- Optimize JSON: each property of the Entities project's classes gets `[JsonPropertyName("A")]`, the columns in
  order, then the navigation properties. The names are kept in the model: `JN` on each property and navigation
  property, and `JL` (the last name the class gave) on each table, view, result class, procedure and function.
  `JsonNames.Assign` gives the missing names, after `JL` and skipping names in use, so a removed column's name is
  never given again; `JsonNames.CarryOver` keeps the names through Update (`ModelBuilder.Update`).
- Where names are given: at the start of every generation (`GenerationRunner.Run`, on the model itself, before the
  sql_variant copy); the Sync page gives them on the UI thread before Check and Sync and marks the file changed;
  the command line's `sync` and `generate` save the model file when they gave names.
- `IdGenerator` (the table aliases of the generated SQL) is now a static wrapper over one `IdSequence`, the same
  algorithm as an instance class, so each class's JSON names start at A without touching the aliases.
- The C# writer writes a property's attributes (`PropertyDeclaration.Attributes` was ignored for properties).

Verification
- With both settings off, the released 1.2.2.9 command line and this build generate byte-identical files for the
  Coverage model (174) and the full test model (1424), SQL aliases included.
- New `GeneratedJsonTests` (7): the id sequence (A..Z, A0..A9, AA..AZ, B0 ... ZZ, A00); nothing changes with both
  off; names in order and none given twice; a new column gets the next name and a removed one's name is not reused;
  Update keeps the names; generation gives names in the model itself; the Entities project generated with both on
  compiles with a small program that round-trips a class with a navigation property, a List and an xml column
  through the context, with no SYSLIB warning.
- New UI test `TheJsonSettingsGiveShortNamesAndAContext`: the two boxes set the settings, Check marks the file
  changed and lists the context, Sync writes it, and the next Check is up to date without changing the file again.
- The full test model synced with both on: the Entities project builds with no warning.
- The command line's `sync` saved 119 names into a copy of the Coverage model; a second run saved nothing and changed
  no file.
- Independent code review (one finding, confirmed and fixed): giving the names marked the file changed before the
  check had started, and that change started a second check, so two generations ran at once through the shared
  static writer (or a preview ran beside a Sync). The Sync page now gives the names without starting another check
  (`_givingJsonNames`). New UI test `GivingTheJsonNamesStartsOneCheck`: one check per setting change; it fails
  without the fix (two checks started).
- The documentation's sample (the docs model with both settings on) compiles and prints
  `{"A":1,"B":"Ana","C":"Mora",...}` through `AppDbJsonContext`.

Commit message
```
Enable System.Text.Json and Optimize JSON settings for the Entities project (SF-238)
```

---

## 1.2.2.9 — 2026-11-18

### macOS in its own CI workflow (SF-237)

Changes
- GitHub's macOS runners are often all busy at peak hours. A macOS job that gets none is cancelled after about 15
  minutes ("The job was not acquired by Runner of type hosted even after multiple attempts"), and that failed the CI
  workflow and its README badge four times in two days, with no test failing.
- `ci.yml` builds and tests on Windows and Linux and compares the generated files of the two.
- The new `ci-macos.yml` runs the same build, the three test projects and the generation of the public test model on
  macOS, in a workflow of its own: its runs show in the Actions tab, and one that gets no runner can be re-run there.
- `TESTING.md` says so (the user chose this over keeping the three-system comparison, 2026-11-18).
- `ci.yml` is named "CI Windows + Linux", and the README shows a badge for each workflow (the user, 2026-11-18): "CI
  Windows + Linux" and "CI macOS".

Verification
- Both workflow files parse as YAML; they run on the push of this change.

### GitHub Actions on Node.js 24 (SF-236)

Changes
- GitHub warned on every run that `actions/checkout@v4` and `actions/setup-dotnet@v4` run on Node.js 20, which it is
  retiring. All five actions in the two workflows move to their newest major versions, which run on Node.js 24:
  - `actions/checkout` v4 -> v7 and `actions/setup-dotnet` v4 -> v6 (CI and release);
  - `actions/upload-artifact` v4 -> v7 and `actions/download-artifact` v4 -> v8 (CI's cross-system comparison);
  - `softprops/action-gh-release` v2 -> v3 (release).
- Their breaking changes do not touch these workflows:
  - download-artifact v5 changed downloads by ID, but CI downloads by name pattern;
  - download-artifact v8 fails on a hash mismatch instead of warning;
  - the rest only change the runtime.

  Every input the workflows pass is still an input of the new versions. upload-artifact v7's new `archive` input
  defaults to zipping, as before.

Verification
- Each new version's `action.yml` says `using: node24`; the release notes of every major version in between were read.
- CI runs the new versions on the next push; the release workflow on the next tag.

Commit
```
Move the GitHub Actions to their Node.js 24 versions

checkout v7, setup-dotnet v6, upload-artifact v7, download-artifact v8
and action-gh-release v3: GitHub is retiring Node.js 20, which the v4
and v2 lines run on. The workflows' inputs are unchanged.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.2.8 — 2026-11-18

### .NET 10 or .NET 11, and existing projects follow the choice (SF-235)

Changes
- The Sync page's .NET version box moves from the new-solution panel to the "Sync into" strip, next to Change target,
  so it shows for an existing solution too (`SyncPage.axaml`). It still edits the model file's
  `CommonSettings.TargetFramework` and checks again.
- `ProjectFileEditor.SetTargetFramework`: changes the value of a project file's one `<TargetFramework>` when it is a
  plain other version (`net10.0`), keeping the rest of the file as it is. A file with `<TargetFrameworks>`, a platform
  version (`net10.0-windows`), a property or two `<TargetFramework>` elements is left alone, and so is one inside a
  comment.
- `SolutionProjectHost`: every generated project of the solution (not another solution's) moves to the model file's
  version. Each such project file is listed in the report's `FileChanges`, with its old and new content in a preview,
  and in the new `TargetFrameworksChanged`. `IsUpToDate` counts it.
- The Sync page's summary says "5 projects to .NET 11". The command line prints `.NET version: MyApp.Entity: net10.0 -> net11.0`.
- The user's own projects are not changed (the user's call). One that references the generated projects needs the same
  version to build (`NU1201` otherwise).
- Tests:
  - `TheTargetFrameworkChangesOnlyWhenItIsAPlainOtherVersion`;
  - `SwitchingTheDotNetVersionMovesTheGeneratedProjectsOnly`: preview with diffs, nothing written; Sync; the user's
    project untouched; up to date afterwards; and back to .NET 10;
  - `ChoosingDotNet11MovesTheGeneratedProjects` (headless): the box in the strip, the check, Sync, up to date.

Verification
- SF.Tests 166, SF.CSharpWriter.Tests 242, SF.App.Tests 122: all passed, none skipped (with the test database
  variables).
- On the released .NET 11 SDK (11.0.100), the generated code for .NET 11 builds with no warnings. All 63 website doc
  samples pass on it, each alone on a fresh copy of the sample database. The 25 checks of the SQL Server test's runner,
  built for `net11.0`, all pass. Apart from the project files, the generated C# is byte-identical for both versions.
- End to end with the command line from this change: an existing .NET 10 solution switched to .NET 11. The preview
  lists the five project files, and Sync moves them. The user's console app still on .NET 10 fails with `NU1201`; moved
  to .NET 11, the solution builds with no warnings and the app prints the sample database's rows.

Commit
```
.NET version on the Sync page; existing generated projects follow it

The .NET 10 / .NET 11 choice moves out of the new-solution panel to the
Sync into strip, so it shows for existing solutions. Switching it moves
the generated projects that already exist to that version: Sync lists
each project file with its diff before writing it, and the command line
prints one line per project. Only a plain <TargetFramework> in generated
projects changes; the user's own projects are not touched.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.2.7 — 2026-11-18

### A welcoming README (SF-234)

Changes
- `README.md`, at the user's request (2026-11-18):
  - a centered logo (`docs/images/logo.png`, a copy of the app's 128-pixel logo) and title, with one line on what it
    is;
  - a row of links: the download, the Quick Start, the walkthroughs, the documentation and Discussions;
  - badges under the title (user, 2026-11-18): the CI workflow's status on `main` (GitHub's own badge), the latest
    release and the license (shields.io);
  - under Try it, a pointer to the walkthroughs;
  - "A quick look": three screenshots from the headless harness at 1.2.2.5, each with one line. They show choosing
    objects, the Models page with the generated code, and Sync with a new column's diff
    (`docs/images/choose-objects.png`, `models.png`, `sync.png`);
  - "Questions, ideas and bugs": Discussions and Issues.

Verification
- A preview of the Markdown, rendered locally: the logo, the three pictures and the centered blocks show. Every
  link answers 200.
- The screenshots show only the sample database and `localhost`. The Sync shot's temporary path stays blanked.

Commit
```
Make the README's top welcoming

A centered logo and title with links to the download, the Quick Start,
the walkthroughs, the documentation and Discussions; a three-screenshot
tour (choose objects, the model and its code, Sync); and where to ask
questions and report bugs.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.2.6 — 2026-11-18

### The README for a visitor (SF-233)

Changes
- `README.md`: the top is rewritten for someone who has never seen the app (Product Owner task A8):
  - what it is, in the words people search with (database first, reverse engineers);
  - Try it (the downloads, the Quick Start, the sample database);
  - a picture of Sync, `docs/images/sync.png`, outside the app's assets so it does not ship in the app. It comes
    after Try it, so the opening and Try it both show on a laptop's first screen of the README;
  - the generated code in use, and the SQL it sends;
  - what to know first.

  The app, the command line, building, the repository, releases and the license follow, as before.
- Three statements corrected against the code:
  - Sync's target list does not include solutions open in an IDE (`TargetSolutionFinder` guesses nothing from
    running programs).
  - Sync adds `Microsoft.Data.SqlClient` itself when it creates the Repository project (`ProjectFileTemplate`).
  - The `--version` example is `sharpfactory 1.2.2.5`, not the unpublished 1.1.9.2.

Verification
- The README's C# block, copied out exactly, compiles with no warnings against the code 1.2.2.5 generates for the
  sample database, and prints the rows the website shows. The SQL in the README is the statement it sent.
- The picture comes from the headless screenshot harness at 1.2.2.5, with the temporary folder's path blanked.
- The four links answer 200.

Commit
```
Rewrite the top of the README for a visitor

What it is, a picture of Sync, how to try it, the generated code in use
and what to know first, then the app, the command line and building.
Corrects three stale statements: the Sync target list (no running IDEs),
Sync adds Microsoft.Data.SqlClient itself, and the --version example.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.2.5 — 2026-11-17

### A clear error when no connection string is registered (SF-232)

Changes
- `Database.cs` (the generated `SQLEngine`): the seven places that read a model's connection string go through one
  private method, `ConnectionString(modelId)`. When the model has none, it throws an `InvalidOperationException` that
  names `Database.RegisterModelConnectionString` and `RepoLookup.ModelId`, instead of the dictionary's
  "KeyNotFoundException: The given key '1' was not present in the dictionary". Found while writing the website's
  Troubleshooting page. The public surface and the SQL sent do not change.
- `GeneratedPagingTests` (its runner, `Fixtures/PagingRunner`): a query before the runner registers its connection
  string must throw that message. The check runs inside the runner's `try`, so a failure prints `FAIL` like the
  other checks (from the code review).

Verification
- SF.Tests 164 passed, none skipped (with the test database variables set, so `PagedReadsWorkOnSqlServer` ran the new
  check); SF.CSharpWriter.Tests 242 passed; SF.App.Tests 121 passed.
- A solution synced with the command line built from this commit (Sync changed only `Database.cs`): its console app
  without the registration stops with the new message; with it, the app prints the same rows as before.

Commit
```
Say how to register the connection string when it is missing

The generated Database class read each model's connection string with a
dictionary indexer, so a query before RegisterModelConnectionString
failed with "The given key '1' was not present in the dictionary". The
seven reads go through one method that throws an InvalidOperationException
naming RegisterModelConnectionString and RepoLookup.ModelId.
GeneratedPagingTests checks the message before its runner registers.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.2.4 — 2026-11-17

### Navigation properties two or more levels deep (SF-231)

Changes
- `DatabaseSelect.cs` (the generated `SQLEngine`), `ComposeNavProps`: each level below the first wraps the statement
  of the level above, which already holds the main select with its TOP, ORDER BY and paging. The levels below no
  longer repeat the ORDER BY and paging:
  - without `TOP` in that statement, the `ORDER BY` was an error in SQL Server (`First`, `FirstOrDefault`, `Single`
    and `Top` with two levels);
  - a second `OFFSET … FETCH` paged the joined rows of the level above instead of the main rows, so rows went missing
    with no error.
- `GeneratedPagingTests` (its runner, `Fixtures/PagingRunner`) checks against the test database:
  - `First` and `Top` with Store → Region → Stores;
  - a page of regions with Stores → Region.
- The first commit of this change also changed two older cases nobody had reported: the WHERE with three levels, and
  each to-one parent once on paged queries. Together they broke a paged query with a `Where` and a to-one property
  under a to-one property, which worked before, so the second commit takes them out. Both older cases stay as they
  were in 1.2.2.3.

Verification
- Compared with 1.2.2.3 on generated code that differs only in this line of `DatabaseSelect.cs`, against two
  databases, 11,188 cases in all:
  - a customer and order schema: 190 navigation property shapes (every chain one to four levels deep from each of
    five tables, and pairs of chains);
  - the test schema: 224 shapes over a self-referencing table, two foreign keys to one table, a two-column foreign key
    and one-to-one tables;
  - each shape through 27 query kinds: `ToList` with and without `Where` and sorting, `Top` (1, 3, 100; sorted and
    not), `First`, `FirstOrDefault`, `Single`, pages (first, middle, last, past the end, page size 1, with and without
    the total, with and without `Where`), the async forms, and `ByPK`.
- Each case's right answer comes from the same query without TOP or paging, sorted, cut and paged in the program.
  Those queries send the same SQL as in 1.2.2.3 (1,656 of 1,656).
- Results:
  - nothing that worked in 1.2.2.3 changed: 0 cases right before and wrong now, 0 cases that ran before and return
    something else now without a right answer to compare;
  - 1,644 cases are right in both versions;
  - 4,118 cases are right now and were wrong before: 3,869 failed and 249 loaded the wrong rows.
  - What stays wrong was wrong in 1.2.2.3 too:
    - the WHERE with three levels still fails;
    - a page of a to-many property under a to-one property repeats rows. Page 2 and later used to come back with that
      property empty; they now repeat rows like the first page always did.
- `SF.Tests`, `SF.CSharpWriter.Tests` and `SF.App.Tests` passed, with the database tests on.

Commit details

```
Take out the two extra navigation property changes

Keep only the fix for TOP, First, Single and paging with two or more
levels. The WHERE change for three levels and the WHERE EXISTS form for
paged to-one properties come out: together they broke a paged query
with a Where and a to-one property under a to-one property, which
worked before. Compared with 1.2.2.3 on every navigation property shape
up to four levels deep through 27 query kinds, 11,188 cases on two
schemas: nothing that worked before changed.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.2.3 — 2026-11-16

### Microsoft.Data.SqlClient 7.1.2 (SF-230)

Changes
- `Microsoft.Data.SqlClient` 7.1.1 → 7.1.2 in the app's `SF.Db` project and in the Repository project Sync creates
  (`ProjectFileTemplate`). `GeneratedPagingTests` builds the generated code against 7.1.2 and `SolutionSyncTests`
  expects it in a new Repository project. The `System.Security.Cryptography.Pkcs` 10.0.14 pin stays.

Verification
- Restore resolves `Microsoft.Data.SqlClient` 7.1.2 and `System.Security.Cryptography.Pkcs` 10.0.14 for `SF.Db`.
- `SF.Tests` 163 passed, `SF.CSharpWriter.Tests` 242 passed, `SF.App.Tests` 120 passed, with the database tests on.

Commit details

```
Use Microsoft.Data.SqlClient 7.1.2

The app and the Repository project Sync creates use SqlClient 7.1.2
instead of 7.1.1; the tests that expect the version follow.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.2.2 — 2026-11-15

### Review of the Sync page change (SF-217)

Changes
- A Sync that stops keeps its log (the reason is in it) and the list it started from; the page no longer checks again at once, which replaced that log with the check's. The Last Sync line says "Check again shows what is left to write" instead of "Nothing was written", which a failure while writing would not make true.
- A check asked for again while the Sync page is left is not run in the background; the next visit checks.
- `DiffViewModel.Message` is gone (only a Sync's report, which keeps no contents, set it). Plain dialogs grow up to 720 wide, as dialogs with a details box are.

Verification
- New `SyncFlowTests`: a read-only file stops a Sync (the line, the Sync's log with the reason, the list, Sync on again); a hand-written file at a generated path gives "Sync would stop" with Sync off; a log line from a cleared run is dropped; warning lines, the problems-only toggle and the copied text; `ReleaseNotes.Lines` (paragraph, heading, wrapped list item, link, cut); the code tab narrows the tree and Details gives the width back. `DatabaseParityTests` checks Create model is off with no object selected. With the re-check put back and the run check taken out of `UiProgressLog`, the two tests for them fail.
- `sharpfactory sync --preview` writes nothing and ends with "Check Completed Successfully: nothing was written."
- `SF.Tests` 163 passed, `SF.CSharpWriter.Tests` 242 passed, `SF.App.Tests` 120 passed, with the database tests on.

Commit details

```
Keep a stopped Sync's log; tests for the Sync page change

A Sync that stops keeps its log and the list it started from instead of
checking again at once, and the line about it points to Check again. A
check asked for after the page is left waits for the next visit. New
tests cover a stopped Sync, files Sync will not replace, the log's
problems, the release notes layout and the code tab's width.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

### Sync shows what it would change by itself; UI review fixes (SF-217 to SF-229)

Changes
- SF-217 (user, 2026-11-15: "I chose A, always show changes"): the Sync page has no Preview button. `SyncPageViewModel.CheckAsync` runs a preview on a background thread when the page is shown with a target, when the target changes, and when the model's `ChangeCount` changes while the page is shown (`ModelDocument` now raises it); a check asked for while one runs runs once more after it, and a result for a model, file or target that changed meanwhile is thrown away. `Report` is always the current check; after a successful Sync it is an empty report (the solution matches the model), and `LastSync` keeps the Sync's line. `CanSync` needs a current check with something to write; "Sync N files" names the count. The Sync entry of the navigation gets a `Badge` (the count, or a dot when the model changed since the last check). `GenerationLock.Gate` makes a check or Sync and the Models page's code preview take turns: both write through the writer's static buffer and swap `CodeGenUtils.FileWriter` and `IOUtils.CreateFolders`.
- SF-218 to SF-229, from three judges' review: the code tab narrows the tree to 38% while it is open (a splitter drag keeps the user's width); the chooser's checkboxes use the theme's height and Next is off with nothing selected; the Sync card is hidden without a target and shrinks to one line when there is nothing to write; disabled Sync and menu entries have tooltips (`ShowOnDisabled`); `ReleaseNotes.Lines` lays out the update question's notes; `SubtleText` #A0A8B2 to #B3BAC3; Layers descriptions wrap to two lines; Update step 1 "Review"; log lines starting "Skipped", "Not supported" or "Not a Sharp Factory file" are warnings (amber, a problems-only toggle), the Sync log is titled with its run, and `UiProgressLog` drops a line whose run was cleared since; Settings and Layers align left; "Open folder" links and Documentation icons match the other links; dialogs are 560 or 720 wide; the other-solution question is shorter and its button names the target; long paths keep their end (`LeadingCharacterEllipsis`).
- The engine's last line of a run that writes nothing is "Check Completed Successfully: nothing was written." (it was "Preview Completed Successfully!"); the command line's `--preview` prints it too.

Verification
- Judges: round 1 means 7.2, 6.9, 6.8 (7.0); round 2 means 7.8, 7.4, 7.5 (7.6), and all three signed off.
- `ParityTests` drives the flow: a target starts a check ("174 files to write", "Sync 174 files", the menu badge 174), Sync writes the solution and leaves "Up to date", a Last Sync line, Sync off and no badge; a setting change gives the dot, then a new check with 165 changed files and the Save hint. New `M8` test (SF-204) and the chooser, dialog and log changes are covered in the UI tests.
- `SF.Tests` 163 passed, `SF.CSharpWriter.Tests` 242 passed, `SF.App.Tests` 114 passed, with the database tests on. `BigModelTimings` failed once inside a full run (its search step, under load) and passes on its own.

Commit details

```
Sync shows what it would change by itself; UI review fixes

The Sync page no longer has a Preview button: as soon as a solution is
chosen it works out what Sync would change (writing nothing) and works
it out again when the model or the target changes. The button names the
count, the menu shows it, and after a Sync a line says what it wrote,
with Save when the model file has unsaved changes. The check and the
code preview take turns on the generator's shared buffer.

Also from the UI review: the generated code gets most of the width, the
New model wizard's checkboxes are drawn properly, disabled controls say
why, release notes are laid out, secondary text is lighter, skipped
objects stand out in the logs, and pages, links and dialogs line up.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.2.1 — 2026-11-15

### Date after a day, connection check, logging switch, master refused, long values refused, writer tests (SF-194, SF-198, SF-203, SF-204, SF-210, SF-211)

Changes
- SF-194: `DateGreaterThan` is `({column} >= DATEADD(dd, 1, CAST({param} AS DATE)))`. It was `({column} >= CAST({param} AS DATE)) AND ({column} > DATEADD(dd, 1, CAST({param} AS DATE)))`, which left out a value at exactly midnight of the next day (on a `date` column, the whole next day). Only that condition's SQL changes; `WriteDateRange`, now used only by `DateEquals` and `DateNotEquals`, lost its operator parameter (both passed `<`). In a generated solution only `SQLEngine/DatabaseSelect.cs` changes (user, 2026-11-15: "do it fix this one", an exception to "the SQL does not change").
- Date comparison tests: `Fixtures/PagingRunner` (run by `GeneratedPagingTests`) inserts three `Coverage.AllTypes` rows (the 14th at 23:59:59, the 15th at midnight, the 16th at 08:00) and checks all six date comparisons on a `date` and a `datetime2` column, 18 cases, including the midnight edges.
- SF-203: the connection check opens the connection and runs its query on the caller's thread (every caller is already on a background thread), with SqlClient's connect timeout, 15 seconds, as every other query of the reader. It gave the server 2 seconds on a thread of its own, which kept running and logged an error later; that thread and the `ConnectionProbe` class are gone.
- SF-198: the generated `Database.LogEnabled` is a full property: turning it on while `Database.Logger` is null throws `InvalidOperationException` there (user, 2026-11-15: "validate inside the LogEnabled property and throw there"). Before, every query threw `NullReferenceException` from `SqlExecute`. Only `SQLEngine/Database.cs` changes in a generated solution.
- SF-204: a model on the master database is refused: `ModelUtils.Save` (the app's Save and the command line's update) throws "Model X uses the master database..." and writes nothing, and `ModelValidation.ValidateDbInfo` gives `DatabaseIsMaster`, shown under the wizard's database field (user, 2026-11-15: "master should be rejected as a database when saving the model"). Connecting to master to list a server's databases, before one is chosen, stays as it is: master is never in that list.
- SF-211: a value longer than its `varchar`, `nvarchar`, `binary` or `varbinary` column throws `ArgumentException` ("The value for X is N characters long, but its column holds at most M. Nothing was sent to the database.") while the parameters are built, before a connection is opened. The parameter takes the column's size, and SqlClient cut a longer value to it without a word: inserts and updates saved part of it, filters compared part of it (user, 2026-11-15: "throw as early as possible so as to not reach the sql server"). The SQL text and the parameters do not change. Not checked: `(max)` columns, `char`/`nchar` (their parameters are sized by the value, so SQL Server reports its own error) and `text`/`ntext`. A function's parameters take their sizes from the model in the generated function code, so the function call checks them the same way (`Parameters.CheckSizes`) before it runs. In a generated solution only `SQLEngine/Database.cs` and `SQLEngine/DatabaseFunction.cs` change.
- SF-210: the C# writer's own tests are in the repository: `Tests/SF.CSharpWriter.Tests` (242 tests: every public method, the written files compiled with Roslyn, allocations, `Save`/`WriteTo`, a real file written again), in `SF.slnx`, CI and TESTING.md. Its sample file is Newtonsoft.Json's `JsonPosition.cs` (MIT) with its license header.

Verification
- `GeneratedPagingTests` also turns logging on without a Logger (it throws, logging stays off), then with one (the page's one SELECT is logged).
- `GeneratedPagingTests` inserts 51 characters into `varchar(50)` and `nvarchar(50)` and 51 bytes into `varbinary(50)`, and filters by 51 characters: each throws, and with logging on no statement reaches the database; a 50-character filter runs. With the check taken out, the 51-character insert succeeds and SQL Server holds its first 50 characters. An update setting 51 characters and a call of `Coverage.FullName` with a 51-character `nvarchar(50)` parameter throw too (the function test fails with the function check taken out); 50 characters run.
- Comparisons on SQL Server: `GeneratedPagingTests` inserts three rows (low, middle, high) and checks Equals, NotEquals, GreaterThan, LessThan, GreaterThanOrEquals and LessThanOrEquals against the middle value on every type that has them: int (not null, the identity), int?, long, long?, short?, byte?, decimal (decimal, numeric, money, smallmoney), double? and DateTime on date, datetime, datetime2 (100 nanoseconds apart) and smalldatetime columns; and Equals and NotEquals on real, datetimeoffset, time, bit, uniqueidentifier, char, nchar, varchar, nvarchar (a non-ASCII value) and the (max) types. With GreaterThan written as `>=` it fails ("int, greater than: 2 rows, expected 1").
- New `ParityTests.M8_TheMasterDatabaseIsRefusedAtItsField`: "Master" in the Add wizard shows the error under the database field and stays on the connection step; it fails without the wizard's `DatabaseIsMaster` case.
- New `EngineUnitTests.AModelOnTheMasterDatabaseIsNeitherAcceptedNorSaved`: " Master " fails validation; saving a model on master throws and creates no file; another database saves.
- With the old operator put back, `GeneratedPagingTests` fails ("date after the 14th, date column: 1 rows, expected 2"); with the fix all 18 date cases pass on SQL Server.
- Coverage (174 files) and the reference model (1,790 files) generated with 1.2.2.0 and with this change: only `SQLEngine/DatabaseSelect.cs` (the date lines) and `SQLEngine/Database.cs` (`LogEnabled`) differ.
- SchemaCheck against a server that does not answer reports SQL Server's timeout message.
- `SF.CSharpWriter.Tests` 242 passed; `SF.Tests` 163 passed and `SF.App.Tests` 114 passed with the database tests on.

Commit details

```
Fix DateGreaterThan at midnight; refuse master and too-long values

DateGreaterThan left out a value at exactly midnight of the next day
(the whole next day on a date column): it is now one condition, on or
after the start of the next day. Every date comparison, and Equals,
NotEquals, GreaterThan, LessThan and their or-equal forms on every type
that has them, are tested on SQL Server. The connection check waits for
SqlClient's connect timeout instead of giving the server 2 seconds.
Turning on LogEnabled without a Logger throws there, and a model on the
master database is not saved. A value longer than its column or
function parameter throws before anything is sent, instead of SqlClient
cutting it to the parameter's size without a word. The C# writer's 242
tests are in the repository and run in CI.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.2.0 — 2026-11-14

### The C# writer is its own library (SF-193)

Changes
- SF-193: new project `Dependencies/SF.CSharpWriter` (in `SF.slnx`), the C# writer `CSharpFile`: string-in, independent of the model, one reused buffer, CRLF lines. It keeps the namespace `SF.CodeGeneration` and every method the generators call, with the same output.
- `SF.CSharpGenerator` references it. Its 22 `CodeBuilder` files are gone; its declaration methods (`DeclareMethod`, `Constructor`, `ConstructorEmpty`, `OpenClass`/`OpenInterface`/`OpenEnum` from a declaration and their `WithNamespace` and close forms, `Property`, `OpenProperty` and the getter/setter blocks, `Field`, `EnumMember`, `Header`, `UsingStatements`, `CloseNamespace`, the doc comments) are C# 14 static extension members of `CSharpFile` in four files, written with the library's public methods. Call sites read `CSharpFile.DeclareMethod(method)` as before: no generator changed.
- Tests: `CSharpFileTests` and `EngineUnitTests` used the reference solution's name as sample text (a namespace to replace, made-up folder paths); they use `Sample.Query`, `Sample.Repository.Common` and `Orion` now. The repository has no mention of it left.
- One public method behaves differently: `CSharpFile.XmlSummary(string)` is the library's (no empty line before it, no `<para>`). No generator calls it; the declarations' doc comments keep their format.

Verification
- The reference model (1,790 files) and Coverage (174) generated with 1.2.1.9 and with this change: every file byte-identical.
- `CSharpFileTests` (49) unchanged and passing; `SF.Tests` 162 passed with the database tests on.
- `SF.App.Tests` 113 passed with the database tests on. The two parity tests had failed since 1.2.1.2 (on 1.2.1.9 too): their saved test database model was older than SF-147 and still had empty results for seven procedures that return their shape when called with NULLs. The model was updated; only those seven procedures changed.

Commit details

```
Move the C# writer into its own library, SF.CSharpWriter

CSharpFile now lives in Dependencies/SF.CSharpWriter, a string-in writer
that knows nothing of the model. SF.CSharpGenerator references it and
keeps its declaration methods (DeclareMethod, OpenClass, Header, ...) as
C# 14 extension members of CSharpFile, so no generator call changed. The
generated code is byte-identical.

Two tests used a private solution's name as sample text; they use neutral
names now.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.1.9 — 2026-11-14

### Writer fixes from the review (SF-192)

Changes
- SF-192, inside `CSharpFile` only: a static constructor was written `static  Name()` (two spaces: `"static "` and then the space before the name); it is `static Name()`. The private method is `ComposeConstructorSignature` (it was `ConstuctorSignature`). `Comment(List<string>)` closes its block comment at the indent it opened it (`*/` was at the left margin). No generator writes either today, so no generated file changes.

Verification
- GenCheck against 1.2.1.6: the reference model (1,783 files), the test database model (1,424), Coverage (174) and Coverage with indent size 2 (174): every file byte-identical.
- `CSharpFileTests`: a static constructor next to the public and private ones; the block comment's closing line at its indent.
- `SF.Tests` 162 passed with the database tests on; `SF.App.Tests` 110 passed.

Commit details

```
CSharpFile: one space after static, block comments close at their indent

A static constructor was written with two spaces after "static", and a
block comment's closing */ went to the left margin. No generator writes
either today, so the generated code does not change.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.1.8 — 2026-11-14

### CRLF from the writer (SF-191)

Changes
- SF-191, inside `CSharpFile` only: `CodeBuffer.AppendLine` ends every line with CRLF instead of `Environment.NewLine`. Every line break of the generated C# comes from it (the generators' strings hold none; the SQL engine's templates are CRLF in every checkout, `.gitattributes`), so on Linux and macOS the files are CRLF before they reach `IOUtils.ToCrlf`, which now only checks them instead of copying each one to convert it. On Windows nothing changes. `ToCrlf` stays for text written some other way; its comment says so.

Verification
- GenCheck against 1.2.1.6: the reference model (1,783 files), the test database model (1,424), Coverage (174) and Coverage with indent size 2 (174): every file byte-identical (Windows).
- `CSharpFileTests`: a file with a header, usings, doc comments, a block comment, interpolated lines and a footer has only CRLF line breaks, and `ToCrlf` gives back the same string. `CSharpWriterTests`: every file of a Coverage generation is CRLF when it is handed to the file writer; CI runs it on Windows, Linux and macOS.
- `SF.Tests` 162 passed with the database tests on; `SF.App.Tests` 110 passed.

Commit details

```
CSharpFile: end every line with CRLF on every OS

The writer ended lines with Environment.NewLine, so on Linux and macOS
every generated file was copied once more to turn LF into CRLF before
it was written. AppendLine now writes CRLF everywhere: the files reach
the file writer as CRLF and ToCrlf only checks them. Same files on
disk; on Windows nothing changes.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

### The writer's own buffer (SF-190)

Changes
- SF-190, inside `CSharpFile` only: the text of the file being written is a `CodeBuffer` (private, `CodeBuffer.cs`): one `char[]` that doubles when full and is never split, instead of a `StringBuilder`. Measured on the reference model's real file sequence, the `StringBuilder`'s reset (`Length = 0`) after it had been split, by a file bigger than its capacity or by `StringBuilder.Replace` (the SQL engine's eight templates), allocated a new array of its whole capacity every time: about 11 MB per generation, most of it on the large object heap. Now a reset is a length of zero; `Replace` copies the text into a spare array kept for it and writes the result back, matching from left to right like `StringBuilder.Replace`; `AppendLine` ends with `Environment.NewLine` and a null append writes nothing, as before. The header's three `AppendLine($"...")` lines append their pieces instead.

Verification
- GenCheck against 1.2.1.6: the reference model (1,783 files), the test database model (1,424), Coverage (174) and Coverage with indent size 2 (174): every file byte-identical.
- Allocations generating the reference model: about 74 MB per run before, 63.7 MB after. A replay of the reference model's 1,783 files through both buffers (three generations): 34.0 MB against 2.7 MB besides the files' text (the 2.7 MB is the first growth to the 690,000-character file), 40.2 MB against 10.5 MB on the large object heap, one gen-2 collection against none, the same time (Release builds, optimized assemblies checked).
- `CSharpFileTests`: `Replace` against `string.Replace` (8 cases, overlapping matches among them, and 3,000 random texts with shorter, equal, longer and empty replacements); replacing twice and writing on; empty and null text refused; null text writes nothing; a 1,200,000-character file grows the buffer and the next file starts clean; after the first file, writing a template and replacing three times allocates nothing. The same tests on the `StringBuilder` writer: every behavior test passes, the last one fails (11.9 MB for 20 files).
- `SF.Tests` 160 passed with the database tests on (the generated code compiles and runs against SQL Server); `SF.App.Tests` 110 passed.

Commit details

```
CSharpFile: its own char buffer instead of a StringBuilder

The StringBuilder's reset after a split (a big file, or Replace in the
SQL engine) allocated a new array of its whole capacity every time:
about 11 MB per generation, mostly on the large object heap. The writer
now keeps one contiguous char array that is never split; a reset is a
length of zero and Replace works through a spare array. Generating the
reference model allocates 63.7 MB instead of 74 MB; the generated code
is byte-identical.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

### Allocations: line endings and interpolated lines (SF-189)

Changes
- SF-189: `IOUtils.ToCrlf` (every generated file goes through it before it is written, and the code preview) did `Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n")`: two full copies of every file, which was CRLF already (1,839 of 1,839 files of the reference model). It now scans once (`IndexOfAny('\r', '\n')`) and returns the same string when every line break is CRLF; otherwise a second scan writes the converted text into one `string.Create` of the exact length. Same result for any text.
- SF-189, inside `CSharpFile` only: an interpolated string handler (`CSharpFile.InterpolatedCode`, wrapping `StringBuilder.AppendInterpolatedStringHandler` over a reused buffer) and overloads of `Line` (with and without a comment), `LineIndented`, `LineNoEnding`, `Return`, `ReturnIndented`, `ReturnNoEnding`, `Append`, `AppendIndented`, `Comment`, `If`, `ElseIf`, `While`, `Switch` and `Case`. The generators' `$"..."` arguments (about 420 call sites) now format straight into the writer instead of becoming strings; the generators' code is unchanged. The semicolon rule is the same as `AddSemicolon`. An interpolated argument whose own text writes another one throws (`Start()` clears it).

Verification
- GenCheck against 1.2.1.6: the reference model (1,783 files), the test database model (1,424), Coverage (174) and Coverage with indent size 2 (174): every file byte-identical.
- Allocations generating the reference model: 137.7 MB per run before, 74 MB after (writing the files 57.9 MB to 1.1 MB; generating 79.1 MB to 72.6 MB).
- `CrlfTests` (new): CRLF text comes back as the same string; 14 conversions with the expected text; 5,000 random texts and a 20,000-line file give the same result as the three `Replace` calls. `CSharpFileTests`: every interpolated overload writes the same text as its string overload; formatting is the same as an interpolated string (German culture, format, alignment, null, enum, `TypeInfo`); 200 interpolated lines allocate nothing while the same lines as strings do; an interpolated argument inside another one throws and `Start()` recovers.
- `SF.Tests` 143 passed with the database tests on (the generated code compiles and runs against SQL Server); `SF.App.Tests` 110 passed.

Commit details

```
Halve generation allocations: CRLF without copies, interpolated lines

ToCrlf copied every generated file twice although it was CRLF already;
it now returns CRLF text as it is and converts other text into one new
string. CSharpFile takes $"..." through an interpolated string handler,
so the generators' lines are formatted straight into the writer.
Generating the reference model allocates 74 MB instead of 138 MB; the
generated code is byte-identical.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.1.7 — 2026-11-14

Changes
- SF-188, inside `CSharpFile` only (SF.CSharpGenerator/CodeBuilder; no generator or other caller changed): the indent is a level (`_indentLevel`), written with `AppendIndent()` / `AppendIndentStep()` as `_b.Append(' ', count)`, instead of the strings `_currentIndent` / `_baseIndent` that `Indent()` and `Outdent()` rebuilt (concatenation and `Substring`) on every block; `Outdent()` still stops at the left margin. Doc comments write the type in words with `AppendTypeDescription`, slicing the type name with `ReadOnlySpan<char>` (`IndexOfAny('<', '>')`) instead of two `Replace` strings. `ComposeInterfaceInheritance` appends each interface instead of `string.Join`. The header example's keyword is a constant (`DescribeKeyword`) instead of `ToString().ToLowerInvariant()`.

Verification
- GenCheck against 1.2.1.6: the reference model (1,783 files), the test database model (1,424), Coverage (174) and Coverage with indent size 2 (174): every file byte-identical.
- Allocations generating the reference model: 138.9 MB per run before, 137.7 MB after (five runs, three times each).
- `CSharpFileTests` (new, 50 cases): indentation (nesting, sizes 0 to 8, 40 levels, closing past the margin, Start), lines and semicolons, control flow, block endings, comments and regions, usings, classes, interfaces, enums, properties of every kind, fields, methods (async, abstract, generic, interface members), constructors, doc comments (the type in words for nested generics, given text, properties, fields), the header and footer, TypeInfo. `CSharpWriterTests` adds: every generated line scales with the indent size (2 against 4, over 10,000 lines) and generating twice gives the same files. All of them pass on the 1.2.1.6 writer too (the behavior is unchanged), and each of five deliberate breaks in the new code (outdent below zero, a wider step, the type words, the interface spacing, the header keyword) makes at least one of them fail.
- `SF.Tests` 121 passed with the database tests on (the generated code compiles and runs against SQL Server); `SF.App.Tests` 110 passed.

Commit details

```
CSharpFile: indent by level, type words from spans, no joined strings

The writer kept the indent as strings rebuilt on every block; it now
keeps a level and writes the spaces straight into the file. Doc comment
type words are written from slices of the type name, the interface list
one by one and the header keyword is a constant. Changes are inside
CSharpFile only; the generated code is byte-identical.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.1.6 — 2026-11-14

Changes
- SF-187 (from the review of the C# writer, SF.CSharpGenerator): `FileParts.TypeDeclarationExample` writes a generic type's type parameters (`IGenericDeclaration`), so the header's partial-class example declares the same type. `XmlComment`: a property's comment ends with `<value>` (was `<returns>`), a field's with its summary only; the type text is `DescribeType`, shared with `<returns>`. Spacing: `Class.ComposeClassInheritance` and `ComposeGenericParams` separate with ", "; a property with a backing field ends `} }` (was `}  }`); `Line(line, comment)` writes " // ".

Verification
- The Coverage model generated before and after: 75 files differ, only in those lines (165 `<returns>` blocks out, 64 `<value>` blocks in, the two generic headers, the spacing); it compiles with no errors.
- `CSharpWriterTests` (new): the generic header example, `<value>`, the field comment, the spacing.
- `SF.Tests` 69 passed with the database tests on; `SF.App.Tests` 110 passed.

Commit details

```
C# writer: generic header examples, <value> on properties, spacing

The partial-class example in a generic type's header now repeats its
type parameters, so it declares the same type. Properties document
their value with <value> and fields get no <returns>. Base types, type
parameters and trailing comments are spaced.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.1.5 — 2026-11-14

Changes
- SF-186 (from the generator review): every `ToLower()`/`ToUpper()` in the C# generator (`RepoMethodSignatures`, `EntityRepoGenerator`, `EntityGenerator`, `Property.cs`, `FileParts.cs`) and in `Inflector` (plus `RegexOptions.CultureInvariant` on its rules) uses the invariant culture: under tr-TR, 36 of the Coverage model's 174 files differed (`int ıd`, `ınterface` in the header example). `BaseClassGenerator`: `ArgumentNullException(nameof(entities|entity|batchEntries), message)` (the message was passed as the parameter name), `ArgumentException(message, nameof(batchEntries))` for a null `Original`/`Changed` (was `NullReferenceException`), `InvalidOperationException` when a list create fails (was `Exception`). Typos: "sepparate" in the partial-class header, "chages" in the UpdateOrCreate doc comment.
- `PopupLayoutTests` uses loops instead of LINQ lambdas (house rule).

Verification
- The Coverage model generated before and after: 93 files differ, only in the header typo (96 lines), the doc comment typo (32) and the base classes' throws; under tr-TR and en-US the 174 files are now identical.
- `GeneratedCultureTests` (new, 2): Turkish generates the same files as English; the base classes' exceptions name their parameter.
- `SF.Tests` 68 passed with the database tests on (the generated code compiles and runs against SQL Server); `SF.App.Tests` 110 passed.

Commit details

```
Generate the same code in every culture; name parameters in exceptions

Names were lowered with the machine's culture, so Turkish generated
different code (int ıd). The generator and Inflector now use the
invariant culture. The base classes pass the parameter name to
ArgumentNullException and throw ArgumentException and
InvalidOperationException instead of NullReferenceException and
Exception. Two comment typos fixed.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.1.4 — 2026-11-14

Changes
- SF-185: `DialogView` is a `DockPanel`: the title on top, the buttons at the bottom and the message and details in a `ScrollViewer` (`DialogBody`, vertical bar always shown when it scrolls, `AllowAutoHide="False"`) that sits in the card's right padding. Width: 520 to 760 (was 420 to 560); a dialog with details is at least 720 (style `Border.dialog.withDetails`). The details box scrolls up to 320 (was 260) with the bar always shown. `MainWindow`'s dialog host keeps a 40 margin, so a long dialog stops short of the window edges. Wizards: 880 wide (was 780); the step area of both wizards is a `ScrollViewer` (`WizardBody`), so the buttons stay on screen in a short window.

Verification
- `PopupLayoutTests` (new, 4): long release notes scroll inside a dialog over 700 wide; a long message in a 1000×640 window scrolls and keeps both buttons inside the window; a dialog with details is at least 720 and a short question stays between 520 and 720; the Add wizard is 880 and its Next button is inside a 1000×640 window. Screens checked: the update question with 60 lines of notes, the long message in the small window, the Sync-into-another-solution question, the delete question and both wizard steps.
- `SF.App.Tests` 110 passed.

Commit details

```
Give popups room: wider dialogs and wizards that scroll

Dialogs are 520 to 760 wide (720 with details) and their message and
details scroll with a visible bar while the title and buttons stay put.
Wizards are 880 wide and their step scrolls in a short window.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.1.3 — 2026-11-13

Changes
- SF-184: `QueryFilterGenerator` adds `IQueryFilter<TProps> : IQueryFilter where TProps : PropertyContainer` to the `IQueryFilter` file and makes `QueryFilter.New` return it. `PropertyFilterGenerator` drops `sealed` from `PropertyFilter` and adds `internal sealed class PropertyFilter<TProps> : PropertyFilter, IQueryFilter<TProps>` (constructor only); `PropGenerator` makes `Prop.CreateFilter` build and return it, and `CreateChange` return `IQueryFilter<XProperty>`. `EntityUtilGenerator`/`EntityUtilsMethodSignatures`: `GetChanges` returns `List<IQueryFilter<XProperty>>`. `EntityRepoGenerator`: the repository's `GetChanges` copies the typed list into a `List<IQueryFilter>` for the engine (null when nothing changed, as before). `UpdateValuesBuilderGenerator`: `Set(IQueryFilter<TProps> change)`. `CSharpFile` writes interface inheritance as ` : X, Y` (no generated interface inherited before).
- Nothing in the SQL engine or the repository base classes changes, so the SQL is the same.

Verification
- The reference model regenerated: 1,790 files, of which the utils (246), the containers (246), the repositories and five query files change, in the lines above.
- A copy of the reference solution's sources with the regenerated code: the two business-logic projects that use `GetChanges`, `Set(change)` and `CreateChange` build with 0 errors and 0 warnings, unchanged.
- `SF.Tests` 66 passed with the database tests on (the SQL Server run compiles the generated code and updates through `GetChanges` and `CreateChange`); `GeneratedChangesTests` checks the typed signatures. `SF.App.Tests` 106 passed.
- CI: Windows and Linux passed; the macOS job never got a GitHub runner (two runs, cancelled after 15 minutes each), so the release went out without the macOS tests, at the user's call, with a note in the changelog.

Commit details

```
Type changes by entity: IQueryFilter<TProps>

GetChanges, CreateChange and QueryFilter.New return IQueryFilter<TProps>
and an update's Set(change) takes only its own entity's changes, so a
change of another entity does not compile. PropertyFilter<TProps> adds the
interface to the filter the SQL engine reads; the repository copies the
typed changes into the engine's plain list. Same SQL.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.1.2 — 2026-11-13

Changes
- SF-147: `StoreUtils.GetRoutineTableResultType` skipped every result column whose `IsHidden` was empty, and SQL Server leaves it empty (DBNull, with Microsoft.Data.SqlClient 5.1.1 and 7.1.1 alike) for a column computed from an expression. `Ticker.GetClientBets`, which returns `CAST(0 AS BIGINT) AS [PlatformBetId]` when called with NULLs, lost its only column on Update and its generated `_Result` lost `PlatformBetId`. Now only a column SQL Server marks hidden is skipped: those are the key columns `CommandBehavior.KeyInfo` adds (checked: `SELECT [Name] FROM [Coverage].[Region]` is described as `Name` plus hidden `CountryCode` and `RegionCode`, and a normal call returns one column). An empty `AllowDBNull` reads as nullable instead of throwing. The column building moved to `ComposeRoutineResult(routineName, DataTable)`; `SF.Utils` lets `SF.Tests` see its internals.
- SF-183: `CreateChange(int propertyId, object value)` switches on `(XProp)propertyId` (one `case XProp.Column:` per property) instead of the property name; `Set(IQueryFilter change)` adds the change as it is, without the owner check, so `PropertyFilter.Owner` is gone and `PropertyFilter.cs` and `Prop.cs` generate exactly as in 1.2.0.9.

Verification
- New `RoutineResultTests.OnlyColumnsMarkedHiddenAreSkipped` with SQL Server's description as it comes back for an expression column, a hidden key column and an empty `AllowDBNull`. `GeneratedChangesTests` checks the enum switch and the unchecked `Set(change)`; `GeneratedPagingTests` updates through `GetChanges` and `CreateChange((int)RegionProp.Name, …)` on SQL Server.
- The user updated the reference model with the Debug build and `GetClientBets_Result.PlatformBetId` came back as `long?`.
- `SF.Tests` 66 passed with the database tests on; `SF.App.Tests` 106 passed.

Commit details

```
Keep expression result columns; CreateChange switches on the enum

The schema reader skipped result columns with an empty IsHidden, which is
how SQL Server describes a column computed from an expression, so a
procedure such as Ticker.GetClientBets lost its result columns on Update.
Only columns marked hidden (the key columns KeyInfo adds) are skipped now.
CreateChange takes the property id and switches on the XProp enum, and
Set(change) adds the change without a check.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.1.1 — 2026-11-13

Changes
- SF-182: `UpdateValuesBuilderGenerator` writes `Set(IQueryFilter change)`: it adds the change to the Set values as it is (the filter `Set(prop, value)` would have made), after checking it is a `PropertyFilter` of an Equals condition whose `Owner` is `TProps` (`ArgumentException` otherwise). `PropertyFilterGenerator` gives `PropertyFilter` an internal `Owner` (the property container's type, first constructor parameter) and `PropGenerator` passes `typeof(TProps)` from `Prop.CreateFilter`. `PropGenerator` writes `public static IQueryFilter CreateChange(string propertyName, object value)` on every entity container: a switch with one case per property returning `QueryFilter.New(prop, FilterConditions.Equals, (T)value)`, `ArgumentException` for any other name.
- Nothing that writes SQL changed: the reference model generated before and after differs in the 246 property containers (`CreateChange` added), `UpdateValuesBuilder.cs` (`Set(change)` added), `PropertyFilter.cs` (`Owner` added, one constructor parameter) and `Prop.cs` (that parameter passed).

Verification
- `GeneratedPagingTests` (SQL Server): an update from `RegionUtils.GetChanges` through `Set(change)` and one from `RegionProperty.CreateChange("Name", …)` both write the new name; `Set(StoreProperty.CreateChange(…))` on a Region update throws. New `GeneratedChangesTests.AnUpdateTakesAChangeOfItsOwnEntity` checks the generated code.
- `SF.Tests` 65 passed with the database tests on (one needs its own database); `SF.App.Tests` 106 passed.

Commit details

```
Generate Set(change) and CreateChange for updates from changes

UpdateValuesBuilder.Set(IQueryFilter) takes a change made by GetChanges
or by the new XProperty.CreateChange(name, value), refusing a change of
another entity (PropertyFilter knows its container). Code that set changed
columns in a loop with the old untyped Set now has a typed equivalent.
Same Set clause and SQL.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.1.0 — 2026-11-13

Changes
- SF-180 (what happened): the reference model's Sync went into a solution that used its generated projects from another folder, in a solution folder of its own. The Sync page had picked that solution as "open in an IDE": `RunningIdeScanner` read Visual Studio's command line (WMI), which keeps the solution Visual Studio was started with. Sync then moved the five generated projects out of their own solution's folder into the target's (`MoveProject` moved any project whose solution folder was not the dependencies folder), rewired the references of 22 project files to them and dropped their BOM. Everything was restorable from git.
- SF-180 (target): `RunningIdeScanner`, `RecentSolutionsReader` and the `System.Management` package are removed, with COM interop in the app. `TargetSolutionFinder` orders the solutions synced before (most recent first), then the ones near the model file (the nearest first); `FindSuggested` picks the first of those, otherwise none. The Sync page suggests it and says "Synced …" or "Near the model file".
- SF-180 (confirmation): a Sync (not a preview) into another solution than the model was last synced into, or, for a model never synced, into a solution whose folder does not have the model file, asks "Sync into another solution?" with both paths.
- SF-180 (safety, also on the command line): a generated project of the solution outside the solution's folder is used where it is (`ProjectsOutsideSolution` in the report and the CLI summary): never moved, no project file outside the solution's folder is written (no references added or rewired there), and `RemoveStaleFiles` deletes nothing in it. Moving projects inside the solution's folder when the dependencies folder changes works as before. Project files Sync edits keep their BOM.
- SF-181: the update question shows a short message and the release notes in a details box (`DialogViewModel.Details`/`DetailsTitle`, scrolling, 260 px at most); `ReleaseNotes.Summarize` joins the lines a paragraph or list item was wrapped over, starts list items with "•", keeps headings on their own line and shows a link as its text.

Verification
- `SolutionSyncTests.AnotherSolutionsGeneratedProjectsAreUsedWhereTheyAre` rebuilds the production case: a shared solution synced, a second solution with those projects in a folder named after the shared one and its own BOM project file referencing them; the Sync into the second moves nothing, creates nothing, changes no project file (bytes and BOM equal), deletes nothing in the shared projects; the shared solution still syncs normally. `AProjectFileWithABomKeepsIt`.
- `EngineUnitTests`: the list order (synced, then nearest), nothing suggested five folders up, `IsModelInSolutionFolder`. App: the suggestion (near, then last synced), the confirmation (Cancel writes nothing, Sync goes ahead, a preview never asks), the question for a solution away from the model; the update question's notes box with the 1.2.0.8 release text, screenshotted.
- `SF.Tests` 64 passed with the database tests on; `SF.App.Tests` 106 passed.

Commit details

```
Never move another solution's projects; pick the right Sync target

Sync used a generated project outside the solution's folder by moving it
into the solution and rewiring every reference to it. Such projects are
now used where they are: never moved, their project files never changed,
nothing deleted in them; project files keep their BOM. The Sync page no
longer guesses a solution open in an IDE (Visual Studio's command line
keeps the solution it was started with): it suggests the solution last
synced, then the one nearest the model file, and asks before a Sync into
another solution. The update question shows the release notes in their
own box.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.0.9 — 2026-11-13

Changes
- SF-179: the generated `NavProps<TProps>` implements `IEnumerable<NavProp>` (`GetEnumerator` over its items, plus the explicit non-generic one), so `new NavProps<CustomerProperty> { CustomerNavProperty.Orders }` compiles. Production code written for the old API used `new NavProps<XNavProperty> { ... }` in 71 places; with this it only needs the type argument changed.
- `CSharpFile.MemberSignature` writes each modifier with its own trailing space and nothing for `AccessModifiers.None`, so an explicit interface member has no modifier and no stray space. No existing member used `None`: the rest of the generated code is byte-identical.

Verification
- The Coverage model and the reference model generated with 1.2.0.8 and with this version: only `<Root>.Query/Query/NavProps/NavProps.cs` differs, by the interface and the two methods.
- `SF.Tests` 64 passed with the database tests on (the quoted-names test skips without its database); `GeneratedPagingTests` now also compiles and runs `ByPKAsync(..., new NavProps<RegionProperty> { RegionNavProperty.Stores })` against SQL Server and checks the stores are loaded. New `GeneratedNavPropsTests.NavPropsOfAContainerIsACollection` checks the generated declaration.

Commit details

```
Let NavProps<T> take a collection initializer

The generated NavProps<TProps> implements IEnumerable<NavProp>, so
new NavProps<CustomerProperty> { CustomerNavProperty.Orders } compiles,
as code written for the old query API did with NavProps<XNavProperty>.
The C# writer writes no access modifier for explicit interface members.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.0.8 — 2026-11-13

Changes
- SF-178 (1): the CHANGELOG heading said 1.2.0.6 while VERSION was 1.2.0.7, which would have stopped the release tag. The cause: every change set bumps VERSION, but the CHANGELOG section kept the number it was written with, and only release.yml (at tag time) compared them. The heading is now `## 1.2.0.8`, and `ReleaseFilesTests.TheChangelogHasASectionForTheCurrentVersion` fails on every test run (locally and in CI) when the newest CHANGELOG section is not VERSION's, naming the heading to rename.
- SF-178 (2): updates are signed. release.yml signs `SHA256SUMS.txt` with the private key in the `UPDATE_SIGNING_KEY` secret (`openssl dgst -sha256 -sign`, ECDSA P-256) and publishes `SHA256SUMS.txt.sig`; before publishing it verifies that signature against `App/SF.App/Packaging/update-signing-key.pem`, so a missing or wrong key stops the release. The app embeds that public key (`UpdateSignature`) and installs a download only when the checksums' signature matches it; a release without the signature is offered as a page only. Nothing beyond the checksums is downloaded when the signature fails.

Verification
- `dotnet build SF.slnx -c Release`: no warnings. `SF.App.Tests` 102 passed and `SF.Tests` 60 passed (the database tests skip locally, as before; CI runs them on Linux).
- New tests: an update signed with another key, checksums changed after signing and a missing signature all fail with nothing changed; a signature made by openssl is read; the release key is built in and is what the installer trusts; a release without `SHA256SUMS.txt.sig` cannot be installed in place. The changelog test was seen failing with the old heading.
- The release key pair signed and verified with openssl, including with the public key file in CRLF.

Commit details

```
Sign updates and keep the changelog heading on VERSION

The release workflow signs SHA256SUMS.txt (ECDSA P-256, key in the
UPDATE_SIGNING_KEY secret) and checks the signature against the public
key built into the app; the app installs an update only when the
signature matches. A test fails whenever the newest CHANGELOG section is
not the version in VERSION.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.0.7 — 2026-11-13

Changes
- SF-177: CI failed for the push of 1.2.0.3 to 1.2.0.6 in the UI tests on Linux and macOS (Windows passed; the engine tests, including the SQL Server paging test, passed everywhere). The job logs need a GitHub sign-in, so the causes come from the code:
  - **macOS:** `AReleaseDownloadCanUpdateItselfButABuildFromTheSourceCannot` asked `InstallLocation.Find` for the current system since 1.2.0.6, which on macOS expects an `.app` bundle around the program; the test checks a program in a plain folder. It now asks for the Windows or the Linux layout (the macOS bundle has its own test).
  - **Linux:** `WhenAFileCannotBeReplacedTheOthersArePutBack` and `ARunningProgramIsReplacedByRenamingIt` were Windows-only and skipped elsewhere, and CI's Linux job fails on a skipped test (`xUnit.FailSkips`). Both run on every system now: the replacement is blocked by a file open without sharing on Windows and by a read-only left-over `LICENSE.sf-old` folder on Linux and macOS; the running program is a copy of `cmd.exe` on Windows and of `sleep` on Linux and macOS (which also rename and delete a running program, so the clean-up succeeds there at once).

Verification
- `dotnet test SF.slnx -c Release -- xUnit.FailSkips=true` with the database tests on (Windows): `SF.Tests` 63 passed, `SF.App.Tests` 103 passed, none skipped. The Linux and macOS branches run only in CI.

Commit details

```
Run the update tests on Linux and macOS too

The folder-layout test asks for the Windows or Linux layout instead of
the current system (macOS expects a bundle). The roll-back and
running-program tests no longer skip outside Windows, which CI's Linux
job counts as failures.

Bump version to 1.2.0.7.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.0.6 — 2026-11-12

Changes
- SF-176: the full code review of 1.2.0.3 to 1.2.0.5 (user, 2026-11-12: "full code review and test again", then "Fix all 7"; the eighth, the 1.2.0.4 notes' walk result, was filled in when the walk finished).
  - **Cancel cannot be ignored any more.** Cancel and the start of the file swap go through one atomic state (`UpdateCancellation`): either the update stops with the app unchanged, or Cancel says "Too late to cancel: the files are being replaced." The installer reports when the swap starts (`UpdateProgress`, stage `Replacing`; the download percentage is stage `Downloading`) and the About page hides Cancel then (`UpdatesViewModel.CanCancel`). Before, a Cancel clicked after unpacking said "Cancelling the update…" and the app restarted as the new version anyway.
  - **An update in progress is left alone by another copy of the app.** The download folder holds a lock file, open and unshared, for the whole update (`.sharpfactory-update/.lock`; on Linux and macOS .NET takes an advisory lock for that). A second copy's clean-up when it starts skips a locked download folder, and its own update stops with "Another copy of the app is updating this folder right now." Before, it deleted the first copy's download.
  - `InstallLocation.Find` takes the system (`AppPlatform`: Windows, Linux, macOS) instead of deciding Windows or Linux itself, so all three layouts are tested on every system.
  - `WindowAppHost` moved next to the window (`Views`), so the services no longer depend on a view.
  - The update check's `IOException` catch is gone: `HttpClient` reports a connection lost while reading the answer as `HttpRequestException`, which was already handled.
  - Tests: the paging test also checks the total of a paged query with a to-many navigation property (25 records, 3 pages); the app tests use the engine tests' `TestFolder` (linked; `Fixtures` moved to its own file) instead of a copy.
  - The 1.2.0.4 notes' verification has the walk's result: no paged read fails any more.
  - From the second full review (user, 2026-11-12: "fix the two minor issues"): `CHANGELOG.md` has the 1.2.0.6 section the Release workflow needs before a tag, for users: regenerate (paged reads were broken in 1.1.8.8), automatic updates, the command line in the app downloads, the fixes since 1.1.8.8, and the downloads table with `SHA256SUMS.txt`. The install stage is a type (`UpdateProgress`) instead of the progress value 101 sent with the download percentage.
- Tests: `UpdateTests` +5 (39): each system's program name, an update in progress left alone by another copy, Cancel and the swap cannot both win, a cancelled update stops before replacing anything, the swap is reported once Cancel no longer works; Update now also checks that Cancel is gone after the swap.

Verification
- `dotnet test SF.slnx -c Release` with the database tests on: `SF.Tests` 63 passed, `SF.App.Tests` 103 passed, none skipped. 0 build warnings.
- Against the reference solution (outside the repository), with the 1.2.0.6 command line: the current reference model (it gained `Trader.BettingEventProfile.SapMarketControl` today) generates 1,790 files that differ from the published 1.1.9.8's output only in `RepositoryBase.cs` (the paging fix); the test model (1,424) and Coverage (174) the same. Against the reference code: 374 identical, 719 changed by the query redesign, 436 renamed enum files, 261 new containers, 3 retired, as before. A re-sync changes 1 file, a fresh sync is identical, both compile with 0 warnings. SchemaCheck: 0 differences on the test model. The 16 business-layer cases: byte-identical results and identical SQL.
- Paired benchmark, reference code against 1.2.0.6 code, 16 real queries, two sessions (results byte-identical in both): CPU per call -12.4% (11 queries less, none more), memory per call -67.0% (12,034 KB to 3,967 KB), garbage collections -54.5%, wall-clock -22.3% (9 faster, none slower). The last benchmark (1.1.9.5) had CPU -7.1%, memory -65.1%, wall-clock +4.7%.
- The real-package check again (outside the repository): a published single-file 1.2.0.3 in an install folder updated itself from a local feed on `127.0.0.1` to a throwaway test build stamped 9.9.9.9 (a made-up version, higher than any release, built only for this check); the bundled `sharpfactory.exe --version` then printed `sharpfactory 9.9.9.9`.

Commit details

```
Make Cancel atomic and protect an update in progress

Cancel and the start of the file swap share one atomic state, and
Cancel is hidden once the swap starts. The download folder holds a
lock so another copy of the app leaves it alone. Find takes the
platform; WindowAppHost moves to Views; the app tests share TestFolder.
The install stage is a type instead of progress value 101, and
CHANGELOG.md has the 1.2.0.6 section for the next release.

Bump version to 1.2.0.6.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.0.5 — 2026-11-12

Changes
- SF-175: automatic updates (user, 2026-11-12: "it should check automatically once a day, it should check on button click inside the about tab and should update once the user accepts").
  - **The check:** once the window is up, and every hour while the app is open, the app asks GitHub for the latest release (`api.github.com/repos/TheSharpFactory/SharpFactory/releases/latest`, which never returns drafts or pre-releases) when the last successful check was a day ago or more. The request sends only `User-Agent: TheSharpFactory/<version>`. A failed automatic check says nothing and is tried again later. The About page has **Check for updates** and a "Check for updates once a day" box (`AppSettings.CheckForUpdates`, on by default; `LastUpdateCheck` holds the time of the last successful check).
  - **The question:** "An update is available", with the release text shortened to plain text (`ReleaseNotes.Summarize`: what comes before its Downloads section, at most about 700 characters), and **Later** or **Update now**. An automatic check never interrupts a dialog, a wizard or a running Sync: it asks at the next hourly tick. Nothing is downloaded before **Update now**.
  - **The install:** asks about unsaved changes first, then downloads this system's package into `.sharpfactory-update` next to the app, checks it against the release's new `SHA256SUMS.txt` (`release.yml` now publishes it), unpacks it (.zip, or .tar.gz on Linux), renames each file and folder it replaces (the app, `sharpfactory`, the licenses; on macOS the whole `TheSharpFactory.app`) to `*.sf-old`, moves the new ones in and starts the new version with the model file that was open. A running program cannot be overwritten on Windows but can be renamed, which is what makes this work. The new version deletes the `*.sf-old` files when it starts (trying again for a few seconds while the old one exits). If a step fails, the files already moved are put back and the user is told; if even that fails, the user is told to download the release again. **Cancel** on the About page stops the download; the app stays as it was.
  - **Where it cannot update itself** (a build from the source, a renamed program, a folder it cannot write to, macOS running the app from its temporary copy, a release without checksums or without this system's download), it offers to open the release page instead.
  - The comment that the app "connects to nothing but the database" now says it also connects to GitHub for the update check; the close message while busy says "A model build, Sync or update is running".
- Tests: `UpdateTests` (34): reading GitHub's answer (versions, downloads, https only, errors, a dropped connection, the User-Agent), the once-a-day rule, the release text, the checksums file, where the app runs from (Windows/Linux layout, the macOS bundle and its temporary copy, a build from the source), the zip and tar.gz installs, a damaged download, a dropped download, a download without the program, putting the files back when one cannot be replaced (Windows), replacing a running program (Windows), and in the headless app: up to date, Later, a failed check, the daily rule and the check box, not interrupting a dialog, Update now with the restart, unsaved changes asked first, a failed update, Cancel, and the release page offer. No test uses the network (a fake HTTP handler answers).
- Code review (two rounds, 10 findings, all fixed): the swap and the clean-up take the folder's list before changing it; dropped connections and the time limit while reading become messages ("Nothing was changed"); Cancel; a failed roll-back says so; the running-program test waits for the clean-up; code rules (`var`, verb-first names); the release-text summary moved to `ReleaseNotes`.

Verification
- `dotnet test SF.slnx -c Release` with the database tests on (`SHARPFACTORY_TEST_EDMJ`, `SHARPFACTORY_QUOTED_NAMES_DB`, `SHARPFACTORY_DOCS_DB`): `SF.Tests` 63 passed, `SF.App.Tests` 98 passed, none skipped. 0 build warnings.
- End to end outside the repository: a published single-file 1.2.0.3 build in an install folder and a 9.9.9.9 package (made like `release.yml` makes them) served from `127.0.0.1` with a real HTTP client: the app found 9.9.9.9, downloaded and checked the 84 MB zip against a `sha256sum` file, and swapped the folder; the bundled `sharpfactory.exe --version` then printed `sharpfactory 9.9.9.9`. Not run: starting the new version (it opens the app window), macOS and Linux, and the real GitHub check (it needs a release made after this change).

Commit details

```
Check for updates and update the app in place

Once a day (and from the About page) the app asks GitHub for the latest
release; after the user accepts it downloads the package, checks it
against the release's SHA256SUMS.txt, swaps the files by renaming the
running ones and restarts. Where it cannot update itself it offers the
release page. release.yml publishes SHA256SUMS.txt.

Bump version to 1.2.0.5.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.0.4 — 2026-11-12

Changes
- SF-174: **every paged read in the generated code failed on SQL Server** with `InvalidOperationException: Invalid attempt to read from column ordinal '0'. With CommandBehavior.SequentialAccess, you may only read from column ordinal 'N' or greater.` The generated readers are sequential (`CommandBehavior.SequentialAccess`), so columns must be read left to right, and a paged read returns the total row count in the last column; `RepositoryBase.MaterializeEntityResult` read that column before the first row's own columns. It now reads the first row, then the total, then the other rows. Found by the full repository walk of the reference model against its test database (937 paged reads failed, with and without the total and with every navigation property; the reference code read them all). The walk of 1.1.4.5 was clean; the first commit in the repository (1.1.8.7) already had it, so the published 1.1.8.8 has it. Of the 1,790 files generated for the reference model only `RepositoryBase.cs` changes (5 lines); the SQL text and parameters are unchanged.
- Tests, so it cannot come back:
  - `GeneratedPagingTests.APagedReadReadsTheRowBeforeTheTotalCount` (runs everywhere): the generated readers are sequential and `MaterializeEntityResult` reads the first row before the total.
  - `GeneratedPagingTests.PagedReadsWorkOnSqlServer` (with `SHARPFACTORY_TEST_EDMJ`; in CI's Linux job, where a skip fails the build): compiles the code generated for the Coverage model with a small program (`Fixtures/PagingRunner/Program.cs.txt`) and pages through rows it adds to `Coverage.Region` and `Coverage.Store` (and deletes): with and without the total, the last page, a to-many and a to-one navigation property, sync and async. Until now no test ran generated code against a database.
  - Both fail on the old template (the database test with exactly the error above) and pass now.
  - `GeneratedResultListTests.AResultListIsCreatedOnItsFirstRow` checks the new loop instead of the old `do/while`.
  - TESTING.md says what the database paging test needs and that it writes (and deletes) `'ZZ'` rows.

Verification
- `dotnet test Tests/SF.Tests/SF.Tests.csproj -c Release` with `SHARPFACTORY_TEST_EDMJ` set: 63 passed, none skipped.
- The full repository walk of the reference model against its test database, the fixed code against the reference code: of 7,879 operations, no paged read fails any more (937 did in 1.2.0.2). 7,337 give the same result; 347 that threw in the reference code now work (the SF-121 and SF-122 fixes); 187 differ only in the async task type the walk prints (the await pass-through); 6 paged reads with navigation properties on the very large `Grading.PeriodSummary` table that the reference code rejected ("Incorrect syntax near ORDER") now run and hit the 30-second timeout; 1 paged read hits a column missing from the test database, as other reads do in both runs.

Commit details

```
Read the first row before the total count in paged reads

The generated readers use CommandBehavior.SequentialAccess, so the
total row count in the last column has to be read after the row's own
columns. Every paged read threw on SQL Server. Adds a test that
compiles the generated code and pages through it on a real database.

Bump version to 1.2.0.4.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.0.3 — 2026-11-12

Changes
- SF-173: every app download includes the command line (user, 2026-11-12: "CLI should be deployed with the desktop app. always"). `release.yml` copies `sharpfactory.exe` (Windows) or `sharpfactory` (Linux, macOS), from the same build and the same version, next to `TheSharpFactory` in each app download. On macOS it is `TheSharpFactory.app/Contents/MacOS/sharpfactory`, marked executable like the app. The app's `licenses` folder now covers the packages of both programs. The separate `sharpfactory-cli-*` downloads stay, for build servers that don't want the app.
- This comes before automatic updates: the updater will replace both programs together.

Verification
- The workflow's publish step, run locally into a scratch folder for all five systems: each app download holds `TheSharpFactory`, `sharpfactory`, `LICENSE`, `THIRD-PARTY-NOTICES.md` and `licenses`; the macOS bundle has both programs in `Contents/MacOS`; the bundled `sharpfactory.exe` is byte-identical to the one in `sharpfactory-cli-win-x64.zip` and runs from the app folder (`--version`, usage); every package in the command line's `licenses/INDEX.txt` is also in the app's. Each app download grows by the size of the command line, about 33–35 MB (now 80–84 MB).
- No code changed.

Commit details

```
Ship the command line in every app download

The release workflow copies sharpfactory next to the app in each
app download (inside the .app bundle on macOS) and collects the
licenses of both programs. The separate command-line downloads stay.

Bump version to 1.2.0.3.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.0.2 — 2026-11-12

Changes
- SF-172: Sync is right under Home in the navigation rail (Home, Sync, Models, Layers, Settings, Documentation, About). Home and Sync are the pages used most: open the model file, Update it on Models (where opening a file lands), then Sync. Sync stays off until a model file is open, as before.
- Tests: `SyncIsRightUnderHomeInTheRail` checks the order in the rail and that Sync still needs an open model file.

Verification
- `dotnet test SF.slnx -c Release`: `SF.App.Tests` 60 passed, `SF.Tests` 58 passed (database tests skip locally). 0 build errors.

Commit details

```
Put Sync right under Home in the navigation rail

Home and Sync are the pages used most, so Sync moves up from fifth
to second place in the rail.

Bump version to 1.2.0.2.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.0.1 — 2026-11-12

Changes
- SF-171: four fixes from the UI review (items 9, 10, 11 and 13).
  - **Sync counts (9):** a zero added, changed or deleted count is a plain grey pill. Only a count above zero is green, amber or red (`SyncPageViewModel.HasAdded`, `HasChanged`, `HasDeleted`).
  - **Message signs (10):** a warning (the Delete model question) shows an amber sign, an error a red one. `DialogViewModel.HasSign` is replaced by `HasErrorSign` and `HasWarningSign`.
  - **Status line (11):** the message clears when the model goes from saved to unsaved, so "Opened" or "Saved" no longer sits next to the unsaved-changes dot. Every message is set after the change it reports, so "Added model", "Deleted model" and "Updated model" still show.
  - **Cleanups (13):** the `badge` style was the same as `pill` and is gone (the Models kind label uses `pill`). The added, changed and deleted colours are one set of rules for pills and Sync's status chips. The Layers column header is one control (`LayerTableHeader`) used by both tables. A wrong comment in Settings is corrected. Settings' "Names this gives" stays: it shows the result while you type the root namespace.
- Tests: `UiReviewFixesTests` (5): grey zero counts, amber and red signs, the status line clearing, a message about the change itself staying, and the merged styles giving the same colours as before.

Verification
- `dotnet test SF.slnx -c Release`: `SF.App.Tests` 59 passed, `SF.Tests` 58 passed (database tests skip locally). 0 build errors.

Commit details

```
Grey zero Sync counts, amber warning sign, clear stale status

From the UI review: a zero added/changed/deleted count on Sync is a
plain pill; a warning question shows an amber sign and an error a red
one; the status line clears when the model gets unsaved changes. Also
merges the duplicate badge/pill and chip colour styles and shares the
Layers column header.

Bump version to 1.2.0.1.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.2.0.0 — 2026-11-12

Changes
- SF-170: the Sync page's solution list follows the settings. This replaces the 1.1.9.8 settings copy (SF-168, item 6), which only stopped the crash.
  - **The bug:** the list was built once per scan. Each row's "Synced" date was fixed then, and nothing rebuilt the list after a Sync. A Sync left the badge saying "Synced 3 days ago", and a solution the Sync had just created was not in the list, until a refresh. The 1.1.9.8 fix had also left a stale date when a Sync finished during a scan.
  - **The fix:** the background job only does the slow searches (open IDEs, the IDEs' recent lists, the solutions near the model file) and never reads the settings. The list is built on the UI thread, where the settings change, from those searches and the settings as they are now. That happens when a scan ends, and again right after a Sync records its target. Choosing the same solution again while the list is rebuilt is no new target, so the Sync's report stays.
  - `TargetSolutionFinder.Find` has an overload that takes the near-model list. `AppSettingsStore.Copy` is gone.
- Tests: `ASyncShowsInTheSolutionListAtOnce`, which fails on 1.1.9.9, and `ASyncDateRecordedAfterTheScanIsShownWhenTheListIsBuilt`.

Verification
- `dotnet test SF.slnx`: `SF.Tests` 58 passed, `SF.App.Tests` 54 passed (database tests skip locally). `dotnet build SF.slnx`: 0 errors.

Commit details

```
Rebuild the Sync page's solution list when the settings change

The list was built once per scan, so a Sync left its "Synced" date
stale and a solution it created out of the list until a refresh. The
scan now only searches (off the UI thread, without the settings); the
list is built on the UI thread from the settings as they are, after
each scan and after each Sync.

Bump version to 1.2.0.0.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.9.9 — 2026-11-12

Changes
- SF-169: the schema-reader log rolls over at 150 KB instead of 1 MB (`IOUtils.LogFileMaxBytes`), so each file opens quickly in Notepad. Five files are still kept per model and source.

Verification
- `SF.Tests` 59 passed; `SchemaReaderLogsAppendAndRollOver` checks the rollover against `LogFileMaxBytes`.

Commit details

```
Roll the schema-reader log over at 150 KB

A 1 MB log is slow to open in Notepad; 150 KB files open at once. Five
files are still kept.

Bump version to 1.1.9.9.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.9.8 — 2026-11-12

Changes
- SF-168: three fixes from the code review of 1.1.9.7 (items 8, 6 and 4).
  - **Schema-reader logs roll over (item 8).** `IOUtils.WriteLog` replaced the whole file on every call, so only the last entry per model and source survived. The file name was fixed at process start from the date and the minute, with no hour, so sessions an hour apart overwrote each other. It now appends a dated entry to `<model>Logs\<source>\log.txt`. Past 1 MB the file rolls over (`log.txt` becomes `log.1.txt`, and so on), and 5 files are kept (`LogFileMaxBytes`, `LogFilesKept`).
  - **The Sync page's scan works on a copy of the settings (item 6).** The background solution scan read the shared `AppSettings.SyncTargets` while a Sync that finished meanwhile added to it on the UI thread ("Collection was modified", an empty solution list). `FindTargetsJob` now takes `AppSettingsStore.Copy(settings)` on the UI thread.
  - **String IN lists on nvarchar and nchar columns are Unicode literals (item 4).** The generated SQL engine wrote IN / NOT IN strings as `'value'`. Against an nvarchar or nchar column, characters outside the database's code page became `?` and matched nothing. For those two column types the values are now `N'value'`; every other column's SQL is unchanged. In the generated `Database.cs` / `DatabaseSelect.cs`: `AppendQuoted(value, unicode)` and `WriteConditionWhenIsArray(..., prop)`.
- Tests: `SchemaReaderLogsAppendAndRollOver`, `ACopyOfTheSettingsDoesNotChangeWithTheOriginal`, `StringInListsOnUnicodeColumnsAreUnicodeLiterals`.

Verification
- The 1.1.9.8 CLI (published like the release workflow) synced a copy of a real model's generated code: only `Database.cs` and `DatabaseSelect.cs` changed. A read-only probe against a local test database sends `[PlayerName] IN (N'Malla',N'O''Neil',N'Łukasz')` for an nvarchar column and `[Alias] IN ('Hector','O''Neil')` for a varchar column, with the expected rows.
- `dotnet test SF.slnx`: `SF.Tests` 59 passed, `SF.App.Tests` 52 passed (database tests skip locally). `dotnet build SF.slnx`: 0 errors.

Commit details

```
Roll over schema logs, copy settings for the scan, N'' for nvarchar IN

Code review fixes: the schema reader's log replaced itself on every
write, so it now appends and rolls over at 1 MB (5 files kept); the Sync
page's background scan read the settings while a finished Sync changed
them, so it gets a copy; string IN lists on nvarchar and nchar columns
are written as N'...' so no character is lost to the code page.

Bump version to 1.1.9.8.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.9.7 — 2026-11-12

Changes
- SF-167: generated result lists are created on their first row, and a to-one navigation property's list is sized by its parent's row count.
  - **First row:** every result set's list used to be created at 500 (or the TOP, page size, or 1 for key lookups) before any row was read, so an empty result set cost a 4 KB array that was thrown away. `MaterializeEntityResult` now reads the first row before creating the list, and returns `null` without allocating when there is none. A list that gets rows starts at the same capacity as before.
  - **To-one sizing:** a to-one navigation property (one-to-one or many-to-one) returns at most one row per row of its parent result set, and the parent is always read first. Its list now starts at the parent's row count (1 for a key lookup) instead of 500, with the same 10,000 cap, and never grows. The to-one decision is the one `PopulateNavProperties` already makes (assigned rather than added to a list).
  - **How:** `GetNavPropMaterializers` (protected, overridden by each repository) and `ComposeNavPropMaterializers` (internal) fill the materializer array directly and record each to-one result set's parent; `MaterializeResult` uses the parent's row count. The temporary list of materializers is gone. The code writer has `Do()` / `DoWhile(condition)` for the loop.
- SQL text and parameters are byte-identical; results are unchanged. The signature of the protected `GetNavPropMaterializers` changes; hand-written partial classes are not affected.
- Tests: `AResultListIsCreatedOnItsFirstRow`, and `ToOneNavigationPropertiesAreTheOnesThatAreAssigned` (every generated repository of the Coverage model: each navigation property marked to-one is exactly one that `PopulateNavProperties` assigns). Both fail on 1.1.9.6's generator.

Verification
- Measured on a real business layer's queries against a local test database (paired benchmark outside the repository, 5 sessions plus swapped, A/A and single-query checks; results byte-identical in every run): 112 KB less per call for a 35-navigation-property query (17 of its 36 result sets empty, 22 to-one), 32 KB for two 9-property queries, 16 KB for three queries with nested navigation properties; queries without navigation properties are unchanged. CPU over the 16 queries: +0.3% and +0.4%, no measurable change.
- The 1.1.9.7 CLI (published like the release workflow) synced a copy of that generated code: 191 files changed, the same code as the measured prototype (only comment wording differs), results byte-identical to 1.1.9.6 and the same memory per call.
- `dotnet test SF.slnx`: `SF.Tests` 56 passed, `SF.App.Tests` 52 passed (database tests skip locally). `dotnet build SF.slnx`: 0 errors.

Commit details

```
Create result lists on the first row, size to-one lists by the parent

Every result set's list was created at 500 before a row was read, so an
empty result set cost a 4 KB array. Lists are now created on the first
row, at the same capacity. A to-one navigation property returns at most
one row per parent row, so its list starts at the parent's row count.
Same SQL and results; 16-112 KB less per call for queries with
navigation properties.

Bump version to 1.1.9.7.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.9.6 — 2026-11-12

Changes
- SF-166: generated async methods that only hand a call on return the inner `Task` instead of awaiting it. Each such method used to cost one async state machine per call (one heap object of about 140 bytes, plus a resume step when the result came back), with no work of its own to do after the `await`.
  - Changed (625 methods in a 270-table test model): `ByPKAsync`, `ByIdAsync`, `ByUK*Async`; the base classes' `ToListAsync`, `TopAsync`, `SelectQueryAsync` (base and navigation-property override), `SelectSingleAsync(NavProps<T>)`, `CreateAsync`, the four `UpdateAsync`, `UpdateOrCreateAsync`, `DeleteAsync(query)`, `DeleteAnyAsync`, `UpdateOptimisticEntityAsync`, `StoredProcedureAsync`, `FunctionAsync`, `SequenceAsync` and each sequence's method; the engine's `Database.SelectAsync`, `InsertAsync`, `UpdateAsync`, `DeleteAsync`, `FunctionAsync`, `SequenceAsync`, `StoredProcAsync`, the three `GetStore*Async`, and `SelectQuery`/`DeleteQuery`/`FunctionQuery.ExecuteAsync`.
  - Kept async: every method that does work after its `await` (`DeleteBy*Async`'s `> 0`, `SelectSingleAsync`'s row checks, `SelectManyAsync`, `First`/`Single` and their `OrDefault` forms, the entity insert/update helpers, stored-procedure wrappers, `SqlExecute`).
  - The code writer has a new `MethodDeclaration.SkipAwait`: an async method declared with it is written without the `async` keyword, and `GenerateCall(true)` writes a call without `await`. The repository generator decides which methods use it.
- SQL text and parameters are byte-identical. The public API is unchanged: `async` is not part of a method's signature, so interfaces, hand-written partials and mocks compile as they are.
- One behaviour difference: an exception thrown before the database call (while building the query) now comes out of the method call instead of out of the `await`. Code that awaits on the same line sees no difference. Database errors (timeouts, deadlocks, connection failures) still come out of the `await`, from `SqlExecute`, which stays async.
- Tests: `AsyncMethodsThatOnlyHandACallOnReturnTheTask` (named methods on both sides of the line) and `NoGeneratedAsyncMethodOnlyReturnsAnAwaitedCall` (every generated async method of the Coverage model). Both fail on 1.1.9.5's generator.

Verification
- Measured on a real business layer's queries against a local test database (paired benchmark outside the repository, 2 sessions plus a 3-session recheck, results byte-identical): every async query allocates 430–680 bytes less per call (4–6% for key lookups and short lists, under 1% for large results); the synchronous control query is unchanged. CPU and wall-clock differences were below what the machine can measure.
- The 1.1.9.6 CLI (published like the release workflow) synced a copy of that generated code: 255 files changed, byte-identical to the hand-made copy that was benchmarked and parity-checked. A scan of the business layer found nothing that behaves differently: its generated async calls are awaited where they are made, except two fire-and-forget updates whose only code before the database call is `Query.Prepare()`, which returns a field.
- `dotnet test SF.slnx`: `SF.Tests` 54 passed, `SF.App.Tests` 52 passed (database tests skip locally). `dotnet build SF.slnx`: 0 errors.

Commit details

```
Return the inner task from pass-through async methods

Generated async methods that only hand a call on (ByPKAsync, ToListAsync,
the engine's SelectAsync and others) awaited it, costing an async state
machine per layer per call. They now return the inner task: 430-680 bytes
less per async query, same SQL, same public API. Methods that do work
after the await keep it. The code writer gets SkipAwait for this.

Bump version to 1.1.9.6.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.9.5 — 2026-11-10

Changes
- SF-164: `BACKLOG.md` matches what happened when the project went public. Sprint proposals are built from the backlog, and five rows still said "Open" or "Ready, not run yet" for finished work:
  - SF-007 (source control): Done in 1.1.8.7, a fresh public repository `TheSharpFactory/SharpFactory` seeded from the cleaned code; `.gitignore` in place, no binaries or `.vs` tracked.
  - SF-040 (download address): Done in 1.1.8.8, the website's Download button goes to the latest release (website 1.0.0.4).
  - SF-041 (release packaging): Done in 1.1.8.8, the Release workflow published `v1.1.8.8` with all ten downloads.
  - SF-099 (CI on three systems): Done in 1.1.8.8, green on GitHub at 1.1.8.8 and 1.1.8.9.
  - SF-112 (addresses for the website): Done in 1.1.8.8, the website links to the repository, Issues, Discussions and the latest release.
- The versioning rule's stale `WPF/SharpFactory/Versionable.cs` path was already replaced in 1.1.9.1 (SF-160: `VERSION` is the only place to edit).

Verification
- The facts come from the product owner's check of GitHub's public API and the live website (2026-11-10) and match this project's own records (the 1.1.8.8 release and CI runs, SF-158, SF-159). `git ls-files` lists no `.vs`, `bin`, `obj`, `.dll` or `.exe` entries.
- Backlog only: no code changed.

Commit details

```
Bring the backlog up to date

Five rows still called finished work open or not run yet: the public
repository, the download address, the release workflow, CI on three
systems and the addresses for the website. They are marked done with
what was done.

Bump version to 1.1.9.5.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.9.4 — 2026-11-10

Changes
- SF-163: the About page links to the releases and to the issue tracker, so a user who hits a problem has a way from the app to the release notes and to a bug report. Next to "thesharpfactory.com" there are now "Releases" (`https://github.com/TheSharpFactory/SharpFactory/releases`, tooltip "Release notes and downloads on GitHub") and "Report an issue" (`.../issues`, tooltip "Report a problem or ask for a feature on GitHub"), in the same link style with the external-link icon, on one row. `AboutPageViewModel` has the two `Uri` properties next to `Website`.
- The links open the browser only when clicked: the app still makes no connection except to the database, and there is no update check. SF-112's description says so.
- Test: `H1_H2_DocumentationAndAbout` checks the three links' addresses.

Verification
- UI review: three judges graded the headless screenshot of the About page. Round 1: Look 8/8/8, Usability 8/8/7, Comfort 8/7/8, Appeal 7/8/7, all signed off; two asked for more room between the links and above the row (gap 20 -> 28 px, 4 px above), which round 2 has. One asked to rename "Releases" to "Release notes"; kept, because the page holds the downloads as well and matches GitHub's own name (the tooltip says "Release notes and downloads"). Round 2: Look 9/9/8, Usability 8/8/8, Comfort 9/9/8, Appeal 8/8/7, all "keep" and signed off, the third judge agreeing with "Releases".
- `SF.App.Tests` 52 passed (database tests skip locally). `dotnet build SF.slnx`: 0 errors, 0 warnings.

Commit details

```
Link the About page to the releases and the issues

A user who hits a problem had no way from the app to the release notes
or the issue tracker. The About page links to both next to the website,
in the same style; they open the browser only when clicked.

Bump version to 1.1.9.4.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.9.3 — 2026-11-10

Changes
- SF-162: the macOS first-run instruction is correct for current macOS. Since macOS 15 (Sequoia), right-click → Open no longer gets an unsigned app past Gatekeeper: the user opens the app once (macOS refuses), then chooses **Open Anyway** in System Settings > Privacy & Security. Right-click → Open still works on macOS 14 and earlier. `README.md` (Releases), `CHANGELOG.md` (the 1.1.8.8 downloads paragraph) and the comment in `.github/workflows/release.yml` say so; SF-102's description too.
- The published 1.1.8.8 release page on GitHub still has the old sentence: editing `CHANGELOG.md` does not change a published release. The next release's text comes from the corrected file.

Verification
- No other place in the repository gives the old instruction (searched for "right-click" and "Control-click"; only the release-notes history has it).
- `.github/scripts/release_notes.py 1.1.8.8` extracts the corrected paragraph.

Commit details

```
Correct the macOS first-run instruction

Right-click and Open no longer gets an unsigned app past Gatekeeper
since macOS 15. The README, the changelog and the release workflow now
point to Open Anyway in Privacy & Security, with right-click and Open
for macOS 14 and earlier.

Bump version to 1.1.9.3.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.9.2 — 2026-11-10

Changes
- SF-161: `sharpfactory --version` (or `sharpfactory version`) prints one line to standard output, `sharpfactory 1.1.9.2`, and exits with 0, so a build pipeline can log which version it runs. The number is the assembly's version, which the build takes from `VERSION` (SF-160). Before, `--version` was an unknown command: usage and exit code 2.
- The usage's first line shows the version (`The Sharp Factory 1.1.9.2`) and lists `--version`.
- `README.md` (the command list) and the summary comment of `App/SF.Cli/Program.cs` list the new option. The website's command list was handed to the website project (docs request #2).

Verification
- `dotnet run --project App/SF.Cli -- --version`: `sharpfactory 1.1.9.2`, exit code 0; `version` the same. A misspelled `--verison` still prints the usage and exits with 2; `--help` shows the version in its first line and exits with 0.
- `dotnet build SF.slnx`: 0 errors, 0 warnings.

Commit details

```
Add sharpfactory --version

The command line prints its version, taken from the assembly that the
build stamps from VERSION, and the usage shows it in its first line.

Bump version to 1.1.9.2.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.9.1 — 2026-11-10

Changes
- SF-160: the binaries carry the real version. No project set a version, so every assembly said 1.0.0.0 (file version) and 1.0.0 (product version), in local builds and in the downloads. `Directory.Build.props` next to `SF.slnx` reads `VERSION` into `<Version>`, so every project, in every build and in the release workflow alike, gets it as its assembly, file and product version (the SDK adds `+<commit>` to the product version).
- `VERSION` is now the only place to edit: `App/SF.App/Versionable.cs` returns the assembly's version instead of a constant, and `Common/SF.Common/Versioning/VersionManager.cs` (internal, unused, left from the old website, still saying 1.0.7.13) is deleted. The versioning rule in `BACKLOG.md` says so.
- Test: `TheAppHasTheVersionInTheVersionFile` (what the About page and the toolbar show equals `VERSION`).

Verification
- `TheSharpFactory.dll`, `sharpfactory.dll` and `SF.Engine.dll`: FileVersion 1.1.9.0 (the version before this bump; it follows `VERSION`), ProductVersion `1.1.9.0+c60a852...`. A release-style publish (`dotnet publish App/SF.Cli -c Release -r win-x64 --self-contained`) gives `sharpfactory.exe` the same.
- Generated code unchanged: the 174 files generated from `Coverage.edmj` before and after are byte-identical (`SF.GenCheck`: 174 identical, exit code 0).
- `SF.Tests` 52 passed, `SF.App.Tests` 52 passed (database tests skip locally). `dotnet build SF.slnx`: 0 errors, 0 warnings.

Commit details

```
Stamp the version into the binaries

Every assembly said 1.0.0.0. Directory.Build.props now reads VERSION
into every project, the app reads its version from its assembly, and
the unused VersionManager with its stale number is gone, so VERSION is
the only place the version is kept.

Bump version to 1.1.9.1.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.9.0 — 2026-11-10

Changes
- SF-142: Sync shows the solution open in Visual Studio again. The app's project had `BuiltInComInteropSupport` set to `false`, which writes `System.Runtime.InteropServices.BuiltInComInterop.IsSupported: false` into `TheSharpFactory.runtimeconfig.json`. `System.Management` (WMI) is built on COM interop, so `RunningIdeScanner.ScanWindows` threw `TypeInitializationException` (`System.Management.ManagementPath`) on every call, and `Scan`'s empty `catch` returned an empty list: no candidate was ever labelled "Open in ...". The switch is now `true` (the value of Avalonia's own template). The command line was never affected (it does not scan).
- `RunningIdeScanner.Scan` writes the exception to the error log instead of swallowing it, so a scan that fails can be found.
- The window-title fallback (used when the IDE was started without a solution on its command line, e.g. from the Start menu) is `RunningIdeScanner.GetSolutionNameFromWindowTitle`: a title with no separator, such as `Microsoft Visual Studio` with nothing open, names no solution instead of a solution called "Microsoft Visual Studio".
- Tests: `WindowTitlesGiveTheSolutionName` (engine) and `TheAppCanUseComToFindOpenSolutions` (app: the app's runtime config must not switch COM interop off).

Verification
- `TheSharpFactory.runtimeconfig.json` now has the switch `true`.
- A scratch program with the real `RunningIdeScanner` and the same WMI query: with the switch `false` it fails with the `ManagementPath` exception from the bug; with `true` it returns the running `devenv.exe` (Visual Studio 18) and its command line. With no solution open the scan returns no hint, as it should.
- `SF.Tests` 52 passed, `SF.App.Tests` 51 passed (the database tests skip locally without their settings; CI runs them). `dotnet build SF.slnx`: 0 errors, 0 warnings.
- Not yet verified: the Sync page with a real solution open in Visual Studio started from the Start menu (the window-title path); that needs the user.

Commit details

```
Let Sync see the solutions open in Visual Studio

The app switched COM interop off, so WMI threw on every call and the
scan for open solutions always came back empty without a trace. COM
interop is on again, a failed scan goes to the error log, and a window
title with no solution is no longer read as one.

Bump version to 1.1.9.0.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.8.9 — 2026-11-10

Changes
- SF-159: the database tests run in CI (user: "this is 100% needed"). On the Linux leg, `.github/scripts/setup_test_databases.py` starts SQL Server 2022 in Docker (the `sa` login with a random password per run, masked in the log), creates `SharpFactoryTest` and `SharpFactoryDocs` from `Coverage.sql` and `SharpFactoryQuote's` from `QuotedNames.sql`, and sets the three test settings. Both test projects run there with `-- xUnit.FailSkips=true`, so a database test that skips fails the build. The same script works on any machine with Docker (`--port` when 1433 is taken, `--remove` to clean up).
- The database tests accept a SQL Server login as well as Windows sign-in (user: "fix the tests to use a user and password ... that would work on linux"): `SHARPFACTORY_QUOTED_NAMES_DB` and `SHARPFACTORY_DOCS_DB` take `server;database` (Windows) or `server;database;user;password`; the parity tests fill the wizard's user and password from the model's connection; the engine update test uses the connection of `SHARPFACTORY_TEST_EDMJ` instead of the fixture's hard-coded `localhost`.
- The parity tests compare with a model file, and a model file only matches a database with the same history (foreign key numbers, object order). In CI the reference is built from the fresh database by `.github/scripts/build_reference_model.cs` (every object, the default layers, the fixture's settings), so the tests check that the wizard builds exactly what the engine builds and that an update leaves the file unchanged. Locally they compare with your own reference as before.
- `Tests/SF.Tests/Fixtures/Coverage.edmj` is saved the way the app saves model files (tables, columns, keys, layers and the connection on one line each; it was fully indented, so the app's output never matched it). Same JSON, and the 174 files generated from it are byte-identical. `AModelWithATableNameThatCannotBecomeAnIdentifierStillOpens` edits the fixture in the new layout.
- `TESTING.md` describes the login format and the Docker setup; `README.md` points at it.
- The website's query composition pages still show the query API from before SF-141; the changes they need were handed to the website project.

Verification
- Rehearsed locally with SQL Server 2022 in Docker, exactly as CI runs it: `SF.Tests` 54 passed, 0 skipped; `SF.App.Tests` 54 passed, 0 skipped (all 7 database tests ran). Without the settings and with `xUnit.FailSkips=true`, the skipped tests fail; without it they skip as before.
- `dotnet build SF.slnx`: 0 errors, 0 warnings. `VERSION` and `Versionable.cs` say 1.1.8.9.

Commit details

```
Run the database tests in CI

On Linux, CI starts SQL Server 2022 in Docker, creates the test
databases from the fixtures and runs both test projects with skips
counted as failures. The database tests accept a SQL Server login as
well as Windows sign-in, the parity tests compare with a reference
model built from the fresh database, and the Coverage fixture is saved
the way the app saves model files (same content, same generated code).

Bump version to 1.1.8.9.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.8.8 — 2026-11-10

Changes
- SF-158: the first runs on GitHub failed, so 1.1.8.7 published no release; two fixes.
  - `.gitattributes`: `* text=auto eol=crlf`. The repository stores LF and Linux and macOS checked out LF, while `.editorconfig` requires CRLF; the build (which treats formatting as an error) failed with IDE0055 in `FKeyPart.cs` on Linux and macOS, and the Release workflow (on Linux) with it. Every checkout now gets CRLF.
  - `PolishTests.TheSolutionListSaysItIsLooking` failed on Windows: opening the Sync page starts the real search for solutions, which on the build machine ended during the next `Pump` and turned `IsScanning` off right after the test turned it on. The test now waits for that search first, with the new `AppHarness.PumpUntil`.
- `CHANGELOG.md`: the first public release is 1.1.8.8 (the 1.1.8.7 section is now 1.1.8.8; 1.1.8.7 was never released).

Verification
- The failures were read from the GitHub job logs. A clone checked out the Linux way (LF) reproduced the 12 IDE0055 errors; with the new `.gitattributes` the same checkout gets CRLF and builds with 0 errors.
- `dotnet build SF.slnx`: 0 errors, 0 warnings. `SF.Tests`: 51 passed, 3 skipped. `SF.App.Tests`: 50 passed, 4 skipped. `VERSION` and `Versionable.cs` say 1.1.8.8.

Commit details

```
Fix the CI and release builds

Check out every file with CRLF, as .editorconfig requires: Linux and
macOS got LF and the build failed IDE0055. The Sync page test now
waits for the page's own search for solutions before it sets
IsScanning, so the search cannot reset it on a fast machine. The first
public release is 1.1.8.8.

Bump version to 1.1.8.8.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.8.7 — 2026-11-10

Changes
- SF-157: GitHub releases show real release notes. New `CHANGELOG.md`: one section per published release, written for users, newest first; its first section, 1.1.8.7, introduces the first open-source release and explains the downloads. `release.yml` now checks that the tag equals `v` + `VERSION` and that `CHANGELOG.md` has that version's section before it builds anything, and publishes the release as "The Sharp Factory <version>" with that section as its text (`.github/scripts/release_notes.py`); GitHub's generated commit list is off. `README.md` has a Releases section that says how to publish one.
- SF-156: the third-party notices cover everything in the downloads. `THIRD-PARTY-NOTICES.md` lists every component the self-contained downloads include (the .NET runtime, Avalonia, AvaloniaEdit, ANGLE, the Inter typeface, SkiaSharp and HarfBuzzSharp, TextMateSharp, Onigwrap, CommunityToolkit.Mvvm, DiffPlex, Microsoft.Data.SqlClient and its SNI library, Microsoft.IdentityModel, SolutionPersistence, Newtonsoft.Json, MicroCom, Tmds.DBus) with license and copyright, and carries the MIT, Apache 2.0, BSD 3-Clause (ANGLE) and SIL Open Font License 1.1 (Inter) texts. The Octicons entry is gone (it covered a website icon).
  - Every download gets a `licenses` folder with the license and notice files the packages ship themselves (among them the .NET runtime's, Skia's, HarfBuzz's and Oniguruma's notices), collected from the restore by `.github/scripts/collect_licenses.py`; identical files are copied once and `INDEX.txt` lists every package.
  - `Microsoft.Data.SqlClient.SNI.runtime` (Windows only) is not open source; the notices say so and point at its license terms in `licenses`.
- `release.yml`: the macOS bundle copies the published folder with `cp -R`, so the `licenses` folder comes along (moved to `Contents/Resources` with `LICENSE` and the notices).

Verification
- `collect_licenses.py` on the local restore of the app and the command line: 12 files (408 KB) for the 48 license and notice entries of the packages.
- `release_notes.py 1.1.8.7` prints the new section; for a version without a section it fails with a message.
- `dotnet build SF.slnx`: 0 errors, 0 warnings. `SF.Tests` and `SF.App.Tests` pass as before. `release.yml` itself runs only on a tag push and was not run. `VERSION` and `Versionable.cs` say 1.1.8.7.

Commit details

```
Release notes from CHANGELOG.md and complete third-party notices

GitHub releases now take their text from the version's section of
the new CHANGELOG.md; the release workflow checks that the tag matches
VERSION and that the section exists before it builds. The third-party
notices list every component of the self-contained downloads with its
license, and every download carries a licenses folder with the
packages' own license and notice files.

Bump version to 1.1.8.7.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.8.6 — 2026-11-10

Changes
- SF-155: The Sharp Factory is released under the MIT License, written by Jonathan Alfaro (JAM) (user, 2026-11-10).
  - New `LICENSE`: the MIT License, "Copyright (c) Jonathan Alfaro (JAM)".
  - `README.md`: a License section naming the author and the license, pointing at `THIRD-PARTY-NOTICES.md`, and saying the code the app generates belongs to the user.
  - `THIRD-PARTY-NOTICES.md`: `Inflector.cs` is listed with its MIT License, "Copyright (c) 2013 Scott Kirkland" (from Inflector-Portable, a fork of Scott Kirkland's Inflector). `Inflector.cs` carries the same copyright line under its "based on" comment.
  - `.github/workflows/release.yml`: every download carries `LICENSE` and `THIRD-PARTY-NOTICES.md` (next to the executable; inside `Contents/Resources` of the macOS app).
- SF-156 (new, open): the release downloads also contain the NuGet packages the app uses; their notices go into `THIRD-PARTY-NOTICES.md` before the first public release.
- No change to the generator's output: `Inflector.cs` is used while generating, its source is not written into generated files.

Verification
- `dotnet build SF.slnx`: 0 errors, 0 warnings. `SF.Tests` and `SF.App.Tests` pass as before.
- The Inflector license text and copyright line were read from Inflector-Portable's `LICENSE.txt`; the original repository is MIT as well.
- `release.yml` was read through, not run (it runs on a tag push). `VERSION` and `Versionable.cs` say 1.1.8.6.

Commit details

```
Release under the MIT License

Add LICENSE (MIT, Jonathan Alfaro) and a License section in the
README that also says the generated code belongs to its user. List
Inflector's MIT License (Scott Kirkland) in THIRD-PARTY-NOTICES.md
and in the header of Inflector.cs, and ship LICENSE and the notices
in every release download.

Bump version to 1.1.8.6.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.8.5 — 2026-11-10

Changes
- SF-154: the notes no longer name private projects or folders on the development machine, ahead of the public repository. Older release-notes entries and backlog row SF-141 now say "the reference solution", "the reference model", "the test baseline", "the reference baseline", "the prototype" or "a folder outside the repository" instead. What each entry says happened is unchanged.
- No code changes.

Verification
- A search of every file that would be published finds no private project name and no local folder path. `VERSION` and `Versionable.cs` say 1.1.8.5.

Commit details

```
Remove private references from the notes

Older release-notes entries and one backlog row named private
projects and folders on the development machine. They now use neutral
names, so the repository can go public. What each entry records is
unchanged.

Bump version to 1.1.8.5.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.8.4 — 2026-11-10

Changes
- SF-153: website entries that were added to this repository by mistake are removed. They came from website work (turning the website into a static site, letting its Cloudflare Web Analytics run, and giving it its own repository) and are not app changes; the website keeps its own version and release notes in its own repository.
  - `RELEASE_NOTES.md`: the entries 1.1.8.0, 1.1.8.1 and 1.1.8.2 are gone. Those three numbers moved `VERSION` and `Versionable.cs` from 1.1.7.9 to 1.1.8.2 without any app change; they are not reused, so the history goes from 1.1.7.9 to 1.1.8.3.
  - `BACKLOG.md`: the guiding principle "The website is static" and rows SF-150 and SF-151 are gone. SF-040 and SF-112 are app-side items again: once the repository exists and is public, its addresses (repository, Issues, Discussions, latest release) go to the website project, which tracks its own links. The app links only to thesharpfactory.com and needs no change for it.
  - The 1.1.8.3 entry no longer leans on the removed 1.1.8.2.
- No code changes.

Verification
- `RELEASE_NOTES.md` goes 1.1.8.4, 1.1.8.3, 1.1.7.9; no entry, backlog row or principle describes website work as an app change. `VERSION` and `Versionable.cs` say 1.1.8.4.

Commit details

```
Remove website entries added by mistake

Website work (the static site, its analytics and its own repository)
was recorded here as app versions 1.1.8.0 to 1.1.8.2 without any app
change. Remove those release-notes entries, the backlog rows SF-150
and SF-151 and the "website is static" principle, and turn SF-040 and
SF-112 back into app-side items: hand the repository and release
addresses to the website project once the repository is public. The
numbers 1.1.8.0 to 1.1.8.2 are not reused.

Bump version to 1.1.8.4.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.8.3 — 2026-11-10

Changes
- SF-152: everything that belongs to the app moved into a new folder, `Apps`, which is now the root of this repository: `App`, `Common`, `Dependencies`, `Tests`, `Tools`, `.github`, `SF.slnx`, `VERSION`, the docs (`README.md`, `PLAN.md`, `TESTING.md`, `BACKLOG.md`, these notes, `THIRD-PARTY-NOTICES.md`) and the build files (`.editorconfig`, `.gitattributes`, `.gitignore`, `.dockerignore`) (user, 2026-11-10). The website stays beside it in its own repository.
- No file inside the projects changed: every project, solution and workflow path is relative to the solution, so `SF.slnx` and both workflows work unchanged from the new root.
- `README.md`: the website is no longer a row of the folder table; a line says it is its own repository. `.gitignore` has no `Websites/` entry. `TESTING.md` and `THIRD-PARTY-NOTICES.md` name the website's files by their place in the website repository.

Verification
- `dotnet build SF.slnx`: 0 errors, 0 warnings.
- `SF.Tests`: 51 passed, 3 skipped (need a database). `SF.App.Tests`: 50 passed, 4 skipped (need a database or a screenshot folder).
- `sharpfactory generate` of `Tests/SF.Tests/Fixtures/Coverage.edmj` into a folder outside the repo: 174 files.
- `VERSION` and `Versionable.cs` say 1.1.8.3.

Commit details

```
Move the app into the Apps folder

The app, its tests, tools, docs and build files now live in Apps,
the root of this repository; the website stays beside it in its own
repository. Paths inside the solution are relative, so nothing in the
projects changed. README, .gitignore, TESTING and the third-party
notices no longer treat the website as part of this repository.

Bump version to 1.1.8.3.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.7.9 — 2026-11-09

Changes
- `BACKLOG.md` SF-046 is Done: it still asked to retire the old licensing database (SCFDb) "on the server", but that database is gone and the solution has no database or server of its own; it only reads the schema of the database the user points it at (user, 2026-11-09: "we removed the database. the whole solution no longre needs a db").
- Correction to 1.1.7.7: its entry said `SCFDb` was not renamed because it was "the real database on the server". That was wrong (read from the stale SF-046 row); the sentence now lists only the history that keeps the old name. The SF-148 backlog row is corrected the same way.
- No code change.

Verification
- No open backlog row and no release-notes entry from 1.1.7.7 on says SF has a database or a server. `VERSION` and `Versionable.cs` say 1.1.7.9; CRLF check OK on the changed files.

Commit details

```
Close SF-046: the old licensing database is already gone

SF has no database or server of its own. The 1.1.7.7 entry and the
SF-148 row no longer call SCFDb a real database on the server.

Bump version to 1.1.7.9.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.7.8 — 2026-11-09

Changes
- SF-149, the four warnings of the Visual Studio build (user, 2026-11-09: "i see these warnings when i build"):
  - CS0618 in `Tests\SF.App.Tests\TestSupport.cs`: `Bitmap.Save(string, int?)` is obsolete in Avalonia 12.1.6; the screenshot is saved with `Save(path, PngBitmapEncoderOptions.Default)` (`using Avalonia.Media.Imaging;`), still PNG.
  - `Websites\SF.Web.CoreWebsite\wwwroot\css\site.v2.css`, `"none" is not a valid value for the "font-variant-ligatures" property`: `code, kbd, pre` now turn ligatures off with `font-feature-settings: "liga" 0, "clig" 0, "calt" 0;`, the same three features `font-variant-ligatures: none` turns off (discretionary and historical ligatures are off by default).
  - `site.v2.css`, `"1.5" is not a valid value for the "stroke-width" property`: `.step-badge svg` uses `stroke-width: 1.5px`; inside an SVG a CSS pixel is one user unit, so the line is as thick as before.
  - `docs.v2.css`, `"::-webkit-details-marker" is not a valid pseudo-element`: the rule is removed. `.doc-tree summary` already has `display: flex` and `list-style: none`, which hide the disclosure triangle in Chrome, Edge, Firefox and Safari 18.4 and later; only older Safari versions show it again.

Verification
- `dotnet build SF.slnx --no-incremental`: 0 errors, 0 warnings. The CSS warnings come from Visual Studio's CSS editor, not from `dotnet build`; the three rules they named are gone.
- `SF.Tests`: 51 passed, 3 skipped, 0 failed. `SF.App.Tests`: 49 passed, 4 skipped, 1 failed — the known flaky `PolishTests.TheSolutionListSaysItIsLooking`, which passes alone (1 passed).
- Screenshots: `H1_H2_DocumentationAndAbout` with `SF_SCREENSHOTS` set writes `08-documentation.png` and `09-about.png`, both PNG files.
- GenCheck against 1.1.7.7: test `1424 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference`; ref `1783 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference` (exit 0 both).
- CRLF: the changed files OK.

Commit details

```
Fix the four build warnings (SF-149)

The test screenshots use the Bitmap.Save overload with PNG encoder
options; the website's CSS turns ligatures off with
font-feature-settings, gives the step badge a 1.5px stroke and drops
the ::-webkit-details-marker rule that list-style already covers.

Bump version to 1.1.7.8.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.7.7 — 2026-11-09

Changes
- SF-148, SCF is renamed SF everywhere (user, 2026-11-09: "rename everything SCF to SF ... i want it renamed to just SF"):
  - The solution `SCF.slnx` is `SF.slnx`; the 14 projects, their folders and `.csproj` files are `SF.App`, `SF.Cli`, `SF.Common`, `SF.CodeGenerator`, `SF.CSharpGenerator`, `SF.Db`, `SF.Engine`, `SF.Models`, `SF.Utils`, `SF.App.Tests`, `SF.Tests`, `SF.GenCheck`, `SF.SchemaCheck` and `SF.Web.CoreWebsite`, with their project references, root namespaces and `InternalsVisibleTo`.
  - Every namespace and `using` (`SF.Models`, `SF.CodeGeneration`, `SF.Engine`, ...), the app's `x:Class` and `using:` names in the `.axaml` files, and the website's `_ViewImports.cshtml`.
  - The eight embedded SQL engine templates: their resource names (`SF.CodeGeneration.Database*.cs`, in the `.csproj` and in `SQLEngineGenerator`), and their namespaces `SF.Query` / `SF.Repository.Common`, which `SQLEngineGenerator` replaces with the model's namespaces as before. Generated code never held "SCF", so no generated file changes.
  - Environment variables of the app tests: `SF_SCREENSHOTS` and `SF_TIMINGS` (were `SCF_...`). Website keys: `SF_NONCE`, `SF_DOC_TOC`. Website log folders renamed the same way.
  - The CI and release workflows, `.gitignore`, `.dockerignore`, `.claude/launch.json`, README, TESTING, PLAN, THIRD-PARTY-NOTICES and the open backlog rows SF-099 and SF-144.
  - Not renamed: earlier release-notes entries and Done backlog rows (history). The assembly names `TheSharpFactory` (app) and `sharpfactory` (CLI) were not SCF and are unchanged.
  - Outside the repository: the helper scripts `routine.sh` and `bump.py`, and the engine-check capture script (the fixture path).
- NuGet packages, upgraded by the user to the latest versions: Avalonia 12.1.6, Avalonia.AvaloniaEdit and AvaloniaEdit.TextMate 12.0.0, CommunityToolkit.Mvvm 8.4.2, DiffPlex 1.9.0, Microsoft.Data.SqlClient 7.1.1, Microsoft.AspNetCore.Mvc.NewtonsoftJson, System.Management and System.Security.Cryptography.Pkcs 10.0.14, Newtonsoft.Json 13.0.4, Microsoft.VisualStudio.SolutionPersistence 1.0.52, Microsoft.NET.Test.Sdk 18.11.0, xunit.runner.visualstudio 4.0.1.
  - `xunit.v3` goes back from 4.0.3 to 3.2.2 (user: "lets go back to 3.2.2"). With 4.0.3, `dotnet test` refused to run on .NET 10 ("Testing with VSTest target is no longer supported by Microsoft.Testing.Platform"), and `Avalonia.Headless.XUnit` 12.1.6, built for xunit.v3 3.2.2, failed all 54 app tests at discovery (`MissingMethodException` in `TestIntrospectionHelper.GetTestCaseDetails`). Move to xunit 4 when the official Avalonia package supports it.
  - `Tests\SF.Tests\TestFolder.cs` and `Tests\SF.App.Tests\TestSupport.cs`: the 4.x attribute `[assembly: Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]` is back to the 3.x `[assembly: CollectionBehavior(DisableTestParallelization = true)]` (`using Xunit;` instead of `using Xunit.v3;`); tests still run one at a time.
- Every `bin` and `obj` folder was removed before building (user: "delete the obj and bin folders in each project before building"). A local hook blocks deleting files, so they were moved to a folder outside the repository.

Verification
- Clean build, `dotnet build SF.slnx`: 0 errors, 1 warning (the known CS0618 in `Tests\SF.App.Tests\TestSupport.cs:132`, fixed in the next entry). The outputs are `SF.*.dll`, `TheSharpFactory.exe` and `sharpfactory.exe`.
- `dotnet test Tests/SF.Tests/SF.Tests.csproj`: 51 passed, 3 skipped, 0 failed. `dotnet test Tests/SF.App.Tests/SF.App.Tests.csproj`: 50 passed, 4 skipped, 0 failed.
- GenCheck against 1.1.7.5 (1.1.7.6 changed no code): test `1424 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference`; ref `1783 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference` (exit 0 both).
- No file outside the release notes and the backlog history holds "SCF". The replacement worked on bytes, so line endings and BOMs are unchanged (CRLF check OK on the changed files sampled).

Commit details

```
Rename SCF to SF everywhere (SF-148)

The solution, the 14 projects, their folders, namespaces, the axaml
classes, the embedded engine template names, the test environment
variables, the website keys and log folders, the workflows and the
docs now say SF. Generated code is unchanged. xunit.v3 goes back to
3.2.2 after the NuGet upgrade: 4.0.3 broke dotnet test and the
Avalonia headless tests.

Bump version to 1.1.7.7.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.7.6 — 2026-11-09

Changes
- SF-146, baselines and full verification, no code change. SF-146 is Done.
- The test baseline: the 6 files that changed with the renamed `Order Line` columns (1.1.7.0; the user agreed to update the baselines for that table) were replaced: `Order_Line.cs`, `Order_LineProp.cs`, `Order_LineProperty.cs`, `Order_LineUtils.cs`, `Order_LineRepository.cs` and `RepoLookup.cs`. The old files moved to a backup folder next to it (6 files). The reference baseline needed no change.

Verification
- GenCheck against the baselines before the replacement: test `1418 identical, 6 different` (exactly the 6 files); ref `1783 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference`. After: test `1424 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference` (exit 0).
- SchemaCheck on the test model: `185 tables, 2 views, 22 procedures, 4 functions, 2 sequences, 177 foreign keys in the model; 0 differences` (exit 0).
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`). `SCF.Tests`: 51 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 49 passed, 4 skipped, 1 failed — the known flaky `PolishTests.TheSolutionListSaysItIsLooking`, which passes alone (1.1.7.5 run).
- Sync into new solutions under `_scratch\fixes\review2\build\` and build (with `Microsoft.SqlServer.Types` added for the geography/geometry columns): the Coverage model, 174 files, 0 errors; the SharpFactoryTest model, 1,424 files, 2 errors, both the documented SF-083 case ("'Coverage' is a namespace but is used like a type").
- Engine check, `compare.py capture-1.1.4.7.txt capture-1.1.7.0.txt`: commands or parameters differ in 33 operations and results in 32: the 30 / 29 `AllTypes` operations of item #3 and the 3 `Order Line` operations of 1.1.7.0; no other operation differs. `capture-1.1.7.0.txt` is the last capture: no later change set changes the SQL text.

Commit details

```
Update the Order Line baseline files and verify everything (SF-146)

The six test-model files of the renamed Order Line columns replace the
old ones (kept in Baseline.Old-1.1.6.8). GenCheck, SchemaCheck, the
tests, the generated solutions and the engine check confirm the result.
SF-146 is done.

Bump version to 1.1.7.6.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.7.5 — 2026-11-09

Changes
- SF-146, older bugs found by the review of 1.1.6.8 (they were there before SF-143):
  - `Dependencies\SCF.Models\Utils.cs` `GenerateEntityName`: a table named `s`, `S` or `_s` singularized to an empty name and `Inflector.Capitalize` threw `IndexOutOfRangeException`, so the whole Add or Update failed. When nothing is left after singularizing, the cleaned name is kept (`s` → `S`). Every other name gives the same result as before.
  - `Dependencies\SCF.Utils\StoreUtils.cs` `GetRoutineTableResultType`: the number added to a repeated result column name was never checked against the names already taken, so `Id, Id1, Id` gave `Id1` twice and the property collection threw (the routine was left out). It now counts on until the name is free (`Id, Id1, Id, id` → `Id, Id1, Id2, id3`). A name repeated once still gets `1`, as before.
  - 57 source files ended with a lone `\r` (no line feed), which the CRLF check could not see: each now ends with `\r\n` (generator sources, `SCF.CSharpGenerator`, `SCF.Models`, `SCF.Db\Sql\SqlSchemaColumn.cs`, the website's `ErrorViewModel.cs`). None of them is an SQL engine template, so no generated file changes. No other file in the repository has a lone `\r`.
- `BACKLOG.md`: new row SF-147 (`Open`): result columns that do not come from a table (empty `IsHidden`) are left out without a word; reading them changes the result types of models that read fine today, so it needs a decision.
- `EngineUnitTests.NamesThatCannotBecomeIdentifiersGiveNull` also checks `s`, `_s` and `Orders`.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 51 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 49 passed, 4 skipped, 1 failed — `PolishTests.TheSolutionListSaysItIsLooking`, the known flaky test; it passes alone (1 passed).
- Scratch database `SFFixesReview2`: a table `dbo.s` becomes the entity `S` (the build threw before); a procedure `dbo.Dups` (`SELECT a.Id, a.Id AS Id1, b.Id, c.Id AS id ...`) gets the result columns `Id, Id1, Id2, id3`.
- SchemaCheck on the test model: `0 differences` (exit 0).
- GenCheck against 1.1.7.4: test `1424 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference`; ref `1783 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference` (exit 0 both).
- Line endings: a scan of every `.cs`, `.md`, `.csproj`, `.sql`, `.edmj`, `.json`, `.axaml`, `.cshtml`, `.py`, `.yml`, `.js` and `.css` file outside `bin`, `obj` and `.vs` finds no lone `\r` and the CRLF check passes for the changed files; BOMs unchanged.

Commit details

```
Fix one-letter table names, repeated result names and stray CRs (SF-146)

A table named s no longer throws; a repeated result column name counts
on until it is free; 57 files that ended with a lone CR end with CRLF.
SF-147 records the result columns the reader skips silently.

Bump version to 1.1.7.5.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.7.4 — 2026-11-09

Changes
- SF-146, reporting of objects left out as not supported (items #12 and #20 follow-up):
  - `Dependencies\SCF.Engine\ModelBuilder.cs`: `Populate` no longer adds the builder's records to the chooser's `DBObjectCategoryCollection.NotSupported`; it works on its own copy. In the app, going Back and building again (the wizard's retry) logged the records of the first attempt again, also for objects the user had deselected. New overloads `Populate(..., IProgressLog log, List<string> notSupported)` and `Update(..., IProgressLog log, List<string> notSupported)` hand the records to the caller instead of the log; the old signatures log them as before (the app).
  - `Dependencies\SCF.Engine\ModelUpdater.cs` (CLI `update`) uses the new overload, so each record is printed once (it was printed by the log and again by the CLI). It reports only the model's own objects: the database's other unsupported objects were never in the model and were listed on every run. A model object is matched to its record by category, schema and name (`FindNotSupportedRecord`; "Procedures" in the model's names is "Stored procedures" in the records); before, a table that left the database was not reported as gone when a procedure with the same schema and name was not supported.
  - `App\SCF.Cli\Program.cs`: the `not supported:` lines are indented like the other result lines.
  - `Dependencies\SCF.Engine\ModelFileCheck.cs`: the `SyncedModelNames` doc comment no longer says "(as in the old app)".
- Corrections to earlier entries (from the review of 1.1.6.8):
  - 1.1.5.8 said "as in the old app" was nowhere else; it was still in that doc comment (removed here).
  - 1.1.6.6: the first try of item #3 also set `En = null` on stored procedures whose result entity was already empty, which changed 11 generated files of the test model (for example `GetClientBets` returned `int` instead of `StoredProcResult<GetClientBets_Result>`). It was found by the snapshot comparison and fixed (`removed > 0 && Ps.Count == 0`) before the entry was written; that snapshot is kept as `_scratch\fixes\1.1.6.6-firstrun`. The `1.1.6.1b` snapshot is a second GenCheck run of 1.1.6.1, identical to it.
  - The GenCheck lines in 1.1.4.8–1.1.6.8 compare each version with the previous snapshot, not with the baselines.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 51 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 49 passed, 4 skipped, 1 failed — `PolishTests.TheSolutionListSaysItIsLooking`, the known flaky test; it passes alone (1 passed).
- Scratch app `_scratch\fixes\review2\Retry` on `SFFixesReview2`: two builds from the same chooser objects log 6 records each and leave the chooser's list unchanged (it grew before).
- CLI `update --check` on a model of `SFFixesReview2` after renaming `dbo.Good.Name` to `Na.me` (renamed back afterwards): one line `   not supported: Tables: dbo.Good (column 'Na.me' has characters that are not supported)`; the database's other unsupported objects are not listed. (`dbo.FineProc` reads that column, so it failed to read and was listed as left out, as expected.)
- GenCheck against 1.1.7.3: test `1424 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference`; ref `1783 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference` (exit 0 both).
- CRLF: the four changed files OK.

Commit details

```
Report each unsupported object once, and only the model's (SF-146)

ModelBuilder keeps its records apart from the chooser's list, so a
retry does not repeat them; the CLI update prints the model's own
unsupported objects once, matched by category. Corrections to the
1.1.5.8 and 1.1.6.6 entries.

Bump version to 1.1.7.4.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.7.3 — 2026-11-09

Changes
- SF-146, item #22e follow-up, `Dependencies\SCF.Utils\IOUtils.cs` `SaveFile` (the `.edmj` and the settings file):
  - When `File.Replace` failed, the error handler always deleted the temporary file. Windows' `ReplaceFile` can fail after the old file is already gone (`ERROR_UNABLE_TO_MOVE_REPLACEMENT`): the temporary file was then the only copy, and deleting it lost both the old and the new model. Now, when the old file is gone, the temporary file is moved into its place; if even that fails, the error names the file that holds the new content and nothing is deleted.
  - When the old file is still there (another program holds it open without delete sharing, it is read-only, or the file system cannot replace files), the content is written in place as before 1.1.5.7 and the temporary file is removed. Saving a file another program holds open works again, and the read-only error names the file again.
  - A file that appears between the check and the move is replaced instead of failing.
  - The steps are in the new private methods `MoveInPlace`, `ReplaceWith` and `DeleteIfExists`.
- New test `EngineUnitTests.SavingAFileAnotherProgramHoldsOpenStillWorks` (the file is open with `FileShare.ReadWrite`: the save writes the new content and leaves no temporary file).

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 51 passed, 3 skipped, 0 failed (the new test, `SavingAModelTwiceLeavesNoTemporaryFile` and `SettingsRoundTripInTheirOwnFolder` pass). `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- The `ERROR_UNABLE_TO_MOVE_REPLACEMENT` path cannot be produced on demand; it was checked by reading the code against Microsoft's `ReplaceFileW` documentation.
- GenCheck against 1.1.7.2: test `1424 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference`; ref `1783 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference` (exit 0 both).
- CRLF: both changed files OK; `IOUtils.cs` keeps its BOM.

Commit details

```
Never lose the model file when it cannot be replaced (SF-146)

If ReplaceFile fails after the old file is gone, the temporary file is
moved into place instead of deleted; if the old file is still there
(open in another program, read-only), it is written in place as before.

Bump version to 1.1.7.3.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.7.2 — 2026-11-09

Changes
- SF-146, item #15 follow-up:
  - `Dependencies\SCF.Engine\ModelValidation.cs` `ValidatePathNames`: an empty `DependenciesFolder` is valid again (the projects go at the solution root, as `SolutionProjectHost` has always done); 1.1.6.5 rejected it, which stopped every Sync and CLI `generate` of such a model. Empty parts from a trailing or doubled separator (`src/Generated/`) are ignored; the folder is trimmed as Sync trims it, and a rooted folder (`C:\x`, `/x`) is still rejected as a whole.
  - A hand-written file at a generated path now shows in the preview, not only when the real Sync refuses it: `SolutionSync.Run` logs `"Not a Sharp Factory file, Sync will stop: <path>"` for each; `SyncReport.IsUpToDate` is false while there is one; the app's preview summary says `Sync will stop: <n> file(s) at generated paths not written by Sharp Factory (the Log tab lists them)`; the CLI summary prints `not a Sharp Factory file (Sync will stop): <path>`.
  - The refusal message no longer tells the user only to "Close them or clear read-only" when a blocked file is hand-written: it ends with `Move or rename the files that are not Sharp Factory files, close the others or clear read-only, then Sync again.` (the label is the constant `_notASharpFactoryFile`). The message for locked or read-only files only is unchanged.
- Tests: `SolutionSyncTests.AHandWrittenFileAtAGeneratedPathIsNotOverwritten` also checks the preview and the new advice; `PathNamesThatEscapeTheSolutionStopSync` also checks `/x` (rejected), an empty folder and `src/Generated/` (accepted).

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 50 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- By hand (`_scratch\fixes\review2\item15`): a copy of `Coverage.edmj` with `"DependenciesFolder": ""` — `sharpfactory generate` writes 174 files (exit 0) and `sharpfactory sync` creates the solution with the 5 projects at its root. With a hand-written `Region.cs` at its generated path, `sync --preview` lists it and exits 0; `sync` refuses with the new advice.
- GenCheck against 1.1.7.1: test `1424 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference`; ref `1783 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference` (exit 0 both). (The first snapshot of this version, made before the message change, is kept as `_scratch\fixes\1.1.7.2-firstrun`; it is identical too.)
- CRLF: the six changed files OK.

Commit details

```
Allow no dependencies folder and show hand-written files in the preview (SF-146)

An empty or trailing-separator DependenciesFolder no longer blocks Sync
and generate; the preview, the app summary and the CLI list hand-written
files at generated paths, and the refusal tells the user to move them.

Bump version to 1.1.7.2.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.7.1 — 2026-11-09

Changes
- SF-146, item #3 follow-up (user: drop the routine), `Dependencies\SCF.Engine\SqlVariantFilter.cs`:
  - A stored procedure or table function whose result has a sql_variant column is now dropped as a whole and logged (`"Skipped stored procedure <schema>.<name>: its result has a sql_variant column"`). 1.1.6.6 removed only the column, but the generated materializer reads result columns by position and the database still returns the column, so every later column was read from the wrong position (wrong data or `InvalidCastException`; harmless only when the column was the last one).
  - A table or view left with no columns after its sql_variant columns are removed is dropped and logged (`"Skipped <schema>.<name>: it has only sql_variant columns"`). Before, its repository, interface and utils were generated without its `...Property` and `...Prop` types and did not compile (for example a view of `SERVERPROPERTY(...)`). Its foreign keys were already dropped with their sql_variant columns.
  - The skipped columns of a table are logged in column order (they were logged backwards).
- New tests `EngineUnitTests.SqlVariantResultColumnsRemoveTheRoutine` (`GetEmployees` and `ShipmentsFrom` with a sql_variant first result column are gone; `GetShipments` and `EmployeesUnder` stay) and `ATableWithOnlySqlVariantColumnsIsRemoved` (`AuditLog`; the source keeps it).

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 50 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 49 passed, 4 skipped, 1 failed — `PolishTests.TheSolutionListSaysItIsLooking`, the known flaky test; it passes alone (1 passed).
- Scratch model `_scratch\fixes\review2\item3\Probe.edmj` (the reviewer's probe: `AuditLog` and the view `EmployeeDirectory` all sql_variant, `GetShipments` and `ShipmentsFrom` with a sql_variant first result column; the four Order Line columns renamed as in 1.1.7.0) synced into a new solution: the log lists the four objects as skipped; 158 files; built with 0 errors (after adding `Microsoft.SqlServer.Types` to the Entity and Repository projects for the geography/geometry columns); no generated file mentions the four objects.
- GenCheck against 1.1.7.0: test `1424 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference`; ref `1783 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference` (exit 0 both). No routine of either model has a sql_variant result column, so the output is unchanged; the engine check is not needed (no generated file changed).
- CRLF: both changed files OK.

Commit details

```
Drop routines with a sql_variant result column and empty entities (SF-146)

Results are read by position, so removing only the column shifted every
later column; such a procedure or function is now skipped as a whole. A
table or view left with no columns is skipped instead of generating code
that does not compile.

Bump version to 1.1.7.1.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.7.0 — 2026-11-09

Changes
- SF-146, the name rule (user, 2026-11-09: "Table, schema, database, column names should be AZ, az, 09, spaces, underscore"; schemas keep no space and no leading digit, because they are written as they are into namespaces and folders):
  - `Dependencies\SCF.Models\NameRules.cs`: `IsSupportedObjectName` accepts only ASCII letters, digits, `_` and spaces (it used `char.IsLetterOrDigit`, which accepts any Unicode letter); new `IsSupportedColumnName` (the same rule); `IsSupportedSchemaName` and `IsValidIdentifier` accept only ASCII letters, digits and `_`, an ASCII letter or `_` first. Every name of the three models keeps its C# name (they are all ASCII).
  - `Dependencies\SCF.Utils\ModelUtils.cs`: a table or view with a column whose name breaks the rule is left out as a whole and recorded (`"Tables: dbo.Dotted (column 'A.B' has characters that are not supported)"`); the same for a procedure or table function with such a result column. A procedure, function or sequence whose C# name is not an identifier (e.g. `2Proc`) is left out and recorded too (it generated code that does not compile). `PopulateSequences` takes the `NotSupported` list; `ModelBuilder.Populate` passes it.
  - `Dependencies\SCF.Engine\ModelNameCheck.cs` also reports, in a saved model, column and result column names that break the rule and procedure, function and sequence names that are not C# identifiers.
  - Test material (user: rename them): the four `Coverage.[Order Line]` columns `Unit-Price`, `Item#`, `Size(cm)`, `Weight.Kg` are `Unit_Price`, `Item_No`, `Size_cm`, `Weight_Kg` in `Tests\SCF.Tests\Fixtures\Coverage.sql`, `Fixtures\Coverage.edmj`, a model file outside the repository and the databases `SharpFactoryTest` and `SharpFactoryDocs` on localhost (`sp_rename`; nothing else in those databases referenced them). The engine-check harness outside the repository uses the new property names `Item_No` and `Weight_Kg`.
  - `TESTING.md`: the test database description states the rule.
  - `BACKLOG.md`: SF-124 (invalid parameter names from such columns) is done: those column names are not supported.
- Tests: `EngineUnitTests.NameRulesKnowWhatTheAppSupports` checks non-ASCII and column names; `ModelNameCheckFindsNamesTheAppDoesNotSupport` checks a column named `Item#`.

Breaking change for users
- A table, view, procedure or function with a non-ASCII name or a column name with other characters than `A-Z`, `a-z`, `0-9`, spaces and `_` is left out on Add and Update and reported; a saved model that has one is refused by Sync and `generate` until it is updated.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 48 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- `ModelNameCheck.Find` (scratch app `_scratch\fixes\review2\NameCheck`): `SharpFactoryTest.edmj` 0, `Fixtures\Coverage.edmj` 0, the reference model 0.
- Scratch database `SFFixesReview2` with `dbo.Dotted` (column `A.B`), `dbo.HashCol` (result column `x#`) and `dbo.[2Proc]`: all three logged as `Not supported, left out: ...`; the model builds.
- SchemaCheck on the test model after the rename: `185 tables, 2 views, 22 procedures, 4 functions, 2 sequences, 177 foreign keys in the model; 0 differences` (exit 0).
- GenCheck against 1.1.6.9: test `1418 identical, 6 different, 0 differ only in line endings or BOM, 0 not in the reference` — exactly the `Order_Line` files (`Order_Line.cs`, `Order_LineProp.cs`, `Order_LineProperty.cs`, `Order_LineUtils.cs`, `Order_LineRepository.cs`) and `RepoLookup.cs`: `ItemNumber` → `Item_No`, `WeightDotKg` → `Weight_Kg` and the four column names in the SQL. Ref `1783 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference` (exit 0). No file disappeared.
- Engine check (`compare.py capture-1.1.6.6.txt capture-new.txt`): 852 operations, 889 commands; differences only in `15 order line odd names`, `34 order lines all` and `847 delete by query`. The insert now works (before: `SqlException: Incorrect syntax near '-'`, SF-124). Saved as `capture-1.1.7.0.txt`.
- CRLF: every changed file OK; `NameRules.cs` has no BOM, `ModelUtils.cs` keeps its BOM.

Commit details

```
Support only ASCII letters, digits, spaces and _ in names (SF-146)

Database, object and column names may have only A-Z, a-z, 0-9, spaces
and _; schemas no space and no leading digit. Objects with other column
names, and routines or sequences whose name is not a C# identifier, are
left out and reported; ModelNameCheck reports them in saved models. The
four odd Order Line test columns are renamed.

Bump version to 1.1.7.0.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.6.9 — 2026-11-09

Changes
- SF-146, from the code review of 1.1.6.8: the item #20 paths that still crashed on a name that cannot become a C# name.
  - `Dependencies\SCF.Utils\ModelUtils.cs` `ApplyIdentityComputedValues` looked up every selected table with `GetByName`, including the tables #20 had left out, so Add or Update failed with `KeyNotFoundException` as soon as such a table had an identity column (`NullReferenceException` for a null name). It now skips a table that is not in the model. `PopulateForeignKeysAndNavProps` skips a foreign key whose child or parent entity name is null (it threw in `Contains(null)`); a foreign key to a left-out table was already skipped.
  - `Dependencies\SCF.Models\EntityDataModel\Entities\Entity.cs` `EntityCollection` keeps an entity with a null `N` without indexing it (as `PropertyCollection` does since 1.1.6.4), and `Contains(null)` is false. A saved model with a table such as `_1` opens again (it said "It is not a model file"), so it can be updated; `ModelNameCheck` reports it.
  - `App\SCF.App\ViewModels\ModelTree.cs`: table, view and column nodes show the store name when there is no C# name, so the tree search no longer throws on a null title.
  - `Dependencies\SCF.Utils\StoreUtils.cs` `GetRoutineTableResultType` renamed a result column with a null C# name to `Result` (the line was unreachable before #20), so the procedure stayed in the model with a column the database does not have. The rename is gone; the null name reaches the model builder, which leaves the routine out and reports it.
- New test `EngineUnitTests.AModelWithATableNameThatCannotBecomeAnIdentifierStillOpens`.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 48 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 49 passed, 4 skipped, 1 failed — `PolishTests.TheSolutionListSaysItIsLooking`, the known flaky test; it passes alone (1 passed).
- Scratch database `SFFixesReview2` on localhost (`_scratch\fixes\review2\db\r2.sql`), every object selected, `ModelBuilder.Populate` through `_scratch\fixes\review2\Probe`: the model builds; `dbo._1` (identity, foreign key to `Good`), `dbo.Odd` (identity, column `_`) and `dbo.UnderscoreCol` (result column `_`) are logged as `Not supported, left out: ...`; `Child` keeps its identity and only its foreign key to `Good`. Before the change the same run failed in `ApplyIdentityComputedValues`.
- GenCheck against the `final` snapshot: test `1424 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference`; ref `1783 identical, 0 different, 0 differ only in line endings or BOM, 0 not in the reference` (exit 0 both).
- CRLF: the five changed files OK.

Commit details

```
Stop the left-out-name paths from crashing (SF-146)

The identity and foreign-key steps skip tables that were left out as
not supported; an entity with no C# name is kept but not indexed, so
such a model opens; the tree shows the store name; a result column
with no C# name is no longer renamed to Result.

Bump version to 1.1.6.9.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.6.8 — 2026-11-09

Changes
- SF-143, section 6 (baselines and full verification), no code change. SF-143 is Done.
- The two GenCheck baselines were replaced, as agreed after the differences were listed by item: 195 files in the test baseline and 251 in the reference baseline. The old files moved to backup folders next to them; the hand-written `Extended` files and project files in the reference baseline were not touched, and nothing was written to the reference solution.
- The differences were exactly the expected output of review items #1 (1 file per model), #17 (2 per model), #19 (the same `Database.cs`, so no extra file), #7 (186 / 247 files), #8 (1 per model) and #3 (6 files, test model only; `AllTypeRepository.cs` is also one of #7's). Every other item produced no generated-output change.

Verification
- GenCheck after the baseline replacement: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both).
- SchemaCheck on the test model: 0 differences (exit 0).
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`). `SCF.Tests`: 47 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- Sync and build of the final solutions under `_scratch\fixes\final\`: the Coverage model builds with 0 errors; the SharpFactoryTest model builds with 2 errors, both the documented SF-083 case (the table `Coverage` in the schema `Coverage`: "'Coverage' is a namespace but is used like a type").
- Engine check, final: `compare.py capture-1.1.4.7.txt capture-1.1.6.6.txt` reports 30 operations with command/parameter differences and 29 with result differences, all the `AllTypes` operations of item #3 (listed there); no other table differs. `capture-1.1.6.6.txt` is the last capture: no later item changes the SQL text.
- CRLF: every file changed in this work passes the check; the new `.cs` files (`NameRules.cs`, `DbObjectOrder.cs`, `ModelNameCheck.cs`, `SqlVariantFilter.cs`) have no BOM.

Commit details

```
Replace the GenCheck baselines after the review fixes (SF-143, section 6)

The 195 + 251 differing files are exactly the expected output of items
#1, #17, #19, #7, #8 and #3; the old files are kept in the Old-1.1.4.7
folders. SchemaCheck, the tests, the generated solutions and the engine
check confirm the result. SF-143 is done.

Bump version to 1.1.6.8.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.6.7 — 2026-11-09

Changes
- SF-143, review items #16 and #18: no code change. Two backlog rows, both `Open`:
  - SF-144 (#16): IN/NOT IN lists of strings are written as `'value'` literals, not parameters and without the `N` prefix (`DatabaseSelect.cs` about 674–683, `Database.cs` about 251): a non-ASCII value on an nvarchar column matches nothing, and a null element throws. Changing it changes the generated SQL text, so it needs a decision.
  - SF-145 (#18): `UpdateOptimisticBatch` sends every entry as one command, so a few hundred entities exceed SQL Server's 2,100 parameters. Splitting it changes transaction and result behaviour, so it needs a design decision.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 47 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 49 passed, 4 skipped, 1 failed — `PolishTests.TheSolutionListSaysItIsLooking`, the known flaky test; it passes alone (1 passed).
- GenCheck: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both).

Commit details

```
Add the two backlog rows from the review (SF-143, items #16 and #18)

SF-144: string IN lists are literals without N. SF-145: the optimistic
batch is never split at the 2,100-parameter limit. Both need a decision.

Bump version to 1.1.6.7.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.6.6 — 2026-11-09

Changes
- SF-143, review item #3 (user: "sql variant columns should be skipped from any sql composition as if they did not exist"): new `Dependencies\SCF.Engine\SqlVariantFilter.cs`. `Apply` returns the same container when no model has a sql_variant anywhere; otherwise it clones the container with the existing `Clone()` methods, filters the copy and leaves the `.edmj` and the model the app shows unchanged.
  - A foreign key with a sql_variant column on either end is dropped, with the navigation properties that point at it on both entities (an empty `NPs` becomes null). A primary key with one of the columns is dropped (the table has no primary key); a unique key with one is dropped (an empty `UKs` becomes null). The sql_variant columns are then removed from the entity, each logged once.
  - A stored procedure or function with a sql_variant parameter is removed; a function with a sql_variant scalar return is removed. A result entity loses its sql_variant columns, and when nothing else remains it becomes null (procedure) or the function is removed.
  - `GenerationRunner.Run` applies the filter first, so Sync, the CLI, GenCheck and the tests all generate from the filtered model. `App\SCF.App\Services\CodePreview.cs` applies it too and finds the same model, schema and item in the copy (an empty preview when the item was removed).
  - `Repository\EntityRepoGenerator.cs`: the `IsPK` test now checks `keyInfo.KeyEntity.PK != null` before reading `PK.N`, for a parent that lost its primary key.
  - The engine-check harness outside the repository sets `SqlVariantCol` only for the old engine (`#if OLD_ENGINE`).
  - The `object?` Prop of a nullable sql_variant column (review item #4) is gone with this item: there is no sql_variant column left to give a Prop to.
- New tests in `EngineUnitTests`: the Coverage `AllTypes` loses only `SqlVariantCol` (same order, the source keeps it); a `Region` whose `RegionCode` is sql_variant loses `PK_Region`, `FK_Store_Region` with both navigation properties, and keeps `UK_Region_Name`; a procedure and a function with a sql_variant parameter are removed; a model without sql_variant is returned as the same instance.

Breaking change for users
- A user with sql_variant columns gets a different generated layer: the property disappears from the entity and its utils, the container, the property enum, the repository and the lookup. Reads no longer return the column. Inserting into a table with a NOT NULL sql_variant column that has no default now fails. A key that contains a sql_variant column disappears (a dropped primary key means the table has no primary key), and a stored procedure or function with a sql_variant parameter is not generated.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 47 passed, 3 skipped, 0 failed (the four new tests pass). `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- Scratch model (`_scratch\fixes\item3\Coverage.edmj`, `Region.RegionCode` with `"TId": 24`) synced into a new solution and built: 0 errors (after adding `Microsoft.SqlServer.Types`).
- GenCheck, test model: 1,418 identical, 6 different — exactly `SFTest.Entity\TestDb\Coverage\AllType.cs`, `...\PropertyEnums\AllTypeProp.cs`, `SFTest.Query\Props\TestDb\Coverage\AllTypeProperty.cs`, `SFTest.Entity.Utils\Utils\TestDb\Coverage\AllTypeUtils.cs`, `SFTest.Repository\TestDb\Coverage\AllTypeRepository.cs` and `SFTest.Repository\Lookups\RepoLookup.cs`. The differences are the property, enum member, container field, compare/copy/changes lines (the `GetChanges` list capacity is 40 instead of 41), the materializer line (later reader indexes one lower) and the lookup entries. `grep -rni "sqlvariant" 1.1.6.6/test`: nothing.
- GenCheck, reference model: 1,783 identical, 0 different (it has no sql_variant).
- Engine check against `capture-1.1.6.0.txt`: 852 operations, 889 commands, 1,767 parameters; commands/parameters differ in 30 operations and results in 29 — all on `AllTypes`: 16 alltype full, 17 alltype nulls, 29 alltype all, 30 alltype filled ByPK, 31 alltype nulls ByPK, 32 alltype top 2, 33 alltype all async, 93 alltype short in, 94 alltype short notin, 95 alltype short gt, 96 alltype byte in, 97 alltype byte le, 98 alltype decimal ge, 99 alltype money lt, 100 alltype float gt, 101 alltype bigint eq, 102 alltype bit eq, 103 alltype guid eq, 104 alltype char eq, 105 alltype nchar like, 106 alltype varchar starts, 107 alltype nvarcharmax like, 108 alltype varcharmax ends, 111 alltype dto gt, 112 alltype date col dateeq, 113 alltype smalldt year, 114 alltype dt2 le, 115 alltype intnull null, 811 alltype ToListAsync (async), 836 update alltype computed+rowversion. The result list is the same without 103 alltype guid eq. No other table differs. Saved as `capture-1.1.6.6.txt`.

Commit details

```
Skip sql_variant columns from every generated composition (SF-143, item #3)

SqlVariantFilter works on a copy just before generation: columns are
removed, and the keys, foreign keys, procedures and functions that
cannot exist without them are dropped. The model file and the app's
model are unchanged.

Bump version to 1.1.6.6.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.6.5 — 2026-11-09

Changes
- SF-143, review item #15:
  - `Dependencies\SCF.Engine\Sync\SolutionProjectHost.cs` `WriteFile` no longer overwrites an existing file at a generated path that has no `/*SFF*/` marker (it is the only writer of generated `.cs` files; project and solution files go elsewhere). It records the path in the new `SyncReport.UnmarkedFiles`.
  - `SolutionSync.FindBlockedFiles` adds each as `"<path> (not a Sharp Factory file)"`, so the existing "Nothing was written. This file cannot be written: ..." message stops Sync before anything is written.
  - New `ModelValidation.ValidatePathNames(ModelContainer)`: every model name and full project name (common layers and each model's layers) must not be rooted, contain `..`, a path separator or an invalid file name character; `DependenciesFolder` is split on `/` and `\` and each part must not be empty, `.` or `..` and must not contain those characters (a nested folder such as `src/Generated` still works). Called at the start of `SolutionSync.Run` and the CLI `generate`; the failure message is `"Nothing was written. These names cannot be used in file paths: <lines>"`.
  - `SolutionSync.Run`: when the preview run in `FindBlockedFiles` fails, the real run now returns that failure instead of going ahead.
  - New tests `SolutionSyncTests.AHandWrittenFileAtAGeneratedPathIsNotOverwritten` and `PathNamesThatEscapeTheSolutionStopSync`.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 43 passed, 3 skipped, 0 failed (the new tests and the existing `StaleSharpFactoryFilesAreDeletedAndUserFilesKept`, `AReadOnlyFileStopsSyncBeforeAnythingIsWritten`, `NewSlnxGetsEveryProjectReferenceAndFile`, `SecondSyncChangesNothing` and `ANestedDependenciesFolderIsUpToDateOnTheSecondSync` pass). `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- Reference baseline check (read only): of the 1,783 generated `.cs` files of the ref snapshot whose path exists in the reference baseline, 1,783 start with `/*SFF*/` and 0 do not.
- GenCheck: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both).

Commit details

```
Refuse to overwrite hand-written files and names that leave the solution (SF-143, item #15)

WriteFile skips a file at a generated path without the Sharp Factory
marker and Sync stops with it in the blocked list. Model, project and
dependencies-folder names are validated as path parts before a preview
or a write, and a failed preview now stops the real run.

Bump version to 1.1.6.5.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.6.4 — 2026-11-09

Changes
- SF-143, review item #20: a column named `_` or `@` became an empty C# name and `clean[clean.Length - 1]` threw `IndexOutOfRangeException` (also while loading an `.edmj`, which then said "It is not a model file"); `_1` became `1`, not an identifier. Such names are not supported: they are reported, never throw and never generate invalid code.
  - `Dependencies\SCF.Models\NameRules.cs`: new `IsValidIdentifier` (not empty, a letter or '_' first, then letters, digits and '_').
  - `Dependencies\SCF.Models\Utils.cs` `CleanIdentifier`: returns null when the cleaned name is empty and when the result is not a valid identifier. `GenerateEntityName` and `GeneratePropertyName` pass null through. Every name that is valid today keeps exactly the same result.
  - `Dependencies\SCF.Models\EntityDataModel\Properties\Property.cs`: `PropertyCollection` tolerates a null `N` (it is not indexed by name), so the reader can build an object and let the caller drop it.
  - `Dependencies\SCF.Utils\ModelUtils.cs`: `PopulateEntitiesPropsAndKeys`, `PopulateStoredProcsAndParams` and `PopulateFunctionsAndParams` take the `NotSupported` list; a table, view, procedure or function whose own name, column, parameter or result column gives a null identifier is left out as a whole and recorded (`"Tables: dbo.Odd (column '_' cannot become a C# name)"`). `ModelBuilder.Populate` writes the records after the model is built.
  - `Dependencies\SCF.Engine\ModelNameCheck.cs` `Find` also reports every entity, property, parameter and result column whose `N` is null.
  - A function's scalar return is not checked: the saved model has no C# name for it (the item does not list it, and the Coverage model's functions have none).
- New test `EngineUnitTests.NamesThatCannotBecomeIdentifiersGiveNull`; `ModelNameCheckFindsNamesTheAppDoesNotSupport` also covers a null property name.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 41 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- `ModelNameCheck.Find` on the three models (scratch app under `_scratch\fixes\item12`): 0, 0, 0.
- SchemaCheck on the test model: 0 differences (exit 0).
- GenCheck: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both): every name that is valid today is unchanged.

Commit details

```
Report names that cannot become C# identifiers (SF-143, item #20)

CleanIdentifier returns null instead of throwing or producing an
invalid name; the model builder leaves such an object out as a whole
and records it, and ModelNameCheck reports null names in a saved model.

Bump version to 1.1.6.4.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.6.3 — 2026-11-09

Changes
- SF-143, review item #12: database, schema and object names with characters the app cannot use are not supported (the schema reader embeds a full object name in its column queries, so a '.' or another special character breaks them silently). The reader's SQL is unchanged.
  - New `Dependencies\SCF.Models\NameRules.cs`: `IsSupportedObjectName` (letters, digits, '_' and spaces) for databases, tables, views, procedures, functions and sequences; `IsSupportedSchemaName` (letter or '_' first, then letters, digits and '_') for schema names.
  - `Dependencies\SCF.Utils\DbModelUtils.cs` leaves such objects out of `PopulateDbCategory` and records `"<category>: <schema>.<object> (the schema name has characters that are not supported)"` or `"(the name has characters that are not supported)"` in the new `DBObjectCategoryCollection.NotSupported`. `ModelBuilder.Populate` writes each as `Not supported, left out: <record>`; `ModelUpdater` returns them in the new `ModelUpdateResult.NotSupported` and no longer lists them as "no longer in the database"; the CLI `update` prints `not supported: <record>`.
  - `ModelValidation.ValidateDbInfo` rejects an unsupported database name with the new constant `DatabaseNameNotSupported`.
  - New `Dependencies\SCF.Engine\ModelNameCheck.cs` `Find(ModelContainer)` reports every unsupported database, schema and object name in a saved model (one line each). `SolutionSync.Run` and the CLI `generate` refuse the model before writing anything: `"Nothing was written. These objects are not supported: <lines>. Update the model to remove them."` (Sync failure / exit code 1). It is not in `ModelFileCheck`, so the app still opens the file for an update.
  - `Tests\SCF.Tests\QuotedNamesTests.cs` is now `TheReaderLeavesOutNamesThatAreNotSupported`: the objects under the `Sales's` schema are left out and listed (4 records), and the categories are empty.
  - New tests `EngineUnitTests.NameRulesKnowWhatTheAppSupports` and `EngineUnitTests.ModelNameCheckFindsNamesTheAppDoesNotSupport`.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 40 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- `QuotedNamesTests` ran against `SharpFactoryQuote's` on localhost (the database already existed; the four objects were in place): 1 passed.
- `ModelNameCheck.Find` on the three models (scratch app under `_scratch\fixes\item12`): `SharpFactoryTest.edmj` 0, `Fixtures\Coverage.edmj` 0, the reference model 0.
- SchemaCheck on the test model: 0 differences (exit 0).
- GenCheck: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both).

Commit details

```
Support only names the schema reader can use (SF-143, item #12)

NameRules defines the allowed characters; the reader leaves other
objects out and reports them through ModelBuilder, the CLI update and
ModelNameCheck, which makes Sync and generate refuse such a model
before writing anything.

Bump version to 1.1.6.3.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.6.2 — 2026-11-09

Changes
- SF-143, review item #8: `Query\Builders\FilterBuilderGenerator.cs` `GenerateHiddenObjectEquals` documented the hidden `Equals(object)` as returning `PredicateBuilder`; it returns `bool`. Its `<returns>` text now says `bool. Never call this method: the compiler rejects every call to it (Obsolete as an error).` The summary, attribute and body are unchanged.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 38 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- GenCheck: test model 1,423 identical, 1 different (`SFTest.Query\Query\Builders\FilterBuilder.cs`); reference model 1,782 identical, 1 different (the same file). The diff is only the `<returns>` line of `public new bool Equals(object val)`.

Commit details

```
Say what the hidden Equals returns and that it must not be called (SF-143, item #8)

The generated <returns> text says bool and that the compiler rejects
every call (Obsolete as an error).

Bump version to 1.1.6.2.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.6.1 — 2026-11-09

Changes
- SF-143, review item #7 (stale comments):
  - `Query\PropGenerator.cs`: the `FilterTypes` summary no longer mentions `Lookup.PropTypes`.
  - `Query\Props\PropertyFilterGenerator.cs`: the summary no longer mentions the Lookup tables.
  - `Repository\EntityInfoClassGenerator.cs`: the three default-sort comments say `List<ISortFilter>` instead of `SortFilters`.
  - Generator source comments in `Repository\BaseClassGenerator.cs` (3 places) and `Repository\InterfaceGenerator.cs` (6 places): `//NO NAV PROPERTIES, BASED ON QUERY` is now `//BASED ON QUERY: NAV PROPERTIES COME FROM THE QUERY (SelectQuery)`. `//NO NAV PROPERTIES, NO QUERY`, `//NO NAV PROPERTIES, DEFAULT SORTING` and `//NO NAV PROPERTIES, WITH SORTING` are unchanged.

Verification
- `grep -rn "Lookup.PropTypes\|Lookup tables\|SortFilters parameter" Dependencies --include=*.cs`: nothing.
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 38 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- GenCheck: test model 1,238 identical, 186 different; reference model 1,536 identical, 247 different (exit code 1 as expected for changed output). Every changed line is a comment: test 372 changed lines in 186 files — the 2 query files (`SFTest.Query\Query\Props\Prop.cs`, `...\PropertyFilter.cs`) plus 184 repository files with the default-sorting comment; ref 494 changed lines in 247 files — the 2 query files plus 245 repository files. No non-comment line differs.

Commit details

```
Describe the current API in the generated comments (SF-143, item #7)

The FilterTypes and PropertyFilter summaries no longer mention the old
Lookup tables; the default-sort comments say List<ISortFilter>; the
generator's "NO NAV PROPERTIES, BASED ON QUERY" comments say nav
properties come from SelectQuery.

Bump version to 1.1.6.1.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.6.0 — 2026-11-09

Changes
- SF-143, review item #17: `Dependencies\SCF.CodeGenerator\Database.cs` `SqlText.AppendNumber` measured `NumberFormatInfo.CurrentInfo.NegativeSign.Length` and formatted with the current culture; under cultures whose minus sign is U+2212 (e.g. sv-SE) a negative number made invalid SQL. It now measures one character for the minus sign and formats with `CultureInfo.InvariantCulture`; its doc comment and the measuring comment say so. `DatabaseSelect.cs` `WriteList`'s summary says numbers are written with the invariant culture.
- The generated SQL text is identical on an en-US machine; the minus sign no longer depends on the machine's culture.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 38 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- GenCheck: test model 1,422 identical, 2 different (`SFTest.Repository\SQLEngine\Database.cs`, `SFTest.Repository\SQLEngine\DatabaseSelect.cs`); reference model 1,781 identical, 2 different (the same two files). The diffs are only the two comment texts, the `_length++;` line and the `TryFormat` line in the item.
- Engine check: 852 operations, 889 commands, 1,767 parameters — 0 command/parameter differences, 0 result differences against `capture-1.1.4.7.txt` (exit 0); saved as `capture-1.1.6.0.txt`.

Commit details

```
Write numbers in the SQL text with the invariant culture (SF-143, item #17)

AppendNumber measures a one-character minus sign and formats with
CultureInfo.InvariantCulture, so a negative IN-list value is valid SQL
under any culture. On en-US the SQL text is unchanged.

Bump version to 1.1.6.0.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.5.9 — 2026-11-09

Changes
- SF-143, review item #19: `Dependencies\SCF.CodeGenerator\Database.cs` (the template written into every generated Repository project) documents `RegisterModelConnectionString` with the prescribed summary: call it once per model, at start-up, before any query; a second call for the same model throws and the registry must not change while queries read it. No code change; no lock, no override method (SF-138 stays as decided).

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 38 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- GenCheck: test model 1,423 identical, 1 different (`SFTest.Repository\SQLEngine\Database.cs`); reference model 1,782 identical, 1 different (the same file). The diff is only the 4 comment lines of the summary in the item (its text says "3"; the prescribed block is 4 lines).
- Engine check: not run (comment only).

Commit details

```
Document RegisterModelConnectionString (SF-143, item #19)

The generated template says the method is called once per model at
start-up and that the registry does not change while queries read it.

Bump version to 1.1.5.9.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.5.8 — 2026-11-09

Changes
- SF-143, review item #21: the app turns Sync and Preview off when a model in the file has `Synced == YesOrNo.Yes`; the CLI never checked it. The check and its message moved to `Dependencies\SCF.Engine\ModelFileCheck.cs` as the public static methods `SyncedModelNames(ModelContainer)` and `SyncBlockText(ModelContainer)` (message without " (as in the old app)"). `App\SCF.App\ViewModels\SyncPageViewModel.cs` calls them, with the same behaviour. `App\SCF.Cli\Program.cs` `sync` prints the message to standard error and returns 1 before doing anything, including with `--preview`.
- New test `EngineUnitTests.ASyncedModelTurnsSyncOff`: the exact message for `Models[0].Synced = YesOrNo.Yes`, and null when no model is marked.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 38 passed, 3 skipped, 0 failed (the new test passes). `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- By hand: a scratch copy of `Coverage.edmj` with `"Synced": 1` next to `"Name"` — `sharpfactory sync <copy> <scratch>/App.slnx` prints `Model TestDb is marked as synced, so Sync is turned off for this file.` and exits 1; nothing is written; the same with `--preview` also exits 1. The unmarked fixture model syncs into a new solution (exit 0).
- GenCheck: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both).
- Searched the source and docs for "as in the old app": no other place (only stale binaries under `obj` still contain the old string).

Commit details

```
The CLI refuses a file with a model marked as synced (SF-143, item #21)

SyncedModelNames and SyncBlockText live in ModelFileCheck; the app view
model and the CLI sync command both use them, and sync exits 1 before
writing anything, --preview included.

Bump version to 1.1.5.8.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.5.7 — 2026-11-09

Changes
- SF-143, review item #22 (five small fixes):
  - (a) `Dependencies\SCF.Models\EntityDataModel\Model\ModelContainer.cs`: `OnPropertyChanged(nameof(_commonSettings))` is `nameof(CommonSettings)`.
  - (b) `Dependencies\SCF.Models\EntityDataModel\Properties\Property.cs`: `PropertyCollection.ClearItems` also clears `_itemsByStoreName`.
  - (c) `Dependencies\SCF.Utils\DbModelUtils.cs` ordered database objects with the user's culture. The new `Dependencies\SCF.Utils\DbObjectOrder.cs` compares with `StringComparer.InvariantCulture` (the same order as en-US before), used at both places (`selected.Sort(DbObjectOrder.ByName)`; `dbObjects.Sort(DbObjectOrder.BySchemaThenName)`). `GetDbObjectName` and `GetDbObjectSchemaName` are gone (nothing else used them).
  - (d) `App\SCF.App\Services\CodePreview.cs` saves `IOUtils.CreateFolders` and restores that value in `finally` instead of always setting `true`.
  - (e) `Dependencies\SCF.Utils\IOUtils.cs` `SaveFile` writes a temporary file in the same folder and moves/replaces it, deleting the temporary file on failure. `Dependencies\SCF.Engine\Settings\AppSettingsStore.cs` saves through it.
- New test `EngineUnitTests.SavingAModelTwiceLeavesNoTemporaryFile`: two saves of the Coverage model to the same file leave exactly one file in the folder and the file loads.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 37 passed, 3 skipped, 0 failed (the new test and `SettingsRoundTripInTheirOwnFolder` pass). `SCF.App.Tests`: 49 passed, 4 skipped, 1 failed — `PolishTests.TheSolutionListSaysItIsLooking`, the known flaky test; it passes alone (1 passed).
- SchemaCheck on the test model: 0 differences (exit 0), so the object order is the same as before.
- GenCheck: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both).

Commit details

```
Five small fixes (SF-143, item #22)

The CommonSettings notification names the property; clearing a property
collection clears both indexes; database objects sort with the invariant
culture; the code preview restores CreateFolders; model and settings
files are written to a temporary file and moved into place.

Bump version to 1.1.5.7.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.5.6 — 2026-11-09

Changes
- SF-143, review item #11: `CommonSettings.UseRootNSInProjectName` has the initializer `YesOrNo.Yes`, and `JsonUtils` saves with `DefaultValueHandling.Ignore`; `No` is 0, so it was never written and read back as `Yes`. The custom contract resolver now sets `DefaultValueHandling.Include` for that one property, in `Dependencies\SCF.Utils\JsonUtils.cs`. No other setting has the problem.
- New test `EngineUnitTests.NotUsingTheRootNamespaceInProjectNamesIsSaved`: saving a model with `No` and loading it gives `No`, and a file without the setting reads as `Yes`.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 36 passed, 3 skipped, 0 failed (the new test passes; `ACloneOfAModelSavesExactlyLikeTheModel` still passes, so an unchanged model saves byte-identically). `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- GenCheck: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both).

Commit details

```
Always write UseRootNSInProjectName in the model file (SF-143, item #11)

Its default is Yes (1) and the saver writes only non-defaults, so No (0)
was lost on save. The contract resolver includes that one property.

Bump version to 1.1.5.6.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.5.5 — 2026-11-09

Changes
- SF-143, review item #14: `Dependencies\SCF.Utils\StoreUtils.cs` created the `repeatedProps` dictionary inside the per-column loop of `GetRoutineTableResultType`, so `SELECT a.Id, b.Id, c.Id` produced `Id, Id1, Id1` and the property collection threw. The dictionary is created once after `var props = new PropertyCollection(result);`, with `StringComparer.OrdinalIgnoreCase` because the collection compares names case-insensitively.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 49 passed, 4 skipped, 1 failed — `PolishTests.TheSolutionListSaysItIsLooking`, the known flaky test; it passes alone (1 passed).
- GenCheck: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both).
- SchemaCheck on the test model: 0 differences (exit 0).
- Scratch database `SFFixesScratch` on `localhost` (created for this item), read through `ModelBuilder.ReadDatabaseObjects` and `ModelBuilder.Populate` in a scratch console app under `_scratch\fixes\item14\Probe` (the CLI has no "add a model" command): `dbo.DupTable` (`SELECT a.Id, b.Id, c.Id FROM dbo.T a CROSS JOIN ...`) gives result columns `Id`, `Id1`, `Id2`.
- The review's own `dbo.Dup` (`SELECT 1 AS Id, 2 AS Id, 3 AS Id`) gives no result columns at all, before and after this change: SQL Server returns an empty `IsHidden` for columns that do not come from a table, and the existing reader skips those columns. That is a separate pre-existing limitation, not part of this item; the duplicate-name fix itself was verified with `dbo.DupTable`.

Commit details

```
Count repeated result column names per routine, not per column (SF-143, item #14)

repeatedProps is created once before the column loop and compares
names case-insensitively, so a third Id becomes Id2 instead of Id1.

Bump version to 1.1.5.5.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.5.4 — 2026-11-09

Changes
- SF-143, review item #13: `Repository\EntityRepoGenerator.cs` `Helpers.GenerateCaseBodyForSwitchForAssociateNavPropResult` built the null check of a composite foreign key with `=` and an `i > 0` separator, so its second nullable column generated `if(|| !c.X.HasValue)` (not compilable) and only the last nullable column was checked. `arePropsNull` now accumulates with `+=` and `" || "` between parts; the `conditionSeparator` local is gone. A key with one nullable column writes exactly what it wrote before.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 49 passed, 4 skipped, 1 failed — `PolishTests.TheSolutionListSaysItIsLooking`, the known flaky test; it passes alone (1 passed).
- GenCheck: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both).
- Scratch models (`_scratch\fixes\item13\a` and `\b`, `FK_Store_Region` on `Store`): in `a` only `RegionCode` nullable, in `b` both columns nullable. Both synced into new solutions and built: 0 errors. The generated `StoreRepository.cs` line 303 reads:
  - `a`: `if(string.IsNullOrWhiteSpace(c.RegionCode))`
  - `b`: `if(string.IsNullOrWhiteSpace(c.CountryCode) || string.IsNullOrWhiteSpace(c.RegionCode))`

Commit details

```
Fix the null check of a composite foreign key (SF-143, item #13)

arePropsNull accumulates every nullable child column with || instead of
overwriting the previous check. A single nullable column is unchanged.

Bump version to 1.1.5.4.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.5.3 — 2026-11-09

Changes
- SF-143, review item #2: `Query\PropGenerator.cs` `EntityProps.Generate` writes a container file in the prop enum's namespace that names the nav enum with its short name. When an entity has navigation properties and the prop enum and nav enum layers have different namespaces, the file now adds the nav enum namespace to its usings (the same check `EntityRepoGenerator` does). The using list capacity went from 3 to 4.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- GenCheck: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both): both models use one namespace for the two layers, so nothing changes there.
- Scratch model (`_scratch\fixes\item2\Coverage.edmj`, `NavPropEnum` namespace `Entity` changed to `Entity.NavEnums`) synced into a new solution and built: 0 errors (after adding `Microsoft.SqlServer.Types` for the geography/geometry columns). `Props\TestDb\Coverage\RegionProperty.cs` contains `using SFTest.Entity.NavEnums.TestDb.Coverage;`, the namespace the generated `RegionNavProp.cs` declares.

Commit details

```
Add the nav enum namespace to a container file when it differs (SF-143, item #2)

EntityProps.Generate adds the NavPropEnum layer namespace to the
container's usings when it is not the PropEnum namespace, so the
generated Query project compiles with split layers.

Bump version to 1.1.5.3.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.5.2 — 2026-11-09

Changes
- SF-143, review item #1: `ByPK(id, null)` threw `NullReferenceException`. `Repository\BaseClassGenerator.cs` `StoreQueries.GenerateSelectSingleWithContainerNavProps` now writes `navprops?.Items`, so a null `NavProps` reaches the internal overload (which accepts null) and returns the row without navigation properties, as before SF-141.

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- GenCheck: test model 1,423 identical, 1 different (`SFTest.Repository\BaseClasses\RepositoryBase.cs`); reference model 1,782 identical, 1 different (the same file). The diff is exactly the two generated lines:
  `return SelectSingle(where, orderby, navprops?.Items);` and `return await SelectSingleAsync(where, orderby, navprops?.Items);`.
- Engine check: not run (the item says it does not change; this line never runs SQL differently).

Commit details

```
Let ByPK(id, null) return the row without nav props (SF-143, item #1)

The generated SelectSingle/SelectSingleAsync overloads pass
navprops?.Items to the internal overload, which accepts null.

Bump version to 1.1.5.2.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.5.1 — 2026-11-09

Changes
- SF-143, review item #10:
  - `Repository\EntityRepoGenerator.cs`: the unused `propEnum` and `navPropEnum` locals of `Generate` are gone.
  - The local `propEnum` that holds `Common.GeneratePropClassName(...)` (the container, not the enum) is `containerName` now, with every use in the same method: `EntityRepoGenerator.cs` (8 declarations with their uses), `EntityInfoClassGenerator.cs`, `Entity\EntityUtilGenerator.cs`, `Entity\EntityUtilsMethodSignatures.cs`, and the parameter of `RepoGenerator.Helpers.GenerateKeysForSelectSingle` and `GenerateKeysForSingleSelectHelper`. Variables holding `GeneratePropEnumName`/`GenerateNavPropEnumName` are unchanged.
  - `Repository\BaseClassGenerator.cs`: the five unused `var genericProp = Common.Names.GenericProp;` locals are gone.
  - `Repository\InterfaceGenerator.cs`: the unused `bool hasNavProps` parameter is gone from `GenerateGetTop`, `GenerateGetFirstOrDefault`, `GenerateGetFirst`, `GenerateGetSingleOrDefault`, `GenerateGetSingle` and `GenerateGetList`, and from their calls. `GenerateGetAll` keeps it (it uses it).

Verification
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 49 passed, 4 skipped, 1 failed — `PolishTests.TheSolutionListSaysItIsLooking`, the known flaky test; it passes alone (1 passed).
- GenCheck: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both). A renamed variable writes the same text.

Commit details

```
Clean up unused and misnamed variables (SF-143, item #10)

The container locals are containerName; two unused locals in
EntityRepoGenerator, five unused genericProp locals and six unused
hasNavProps parameters are gone. Generated output unchanged.

Bump version to 1.1.5.1.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.5.0 — 2026-11-09

Changes
- SF-143, review item #6: the generator methods nobody calls are out.
  - `Repository\BaseClassGenerator.cs`: the six dead methods `GetTopMethods.GenerateWithNavProps`, `GetFirstOrDefaultMethods.GenerateWithNavProps`, `GetFirstMethods.GenerateWithNavProps`, `GetSingleOrDefaultMethods.GenerateWithNavProps`, `GetSingleMethods.GenerateWithNavProps` and `GetListMethods.GenerateGetListWithNavProps`.
  - `Repository\RepoMethodSignatures.cs`: `UpdateMethods.GenerateUpdateAny`, `DeleteMethods.GenerateDeleteAny`, their now-unused helpers `GenerateFilterListParam` and `GenerateValuesToSetParam`, the six commented-out `GenerateFilterListParam` calls, and the `suppressGeneration` parameter of `RetrieveMethods.GenerateGenericGetTopNoQuery` (it now declares the method unconditionally).
  - `Repository\InterfaceGenerator.cs`: the three commented-out blocks that called the removed methods.
  - The used methods with similar names stay: `StoreQueries.GenerateUpdateAny(bool)`/`GenerateDeleteAny(bool)`, the private `GenerateDeleteAny()`/`GenerateUpdateAny()`, every `...BasedOnQuery` and every `GenerateNoNavProps`.
- Removing the six commented calls left a double blank line in each place; the file was collapsed back to single blank lines (IDE2000 is an error here).

Verification
- `grep -rn "GenerateWithNavProps\|GenerateGetListWithNavProps\|GenerateFilterListParam\|GenerateValuesToSetParam\|suppressGeneration" Dependencies --include=*.cs`: nothing.
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 50 passed, 4 skipped, 0 failed.
- GenCheck: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both).

Commit details

```
Remove the generator methods nobody calls (SF-143, item #6)

Six GenerateWithNavProps variants, GenerateUpdateAny/GenerateDeleteAny
(without a query), their helpers and the suppressGeneration flag are
gone, with the commented-out calls that mentioned them. Generated
output unchanged.

Bump version to 1.1.5.0.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.4.9 — 2026-11-09

Changes
- SF-143, review item #5: `Common.Names.GenericNavProp` (the old `TNavPropEnum` name) is removed. Its only readers were 8 variables in `Repository\RepoMethodSignatures.cs` that passed it to `GenerateQueryParam`, which ignored it; that overload is now `GenerateQueryParam(List<MethodParameter> methodParams, string propClass)`. The entity overload lost its ignored `hasNavProps` parameter too, at its 8 callers. The dead commented lines mentioning `genericNavProp` in `Repository\BaseClassGenerator.cs` are gone.
- Correction to the 1.1.4.7 entry: `GenericNavProp` was only read by the ignored parameter; no method had to go.
- `QueryConstants._genericNavProp` is a different thing (a generic parameter named `TProps` constrained to `NavPropertyContainer`) and is unchanged.

Verification
- `grep -rn "GenericNavProp\|genericNavProp" Dependencies --include=*.cs`: only `_genericNavProp` remains, in `QueryConstants.cs`, `NavPropsBuilderGenerator.cs`, `NavPropQueryExtensionsGenerator.cs` and `BaseClassGenerator.cs`, as expected.
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 49 passed, 4 skipped, 1 failed — `PolishTests.TheSolutionListSaysItIsLooking`, the known flaky test; it passes alone (1 passed).
- GenCheck: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both).

Commit details

```
Remove GenericNavProp and the ignored parameters (SF-143, item #5)

GenerateQueryParam takes the container name only; the entity overload
loses its ignored hasNavProps, and the old commented parameter lines in
BaseClassGenerator are gone. Generated output unchanged.

Bump version to 1.1.4.9.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.4.8 — 2026-11-09

Changes
- SF-143, review item #9 (from the code review of 1.1.4.7): `Dependencies\SCF.CodeGenerator\Repository\BaseClassGenerator.cs` and `Dependencies\SCF.CodeGenerator\Repository\StoredProcsGenerator.cs` had LF-only line endings (2,014 and 188 lines). They are converted to CRLF; nothing else in them changed. The byte counts grew by exactly the converted line counts (98,471 to 100,485 and 8,812 to 9,000) and both files keep their BOM.
- A scan of the repository (370 files: `.cs`, `.csproj`, `.md`, `.axaml`, `.cshtml`, `.json`, `.yml`, `.js`, `.css`, `.py`, `.sql`, `.edmj`, outside `bin`, `obj` and `.vs`) found no other LF-only file. The known ones listed in the review (`.gitignore`, `.gitattributes`, `.dockerignore`, `.claude\launch.json`, `.claude\settings.json`, `.claude\hooks\keep_line_endings.py`, `App\SCF.App\Packaging\macOS\Info.plist`) stay as they are.

Verification
- CRLF check: `OK` for both files.
- `dotnet build SCF.slnx --no-incremental`: 0 errors, 1 warning (the known CS0618 in `Tests\SCF.App.Tests\TestSupport.cs:132`).
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 49 passed, 4 skipped, 1 failed in a full run — `PolishTests.TheSolutionListSaysItIsLooking`, the known flaky test; it passes alone (1 passed).
- GenCheck: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit code 0 both).
- Engine check: not run (line endings only; no generated text changes).

Commit details

```
Convert the two LF-only generator files to CRLF (SF-143, item #9)

BaseClassGenerator.cs (2,014 lines) and StoredProcsGenerator.cs
(188 lines) are CRLF now; no other text changed. A repository scan
found no other LF-only file outside the known list.

Bump version to 1.1.4.8.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.4.7 — 2026-11-09

Changes
- SF-141 follow-up (user: "files not called can be removed"): the three generator source files that no longer write anything are out of the repository — `Query\LookupGenerator.cs`, `Filters\QueryFilterCollectionGenerator.cs`, `Filters\SortFilterCollectionGenerator.cs`. They were moved to an archive folder outside the repository, not deleted.
- The `Names` entries nothing reads any more are gone: `FilterLookup`, `QueryFilterCollection`, `SortFilterCollection`, `TypedFilterBuilder`, `TypedFilterBuilderExtensions`, `QueryBase`, `QueryWrapperBase`, `QueryBuilderBase`, `GenericQuery`, `GenericQueryBuilder`. `GenericNavProp` stays until the unused generic navigation methods that still read it are cleaned.

Verification
- `dotnet build SCF.slnx`: 0 errors. `SCF.Tests`: 35 passed, 3 skipped, 0 failed.
- The generated output is unchanged: the removed files wrote nothing, and the removed names were read only by them.

Commit details

```
Remove the generator files that write nothing (SF-141)

LookupGenerator, QueryFilterCollectionGenerator and
SortFilterCollectionGenerator are out of the repository (moved to the
test archive), and the Names entries nothing reads are gone. Generated
output unchanged.

Bump version to 1.1.4.7.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.4.6 — 2026-11-09

Changes
- SF-141 verification (`GENERATOR_CHANGES.md` section 10.1), no code changes. SF-141 is Done.
- The two GenCheck baselines were replaced, as agreed after the expected differences were listed: the test baseline and the reference baseline now hold the new output; the stale generated files were moved to `Baseline.Old` and `ReferenceBaseline.Old`, and the hand-written `Extended` files and project files in the reference baseline are untouched. Nothing was written to the reference solution.
- The two harnesses outside the repository were adapted to the container API, each with its own `NEW_API` constant: `EngineCheck\Harness\NavApi.cs` aliases the one- and two-parameter query types and builds the `NavProps` collections; `RefCheck\Harness\Walk.cs` finds the containers and nav containers by reflection and calls the extension conditions by reflection (dynamic dispatch cannot see extension methods). The old builds of both harnesses still compile.

Verification
- `dotnet build SCF.slnx`: 0 errors. `SCF.Tests`: 35 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 49 passed, 4 skipped, 1 failed (`PolishTests.TheSolutionListSaysItIsLooking`, a UI timing test that passes alone; unrelated).
- GenCheck, after the baseline change: test model 1,424 identical, 0 different; reference model 1,783 identical, 0 different (exit 0 both).
- SchemaCheck: 0 differences.
- Sync into a new solution outside the repository and build: 0 errors for the Coverage fixture model. The SharpFactoryTest model fails only on the documented SF-083 case (a table named like its schema).
- CompileChecks (copy, new API): 39 of 39 misuse lines fail to compile.
- FilterParity (copy, new API): 9,680 filter cases, 0 different; 132 typed condition methods, 116 exercised (no column of an exact type for the other 16), 0 different. The matrix uses only values the typed factory can hold; wrong types are compile errors, covered by CompileChecks.
- Engine check: 852 operations, 889 commands, 1,767 parameters — 0 differences in commands, parameters or results against `capture-1.1.3.6.txt`.
- RefCheck against `AppDbTest`: 7,936 operations, 7,722 commands; the ordered command/parameter stream is identical position for position, and every result is identical except one operation where the old recording hit `Execution Timeout Expired`. 18 operations have a command recorded under a neighbouring operation's label: the commands are in the same order and only the block marker differs (the diagnostic event of an async command arrives on another thread); the same artifact appears in the recording made before this work.

Commit details

```
Query API redesign: the full verification (SF-141)

GenCheck baselines replaced as agreed, SchemaCheck clean, the generated
solution compiles, 39/39 misuse lines fail, FilterParity 9,680 cases and
132 methods identical, engine check zero differences, RefCheck command
stream identical. Harnesses take the container API under NEW_API.

Bump version to 1.1.4.6.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.4.5 — 2026-11-09

Changes
- SF-141, step 7 of the query API redesign (`GENERATOR_CHANGES.md` section 9, step 7): the SF tests.
  - `TypedPropsTests` (renamed `TheCodePreviewShowsATablesContainer`) checks the new preview output: `WarehouseProperty.cs`, `public sealed class WarehouseProperty : NavPropertyContainer`, and the field `new Prop<WarehouseProperty, int>((int)WarehouseProp.Id, "Id", false)`.
  - Searched both test projects for `TypedFilterBuilder`, `QueryFilters`, `SortFilters`, `Lookup`, `NavProperty` and `Property>`; this is the only test that asserted generated text.

Verification
- `dotnet build SCF.slnx`: 0 errors, the same CS0618 warning.
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 49 passed, 4 skipped, 1 failed — `PolishTests.TheSolutionListSaysItIsLooking`, a UI timing test that also failed and then passed on its own before step 1 (not related to the generated output).

Commit details

```
Query API redesign step 7: the tests (SF-141)

The code preview test checks the Warehouse container instead of the
old static typed class. No other test asserts generated text.

Bump version to 1.1.4.5.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.4.4 — 2026-11-09

Changes
- SF-141, step 6 of the query API redesign (`GENERATOR_CHANGES.md` 6.5 to 6.7): the entity info, the entity utils and the stored procedure repositories.
  - `EntityInfoClassGenerator`: the default sort and the unique key sorts are `new List<ISortFilter>(n){ SortFilter.New(XProperty.M), }`. The `PropertyInfo` dictionaries keep `(int)XProp.M`.
  - `EntityUtilGenerator` and `EntityUtilsMethodSignatures`: `GetChanges` returns `List<IQueryFilter>` and builds it with `QueryFilter.New(XProperty.M, FilterConditions.Equals, value)`, still null when nothing changed; the generated utils file gets `using System.Collections.Generic`.
  - `StoredProcsGenerator`: the parameters are a `List<IQueryFilter>` built with `QueryFilter.New(X_RequestProperty.P, ...)` and passed as they are (no `IFilters`); the output parameters keep `(int)X_RequestProp.P`.
- The sql_variant skip in the containers is removed: the container is now the only way the generated code builds a filter, so every column needs its `Prop`. `Prop<XProperty, object>` compiles; the old static typed class skipped those columns only because it was an optional second API.

Verification
- `dotnet build SCF.slnx`: 0 errors, the same CS0618 warning.
- Generated the Coverage model and compiled all five generated projects together outside the repository: **0 errors**. This is the first step where the generated code compiles again.
- Grepped the generated output: no `QueryFilters<`, `SortFilters<`, `IFilters`, `TPropEnum`, `TNavPropEnum` or `TypedFilterBuilder`; the only `Lookup.` is the word in a comment. No `Lookups\Lookup.cs`, `QueryFilters.cs`, `SortFilters.cs` or `TypedFilterBuilder*.cs` files are written.
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed.

Commit details

```
Query API redesign step 6: entity info, utils and stored procedures (SF-141)

Default and unique key sorts are List<ISortFilter> from the containers;
GetChanges returns List<IQueryFilter>; stored procedure parameters are
List<IQueryFilter> built with QueryFilter.New on the request container.
The generated solution compiles again. sql_variant columns get a Prop
because the container is now the only filter API.

Bump version to 1.1.4.4.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.4.3 — 2026-11-09

Changes
- SF-141, step 5 of the query API redesign (`GENERATOR_CHANGES.md` 6.3, 6.4): the repository signatures, the interfaces and the entity repositories.
  - `RepoMethodSignatures`: `GenerateQueryParam` always writes `Query<XProperty>` (the container) and the generic overload `Query<TProps>`; `GenerateNavPropParam` writes `NavProps<XProperty>`; `GenerateFilterListParam` and `GenerateValuesToSetParam` write `List<IQueryFilter>`; `GenerateSortFilterListParam` writes `List<ISortFilter>`.
  - `InterfaceGenerator`: the second member per query-based method (`Query<X, XNav>`) is no longer written, so no duplicate signatures. `ById`, `ByPK` and `ByUK` keep their `NavProps<XProperty>` overloads for entities with navigation properties.
  - `EntityRepoGenerator`: the base class is `ReadableRepositoryBase`/`WritableRepositoryBase` plus its `Nav` variant, `<Entity, XProperty>`. The keys, insert predicates, changes and delete predicates build `List<IQueryFilter>` with `QueryFilter.New(XProperty.M, ...)`. The navigation property code keeps the enums (`(XNavProp)p.Value`, the `case` labels, the `PropertyInfo` key pairs).

Verification
- `dotnet build SCF.slnx`: 0 errors, the same CS0618 warning.
- Generated the Coverage model and compiled all five generated projects together outside the repository: only the entity utils fail (`QueryFilters<>`, step 6); the interfaces and the repositories compile. Spot-checked: `Query<EmployeeProperty>`, `NavProps<EmployeeProperty>` only on `ByPK` of an entity with nav props, keys as `new List<IQueryFilter>{ QueryFilter.New(CategoryProperty.Id, ...) }`.
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed.

Commit details

```
Query API redesign step 5: repository signatures and interfaces (SF-141)

Query<XProperty> and NavProps<XProperty> everywhere, List<IQueryFilter>
and List<ISortFilter> parameters, no Query<X, XNav> interface members.
Repositories build their keys and predicates from the containers; the
navigation property code keeps the enums.

Bump version to 1.1.4.3.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.4.2 — 2026-11-09

Changes
- SF-141, step 4 of the query API redesign (`GENERATOR_CHANGES.md` 6.2): the four repository base classes.
  - `ReadableRepositoryBase<TEntity, TProps> where TProps : PropertyContainer`, `ReadableNavRepositoryBase<TEntity, TProps> where TProps : NavPropertyContainer` (derived from the readable one), `WritableRepositoryBase<TEntity, TProps>` and `WritableNavRepositoryBase<TEntity, TProps>` (derived from their readable counterparts). No enum type parameter remains; two new names in `Names`.
  - `DefaultSort` is a `List<ISortFilter>`. `ComposeKeys`, `ComposeInsertPredicate` and `GetChanges` are abstract and return `List<IQueryFilter>`.
  - Every `QueryFilters<TPropEnum>`/`SortFilters<TPropEnum>` parameter is a `List<IQueryFilter>`/`List<ISortFilter>`; the `?.IFilters` conversions are gone.
  - The public read/write methods take `Query<TProps>` and go through the new `protected virtual SelectQuery(QueryWrapper<TProps>, PaginationSettings, int)` and its async twin. The nav base overrides them: no navigation properties calls the base, otherwise the nav `SelectMany`. The duplicated nav method sets are no longer written.
  - The nav base adds `SelectSingle`/`SelectSingleAsync` overloads taking `NavProps<TProps>` (passing `Items` to the internal overload) and keeps the nav `SelectMany`.
  - Everything SF added beyond the reference solution stays: `CalculateListCapacity`, `listCapacity`, `MaterializeResult` with pagination, `Merge`, `HasTriggers`, `shareConnection`.

Verification
- `dotnet build SCF.slnx`: 0 errors, the same CS0618 warning.
- Generated the Coverage model: the four bases have the new names and signatures; `Query<TProps>` everywhere, `SelectQuery` virtual in the readable base and overridden in the nav base, `NavProps<TProps>` overloads present, no `IFilters` left.
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed.
- The generated solution does not compile yet: the entity repositories and interfaces still pass the enums (steps 5 and 6).

Commit details

```
Query API redesign step 4: the repository base classes (SF-141)

The four bases take <TEntity, TProps>; DefaultSort, keys, insert
predicates and changes use List<IQueryFilter>/List<ISortFilter>; the
read methods take Query<TProps> and go through a virtual SelectQuery
the nav base overrides. The duplicate nav method sets are gone.

Bump version to 1.1.4.2.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.4.1 — 2026-11-09

Changes
- SF-141, step 3 of the query API redesign (`GENERATOR_CHANGES.md` 5.4): the containers replace the static `XProp` classes.
  - `PropGenerator.EntityProps` writes one sealed `XProperty : PropertyContainer` (or `: NavPropertyContainer` when the entity has navigation properties) with one `Prop<XProperty, T>` per column and a private constructor. Each field casts the enum: `new Prop<XProperty, T>((int)XProp.M, "M", isNullable)`. Nullability is `p.Nul != YesOrNo.No`; the sql_variant skip and `ComposeValueType` stay as they were.
  - When the entity has navigation properties, the same file also gets the sealed `XNavProperty` with one `NavProp<XProperty, TTarget>` per navigation property, in the nav enum's order and with the same member set (`EnumsGenerator.NavPropertyEnum`). The target is the container of the entity on the other end of the foreign key (`nl.End == NavPropertyEnd.Parent` → parent, else child), fully qualified in the target schema's PropEnum namespace.
  - Stored procedures: a sealed `{N}_RequestProperty : PropertyContainer` per procedure with parameters, one `Prop` per parameter, in the parameter enum's order, written next to the schema's entity containers.
  - `ProcessQuery` loops the stored procedures too; `CodePreview` shows the procedure's container.

Verification
- `dotnet build SCF.slnx`: 0 errors, the same CS0618 warning.
- Generated the Coverage model: 174 files, the containers written as `Props\<model>\<schema>\<Entity>Property.cs` (and `<Proc>_RequestProperty.cs`); the nav container appears only for entities with navigation properties; the enum file names follow the step-1 swap.
- Compiled the whole generated `SFTest.Query` + `SFTest.Entity` outside the repository: 0 errors, containers included.
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed. `SCF.App.Tests`: not run for this step (its generated-text tests change with step 7).

Commit details

```
Query API redesign step 3: the containers (SF-141)

XProperty is the sealed container with one typed Prop per column;
XNavProperty holds one typed NavProp per navigation property with the
target container from the foreign key. Stored procedures get
X_RequestProperty. The static XProp classes are no longer written.

Bump version to 1.1.4.1.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.4.0 — 2026-11-09

Changes
- SF-141, step 2 of the query API redesign (`GENERATOR_CHANGES.md` 5.1 to 5.3): the Query project's common files.
  - `Query<TProps>` is one sealed class (`QueryGenerator`); `QueryBase` and the `Query<TPropEnum, TNavPropEnum>` form are gone. `QueryWrapperGenerator` writes one `QueryWrapper<TProps>` with `List<IQueryFilter>`/`List<ISortFilter>` properties and the open/closed expression counts computed in the constructor; `QueryWrapperBase` is gone. `QueryBuilderGenerator` writes one `QueryBuilder<TProps>` with an internal constructor.
  - `PredicateBuilderGenerator`: the typed `Where<TValue>(Prop<TProps, TValue>)`/`Or` returning `FilterBuilder<TProps, TValue>`, the group overloads and `AddCondition` using `prop.CreateFilter`; the end-of-group mark is a `PropertyFilter` cast. The untyped parameter syntax is gone.
  - `FilterBuilderGenerator` now writes the typed `FilterBuilder<TProps, TValue>` (absorbing `PropGenerator`'s `TypedFilterBuilder`); the old untyped `FilterBuilder` is no longer written.
  - `SortBuilder`/`UpdateValuesBuilder`/`PaginationBuilder` take `Prop` and build `List<ISortFilter>`/`List<IQueryFilter>` lazily, with internal constructors.
  - `NavPropsBuilder` writes `NavPropsBuilder<TProps> where TProps : NavPropertyContainer` (`Append`, `Append(NavProps<TProps>)`, internal `Then`) plus `NavPathBuilder<TProps, TCurrent>` in the same file.
  - `Prop<TProps, TValue>` moved to `Query\Props\Prop.cs`, with the `FilterTypes` helper and the internal `PropertySortFilter`. `TypedFilterBuilderExtensions` became `FilterBuilderExtensions` in `Query\Props\`, extending `FilterBuilder<TProps, T>` and returning `PredicateBuilder<TProps>` (132 methods, checked against the prototype).
  - `QueryFilter` and `SortFilter` are the static factories only (`New` on a `Prop`); the enum-keyed classes and `New` overloads are gone.
  - `NavProp` gains the internal `SubNavProp(int, string, Type)` and `ContainerNavProp`; `NavProps<TProps>` is the minimal `Items`/`Add` class.
  - New files: `Query\Props\PropertyContainer.cs`, `Query\Props\PropertyFilter.cs`, `Query\NavProps\NavPropOfContainer.cs`, `Query\NavProps\NavPropQueryExtensions.cs`; `Query\Props` is a new subfolder in `ProcessQuery`.
  - `ProcessQuery` stops writing the Lookup, `QueryFilters`, `SortFilters`, `TypedFilterBuilder` and `TypedFilterBuilderExtensions`. Their generator source files are kept uncalled for now.
- `QueryConstants` uses `TProps` and the `PropertyContainer` constraints; `TQuery` and `TQueryBuilder` are gone. `Names` gains the new type and file names.

Verification
- `dotnet build SCF.slnx`: 0 errors, the same CS0618 warning.
- Generated the Coverage model: the Query tree matches `GENERATOR_CHANGES.md` 5.1/5.2 (12 rewritten files, 4 new, nothing stale). The 132 `FilterBuilderExtensions` signatures match the prototype's file one by one.
- Compiled the generated `SFTest.Query` + `SFTest.Entity` sources together outside the repository with the containers excluded: 0 errors. With the containers included it fails on purpose (they still emit `Prop<XProp, T>`); step 3 rewrites them.
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed. `SCF.App.Tests`: not run for this step (its generated-text tests change with step 7).

Commit details

```
Query API redesign step 2: the Query project's common files (SF-141)

Query, QueryWrapper, QueryBuilder, PredicateBuilder, FilterBuilder,
SortBuilder, UpdateValuesBuilder, PaginationBuilder and NavPropsBuilder
are written once on TProps; Prop, PropertyFilter, PropertyContainer,
FilterBuilderExtensions, NavPropOfContainer and NavPropQueryExtensions
are the new files. The Lookup, QueryFilters, SortFilters and the old
typed filter builder are no longer written.

Bump version to 1.1.4.0.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.3.9 — 2026-11-09

Changes
- SF-141, step 1 of the query API redesign (`GENERATOR_CHANGES.md` section 4, the design written with the prototype): the naming helpers.
  - `Common.GeneratePropEnumName(string)` returns `{N}Prop` instead of `{N}Property`; `GenerateNavPropEnumName` returns `{N}NavProp` instead of `{N}NavProperty`. The stored procedure override follows through `GenerateRequestTypeName`, so `X_RequestProperty` becomes `X_RequestProp`.
  - `GeneratePropClassName(Entity)` returns `{N}Property` (the container) instead of the old static `{N}Prop`. Added `GeneratePropClassName(StoredProc)` (`{N}_RequestProperty`), `GeneratePropClassName(string)` (for navigation targets known only by name) and `GenerateNavPropClassName(Entity)` (`{N}NavProperty`).
  - `Names.cs`: `GenericProp` is `TProps` instead of `TPropEnum`; added `PropertyContainer`, `NavPropertyContainer`, `PropertyFilter`, `PropertySortFilter`, `ContainerNavProp`, `FilterBuilderExtensions`, `NavPropQueryExtensions` and the `NavPropOfContainer` file name. The names of the generators that stop (Lookup, the enum filter collections, `TypedFilterBuilder`) stay until those generators stop reading them (steps 2 and 3).
  - Backlog SF-141 for the whole redesign, marked In progress.
- Generated code does not compile after this step alone; that is expected (`GENERATOR_CHANGES.md` section 9).

Verification
- `dotnet build SCF.slnx`: 0 errors, the same CS0618 warning.
- Generated the Coverage model: the enum files are now `PropertyEnums\<Entity>Prop.cs` and `NavPropertyEnums\<Entity>NavProp.cs`, and the typed props file is `Props\<Model>\<Schema>\<Entity>Property.cs` declaring `public static class <Entity>Property` with `Prop<<Entity>Prop, T>`. Step 3 turns it into the sealed container.
- `SCF.Tests`: 35 passed, 3 skipped, 0 failed. `SCF.App.Tests`: 48 passed, 4 skipped, 1 failed — `TypedPropsTests.TheCodePreviewShowsATablesTypedProps` still expects `public static class WarehouseProp`; it is updated to the new output in step 7, as the document says. `PolishTests.TheSolutionListSaysItIsLooking` failed once in the full run and passed alone on the re-run (a UI timing test, unrelated).
- GenCheck not run against the baselines: the output changes on purpose between steps 1 and 6.

Commit details

```
Query API redesign step 1: the container names (SF-141)

The property and navigation property enums take the Prop and NavProp
names; the property class helper returns the container name
(Property, RequestProperty, NavProperty). Names gains the container
api entries and GenericProp becomes TProps. Step 1 of
GENERATOR_CHANGES.md; generated code does not compile until step 6.

Bump version to 1.1.3.9.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.3.8 — 2026-11-09

Changes
- Fix the SF-137 test `SolutionSyncTests.OnlyTheCommonRepositoryProjectGetsTheSqlClientPackage`, which could never pass. It required the `Microsoft.Data.SqlClient` `ItemGroup` to be the last thing in the common Repository project file, but Sync writes the project file from the template first and then appends the project's `ProjectReference` group, so the package group is followed by a second `ItemGroup`. The test now asserts what it is named for: the package reference is in `SFTest.Repository` and no other generated project has one. The generated output itself is correct and unchanged.

Verification
- `dotnet test Tests/SCF.Tests/SCF.Tests.csproj`: 35 passed, 3 skipped, 0 failed.

Commit details

```
Fix the SqlClient package test from SF-137

The test required the package ItemGroup to be the last block in the
common Repository project file; Sync appends the project references
after it. It now checks that the package is in SFTest.Repository and
in no other generated project. Generated output is unchanged.

Bump version to 1.1.3.8.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.3.7 — 2026-11-09

Changes
- SF-142 (user: "add a backlog task... because thay WMI shit dont work. i tried and could not see an open visual studio solution."): a backlog entry for Sync's target list not showing a solution open in Visual Studio. Found while reviewing why the app references `System.Management`: the IDE detection runs a WMI query (`Win32_Process`) for the command lines and window titles of Visual Studio, Rider and VS Code, and the user tested it with a Visual Studio solution open and got no "Open in Visual Studio" candidate. The entry lists what to investigate and allows dropping WMI. No code changes.

Verification
- None needed: only `BACKLOG.md`, `VERSION`, `Versionable.cs` and these notes change. No generator output changes, so the recorded 1.1.3.6 "before" still applies.

Commit details

```
Backlog: Sync does not find a solution open in Visual Studio (SF-142)

The target list's IDE detection uses WMI over Win32_Process. The user
tested it with a Visual Studio solution open and no "Open in Visual
Studio" candidate appeared. Recorded as a bug to investigate and fix.

Bump version to 1.1.3.7.

Co-Authored-By: Claude Code <noreply@anthropic.com>
```

---

## 1.1.3.6 — 2026-11-08

Changes
- Two backlog entries for the query API redesign prototyped outside the repository. No code changes.
  - SF-139 (user: "We are going to ship the software to people that have been using it for a long time. So add this questions to the backlog for later revisit. The bahavior for today should be accept an array of 5 types and when the column is nullable, it has to be the non nullable undelying type"): the open questions on typed `In` / `NotIn`, one generic `In(TValue[])` on every column type, and nullable columns taking `TValue[]` with a rule for nulls in the list.
  - SF-140 (user: "what is the easiest solution right now?"; "do it"): hiding the property and navigation property enums from user code, internal in the Entity project with `InternalsVisibleTo` in a generated `.cs` file, since Sync never edits an existing project file. For now they stay public, as today.
- These two entries were added earlier without a version bump; this change set records them (user: "also you should have been keeping commit messages and version numbers").

Verification
- None needed: only `BACKLOG.md`, `VERSION`, `Versionable.cs` and these notes change.

Commit details

```
Backlog: typed In/NotIn questions and hiding the enums (SF-139, SF-140)

Records two open items from the query API redesign prototyped outside
the repository: the In/NotIn questions for later, and hiding the
property and navigation property enums from user code.

Bump version to 1.1.3.6.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.3.5 — 2026-11-08

Changes
- SF-138 (user: "those files use a wrapping namespace, i rather use one single line a the top of the class for namespace"; "public void CheckComplete() ... we need to make it readonly"; "the Length property should be marked readonly"; "System.Text is not needed as using statement"; "remove override method and change the first method to use TryAdd"; "should actually look like this"): more changes to the generated code.
  - The eight SQL engine files (`Database.cs`, `DatabaseDelete.cs`, `DatabaseFunction.cs`, `DatabaseInsert.cs`, `DatabaseSelect.cs`, `DatabaseSequence.cs`, `DatabaseStoredProc.cs`, `DatabaseUpdate.cs`) have a file-scoped namespace (`namespace ...Repository.Common;`) instead of a block namespace, so everything in them moves one level (4 spaces) to the left. No text other than the indentation changed; the files have no multi-line strings, so the SQL is unchanged.
  - `Database.cs`: `SqlText.Length` and `SqlText.CheckComplete()` are `readonly` (neither changes the struct); `using System.Text;` is removed (nothing used it).
  - `Database.cs`: `OverrideModelConnectionString` is removed, and with it the `_syncRoot` lock only it used. `RegisterModelConnectionString` adds with `TryAdd` and throws the same `ArgumentException` for an id that is already registered. Code of the user's that calls `OverrideModelConnectionString` no longer compiles.
  - `NavProps.CalculateCount` is `private static` (it uses no instance data; reverses SF-036), and its single-statement `if` and `foreach` bodies are indented, with a blank line after each.

Verification
- Not run yet: the build, both test projects, GenCheck against the saved baselines (expected on top of 1.1.3.4: the eight SQL engine files and `NavProps.cs` differ, nothing else), and compiling the generated code outside the repository.

Commit details

```
File-scoped namespace in the SQL engine, tidy Database and NavProps (SF-138)

The eight generated SQL engine files use a file-scoped namespace, one
level less indentation, same text and SQL. Database: SqlText.Length
and CheckComplete are readonly, the unused System.Text using is gone,
OverrideModelConnectionString and its lock are removed, and
RegisterModelConnectionString uses TryAdd. NavProps.CalculateCount is
static, with its if and foreach bodies indented.

Bump version to 1.1.3.5.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.3.4 — 2026-11-08

Changes
- SF-137 (user: "use Lock not object"; "remove ... Protected constructor to de-serialize data"; "\"public new\" instead of \"new public\""; "add this nugget to the Repository project when the generator creates it"; "ONLY the common Repository gets the nuget"; "Do not add System.Secutiry.Cryptography... microsoft will fix it soon enough"): four changes to the generated code. They reverse SF-052 and SF-057, dropped earlier because the output was not to change.
  - The generated SQL engine (`Database.cs`) locks on a `System.Threading.Lock` instead of an `object`: `private static readonly System.Threading.Lock _syncRoot = new System.Threading.Lock();`. The `lock` statement and the SQL are unchanged.
  - `DataExchangeException` no longer has the protected serialization constructor (`SerializationInfo`, `StreamingContext`), nor the `using System.Runtime.Serialization;` it needed. That also removes the SYSLIB0051 warning. A class of the user's that derives from it and calls `base(info, context)` no longer compiles.
  - Members that hide an inherited one are written `public new` instead of `new public` (`NavProps`, `FilterBuilder`, `TypedFilterBuilder`, `MultiKeyDictionary`): `new` now comes after the access modifier and `static`, before `readonly`.
  - Sync creates the common Repository project (where the SQL engine is) with the `Microsoft.Data.SqlClient` 7.1.1 package. The other projects get none. A project file already on disk is still kept as it is, so projects created by an earlier version do not get the package.
- The app, the engine and the website lock on `Lock` instead of `object`, each field `private static readonly` (user: "fix all our code to use Lock instead of object. and make sure its static readonly"): `AppSettingsStore`, `LogManager` and `SearchController`. The `lock` statements are unchanged.
- No project pins the C# version any more (user: "remove thos language pins from everywhere"): `<LangVersion>11.0</LangVersion>` is removed from all 14 project files, so each uses the default of its target framework (C# 14 for .NET 10).
- Tests: a new test checks that only the common Repository project file has the SqlClient package; the test that keeps a hand-edited project file now edits it with a `<Description>` instead of that same package.

Verification
- Not run yet: the build, both test projects, GenCheck against the saved baselines (expected: `Database.cs`, `DataExchangeException.cs`, `NavProps.cs`, `FilterBuilder.cs`, `TypedFilterBuilder.cs` and `MultiKeyDictionary.cs` differ, nothing else), and a Sync into a new solution built without adding a package by hand.

Commit details

```
Use Lock, drop the serialization constructor, add SqlClient (SF-137)

Generated code: the SQL engine locks on System.Threading.Lock instead
of object; DataExchangeException loses its protected serialization
constructor and the System.Runtime.Serialization using; hiding
members are written "public new" instead of "new public"; Sync
creates the common Repository project with the Microsoft.Data.SqlClient
7.1.1 package. The SQL is unchanged.

Our own code locks on Lock instead of object (AppSettingsStore,
LogManager, SearchController), and no project pins LangVersion any
more.

Bump version to 1.1.3.4.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.3.3 — 2026-11-07

Changes
- SF-136 (user: "Show me a more detailed plan on how you could do this typed API"; "Use PersonProp naming convention"; "wait but why cant we have the OrderBy?"): the generated query classes get a typed API next to the property enums. `.Where(PersonProp.Age).GreaterThan(30)` takes only an `int` when Age is an `int` column; a value of another type, or a condition the column's type does not have, does not compile.
  - `Prop<TPropEnum, TValue>`, new in the Query project: a property with the .NET type of its column.
  - `{Entity}Prop`, one per table and view (`Props/<model>/<schema>/`, in the property enum's namespace): a `static readonly Prop` for each column, typed as the entity declares the property (`int?` for a nullable int column). sql_variant columns (`object`) keep the enum API only.
  - `Where` and `Or` take a `Prop` and return a `TypedFilterBuilder`: `Equals` and `NotEquals` take the column's type. It hides `object.Equals(object)` with an obsolete-as-error `Equals(object)`, so a value of the wrong type does not reach `object.Equals` and quietly add no filter.
  - `TypedFilterBuilderExtensions` adds the conditions some types have, as the enum API offers them: the text filters on strings; `In` and `NotIn` on `int`, `long`, `short`, `byte` and strings; the comparisons on `int`, `long`, `short`, `byte`, `decimal`, `double` and `DateTime`; the date, year, month and day filters on `DateTime`; `IsNull` and `IsNotNull` on nullable value types and strings. The nullable versions of the value types take the same values.
  - `OrderBy`, `OrderByDescending` and `Set` take a `Prop` too; `Set` takes only a value of the column's type.
  - The enum API does not change, and the two can be mixed in one query. Every typed call goes through the same `QueryFilter`, so the SQL and the parameters are the same.
  - The C# code builder writes attributes on methods (it did on classes only).
- App: the Models page shows a table's or view's `{Entity}Prop` file in its code preview.
- Website: the Filtering page has a Typed Properties section.
- Removed a stray `_le_probe.cs` left in the repository root by the line endings work.

Verification
- 49 filters run against SQL Server once with the enum and once with the typed properties: equality on every kind of value, null checks, the text filters, IN and NOT IN, the comparisons, the date parts, AND and OR, nested groups, a query that mixes both, sorting, paging, nav props and updates. Each pair sent one command, and the command text, the parameters and the results are identical.
- The engine check of the existing 852 operations matches the 1.1.3.2 run: the commands and parameters are identical, and the results too once the values the database makes on each run (`GETDATE()` and `NEWID()` defaults) are left out.
- 18 mistakes compiled against the generated code all fail: a string or a double for an int or long column, null for a NOT NULL column (also as a statement on its own), IsNull on a NOT NULL column, StartsWith on a number, GreaterThan on a string or a bool, IN on a Guid column, an int[] for a short column, date parts on a string or a DateTimeOffset, a string year, a property of another entity in Where, Set with the wrong type, and OrderBy with another entity's property.
- The reference copy's regenerated code and the engine check's Coverage code compile with 0 errors. The test model's generated code has 190 new files (187 `{Entity}Prop` classes and 3 common ones) and 4 changed builders; the saved baselines were updated.
- SCF.slnx and the website build with 0 errors. SCF.Tests passes 36 of 37 and SCF.App.Tests 53 of 54, with 1 new test for the code preview (the two skipped tests need their own databases).

Commit details

```
Add a typed query API next to the property enums (SF-136)

Each table and view gets an {Entity}Prop class with a Prop<TPropEnum,
TValue> per column. Where, Or, OrderBy, OrderByDescending and Set take
it, and the filter methods only accept values of the column's type:
the text filters exist on strings, the comparisons on numbers and
dates, the date parts on DateTime, IsNull on nullable columns. A wrong
type is a compile error. The enum API is unchanged and the SQL is the
same: 49 enum/typed pairs sent identical commands, parameters and
results against SQL Server. The app's code preview shows the new
file; the website documents it on Filtering.

Bump version to 1.1.3.3.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.3.2 — 2026-11-07

Changes
- SF-135 (user: "i am pretty sure i said earlier that you need to upgrade to slnx"; "when i told you to upgrade to NET 10"): the solution is `SCF.slnx`, the XML solution format, made with `dotnet sln migrate`. `SCF.sln` is removed.
  - The same 14 projects in the same solution folders (App, Common, Dependencies, Tests, Tools, Websites), each built in every configuration, as in the old file.
  - `README.md`, `TESTING.md` and the CI workflow build `SCF.slnx`. The earlier backlog and release notes entries keep the old name: they describe the solution as it was then.

Verification
- `dotnet build SCF.slnx` builds with 0 errors in Debug and Release, the website included.
- `dotnet sln SCF.slnx list` lists the 14 projects.
- `dotnet test SCF.slnx`: SCF.Tests passes 36 of 37 and SCF.App.Tests 52 of 53 (the two skipped tests need their own databases).

Commit details

```
Move the solution to SCF.slnx (SF-135)

The solution is now SCF.slnx, the XML format, made with dotnet sln
migrate; SCF.sln is removed. Same projects and folders. README,
TESTING and the CI workflow build the new file.

Bump version to 1.1.3.2.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.3.1 — 2026-11-07

Changes
- SF-134 (user: "rename PackagedDependencies to just Dependencies. Both in the solution and on the disk"): the folder that holds SCF.CodeGenerator, SCF.CSharpGenerator, SCF.Db, SCF.Engine, SCF.Models and SCF.Utils is now `Dependencies`, on disk and as the solution folder.
  - Updated: `SCF.sln`, the project references of SCF.App, SCF.Cli, SCF.Tests, SCF.App.Tests, SCF.GenCheck and SCF.SchemaCheck, `.gitignore`, `README.md` and `TESTING.md`.
  - The earlier entries of these release notes keep the old name: they describe the folder as it was then.

Verification
- SCF.sln builds with 0 errors in Debug and Release, and so does the website.
- SCF.Tests passes 36 of 37 and SCF.App.Tests 52 of 53 (the two skipped tests need their own databases).
- GenCheck generates the test model from the renamed projects: 1216 of 1216 files identical to the saved baseline.
- The CLI runs (`info` on the test model, exit code 0).
- No file in the repo names `PackagedDependencies` any more, apart from the old release notes.

Commit details

```
Rename PackagedDependencies to Dependencies (SF-134)

The folder with the generator, engine, model and database projects is
now Dependencies, on disk and in the solution. The project
references, .gitignore, README and TESTING follow. Nothing else
changes.

Bump version to 1.1.3.1.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.3.0 — 2026-11-07

Changes
- SF-133 (user: "please use verbs on method names... like CalculateListCapacity"): in the generated `RepositoryBase.cs`, `ListCapacity(topCount, pagination)` is renamed `CalculateListCapacity`. It works as before: the TOP or the page size, whichever is smaller, up to 10,000; 0 when the query has neither.

Verification
- GenCheck: only `RepositoryBase.cs` changes in the regenerated code, and only the method's name and its four calls. The saved baseline (1216 files) and the reference copy (1508 files) were updated and match.
- The reference copy's regenerated code compiles with 0 errors, and so does the engine check harness.
- SCF.sln builds with 0 errors. SCF.Tests passes 36 of 37 and SCF.App.Tests 52 of 53 (the two skipped tests need their own databases).
- Earlier the same day, the list sizes were measured end to end against SQL Server, next to the same generated code with `new List<TEntity>()`. The lists start at 50 for Top(50), 100 for a page of 100, and 500 with neither. Sizing saves 24 bytes to 4.9 KB a call, 0.1% to 1.2% of what the call allocates. A small result with no TOP or page costs 3.7 KB more, and Top(50000) 151 KB more because of the 10,000 cap. With 50,000 rows, the list's growth is about 1 MB of a 58 MB call.

Commit details

```
Rename ListCapacity to CalculateListCapacity (SF-133)

The generated RepositoryBase's method that works out a result list's
starting size gets a verb in its name. Nothing else changes.

Bump version to 1.1.3.0.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.2.9 — 2026-11-07

Changes
- SF-131 (user: "please make those two private static readonly fields and use _ + camelCase"): in the generated `RepositoryBase.cs`, the two list sizes are `private static readonly int _unboundedListCapacity = 500` and `private static readonly int _maxListCapacity = 10000`. They were `private const int UnboundedListCapacity` and `MaxListCapacity`.
- SF-132 (user: "do something to permanently fix the line endings"; "just one for all files"): every text file in the repo uses Windows line endings (CRLF).
  - 88 files that had Unix line endings were converted: Razor views, project files, some app views and code, the markdown files and the two workflow files. Their content did not change.
  - `.editorconfig` now sets `end_of_line = crlf` for every file, not only C# files.
  - New `.claude/hooks/keep_line_endings.py`: it puts CRLF back in any file changed since its last run. It is meant to run after every shell and edit command, as a hook in `.claude/settings.json`; `--all` checks the whole repo.

Verification
- GenCheck: only `RepositoryBase.cs` changes in the regenerated code, and only those two fields and the three lines that use them. The saved baseline (1216 files) and the reference copy (1508 files) were updated and match.
- The reference copy's regenerated code compiles with 0 errors.
- Line endings: all 371 text files are CRLF. The hook script was tried on a scratch file: after `sed -i` changed it to Unix line endings, one run put CRLF back.
- SCF.sln and the website build with 0 errors. SCF.Tests passes 36 of 37 and SCF.App.Tests 52 of 53 (the two skipped tests need their own databases).

Commit details

```
Static readonly list sizes; CRLF for every file (SF-131/132)

The generated RepositoryBase keeps its two list sizes in private
static readonly fields, _unboundedListCapacity and _maxListCapacity,
instead of constants. Every text file in the repo now uses CRLF:
88 files were converted, .editorconfig sets it for all files, and
.claude/hooks/keep_line_endings.py puts CRLF back after any tool
writes LF.

Bump version to 1.1.2.9.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.2.8 — 2026-11-07

Changes
- SF-130 (user: "NO MORE HACKS"; "couldn't you just add an extra parameter?"): in the generated code, the list size is passed as a parameter all the way to the list. SF-125 (1.1.2.4) sent it through a `[ThreadStatic]` field that `MaterializeResult` set and `MaterializeEntityResult` read back. That field is gone.
  - The materializers take the size: `Func<SqlDataReader, int, object>` instead of `Func<SqlDataReader, object>`, in `MaterializeResult`, the nav prop materializer lists and the select and update methods.
  - `MaterializeEntity(SqlDataReader r, int listCapacity)` and each repository's `Materialize(SqlDataReader r, int listCapacity)` pass it on to `MaterializeEntityResult(r, MaterializeSingleEntity, fieldCount, listCapacity)`, which makes the list.
  - The sizes are the same as before: 1 for a key lookup, an insert and each updated row; the TOP or the page size, whichever is smaller, up to 10,000; 500 otherwise.
  - Breaking for hand-written code only: a class of its own that derives from `RepositoryBase` needs the new `listCapacity` parameter on `MaterializeEntity` and `GetNavPropMaterializers`. Regenerated code is consistent.
- Generated files that change: `RepositoryBase.cs` and every table and view repository (their materializers).

Verification
- The engine check against SQL Server, run on the 1.1.2.6 code and on the new code: 852 operations, 889 commands, 1,767 parameters.
  - The commands and the parameters are identical in every operation.
  - The returned entities are identical once the values the database makes on each run are left out: the `GETDATE()` and `NEWID()` defaults of the AllType and audit log rows (38 lines of 8,032).
- GenCheck: the regenerated code matches the updated saved baseline (1216 of 1216 files) and the reference copy (1508 of 1508). Only the materializer lines and their doc comments changed.
- The reference copy's regenerated code compiles with 0 errors. The test model's code has the two known errors of a table named like its schema (SF-124, "Nice to have"), in a file this change does not touch.
- SCF.sln builds with 0 errors. SCF.Tests passes 36 of 37 and SCF.App.Tests 52 of 53 (the two skipped tests need their own databases).

Commit details

```
Pass the result list size as a parameter (SF-130)

The generated code sent each result list's size through a
[ThreadStatic] field. The size is now a parameter of the
materializers (Func<SqlDataReader, int, object>), MaterializeEntity,
Materialize and MaterializeEntityResult, and the field is gone. The
sizes, the SQL and the results do not change.

Bump version to 1.1.2.8.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.2.7 — 2026-11-06

Changes
- SF-129 (user: "do one more round with your team"): a second review of the app and the CLI, by me and two independent experts. Nothing from 1.1.2.6 came back. Fixed:
- Model picker: opening a second model file (Open, a recent file, or a new file while one was open) left no model selected. The Models page showed an empty tree, Layers had no model, and Update asked for a model. The picker now gets the new file's list before its first model is selected.
- Wizards lock the top bar and the navigation for the keyboard too, as dialogs do. Before, Tab reached Open, New and the model picker behind an open wizard. A file the system hands over (macOS Finder) waits until the wizard is closed. Before, it could swap the file under the wizard, and the wizard's model then went into the wrong file.
- Models page: picking a column, schema or sequence while the Generated code tab was open left an empty editor. The Details tab now comes back.
- Sync page:
  - A preview is cleared once the model changes after it (Layers, Settings, the target framework, an added or updated model), so it never shows files Sync would no longer write.
  - Opening another model file starts the Log tab over.
  - Filtering the changed files no longer blanks the difference for a moment, so it keeps its place.
  - After a new model file's first save, the solutions next to it are looked for.
- CLI:
  - An argument a command does not take is a usage error (exit 2). Before, it was ignored: `sync ... --previw` synced for real and `update ... --chek` saved the file. `--model` needs a model name.
  - `update` no longer saves when the database could not describe an object (for example a procedure whose result type cannot be worked out). It exits with 1, and it lists those objects as "left out", not as "no longer in the database". Before, it dropped them from the file and exited with 0.
  - A model file that is there but cannot be read exits with 1 (a failure); a missing one still exits with 2.

Verification
- SCF.App.Tests: 52 of 53 pass with the test database (`SHARPFACTORY_TEST_EDMJ`). The docs screenshot test is skipped (it needs its own database).
  - 6 new tests in `SecondReviewTests`. The four app findings failed before their fixes: the empty model picker, the stuck code tab, the top bar behind a wizard and the Sync log.
- SCF.Tests: 36 of 37 pass. The quoted-names test is skipped (it needs its own database). The engine did not change.
- SCF.sln builds with 0 errors.
- CLI, run against copies in the test folder:
  - `sync ... --previw`, `update ... --chek`, `update m.edmj Sales`, `update ... --model`, `update ... --model --check` and `info m.edmj extra`: 2, with "Unexpected argument"
  - `info` on a file that is not a model: 1
  - `info` on a missing file: 2
  - `info`, `update --check` and `sync --preview`: 0
- The "could not be read" path of `update` was checked by reading the code, not run: the test database has no procedure the engine cannot describe.
- The style check finds nothing new in the app or the CLI. The one new hit is the new test class, which xUnit needs public.

Commit details

```
Fix the second app review findings (SF-129)

A second review of the app and the CLI. Opening a second model file
left no model selected. A wizard left the top bar usable from the
keyboard, and a file handed over by the system could replace the file
under it. Picking a column on the code tab showed an empty editor. A
Sync preview outlived model changes, and the Sync log outlived the
file. The CLI ignored misspelled options, so --previw synced for real.
update saved and exited 0 after dropping objects it could not read.

Bump version to 1.1.2.7.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.2.6 — 2026-11-06

Changes
- SF-128 (user: "do a full code review, everything in the App ... fire an coding expert to review it as well"; "Fix everything"): the findings of two independent reviews of the app and the CLI, all fixed.
- Object chooser:
  - Clicking a partly checked category or schema now checks every object under it. Before, the check box turned the click into "unchecked" and everything under it was unchecked; in the Update wizard that removed objects from the model. A click on a fully checked group unchecks it.
  - Checking a category or schema, Select all and None act on the objects the search shows. The objects it hides keep their check boxes.
- Sync page:
  - The search for solutions belongs to the model file it started for. Before, a file opened during the search received the previous file's solutions, and could get the previous file's target.
  - Any model of the file marked as synced turns Sync off, and the page names those models. Before, only the model picked in the top bar counted, although Sync generates every model.
  - The solutions are looked for once per model file (the refresh button looks again). The chosen solution stays highlighted, with its "Open in an IDE" or "Synced" badge, after a new search.
  - Filtering the changed files keeps the selected file and its difference. The list is filled once per run, not twice.
  - After a first Save As, the new solution's folder is the model file's folder.
- Models page:
  - The code preview is built again when the page is shown, so it follows Layers and Settings edits.
  - The tree search takes out and puts in only the rows that change: the rows that stay keep their state, and the highlight follows every key. The object chooser search does the same.
  - An Add or Update refreshes the pages once (it was three times).
- Dialogs:
  - Escape answers a dialog as Cancel.
  - The page and the wizard behind a dialog are locked.
  - The primary button takes the keyboard, so Enter chooses it.
  - Error messages show the warning sign.
  - A second dialog answers the first one as cancelled, so whatever waits for the first one goes on.
- Wizards: after a failed build, Back returns to the objects with the connection and the choices kept.
- Recent files:
  - A file that is there but cannot be read (locked, a share that is offline) stays on the recent list. Only a missing file leaves it.
  - A double click on a recent file opens one dialog.
- CLI: a failure the commands did not expect (for example `update` saving a read-only model file) prints `ERROR: ...`, goes to the error log and exits with 1; it crashed before. Errors and the usage go to standard error.
- Removed: the "The theme is in the top bar" sentence on Settings, unused styles, properties and usings, and the summary text kept only for tests.

Verification
- SCF.App.Tests: 46 of 47 pass with the test database (`SHARPFACTORY_TEST_EDMJ`), including the wizards' builds against SQL Server. The docs screenshot test is skipped (it needs its own database).
  - 9 new tests, one per finding, in `AppReviewTests`. The chooser tests click the real check boxes.
- SCF.Tests: 36 of 37 pass. The quoted-names test is skipped (it needs its own database). The engine did not change.
- SCF.sln builds with 0 errors.
- CLI exit codes:
  - no arguments: 2, usage on standard error
  - `help`: 0, usage on standard output
  - a missing or broken model file: 2
  - `info`: 0
  - `update` on a read-only model file that changed: 1, `ERROR: Access to the path ... is denied.`
- The style check finds nothing new in the app or the CLI. The one new hit is the new test class, which xUnit needs public.

Commit details

```
Fix the app code review findings (SF-128)

Two independent reviews of the app and the CLI. The object chooser
unchecked a partly checked group on click, and checked objects the
search hid. The Sync page could keep a previous model file's solutions
and target, and the synced-model block looked only at the picked
model. Also: a stale code preview, dialogs without Escape that left
the keyboard on the page behind, a dead end after a failed build, a
CLI crash on a read-only model file, the tree search rebuilding every
row on each key, and dead code removed.

Bump version to 1.1.2.6.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.2.5 — 2026-11-06

Changes
- SF-126 (user: "do this fix for sure"): the generated code reads nullable number and date columns with the typed getter: `r.IsDBNull(5) ? null : r.GetDecimal(5)` instead of `r.GetValue(5) as decimal?`. `GetValue` returns `object`, so the old read boxed every value of every row into a new heap object.
  - This covers entity repositories, stored procedure and function result sets, and scalar function results.
  - Strings, byte arrays, `object` (sql_variant), XML and spatial columns are read as before.
  - The SQL is unchanged.
- Generated files that change: entity repositories with a nullable number or date column, and the stored procedure and function repositories (only those reads).

Verification
- The engine check, run on the 1.1.2.4 code and on the new code: 852 operations, 889 commands, 1,767 parameters. The commands, the parameters and every returned entity are identical.
  - Every nullable column of every type is read holding a value and holding NULL. The reads cover a key lookup, a whole table, a TOP and an async read.
  - The script's insert of an all-columns-filled row now runs; its sql_variant value is now NULL.
- Reading 2,000 rows with 14 nullable number and date columns filled: 1,613 bytes per row before, 1,214 after; 17.2 ms per call before, 11.2 ms after.
- GenCheck: 1216 of 1216 files identical to the saved baseline, and 1508 of 1508 identical to the saved reference copy. Every changed line in the 43 and 42 changed files is one of these reads. The reference copy's regenerated code compiles with 0 errors.
- SCF.sln builds with 0 errors. SCF.Tests passes 37 of 37 and SCF.App.Tests 38 of 38. The style check finds 40, as before.

Commit details

```
Read nullable columns without boxing (SF-126)

The generated readers read nullable number and date columns with
GetValue, which boxes every value of every row. They now check
IsDBNull and use the typed getter. The SQL and the returned entities
are unchanged; reading 2,000 rows with 14 such columns allocates 25%
less and is about a third faster.

Bump version to 1.1.2.5.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.2.4 — 2026-11-06

Changes
- SF-125 (user: "size from bounds is good but start the unbounded list at 500 items"): in the generated code, each result list starts at the size the query can return.
  - A key lookup (`SelectSingle`), an insert, and each row of an update start at 1.
  - A query with a TOP or a page starts at the TOP or the page size, whichever is smaller, up to 10,000.
  - Anything else starts at 500 and grows from there. That covers queries with neither, `UpdateAny`, nav prop result sets, and stored procedure and function results.
  - The size reaches the list through a `[ThreadStatic]` field in `RepositoryBase`. The field is set right before the rows are read and read back when the list is made, both on the same call chain, on the async paths too.
  - `MaterializeResult` and `SelectMany` gain optional parameters at the end, so existing calls to them still compile.
- SF-122 (user: "do sf 122 and sf 123"): a paged query with a parent nav prop and no filter wrote `WHERE` with nothing after it, and SQL Server rejected it. The `WHERE` is now written only when there is a filter.
- SF-123: a self-referencing nav prop (Employee.ManagerId to Employee) gave both tables the same alias.
  - With paging, SQL Server rejected the query ("The correlation name 'D' is specified multiple times").
  - Without paging, the query ran but compared each row with itself, so the nav prop came back empty (an employee's manager was null).
  - A table that is already in the statement now gets an alias of its own: `[D]` becomes `[D_1]`, and `[D_2]` one level further down. A query without a repeated table writes the same text as before.
- SF-124 moved to a new "Nice to have" section at the end of the backlog (user: "if people name tables like that is not our problem").
- Generated files that change: `RepositoryBase.cs`, `DatabaseSelect.cs`, and the stored procedure and function repositories (only the line that makes the list).

Verification
- The engine check compared the generated code from before 1.1.2.2 with the new code: 848 operations, 884 commands, 1,729 parameters. Every result is recorded, with every property of every returned entity and its nav props.
  - The commands are identical except in the 54 operations of SF-122 and SF-123:
    - 30 SF-122 operations: SQL Server rejected them before; now they return their rows.
    - 8 SF-123 operations with paging: rejected before; now they return their rows.
    - 16 SF-123 operations without paging: the manager was missing before; now it is filled in.
  - The only other result changes are the 130 from SF-121 (1.1.2.3), whose SQL did not change.
  - Nothing else differs: a key lookup, a TOP, a page or a whole table returns the same entities as before.
- Bytes per call, end to end against the local database: key lookup 5,720; filters and sort 11,653; a page with 2 nav props 22,977; whole table 8,464.
- GenCheck: 1216 of 1216 files identical to the saved baseline, and 1508 of 1508 identical to the saved reference copy, after replacing the files listed above in each. The reference copy's regenerated code compiles with 0 errors.
- SCF.sln builds with 0 errors. SCF.Tests passes 37 of 37 and SCF.App.Tests 38 of 38. The style check finds 40, as before.

Commit details

```
Size result lists from the query; fix two nav prop bugs (SF-122/123/125)

Result lists now start at what the query can return: 1 for a key
lookup, an insert or an updated row, the TOP or page size (up to
10,000), and 500 otherwise; stored procedure and function lists start
at 500. A paged query with a parent nav prop and no filter no longer
writes an empty WHERE. A self-referencing nav prop gets its own alias,
so paged queries no longer fail and the others return the related row
instead of nothing. Every other query sends the same SQL as before.

Bump version to 1.1.2.4.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
```

---

## 1.1.2.3 — 2026-11-06

Changes
- SF-121 (user: "fix the SF 121"): in the generated code, a paged query returned null (and threw a NullReferenceException when it had nav props) unless the total count was asked for (`ReturnTotalCount(true)`): any page, the first one too. A paged query always reads the total row count with the rows, so the rows come back together with it; the repository only took them out when the total had been asked for. It now always takes them out, and fills in the total only when it was asked for.
  - The one generated file that changes is `RepositoryBase.cs` (that method).
  - The SQL and the parameters are the same as before (the engine check: 884 commands, 1,729 parameters, all identical). 130 results change, all of them paged queries without the total count that now return their rows (129 page-2 queries of the script, and a paged query sorted by the default order).
- Found by the same check, not changed here (they fail in SQL Server today, before and after this change): SF-122 (a paged query with a parent nav prop and no filter writes an empty WHERE), SF-123 (a self-referencing nav prop gives both tables the same alias) and SF-124 (parameter names are made from column names, so a column such as `Unit-Price`, `Size(cm)` or `Weight.Kg` gives an invalid parameter and the insert fails).
- Generated code changes only as described above.

Verification
- The engine check, old against new: the commands and parameters of all 848 operations identical; results different only in the 130 paged queries above.
- GenCheck: 1216 of 1216 identical to the saved baseline, and 1508 of 1508 identical to the saved reference copy, after replacing `RepositoryBase.cs` in each.
- SCF.sln builds with 0 errors. SCF.Tests 37/37, SCF.App.Tests 38/38. The style check finds 40, as before.

Commit details

```
Fix paged queries returning nothing without the total (SF-121)

A paged query reads the total row count with its rows, and the
generated repository only took the rows out when the total had been
asked for: otherwise it returned null, or threw with nav props. It
now always takes the rows out and fills in the total only when asked.
The SQL and parameters are unchanged.

Bump version to 1.1.2.3.
```

---

## 1.1.2.2 — 2026-11-06

Changes
- SF-120 (user: "the generated code does a lot of string building and concat when translating the Query class into a SQL string ... performance and memory improvements"; "use the string.Create"): the generated SQL engine builds its statements with far less memory. The SQL text and the parameters it sends are byte-identical, so SQL Server sees exactly the same queries and plans (the user's condition: nothing that could change a query plan).
  - Result lists start empty instead of pre-sized for 10,000 rows. That pre-size was about 80 KB on every call, even for one row, and three of them for a query with two nav props.
  - SELECT, INSERT, UPDATE and DELETE statements are written by a small two-pass writer (a `ref struct` over a `Span<char>`): the first pass measures, the second writes straight into the final string with `string.Create`. No intermediate strings, no `+=` loops, no pooled or shared buffers. Numbers (parameter ordinals, IN lists) are written with `TryFormat` in the current culture, as `ToString()` wrote them; IN-list strings have their quotes doubled while they are written (a vectorized span count first, so strings without quotes are copied whole); parentheses for nested expressions are written in place.
  - A SELECT without nav props is one string. With nav props, the parts that are repeated in each nav prop's statement (WHERE, ORDER BY, the select head) are built once, and the statements are joined at their exact length.
  - The parameter array is allocated at its exact size (it was a list copied into an array), and each parameter name is one concatenation.
  - Removed the helpers nothing uses any more (`FastStringJoin`, `GenerateParamName`, the old SET-clause builders).
  - Not done, measured not worth it: caching SQL per query shape (computing and comparing the key costs about as much as writing the text now), and the per-call closure, the paging-total box and the type-name checks (tens of bytes next to 80 KB).
- The generated files that change: the five SQL engine files (`Database.cs`, `DatabaseSelect.cs`, `DatabaseInsert.cs`, `DatabaseUpdate.cs`, `DatabaseDelete.cs`), `RepositoryBase.cs`, and the stored procedure and function repositories (the result list). Every other generated file is unchanged.
- TESTING.md: the engine check (how to prove the SQL does not change), and the reference comparison against a saved copy.

Measured (the Coverage model on the local SQL Server; bytes allocated per call)

| Call | End to end, before | After | Engine only, before | After | Engine time, before | After |
|---|---|---|---|---|---|---|
| ByPK | 86,652 | 5,736 | 1,448 | 568 | 0.60 µs | 0.66 µs |
| filters + sort | 89,509 | 7,656 | 2,888 | 1,072 | 1.72 µs | 1.26 µs |
| paging + 2 nav props | 258,155 | 14,960 | 8,608 | 5,488 | 4.40 µs | 3.02 µs |
| IN with 100 ids | 88,867 | 4,952 | 4,720 | 840 | 2.20 µs | 2.52 µs |
| nested + sort + nav props | 179,513 | 15,416 | 9,368 | 5,200 | 5.72 µs | 5.15 µs |

End-to-end times are dominated by the database (about 1 ms a call) and vary between runs on this machine; the engine times are the fastest of 15 rounds of 100,000 calls. The IN list is about 10% slower: the old code got cached strings for small numbers from .NET.

Verification
- The engine check (TESTING.md): one script through the generated repository API against a fresh Coverage database, old engine against new: 884 commands, 1,729 parameters and 848 results, identical. It covers every filter condition, IN lists (with quotes), nested expressions, ordering, Top, paging with and without the total count, and nav props (parent, child, two, nested, self-referencing, composite foreign key), with inserts, updates (whole, changed columns only, by query, to null), upserts and deletes on identity, composite, no-identity and primary-key-is-foreign-key tables.
- GenCheck: 1216 of 1216 identical to the saved baseline, and 1508 of 1508 identical to the saved reference copy, after replacing in each exactly the files listed above (10 and 7).
- The large model's generated code (172 tables) compiles with the new engine.
- SCF.sln builds with 0 errors. SCF.Tests 37/37, SCF.App.Tests 38/38. The style check finds 40, as before.

Found while testing (not changed here): a paged query for page 2 or later returns null (and throws with nav props) in the generated code, before and after this change (SF-121).

Commit details

```
Generated SQL engine: string.Create, far less memory (SF-120)

The generated repositories build their SQL with a two-pass writer:
measure, then write once into the final string with string.Create.
No intermediate strings, no += loops, no pooled buffers; numbers are
formatted in place and IN-list quotes doubled as they are written.
Result lists no longer pre-allocate 10,000 rows (80 KB a call).
Memory per call drops from 85-258 KB to 5-15 KB end to end. The SQL
text and parameters are byte-identical (884 commands compared), so
SQL Server plans do not change.

Bump version to 1.1.2.2.
```

---

## 1.1.2.1 — 2026-11-06

Changes
- SF-119 (user: "1 and 3"): the app timed with a large model (the test database's, 185 tables, 1,216 generated files), from opening the file to the Sync preview and its log. A new test, `BigModelTimings`, does it every run (when `SHARPFACTORY_TEST_EDMJ` is set) with generous limits, and writes the times to `SCF_TIMINGS` when set.
  - Clearing the tree search took 1.4 s: the search opened every group on the way to a match and left them open, so the whole tree was laid out again. Clearing now folds back what the search opened (groups the user opened stay open): 0.13 s.
  - Everything else was already quick: opening the file 0.4 s, a search keystroke 0.1 to 0.6 s, selecting a table and showing its code under 0.1 s, opening Sync 0.1 s, the preview of 1,216 files 0.3 s, selecting and filtering the changes under 0.1 s.
- The `DataAccess` and `WPF` folders at the root are gone: they held only build output left from removed projects, no source.
- Generated code does not change.

Verification
- SCF.sln builds with 0 errors. SCF.Tests 37/37 and SCF.App.Tests 38/38 (the new timing test included).
- GenCheck: 1216 of 1216 identical to the saved baseline, and 1508 of 1508 identical to the reference output.
- The style check finds 40: the 39 known, plus the new test class, which xUnit needs public like the other test classes.

Commit details

```
Time the app with a large model; fast search clear (SF-119)

A new test times what a user does with the 185-table test model,
from opening the file to the Sync preview of 1,216 files. Clearing
the tree search took 1.4 s because the search left every group it
had opened expanded; it now folds them back (0.13 s). The leftover
build-only DataAccess and WPF folders are removed.

Bump version to 1.1.2.1.
```

---

## 1.1.2.0 — 2026-11-06

Changes (sprint 9: the software)
- SF-116, the command line:
  - `sharpfactory update <model.edmj> [--model <name>] [--check]` reads each model's objects again from its database, as the app's Update does when every object is kept, and saves the file. Objects the database no longer has drop out and are listed; new objects are not added. With `--check` nothing is saved and the exit code is 1 when a model would change, so a build can stop when the model is behind the database. The comparison ignores the foreign keys' internal ids, which are numbered afresh on every read.
  - `sharpfactory info <model.edmj>` shows the file's settings and each model's connection and object counts.
  - The engine part is `ModelUpdater` (with `ModelUpdateResult`), so it is tested like the rest of the engine.
  - Replacing a model after an update (the app's Update too) keeps it in its place in the file; it used to move to the end.
- SF-117, robustness:
  - A model file that is not JSON, is empty, or is missing parts (common settings, layers, a model's name or connection) is refused with the reason, in the app and on the command line, instead of crashing on the first use. A model that lacks a whole category (no sequences, say) gets it back empty.
  - Sync checks first that every file it would change or delete, the project files and the solution can be written. If one is read-only or in use, it stops before writing anything and says which ("Nothing was written. This file cannot be written: …"). It used to stop half-way, after writing the files before it.
  - `generate` reports a file it cannot write instead of crashing.
  - App settings with a list saved as null (hand-edited) read as empty.
- SF-118, speed: reading a database's keys and foreign keys took one INFORMATION_SCHEMA query per schema, and each took most of a second to compile. They are now one `sys.*` catalog query each for the whole database, and each schema takes its rows. On the test database (16 schemas, 185 tables) the keys went from 10.7 s to 0.4 s and the foreign keys from 13.7 s to 0.6 s; a whole update from about 30 s to 10 s (1.4 s once SQL Server has its plans cached). The new queries return exactly the rows, values and order the old ones did (compared on the three test databases), and the models read with them are identical.
- SF-056: .NET 11 is a generation target ("New projects use: .NET 11" on the Sync page; `net11.0` projects). .NET 11 is released on 10 November 2026; until then it needs the RC2 SDK, which has a go-live licence.
- Docs: the README and the Installation page list `update` and `info`; Model Generation says new projects can target .NET 10 or .NET 11.
- Generated code does not change.

Verification
- SCF.sln builds with 0 errors. SCF.Tests 37/37 (new: an update drops an object the database does not have and keeps the model's place; replacing a model keeps its place; broken model files say why; null settings lists; a read-only file stops Sync before anything is written; .NET 11 projects target net11.0 and the choice is saved) and SCF.App.Tests 37/37 (opening an incomplete model file shows the reason).
- `sharpfactory update --check` on the test database's model and on the Coverage model: "no changes", before and after the new queries.
- GenCheck: 1216 of 1216 identical to the saved baseline, and 1508 of 1508 identical to the reference output.
- The style check finds 39, as before.
- Not verified here: building a generated .NET 11 project (no .NET 11 SDK on this machine).

Commit details

```
CLI update and info, safer Sync, faster schema reads, .NET 11

The command line can refresh a model from its database (update,
with --check for builds) and describe a model file (info). Broken or
incomplete model files are refused with the reason instead of
crashing, and Sync checks that every file it would change can be
written before it writes anything. Keys and foreign keys are read
with one catalog query per database instead of one per schema: an
update of the 185-table test model went from about 30 s to 10 s,
with identical results. .NET 11 is a generation target. The
generated code does not change. (SF-116, SF-117, SF-118, SF-056)

Bump version to 1.1.2.0.
```

---

## 1.1.1.9 — 2026-11-06

Changes (sprint 8)
- SF-059: the generator's C# 7 and C# 10 switches are gone. Every supported target is .NET 10 or later, so they were always on; the old-syntax branches (block namespaces, `Action<SqlDataReader>` lambdas closed with a semicolon) and the `CodeGeneratorSettings` class that set the switches are removed. Generated code does not change (GenCheck below).
- SF-115 (the optional polish from the SF-109 review rounds):
  - While searching, a group row says how many of its objects are left: "Tables 2 of 14".
  - Choosing a code file whose tab is past the edge of the row scrolls the tab into view.
  - The generated-code preview no longer wraps lines (as in an IDE): the file banner stays on one line and long lines scroll sideways.
  - The search highlight was checked on a selected row: it stays readable.
  - The Model Generation docs screenshots are retaken from this version (the "Connected to" line, the log with times and Copy, the unwrapped code); the six wizard images are cropped to the dialog as before.
- SF-111 (part), the docs:
  - Retrieve has a summary table of the retrieval methods (parameters, what each returns, when it is there), and says that every method has an async version. Its text named the unique-key methods `ByPK{number}`; they are `ByUK`, or `ByUK1`, `ByUK2` and so on when an entity has several.
  - Screenshots shown smaller than their real size open full size on a click (Esc or a click closes them).
- SF-045 and SF-001: `FileTransferTools` (the old SFTP tool), `LinuxScripts` and `PublishBats` (they published the removed APIs and named the old server) are out of the repository and the solution.
- Backlog: SF-043, SF-044 and SF-047 are closed; the website redesign already settled them.
- Generated code does not change.

Verification
- SCF.sln builds with 0 errors. SCF.Tests 32/32 and SCF.App.Tests 37/37 (the polish tests now also check "2 of 14" and the last tab coming into view).
- GenCheck: 1216 of 1216 identical to the saved baseline, and 1508 of 1508 identical to the reference output, after removing the switches.
- The style check finds 39, as in 1.1.1.8.
- In the browser: the Retrieve table fits the column with no sideways overflow, and on Model Generation all six screenshots open full size and close again.

Commit details

```
Sprint 8: generator cleanup, app and docs polish (SF-059, SF-115)

The generator's always-on C# 7/10 switches and the old-syntax
branches behind them are removed; the generated code is identical.
The app's tree search says "2 of 14" on group rows, the selected code
tab scrolls into view, and the code preview no longer wraps. The docs
get a Retrieve method table (and the right ByUK names), click-to-zoom
screenshots and retaken Model Generation images. The old deploy
folders (FileTransferTools, LinuxScripts, PublishBats) are out of the
repository (SF-045, SF-001).

Bump version to 1.1.1.9.
```

---

## 1.1.1.8 — 2026-11-06

Changes
- SF-109 (user: "SF-109 with judges"): the app polish the reviewers left for after a first release. The three reviewers graded it in two rounds and signed off (mean 8.1 of 10; every item 7 or more).
  - **Home, first run**: until a model file has been opened, a Getting started card shows the three steps (create a model file, shape the code on Layers, preview then Sync) and a "Read the guide" button that opens the Documentation page. The page fits 1280 × 820 without scrolling.
  - **Code file tabs**: when the row of files is wider than the panel, the edge with more tabs fades and shows an arrow, and the mouse wheel scrolls the row sideways.
  - **Add wizard**: after Load, a green line says where it connected: "Connected to localhost (Windows) · 5 databases", or "as sa" for a SQL login. It clears when the server or the sign-in changes.
  - **Tree search**: "7 matches" under the search box, and the matching part of each title is highlighted in amber. Parents shown only because a child matches are not highlighted.
  - **Split panes**: the Models tree and the Sync file list keep the width they were dragged to (saved in the app settings as `PaneWidths`, restored within the columns' minimum widths).
  - **Sync**: while it looks for solutions, the list says so ("Looking for solutions", with a line on what it looks for) instead of showing "Solutions found" over an empty list.
  - **Logs** (Sync and the wizards): every line starts with its time (HH:mm:ss), and a bar above the log shows the line count and a Copy button that copies every line with its time ("Copied" for two seconds).
- The unused moon and sun icons (from the old theme toggle) are removed.
- Generated code does not change.

Verification
- SCF.sln builds with 0 errors. SCF.Tests 32/32 and SCF.App.Tests 37/37 (7 new: one per item, with screenshots; the docs walkthrough now also checks the connected line against the docs database).
- GenCheck: 1216 of 1216 identical to the saved baseline, and 1508 of 1508 identical to the reference output.
- The style check finds 39: the 38 known, plus the new test class, which xUnit needs public like the other test classes.

Commit details

```
Polish the app: first-run steps, search matches, logs (SF-109)

Three reviewers graded the seven items in two rounds and signed off
(8.1 of 10). Home shows the three getting-started steps until a file
is opened. The tree search counts its matches and highlights them.
The code file tabs show when there are more past the edge, and the
wheel scrolls them. The Add wizard says where Load connected. The
split panes keep their width. Sync says it is looking while it scans
for solutions. Logs show each line's time and have a Copy button.

Bump version to 1.1.1.8.
```

---

## 1.1.1.7 — 2026-11-06

Changes
- SF-114 (user: "do a code review and cleanup"): a review of the 1.1.1.5 and 1.1.1.6 changes (app and website). Nine findings, all fixed:
  - Bug: the Add and Update wizards trimmed the SQL password, so a password that starts or ends with a space could not sign in. The password is now used as typed.
  - Bug: the search highlight broke its own markup when a later word matched inside an earlier highlight or an entity (typing "query ma" or "amp"). Every word is now highlighted in one pass over the plain text.
  - Bug: Copy on a code block dropped the blank lines (the browser's `innerText` collapses empty lines). It now copies one line per code line.
  - The code tag coloured keywords with about 25 regex patterns per line, more than the regex cache holds, so each was rebuilt on every docs request. One compiled pattern does it now; the rendered pages are byte-for-byte the same.
  - The heading id rule was in two places (the heading tag and the search index); the search index now uses the tag's.
  - The Sync page built the file list, and the first file's diff, twice after each run.
  - Small cleanups: one `Plural` helper instead of two, the diff gutter measures its text once per repaint instead of once per line, and a comment that still mentioned the light theme.
- SF-111 (part): the old website files are removed: the Bootstrap and jQuery bundles, the old CSS and scripts, the icon font, the gulp build (`gulpfile.js`, `gulpfile.config.js`, `package.json`), 59 unused images (clip art, PayPal, the trust seal, the old backgrounds), the `_Features` and `_Testimonials` partials and an old notes file with PayPal plan codes. Nothing referenced them; 88 files in all.
- Generated code does not change.

Verification
- SCF.sln builds with 0 errors. SCF.Tests 32/32 and SCF.App.Tests 30/30.
- GenCheck: 1216 of 1216 identical to the saved baseline, and 1508 of 1508 identical to the reference output.
- The style check finds 38, as before.
- All 23 docs pages, the home page and the search index were saved before the change and compared after it: identical apart from the cache-busting hashes.
- In the browser: the search highlight with "query ma" and "amp lt" has no broken markup, and Copy on a sample with blank lines copies all 13 lines, blank ones included.

Commit details

```
Review and clean up the app and website changes (SF-114, SF-111)

A code review of 1.1.1.5 and 1.1.1.6 found nine issues, all fixed.
The wizards no longer trim the SQL password. The docs search
highlight no longer breaks its own markup, and Copy keeps the blank
lines of a code sample. The code tag colours keywords with one
compiled regex instead of rebuilding 25 per line (the pages render
byte-for-byte the same), the heading id rule lives in one place, and
the Sync page builds its file list once per run.

The old website files nothing referenced are removed: the Bootstrap
and jQuery bundles, the old CSS and scripts, the gulp build, unused
images and partials (88 files).

Bump version to 1.1.1.7.
```

---

## 1.1.1.6 — 2026-11-05

**The website facelift, judged by three reviewers**

Changes
- SF-110 (user): the website redesigned dark-first with the whole team. Three independent reviewers graded 31 items (look, usability, comfort, appeal) over four rounds, and a designer wrote the direction and sketches. The mean went from 4.9 to 8.1 out of 10, and all three sign off on it for a first release.
  - **Stack**: Bootstrap 5, jQuery and the old plugins (owl carousel, parallax, cookie consent) are replaced by `site.v2.css`, `docs.v2.css` and `site.v2.js`, referenced directly with `asp-append-version`. No Node or gulp step. The icons are one SVG sprite (Fluent UI System Icons, and the GitHub mark from Octicons; `THIRD-PARTY-NOTICES.md`).
  - **Theme**: dark only (user: "we dont need light theme at all"). No toggle and nothing stored in the browser.
  - **Header and footer**: a 64 px sticky header with Docs, Quick start, Contact, search (Ctrl K or /), GitHub and Download. On phones it becomes a drawer. The footer has Product, Documentation and Project columns.
  - **Home** leads with the product:
    - a headline, a copyable `sharpfactory sync … --preview` line, Get started and GitHub, and the dark Sync diff from the app
    - an "open source, no account, no telemetry" strip
    - three how-it-works cards with app screenshots
    - eight features
    - a code sample in the real query syntax
    - instead of a gradient (user: it "looks AI"), the hero has a drive train: three meshed outline copies of the logo gear (18, 10 and 6 teeth cut at one tooth size, so they really mesh) at the right, behind the Sync screenshot, white at 20%, 15% and 11%; the headline side stays clean. The reviewers proposed it and the designer drew the gear and its geometry (`gear6`, `gear8`, `gear10`, `gear18` in the icon sprite)
  - **The logo gear at work** (user: "do it, skip the extras"), from the same proposals; a fourth review round graded these 7.5 to 9 and signed off:
    - the step numbers on How it works and Quick start sit in the logo gear, joined by a thin blue shaft (across the cards on desktop, between the stacked cards on phones); each gear turns one tooth once when its row scrolls into view
    - Copy buttons: the copy icon becomes a cog that turns a quarter, then lands as the green check ("Copied" for 2 s); code-block buttons keep one width
    - search shows a small turning cog with "Searching…" when the index takes more than 150 ms
    - the 404 page shows the logo gear with a tooth missing and the tooth lying on the floor beside it
    - with reduced motion nothing turns (Copy goes straight to the check)
  - **Docs**:
    - a sticky sidebar with the current page marked
    - breadcrumbs, a left-aligned title and a one-line lead per page (no owl)
    - an "On this page" rail that follows the scroll, built on the server from the headings (sections are now h2 and h3 with "#" anchors, keeping their ids)
    - code blocks with line numbers, Copy, and C# colours
    - prev/next across the sidebar order
    - "Edit this page on GitHub" once the repository is configured
    - search over a server-built index (`/docs-search.json`, 149 sections)
    - the screenshots retaken from the dark app (the wizard ones cropped to the dialog)
  - **Quick start**: five written steps, then a grid of video thumbnails. A click opens one player from youtube-nocookie.com.
  - **Contact**: GitHub Issues, Discussions and one email (user).
  - **404 and error pages**: search and real buttons.
  - **Privacy**: rewritten to match what the site does now.
  - **Removed** (user): Google Tag Manager, the cookie banner, the trust seal and the 2019 testimonial.
  - **Settings**: a new `Project:GitHubUrl` (and `Branch`) setting. Until it is set, GitHub links go to github.com and the edit link is hidden (SF-112).
- Bugs fixed:
  - Every YouTube video showed "Error 153": the site sent `Referrer-Policy: no-referrer`, and it is now `strict-origin-when-cross-origin`. The CSP drops PayPal and allows the video thumbnails and player.
  - Phones: the pages overflowed sideways and the menu never opened (Bootstrap 4 attributes on Bootstrap 5).
  - The docs sidebar painted over the footer.
  - On Windows, code blocks rendered as one comment line (they were split on `Environment.NewLine`), and C# keywords were coloured inside other words ("int" in "Print").
  - Typos in the Quick start videos.
  - "Privacy Policy" appeared twice in the footer.
- `VersionManager` (the old cache buster) is internal: nothing uses it.
- SF-113 (user): the app is dark only too ("the app only needs the dark theme as well"). The theme menu, the light palette and resources, the `Theme` setting and its two tests are gone; both code editors use the dark C# colours. Settings files that still have a `Theme` value load as before (the value is ignored).
- Generated code does not change.

Verification
- SCF.sln builds with 0 errors. SCF.Tests 32/32 and SCF.App.Tests 30/30 (the two theme tests went with the light theme).
- GenCheck: 1216 of 1216 identical to the saved baseline, and 1508 of 1508 identical to the reference output.
- The style check finds 38: the 37 known, plus `SearchController`, which must be public like every controller.
- Each page was checked at 1280 px and at 390 px in a true phone-width frame: no sideways overflow. Search and the docs drawer were checked in the browser.

Commit details

```
Redesign the website and make the app dark only (SF-110, SF-113)

Three reviewers graded the site over four rounds (4.9 -> 8.1 of 10)
and signed off. Bootstrap, jQuery and the plugins are replaced by
plain CSS and one script. The site is dark only, with a product-first
home page (a drive train of logo gears instead of a gradient; the logo
gear also marks the steps, turns in the Copy buttons and search, and
is missing a tooth on the 404 page) and docs with a sticky sidebar,
breadcrumbs, an On this page rail, prev/next, line-numbered code and
search. Tag Manager, the cookie banner and the trust seal are removed.
Fixes the YouTube error 153 (no-referrer policy), the phone layout and
menu, and code blocks rendered as one line on Windows.

The app is dark only as well: no theme menu, no light theme and no
Theme setting.

Bump version to 1.1.1.6.
```

---

## 1.1.1.5 — 2026-11-05

**The app's UI facelift, judged by three reviewers**

Changes
- SF-108 (user): the Avalonia app redesigned dark-first, over three rounds. Three independent reviewers graded 45 items (look, usability, comfort, appeal) and a designer sketched the larger screens. The mean went from 6.3 to 7.8 out of 10, and all three reviewers sign off on it for a first release.
  - **Theme**: Dark is the default for new installs (users who chose a theme keep it). The top bar's theme button opens Dark / Light / Match the system, which replaces the theme combo on the Settings page.
  - **Look**:
    - Secondary buttons are outlined, and primary buttons a deeper blue with white text.
    - Destructive actions are red: an outline on the Models page, filled in the delete dialog. The dialog has a warning icon, Cancel first, and a sentence saying what happens.
    - One outline icon set, from Fluent UI System Icons (MIT, `THIRD-PARTY-NOTICES.md`), with an icon per kind of object.
  - **Top and status bars**:
    - The model switcher sits next to the file name.
    - A dot marks unsaved changes.
    - The status bar shows short messages, with the full path in a tooltip.
  - **Models**:
    - Denser tree rows with kind icons, and no schema level when a category has one schema.
    - A splitter between the tree and the details.
    - A clear button in the search box.
    - A columns grid in Details (name, SQL type, .NET type, nullable, notes, PK).
    - Generated code in a wrapped editor with one row of file tabs.
  - **Sync**:
    - The target is a "Sync into" strip, and the chooser opens under it only when needed.
    - The review uses the full width: a summary bar with coloured counts, a filter with counts, a file search, and A/M/D chips.
    - The diff is shown in the C# editor, with old and new line numbers, a +/− gutter and tinted changed lines, and it opens at the first change.
    - Empty states say what to do.
  - **Wizards**:
    - Errors show under each field with a red border, and the validation messages are reworded (also in the command line).
    - The dialog sizes to its step and stays pinned near the top.
    - Both wizards use the steps Connect / Choose objects / Build.
    - The stored-procedure warning is an amber callout.
    - The progress step has a bar, a dense log and a green result line.
    - The Update object list marks new and removed objects and says what the update does.
  - **Pages**:
    - Home: recent files show the folder, the time and a remove button.
    - Settings: one column, with a table of the names it gives.
    - Layers: tables instead of cards.
    - About: one card with "Open folder" links.
    - Documentation: link rows.
- Tests: the headless tests follow the new dialogs, field errors and theme menu. They also screenshot the target chooser, a changed-file diff, the Sync log, and an Update that removes an object.
- Generated code does not change.

Verification
- SCF.sln builds with 0 errors. SCF.Tests 32/32 and SCF.App.Tests 32/32.
- GenCheck: 1216 of 1216 files identical to the saved baseline, and 1508 of 1508 identical to the reference output. SchemaCheck: 0 differences.
- The style check finds the same 37 known exceptions.

Commit details

```
Redesign the app UI, dark first (SF-108)

Three reviewers graded the app over three rounds (6.3 -> 7.8 of 10)
and signed off. Dark is the default theme; the theme button offers
Dark, Light or the system. Outlined secondary and red destructive
buttons, one Fluent outline icon set (MIT, THIRD-PARTY-NOTICES.md),
field-level wizard errors with reworded messages, a denser model tree
with kind icons, a columns grid in Details, and a Sync page with a
target strip, coloured counts and an editor diff with line numbers.
Settings, Layers, About, Documentation and Home were tidied to match.
Generated code is unchanged.

Bump version to 1.1.1.5.
```

---

## 1.1.1.4 — 2026-11-05

**No paths outside the repository**

Changes
- SF-107 (user): what gets pushed no longer names folders on the developer's machine, such as the test, database, sample, baseline and publish folders.
  - `RELEASE_NOTES.md`: 15 places, including the commit message of 1.0.9.9. They now say "a folder outside the repository", "a local database" or "the saved baseline", or give just the file name.
  - `BACKLOG.md` (7), `PLAN.md` (1), `TESTING.md` (4): the same. `TESTING.md` shows the Sync example as `<folder>/App.slnx`.
  - `.claude/launch.json` runs the website with `--project Websites/SCF.Web.CoreWebsite` instead of an absolute folder.
  - Left on purpose:
    - made-up Windows paths in two unit tests, which check path parsing;
    - the website's log folder settings, which are configuration and say where the site writes;
    - the old deployment tools (`FileTransferTools`, `LinuxScripts`), which still name the old server's user and folders and are open as SF-001 and SF-045.
- The facts recorded stay the same.

Verification
- A search of the repository's text files for drive-letter paths, `/home/` and `/mnt/` finds only the items left on purpose.
- The website starts from the updated `launch.json` and serves the docs (200).
- Documentation and a tool config only: no code changed.

Commit details

```
Remove paths outside the repository from notes and docs (SF-107)

Commit messages, release notes, the backlog, the plan and the
testing guide no longer name folders on the developer's machine;
they say a folder outside the repository or a local database
instead. launch.json runs the website with a repository-relative
project path. Made-up paths in unit tests, the website's log folder
settings and the old deployment tools (SF-001, SF-045) are left.

Bump version to 1.1.1.4.
```

---

## 1.1.1.3 — 2026-11-05

**The private reference solution is no longer named**

Changes
- SF-106 (user): the private reference solution that GenCheck compares against was named, with its folder path, in commit messages and notes. Both are gone from the repository:
  - `RELEASE_NOTES.md`: 18 places, including the commit messages of 1.0.9.2, 1.1.0.0 and 1.1.0.1. It is now "the reference solution", its model "the reference model", and its generated folder "the reference solution's `DataAccess` folder".
  - `BACKLOG.md`: the guiding principle and SF-027, SF-060 and SF-061.
  - `PLAN.md`: the GenCheck line.
- The facts stay the same: which checks ran and their results (1,508 of 1,508 files byte-identical, and so on).

Verification
- A case-insensitive search of the repository for the name and the path finds nothing.
- Documentation only: no code changed.

Commit details

```
Stop naming the private reference solution (SF-106)

The reference solution GenCheck compares against was named, with
its folder path, in commit messages and notes. RELEASE_NOTES.md,
BACKLOG.md and PLAN.md now call it the reference solution (and its
model the reference model); the checks and results they record are
unchanged.

Bump version to 1.1.1.3.
```

---

## 1.1.1.2 — 2026-11-05 (Sprint 4, change set 7, end of the sprint)

**A docs page for updating a model**

Changes
- SF-079: new page Getting Started → **Updating The Model** (`/Documentation/GettingStarted/UpdatingTheModel`). Until now only Quick Start video 11 covered it. The page covers:
  - when to update: the database changed, or objects should be added to or taken out of the model;
  - the Update wizard: Connection (the model's own connection, shown read-only), Choose objects (what the model has is selected; new objects to check, objects to uncheck, dropped objects disappear), Rebuild;
  - what is read again and what is kept (the connection and the layers);
  - then Save, Preview, Sync (only changed files written, files of removed objects deleted, your own files untouched) and building the solution, where the compiler shows the code that uses what changed.
- Two screenshots (`update_connection`, `update_objects`), rendered by `DocsScreenshotTests` against the Coverage-only database like the Model Generation images.
- The page is in the docs menu and the sitemap, linked from Model Generation's Model Details section, and listed on the app's Documentation page (22 links).

Verification
- Website run locally: the new page returns 200 with its 2 images (200), its title is "Documentation - Getting Started - Updating The Model", it is in the docs menu and the sitemap, and Model Generation links to it.
- Sprint 4 regression:
  - `SCF.sln` builds with 0 errors.
  - GenCheck: the reference solution 1,508 of 1,508 and the test baseline 1,216 of 1,216 byte-identical.
  - SchemaCheck on SharpFactoryTest: 0 differences.
  - `Tests/SCF.Tests` 32 of 32 (with the quoted-names database); `Tests/SCF.App.Tests` 32 of 32 (with the test model and the docs database).
  - Code rule checker: 37 findings, all justified (public test classes that xUnit needs, website controllers and tag helpers, and the public engine and model types the other projects use); the 2 new ones are the new test classes.

Commit details

```
Add the Updating The Model docs page (SF-079)

New Getting Started page: when to update a model, the Update
wizard's Connection, Choose objects and Rebuild steps, what is kept
and what is read again, then Save, Preview and Sync. Two screenshots
rendered by DocsScreenshotTests from the Coverage-only database. The
page is in the docs menu and sitemap, linked from Model Generation,
and listed on the app's Documentation page.

Closes Sprint 4: GenCheck byte-identical on both references,
SchemaCheck 0 differences, all tests pass.

Bump version to 1.1.1.2.
```

---

## 1.1.1.1 — 2026-11-05 (Sprint 4, change set 6)

**The Model Generation page shows the new app**

Changes
- SF-103: new screenshots of the Avalonia app on the website's Model Generation page: Common settings, Connect, Choose objects, Build, and two new ones of the Models page (a table's details, and its generated code).
  - They are rendered headless (no window on screen) by a new test, `DocsScreenshotTests`. It walks the Add wizard against a database holding only the public Coverage schema, connected as `localhost`, so no internal database, server or machine name appears. It runs when `SHARPFACTORY_DOCS_DB` is set, and saves the images when `SCF_SCREENSHOTS` names a folder (`TESTING.md`).
  - The Coverage schema's script is now in the repository (`Tests/SCF.Tests/Fixtures/Coverage.sql`, the source of `Coverage.edmj`). It was run in a new local database, `SharpFactoryDocs`.
  - The page text follows the new screens: field names and their order (Model name, Server, Enable integrated security, User and Password, Database with Load), where connection errors show, Create model, Select all / None and search, the Build step, the Models page.
  - Deleted the 7 old WPF images the page no longer uses.
  - Quick Start video 12, "Visual Studio Integration", was taken off the Quick Start page: that feature was removed in 1.1.0.3.
  - Not included: the Sync page. It lists the solutions open in the machine's IDEs and its recent solutions, which would put local paths in a public image.
- SF-073: the text about the .NET version of new projects now says the generated code targets .NET 10 and that existing projects keep their target framework (the old text offered a choice of versions). No screenshot shows the old app version any more.
- The test harness can now show the app's real version (it always showed "test"); the images show v1.1.1.1.

Verification
- `DocsScreenshotTests` passes against `localhost;SharpFactoryDocs` (28 objects read, model built, the Shipment table's details and 6 code files shown). Each image was checked: `localhost`, the Coverage schema and the app version only.
- Website run locally: the Model Generation page returns 200 and its 6 images return 200. The Quick Start page lists videos 1 to 11.
- `SCF.sln` builds with 0 errors.

Commit details

```
New app screenshots on the Model Generation page (SF-103, SF-073)

The page shows the Avalonia app: Common settings, Connect, Choose
objects, Build, and the Models page with a table's details and its
generated code. The images are rendered headless by
DocsScreenshotTests from a database holding only the public Coverage
schema (its script, Coverage.sql, is now in the repository), on
localhost, so no internal name appears. The text follows the new
screens and says the generated code targets .NET 10. The unused WPF
images and Quick Start video 12 (Visual Studio integration) are gone.

Bump version to 1.1.1.1.
```

---

## 1.1.1.0 — 2026-11-05 (Sprint 4, change set 5)

**No internal database names in the repository**

Changes
- SF-003: scanned the repository's code, docs, website, tests and notes for every table, schema, procedure, database and server name of the reference solution's model and of the test database (about 1,700 names; a script compared them with every word in the repository's text files).
  - Website code examples: they use Microsoft's public WideWorldImporters sample (`AppDb.Sales.Customer`, `GetCustomersByCity`), nothing internal. Tests use the synthetic Coverage schema and `TestDb`.
  - Scrubbed: the real table, column and procedure names in three earlier release notes (1.0.8.6, 1.0.8.7, 1.0.9.5) and in `BACKLOG.md` (SF-084), now described without naming them, and the name of one of the reference models.
  - Not changed here: the old app screenshots on the Model Generation page show an internal server name; they are replaced next (SF-073). The old deployment tools name the old server's host and Linux user; that is noted in SF-045 next to SF-001, both still open.

Verification
- The same scan after the change finds none of the domain names; the remaining matches are ordinary words (`Customer`, `Status`, `Version`, …) and the generic `AppDb`.
- Documentation and notes only: no code changed.

Commit details

```
Scrub internal database names from the notes (SF-003)

Scanned the repository for the reference model's and the test
database's table, schema, procedure, database and server names.
The website's examples use the public WideWorldImporters sample and
the tests the synthetic Coverage schema. Real table, column and
procedure names in three earlier release notes and one backlog item
are now described without naming them. The old screenshots (SF-073)
and the deployment tools (SF-001, SF-045) are handled separately.

Bump version to 1.1.1.0.
```

---

## 1.1.0.9 — 2026-11-05 (Sprint 4, change set 4)

**The schema reader passes names as parameters**

Changes
- SF-033: the reader's queries pasted the database, schema, table, routine and column names into the SQL text inside quotes. A name with an apostrophe (`O'Brien`, `Sales's`) made the query invalid, and characters outside the server's code page could be lost.
  - Every name is now a parameter (`@catalog`, `@schema`, `@column`, `@object`).
  - Lists of tables or routines are numbered parameters (`@n0`, `@n1`, …), split into batches of 2,000 only when a schema has more names than SQL Server's limit of 2,100 parameters per query.
  - The one place a routine is named in SQL text (describing its result with `SET FMTONLY`, then running it) now doubles `]` in the name, as SQL Server's `QUOTENAME` does. For names without `]` the text is the same as before.
  - The queries are otherwise unchanged (same columns, filters and order), and the default-value lookup passes the same `schema.table` text as before, so the results for existing databases do not change.
- New test database (optional, documented in `TESTING.md`): `Tests/SCF.Tests/Fixtures/QuotedNames.sql` creates a schema, table, column, default, procedure and function with apostrophes, plus a procedure with `]` in its name. It was run in a new local database `SharpFactoryQuote's`.

Verification
- `SCF.sln` builds with 0 errors.
- New test `QuotedNamesTests` (runs when `SHARPFACTORY_QUOTED_NAMES_DB` is set): `O'Brien` with its 3 columns, identity, primary key, navigation property and the default `O''Neil`; `Region`'s unique key; the foreign key; `Get]Orders` with its parameter and 2 result columns; `Count's` with its parameter and scalar return. Passed.
- SchemaCheck on SharpFactoryTest: 0 differences.
- Database parity tests: building and updating the test model through the app still gives a byte-identical `.edmj`.
- `Tests/SCF.Tests` 32 of 32; `Tests/SCF.App.Tests` 31 of 31.

Commit details

```
Pass names to the schema reader's queries as parameters (SF-033)

Database, schema, table, routine and column names travel as SQL
parameters instead of being pasted into quoted SQL text, so names
with apostrophes or characters outside the server's code page work.
Name lists are numbered parameters, batched past SQL Server's limit.
Routines named in SQL text get ']' doubled. The queries are
otherwise unchanged: SchemaCheck finds 0 differences and the model
built from the test database is byte-identical.

New fixture QuotedNames.sql and a test that reads such names.

Bump version to 1.1.0.9.
```

---

## 1.1.0.8 — 2026-11-05 (Sprint 4, change set 3)

**No more silently swallowed errors in the schema reader**

Changes
- SF-034: the two empty `catch` blocks in `SqlConnector` now record what they caught.
  - **A failed connection says why.** The reason (wrong password, unknown server, no answer within 2 seconds) is logged, and the new overload `ValidateConnectionInfo(conInfo, out reason)` returns it. The Add and Update wizards show it under "Failed to connect!", and SchemaCheck prints it.
  - **Running a procedure to find its columns is logged.** When SQL Server cannot describe a routine's result without running it (a temporary table, dynamic SQL), a warning names the routine before the fallback runs it with NULL parameters. That fallback is the safety concern in SF-023.
  - `SCF.Db` now logs through `SCF.Common`'s `LogManager`, which writes only when an app has enabled it. That brought the `SCF.Common` namespace into `SCF.Utils`, so `CodeGenUtils` now names the generator's `Common` class as `CodeGeneration.Common` (no change in behavior).
- Left as they are: the engine's best-effort IDE scans (commented, and they only mean fewer suggestions), the logger's own catch, and the SQL engine template `SCF.CodeGenerator/Database.cs`, which is copied into generated code.

Verification
- `SCF.sln` builds with 0 errors.
- `Tests/SCF.Tests`: 31 of 31, including two new tests: a connection to a port nothing listens on returns a reason; and against SharpFactoryTest, describing `Coverage.UsesTempTable` (it uses a temporary table) leaves a warning in the log naming it.
- GenCheck: the reference solution 1,508 of 1,508 and the test baseline 1,216 of 1,216 byte-identical. SchemaCheck: 0 differences.

Commit details

```
Log the errors the schema reader swallowed (SF-034)

A failed connection keeps SQL Server's reason: it is logged and
returned by a new ValidateConnectionInfo overload, so the wizards
and SchemaCheck can show why. Running a routine to discover its
result columns (when SQL Server cannot describe it) is logged as a
warning. SCF.Db now logs through SCF.Common.

Bump version to 1.1.0.8.
```

---

## 1.1.0.7 — 2026-11-05 (Sprint 4, change set 2)

**Small review leftovers**

Changes
- SF-089, the smaller findings of the 1.0.9.6 review:
  - Website: `SecurityHeadersMiddleware` returned a 500 for a request with an empty path (such as `OPTIONS *`), because it called `StartsWith` on a null path. It now treats a null path as "not merchant services".
  - Website: `Program` read `hosting.json` through a static `_currentDir` field set in `Main`; `ConfigureKestrel` now gets the content root from the Kestrel context.
  - SchemaCheck: lists that differed only in how many times an item repeats were reported as "same items, different order". The comparison moved to the engine (`ListComparison`) and counts each copy, so a column listed twice now shows as a difference.
  - `SqlConnector.ConnectionProbe`: removed null checks on fields that are always set.
  - The other two parts went away with the WPF and Visual Studio code in 1.1.0.3: the console code duplicated between two WPF popups, and the comment in `RegistryUtils`.

Verification
- `SCF.sln` builds with 0 errors.
- `Tests/SCF.Tests`: 29 of 29, including a new `ListComparison` test (equal lists, a different order, a repeated item, differences on both sides).
- SchemaCheck on SharpFactoryTest: 0 differences.
- Website over HTTP: it starts on the `hosting.json` port; the home and documentation pages return 200, unknown pages the custom 404, and the security headers are present; `OPTIONS *` returns 405 with no exception in the log.

Commit details

```
Fix the small review leftovers (SF-089)

The website no longer fails on a request with an empty path and reads
hosting.json from the content root instead of a static field.
SchemaCheck counts repeated items through the new
SCF.Engine.ListComparison, so a duplicated column is reported as a
difference instead of "a different order". ConnectionProbe loses
dead null checks.

Bump version to 1.1.0.7.
```

---

## 1.1.0.6 — 2026-11-05 (Sprint 4, change set 1)

**`Model.Clone()` works**

Changes
- SF-104: `Model.Clone()` threw "FKey with Id … already exists", because `FKey.Clone()` did not copy the foreign key's id: every clone had -1, and the model's foreign-key collection refuses duplicates. `FKey.Clone()` now copies the id, which navigation properties use to find their foreign key.
- Backlog: Sprint 4 started (SF-104, SF-089, SF-034, SF-033, SF-003, SF-103 + SF-073, SF-079).

Verification
- New test: the Coverage model and its clone save to identical `.edmj` files.
- `Tests/SCF.Tests`: 28 of 28 pass.
- Nothing in generation or the app calls `FKey.Clone()`, so generated code cannot change. The full regression runs at the end of the sprint.

Commit details

```
Fix Model.Clone: copy the foreign key id

FKey.Clone did not copy the id, so cloning a model with more than one
foreign key threw "FKey with Id -1 already exists". A model and its
clone now save to identical .edmj files.

Bump version to 1.1.0.6.
```

---

## 1.1.0.5 — 2026-11-05

**Fixes for the 1.1.0.3 code review (15 findings)**

SF-105. A full review of the 1.1.0.x code (engine, app, command line, tests, workflows) found 15 issues. All are fixed, each with a test.

Changes
- Sync engine:
  - A project file already on disk (for example from a Sync into another solution next to this one) is kept as it is, NuGet packages included, and only added to the solution. Before, it was replaced by the template. The report lists these as "existing projects added".
  - The dependencies folder may have nested folders (`src/Generated`): projects anywhere inside it are in place. Before, every Sync "moved" them and rewrote the solution.
  - When a project moves, references to it are fixed in every project of the solution, the user's own included ("references updated").
  - Project references inside XML comments are ignored, and new ones are never added next to a commented-out one.
  - The generator's static file writer is restored when a run ends, so a finished preview (with all its file contents) is not kept in memory.
- Open solutions: when an IDE's window title gives only a solution's name (Visual Studio opened from its start window, Rider), it is looked up in Visual Studio's and Rider's own recent-solution lists (`RecentSolutionsReader`). On macOS and Linux the process scan uses `ps -ww` (no cut command lines), and only IDE processes count (a `dotnet build App.sln` no longer looks open).
- App:
  - While a model build or Sync runs, the navigation, the model picker and the Sync target column are locked, and the window refuses to close with a message.
  - Picking another model keeps the Sync target, report and the solution name you typed.
  - On macOS, a double-clicked `.edmj` opens through the system's activation event, after the unsaved-changes question.
  - The "solution already exists" warning stays visible.
  - The Sync page no longer marks an older model file as changed.
  - The theme combo follows the toolbar toggle.
  - Opening a file refreshes the pages once instead of twice.
- Backlog: SF-105 done; new SF-104 (`Model.Clone()` throws on foreign keys; nothing calls it).

Verification
- `SCF.sln` builds with 0 errors.
- Tests: `SCF.Tests` 27 of 27 (7 new); `SCF.App.Tests` 31 of 31 with the database parity tests (7 new in `ReviewFixTests`).
- GenCheck: the reference solution 1,508 of 1,508 and the test baseline 1,216 of 1,216 byte-identical. SchemaCheck: 0 differences.
- Linux (WSL, self-contained CLI): `generate` gives 1,216 of 1,216 identical files; `sync` into a new `.slnx` adds 9 references on the first run and changes nothing on the second.
- Rule checker: no new findings.
- Not run: the macOS file-open event on a real Mac.

Commit details

```
Fix the 15 findings of the 1.1.0.3 code review

Sync keeps project files already on disk, handles nested
dependencies folders, fixes every reference to a moved project,
ignores commented-out references and restores the generator's file
writer. Open solutions are also found through Visual Studio's and
Rider's recent lists, and the Unix scan only counts IDEs.

The app locks navigation and closing during a run, keeps the Sync
target when another model is picked, opens .edmj files handed over
by macOS, keeps the "already exists" warning, no longer marks old
model files as changed, keeps the theme combo current and refreshes
the pages once per open.

Bump version to 1.1.0.5.
```

---

## 1.1.0.4 — 2026-11-05

**The website's documentation describes the cross-platform app and file-based Sync**

SF-101: the documentation still told users to run the WPF app, open Visual Studio and pick an instance to Sync into. Only the app and Sync descriptions changed; code samples and everything about the generated code are unchanged.

Changes
- `GettingStarted/Installation`:
  - download the GitHub release asset for your OS (Windows zip, macOS zip with `TheSharpFactory.app`, Linux tar.gz); the app is self-contained
  - run `TheSharpFactory.exe` (it was `SharpFactory.exe`); on macOS the app is unsigned, so the first time you right-click it and choose **Open**
  - a new section on the `sharpfactory` command line (`sync`, `generate`, `--preview`)
  - pinning the app on Windows, macOS and Linux
- `GettingStarted/ModelGeneration`:
  - the Add wizard starts from **New model file** on Home, or **Add model** on the Models page; it notes **Load** for the database list, the Kerberos note for integrated security on macOS/Linux, and **Done** after the progress log
  - the Models page with its **Generated code** tab replaces "Model Details"; Save is in the top bar
  - "Sync To Visual Studio Solution" is now "Sync To Your Solution": no IDE needs to be running; the target list (open in Visual Studio, Rider or VS Code, synced before, near the `.edmj`), **Browse…**, a new solution (`.slnx` by default), the .NET version of new projects, **Preview** with diffs, Sync with the log and report, and the command line
  - the six WPF screenshots of the old main screen (Add, Model Details, Save, Sync), the Visual Studio picker and the .NET version step are off the page (the image files are still in `wwwroot`, see SF-103)
- `GettingStarted/Introduction`: "solution" instead of "Visual Studio solution", and a new **Any OS, Any IDE** section.
- `DataAccess/Repositories`, `QueryComposition/NavigationProperties`: IntelliSense in Visual Studio, Rider or VS Code; "your solution".
- `_Features`: the **VS Integration** card is now **Any OS, Any IDE**.
- `_Layout`: the meta description no longer says "using the Visual Studio platform".
- Backlog: SF-101 is done. New: SF-103 (new screenshots of the Avalonia app for the wizard steps, delete the unused WPF images, and Quick Start video 12 "Visual Studio Integration").

Verification
- The website builds with 0 errors. Run locally (`website` on port 60080): Installation, Introduction, Model Generation, Repositories, Navigation Properties and the home page return 200 and show the new text; Installation, Model Generation and the home-page feature card were checked in screenshots.
- `grep -rn "Visual Studio"` in the website: only the new text (Visual Studio named next to Rider and VS Code) and the Quick Start video 12 title (SF-103).
- Button and label names were taken from the app's XAML (`WelcomePage`, `ModelsPage`, `AddModelWizard`, `SyncPage`); the app itself was not run.
- The console shows only the known cookieconsent 404 (SF-047).

Commit details

```
Update the website's documentation for the cross-platform app

Installation, Model Generation, Introduction, Repositories,
Navigation Properties, the features list and the meta description
described the WPF app and choosing a Visual Studio instance to Sync
into. They now describe the app for Windows, macOS and Linux, the
sharpfactory command line, file-based Sync (open, synced-before,
nearby, any or a new .sln/.slnx) and Preview with diffs. Outdated
WPF screenshots are off the Model Generation page.

Bump version to 1.1.0.4.
```

---

## 1.1.0.3 — 2026-11-05 (Sprint 3, change set 4)

**No more Visual Studio automation or WPF; CI and releases for every OS**

Last step of `PLAN.md`.

Changes
- SF-097: the WPF app (`WPF/SharpFactory`) is deleted and out of `SCF.sln`. The Avalonia app covers every row of the parity checklist (1.1.0.2).
- SF-010: the Visual Studio automation is gone: `SCF.Utils/VS` (`SolutionManager`, `VSShellUtils`, `VSVersionUtils`, `MessageFilter`), `VSInstallation`/`VSInstance`, and the `Microsoft.VisualStudio.Interop` package. `CodeFile` moved from `SCF.Models/VS` to `SCF.Models` (same namespace). `CodeGenUtils.FileWriter` defaults to a plain write-if-changed (CRLF); the engine's hosts set it for each run.
- SF-086: `RegistryUtils.cs` (unused Visual Studio registry code) removed with the rest.
- SF-098: no Windows-only code left in the app or the libraries; `SCF.sln` builds with no CA1416 warnings. Logs and settings are in each OS's app-data folder.
- SF-099: `.github/workflows/ci.yml` builds `SCF.sln` and runs both test projects on Windows, Linux and macOS. It also generates the public test model on each OS and fails if any generated file differs between them.
- SF-041: `.github/workflows/release.yml`: on a `v*` tag, the app and the command line are published self-contained, single-file and compressed for win-x64, win-arm64, linux-x64, osx-x64 and osx-arm64, then attached to the GitHub release:
  - Windows: zip
  - Linux: tar.gz
  - macOS: an unsigned `.app` from `App/SCF.App/Packaging/macOS/Info.plist` (it opens `.edmj` files)
- `README.md` for the repository; `TESTING.md` covers the tests, the command line and CI; `PLAN.md` marks every step done.
- Backlog:
  - SF-010, SF-086, SF-097 and SF-098 are done.
  - SF-041 and SF-099 are ready (their first run is on GitHub).
  - SF-056 is updated for the new code.
  - New: SF-101 (the website's documentation still describes the WPF app and the Visual Studio picker) and SF-102 (macOS signing: needs a paid Apple account).
  - The guiding principle on the paced progress console now says how the new app keeps the logs readable: they stay on screen until Done or the next run.
  - Sprint 3 is closed.

Verification
- `SCF.sln` builds with 0 errors and no Windows-only (CA1416) warnings.
- GenCheck: the reference solution 1,508 of 1,508 and the test baseline 1,216 of 1,216 byte-identical. SchemaCheck: 0 differences.
- Tests: `SCF.Tests` 20 of 20; `SCF.App.Tests` 24 of 24 with the database parity tests (22 + 2 skipped without the test database).
- Publishing: the app and the command line publish self-contained for all five targets; compression takes the Windows app from 122 MB to 54 MB. In WSL, the macOS bundle step (version in `Info.plist`, executable bit) and the Linux tarball were checked with real builds.
- Not run: the workflows themselves (they need the GitHub repository, SF-007), and the app on a real macOS or Linux desktop.

Commit details

```
Remove the WPF app and the Visual Studio automation; add CI and releases

The Avalonia app replaces the WPF app, and Sync no longer needs
Visual Studio: SCF.Utils/VS, the VS installation models, the interop
package and RegistryUtils are gone, and no Windows-only code is left.

CI builds and tests on Windows, Linux and macOS and checks that all
three generate the same bytes. The release workflow publishes the
app and the command line for win-x64, win-arm64, linux-x64, osx-x64
and osx-arm64 on each version tag. New README.md.

Bump version to 1.1.0.3.
```

---

## 1.1.0.2 — 2026-11-05 (Sprint 3, change set 3)

**The Avalonia app**

SF-095: `App/SCF.App`, a new Avalonia 12 app (`TheSharpFactory`) for Windows, macOS and Linux. It uses the Fluent theme, CommunityToolkit.Mvvm and AvaloniaEdit. It covers every row of the parity checklist in `PLAN.md`.

Changes
- **Window:** a navigation rail (Home, Models, Layers, Settings, Sync, Documentation, About), a top bar with the model picker and New/Open/Save/Save as, a theme toggle, and a status bar with the version. Wizards and messages open over the page. Closing or opening another file with unsaved changes asks Save / Don't save / Cancel, and the title shows a marker while changes are unsaved.
- **Home:** new model file, open, recent files.
- **Models:** the model's counts and connection; a tree of tables, views, procedures, functions and sequences down to columns and parameters, with search; the read-only details the old screen showed, field for field; and a new **Generated code** tab that shows the selected object's generated files with C# highlighting (built in memory, nothing written). Add, Update and Delete (with confirmation).
- **Add wizard:** common settings (only for a new file) → connect (model name, server, integrated security or user/password, Load databases; a note about Kerberos on macOS/Linux) → choose objects (tri-state check boxes, search, select all/none, counts) → build with a progress log. The old rules and messages are kept. The progress log stays until you click Done.
- **Update wizard:** the connection summary → the objects with the model's current selection → rebuild.
- **Layers:** project name and namespace of the 6 model layers and 5 common layers, with the full names they produce.
- **Settings:** root namespace, use it in project names, dependencies folder, indent size (validated), a live preview of the resulting names, and the theme (System/Light/Dark).
- **Sync:**
  - targets: solutions open in an IDE, synced before, or near the model; Browse; or a new `.slnx`/`.sln` (folder, name, format)
  - the .NET version
  - Preview, with the list of added/changed/deleted files and a diff of each
  - Sync, with the log and a report
  - a model marked as synced keeps Sync turned off, as before
- **Documentation:** the 21 links; **About:** product, edition, version, plus where the logs and settings are.
- Errors are logged to the per-user log folder and shown in a message; the app keeps running.
- SF-096: `Tests/SCF.App.Tests` (24 headless tests: Avalonia.Headless with Skia, no window on screen, nothing driven on the desktop). Each test covers rows of the checklist. `DatabaseParityTests` builds the test model through the new Add wizard against SharpFactoryTest, and updates it through the Update wizard, then compares the saved `.edmj` with the one the WPF app built; they run when `SHARPFACTORY_TEST_EDMJ` names that file.
- Fixed while testing: refreshing the Sync target list during the automatic scan returned an empty list; the Add wizard saved an empty user and password with integrated security (the WPF-built file has none).
- `SolutionProjectHost` is internal (only the engine uses it).

Verification
- `SCF.sln` builds with 0 errors and no warnings in the new projects.
- `Tests/SCF.App.Tests`: 24 of 24 pass, including both database parity tests: the `.edmj` built and updated through the new UI is identical to the one the WPF app built from the same database.
- `Tests/SCF.Tests`: 20 of 20 pass.
- Rule checker: no new findings except the test classes, which xUnit and Avalonia need to be public (like the website's controllers), and the engine's result types, which its public methods return.
- Screenshots of every page and wizard step, rendered headless, were reviewed for layout in light and dark themes.
- Not done yet: the WPF app and the Visual Studio code are still in the repo (next change set). Not run: the app on a real macOS or Linux desktop.

Commit details

```
Add the Avalonia app

App/SCF.App replaces the WPF screens on Windows, macOS and Linux:
Home, Models (tree, details, generated-code preview), Layers,
Settings, Sync (target list, preview with diffs), Documentation and
About, with Add and Update wizards. It covers every row of the
parity checklist in PLAN.md.

Tests/SCF.App.Tests runs the app headless (24 tests). The database
parity tests build and update the test model through the new UI and
match the .edmj the WPF app built.

Bump version to 1.1.0.2.
```

---

## 1.1.0.1 — 2026-11-05 (Sprint 3, change set 2)

**Sync without Visual Studio, the target list, and the command line**

Changes
- SF-093: `SCF.Engine.Sync.SolutionSync` syncs a model container into a `.sln` or `.slnx`:
  - Missing projects are created in the dependencies solution folder with the `.csproj` template (`EnforceCodeStyleInBuild` false), as Sync did before.
  - When the dependencies folder changes, projects move (folder and solution entry) and references to them are fixed. Sync refuses to move a project into a folder that already has files, where the Visual Studio Sync deleted that folder.
  - Project references follow the same rules and order as before (`ProjectReferenceRules`); `ProjectFileEditor` adds or fixes them and leaves the rest of the project file as it is.
  - Only files whose content changed are written, always with CRLF.
  - Stale files: generated files the model no longer produces are deleted, only when their first line is the Sharp Factory marker, never in a project's root, `bin`, `obj`, `Properties` or `node_modules`.
  - `.sln` and `.slnx` through `Microsoft.VisualStudio.SolutionPersistence`; an existing `.sln` keeps its BOM, CRLF and every other line; new solutions get Debug/Release on Any CPU.
  - Preview: the same run without writing anything (no folders either), with the old and new content of each changed file for diffs.
- SF-094: `TargetSolutionFinder` and `RunningIdeScanner` build Sync's target list: solutions open in Visual Studio, Rider or VS Code (from their command lines, and window titles on Windows), the ones this `.edmj` was synced to, and the ones near the `.edmj`.
- `AppSettingsStore`: per-user settings (recent files, Sync targets per `.edmj`, theme) in each OS's application-data folder, outside the `.edmj`. `SHARPFACTORY_HOME` replaces the folder, for tests.
- SF-013: the command line, `App/SCF.Cli` (`sharpfactory`): `sync <model.edmj> <solution> [--preview]` and `generate <model.edmj> <folder>`.
- SF-100: on Linux, six Query folders came out as one folder with a backslash in its name (`Query\Builders`). `IOUtils.CreateSubFolder` now uses the OS separator (no change on Windows).
- New `Tests/SCF.Tests` (xUnit v3, 20 tests): Sync into new and existing `.sln`/`.slnx`, re-sync, preview, stale files, moving projects, the reference editor, validation, the target list and settings. They run in temporary folders outside the repo, on `Tests/SCF.Tests/Fixtures/Coverage.edmj`: the Coverage schema of the test database (synthetic names only), without the table named like its schema.
- The Release build of `SolutionManager.cs` failed on a misindented `#else` line; fixed.

Verification
- `SCF.sln` builds with 0 errors; 20 of 20 tests pass.
- GenCheck: the reference solution 1,508 of 1,508 and the test baseline 1,216 of 1,216 byte-identical.
- Sync of the test model into a new `SyncTest.slnx` outside the repository with the CLI: 5 projects in the `DataAccess` solution folder, 9 references, 1,216 files, all byte-identical to the baseline. With the NuGet packages a user adds by hand (`Microsoft.Data.SqlClient`, `Microsoft.SqlServer.Types`), the solution builds except the known SF-083 table. A second Sync changed nothing: 1,216 unchanged, the project files (with the hand-added packages) and the `.slnx` byte-identical.
- **Linux** (Ubuntu 24.04 in WSL, self-contained `linux-x64` build of the CLI, nothing installed in WSL):
  - `generate`: the test model gives 1,216 of 1,216 files and the reference solution 1,508 of 1,508, byte-identical to the Windows references.
  - `sync` into a new `.slnx` and a new `.sln`: the same files, references on the first run, nothing to do on the second; `.slnx` uses `/`, `.sln` the usual `\`.
  - The first Linux run found SF-100 and a Sync bug (project names read from `\` paths), both fixed and re-checked.

Commit details

```
File-based Sync, the Sync target list and the command line

SCF.Engine.Sync syncs a model container into a .sln or .slnx without
Visual Studio: creates and moves projects, adds project references
by the same rules, writes only changed files (CRLF), removes stale
Sharp Factory files, and offers a preview that writes nothing. The
target list suggests solutions open in an IDE, synced before, or
near the .edmj. Per-user settings live in the OS app-data folder.

New sharpfactory command line (sync, generate) and Tests/SCF.Tests
(20 tests). Folders named with a backslash now work on Linux.

Verified: GenCheck byte-identical (reference 1,508, test 1,216); the
CLI's Sync into a new .slnx matches the baseline and a second Sync
changes nothing; on Linux (WSL) generate and sync give the same
bytes.

Bump version to 1.1.0.1.
```

---

## 1.1.0.0 — 2026-11-05 (Sprint 3, change set 1)

**The engine: one place for the logic the screens held**

First step of `PLAN.md` (Avalonia UI, file-based Sync, Windows/macOS/Linux).

Changes
- `PLAN.md`: the plan, the architecture and the parity checklist of every field and action of the WPF app.
- SF-091: new `PackagedDependencies/SCF.Engine` library:
  - `ModelBuilder`: creating a model container, reading a database's objects, building and updating a model (moved from the WPF model screen, same progress messages).
  - `ModelValidation`: the model name, connection and common-settings rules (moved from the WPF popups).
  - `GenerationRunner`: the one generation order, used by both Sync and GenCheck through an `IProjectHost` (where projects and files go). Before, GenCheck carried its own copy of Sync's order.
- GenCheck generates through `GenerationRunner` with a `FolderProjectHost`.
- The WPF app uses the engine: Add/Update build models with `ModelBuilder`, and its Visual Studio Sync runs `GenerationRunner` with a temporary `VisualStudioProjectHost` (removed with the WPF app later in this plan).
- SF-092: generated files always use CRLF (`IOUtils.ToCrlf` where files are written), so macOS and Linux produce the same bytes as Windows.
- `CodeGenUtils.Reset` no longer reads the C# 7/10 switches from Visual Studio: they are always on for .NET 10 (SF-059, partly).
- `IOUtils`: the schema reader's error logs go to `IOUtils.LogFolder` (set by the app; defaults to the app folder through `AppContext.BaseDirectory`, which also works for single-file apps), and `IOUtils.CreateFolders` lets a Sync preview compute paths without creating folders.
- Backlog: Sprint 3 started; new items SF-093 to SF-099.

Verification
- Neither baseline has a lone LF or CR (1,216 and 1,508 files), so enforcing CRLF changes nothing on Windows.
- GenCheck through the new runner: the reference solution 1,508 of 1,508 and the test baseline 1,216 of 1,216 byte-identical.
- SchemaCheck on SharpFactoryTest: 0 differences.
- `SCF.sln` builds with 0 errors.
- Not run: the WPF app's UI (not launched without asking). Its Add/Update and Sync now call the engine with the same steps.

Commit details

```
Add SCF.Engine: model building, validation and one generation order

The logic the WPF screens held moves into a new SCF.Engine library:
ModelBuilder (create a container, read a database, build and update
a model), ModelValidation (model name, connection and settings
rules) and GenerationRunner, the one generation order that Sync and
GenCheck now share through an IProjectHost.

Generated files always use CRLF, so macOS and Linux produce the same
bytes as Windows. CodeGenUtils.Reset no longer asks Visual Studio
for the C# 7/10 switches. GenCheck output is byte-identical (reference
1,508 files, test baseline 1,216 files); SchemaCheck finds 0
differences.

Add PLAN.md with the Avalonia plan and the parity checklist.

Bump version to 1.1.0.0.
```

---

## 1.0.9.9 — 2026-11-05

**No generated code in the repository**

The repository goes to GitHub, so it doesn't carry code generated by test runs, and generated code is only built and tested outside it (user, 2026-11-05).

Changes
- SF-048: the old generated sample `DataAccess/` (5 projects) and its model `DbModels/ModelContainer.edmj` moved to a folder outside the repository. The copy was checked file by file before the repo copies were deleted: 253 files, identical, build output left out. Nothing in the code referenced them.
- `SCF.sln`: the 5 `DataAccess` projects and the `DbModels` solution folder are gone. The file keeps its BOM and CRLF.
- `TESTING.md` and the guiding principles in `BACKLOG.md`: generated code is never built or tested inside the repo, and the repo holds none. SF-003 and SF-060 updated for the new location.

Verification
- `SCF.sln` as a whole builds with **0 errors**. Before, it failed on CA1822 in the generated sample, an error that only this repo's `.editorconfig` produced.
- The moved sample builds in its new folder with 0 errors (one known warning, SYSLIB0051, SF-052).
- The repo scan found no other test output: no models, SQL, logs, database files or archives. Build output (`bin/`, `obj/`, `.vs/`) is already in `.gitignore`.
- A backup of both folders and the old `SCF.sln` is in the session scratchpad (`SF_backup_before_1.0.9.9.zip`).

Commit details

```
Move the generated DataAccess sample out of the repository

The repository goes to GitHub without code generated by test runs,
and generated code is built and tested only outside it. The old
DataAccess sample and DbModels/ModelContainer.edmj now live outside
the repository; their 5 projects and the DbModels folder
are removed from SCF.sln, which now builds with 0 errors.

Bump version to 1.0.9.9.
```

---

## 1.0.9.8 — 2026-11-05

**Generated projects don't fail the build on code-style rules**

Changes
- SF-090: the project files Sync creates now set `<EnforceCodeStyleInBuild>false</EnforceCodeStyleInBuild>`, so a solution's own code-style rules can't break the build of the generated code (user, 2026-11-05). This changes only the `.csproj` Sync writes for a new project. The generated `.cs` files are unchanged, and Sync doesn't rewrite the project files of projects that already exist.
- The `DataAccess/` sample projects, also Sync output, set it too: three had it `true`, two didn't set it.
- `BACKLOG.md`: the guiding principle "generator output does not change" lists this as a user-approved exception. `TESTING.md`: the compile instructions include the setting.

Verification
- The app and SCF.GenCheck build with 0 errors. GenCheck doesn't write project files, so its output is unaffected.
- `SCF.sln` still has one error: CA1822 in the generated `DataAccess/SCF.Query` sample. That is a code-analysis rule, not a code-style rule, and this repo's `.editorconfig` raises it to an error (`dotnet_diagnostic.CA1822.severity = error`), so the new setting doesn't cover it (SF-036, dropped). Confirmed: a copy of `SCF.Entity` and `SCF.Query` built outside the repository has 0 errors and one warning (SYSLIB0051, SF-052). The error only exists inside this repo.
- Not run: a Sync into a scratch solution to see the new project file. That is part of the Sync test the user is doing.

Commit details

```
Generated projects: EnforceCodeStyleInBuild false

The project file Sync creates for a new generated project sets
EnforceCodeStyleInBuild to false, so code-style rules in the user's
solution can't fail the build of generated code. The DataAccess
sample projects match. Generated .cs files are unchanged.

Bump version to 1.0.9.8.
```

---

## 1.0.9.7 — 2026-11-05

**Fixes from the code review of 1.0.9.6**

A code review of the 1.0.9.6 change set found the refactor itself faithful, and found four bugs in older code inside the touched functions (SF-088). The smaller findings are in SF-089.

Changes
- Website, not-found page: when an action returned `NotFound()` (for example the download page with no release link configured), the response was an empty 404. The re-execute kept the endpoint already chosen for the original path, so routing skipped matching and ran the same action again. `CustomNotFoundPageMiddleware` now clears the endpoint and route values before re-executing, so these requests get the custom page, still with status 404.
- App, Sync screen: listing the open Visual Studio instances crashed (`KeyNotFoundException`, and the app closed) when a running `devenv` was not in vswhere's list, such as a Preview edition, or when its path could not be read. Those instances are now skipped, and the path lookup ignores case. vswhere now runs with `-prerelease -utf8` (UTF-8 output keeps non-ASCII paths intact), and the process is waited for and disposed.
- App, Add and Update Model: an error while reading the database (or a model no longer loaded) left the progress screen open forever with no message. The error is now logged, shown in a message box, and the progress screen closes. On a failed Update the model is not changed.
- App, error handling: the UI error handler logged the exception but left it unhandled, so WPF closed the app and unsaved model changes were lost. It now marks the error handled and shows a message pointing to the error log.
- Backlog: SF-088 done; SF-089 added for the smaller findings.

Verification
- Builds: the app, the website, SCF.GenCheck and SCF.SchemaCheck build with 0 errors and no warnings. (`SCF.sln` as a whole still fails on the generated `DataAccess/SCF.Query` sample, CA1822, SF-036 dropped. It's not part of the checked builds.)
- Website, over HTTP:
  - With the test release link set: all 32 responses (per-request GUIDs masked) are identical to the 1.0.9.6 snapshot.
  - Without it: only the download page changes. It now returns the custom not-found page (404, 8,405 bytes) instead of an empty 404.
- vswhere with the new arguments returns valid JSON with both installed versions (Visual Studio 2026 and 2022).
- Not run: the app UI (not launched on the user's laptop without asking). The changed paths are the error paths of Add/Update and the Sync instance list. Generator, schema reader and `.edmj` code are untouched, so GenCheck, SchemaCheck and the round trip were not re-run.

Commit details

```
Fix four bugs found in the 1.0.9.6 code review

- Website: the 404 re-execute clears the endpoint and route values,
  so actions returning NotFound() get the custom page instead of an
  empty 404.
- Sync: skip Visual Studio instances vswhere does not list instead of
  crashing; case-insensitive path lookup; vswhere -prerelease -utf8.
- Add/Update Model: catch, log and show errors, then close the
  progress screen.
- App: the UI error handler marks errors handled and shows a message
  instead of letting the app close.

Bump version to 1.0.9.7.
```

---

## 1.0.9.6 — 2026-11-05

**C# rules applied to all of The Sharp Factory's own source**

The user's C# rules now apply everywhere in the generator, the app, the website and the tools. Generated code is not affected: its output does not change. The changes touch 168 `.cs` files and 17 `.xaml` files, and add 2 new files.

Changes
- Classes: every class is `sealed`, `abstract` or `static`. Classes used only inside their own project are `internal`: the whole app, the website's helpers and view models, the tools, and the library classes no other project uses. WPF windows and controls that became internal got `x:ClassModifier="internal"` in their XAML. Methods that were `internal` or `protected` (not overrides) in internal classes are now `public`.
- No lambdas, anonymous delegates, local functions or LINQ query syntax remain:
  - Schema reader (`StoreUtils`, `DbModelUtils`): the GroupBy/ToDictionary chains are plain loops that build the same dictionaries in the same order. The sorts keep `OrderBy`/`ThenBy` (stable, default comparer) with named key methods, so ordering is unchanged.
  - `SqlConnector.ValidateConnectionInfo`: the thread body moved into a small `ConnectionProbe` class.
  - `JsonUtils`: the deserialization error handler is a named method (`JsonErrorCollector`), and the writable-property filter is a loop.
  - App: background work and dispatcher calls are named methods, using `Task.Factory.StartNew(method, state)` and `Dispatcher.BeginInvoke(new Action<...>(method), args)`. `StartSTATask` uses a small runner class.
  - Website: the two inline middlewares are now `SecurityHeadersMiddleware` and `CustomNotFoundPageMiddleware`, added with `UseMiddleware`. The Kestrel, cookie policy, Razor and JSON setup in `Program` are named methods.
  - Tools: SchemaCheck rewritten without lambdas or its switch expression. The output is unchanged.
- `var` everywhere. `foreach` over the non-generic `DataRowCollection` and Visual Studio COM collections uses `.Cast<T>()`. Declarations that start as null use `var x = (T)null;`, as the code already did elsewhere.
- Naming: `VSInstallation`'s properties are PascalCase. vswhere's camelCase JSON still maps onto them, because Newtonsoft matches property names case-insensitively, so their naming suppressions were removed. `RegistryUtils` constants are `_camelCase` and its P/Invoke parameters camelCase.
- Exceptions the compiler or framework requires, which stay public:
  - 8 library classes exposed through public members that other projects use (`ModelCollection`, `SchemaCollection`, `TypeMappingInfo`, `VSProperties`, `VSCatalog`, and the 3 declaration base classes).
  - The website's controllers and tag helpers, because ASP.NET Core only discovers public ones. Their base-class members that hand out internal view models are `private protected`.
- 13 files that earlier shell edits had turned into LF are back to CRLF.
- `.claude/launch.json` added: preview configurations to run the website locally.
- Backlog: SF-085 done. New items SF-086 (`RegistryUtils` is unused: remove it?) and SF-087 (add the rule checker to `Tools/`?). The rules are listed in the guiding principles.

Verification
- A Roslyn rule checker (in the scratchpad) found 571 findings before and 23 after. The 23 are exactly the exceptions above.
- Builds: the app, the website, SCF.GenCheck, SCF.SchemaCheck and WinSCPClient build with 0 errors and no new warnings.
- Generated code: the reference solution 1,508 of 1,508 files byte-identical; test database baseline 1,216 of 1,216 files byte-identical.
- Schema reader: SchemaCheck on SharpFactoryTest finds 0 differences.
- `.edmj` save: loading and saving the reference model and the test model gives byte-identical files.
- Website: all 32 responses (status, selected headers, body; per-request GUIDs masked) are identical to the previous snapshot, including the 404 page, the security headers and the download redirect.
- App, driven with UI Automation once the user had freed the laptop:
  - It starts and shows v1.0.9.6. The Model Details, Documentation and About screens open.
  - **Add Model** against SharpFactoryTest with every object selected: Common Settings, connection, database list, object tree (16 schemas, 185 tables, 2 views, 22 procedures, 4 functions, 2 sequences), then the progress console. It finished in 40 s, and the model shows 185 / 2 / 22 / 4 objects.
  - **Update Model**: the connection summary, object tree and progress console work. It finished in 22 s with the same counts.
  - **Sync**: the Visual Studio instance list shows the open instance by name and version, read from vswhere through the renamed `VSInstallation` properties.
  - No error logs were written.
- Not verified: a full Visual Studio Sync. The only open instance was the user's own solution, so the test stopped at the instance list.

Commit details

```
Apply the C# rules to The Sharp Factory's own source

Every class is sealed, abstract or static; classes used only in their
project are internal, with public or private methods. No lambdas,
anonymous delegates, local functions, LINQ query syntax or switch
expressions remain: loops, named methods and small helper classes
replace them. var everywhere, PascalCase properties, _camelCase
private fields.

Generated output, the schema reader, .edmj saving and the website's
responses are unchanged (GenCheck, SchemaCheck, round-trip and
snapshot checks).

Bump version to 1.0.9.6.
```

---

## 1.0.9.5 — 2026-11-05

**Fix: generated code for stored procedures without parameters that return rows**

Changes
- SF-084: `StoredProcsGenerator` generated code that did not compile for a stored procedure with no parameters that returns rows. It passed `materializer` (the local function is `materialize`), wrote `new StoredProcResult<X>;` before the initializer, ended `Result = ...` with `;`, and closed with a bare `}`, which also threw off the indentation of the rest of the file. That branch now writes the same code as the with-parameters branch, except it passes `null` for the parameters. The SQL is unchanged.
- SF-083 (table named the same as its schema) dropped at the user's call: naming a table like its schema is bad practice, so it won't be fixed.
- The guiding principles in `BACKLOG.md` note the one approved exception to "generator output does not change": output that does not compile today. `TESTING.md` updated.

Verification
- Reference solution: 1,508 of 1,508 files byte-identical (exit code 0). Its model has no procedures of this kind, so nothing changed.
- Test database: 1,214 of 1,216 files identical to the baseline. The 2 that differ are the stored procedure repositories of the two schemas with parameterless procedures that return rows (`Coverage` and one schema of the copied database). The saved baseline was updated with those 2 files.
- The new output compiles: all 5 generated projects build with 0 errors on .NET 10. The only change was one line patched in a scratch copy to get past the known SF-083 table.
- The app builds with 0 errors.

Backlog: SF-084 done, SF-083 dropped.

Commit details

```
Fix generated code for parameterless stored procedures with results

The no-parameters branch of StoredProcsGenerator passed the wrong
local function name (materializer), wrote "new StoredProcResult<X>;"
before its initializer and closed it with a bare brace, so the
generated repository did not compile. It now writes the same code as
the with-parameters branch. Output changes only for those procedures.

Drop SF-083 (table named like its schema): won't fix.

Bump version to 1.0.9.5.
```

---

## 1.0.9.4 — 2026-11-05 (Sprint 2, change set 2)

**Permanent test database, schema regression tool, TESTING.md**

Changes
- SF-081: new permanent test database `SharpFactoryTest` on the local SQL Server (set up outside the repo):
  - structure-only copy of AppDbTest (170 tables, 17 procedures, keys and foreign keys), made with DacFx (structure export `SharpFactoryTestSchema.dacpac`);
  - plus a Coverage schema (`SharpFactoryTest.Coverage.sql`, in the repository as `Tests/SCF.Tests/Fixtures/Coverage.sql` since 1.1.1.1): every SQL Server column type, identity / computed / rowversion columns and defaults (one `varbinary` default over 4,000 characters), composite primary and unique keys, multi-column / self-referencing / one-to-one foreign keys, two foreign keys to one table, names that need cleaning, a table without a primary key, a trigger, 2 views, 4 functions (scalar, inline table, multi-statement table), 2 sequences, 5 stored procedures (with and without parameters and result sets, `OUTPUT` parameter, temp table);
  - test model `SharpFactoryTest.edmj` built with the app's own reader (185 tables, 2 views, 22 procedures, 4 functions, 2 sequences, 177 foreign keys) and generated baseline code (1,216 files), with compile-check projects.
- New tool `Tools/SCF.SchemaCheck` (in `SCF.sln`): `SCF.SchemaCheck <model.edmj> [model name ...]` re-reads each model's selected objects from its database the way the app's Update does and compares them with the stored model (columns, keys, navigation properties, foreign keys, procedure parameters and results, functions, sequences). Exit code 0 only when everything matches.
- New `TESTING.md`: the regression routine (build, GenCheck against a reference solution and against the test database baseline, SchemaCheck against the test database), what a good test database contains, and how to compile generated code. No private project, database or table names.

Verification
- SchemaCheck on the test model: "0 differences", exit code 0. On the reference AppDb model against AppDbTest: the same 5 known database differences, exit code 1. On a model whose database does not exist: "cannot connect", exit code 1.
- Compiling the generated baseline found two generator edge cases that produce code which does not compile: a table named the same as its schema (SF-083) and stored procedures without parameters that return rows (SF-084). With those objects left out (in a scratch copy) the rest compiles with 0 errors on .NET 10.
- The app, the website, SCF.GenCheck and SCF.SchemaCheck build with 0 errors. The reference solution still regenerates 1,508 of 1,508 byte-identical (checked in 1.0.9.3; nothing in the generator changed since).
- No private names in `TESTING.md` or the tools.

Backlog: SF-081 done. Sprint 2 closed (1.0.9.3 – 1.0.9.4).

Commit details

```
Add SCF.SchemaCheck and TESTING.md

New Tools/SCF.SchemaCheck console app: re-reads each model's selected
objects from its database the way the app's Update does and compares
them with the stored .edmj (columns, keys, navigation properties,
foreign keys, procedures, functions, sequences); exit code 0 only
when everything matches.

TESTING.md documents the regression routine: build, SCF.GenCheck
against a reference solution and a test database baseline, and
SCF.SchemaCheck against the test database.

Bump version to 1.0.9.4.
```

---

## 1.0.9.3 — 2026-11-05 (Sprint 2, change set 1)

**Schema reader: no crash on tables with cleaned names and identity/computed columns**

Found by the new test database (`SharpFactoryTest`, Coverage schema): creating a model crashed with `KeyNotFoundException: 'ORDER LINE'`.

Changes
- SF-082: `SCF.Utils/ModelUtils.ApplyIdentityComputedValues` looked the entity up by the singularized *raw* table name, but entities are named from the *cleaned* name (spaces and symbols replaced), so any table like `[Order Line]` with an identity or computed column crashed model creation. It also looked the column up by store name through the property-name index. It now uses `Utils.GenerateEntityName(tableName)` (the same function that names the entity) and `GetByStoreName` for the column. Every lookup that worked before resolves to the same entity and column.

Verification
- The full SharpFactoryTest model (185 tables, 2 views, 22 procedures, 4 functions, 2 sequences, 177 foreign keys) now reads without errors.
- Reference solution regenerated with `SCF.GenCheck`: 1,508 of 1,508 byte-identical.
- Re-reading AppDb from AppDbTest: same result as the baseline, and the saved model file is identical to the one from before the fix.
- `dotnet build` of the WPF app: 0 errors.

Backlog: SF-082 done. Added SF-083 and SF-084 (generator output that does not compile for two edge cases; waiting on the user's decision).

Commit details

```
Fix model creation crash for cleaned table names with identity columns

ApplyIdentityComputedValues looked entities up by the raw table name
while entities are named from the cleaned name, so a table such as
[Order Line] with an identity or computed column crashed model
creation. Look the entity up with GenerateEntityName and the column by
store name. Existing models and generated output are unchanged.

Bump version to 1.0.9.3.
```

---

## 1.0.9.2 — 2026-11-05 (Sprint 1, change set 5)

**Generator regression check in the repo: `Tools/SCF.GenCheck`**

Changes
- SF-058: new console tool `Tools/SCF.GenCheck` (added to `SCF.sln` under a "Tools" solution folder):
  `SCF.GenCheck <model.edmj> <output folder> [reference folder]`
  It generates every file for the model without Visual Studio, in the same order as Sync, laid out like the projects Sync creates. With a reference folder (e.g. the `DataAccess` folder of a previously generated solution) it compares every generated file byte for byte and reports identical / different / differing only in line endings or BOM / not in the reference. Exit code 0 only when everything is byte-identical (1 otherwise, 2 for usage errors).
- `SCF.Utils/CodeGenUtils.cs`: the 54 file writes go through a new `FileWriter` property, which defaults to the existing Visual Studio behavior (`VSShellUtils.ProcessFile`). The tool swaps in a plain folder writer; Sync is unchanged. The tool uses the same `CodeGenUtils` code paths as the app.

Verification
- Builds with code-style rules on: the tool and the WPF app, 0 errors.
- Reference model copy vs the reference solution's `DataAccess` folder: "1508 identical, 0 different" and exit code 0.
- Repo sample model vs repo `DataAccess`: "1 different (SQLEngine/Database.cs), 227 differ only in line endings" and exit code 1, matching the earlier analysis (SF-060).
- No arguments: usage message, exit code 2.

Backlog: SF-058 done. Sprint 1 closed (1.0.8.8 – 1.0.9.2, 15 items).

Commit details

```
Add SCF.GenCheck generator regression tool

New Tools/SCF.GenCheck console app: generates all files for an .edmj
without Visual Studio (same order as Sync) and optionally compares
them byte for byte with a reference folder; exit code 0 only when
identical. CodeGenUtils now writes through a replaceable FileWriter
that defaults to the existing Visual Studio behavior.

Verified: the reference model regenerates 1,508 of 1,508 files
byte-identical.

Bump version to 1.0.9.2.
```

---

## 1.0.9.1 — 2026-11-05 (Sprint 1, change set 4)

**Three small schema-reader bug fixes**

Changes
- SF-030: `SCF.Db/Sql/SqlTrigger.cs` read trigger names from the `TABLE_NAME` column instead of `TRIGGER_NAME`. Only the "has triggers" flag is used, so the model was never wrong; the trigger list itself is now correct.
- SF-031: `Lookup.GetTypeId` checked the lower-cased type name but looked up the original, so an upper- or mixed-case type name (e.g. `INT`) threw instead of resolving.
- SF-035: `CommonSettings.Clone()` now also copies `UseRootNSInProjectName` and `TargetFramework` (nothing calls it today).

Verification
- Direct tests: `GetTypeId("INT")` = `GetTypeId("int")` = 13 (`NVarChar` = 18, unknown = -1); `Clone()` keeps every setting; on a throwaway LocalDB database with one trigger (created and dropped by the test) the trigger list returns `TR_Item_Audit` instead of the table name. AppDbTest has no triggers.
- Generator: reference solution regenerated, 1,508 of 1,508 files byte-identical.
- Schema reader: re-reading AppDb from AppDbTest gives the same result as the baseline, and the saved re-read model file is identical to the one from before these fixes.
- `dotnet build` of the WPF app: 0 errors.

Backlog: SF-030, SF-031, SF-035 done. Added SF-081 (permanent test database, offered by the user).

Commit details

```
Fix trigger name column, type lookup casing and CommonSettings.Clone

- SqlTrigger: read TRIGGER_NAME, not TABLE_NAME
- Lookup.GetTypeId: look up the lower-cased name it checked
- CommonSettings.Clone: copy UseRootNSInProjectName and TargetFramework

Generated output and the model read from the database are unchanged.

Bump version to 1.0.9.1.
```

---

## 1.0.9.0 — 2026-11-05 (Sprint 1, change set 3)

**Website startup: one modern Program.cs instead of Program.cs + Startup.cs**

Requested by the user during the sprint: the website had both `Program.cs` and `Startup.cs`, and `WebHostBuilder` raised .NET 10 deprecation warnings.

Changes
- SF-050: `Websites/SCF.Web.CoreWebsite/Program.cs` now builds the site with `WebApplication.CreateBuilder` and contains everything `Startup.cs` did; `Startup.cs` is deleted. Same behavior:
  - content root: the current directory, as before
  - configuration: `appsettings.json`, `appsettings.{Environment}.json` (optional, reload on change) and environment variables
  - logging: only Console, Debug and EventSource, configured from the `Logging` section (the builder's default providers are cleared to match)
  - Kestrel endpoints from `hosting.json`
  - same middleware in the same order (forwarded headers, security headers, custom 404, developer exception page or exception handler + HSTS, static files, routing, cookie policy) and the same three routes, now registered with `app.MapControllerRoute`
  - same `ConfigManager` setup, logging folder and sitemap

Verification
- Website build: 0 errors; the ASPDEPR004/ASPDEPR008 deprecation warnings are gone.
- Behavior comparison: captured every response from the old build (all crawled pages, 404, sitemap, a stylesheet, a removed URL) and from the new build. After normalizing the per-request nonces and the random code-block IDs, all 32 responses are identical (status, response headers and content). Both listen on `http://localhost:60080` from `hosting.json`.
- Not checked: running in the Production environment.

Backlog: SF-050 done.

Commit details

```
Replace WebHostBuilder and Startup.cs with WebApplication

Merge Startup.cs into Program.cs using WebApplication.CreateBuilder,
keeping the same configuration sources, logging providers, Kestrel
endpoints (hosting.json), middleware order and routes. Removes the
.NET 10 WebHostBuilder deprecation warnings.

Every page, header and the sitemap were compared before and after:
identical apart from per-request nonces.

Bump version to 1.0.9.0.
```

---

## 1.0.8.9 — 2026-11-05 (Sprint 1, change set 2)

**Small app cleanups**

Changes
- SF-078: the main menu says "Exception" instead of "Exeption" (`WPF/SharpFactory/MainWindow.xaml`).
- SF-019: removed the leftover subscription limit on how many database objects could be imported. `ConnectionInfo` lost its read-only `ArtifactCount` and the constructor that took it (it now has a normal parameterless constructor); `Model`, the two connection popups and `MainWindow` stopped passing `-1`; `DbModelUtils.PopulateDbCategory` no longer counts objects against a cap. `ArtifactCount` was never written to the `.edmj` (read-only properties are skipped), so the file format is unchanged.
- SF-026: deleted the `BuildTools` folder (only `ILMerge.doc` and a leftover restore `obj` folder from the removed Zipper project were left; nothing referenced it).
- SF-051: the website's security-header code uses `Headers.Append` instead of `Headers.Add` (9 calls; ASP0019 warning gone; same headers sent).

Verification
- `dotnet build` of the WPF app and the website with code-style rules on: 0 errors; ASP0019 no longer reported.
- `.edmj` format: the reference model copy saved with the new code and with the pre-sprint code differs only in `TargetFramework` 9 → 11, the intended 1.0.8.4 behavior.
- Generator: reference solution regenerated, 1,508 of 1,508 files byte-identical.
- Schema reader: re-reading AppDb from AppDbTest gives exactly the same result as before the change.
- App launched with the reference model; its menu (read through UI Automation) shows "Exception".
- Website: home page 200 with all security headers present.

Backlog: SF-078, SF-019, SF-026, SF-051 done.

Commit details

```
Small cleanups: menu typo, license limit, BuildTools, header warning

- Fix the "Exeption" menu label
- Remove the leftover ArtifactCount subscription limit from
  ConnectionInfo and the schema reader (not part of the .edmj format)
- Delete the leftover BuildTools folder
- Use Headers.Append for the website security headers (ASP0019)

Generated output and the .edmj format are unchanged.

Bump version to 1.0.8.9.
```

---

## 1.0.8.8 — 2026-11-05 (Sprint 1, change set 1)

**Website and documentation text fixes; docs layout fixed on desktop**

Changes
- SF-070: Documentation → Introduction no longer offers a "30 day money back guarantee"; it now invites readers to try the free, open-source tool on their own database.
- SF-071: Contact no longer has the sales / pricing / volume licensing address.
- SF-074: Dependency Injection and Query Logging samples moved from `Startup.cs` ("in .NET Core") to a .NET 10 `Program.cs` using `WebApplication.CreateBuilder` (same calls: `RegisterModelConnectionString`, `Logger`, `LogEnabled`, `AddSingleton<IRepositoryContainer, RepositoryContainer>`). The DI page mentions `Host.CreateApplicationBuilder` for console and worker apps.
- SF-075: Project Setup now has a "Required NuGet Package" section (`Microsoft.Data.SqlClient` in the generated Repository project) and a note that servers without a certificate need `Encrypt=False` in the application's connection string.
- SF-076: the `.edmj` is described as "its own lightweight JSON based format" instead of "proprietary".
- SF-077: the seven Microsoft links now point at their current learn.microsoft.com addresses (each checked: 200), including the Visual Studio IntelliSense page without the VS 2019 version pin.
- SF-080 (found during verification): documentation pages were unreadable on desktop because the sidebar covered the content. The stylesheet positions it absolutely inside its column, which relied on Bootstrap 4 making columns `position:relative`; the site uses Bootstrap 5. Added that one rule for the docs sidebar column in `wwwroot/css/sticky_navbar.css`.

Verification
- Website builds; full crawl: all 28 pages 200, Download redirects; only broken asset is the known cookie-consent script (SF-047).
- Wording scan: no money-back, sales/licensing, `Startup.cs` / .NET Core or VS 2019 text left (the remaining "trial" is the testimonial, SF-043).
- Doc samples still check out against the generated code (same 7 demo-database names as before, everything else found).
- Visual check in the browser: Project Setup and Dependency Injection render correctly at desktop size (sidebar left, content right) and on a phone-size screen.

Backlog: SF-070, SF-071, SF-074, SF-075, SF-076, SF-077, SF-080 done.

Commit details

```
Fix outdated website and docs text; fix docs layout on desktop

- Remove the money-back guarantee and the sales/licensing contact
- Update DI and query logging samples to .NET 10 Program.cs
- Document the Microsoft.Data.SqlClient package and Encrypt=False
- Reword the "proprietary" .edmj description
- Point Microsoft links at learn.microsoft.com
- Make the docs sidebar column position:relative so the sidebar no
  longer covers the content (Bootstrap 5 dropped it from columns)

Bump version to 1.0.8.8.
```

---

## 1.0.8.7 — 2026-11-05

**Connect to SQL Server without encryption; schema reader verified against the user's database**

Decision (user, 2026-11-05): the server uses no certificates; no certificate option.

Changes
- `SCF.Db/SqlConnector.cs`: the connection string the app builds now sets `Encrypt=False` (encryption optional). Microsoft.Data.SqlClient 4.0 and later require encryption by default, which needs a server certificate; older versions didn't. Example of the resulting string (Windows authentication):
  `Data Source=localhost;Initial Catalog=AppDbTest;Integrated Security=True;Encrypt=False;Application Name="The Sharp Factory"`

Verification
- That exact connection string (taken from `SCF.Db` itself) connects to the local SQL Server, database AppDbTest; before the change it was rejected with "The certificate chain was issued by an authority that is not trusted".
- Schema re-read: read the AppDb model's tables and procedures from AppDbTest the way the app updates an existing model (`PopulateDbObjectModel` → `OverlayCurrentModel` → read tables, keys, foreign keys, identity/computed columns, procedures) and compared with the AppDb model in the reference `.edmj` (a scratch copy; the reference solution untouched):
  - 172 tables, 171 foreign keys, 9 stored procedures compared.
  - 5 differences, all in the database rather than the reader: 2 tables not in AppDbTest, an extra column in one table, a different column order in another (confirmed in `INFORMATION_SCHEMA.COLUMNS`), and a stored procedure that no longer returns one of its result columns.
  - Everything else matches: column types, sizes, nullability, identity, computed, defaults, primary and unique keys, navigation properties, foreign keys and procedure parameters.
  - Reading took about 35 seconds (baseline for SF-021).
- `dotnet build` of the WPF app: 0 errors.

Backlog: SF-061 and SF-062 done. SF-021 has a measured baseline.

Commit details

```
Connect to SQL Server without requiring encryption

Microsoft.Data.SqlClient 4.0+ requires an encrypted connection by
default, which fails against servers without a certificate. Build the
schema-reader connection string with Encrypt=False, as older SqlClient
versions behaved.

Verified by re-reading a 172-table model from a local SQL Server and
comparing it with the stored model.

Bump version to 1.0.8.7.
```

---

## 1.0.8.6 — 2026-11-05

**Generator output now byte-identical to the reference solution**

The user provided a reference solution generated by the real generator (read-only; never modified), with its model `DataModels/ModelContainer.edmj` (two models: one with 70 tables, and AppDb with 172 tables and 9 stored procedures).

Changes
- `SCF.CSharpGenerator/CodeBuilder/XmlComment.cs`: `MethodXmlComment` returned early for methods with no parameters, so they never got their `<returns>` doc comment. It now writes `<returns>` for every method, as the reference does (274 files were missing it).
- `SCF.CodeGenerator/Database*.cs` (the eight embedded SQL engine templates): converted from LF to CRLF, matching the reference output (SF-027).
- `SCF.CodeGenerator/DatabaseStoredProc.cs` and `DatabaseUpdate.cs`: added the final newline the reference output has.

Verification
- Copied the reference `.edmj` to a scratch folder and switched only the copy's connections to Windows authentication on `localhost` (AppDb → AppDbTest). The reference file is unchanged; nothing in the reference solution was modified (checked afterwards).
- Generated code from the copy with the no-Visual-Studio harness (1,508 files in about 3.5 seconds) and compared with the reference solution's `DataAccess` folder:
  - Before the fixes: 1,232 identical; 274 differed only by missing `<returns>` comments; 2 by a trailing blank line; 8 SQL engine files by line endings.
  - After the fixes: **all 1,508 generated files byte-identical** to the reference. The 130 files that exist only in the reference are hand-written (no generated-file marker).
- The repo's own `DataAccess` sample now matches on 227 of 228 files; the remaining one comes from an older template (SF-060).
- `dotnet build` of the WPF app: 0 errors.
- Found while preparing the database check: the app can't connect to the local SQL Server (default self-signed certificate rejected, because `SCF.Db` doesn't set `TrustServerCertificate`). Logged as SF-062; the schema re-read against AppDbTest waits on it.

Backlog: SF-027 and SF-063 done; SF-061 in progress (code comparison done). Added SF-062, SF-063.

Commit details

```
Match reference generator output exactly

Compared against a reference solution produced by the generator
(1,508 generated files) and fixed every difference:

- Write the <returns> doc comment for methods without parameters too
  (MethodXmlComment returned early)
- Convert the embedded SQL engine templates to CRLF
- Add the final newline to the DatabaseStoredProc and DatabaseUpdate
  templates

Generated output is now byte-identical to the reference.

Bump version to 1.0.8.6.
```

---

## 1.0.8.5 — 2026-11-05

**Microsoft.Data.SqlClient upgraded to the latest (7.1.1)**

Decision (user, 2026-11-05): use the latest Microsoft.Data.SqlClient.

Changes
- `PackagedDependencies/SCF.Db/SCF.Db.csproj` and `DataAccess/SCF.Repository/SCF.Repository.csproj`: `Microsoft.Data.SqlClient` 5.1.1 → 7.1.1 (latest stable).
- Same two projects: added a direct reference to `System.Security.Cryptography.Pkcs` 10.0.14. SqlClient 7.1.1 brings in 9.0.18, which has a known high-severity advisory (GHSA-846f-f764-76mx).
- No source code changes.

Verification
- `dotnet build` of the WPF app (with all generator projects): 0 errors. All NU1902/NU1903 vulnerability warnings are gone (previously from SqlClient 5.1.1, Azure.Identity 1.7.0, Microsoft.IdentityModel 6.24.0, then Pkcs 9.0.18); only the Windows-only COM warnings (CA1416) remain.
- Schema reader end-to-end on SqlClient 7.1.1 against a throwaway LocalDB database (created and dropped by the test): connection check, database list, tables with identity/computed/rowversion/default/XML columns, primary/unique/foreign keys and navigation properties, a view, a stored procedure with parameters and result columns, table and scalar functions, and a sequence were all read correctly.
- Not done: the same test on the full SQL Server instance; the user will provide their own database and code base to compare against (SF-061).

Backlog: SF-025 done. Added SF-061.

Commit details

```
Upgrade Microsoft.Data.SqlClient to 7.1.1

Move SCF.Db and the DataAccess sample from Microsoft.Data.SqlClient
5.1.1 to 7.1.1, and reference System.Security.Cryptography.Pkcs
10.0.14 directly to replace the vulnerable 9.0.18 it pulls in. Clears
all NuGet vulnerability warnings. No source changes.

Bump version to 1.0.8.5.
```

---

## 1.0.8.4 — 2026-11-05

**Generated code targets .NET 10 only; template-loading bug fixed**

Decision (user, 2026-11-05): the new version works with .NET 10 onwards; every other version is gone. .NET 11 will follow soon, so adding it should stay easy.

Changes
- `SCF.Models/EntityDataModel/TargetFrameworks.cs`: the enum now has only `NET10 = 11`. Removed .NET Framework 4.6.1–4.8.1, .NET Standard, .NET Core, .NET 6 and .NET 7. Numbering continues from the old values, so .NET 11 will be `NET11 = 12`.
- `CommonSettings.TargetFramework`: a model with no target framework, or one saved with a removed framework, loads as .NET 10 (verified: the sample `.edmj`, saved as .NET 6, loads as `NET10`).
- `SCF.Utils/VS/SolutionManager.cs`: the four hard-coded project templates (netcoreapp3.1, net6.0, net7.0, netstandard2.1) are replaced by a small template table with one entry, `net10.0`; same project file shape as the old .NET 7 template. Removed the classic .NET Framework path (Visual Studio class-library template, `Class1.cs` cleanup).
- `SCF.Utils/CodeGenUtils.cs`: the C# 7 / C# 10 syntax switches no longer depend on the target framework (every supported target allows them); they depend only on the Visual Studio instance, as before.
- `SCF.CodeGenerator/Query/LookupGenerator.cs`: removed the "older than .NET Framework 4.7.2" branches; generated `HashSet`s always get their capacity, as they already did for every target from 4.7.2 on.
- `SCF.CodeGenerator/Common.cs`: generated code always uses `Microsoft.Data.SqlClient`. Previously only .NET 6 did; .NET 7 got `System.Data.SqlClient` (SF-032).
- `SCF.Utils/VS/VSShellUtils.cs` and the WPF sync dialog: removed the .NET Core / .NET Standard special case that skipped refreshing project items; .NET 10 projects refresh like .NET 7 projects did. The sync dialog's ".NET Version" list now shows only .NET 10.
- **Bug fix:** `SCF.CodeGenerator.csproj` now pins the embedded SQL engine templates' resource names (`LogicalName="SCF.CodeGeneration.Database*.cs"`). The DLL named them `SCF.CodeGenerator.Database*.cs` while the code looks up `SCF.CodeGeneration.Database*.cs`, so Sync crashed when it reached the Repository project. This was already the case in the .NET 7 build (checked); found by the regression harness below.
- C# files touched were normalized to CRLF per `.editorconfig`.

Verification
- `dotnet build` of the WPF app (including all generator projects): 0 errors.
- Regression check without Visual Studio: a scratch harness loads `DbModels/ModelContainer.edmj` and runs the generators in the same order as Sync, writing the files to a folder.
  - Ran it with the generator from before this change (from the pre-1.0.8.2 backup; only the template-name fix applied so it could run) and with the new generator: **all 228 generated files byte-identical**.
  - Compared with the checked-in `DataAccess/`: 178 identical. The rest differ only in ways unrelated to this change (doc `<returns>` comments, an older `Database.cs` template, trailing blank lines), so `DataAccess/` predates the current generator (SF-060).
- Not verified: the new `net10.0` project template inside Visual Studio (Sync needs a running Visual Studio).

Backlog: SF-012, SF-032, SF-053, SF-055 done. Added SF-056 (.NET 11), SF-057, SF-058 (keep the regression harness), SF-059, SF-060. Guiding principles: generated code targets .NET 10 and later only.

Commit details

```
Generate .NET 10 projects only; fix SQL engine template loading

Drop every target framework except .NET 10 from the generator:
.NET Framework 4.x, .NET Standard, .NET Core, .NET 6 and .NET 7.

- TargetFrameworks enum: only NET10 (= 11; NET11 will be 12)
- Models saved with a removed or missing framework load as .NET 10
- SolutionManager: one net10.0 project template in a small table;
  remove the classic .NET Framework project path
- Generated code always uses Microsoft.Data.SqlClient
- Remove framework-specific branches in LookupGenerator, CodeGenUtils,
  VSShellUtils and the sync dialog
- Fix: pin LogicalName on the embedded Database*.cs templates; they
  were looked up under a different name and Sync crashed

Generated output for the sample model is byte-identical to before.

Bump version to 1.0.8.4.
```

---

## 1.0.8.3 — 2026-11-05

**Migrate to .NET 10, code unchanged**

Decision (user, 2026-11-05): move everything to .NET 10 and keep it the same as much as possible; no new C# features.

Changes
- All 14 projects retargeted: `net7.0` → `net10.0`, and the WPF app `net7.0-windows` → `net10.0-windows`. No other project properties changed.
- Every project now pins `<LangVersion>11.0</LangVersion>`, the C# version `net7.0` used by default. Without it .NET 10 would compile as C# 14, and the enforced style analyzers would start asking for newer syntax.
- `Microsoft.AspNetCore.Mvc.NewtonsoftJson` 7.0.5 → 10.0.14 in the website: it ships with ASP.NET Core and has to match the framework version.
- No source code changes. Other packages unchanged: Newtonsoft.Json 13.0.3, Microsoft.Data.SqlClient 5.1.1 (upgrade tracked as SF-025), Microsoft.VisualStudio.Interop 17.14.40260, WinSCP 5.21.8.

Verification
- `dotnet build` with code-style rules on: the WPF app, the website and all generator projects build with 0 errors.
- Whole-solution build: the only error is the existing one in the generated `DataAccess/SCF.Query` sample (CA1822, SF-036). It stops MSBuild before some other projects in a solution build, so the WPF app and the website were also built individually.
- New warnings on .NET 10, all non-blocking and left as-is (logged in the backlog): ASPDEPR004/ASPDEPR008 (`WebHostBuilder` obsolete, SF-050), ASP0019 (`Headers.Add` in `HeaderManager`, SF-051), SYSLIB0051 (generated `DataExchangeException`, SF-052), NU1902/NU1903 (SqlClient 5.1.1 and its transitive packages, SF-025).
- WPF app launched natively on .NET 10 (`Microsoft.NETCore.App` / `Microsoft.WindowsDesktop.App` 10.0.14, no roll-forward): main window opened, responsive, no error logs.
- Website ran natively on .NET 10: `/`, `/QuickStart`, `/Contact`, `/PrivacyPolicy`, `/sitemap.xml` and the Documentation pages checked return 200. Download redirects (302) when the releases URL is set; removed pages return 404; security headers still sent.
- The project files were backed up before the change.

Backlog: SF-011 done. Added SF-049 (System.Text.Json, optional), SF-050, SF-051, SF-052, SF-053 (.NET 10 as a target for generated code). Added ".NET 10, same code" to the guiding principles.

Commit details

```
Migrate to .NET 10

Retarget all projects from net7.0 to net10.0 (WPF app:
net10.0-windows). Pin LangVersion to 11.0 in every project so the code
stays on the C# version it was written for and no new language features
creep in. Update Microsoft.AspNetCore.Mvc.NewtonsoftJson to 10.0.14 to
match ASP.NET Core 10. No source changes.

Bump version to 1.0.8.3.
```

---

## 1.0.8.2 — 2026-11-05

**Remove the company and licensing leftovers; free forever**

Background (user, 2026-11-05): Sun Code Factory LLC was the user's own company and is defunct. The user owns the code and the thesharpfactory.com domain. The Sharp Factory will be free forever.

Changes
- Removed the "Copyright (c) Sun Code Factory LLC. All rights reserved." header block (copyright, company and author lines) from 274 files: 255 C# files with the `//` header, 17 XAML files with the header in a `<!-- -->` comment, and 2 variants. BOMs and line endings preserved. The attribution comment in `SCF.Models/Inflector.cs` ("based on https://github.com/abelepereira/Inflector-Portable") was kept.
- WPF About box: edition now "Free & Open Source"; the copyright line is replaced with "Free forever." and the website address.
- Website footer: removed the company street address and "© year The Sharp Factory. All Rights Reserved"; now reads "The Sharp Factory. Free & open source, forever." (the Email Us link stays).
- Website Privacy Policy: removed the company name and mailing address, and the parts that no longer apply: sign-up for subscriptions/licenses, registered users, logged-in users, e-commerce, and references to the removed Terms and License Agreement pages. The general visitor, security, links, statistics, cookies, changes and contact sections are unchanged.
- References to thesharpfactory.com (docs links, info@ and privacy@ email addresses, cookie domain) are kept: the user owns the domain.
- Generated code is not affected; the generator never wrote the company header into its output.
- `BACKLOG.md`: added "Guiding principles" (free forever; user owns the code and domain).

Verification
- No file outside the notes mentions Sun Code Factory anymore.
- `dotnet build` of the WPF app and the website with code-style rules on: 0 errors each. Warnings unchanged in kind (CA1416, NETSDK1138, NU1903).
- `DataAccess` still shows only the existing generated-code error (SF-036); nothing new.
- A zip backup of the whole folder was taken before the header removal.

Backlog: SF-006 and SF-042 done.

Commit details

```
Remove company and licensing leftovers

Sun Code Factory LLC no longer exists and The Sharp Factory is going
to be free forever.

- Strip the "Copyright (c) Sun Code Factory LLC. All rights reserved."
  header from 274 source, XAML and Razor files (third-party
  attribution in Inflector.cs kept)
- About box: "Free & Open Source" / "Free forever." instead of the
  company copyright
- Website footer: drop the company address and "All Rights Reserved"
- Privacy Policy: drop the company name and address and the sections
  about subscriptions, registered users and e-commerce

Bump version to 1.0.8.2.
```

---

## 1.0.8.1 — 2026-11-05

**Website becomes a free download site; backend, subscriptions, accounts and encryption removed**

Decisions (user, 2026-11-05): the website stays and offers the download; no subscription or licensing features; no encrypted components; no user accounts; Download goes to GitHub Releases; no updater.

Changes
- Deleted 20 projects and removed them from `SCF.sln`:
  - WebAPI: `SCF.Web.CoreApi`, `SCF.Web.CoreApiLibrary` (the app's encrypted session/DLL download API), `SCF.Web.CoreWebsiteApi`, `SCF.Web.CoreWebsiteApiLibrary` (the website's backend), `SCF.Web.Routing`, `SCF.Web.Common`, `SCF.Web.Swagger`
  - Dependencies: `SCF.BusinessLayer`, `SCF.BusinessLayer.Interfaces`, `SCF.Communications.Backend`, `SCF.Configuration`, `SCF.Constants`, `SCF.Facades.Base.SecureServer`
  - Common: `SCF.Communications` (encryption), `SCF.Compression`, `SCF.Facades.AppSecureClient`, `SCF.Facades.Base.SecureClient`, `SCF.Facades.Common`
  - Websites: `SCF.CoreWebsiteApi.JsonClient`, `SCF.Web.ClientDetection`
- Website (`Websites/SCF.Web.CoreWebsite`):
  - Removed the Account (subscriptions, billing, support tickets), Membership (register, login, password reset, email confirmation), Store (cart, PayPal checkout) and Merchant (PayPal transactions) areas, the Subscribe page, the commercial License Terms and Subscription Agreement pages, email templates and the email sender (MailKit), Identity/cookie sign-in, and data-protection keys stored through the API.
  - Home page: pricing plans, discount banners, payment logos and checkout scripts removed. Header and call to action now say "Free & Open Source" with a Download button.
  - Layout: removed Buy, Sign Up, Login and the account menu; footer "Get Sharp Factory" now links to Download; dropped the Subscription Agreement / License Terms / Terms of Use links.
  - Download (`/Downloads/Installers/SharpFactory`): now redirects to `Downloads:SharpFactoryReleasesUrl` (the latest GitHub release). It returns 404 until that URL is set (SF-040). Download logging, the subscriber lookup and browser/OS detection are gone.
  - Documentation → Installation page rewritten: download from GitHub, unzip, run `SharpFactory.exe`; no login, no subscription token, no internet needed.
  - Controllers no longer take a sign-in manager; `ViewModelContainer`/`LayoutViewModel` lost the subscriber, login/register and password-policy members.
  - New website-local `Helpers/Configuration/ConfigManager.cs` (site title, host domain, environment, logs folder, releases URL) and `Helpers/Routing/AreaNames.cs` replace the deleted shared projects.
  - `appsettings.json` / `appsettings.Development.json` now hold only AppSettings (SiteTitle, HostDomain), Downloads, AppLogs, Logging and AllowedHosts. The API bearer token, SMTP credentials, PayPal settings and encryption password are gone from these files (rotation still needed, SF-002).
  - Response-compression registration dropped: it was registered but the middleware was never added, so behavior is unchanged.
  - Deleted unused assets: account/checkout JS, billing/subscription/support CSS and JS bundles, payment logos.
  - Website C# files normalized to CRLF per `.editorconfig`.
- `Common/SCF.Common/AppName.cs`: removed the `SFUpdater` and `SharpFactoryDeps` constants.
- The website's original SMTP settings (production and Development) were extracted from the pre-change backup and handed to the user in a file outside the repo.

Verification
- `dotnet build` of the WPF app and the website with code-style rules on: 0 errors each.
- Whole-solution build: the only error is in the untouched generated sample `DataAccess/SCF.Query` (CA1822 under the .NET 10 SDK analyzers; generator bug SF-036).
- Ran the website locally (Development, rolled forward to a newer ASP.NET runtime):
  - 200: `/`, `/QuickStart`, `/Contact`, `/PrivacyPolicy`, `/sitemap.xml`, and the Documentation pages checked (Introduction, Installation, Syntax, Repositories).
  - Custom 404: `/Terms/LicenseTerms`, `/Membership/Auth/Login`, `/Store/Purchase/Checkout`, `/Account/Subscriptions`.
  - `/Downloads/Installers/SharpFactory`: 404 with no URL set; 302 to the configured URL when one is set.
  - Home page shows no Buy/Login/Sign Up/pricing. Only console error: `wwwroot/lib/cookieconsent` 404, because `wwwroot/lib` is empty in the repo (predates this change, SF-047).
- No encryption APIs remain in the kept code (`Common`, `PackagedDependencies`, `WPF`, `Websites`).
- A zip backup of the whole folder was taken before the removals.

Backlog: SF-004, SF-008, SF-009 done; SF-002 files done (rotation open); SF-018 dropped. Added SF-036, SF-040 to SF-048.

Commit details

```
Turn the website into a free download site; remove backend and encryption

The Sharp Factory is going open source. Remove everything that existed
to sell and enforce subscriptions:

- Delete the WebAPI projects (app session/DLL download API and the
  website backend), the business layer, configuration/constants
  projects, and the encryption, compression and secure-client/server
  facade projects (20 projects)
- Website: remove accounts (register/login/password reset), support
  tickets, subscriptions, billing, PayPal store, email sending, the
  commercial terms pages and the pricing section of the home page
- Download now redirects to the latest GitHub release
  (Downloads:SharpFactoryReleasesUrl)
- Rewrite the Installation docs page for the free download
- Replace shared config/routing with small website-local classes
- Strip secrets from the website appsettings files

Bump version to 1.0.8.1.
```

---

## 1.0.8.0 — 2026-11-05

**WPF app references the generator projects directly; no more download or in-memory loading**

Changes
- `WPF/SharpFactory/SharpFactory.csproj`: replaced the `SharpFactoryDeps.dll` reference with project references to `SCF.CodeGenerator`, `SCF.Db`, `SCF.Models` and `SCF.Utils`. Removed the references to `SCF.Compression`, `SCF.Facades.AppSecureClient`, `SCF.Facades.Base.SecureClient` and `SCF.Facades.Common`. `SCF.Common` (logging, versioning) is still referenced.
- Deleted the `SharpFactoryDeps` intermediary: `DependencyContainers/SharpFactoryDeps` (including its ILMerge step), `PackagedBinaries/`, and their entries in `SCF.sln`.
- Removed the light-client startup:
  - Deleted `SCFEntryPoint.cs` (embedded/compressed assembly loading and `AssemblyResolve`), `LoaderWindow` (version check, updater, dependency download), and `LoginPopupControl` (subscription login).
  - `Program.cs` now enables logging, creates `App`, and opens `MainWindow` directly. Also dropped the 5-second Debug sleep that waited for the server.
  - `MainWindow.Initialize` takes only the version. Edition and artifact limit came from the subscription and are gone; the artifact limit stays at -1 (unlimited).
- Removed the Help → Support section (it sent tickets to the server): `SupportSectionManagerControl`, `Models/SupportCategory.cs`, and the nav button.
- `Display/DisplayManager.cs`: replaced the `ScreenInfo` DTO (from `SCF.Facades.Common`) with a plain scale factor.
- XAML: `ModelManagerControl.xaml` and `AddOrUpdatePopupControl.xaml` now import `SCF.Models` from `assembly=SCF.Models` instead of `assembly=SharpFactoryDeps`.
- Deleted `Microsoft.VisualStudio.Settings.15.0.dll` and `Microsoft.VisualStudio.Shell.15.0.dll` from the WPF folder (only embedded for in-memory loading; nothing references them).
- `PackagedDependencies/SCF.Utils/SCF.Utils.csproj`: replaced the hard-coded `..\..\..\Program Files\...` DLL paths for EnvDTE/VSLangProj with the `Microsoft.VisualStudio.Interop` 17.14.40260 NuGet package, so it builds on any machine.
- Build fixes for the .NET 10 SDK's stricter code-style checks (`EnforceCodeStyleInBuild` stays on):
  - Converted 202 LF-only `.cs` files in `PackagedDependencies`, `WPF` and `Common/SCF.Common` to CRLF, as `.editorconfig` requires (`end_of_line = crlf`). Whitespace only, no code changes. The eight embedded engine templates (`SCF.CodeGenerator/Database*.cs`) were left as-is so generated output is unchanged (SF-027).
  - `SCF.Utils/JsonUtils.cs`: dropped explicit lambda parameter types (IDE0350).

Verification
- `dotnet build WPF/SharpFactory/SharpFactory.csproj` with code-style enforcement on: **0 errors**. Warnings: NETSDK1138 (net7.0 out of support, SF-011), NU1903 (SqlClient vulnerability, SF-025), CA1416 (Windows-only COM calls).
- Output folder contains `SCF.CodeGenerator.dll`, `SCF.Db.dll`, `SCF.Models.dll`, `SCF.Utils.dll`, `SCF.CSharpGenerator.dll` directly; no `SharpFactoryDeps`.
- Smoke test: launched `SharpFactory.exe` (rolled forward to the .NET 8 desktop runtime because .NET 7 isn't installed here). The main window opened directly, stayed responsive, and wrote no error logs. Not yet tested: loading an `.edmj`, connecting to SQL Server, generating code.

Backlog: SF-005, SF-016, SF-017 done. Added SF-019, SF-025, SF-026, SF-027. Updated SF-004, SF-008, SF-009, SF-010, SF-011.

Commit details

```
Reference generator projects directly from the WPF app

The WPF client used to log in, download SharpFactoryDeps (ILMerged,
LZMA-compressed) from the server and load it in memory. Replace that
with direct project references to SCF.CodeGenerator, SCF.Db,
SCF.Models and SCF.Utils, and delete the SharpFactoryDeps intermediary
and PackagedBinaries.

- Remove SCFEntryPoint, LoaderWindow, LoginPopupControl and the
  Support section; Program opens MainWindow directly
- Drop the facade/compression references from SharpFactory.csproj
- Point XAML namespaces at the SCF.Models assembly
- Use the Microsoft.VisualStudio.Interop NuGet package in SCF.Utils
  instead of machine-specific Program Files paths
- Normalize C# files to CRLF per .editorconfig and fix IDE0350 so
  the build passes the .NET 10 SDK code-style checks

Bump version to 1.0.8.0.
```

---

## 1.0.7.9 — 2026-11-05

**Remove the VersionGenerator and Zipper build tools**

Changes
- Deleted `BuildTools/VersionGenerator` and `BuildTools/Zipper`, and removed both from `SCF.sln`. `dotnet sln` also dropped the now-empty `BuildTools` and `Test` solution folders and saved the file with CRLF line endings.
- `WPF/SharpFactory/SharpFactory.csproj`: removed the targets that only served the LZMA embed pipeline:
  - `ZipDependencies` (ran Zipper on the client DLLs)
  - `EmbedDependencies` (embedded the `.lzma` outputs and `SCF.Compression.dll`)
  - `Cleanup` (deleted the reference DLLs from the output because they were embedded, then copied to a local publish folder)
  - the `GetFirstItem` inline task they used
  - the Release pre-build event that ran VersionGenerator on `Versionable.cs`
- `DependencyContainers/SharpFactoryDeps/SharpFactoryDeps.csproj`: removed the Zipper call and the copy of the `.lzma` file. The ILMerge step is still there (SF-016).
- `WPF/SharpFactory/Versionable.cs` now reads 1.0.7.9, kept in sync with `VERSION`.
- Added `RELEASE_NOTES.md`; moved the version history out of `BACKLOG.md`.

Verification
- `SCF.sln`, `SharpFactory.csproj` and `SharpFactoryDeps.csproj` load cleanly in MSBuild.
- `dotnet build` of the WPF app still fails, for reasons that predate this change:
  - `SCF.Compression` fails the .NET 10 SDK code-style checks (SF-009).
  - With code-style checks off, the XAML can't find `Category` / `DbObjectCategory`, because those come from the downloaded `SharpFactoryDeps.dll`, which isn't in the repo (SF-005).

Backlog: SF-015 done. Added SF-008, SF-009, SF-016.

Commit details

```
Remove VersionGenerator and Zipper build tools

Drop BuildTools/VersionGenerator and BuildTools/Zipper and remove them
from SCF.sln. Strip the build steps that depended on them: the LZMA
zip/embed/cleanup targets and the VersionGenerator pre-build event in
SharpFactory.csproj, and the Zipper/.lzma copy steps in
SharpFactoryDeps.csproj.

Bump version to 1.0.7.9 and start RELEASE_NOTES.md.
```

---

## 1.0.7.8 — 2026-11-05

**Baseline**

- Starting version, taken from the existing `WPF/SharpFactory/Versionable.cs`.
- Added `BACKLOG.md` and `VERSION`. No code changes.
