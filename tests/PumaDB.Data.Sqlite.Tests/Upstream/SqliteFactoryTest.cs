// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using NUnit.Framework;
using Assert = PumaDB.Data.Sqlite.Tests.UpstreamAssert;

namespace PumaDB.Data.Sqlite.Tests.Upstream;

[NonParallelizable, FixtureLifeCycle(LifeCycle.InstancePerTestCase)]

public class SqliteFactoryTest
{
    [Test]
    public void CreateConnection_works()
        => Assert.IsType<SqliteConnection>(SqliteFactory.Instance.CreateConnection());

    [Test]
    public void CreateConnectionStringBuilder_works()
        => Assert.IsType<SqliteConnectionStringBuilder>(SqliteFactory.Instance.CreateConnectionStringBuilder());

    [Test]
    public void CreateCommand_works()
        => Assert.IsType<SqliteCommand>(SqliteFactory.Instance.CreateCommand());

    [Test]
    public void CreateParameter_works()
        => Assert.IsType<SqliteParameter>(SqliteFactory.Instance.CreateParameter());
}
