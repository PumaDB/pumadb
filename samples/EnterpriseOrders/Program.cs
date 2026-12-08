using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var connection = data.Open();
    Schema.Migrate(connection);
    var service = new OrderService(connection);
    var rejected = new List<string>();
    if (data.Command is "demo" or "day")
    {
        long first = service.Reserve("order-a", 1, new OrderItem(1, 2));
        long second = service.Reserve("order-b", 2, new OrderItem(2, 1));
        long third = service.Reserve("order-c", 1, new OrderItem(1, 3));
        TryRejected(
            "insufficient",
            () => service.Reserve(
                "too-large",
                1,
                new OrderItem(1, 1),
                new OrderItem(
                    2,
                    999)));
        TryRejected("duplicate-input", () => service.Reserve("order-a", 1, new OrderItem(1, 3)));
        TryRejected("stale-version", () => service.Ship("stale", third, 99));
        service.Ship("ship-a", first, 1);
        service.Pay("pay-a", first, 1500);
        TryRejected("overpayment", () => service.Pay("too-much", first, 10000));
        service.Cancel("cancel-b", second, 1);
        TryRejected("invalid-transition", () => service.Cancel("cancel-a", first, 2));
        if ((long)Sql.Scalar(connection, "SELECT count(*) FROM Outbox WHERE Delivered=0")! > 0)
        {
            try
            {
                Outbox.Deliver(connection, simulateFailure: true);
            }
            catch (BusinessRuleException)
            {
                Console.Error.WriteLine("Outbox delivery rolled back; retrying.");
            }
        }

        Outbox.Deliver(connection);
        Outbox.Deliver(connection); // Replaying an acknowledged batch has no effect.
    }

    if (data.Command == "reserve-day")
    {
        service.Reserve("order-a", 1, new OrderItem(1, 2));
        service.Reserve("order-b", 2, new OrderItem(2, 1));
        service.Reserve("order-c", 1, new OrderItem(1, 3));
    }

    if (data.Command == "ship-first")
    {
        service.Ship("ship-a", 1, 1);
    }

    if (data.Command == "pay-first")
    {
        service.Pay("pay-a", 1, 1500);
    }

    if (data.Command == "cancel-second")
    {
        service.Cancel("cancel-b", 2, 1);
    }

    if (data.Command == "settle")
    {
        service.Pay("pay-a-final", 1, 1000);
    }

    if (data.Command == "cancel-pending")
    {
        service.Cancel("cancel-c", 3, 1);
    }

    if (data.Command == "dispatch")
    {
        Outbox.Deliver(connection);
    }

    if (data.Command == "backup")
    {
        using var backup = data.Open(path: Path.Combine(data.Folder, "backup.db"));
        connection.BackupTo(backup);
    }

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        report = Reports.Read(connection),
        rejected
    }));

    void TryRejected(string label, Action action)
    {
        try
        {
            action();
        }
        catch (BusinessRuleException)
        {
            rejected.Add(label);
        }
    }
}, "day", "report", "backup", "migrate", "settle", "cancel-pending", "dispatch",
   "reserve-day", "ship-first", "pay-first", "cancel-second");
