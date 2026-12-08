internal static class Reports
{
    public static object Read(Database connection) => new
    {
        orders = Sql.Rows(connection, "SELECT Id,State,TotalMinor,Version FROM Orders ORDER BY Id"),
        stock = Sql.Rows(
            connection,
            "SELECT ProductId,OnHand,Reserved,OnHand-Reserved FROM Stock ORDER BY ProductId"),
        outstanding = Sql.Rows(connection, """
            SELECT i.OrderId,i.TotalMinor-coalesce(sum(p.AmountMinor),0) AS Due
            FROM Invoices i LEFT JOIN Payments p ON p.InvoiceId=i.Id
            GROUP BY i.Id,i.OrderId,i.TotalMinor
            ORDER BY i.OrderId
            """),
        customers = Sql.Rows(connection, """
            SELECT c.Name,count(o.Id),coalesce(sum(CASE WHEN o.State!='cancelled' THEN o.TotalMinor ELSE 0 END),0)
            FROM Customers c LEFT JOIN Orders o ON o.CustomerId=c.Id GROUP BY c.Id,c.Name ORDER BY c.Id
            """),
        shipments = Sql.Rows(connection, """
            SELECT OrderId,ShippedUtc,row_number() OVER(ORDER BY ShippedUtc,Id) FROM Shipments ORDER BY ShippedUtc,Id
            """),
        reorder = Sql.Rows(connection, """
            WITH available AS (SELECT ProductId,OnHand-Reserved AS Quantity FROM Stock)
            SELECT p.Sku,a.Quantity
            FROM available a JOIN Products p ON p.Id=a.ProductId
            WHERE a.Quantity<=p.ReorderLevel
            ORDER BY p.Id
            """),
        audit = Sql.Scalar(connection, "SELECT count(*) FROM Audit"),
        delivered = Sql.Scalar(connection, "SELECT count(*) FROM Inbox"),
        pending = Sql.Scalar(connection, "SELECT count(*) FROM Outbox WHERE Delivered=0"),

        // Both deltas must be zero: ledger movements and reservations reconcile with stored stock.
        invariants = Sql.Rows(connection, """
            SELECT s.ProductId,
                s.OnHand-(SELECT coalesce(sum(m.Delta),0)
                          FROM StockMovements m
                          WHERE m.ProductId=s.ProductId AND m.WarehouseId=s.WarehouseId),
                s.Reserved-(SELECT coalesce(sum(r.Quantity),0)
                            FROM Reservations r
                            WHERE r.ProductId=s.ProductId AND r.WarehouseId=s.WarehouseId)
            FROM Stock s ORDER BY s.ProductId
            """),
        foreignKeys = Sql.Rows(connection, "PRAGMA foreign_key_check"),
        version = Sql.Scalar(connection, "PRAGMA user_version")
    };
}
