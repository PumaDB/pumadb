using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var connection = data.Open();
    Sql.Execute(connection, """
        CREATE TABLE IF NOT EXISTS Places (
            Id INTEGER PRIMARY KEY,
            Name TEXT,
            X REAL,
            Y REAL
        );
        CREATE VIRTUAL TABLE IF NOT EXISTS Bounds USING rtree (
            Id,
            MinX,
            MaxX,
            MinY,
            MaxY
        );
        DELETE FROM Bounds; DELETE FROM Places;
        INSERT INTO Places VALUES(1,'Origin',0,0),(2,'Boundary',3,4),(3,'Outside',10,10);
        INSERT INTO Bounds SELECT Id,X,X,Y,Y FROM Places;
        UPDATE Places SET X=20,Y=20 WHERE Id=3;
        UPDATE Bounds SET MinX=20,MaxX=20,MinY=20,MaxY=20 WHERE Id=3;
        INSERT INTO Bounds VALUES(4,100,100,100,100); DELETE FROM Bounds WHERE Id=4;
        """);
    object?[][] viewport = Sql.Rows(connection, """
        SELECT p.Name FROM Bounds b JOIN Places p ON p.Id=b.Id
        WHERE b.MinX<=5 AND b.MaxX>=-5 AND b.MinY<=5 AND b.MaxY>=-5 ORDER BY p.Id
        """);

    // RTree gives candidates; exact Euclidean distance uses the original coordinates.
    object?[][] circle = Sql.Rows(connection, """
        SELECT p.Name FROM Bounds b JOIN Places p ON p.Id=b.Id
        WHERE b.MinX<=5 AND b.MaxX>=-5 AND b.MinY<=5 AND b.MaxY>=-5
          AND p.X*p.X+p.Y*p.Y<=25 ORDER BY p.Id
        """);

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        viewport,
        circle,
        integrity = Sql.Scalar(connection, "SELECT rtreecheck('Bounds')")
    }));
});
