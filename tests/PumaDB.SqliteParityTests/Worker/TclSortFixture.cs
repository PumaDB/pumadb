using System.Diagnostics;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    // test1.c sorter_test_sort4_helper: stop the first statement after N
    // rows, finalize it, then check the independent LIMIT query. Keep actual
    // statements streaming; materializing the first query would miss its
    // early-finalization cleanup contract.
    private void Sort4Compare(string name, JsonElement request)
    {
        var db = _databases[name];
        int maximum = request.GetProperty("steps").GetInt32();
        if (maximum is < 1 or > 100000) throw new InvalidDataException("Unreviewed sort4 read bound");
        string firstSql = request.GetProperty("first").GetString()!;
        string secondSql = request.GetProperty("second").GetString()!;
        var values = new int[maximum];
        long observedBytes = 0, spillBytes = 0;
        bool outer = !_deadlines.ContainsKey(db);
        if (outer) { _deadlines.Add(db, Stopwatch.GetTimestamp()); InstallProgress(db); }
        try
        {
            uint firstChecksum = 0, secondChecksum = 0;
            int firstCount = Read(firstSql, maximum, true);
            int secondCount = Read(secondSql, maximum + 1, false);
            if (firstCount != secondCount || firstChecksum != secondChecksum)
                throw new EngineException(ResultCode.Error, "checksum mismatch");
            Send(new { kind = "result", code = 0, firstCount, secondCount, spillBytes });

            int Read(string sql, int limit, bool first)
            {
                var prepared = db.Prepare(sql);
                if (prepared.Code != ResultCode.Ok) throw new EngineException(prepared.Code, db.LastError?.Message ?? "sort4 prepare failed");
                using var statement = prepared.Statement ?? throw new InvalidDataException("Missing sort4 statement");
                string[] columns = Enumerable.Range(0, statement.ColumnCount).Select(statement.GetColumnName).ToArray();
                int count = 0;
                while (count < limit)
                {
                    ResultCode code = statement.Step();
                    if (code == ResultCode.Done) break;
                    if (code != ResultCode.Row) throw new EngineException(code, db.LastError?.Message ?? "sort4 step failed");
                    int a = unchecked((int)statement.GetInt64(0));
                    if (statement.GetColumnType(0) != ColumnType.Integer || first &&
                        (statement.GetColumnType(statement.ColumnCount - 1) != ColumnType.Integer ||
                         a != unchecked((int)statement.GetInt64(statement.ColumnCount - 1))))
                        throw new EngineException(ResultCode.Error, "data error: (a!=b)");
                    if (first)
                    {
                        values[count] = a;
                        firstChecksum = unchecked(firstChecksum + (firstChecksum << 3) + (uint)a);
                    }
                    else
                    {
                        if (count >= maximum || values[count] != a)
                            throw new EngineException(ResultCode.Error, "sort4 integer sequence mismatch");
                        secondChecksum = unchecked(secondChecksum + (secondChecksum << 3) + (uint)a);
                    }
                    var row = Enumerable.Range(0, statement.ColumnCount).Select(i => TclCell(statement, i)).ToArray();
                    observedBytes += row.Sum(c => c.Bytes);
                    if (count >= _resultRows || observedBytes > _resultBytes)
                        throw new InvalidDataException("Tcl sort4 result budget exceeded");
                    Send(new { kind = "observed-row", columns, row, explain = false });
                    count++;
                }
                _sortCount += statement.GetStatus(StatementStatus.Sorts);
                spillBytes += statement.GetStatus(StatementStatus.SpillBytes);
                var finalized = statement.FinalizeStatement();
                if (finalized != ResultCode.Ok) throw new EngineException(finalized, "sort4 finalize failed");
                return count;
            }
        }
        finally { if (outer) { _deadlines.Remove(db); InstallProgress(db); } }
    }
}
