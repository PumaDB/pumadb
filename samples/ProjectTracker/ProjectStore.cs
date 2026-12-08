internal sealed class ProjectStore(Database connection)
{
    public void MigrateAndSeed()
    {
        using var transaction = SampleTransaction.Begin(connection);
        Sql.Execute(connection, """
            CREATE TABLE IF NOT EXISTS Projects(Id INTEGER PRIMARY KEY,Name TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS Tasks (
                Id INTEGER PRIMARY KEY,
                ProjectId INTEGER REFERENCES Projects(Id),
                ParentId INTEGER REFERENCES Tasks(Id),
                Title TEXT NOT NULL,
                State TEXT CHECK(State IN ('open','done'))
            );
            CREATE TABLE IF NOT EXISTS Labels(Id INTEGER PRIMARY KEY,Name TEXT UNIQUE);
            CREATE TABLE IF NOT EXISTS TaskLabels (
                TaskId INTEGER REFERENCES Tasks(Id),
                LabelId INTEGER REFERENCES Labels(Id),
                PRIMARY KEY(TaskId,LabelId)
            ) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS Comments (
                Id INTEGER PRIMARY KEY,
                TaskId INTEGER REFERENCES Tasks(Id),
                Body TEXT
            );
            CREATE TABLE IF NOT EXISTS Activity (
                Id INTEGER PRIMARY KEY,
                TaskId INTEGER REFERENCES Tasks(Id),
                Kind TEXT,
                OccurredUtc TEXT,
                UNIQUE(TaskId,Kind)
            );
            CREATE VIRTUAL TABLE IF NOT EXISTS TaskSearch USING fts5(Title);
            CREATE TRIGGER IF NOT EXISTS TaskInsert AFTER INSERT ON Tasks
            BEGIN
                INSERT INTO TaskSearch(rowid,Title) VALUES(new.Id,new.Title);
            END;
            CREATE TRIGGER IF NOT EXISTS TaskTitleUpdate AFTER UPDATE OF Title ON Tasks BEGIN
                DELETE FROM TaskSearch WHERE rowid=old.Id;
                INSERT INTO TaskSearch(rowid,Title) VALUES(new.Id,new.Title);
            END;
            INSERT OR IGNORE INTO Projects VALUES(1,'Release');
            INSERT OR IGNORE INTO Tasks VALUES
                (1,1,NULL,'Release','open'),
                (2,1,1,'Write guide','open'),
                (3,1,1,'Test release','open');
            INSERT OR IGNORE INTO Labels VALUES(1,'documentation');
            INSERT OR IGNORE INTO TaskLabels VALUES(2,1);
            INSERT OR IGNORE INTO Comments VALUES(1,2,'Include runnable examples');
            PRAGMA user_version=1;
            """, transaction);
        transaction.Commit();
    }

    public void Complete(long id)
    {
        using var transaction = SampleTransaction.Begin(connection);
        long children = (long)Sql.Scalar(
            connection,
            "SELECT count(*) FROM Tasks WHERE ParentId=$id AND State!='done'",
            transaction,
            ("$id", id))!;
        if (children != 0)
        {
            throw new InvalidOperationException("Complete child tasks before their parent.");
        }

        // Updating only open tasks makes repeated completion avoid duplicate activity entries.
        int changed = Sql.Execute(
            connection,
            "UPDATE Tasks SET State='done' WHERE Id=$id AND State='open'",
            transaction,
            ("$id", id));
        if (changed != 0)
        {
            Sql.Execute(
                connection,
                "INSERT INTO Activity(TaskId,Kind,OccurredUtc) VALUES($id,'completed','2026-01-02T12:00:00Z')",
                transaction,
                ("$id", id));
        }

        transaction.Commit();
    }

    public object?[][] Tasks() => Sql.Rows(connection, """
        WITH RECURSIVE tree(Id,Depth) AS (
            SELECT Id,0 FROM Tasks WHERE ParentId IS NULL
            UNION ALL SELECT t.Id,p.Depth+1 FROM Tasks t JOIN tree p ON t.ParentId=p.Id WHERE p.Depth<32)
        SELECT t.Id,t.Title,t.ParentId,t.State FROM tree h JOIN Tasks t ON t.Id=h.Id ORDER BY t.Id
        """);

    public object?[][] Search(string query) => Sql.Rows(connection,
        "SELECT rowid FROM TaskSearch WHERE TaskSearch MATCH $query ORDER BY rowid", null, ("$query", query));

    public object?[][] Progress() => Sql.Rows(connection, """
        WITH counts AS (SELECT ProjectId,
            sum(CASE WHEN State='done' THEN 1 ELSE 0 END) OVER(PARTITION BY ProjectId) AS Done,
            count(*) OVER(PARTITION BY ProjectId) AS Total FROM Tasks)
        SELECT DISTINCT p.Name,c.Done,c.Total FROM counts c JOIN Projects p ON p.Id=c.ProjectId ORDER BY p.Id
        """);
}
