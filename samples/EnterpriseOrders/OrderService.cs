using System.Globalization;
using System.Text.Json;

internal sealed class BusinessRuleException(string message) : Exception(message);
internal sealed record OrderItem(long ProductId, long Quantity);

internal sealed class OrderService(Database connection)
{
    // Fixed fixture time keeps the demo and its expected reports reproducible.
    private const string Now = "2026-01-02T12:00:00Z";

    public long Reserve(string key, long customerId, params OrderItem[] items)
    {
        if (items.Length == 0 || items.Any(i => i.Quantity <= 0) ||
            items.Select(i => i.ProductId).Distinct().Count() != items.Length)
        {
            throw new BusinessRuleException("An order needs distinct products with positive quantities.");
        }

        string payload = JsonSerializer.Serialize(new
        {
            customerId,
            items
        });

        // One transaction owns stock reservations, request deduplication and the outbox event.
        using var transaction = SampleTransaction.Begin(connection);
        if (Replay(transaction, key, "reserve", payload) is long previous)
        {
            return previous;
        }

        long total = 0;
        var prices = new Dictionary<long, long>();
        foreach (var item in items)
        {
            long price = (long?)Sql.Scalar(connection, "SELECT PriceMinor FROM Products WHERE Id=$id", transaction,
                ("$id", item.ProductId)) ?? throw new BusinessRuleException("Unknown product.");
            prices.Add(item.ProductId, price);
            total = checked(total + checked(price * item.Quantity));
        }

        long orderId = (long)Sql.Scalar(connection, """
            INSERT INTO Orders(CustomerId,State,TotalMinor,Version,CreatedUtc)
            VALUES($customer,'reserved',$total,1,$now) RETURNING Id
            """, transaction, ("$customer", customerId), ("$total", total), ("$now", Now))!;
        foreach (var item in items)
        {
            // Check availability and reserve in one UPDATE; any failed line rolls back the whole order.
            int changed = Sql.Execute(connection, """
                UPDATE Stock SET Reserved=Reserved+$quantity
                WHERE WarehouseId=1 AND ProductId=$product AND OnHand-Reserved>=$quantity
                """, transaction, ("$quantity", item.Quantity), ("$product", item.ProductId));
            if (changed != 1)
            {
                throw new BusinessRuleException("Insufficient available stock; the entire order is rolled back.");
            }

            Sql.Execute(
                connection,
                "INSERT INTO OrderLines VALUES($order,$product,$quantity,$price)",
                transaction,
                ("$order", orderId),
                ("$product", item.ProductId),
                ("$quantity", item.Quantity),
                ("$price", prices[item.ProductId]));
            Sql.Execute(connection, "INSERT INTO Reservations VALUES($order,1,$product,$quantity)", transaction,
                ("$order", orderId), ("$product", item.ProductId), ("$quantity", item.Quantity));
        }

        Record(transaction, key, "reserve", payload, orderId, "order-reserved");
        transaction.Commit();
        return orderId;
    }

    public void Ship(string key, long orderId, long expectedVersion)
    {
        string payload = FormattableString.Invariant($"{orderId}:{expectedVersion}");
        using var transaction = SampleTransaction.Begin(connection);
        if (Replay(transaction, key, "ship", payload) is not null)
        {
            return;
        }

        Transition(transaction, orderId, expectedVersion, "reserved", "shipped");
        foreach (var row in Sql.Rows(
            connection,
            "SELECT ProductId,Quantity FROM Reservations WHERE OrderId=$id ORDER BY ProductId",
            transaction,
            ("$id", orderId)))
        {
            long product = (long)row[0]!;
            long quantity = (long)row[1]!;
            Sql.Execute(
                connection,
                """
                UPDATE Stock SET OnHand=OnHand-$quantity,Reserved=Reserved-$quantity
                WHERE WarehouseId=1 AND ProductId=$product
                """,
                transaction,
                ("$quantity", quantity),
                ("$product", product));
            Sql.Execute(
                connection,
                """
                INSERT INTO StockMovements(WarehouseId,ProductId,OrderId,Delta,OccurredUtc)
                VALUES(1,$product,$order,$delta,$now)
                """,
                transaction,
                ("$product", product),
                ("$order", orderId),
                ("$delta", -quantity),
                ("$now", Now));
        }

        Sql.Execute(connection, "DELETE FROM Reservations WHERE OrderId=$id", transaction, ("$id", orderId));
        Sql.Execute(
            connection,
            "INSERT INTO Shipments(OrderId,ShippedUtc) VALUES($id,$now)",
            transaction,
            ("$id", orderId),
            ("$now", Now));
        Sql.Execute(
            connection,
            "INSERT INTO Invoices(OrderId,TotalMinor) SELECT Id,TotalMinor FROM Orders WHERE Id=$id",
            transaction,
            ("$id", orderId));
        Record(transaction, key, "ship", payload, orderId, "order-shipped");
        transaction.Commit();
    }

    public void Cancel(string key, long orderId, long expectedVersion)
    {
        string payload = FormattableString.Invariant($"{orderId}:{expectedVersion}");
        using var transaction = SampleTransaction.Begin(connection);
        if (Replay(transaction, key, "cancel", payload) is not null)
        {
            return;
        }

        Transition(transaction, orderId, expectedVersion, "reserved", "cancelled");
        foreach (var row in Sql.Rows(
            connection,
            "SELECT ProductId,Quantity FROM Reservations WHERE OrderId=$id",
            transaction,
            ("$id", orderId)))
        {
            Sql.Execute(
                connection,
                "UPDATE Stock SET Reserved=Reserved-$quantity WHERE WarehouseId=1 AND ProductId=$product",
                transaction,
                ("$quantity", row[1]),
                ("$product", row[0]));
        }

        Sql.Execute(connection, "DELETE FROM Reservations WHERE OrderId=$id", transaction, ("$id", orderId));
        Record(transaction, key, "cancel", payload, orderId, "order-cancelled");
        transaction.Commit();
    }

    public void Pay(string key, long orderId, long amountMinor)
    {
        if (amountMinor <= 0)
        {
            throw new BusinessRuleException("A payment must be positive.");
        }

        string payload = FormattableString.Invariant($"{orderId}:{amountMinor}");
        using var transaction = SampleTransaction.Begin(connection);
        if (Replay(transaction, key, "pay", payload) is not null)
        {
            return;
        }

        object?[][] invoices = Sql.Rows(connection, """
            SELECT i.Id,i.TotalMinor-coalesce((SELECT sum(p.AmountMinor) FROM Payments p WHERE p.InvoiceId=i.Id),0)
            FROM Invoices i JOIN Orders o ON o.Id=i.OrderId WHERE i.OrderId=$order AND o.State='shipped'
            """, transaction, ("$order", orderId));
        if (invoices.Length != 1 || amountMinor > (long)invoices[0][1]!)
        {
            throw new BusinessRuleException("Payment exceeds an open invoice balance.");
        }

        Sql.Execute(
            connection,
            "INSERT INTO Payments(InvoiceId,AmountMinor) VALUES($invoice,$amount)",
            transaction,
            ("$invoice", invoices[0][0]),
            ("$amount", amountMinor));
        if (amountMinor == (long)invoices[0][1]!)
        {
            Sql.Execute(
                connection,
                "UPDATE Orders SET State='paid',Version=Version+1 WHERE Id=$order",
                transaction,
                ("$order", orderId));
        }

        Record(transaction, key, "pay", payload, orderId, "payment-recorded");
        transaction.Commit();
    }

    private void Transition(SampleTransaction transaction, long orderId, long version, string from, string to)
    {
        // The version/state predicate makes this an optimistic concurrency check.
        int changed = Sql.Execute(
            connection,
            "UPDATE Orders SET State=$to,Version=Version+1 WHERE Id=$id AND Version=$version AND State=$from",
            transaction,
            ("$to", to),
            ("$id", orderId),
            ("$version", version),
            ("$from", from));
        if (changed != 1)
        {
            throw new BusinessRuleException("The order changed or does not allow this transition.");
        }
    }

    private long? Replay(SampleTransaction transaction, string key, string kind, string payload)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new BusinessRuleException("An idempotency key is required.");
        }

        var rows = Sql.Rows(
            connection,
            "SELECT Kind,Payload,EntityId FROM Requests WHERE Key=$key",
            transaction,
            ("$key", key));
        if (rows.Length == 0)
        {
            return null;
        }

        // A replay is valid only when the key identifies exactly the same operation and input.
        if (!Equals(rows[0][0], kind) || !Equals(rows[0][1], payload))
        {
            throw new BusinessRuleException("Idempotency key was reused for different input.");
        }

        return (long)rows[0][2]!;
    }

    private void Record(
        SampleTransaction transaction,
        string key,
        string kind,
        string payload,
        long orderId,
        string eventKind)
    {
        Sql.Execute(connection, "INSERT INTO Requests VALUES($key,$kind,$payload,$id)", transaction,
            ("$key", key), ("$kind", kind), ("$payload", payload), ("$id", orderId));
        Sql.Execute(connection, "INSERT INTO Audit(OrderId,Kind,OccurredUtc) VALUES($id,$kind,$now)", transaction,
            ("$id", orderId), ("$kind", eventKind), ("$now", Now));
        Sql.Execute(connection, "INSERT INTO Outbox(OrderId,Kind,Body) VALUES($id,$kind,$body)", transaction,
            ("$id", orderId), ("$kind", eventKind), ("$body", JsonSerializer.Serialize(new
            {
                orderId,
                kind = eventKind
            })));
    }
}
