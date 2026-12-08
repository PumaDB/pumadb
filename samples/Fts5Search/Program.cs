using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var connection = data.Open();

    // External content is not indexed automatically; triggers insert new text and delete old postings.
    Sql.Execute(connection, """
        CREATE TABLE IF NOT EXISTS Articles(Id INTEGER PRIMARY KEY, Title TEXT, Body TEXT);
        CREATE VIEW IF NOT EXISTS PublishedArticles AS SELECT Id,Title,Body FROM Articles;
        CREATE VIRTUAL TABLE IF NOT EXISTS Search USING fts5 (
            Title,
            Body,
            content='PublishedArticles',
            content_rowid='Id',
            tokenize='unicode61',
            prefix='2 3'
        );
        CREATE TRIGGER IF NOT EXISTS ArticlesInsert AFTER INSERT ON Articles BEGIN
            INSERT INTO Search(rowid,Title,Body) VALUES(new.Id,new.Title,new.Body); END;
        CREATE TRIGGER IF NOT EXISTS ArticlesDelete AFTER DELETE ON Articles BEGIN
            INSERT INTO Search(Search,rowid,Title,Body) VALUES('delete',old.Id,old.Title,old.Body); END;
        CREATE TRIGGER IF NOT EXISTS ArticlesUpdate AFTER UPDATE ON Articles BEGIN
            INSERT INTO Search(Search,rowid,Title,Body) VALUES('delete',old.Id,old.Title,old.Body);
            INSERT INTO Search(rowid,Title,Body) VALUES(new.Id,new.Title,new.Body); END;
        DELETE FROM Articles;
        INSERT INTO Articles VALUES
            (1,'Local databases','Fast café search'),
            (2,'Search guide','Local search examples'),
            (3,'Remove me','obsolete');
        UPDATE Articles SET Body='Local search tutorial' WHERE Id=2;
        DELETE FROM Articles WHERE Id=3;
        INSERT INTO Search(Search) VALUES('rebuild');
        INSERT INTO Search(Search) VALUES('integrity-check');
        """);
    object?[][] hits = Sql.Rows(connection, """
        SELECT rowid,highlight(Search,0,'[',']'),snippet(Search,1,'[',']','...',8)
        FROM Search WHERE Search MATCH $query ORDER BY bm25(Search),rowid LIMIT 10
        """, null, ("$query", "cafe"));
    bool malformed = false;
    try
    {
        Sql.Rows(connection, "SELECT rowid FROM Search WHERE Search MATCH $q", null, ("$q", "\""));
    }
    catch (EngineException)
    {
        malformed = true;
    }

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        hits,
        malformed,
        prefix = Sql.Rows(connection, "SELECT rowid FROM Search WHERE Search MATCH 'tut*' ORDER BY rowid"),
        phrase = Sql.Rows(
            connection,
            "SELECT rowid FROM Search WHERE Search MATCH '\"local search\"' ORDER BY rowid"),
        removed = Sql.Rows(connection, "SELECT rowid FROM Search WHERE Search MATCH 'obsolete' ORDER BY rowid")
    }));
});
