/* The SQLite version of Tests/SF.Tests/Fixtures/Coverage.sql, for the SQLite reader's parity test.
   Ordinary (non-STRICT) tables. Coverage.sqlite.sql and Coverage.strict.sql hold the same tables; Coverage.strict.sql makes every table STRICT.
   Run once in a fresh in-memory or empty database. Structure only.

   Every difference from Coverage.sql (the parity test relies on this list):
   - No schema: SQLite has no schemas, so Coverage.X becomes X; Coverage.[Order Line] becomes "Order Line".
   - Coverage.Coverage is left out (backlog SF-083: the SQL Server model leaves it out too), so 14 tables, not 15.
   - Procedures, functions and sequences are left out: SQLite has none (GetEmployees, GetShipments, CountShipments, TouchEmployee, UsesTempTable,
     ShipmentCount, FullName, ShipmentsFrom, EmployeesUnder, InvoiceNumber, TicketNumber).
   - Identity columns are INTEGER PRIMARY KEY (SQLite's auto-number), so their type changes from int/bigint to INTEGER:
     AllTypes.Id (int), Store.Id (int), Employee.Id (int), Person.Id (int), Passport.Id (int), Warehouse.Id (int), Shipment.Id (bigint), "Order Line".Id (int).
     The primary key is declared on the column, not as a named constraint; the names PK_AllTypes, PK_Store, PK_Employee, PK_Person, PK_Passport,
     PK_Warehouse, PK_Shipment and PK_Order Line are not kept.
   - Other primary keys, unique constraints and foreign keys keep their columns and column order but not their names (SQLite does not keep constraint names):
     PK_LongDefault, PK_Region, PK_PersonDetail, PK_Status, PK_Categories, UK_Region_Name, UK_Passport_Person, FK_Store_Region, FK_Employee_Manager,
     FK_PersonDetail_Person, FK_Passport_Person, FK_Shipment_FromWarehouse, FK_Shipment_ToWarehouse. UK_Passport_Person is a table UNIQUE (PersonId), no longer a column constraint.
   - Default constraint names (DF_*) are not kept.
   - Lengths dropped, because SQLite type names accept only numbers in parentheses: AllTypes.NVarCharMaxCol nvarchar(max) -> nvarchar;
     AllTypes.VarBinaryMaxCol varbinary(max) -> varbinary; AllTypes.VarCharMaxCol varchar(max) -> varchar;
     LongDefault.Blob varbinary(max) -> varbinary; PersonDetail.Notes nvarchar(max) -> nvarchar.
   - AllTypes.XmlCol xml, GeographyCol geography, GeometryCol geometry, HierarchyIdCol hierarchyid, SqlVariantCol sql_variant, SysNameCol sysname and
     RowVersionCol rowversion keep their type names (SQLite stores them with the affinity its type-name rules give them).
   - Types the reader takes in SQLite's own meaning, so they differ from the SQL Server model: AllTypes.RealCol real (SQLite REAL is
     8 bytes, so float/double; SQL Server real is 4 bytes) and AllTypes.TextCol text (SQLite TEXT is nvarchar(max); SQL Server text has size 2147483647).
   - AllTypes.RowVersionCol rowversion: the reader gives it SQL Server's type (timestamp, byte[], computed), but SQLite never fills it.
   - AllTypes.SqlVariantCol has no size (the SQL Server model has 0).
   - Views: SQLite reports every view column nullable (the SQL Server model has EmployeeDirectory.Id, Name and StoreRegions.Id, Name,
     RegionName, CountryCode not nullable), and the view Id columns come from INTEGER PRIMARY KEY columns, so they are bigint (int in SQL Server).
   - Defaults rewritten as SQLite literals: AllTypes.BitCol DEFAULT (0) -> DEFAULT 0; AllTypes.DecimalCol DEFAULT (1.5) -> DEFAULT 1.5;
     AllTypes.NVarCharCol DEFAULT (N'default text') -> DEFAULT 'default text' (the N prefix does not exist in SQLite).
   - Defaults rewritten as CURRENT_TIMESTAMP: AllTypes.DateTimeCol DEFAULT (GETDATE()); AuditLog.LoggedAt DEFAULT (SYSUTCDATETIME()).
     CURRENT_TIMESTAMP is UTC text 'YYYY-MM-DD HH:MM:SS'; GETDATE() is local time in SQL Server.
   - Default dropped (no clean SQLite equivalent): AllTypes.GuidCol DEFAULT (NEWID()). The column stays NOT NULL with no default.
   - LongDefault.Blob DEFAULT (0xAB...) (4200 hex digits) is written as the blob literal X'AB...' with the same digits (0x prefix is not SQLite syntax).
   - Computed columns become generated columns, and gain a declared type because SQL Server derives the type and SQLite needs it written:
     AllTypes.ComputedCol AS (DecimalCol * 2) -> decimal(18,4) GENERATED ALWAYS AS (DecimalCol * 2) VIRTUAL (not PERSISTED, so VIRTUAL);
     AllTypes.PersistedComputedCol AS (CONVERT(nvarchar(20), Id)) PERSISTED -> nvarchar(20) GENERATED ALWAYS AS (CAST(Id AS TEXT)) STORED.
   - Trigger TR_Employee_Audit (AFTER INSERT, UPDATE ON Employee) becomes two triggers, because a SQLite trigger has one event:
     TR_Employee_Audit_Insert (AFTER INSERT) and TR_Employee_Audit_Update (AFTER UPDATE). Each runs FOR EACH ROW and inserts
     'Employee changed: ' || NEW.Id into AuditLog.Message (CONCAT(N'...', i.Id) and the inserted table do not exist in SQLite).
   - Views EmployeeDirectory (Id, Name, ManagerName) and StoreRegions (Id, Name, RegionName, CountryCode) have the same names, columns and query,
     only without the Coverage. prefix.
   - Table order is parents before children (SQLite allows forward references anyway).
   - GO batch separators and CREATE SCHEMA are removed. */

/* every SQL Server column type, identity, defaults, rowversion, computed columns */
CREATE TABLE AllTypes (
    Id INTEGER PRIMARY KEY NOT NULL,
    BigIntCol bigint NOT NULL,
    BigIntNull bigint NULL,
    BinaryCol binary(16) NULL,
    BitCol bit NOT NULL DEFAULT 0,
    CharCol char(10) NULL,
    DateCol date NULL,
    DateTimeCol datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
    DateTime2Col datetime2(7) NULL,
    DateTimeOffsetCol datetimeoffset(7) NULL,
    DecimalCol decimal(18,4) NOT NULL DEFAULT 1.5,
    FloatCol float NULL,
    HierarchyIdCol hierarchyid NULL,
    ImageCol image NULL,
    IntNull int NULL,
    MoneyCol money NULL,
    NCharCol nchar(10) NULL,
    NTextCol ntext NULL,
    NumericCol numeric(10,2) NULL,
    NVarCharCol nvarchar(50) NOT NULL DEFAULT 'default text',
    NVarCharMaxCol nvarchar NULL,
    RealCol real NULL,
    SmallDateTimeCol smalldatetime NULL,
    SmallIntCol smallint NULL,
    SmallMoneyCol smallmoney NULL,
    SqlVariantCol sql_variant NULL,
    SysNameCol sysname NULL,
    TextCol text NULL,
    TimeCol time(7) NULL,
    TinyIntCol tinyint NULL,
    GuidCol uniqueidentifier NOT NULL,
    VarBinaryCol varbinary(50) NULL,
    VarBinaryMaxCol varbinary NULL,
    VarCharCol varchar(50) NULL,
    VarCharMaxCol varchar NULL,
    XmlCol xml NULL,
    GeographyCol geography NULL,
    GeometryCol geometry NULL,
    RowVersionCol rowversion NOT NULL,
    ComputedCol decimal(18,4) GENERATED ALWAYS AS (DecimalCol * 2) VIRTUAL,
    PersistedComputedCol nvarchar(20) GENERATED ALWAYS AS (CAST(Id AS TEXT)) STORED
);

/* a varbinary default longer than 4000 characters (the reader re-reads it from sys.columns) */
CREATE TABLE LongDefault (
    Id int NOT NULL,
    Blob varbinary NOT NULL DEFAULT X'ABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABAB',
    PRIMARY KEY (Id)
);

/* composite primary key, composite unique key, two-column foreign key */
CREATE TABLE Region (
    CountryCode char(2) NOT NULL,
    RegionCode varchar(10) NOT NULL,
    Name nvarchar(100) NOT NULL,
    PRIMARY KEY (CountryCode, RegionCode),
    UNIQUE (CountryCode, Name)
);
CREATE TABLE Store (
    Id INTEGER PRIMARY KEY NOT NULL,
    CountryCode char(2) NOT NULL,
    RegionCode varchar(10) NOT NULL,
    Name nvarchar(100) NOT NULL,
    FOREIGN KEY (CountryCode, RegionCode) REFERENCES Region (CountryCode, RegionCode)
);

/* self-referencing foreign key */
CREATE TABLE Employee (
    Id INTEGER PRIMARY KEY NOT NULL,
    ManagerId int NULL,
    Name nvarchar(100) NOT NULL,
    FOREIGN KEY (ManagerId) REFERENCES Employee (Id)
);

/* one-to-one: through the child's primary key, and through a unique key */
CREATE TABLE Person (
    Id INTEGER PRIMARY KEY NOT NULL,
    Name nvarchar(100) NOT NULL
);
CREATE TABLE PersonDetail (
    PersonId int NOT NULL,
    Notes nvarchar NULL,
    PRIMARY KEY (PersonId),
    FOREIGN KEY (PersonId) REFERENCES Person (Id)
);
CREATE TABLE Passport (
    Id INTEGER PRIMARY KEY NOT NULL,
    PersonId int NOT NULL,
    Number varchar(20) NOT NULL,
    UNIQUE (PersonId),
    FOREIGN KEY (PersonId) REFERENCES Person (Id)
);

/* two foreign keys to the same table */
CREATE TABLE Warehouse (
    Id INTEGER PRIMARY KEY NOT NULL,
    Name nvarchar(100) NOT NULL
);
CREATE TABLE Shipment (
    Id INTEGER PRIMARY KEY NOT NULL,
    FromWarehouseId int NOT NULL,
    ToWarehouseId int NOT NULL,
    ShippedOn datetime2(7) NULL,
    FOREIGN KEY (FromWarehouseId) REFERENCES Warehouse (Id),
    FOREIGN KEY (ToWarehouseId) REFERENCES Warehouse (Id)
);

/* names that need cleaning */
CREATE TABLE "Order Line" (
    Id INTEGER PRIMARY KEY NOT NULL,
    "2ndValue" int NULL,
    Unit_Price money NULL,
    Item_No nvarchar(20) NULL,
    Size_cm decimal(9,2) NULL,
    _Underscore int NULL,
    Weight_Kg decimal(9,3) NULL
);

/* a column named like its table, a plural table name (Coverage.Coverage, a table named like its schema, is left out) */
CREATE TABLE Status (
    Id int NOT NULL,
    Status nvarchar(20) NOT NULL,
    PRIMARY KEY (Id)
);
CREATE TABLE Categories (
    Id int NOT NULL,
    Name nvarchar(50) NOT NULL,
    PRIMARY KEY (Id)
);

/* a table without a primary key */
CREATE TABLE AuditLog (
    LoggedAt datetime2(7) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    Message nvarchar(400) NOT NULL
);

/* triggers (SQL Server's one AFTER INSERT, UPDATE trigger is two here) */
CREATE TRIGGER TR_Employee_Audit_Insert AFTER INSERT ON Employee
FOR EACH ROW
BEGIN
    INSERT INTO AuditLog (Message) VALUES ('Employee changed: ' || NEW.Id);
END;
CREATE TRIGGER TR_Employee_Audit_Update AFTER UPDATE ON Employee
FOR EACH ROW
BEGIN
    INSERT INTO AuditLog (Message) VALUES ('Employee changed: ' || NEW.Id);
END;

/* views */
CREATE VIEW EmployeeDirectory AS
    SELECT e.Id, e.Name, m.Name AS ManagerName
    FROM Employee e LEFT JOIN Employee m ON m.Id = e.ManagerId;
CREATE VIEW StoreRegions AS
    SELECT s.Id, s.Name, r.Name AS RegionName, r.CountryCode
    FROM Store s JOIN Region r ON r.CountryCode = s.CountryCode AND r.RegionCode = s.RegionCode;
