using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Examples;

// Compiled and executed by ApiExamplesTests; no native SQLite dependency.
public static class ApiExamples
{
    public static long StringQuery()
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE TABLE scores(value INTEGER); INSERT INTO scores VALUES(7),(11)");
        return db.Query("SELECT sum(value) FROM scores")[0][0].ToInteger();
    }

    public static string Utf8AndCallbacks()
    {
        using var db=Database.Open(":memory:");
        using var registration=db.RegisterScalar("decorate",1,(context,args)=>
        {
            using var builder=new SqlTextBuilder();
            builder.Append("[");builder.Append(args[0].GetText());builder.Append("]");
            context.SetString(builder,StringResultMode.Finish);
        },FunctionFlags.Deterministic);
        var prepared=db.Prepare("SELECT decorate(?1) AS label; SELECT 2"u8);
        if(prepared.Code!=ResultCode.Ok)throw new EngineException(prepared.Code,db.LastError?.Message??"Prepare failed");
        using var statement=prepared.Statement!;
        Require(statement.BindText(1,"café"u8),ResultCode.Ok);
        Require(statement.Step(),ResultCode.Row);
        // Borrowed UTF-8 spans must be consumed before Step/Reset/Dispose.
        SqlValue owned=statement.CopyValue(0);
        Require(statement.Step(),ResultCode.Done);
        Require(statement.Reset(),ResultCode.Ok);
        return owned.GetText();
    }

    private static void Require(ResultCode actual,ResultCode expected)
    {if(actual!=expected)throw new EngineException(actual,$"Expected {expected}");}
}
