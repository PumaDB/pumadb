// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using NUnit.Framework;
using Assert = PumaDB.Data.Sqlite.Tests.UpstreamAssert;
using static SQLitePCL.raw;

namespace PumaDB.Data.Sqlite.Tests.Upstream;

[NonParallelizable, FixtureLifeCycle(LifeCycle.InstancePerTestCase)]

public class SqliteExceptionTest
{
    [Test]
    public void Ctor_sets_message_and_errorCode()
    {
        var ex = new SqliteException("test", 1);

        Assert.Equal("test", ex.Message);
        Assert.Equal(1, ex.SqliteErrorCode);
        Assert.Equal(1, ex.SqliteExtendedErrorCode);
    }

    [Test]
    public void Ctor_sets_extendedErrorCode()
    {
        var ex = new SqliteException("test", 1, 2);

        Assert.Equal("test", ex.Message);
        Assert.Equal(1, ex.SqliteErrorCode);
        Assert.Equal(2, ex.SqliteExtendedErrorCode);
    }

    [TestCase(SQLITE_OK,TestName="ThrowExceptionForRC_does_nothing_when_non_error#0000"),TestCase(SQLITE_ROW,TestName="ThrowExceptionForRC_does_nothing_when_non_error#0001"),TestCase(SQLITE_DONE,TestName="ThrowExceptionForRC_does_nothing_when_non_error#0002")]
    public void ThrowExceptionForRC_does_nothing_when_non_error(int rc)
        => SqliteException.ThrowExceptionForRC(rc, null);
}
