using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var connection = data.Open();
    Sql.Execute(connection, """
        CREATE TABLE IF NOT EXISTS Teams(Id INTEGER PRIMARY KEY, Name TEXT);
        CREATE TABLE IF NOT EXISTS People (
            Id INTEGER PRIMARY KEY,
            Name TEXT,
            TeamId INTEGER REFERENCES Teams(Id),
            ManagerId INTEGER REFERENCES People(Id),
            Sales INTEGER
        );
        DELETE FROM People; DELETE FROM Teams;
        INSERT INTO Teams VALUES(1,'North'),(2,'South'),(3,'Empty');
        INSERT INTO People VALUES(1,'Ada',1,NULL,100),(2,'Ben',1,1,60),(3,'Cy',2,1,40),(4,'Dee',2,3,20);
        """);

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        totals = Sql.Rows(connection, """
            SELECT t.Name,coalesce(sum(p.Sales),0) FROM Teams t LEFT JOIN People p ON p.TeamId=t.Id
            GROUP BY t.Id,t.Name HAVING coalesce(sum(p.Sales),0)>=0 ORDER BY t.Id
            """),
        ranks = Sql.Rows(connection, """
            SELECT Name,row_number() OVER(PARTITION BY TeamId ORDER BY Sales DESC,Id),
                sum(Sales) OVER(PARTITION BY TeamId) FROM People ORDER BY Id
            """),

        // Bound recursion even if application data contains an unexpected cycle.
        hierarchy = Sql.Rows(connection, """
            WITH RECURSIVE tree(Id,Depth) AS (
                SELECT Id,0 FROM People WHERE ManagerId IS NULL
                UNION ALL SELECT p.Id,t.Depth+1 FROM People p JOIN tree t ON p.ManagerId=t.Id WHERE t.Depth<8)
            SELECT p.Name,t.Depth FROM tree t JOIN People p ON p.Id=t.Id ORDER BY t.Depth,p.Id
            """),
        aboveAverage = Sql.Rows(
            connection,
            "SELECT Name FROM People WHERE Sales>(SELECT avg(Sales) FROM People) ORDER BY Id"),
        unionNames = Sql.Rows(
            connection,
            "SELECT Name FROM People WHERE TeamId=1 UNION SELECT Name FROM People WHERE Sales>50 ORDER BY Name"),
        page = Sql.Rows(
            connection,
            "WITH ordered AS (SELECT Id,Name FROM People) SELECT Name FROM ordered ORDER BY Id LIMIT 2 OFFSET 2")
    }));
});
