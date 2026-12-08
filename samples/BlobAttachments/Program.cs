using System.Security.Cryptography;
using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    bool readOnlyRejected, rangeRejected;
    using (var database = data.Open())
    {
        database.Execute("""
            CREATE TABLE IF NOT EXISTS Attachments(Id INTEGER PRIMARY KEY,Name TEXT,Payload BLOB);
            DELETE FROM Attachments
            """);
        byte[] bytes = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        Sql.Execute(
            database,
            "INSERT INTO Attachments VALUES(1,'generated.bin',$bytes),(2,'incremental.bin',zeroblob(256))",
            null,
            ("$bytes", bytes));

        // Patch the fixed-size zeroblob in place, then close its handle before COMMIT.
        using (var transaction = SampleTransaction.Begin(database))
        {
            using (var blob = database.OpenBlob("Attachments", "Payload", 2, writable: true))
            {
                blob.Write(0, bytes);
                blob.Write(10, new byte[] { 99, 98, 97 });
            }

            transaction.Commit();
        }

        using (var blob = database.OpenBlob("Attachments", "Payload", 2))
        {
            readOnlyRejected = blob.TryWrite(0, new byte[] { 1 }) == ResultCode.ReadOnly;
        }

        using (var blob = database.OpenBlob("Attachments", "Payload", 2, writable: true))
        {
            rangeRejected = blob.TryWrite(blob.Length, new byte[] { 1 }) == ResultCode.Error;
        }

        using (var transaction = SampleTransaction.Begin(database))
        {
            using (var blob = database.OpenBlob("Attachments", "Payload", 2, writable: true))
            {
                blob.Write(0, new byte[] { 44 });
            }

            transaction.Rollback();
        }
    }

    using var reopened = data.Open();
    using var reader = reopened.OpenBlob("Attachments", "Payload", 2);
    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    byte[] buffer = new byte[64];
    for (int offset = 0; offset < reader.Length; offset += buffer.Length)
    {
        int count = Math.Min(buffer.Length, reader.Length - offset);
        reader.Read(offset, buffer.AsSpan(0, count));
        hash.AppendData(buffer, 0, count);
    }

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        hash = Convert.ToHexString(hash.GetHashAndReset()),
        readOnlyRejected,
        rangeRejected
    }));
});
