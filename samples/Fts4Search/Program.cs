using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var connection = data.Open();

    // External-content FTS4 needs BEFORE triggers to read the old text while it still exists.
    Sql.Execute(connection, """
        CREATE TABLE IF NOT EXISTS Notes(Id INTEGER PRIMARY KEY, Body TEXT);
        CREATE VIRTUAL TABLE IF NOT EXISTS Search USING fts4 (
            Body,
            content='Notes',
            tokenize=unicode61,
            prefix='2,3'
        );
        CREATE TRIGGER IF NOT EXISTS NotesBeforeDelete BEFORE DELETE ON Notes BEGIN
            DELETE FROM Search WHERE docid=old.Id; END;
        CREATE TRIGGER IF NOT EXISTS NotesBeforeUpdate BEFORE UPDATE ON Notes BEGIN
            DELETE FROM Search WHERE docid=old.Id; END;
        CREATE TRIGGER IF NOT EXISTS NotesInsert AFTER INSERT ON Notes BEGIN
            INSERT INTO Search(docid,Body) VALUES(new.Id,new.Body); END;
        CREATE TRIGGER IF NOT EXISTS NotesUpdate AFTER UPDATE ON Notes BEGIN
            INSERT INTO Search(docid,Body) VALUES(new.Id,new.Body); END;
        CREATE VIRTUAL TABLE IF NOT EXISTS Vocabulary USING fts4aux(Search);
        DELETE FROM Notes;
        INSERT INTO Notes VALUES(1,'café local search'),(2,'old text'),(3,'obsolete');
        UPDATE Notes SET Body='local guide' WHERE Id=2;
        DELETE FROM Notes WHERE Id=3;
        INSERT INTO Search(Search) VALUES('rebuild');
        INSERT INTO Search(Search) VALUES('optimize');
        INSERT INTO Search(Search) VALUES('integrity-check');
        """);

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        hits = Sql.Rows(
            connection,
            """
            SELECT docid,snippet(Search),offsets(Search),hex(matchinfo(Search,'pc'))
            FROM Search
            WHERE Search MATCH $q
            ORDER BY docid
            """,
            null,
            ("$q", "cafe")),
        prefix = Sql.Rows(connection, "SELECT docid FROM Search WHERE Search MATCH 'loc*' ORDER BY docid"),
        proximity = Sql.Rows(
            connection,
            "SELECT docid FROM Search WHERE Search MATCH 'local NEAR/1 search' ORDER BY docid"),
        terms = Sql.Rows(connection, "SELECT term,documents FROM Vocabulary WHERE col='*' ORDER BY term"),
        removed = Sql.Rows(connection, "SELECT docid FROM Search WHERE Search MATCH 'obsolete' ORDER BY docid")
    }));
});
