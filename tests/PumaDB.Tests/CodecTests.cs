using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Values;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class CodecTests
{
    [TestCase(8), TestCase(126), TestCase(127), TestCase(128), TestCase(255), TestCase(256), TestCase(257)]
    public void NumericStagingAndFallbackPreserveHeaderAndPoolBoundaries(int count)
    {
        SqlValue[] values = Enumerable.Repeat(SqlValue.FromInteger(-129), count).ToArray();
        int header = count + (count < 127 ? 1 : 2);
        byte[] expected = new byte[header + count * 2];
        int serial = SqliteVarint.Write(expected, (ulong)header);
        expected.AsSpan(serial, count).Fill(2);
        for (int i = header; i < expected.Length; i += 2) { expected[i] = 0xff; expected[i + 1] = 0x7f; }
        for (int repeat = 0; repeat < 3; repeat++)
        {
            Assert.That(RecordCodec.Encode(values), Is.EqualTo(expected));
            Assert.That(Assert.Throws<EngineException>(() => RecordCodec.Encode(values, maximumBytes: expected.Length - 1))!.Code,
                Is.EqualTo(ResultCode.TooBig));
            // Encountering text late must discard speculative bytes and perform
            // the complete encoding conversion on the ordinary record path.
            values[^1] = SqlValue.FromText("é🙂");
            foreach (TextEncoding encoding in Enum.GetValues<TextEncoding>())
            {
                var decoded = RecordCodec.Decode(RecordCodec.Encode(values, encoding), encoding);
                Assert.That(decoded[^1].GetText(), Is.EqualTo("é🙂"));
                Assert.That(decoded.Take(count - 1).All(v => v.Integer == -129), Is.True);
            }
            values[^1] = SqlValue.FromInteger(-129);
        }
    }

    [Test]
    public void WideNumericStoresPreserveAllSerialWidthsAndReusedBufferSuffix()
    {
        (SqlValue Value, byte Type, string Bytes)[] cells =
        [
            (SqlValue.FromInteger(-128), 1, "80"),
            (SqlValue.FromInteger(-129), 2, "FF7F"),
            (SqlValue.FromInteger(8388607), 3, "7FFFFF"),
            (SqlValue.FromInteger(-8388609), 4, "FF7FFFFF"),
            (SqlValue.FromInteger(140737488355327), 5, "7FFFFFFFFFFF"),
            (SqlValue.FromInteger(long.MinValue), 6, "8000000000000000"),
            (SqlValue.FromReal(-1.25), 7, "BFF4000000000000"),
            (SqlValue.FromInteger(0), 8, ""), (SqlValue.FromInteger(1), 9, ""),
            (SqlValue.Null, 0, "")
        ];
        // Rotate every width through the final payload position. Constants and
        // NULLs after it must not authorize a store beyond the logical record.
        for (int rotation = 0; rotation < cells.Length; rotation++)
        for (int tail = 0; tail <= 8; tail++)
        {
            var row = cells.Skip(rotation).Concat(cells.Take(rotation))
                .Concat(Enumerable.Repeat((SqlValue.Null, (byte)0, ""), tail)).ToArray();
            byte[] expected = [(byte)(row.Length + 1), ..row.Select(c => c.Item2),
                ..row.SelectMany(c => Convert.FromHexString(c.Item3))];
            var values = row.Select(c => c.Item1).ToArray();
            Assert.That(RecordCodec.Encode(values), Is.EqualTo(expected));
            byte[]? buffer = Enumerable.Repeat((byte)0xa5, expected.Length + 16).ToArray();
            int written = RecordCodec.EncodeBuffer(values, TextEncoding.Utf8, expected.Length, ref buffer);
            Assert.That(written, Is.EqualTo(expected.Length));
            Assert.That(buffer.AsSpan(0, written).ToArray(), Is.EqualTo(expected));
            Assert.That(buffer.AsSpan(written).IndexOfAnyExcept((byte)0xa5), Is.EqualTo(-1));
        }
    }

    [TestCase(TextEncoding.Utf8), TestCase(TextEncoding.Utf16LittleEndian), TestCase(TextEncoding.Utf16BigEndian)]
    public void ReusedRecordBuffersExposeOnlyTheCurrentPrefixAndRetainLimitChecks(TextEncoding encoding)
    {
        byte[]? buffer = null;
        int[] order = [2, 0, 1, 3];
        foreach (int length in new[] { 10000, 0, 127, 1, 65537, 0, 250 })
        {
            SqlValue[] values = [SqlValue.FromInteger(long.MaxValue), SqlValue.FromText("é😀" + new string('x', length)),
                SqlValue.FromBlob(new byte[length]), SqlValue.FromReal(-1.25)];
            byte[] expected = RecordCodec.EncodeStored(values, order, 0, encoding);
            byte[]? previous = buffer;
            byte[] actual = RecordCodec.EncodeStoredBuffer(values, order, 0, encoding, 1_000_000, ref buffer).ToArray();
            Assert.That(actual, Is.EqualTo(expected));
            if (previous is not null && previous.Length >= expected.Length) Assert.That(buffer, Is.SameAs(previous));
            Assert.That(Assert.Throws<EngineException>(() => RecordCodec.EncodeStoredBuffer(values, order, 0, encoding, expected.Length - 1, ref buffer))!.Code,
                Is.EqualTo(ResultCode.TooBig));
            int direct = RecordCodec.EncodeBuffer(values, encoding, 1_000_000, ref buffer);
            Assert.That(buffer.AsSpan(0, direct).ToArray(), Is.EqualTo(RecordCodec.Encode(values, encoding)));
        }
    }

    [TestCase(TextEncoding.Utf8), TestCase(TextEncoding.Utf16LittleEndian), TestCase(TextEncoding.Utf16BigEndian)]
    public void StoredRecordMappingPreservesLogicalRowAndOwnedBytes(TextEncoding encoding)
    {
        SqlValue[] row = [SqlValue.FromInteger(long.MaxValue), SqlValue.FromText("é東京"), SqlValue.FromInteger(19), SqlValue.FromBlob(new byte[] { 0, 255 })];
        var stored = RecordCodec.Decode(RecordCodec.EncodeStored(row, [3, 0, 1], 0, encoding), encoding);
        Assert.That(stored[0].Bytes.ToArray(), Is.EqualTo(new byte[] { 0, 255 }));
        Assert.That(stored[1].Type, Is.EqualTo(StorageClass.Null));
        Assert.That(stored[2].GetText(), Is.EqualTo("é東京"));
        Assert.That(row[0].Integer, Is.EqualTo(long.MaxValue));
        Assert.That(row[1].Encoding, Is.EqualTo(TextEncoding.Utf8));
        Assert.That(row[1].GetText(), Is.EqualTo("é東京"));
        Assert.That(row[2].Integer, Is.EqualTo(19));
        Assert.That(Assert.Throws<EngineException>(() => RecordCodec.EncodeStored(row, [3, 0, 1], 0, encoding, 5))!.Code, Is.EqualTo(ResultCode.TooBig));
    }

    [TestCase(0), TestCase(60), TestCase(61), TestCase(62), TestCase(63), TestCase(64), TestCase(65),
     TestCase(123), TestCase(124), TestCase(126), TestCase(127), TestCase(16378), TestCase(16379), TestCase(16382)]
    public void RecordScratchAndHeaderBoundariesPreserveOwnedValues(int nulls)
    {
        var fields = Enumerable.Repeat(SqlValue.Null, nulls).Concat(new[]
        {
            SqlValue.FromInteger(long.MinValue), SqlValue.FromText("owned é🙂"),
            SqlValue.FromBlob(new byte[] { 1, 2, 3 })
        }).ToArray();
        byte[] record = RecordCodec.Encode(fields);
        SqlValue[] decoded = RecordCodec.Decode(record, maximumColumns: fields.Length);
        Array.Clear(record);
        Assert.That(decoded.Length, Is.EqualTo(fields.Length));
        Assert.That(decoded.Take(nulls).All(v => v.Type == StorageClass.Null), Is.True);
        Assert.That(decoded[nulls].Integer, Is.EqualTo(long.MinValue));
        Assert.That(decoded[nulls + 1].GetText(), Is.EqualTo("owned é🙂"));
        Assert.That(decoded[nulls + 2].Bytes.ToArray(), Is.EqualTo(new byte[] { 1, 2, 3 }));
    }

    [Test]
    public void PooledRecordScratchSurvivesMalformedAndLimitFailures()
    {
        var fields = Enumerable.Repeat(SqlValue.Null, 200).ToArray();
        byte[] valid = RecordCodec.Encode(fields), malformed = valid.ToArray();
        malformed[^1] = 10;
        for (int i = 0; i < 20; i++)
        {
            Assert.That(Assert.Throws<EngineException>(() => RecordCodec.Decode(malformed))!.Code, Is.EqualTo(ResultCode.Corrupt));
            Assert.That(Assert.Throws<EngineException>(() => RecordCodec.Decode(valid, maximumColumns: 199))!.Code, Is.EqualTo(ResultCode.TooBig));
            Assert.Throws<EngineException>(() => RecordCodec.Encode(fields, maximumBytes: 150));
            Assert.That(RecordCodec.Decode(valid).Length, Is.EqualTo(fields.Length));
        }
    }

    [TestCase(0), TestCase(1), TestCase(3), TestCase(4), TestCase(7)]
    [TestCase(8), TestCase(9), TestCase(63), TestCase(128), TestCase(256)]
    public void NullRunsPreserveExactHeaderAndBodyBytes(int run)
    {
        SqlValue[] fields = Enumerable.Repeat(SqlValue.Null, run)
            .Concat([SqlValue.FromInteger(-129)])
            .Concat(Enumerable.Repeat(SqlValue.Null, run))
            .Concat([SqlValue.FromText(new string('x', 80))])
            .Concat(Enumerable.Repeat(SqlValue.Null, run)).ToArray();
        foreach (bool reverse in new[] { false, true })
        {
            // Independent format oracle: NULL=0, -129=2, 80 UTF-8 bytes=173.
            // Build serial bytes individually, without the encoder's run path.
            ulong[] types = new ulong[fields.Length];
            types[run] = reverse ? 173UL : 2UL;
            types[run * 2 + 1] = reverse ? 2UL : 173UL;
            int serialBytes = fields.Length + 1, header = serialBytes + 1;
            header = serialBytes + SqliteVarint.Length((ulong)header);
            header = serialBytes + SqliteVarint.Length((ulong)header);
            byte[] expected = new byte[header + 82];
            int at = SqliteVarint.Write(expected, (ulong)header);
            foreach (ulong type in types) at += SqliteVarint.Write(expected.AsSpan(at), type);
            Assert.That(at, Is.EqualTo(header));
            int integerAt = header + (reverse ? 80 : 0), textAt = header + (reverse ? 0 : 2);
            expected[integerAt] = 0xff; expected[integerAt + 1] = 0x7f;
            expected.AsSpan(textAt, 80).Fill((byte)'x');

            int[] order = reverse ? Enumerable.Range(0, fields.Length).Reverse().ToArray()
                : Enumerable.Range(0, fields.Length).ToArray();
            Assert.That(RecordCodec.EncodeStored(fields, order, -1, TextEncoding.Utf8), Is.EqualTo(expected));
            if (!reverse) Assert.That(RecordCodec.Encode(fields), Is.EqualTo(expected));
            byte[]? buffer = Enumerable.Repeat((byte)0xa5, expected.Length + 37).ToArray();
            Assert.That(RecordCodec.EncodeStoredBuffer(fields, order, -1, TextEncoding.Utf8,
                expected.Length, ref buffer).ToArray(), Is.EqualTo(expected));
            Assert.That(buffer.AsSpan(expected.Length).IndexOfAnyExcept((byte)0xa5), Is.EqualTo(-1));
        }
    }

    [Test]
    public void RecordSerialWidthsAndHeaderGrowth()
    {
        long[] integers = [0, 1, -128, 127, -129, 128, -32768, 32767, -32769, 32768,
            -8388608, 8388607, -8388609, 8388608, int.MinValue, int.MaxValue,
            (long)int.MinValue - 1, (long)int.MaxValue + 1, -140737488355328L, 140737488355327L, long.MinValue, long.MaxValue];
        List<SqlValue> fields = integers.Select(SqlValue.FromInteger).ToList();
        fields.AddRange([SqlValue.Null, SqlValue.FromReal(-1.25), SqlValue.FromText("x\0🙂"), SqlValue.FromBlob([0, 255]), SqlValue.FromText(""), SqlValue.FromBlob([])]);
        fields.AddRange(Enumerable.Repeat(SqlValue.Null, 140));
        foreach (TextEncoding encoding in new[] { TextEncoding.Utf8, TextEncoding.Utf16LittleEndian, TextEncoding.Utf16BigEndian })
        {
            byte[] encoded = RecordCodec.Encode(fields.ToArray(), encoding);
            SqlValue[] decoded = RecordCodec.Decode(encoded, encoding);
            Assert.That(decoded.Length, Is.EqualTo(fields.Count));
            for (int i = 0; i < decoded.Length; i++) Assert.That(SqlValue.Compare(decoded[i], fields[i]), Is.Zero, $"column {i}");
            Assert.That(SqliteVarint.Read(encoded, out int headerPrefix), Is.GreaterThan(127));
            Assert.That(headerPrefix, Is.EqualTo(2));
        }
    }

    [Test]
    public void HistoricalZeroHeaderIsEmptyAndDoesNotHideTrailingPayload()
    {
        foreach (TextEncoding encoding in Enum.GetValues<TextEncoding>())
        {
            SqlValue[] values = [SqlValue.FromText("stale"), SqlValue.FromInteger(7)];
            var fields = new RecordCodec.StoredField[2];
            Assert.That(RecordCodec.Decode([0], encoding), Is.Empty);
            Assert.That(RecordCodec.CountColumns([0]), Is.Zero);
            Assert.That(RecordCodec.DecodeInto([0], values, encoding), Is.Zero);
            Assert.That(values.All(value => value.Type == StorageClass.Null), Is.True);
            Assert.That(RecordCodec.FieldLocations([0], fields, encoding), Is.Zero);
            Assert.That(RecordCodec.DecodeColumn([0], 1, encoding, out int count).Type, Is.EqualTo(StorageClass.Null));
            Assert.That(count, Is.Zero);
            foreach (byte[] invalid in new byte[][] { [0, 0], [0, 1], [0x80, 0], [2] })
            {
                Assert.Throws<EngineException>(() => RecordCodec.Decode(invalid, encoding));
                Assert.Throws<EngineException>(() => RecordCodec.DecodeInto(invalid, values, encoding));
                Assert.Throws<EngineException>(() => RecordCodec.FieldLocations(invalid, fields, encoding));
                Assert.Throws<EngineException>(() => RecordCodec.CountColumns(invalid));
            }
        }
    }

    [Test]
    public void MalformedRecordsFailWithinBounds()
    {
        foreach (byte[] bytes in new byte[][] { [], [0, 0], [0, 1], [2], [2, 10], [2, 11], [2, 6, 0], [1, 1], [0xff, 0xff], [2, 0x80] })
            Assert.Throws<EngineException>(() => RecordCodec.Decode(bytes), Convert.ToHexString(bytes));
        byte[] valid = RecordCodec.Encode([SqlValue.FromText("abc")]);
        Assert.Throws<EngineException>(() => RecordCodec.Decode(valid, maximumColumns: 0));
        Assert.Throws<EngineException>(() => RecordCodec.Encode([SqlValue.FromText("abc")], maximumBytes: 3));
        Random random = new(54002);
        for (int i = 0; i < 1000; i++)
        {
            byte[] corrupt = new byte[random.Next(1, 50)]; random.NextBytes(corrupt);
            try { RecordCodec.Decode(corrupt, maximumColumns: 32, maximumBytes: 64); }
            catch (EngineException) { }
        }
    }

    [TestCase(1, 1), TestCase(128, 58), TestCase(173, 80)]
    public void HeaderCountingAcceptsNoncanonicalNineByteSerials(int type, int payloadBytes)
    {
        // The ninth byte is data, even when its high bit is set.
        byte[] record = [10, ..Enumerable.Repeat((byte)0x80, 8), (byte)type,
            ..Enumerable.Repeat((byte)'Q', payloadBytes)];
        SqlValue value = RecordCodec.Decode(record, maximumColumns: 1).Single();
        if (type == 1) Assert.That(value.Integer, Is.EqualTo(81));
        else
        {
            Assert.That(value.Type, Is.EqualTo(type == 128 ? StorageClass.Blob : StorageClass.Text));
            Assert.That(value.Bytes.ToArray(), Is.EqualTo(Enumerable.Repeat((byte)'Q', payloadBytes).ToArray()));
        }
        Assert.That(Assert.Throws<EngineException>(() => RecordCodec.Decode(record, maximumColumns: 0))!.Code, Is.EqualTo(ResultCode.TooBig));
        Assert.That(Assert.Throws<EngineException>(() => RecordCodec.Decode(record.AsSpan(0, record.Length - 1)))!.Code, Is.EqualTo(ResultCode.Corrupt));
    }

    [TestCase(8), TestCase(17), TestCase(143)]
    public void NumericRecordsMatchNativeAcrossWidthsAndExactEnds(int count)
    {
        long[] integers = [0, 1, -128, 127, -129, 32767, -32769, 8388607, -8388609,
            int.MaxValue, (long)int.MinValue - 1, 140737488355327, long.MinValue, long.MaxValue];
        string path = Path.Combine(Path.GetTempPath(), $"pumadb-wide-codec-{Guid.NewGuid():N}.db");
        try
        {
            for (int rotation = 0; rotation < integers.Length; rotation++)
            {
                SqlValue[] fields = Enumerable.Range(0, count).Select(i => i % 19 == 0 ? SqlValue.Null :
                    i % 19 == 1 ? SqlValue.FromReal(-1.25) : SqlValue.FromInteger(integers[(i + rotation) % integers.Length])).ToArray();
                NativeValue[] nativeValues = fields.Select(v => v.Type switch
                {
                    StorageClass.Integer => NativeValue.From(v.Integer), StorageClass.Real => NativeValue.From(v.Real), _ => NativeValue.Null
                }).ToArray();
                using (var native = new NativeDatabase(path))
                {
                    native.Execute("PRAGMA page_size=4096; DROP TABLE IF EXISTS t; CREATE TABLE t(" +
                        string.Join(',', Enumerable.Range(0, count).Select(i => "c" + i)) + ")");
                    Assert.That(native.Query("INSERT INTO t VALUES(" + string.Join(',', Enumerable.Repeat("?", count)) + ")", nativeValues).ResultCode, Is.Zero);
                }
                byte[] file = File.ReadAllBytes(path);
                int cell = 4096 + BinaryCodec.ReadUInt16(file.AsSpan(4096 + 8));
                int length = (int)SqliteVarint.Read(file.AsSpan(cell), out int sizeBytes);
                SqliteVarint.Read(file.AsSpan(cell + sizeBytes), out int rowidBytes);
                byte[] expected = file.AsSpan(cell + sizeBytes + rowidBytes, length).ToArray();
                Assert.That(RecordCodec.Encode(fields), Is.EqualTo(expected));
                byte[]? buffer = Enumerable.Repeat((byte)0xa5, length + 17).ToArray();
                Assert.That(RecordCodec.EncodeBuffer(fields, TextEncoding.Utf8, length, ref buffer), Is.EqualTo(length));
                Assert.That(buffer.AsSpan(0, length).ToArray(), Is.EqualTo(expected));
                Assert.That(buffer.AsSpan(length).IndexOfAnyExcept((byte)0xa5), Is.EqualTo(-1));
                var decoded = RecordCodec.Decode(expected, maximumColumns: count);
                for (int i = 0; i < count; i++) ValueTests.AssertEquivalent(decoded[i], nativeValues[i], $"field {i}");
                Assert.That(Assert.Throws<EngineException>(() => RecordCodec.Decode(expected, maximumColumns: count - 1))!.Code, Is.EqualTo(ResultCode.TooBig));
                for (int trim = 1; trim <= 8; trim++)
                    Assert.That(Assert.Throws<EngineException>(() => RecordCodec.Decode(expected.AsSpan(0, length - trim)))!.Code, Is.EqualTo(ResultCode.Corrupt));
            }
        }
        finally { File.Delete(path); }
    }

    [Test]
    public void KeyOrderingHonorsCollationDescendingAndNullPlacement()
    {
        Assert.That(RecordCodec.Compare([SqlValue.FromInteger(127)], [SqlValue.FromInteger(128)]), Is.LessThan(0));
        Assert.That(RecordCodec.Compare([SqlValue.FromText("a")], [SqlValue.FromText("A")], [new(BuiltinCollation.NoCase)]), Is.Zero);
        Assert.That(RecordCodec.Compare([SqlValue.FromInteger(1)], [SqlValue.FromInteger(2)], [new(Descending: true)]), Is.GreaterThan(0));
        Assert.That(RecordCodec.Compare([SqlValue.Null], [SqlValue.FromInteger(1)], [new(BigNull: true)]), Is.GreaterThan(0));
    }

    [Test]
    public void NativeProducedRecordsDecodeAndManagedRecordsAreNativeReadable()
    {
        string path = Path.Combine(Path.GetTempPath(), "pumadb-codec-" + Guid.NewGuid().ToString("N") + ".db");
        NativeValue[] values = [NativeValue.Null, NativeValue.From(-129L), NativeValue.From(long.MinValue), NativeValue.From(long.MaxValue),
            NativeValue.From(1.25), NativeValue.From("text\0é🙂"), NativeValue.From(new byte[] { 0, 1, 255 }), NativeValue.From(0L), NativeValue.From(1L)];
        try
        {
            using (NativeDatabase native = new(path))
            {
                native.Execute("PRAGMA page_size=4096; CREATE TABLE t(a,b,c,d,e,f,g,h,i)");
                Assert.That(native.Query("INSERT INTO t VALUES(?,?,?,?,?,?,?,?,?)", values).ResultCode, Is.Zero);
            }
            byte[] database = File.ReadAllBytes(path);
            int page = 4096;
            Assert.That(database[page], Is.EqualTo(13)); // table leaf page
            int cell = page + BinaryCodec.ReadUInt16(database.AsSpan(page + 8));
            int payload = (int)SqliteVarint.Read(database.AsSpan(cell), out int sizeBytes);
            ulong rowid = SqliteVarint.Read(database.AsSpan(cell + sizeBytes), out int rowidBytes);
            SqlValue[] decoded = RecordCodec.Decode(database.AsSpan(cell + sizeBytes + rowidBytes, payload));
            for (int i = 0; i < values.Length; i++) ValueTests.AssertEquivalent(decoded[i], values[i], $"native record column {i}");
            // Build a different valid record in the existing single-row leaf; no B-tree mutation code is used here.
            decoded[1] = SqlValue.FromInteger(8388608);
            decoded[5] = SqlValue.FromText("managed bytes\0λ");
            byte[] record = RecordCodec.Encode(decoded);
            int cellSize = SqliteVarint.Length((ulong)record.Length) + SqliteVarint.Length(rowid) + record.Length;
            database.AsSpan(page, page).Clear();
            database[page] = 13;
            BinaryCodec.WriteUInt16(database.AsSpan(page + 3), 1);
            int offset = page - cellSize;
            BinaryCodec.WriteUInt16(database.AsSpan(page + 5), (ushort)offset);
            BinaryCodec.WriteUInt16(database.AsSpan(page + 8), (ushort)offset);
            int write = page + offset;
            write += SqliteVarint.Write(database.AsSpan(write), (ulong)record.Length);
            write += SqliteVarint.Write(database.AsSpan(write), rowid);
            record.CopyTo(database.AsSpan(write));
            File.WriteAllBytes(path, database);
            using NativeDatabase reader = new(path, readOnly: true);
            Assert.That(reader.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            NativeValue[] nativeRow = reader.Query("SELECT * FROM t").Rows[0];
            for (int i = 0; i < decoded.Length; i++) ValueTests.AssertEquivalent(decoded[i], nativeRow[i], $"managed record column {i}");
        }
        finally { File.Delete(path); }
    }
}
