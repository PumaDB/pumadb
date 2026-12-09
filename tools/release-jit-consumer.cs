using PumaDB.Api;
using PumaDB.Async;
using PumaDB.Data.Sqlite;
using PumaDB.Values;

string path = args[0];
using (var db = Database.Open(path))
{
    db.Execute("CREATE TABLE notes(id INTEGER PRIMARY KEY, body TEXT)");
    db.Query("INSERT INTO notes(body) VALUES(?1)", SqlValue.FromText("engine"));
}
using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
{
    connection.Open();
    using var command = connection.CreateCommand();
    command.CommandText = "SELECT body FROM notes WHERE id=1";
    if (!Equals(command.ExecuteScalar(), "engine")) throw new InvalidDataException("Provider could not read engine write");
    command.CommandText = "INSERT INTO notes(body) VALUES('provider')";
    if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Provider insert failed");
}
await using (var db = await AsyncDatabase.OpenAsync(path))
{
    var rows = await db.QueryAsync("SELECT body FROM notes WHERE id=2");
    if (rows[0][0].GetText() != "provider") throw new InvalidDataException("Async could not read provider write");
    await db.ExecuteAsync("INSERT INTO notes(body) VALUES('async')");
}
using (var db = Database.Open(path))
{
    var values = db.Query("SELECT body FROM notes ORDER BY id").Select(row => row[0].GetText());
    if (!values.SequenceEqual(new[] { "engine", "provider", "async" }) ||
        db.Query("PRAGMA integrity_check")[0][0].GetText() != "ok")
        throw new InvalidDataException("Unexpected contents after reopen");
}
