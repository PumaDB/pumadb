using System.Text.Json;

return SampleDirectory.Run(args, _ =>
{
    using var database = Database.Open(":memory:");
    database.RegisterModule("sample_series", new SeriesModule()); // connection owns this registration

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        rows = Sql.Rows(database, "SELECT value FROM sample_series(3,7) ORDER BY value"),
        joined = Sql.Rows(
            database,
            """
            WITH ranges(start) AS (VALUES(1),(4))
            SELECT r.start,s.value
            FROM ranges r JOIN sample_series(r.start,r.start+1) s
            ORDER BY r.start,s.value
            """)
    }));
});

sealed class SeriesModule : VirtualTableModule
{
    public override bool EponymousOnly => true;

    public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments) =>
        new SeriesTable();
}

sealed class SeriesTable : VirtualTable
{
    public override string Declaration => "CREATE TABLE x(value INTEGER,start INTEGER HIDDEN,stop INTEGER HIDDEN)";

    public override void BestIndex(VirtualIndexInfo info)
    {
        // ArgumentIndex is 1-based and must match the argument order consumed by Filter.
        int argument = 0;
        foreach (int column in new[] { 1, 2 })
        {
            var constraint = info.Constraints.FirstOrDefault(c =>
                c.Column == column && c.Usable && c.Operator == VirtualConstraintOperator.Equal && !c.IsIn);
            if (constraint is null)
            {
                continue;
            }

            // Omit is safe because Filter enforces these hidden-column equalities.
            constraint.ArgumentIndex = ++argument;
            constraint.Omit = true;
            info.IndexNumber |= 1 << column;
        }

        info.EstimatedRows = 10;
        info.EstimatedCost = 10;
    }

    public override VirtualTableCursor Open() => new SeriesCursor();
}

sealed class SeriesCursor : VirtualTableCursor
{
    private long start, stop, current;
    private bool ended;

    public override void Filter(int number, string? text, IReadOnlyList<VirtualTableArgument> arguments)
    {
        int at = 0;
        start = (number & 2) != 0 ? arguments[at++].Value.ToInteger() : 0;
        stop = (number & 4) != 0 ? arguments[at].Value.ToInteger() : 10;

        // Keep this pedagogical module bounded even for arbitrary SQL arguments.
        if (stop >= start && (decimal)stop - start > 10000)
        {
            throw new EngineException(ResultCode.TooBig, "Sample series is limited to 10,001 rows.");
        }

        current = start;
        ended = start > stop;
    }

    public override bool Eof => ended;
    public override long RowId => current;

    public override SqlValue Column(int column) =>
        SqlValue.FromInteger(column == 0 ? current : column == 1 ? start : stop);

    public override void Next()
    {
        if (current == stop)
        {
            ended = true;
        }
        else
        {
            current++;
        }
    }
}
