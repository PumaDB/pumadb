// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using PumaDB.Data.Sqlite.Internal;
using static PumaDB.Data.Sqlite.Internal.EngineAdapter;

namespace PumaDB.Data.Sqlite;

internal class SqliteResultBinder(CallbackContext ctx, object? value) : SqliteValueBinder(value)
{
    protected override void BindBlob(byte[] value)
        => sqlite3_result_blob(ctx, value);

    protected override void BindDoubleCore(double value)
        => sqlite3_result_double(ctx, value);

    protected override void BindInt64(long value)
        => sqlite3_result_int64(ctx, value);

    protected override void BindNull()
        => sqlite3_result_null(ctx);

    protected override void BindText(string value)
        => sqlite3_result_text(ctx, value);
}
