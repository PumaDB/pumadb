using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var connection = data.Open();
    long version = (long)Sql.Scalar(connection, "PRAGMA user_version")!;

    // Schema changes and user_version commit together, so a failed migration can be retried.
    if (version < 1)
    {
        using var migration = SampleTransaction.Begin(connection);
        Sql.Execute(connection, """
            CREATE TABLE Categories(Code TEXT PRIMARY KEY, Name TEXT NOT NULL) WITHOUT ROWID;
            CREATE TABLE Products (
                Id INTEGER PRIMARY KEY,
                Code TEXT NOT NULL UNIQUE,
                Category TEXT NOT NULL REFERENCES Categories(Code),
                Price INTEGER NOT NULL CHECK(Price>=0)
            ) STRICT;
            INSERT INTO Categories VALUES('tools','Tools');
            INSERT INTO Products VALUES(1,'hammer','tools',1250);
            PRAGMA user_version=1;
            """, migration);
        migration.Commit();
    }

    if ((long)Sql.Scalar(connection, "PRAGMA user_version")! < 2)
    {
        using var migration = SampleTransaction.Begin(connection);
        Sql.Execute(connection, """
            ALTER TABLE Products ADD COLUMN PriceWithTax INTEGER GENERATED ALWAYS AS (Price*110/100) VIRTUAL;
            CREATE INDEX ProductsCategory ON Products(Category);
            CREATE INDEX ProductsPrice ON Products(Price) WHERE Price>0;
            CREATE INDEX ProductsCode ON Products(lower(Code));
            CREATE VIEW ProductPrices AS SELECT Code,Price,PriceWithTax FROM Products;
            PRAGMA user_version=2;
            """, migration);
        migration.Commit();
    }

    bool migrationRolledBack = false;
    using (var migration = SampleTransaction.Begin(connection))
    {
        try
        {
            Sql.Execute(
                connection,
                "ALTER TABLE Products ADD COLUMN Discarded TEXT; UPDATE Products SET Price=-1",
                migration);
            migration.Commit();
        }
        catch (EngineException error) when (Sql.IsPrimary(error, ResultCode.Constraint))
        {
            migration.Rollback();
            migrationRolledBack = true;
        }
    }

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        version = Sql.Scalar(connection, "PRAGMA user_version"),
        migrationRolledBack,
        prices = Sql.Rows(connection, "SELECT * FROM ProductPrices ORDER BY Code"),
        columns = Sql.Scalar(connection, "SELECT count(*) FROM pragma_table_xinfo('Products')")
    }));
});
