internal static class Schema
{
    public static void Migrate(Database connection)
    {
        long version = (long)Sql.Scalar(connection, "PRAGMA user_version")!;
        if (version > 2)
        {
            throw new InvalidOperationException("Database version is newer than this sample.");
        }

        // Keep each schema migration and its version update in the same transaction.
        if (version == 0)
        {
            using var migration = SampleTransaction.Begin(connection);
            Sql.Execute(connection, """
                CREATE TABLE Customers(Id INTEGER PRIMARY KEY,Name TEXT NOT NULL);
                CREATE TABLE Products (
                    Id INTEGER PRIMARY KEY,
                    Sku TEXT NOT NULL UNIQUE,
                    Name TEXT NOT NULL,
                    PriceMinor INTEGER NOT NULL CHECK(PriceMinor>=0)
                );
                CREATE TABLE Warehouses(Id INTEGER PRIMARY KEY,Name TEXT NOT NULL);
                CREATE TABLE Stock (
                    WarehouseId INTEGER REFERENCES Warehouses(Id),
                    ProductId INTEGER REFERENCES Products(Id),
                    OnHand INTEGER NOT NULL CHECK(OnHand>=0),
                    Reserved INTEGER NOT NULL CHECK(Reserved>=0 AND Reserved<=OnHand),
                    PRIMARY KEY(WarehouseId,ProductId)
                ) WITHOUT ROWID;
                CREATE TABLE Orders (
                    Id INTEGER PRIMARY KEY,
                    CustomerId INTEGER NOT NULL REFERENCES Customers(Id),
                    State TEXT NOT NULL CHECK(State IN ('reserved','shipped','paid','cancelled')),
                    TotalMinor INTEGER NOT NULL CHECK(TotalMinor>=0),
                    Version INTEGER NOT NULL,
                    CreatedUtc TEXT NOT NULL
                );
                CREATE TABLE OrderLines (
                    OrderId INTEGER REFERENCES Orders(Id),
                    ProductId INTEGER REFERENCES Products(Id),
                    Quantity INTEGER NOT NULL CHECK(Quantity>0),
                    UnitPriceMinor INTEGER NOT NULL CHECK(UnitPriceMinor>=0),
                    PRIMARY KEY(OrderId,ProductId)
                ) WITHOUT ROWID;
                CREATE TABLE Reservations (
                    OrderId INTEGER REFERENCES Orders(Id),
                    WarehouseId INTEGER REFERENCES Warehouses(Id),
                    ProductId INTEGER REFERENCES Products(Id),
                    Quantity INTEGER NOT NULL CHECK(Quantity>0),
                    PRIMARY KEY(OrderId,WarehouseId,ProductId)
                ) WITHOUT ROWID;
                CREATE TABLE StockMovements (
                    Id INTEGER PRIMARY KEY,
                    WarehouseId INTEGER REFERENCES Warehouses(Id),
                    ProductId INTEGER REFERENCES Products(Id),
                    OrderId INTEGER REFERENCES Orders(Id),
                    Delta INTEGER NOT NULL,
                    OccurredUtc TEXT NOT NULL
                );
                CREATE TABLE Shipments (
                    Id INTEGER PRIMARY KEY,
                    OrderId INTEGER NOT NULL UNIQUE REFERENCES Orders(Id),
                    ShippedUtc TEXT NOT NULL
                );
                CREATE TABLE Invoices (
                    Id INTEGER PRIMARY KEY,
                    OrderId INTEGER NOT NULL UNIQUE REFERENCES Orders(Id),
                    TotalMinor INTEGER NOT NULL CHECK(TotalMinor>=0)
                );
                CREATE TABLE Payments (
                    Id INTEGER PRIMARY KEY,
                    InvoiceId INTEGER NOT NULL REFERENCES Invoices(Id),
                    AmountMinor INTEGER NOT NULL CHECK(AmountMinor>0)
                );
                CREATE TABLE Requests (
                    Key TEXT PRIMARY KEY,
                    Kind TEXT NOT NULL,
                    Payload TEXT NOT NULL,
                    EntityId INTEGER NOT NULL REFERENCES Orders(Id)
                ) WITHOUT ROWID;
                CREATE TABLE Audit (
                    Id INTEGER PRIMARY KEY,
                    OrderId INTEGER NOT NULL REFERENCES Orders(Id),
                    Kind TEXT NOT NULL,
                    OccurredUtc TEXT NOT NULL
                );
                CREATE TABLE Outbox (
                    Id INTEGER PRIMARY KEY,
                    OrderId INTEGER NOT NULL REFERENCES Orders(Id),
                    Kind TEXT NOT NULL,
                    Body TEXT NOT NULL CHECK(json_valid(Body)),
                    Delivered INTEGER NOT NULL DEFAULT 0 CHECK(Delivered IN (0,1))
                );
                CREATE TABLE Inbox(EventId INTEGER PRIMARY KEY,Kind TEXT NOT NULL);
                CREATE INDEX OrdersCustomer ON Orders(CustomerId,Id);
                CREATE INDEX UnsentEvents ON Outbox(Id) WHERE Delivered=0;
                CREATE INDEX InvoicePayments ON Payments(InvoiceId);
                INSERT INTO Customers VALUES(1,'Acme Workshop'),(2,'Northwind Repairs');
                INSERT INTO Products VALUES(1,'HAMMER','Steel hammer',1250),(2,'SAW','Hand saw',750);
                INSERT INTO Warehouses VALUES(1,'Main warehouse');
                INSERT INTO Stock VALUES(1,1,20,0),(1,2,10,0);
                INSERT INTO StockMovements(WarehouseId,ProductId,OrderId,Delta,OccurredUtc)
                    VALUES(1,1,NULL,20,'2026-01-02T08:00:00Z'),(1,2,NULL,10,'2026-01-02T08:00:00Z');
                PRAGMA user_version=1;
                """, migration);
            migration.Commit();
        }

        if ((long)Sql.Scalar(connection, "PRAGMA user_version")! < 2)
        {
            using var migration = SampleTransaction.Begin(connection);
            Sql.Execute(
                connection,
                """
                ALTER TABLE Products ADD COLUMN ReorderLevel INTEGER NOT NULL DEFAULT 5 CHECK(ReorderLevel>=0);
                PRAGMA user_version=2
                """,
                migration);
            migration.Commit();
        }
    }
}
