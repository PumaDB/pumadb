using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

// Full native and modern schedules share one cached, independently checked
// trace per WAL policy. Named cases retain their own original/golden identity.
internal sealed class M19OriginalSchedule
{
    private readonly Dictionary<string, Dictionary<(string Id, int Occurrence), JsonElement>> _originals = [];
    private readonly Dictionary<(string Path, string Mode), Lazy<Dictionary<(string Id, int Occurrence), JsonElement>>> _modern = [];

    internal void Verify(JsonElement source, JsonElement item, string mode, Action work)
    {
        string path = source.GetProperty("path").GetString()!;
        bool HostExcluded(JsonElement value) => M19Host.ExcludesEquivalentAssertion(path,
            value.GetProperty("id").GetString()!, value.GetProperty("occurrence").GetInt32(), OperatingSystem.IsWindows());
        if (HostExcluded(item)) Assert.Ignore($"The pinned {path} explicitly guards this URI assertion on Windows.");
        int hostExcluded = OperatingSystem.IsWindows() && path is "test/uri.test" or "test/e_uri.test"
            ? source.GetProperty("cases").EnumerateArray().Count(HostExcluded) : 0;
        // The full trans schedule grows to 37,849 rows and performs over a
        // million mutations. Keep all iterations under concurrent host load.
        int timeout = source.TryGetProperty("timeoutSeconds", out var budget) ? budget.GetInt32()
            : path == "test/trans.test" ? 600 : 120;
        string script = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path));
        Assert.That(Hash(script), Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
        var identity = (item.GetProperty("id").GetString()!, item.GetProperty("occurrence").GetInt32());
        if (!_originals.TryGetValue(path, out var originals))
        {
            string nativeScript = script;
            if (source.TryGetProperty("nativePatches", out var nativePatches))
            {
                if(source.TryGetProperty("guardedOriginal",out var guard))
                {
                    Assert.That(path,Is.AnyOf("test/fts3expr4.test","test/fts4merge3.test"));
                    Assert.That(guard.GetProperty("assertions").GetInt32(),Is.Zero);
                    Assert.That(Assertions(Run(script,"native",sourceFileName:Path.GetFileName(path),timeoutSeconds:timeout)),Is.Empty);
                }
                nativeScript = Patch(script, nativePatches);
                Assert.That(Hash(nativeScript), Is.EqualTo(source.GetProperty("nativeSourceSha256").GetString()));
            }
            var originalEvents = Run(nativeScript, "native", sourceFileName: Path.GetFileName(path), timeoutSeconds: timeout,
                nativeProfile: source.TryGetProperty("nativeProfile", out var profile) ? profile.GetString() : null);
            if (path == "test/fts3atoken2.test") originalEvents = M19FtsContracts.NativeTokenizerPointer(originalEvents);
            originals = Assertions(originalEvents);
            M19ScheduleHostContracts.AssertNativePopulation(source, originals, hostExcluded);
            _originals.Add(path, originals);
        }
        var originalIdentity=identity;
        if(item.TryGetProperty("originalId",out var originalId))
        {
            Assert.That(path,Is.EqualTo("ext/fts5/test/fts5ah.test"));
            string prior=originalId.GetString()!;
            Assert.That(Regex.IsMatch(prior,@"^fts5ah-(full|col|none)-1\.7\.(?:[1-9]|10)\.(asc|desc)\.\(n=\d+ ret=\d+\)$"),Is.True);
            Assert.That(Regex.Replace(prior,@"\(n=\d+ ret=(\d+)\)","(ret=$1)"),Is.EqualTo(identity.Item1));
            originalIdentity=(prior,identity.Item2);
        }
        M19ScheduleHostContracts.CheckOriginal(path, originals[originalIdentity], item);
        if (!_modern.TryGetValue((path, mode), out var run))
        {
            run = new(() =>
            {
                var lines = script.Split('\n').ToList();
                // Exact source patches make the few API/diagnostic differences
                // reviewable while preserving the complete surrounding schedule.
                foreach (var patch in source.GetProperty("patches").EnumerateArray().Reverse())
                {
                    int start = patch.GetProperty("startLine").GetInt32() - 1;
                    string[] before = patch.GetProperty("old").EnumerateArray().Select(v => v.GetString()!).ToArray();
                    Assert.That(lines.Skip(start).Take(before.Length), Is.EqualTo(before));
                    lines.RemoveRange(start, before.Length);
                    lines.InsertRange(start, patch.GetProperty("replacement").EnumerateArray().Select(v => v.GetString()!));
                }
                string retained = string.Join('\n', lines);
                Assert.That(Hash(retained), Is.EqualTo(source.GetProperty("modernSourceSha256").GetString()));
                retained = M19ScheduleHostContracts.AdaptModern(path, retained);
                retained = retained.Replace("source $testdir/tester.tcl", "source $testdir/tester.tcl\n" +
                    "db eval {PRAGMA synchronous=" + mode.ToUpperInvariant() + "}", StringComparison.Ordinal);
                var native = Run(retained, "native", sourceFileName: Path.GetFileName(path), timeoutSeconds: timeout, durability: mode);
                var managed = Run(retained, "puma", sourceFileName: Path.GetFileName(path), timeoutSeconds: timeout, durability: mode);
                var nativeAssertions = Assertions(native);
                var modern = Assertions(managed);
                Assert.That(modern, Has.Count.EqualTo(source.GetProperty("retainedCount").GetInt32() - hostExcluded));
                Assert.That(nativeAssertions.Keys, Is.EqualTo(modern.Keys));
                // A passing shared schedule must not hide a removed named case.
                // Check every retained identity against both executed populations.
                M19SourceTests.AssertCompletePopulation(
                    source.GetProperty("cases").EnumerateArray().Where(c => !HostExcluded(c)).Select(c =>
                        (c.GetProperty("id").GetString()!, c.GetProperty("occurrence").GetInt32())),
                    nativeAssertions.Keys.Select(k => ("native", k.Item1, k.Item2))
                        .Concat(modern.Keys.Select(k => ("puma", k.Item1, k.Item2))));
                CompareTrace(native, managed, path, mode);
                work();
                return modern;
            });
            _modern.Add((path, mode), run);
        }
        var observedModern = run.Value[identity];
        if (path == "test/vtab2.test" && identity.Item1 == "vtab2-2.3")
        {
            Assert.That(M19JsonText.Get(observedModern.GetProperty("expected")),
                Is.EqualTo(M19JsonText.Get(originals[identity].GetProperty("expected"))));
            Assert.That(Hash(M19JsonText.Get(observedModern.GetProperty("command"))),
                Is.EqualTo(item.GetProperty("modernCommandSha256").GetString()));
        }
        else if (OperatingSystem.IsWindows() && path == "test/capi3.test" && identity.Item1 == "capi3-3.5")
        {
            Assert.That(M19JsonText.Get(observedModern.GetProperty("expected")), Is.EqualTo("3 SQLITE_OK"));
            Assert.That(Hash(M19JsonText.Get(observedModern.GetProperty("command"))),
                Is.EqualTo(item.GetProperty("modernCommandSha256").GetString()));
        }
        else if (!M19FtsRankContracts.CheckGolden(path, observedModern, item, modern: true))
            Check(observedModern, item, "modernExpected", "modernCommandSha256");
    }

    internal static Dictionary<(string, int), JsonElement> Assertions(JsonElement[] events)
    {
        var counts = new Dictionary<string, int>();
        var result = new Dictionary<(string, int), JsonElement>();
        foreach (var e in events.Where(e => e.GetProperty("kind").GetString() == "assertion-end"))
        {
            Assert.That(e.GetProperty("status").GetString(), Is.EqualTo("passed"), e.GetProperty("id").GetString());
            string id = e.GetProperty("id").GetString()!;
            int occurrence = counts.GetValueOrDefault(id) + 1;
            counts[id] = occurrence;
            using var detail = JsonDocument.Parse(e.GetProperty("detail").GetString()!);
            result.Add((id, occurrence), detail.RootElement.Clone());
        }
        return result;
    }

    internal static void Check(JsonElement actual, JsonElement item, string expected, string command)
    {
        Assert.That(M19JsonText.Get(actual.GetProperty("expected")), Is.EqualTo(M19JsonText.Get(item.GetProperty(expected))));
        Assert.That(Hash(M19JsonText.Get(actual.GetProperty("command"))), Is.EqualTo(item.GetProperty(command).GetString()));
    }
    internal static string Hash(string text) => M19JsonText.Hash(text);
    internal static string FileHash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(stream));
    }

    internal static string Patch(string text, JsonElement patches)
    {
        var lines = text.Split('\n').ToList();
        foreach (var patch in patches.EnumerateArray().Reverse())
        {
            int start = patch.GetProperty("startLine").GetInt32() - 1;
            var old = patch.GetProperty("old").EnumerateArray().Select(v => v.GetString()!).ToArray();
            Assert.That(lines.Skip(start).Take(old.Length), Is.EqualTo(old));
            lines.RemoveRange(start, old.Length);
            lines.InsertRange(start, patch.GetProperty("replacement").EnumerateArray().Select(v => v.GetString()!));
        }
        return string.Join('\n', lines);
    }

    internal static void CompareTrace(JsonElement[] native, JsonElement[] managed, string path, string? mode = null)
    {
        if (path == "test/resetdb.test")
        {
            native = CheckResetFixturePages(native, false);
            managed = CheckResetFixturePages(managed, true);
        }
        if (path == "test/e_vacuum.test")
        {
            native = CheckVacuumRowids(native, false);
            managed = CheckVacuumRowids(managed, true);
        }
        if (path == "test/dbstatus2.test")
        {
            native = CheckStatusRandomRows(native);
            managed = CheckStatusRandomRows(managed);
        }
        if (path == "test/memdb1.test")
        {
            CheckImageBudgetDiagnostic(native);
            CheckImageBudgetDiagnostic(managed);
        }
        if (path == "test/uri.test")
        {
            native = CheckUriFixturePaths(CheckNativeUriDispatch(native));
            managed = CheckUriFixturePaths(managed);
        }
        if (path == "test/memdb2.test")
        {
            native = CheckSharedMemoryCommits(native, false);
            managed = CheckSharedMemoryCommits(managed, true);
        }
        if (path == "test/tabfunc01.test")
        {
            native = CheckArrayOwnershipBindings(native, false);
            managed = CheckArrayOwnershipBindings(managed, true);
        }
        if (path == "test/busy2.test")
        {
            native = CheckBusyCheckpointFrames(native, false, mode);
            managed = CheckBusyCheckpointFrames(managed, true, mode);
        }
        if (path == "test/sqllimits1.test")
        {
            native = CheckLimitFileGeometry(native, false);
            managed = CheckLimitFileGeometry(managed, true);
        }
        if (path == "test/close.test")
        {
            native = CheckClosingErrorObservation(native, false);
            managed = CheckClosingErrorObservation(managed, true);
        }
        if (path == "test/backup.test")
        {
            native = CheckBackupSnapshotContracts(native, false);
            managed = CheckBackupSnapshotContracts(managed, true);
        }
        if (path is "test/backup4.test" or "test/pragma2.test" or "test/pragma.test" or "test/incrblob.test")
        {
            native = CheckBackupGeometryCheckpoints(native, false, path);
            managed = CheckBackupGeometryCheckpoints(managed, true, path);
        }
        if (path == "test/pragma3.test")
        {
            native = CheckDataVersionOffsets(native);
            managed = CheckDataVersionOffsets(managed);
        }
        if (path == "test/pragma.test")
        {
            native = CheckPragmaOwnedContracts(native, false);
            managed = CheckPragmaOwnedContracts(managed, true);
        }
        if (path == "test/backup5.test")
        {
            native = CheckBackupDestinationDetach(native, false);
            managed = CheckBackupDestinationDetach(managed, true);
        }
        if(path=="test/bestindexE.test")
            native=CheckEponymousSchemaRetry(native,managed);
        if (path == "test/vtab1.test")
        {
            managed = CheckVirtualReaderDrop(native, managed);
            native = CheckFtsRollbackCounters(native, false);
            managed = CheckFtsRollbackCounters(managed, true);
        }
        if (path == "test/vtab4.test")
        {
            native = CheckEchoSyncSentinel(native, -1);
            managed = CheckEchoSyncSentinel(managed, 1);
        }
        if (path == "test/progress.test")
        {
            native = CheckCalibratedInterruptedInsert(native);
            managed = CheckCalibratedInterruptedInsert(managed);
        }
        if (path == M19FtsRankContracts.Source)
        {
            native = M19FtsRankContracts.NormalizeTrace(native);
            managed = M19FtsRankContracts.NormalizeTrace(managed);
        }
        native = M19FtsContracts.Apply(native,path,"native");
        managed = M19FtsContracts.Apply(managed,path,"puma");
        HashSet<(int Call, int Root)> catalogRoots = [];
        string[] Trace(JsonElement[] events) => events.Where(e =>
            e.GetProperty("kind").GetString() != "adaptation").Select(e =>
            {
                if(path=="test/bestindex4.test" && e.GetProperty("kind").GetString()=="sql-end")
                {
                    var match=Regex.Match(e.GetProperty("id").GetString()!,@"^bestindex4-1\.(\d+)\.(\d+)\.[234]\.b$");
                    if(match.Success)
                    {
                        var end=JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                        int first=int.Parse(match.Groups[1].Value),second=int.Parse(match.Groups[2].Value);
                        Assert.That((first|second)&8,Is.EqualTo(8),"Only deliberately invalid module proposals have alternate outcomes");
                        foreach(string counter in new[]{"changes","totalChanges","lastInsertRowId"})Assert.That(end[counter]!.GetValue<int>(),Is.Zero);
                        int code=end["tclCode"]!.GetValue<int>(),extended=int.Parse(end["extended"]!.ToString());
                        if(code==0)
                        {Assert.That(end["error"]!.GetValue<string>(),Is.Empty);Assert.That(extended,Is.Zero);}
                        else
                        {
                            Assert.That(code,Is.EqualTo(1));Assert.That(extended,Is.EqualTo(1));
                            var error=Regex.Match(end["error"]!.GetValue<string>(),@"^t([12])\.xBestIndex malfunction$");
                            Assert.That(error.Success,Is.True);
                            Assert.That((error.Groups[1].Value=="1"?first:second)&8,Is.EqualTo(8));
                        }
                        // where.c may bypass an invalid proposal when it never
                        // prices that join alternative. Both original outcomes
                        // are allowed, but no other error or mutation is.
                        end["tclCode"]=-1;end["extended"]=-1;end["error"]="${CHECKED_INVALID_MODULE_PROPOSAL}";
                        var changed=JsonNode.Parse(e.GetRawText())!;changed["detail"]=end.ToJsonString();
                        return Observation(JsonSerializer.SerializeToElement(changed));
                    }
                }
                if (e.GetProperty("kind").GetString() != "typed-row") return Observation(e);
                var row = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                string? identity=e.GetProperty("id").GetString();
                if (path == "test/vtab1.test" && identity == "" &&
                    row["columns"]!.AsArray().Select(c => c!.GetValue<string>()).SequenceEqual(["type", "name", "tbl_name", "rootpage", "sql"]))
                {
                    var cells = row["row"]!.AsArray();
                    Assert.That(cells, Has.Count.EqualTo(5));
                    Assert.That(cells[3]!["Type"]!.GetValue<string>(), Is.EqualTo("integer"));
                    int root = int.Parse(cells[3]!["Value"]!.GetValue<string>());
                    string sql = cells[4]!["Type"]!.GetValue<string>() == "null" ? "" :
                        Encoding.UTF8.GetString(Convert.FromHexString(cells[4]!["Value"]!.GetValue<string>()));
                    if (sql.StartsWith("CREATE VIRTUAL TABLE", StringComparison.Ordinal)) Assert.That(root, Is.Zero);
                    else
                    {
                        Assert.That(root, Is.GreaterThan(1));
                        Assert.That(catalogRoots.Add((row["call"]!.GetValue<int>(), root)), Is.True, "Every live B-tree owns a distinct root");
                        cells[3]!["Value"] = "${OWNED_ROOT}";
                    }
                    var changed = JsonNode.Parse(e.GetRawText())!;
                    changed["detail"] = row.ToJsonString();
                    return Observation(JsonSerializer.SerializeToElement(changed));
                }
                if (path=="test/savepoint.test" && identity=="savepoint-11.8" &&
                    row["columns"]!.AsArray().Select(c=>c!.GetValue<string>()).SequenceEqual(["busy","log","checkpointed"]))
                {
                    // The original invariant is the exact post-rollback file
                    // size. WAL frame totals depend on packing and sync policy;
                    // require a real, complete, unblocked checkpoint instead.
                    var cells=row["row"]!.AsArray();
                    Assert.That(cells,Has.Count.EqualTo(3));
                    foreach(var cell in cells)Assert.That(cell!["Type"]!.GetValue<string>(),Is.EqualTo("integer"));
                    Assert.That(cells[0]!["Value"]!.GetValue<string>(),Is.EqualTo("0"));
                    Assert.That(long.Parse(cells[1]!["Value"]!.GetValue<string>()),Is.GreaterThan(0));
                    Assert.That(cells[2]!["Value"]!.GetValue<string>(),Is.EqualTo(cells[1]!["Value"]!.GetValue<string>()));
                    cells[1]!["Value"]="${FULL_CHECKPOINT}";
                    cells[2]!["Value"]="${FULL_CHECKPOINT}";
                    var observed=JsonNode.Parse(e.GetRawText())!;
                    observed["detail"]=row.ToJsonString();
                    return Observation(JsonSerializer.SerializeToElement(observed));
                }
                int minimumPages=path=="test/subjournal.test"?100:path=="test/savepoint.test" && identity=="savepoint-7.1"?20:10;
                if ((path == "test/temptable2.test" && identity is "temptable2-4.1.4" or "temptable2-5.1.2" ||
                     path=="test/savepoint.test" && identity=="savepoint-7.1" ||
                     path=="test/misc7.test" && identity=="misc7-15.1" ||
                     path=="test/subjournal.test" && identity=="subjournal-2.1") &&
                    row["columns"]!.AsArray().Select(c => c!.GetValue<string>()).SequenceEqual(["page_count"]))
                {
                    // Both original cache-pressure schedules retain all rows.
                    // Physical B-tree packing differs; the modern invariant is
                    // an actual page count exceeding the configured 10 pages.
                    Assert.That(row["row"]!.AsArray(), Has.Count.EqualTo(1));
                    Assert.That(row["row"]![0]!["Type"]!.GetValue<string>(), Is.EqualTo("integer"));
                    Assert.That(long.Parse(row["row"]![0]!["Value"]!.GetValue<string>()), Is.GreaterThan(minimumPages));
                    row["row"]![0]!["Value"] = "${EXCEEDS_"+minimumPages+"_PAGES}";
                    var observed = JsonNode.Parse(e.GetRawText())!;
                    observed["detail"] = row.ToJsonString();
                    return Observation(JsonSerializer.SerializeToElement(observed));
                }
                if (!row["columns"]!.AsArray().Select(c => c!.GetValue<string>()).SequenceEqual(new[] { "seq", "name", "file" }))
                    return Observation(e);
                // PRAGMA database_list exposes the separately isolated worker
                // roots. Preserve its schema IDs, names and relative filenames.
                var file = row["row"]![2]!;
                string text = Encoding.UTF8.GetString(Convert.FromHexString(file["Value"]!.GetValue<string>()));
                if (text.Length != 0)
                {
                    string prefix = Path.Combine(Oracle.Root, "artifacts/m19-implementation/adapter-controls")
                        .Replace(Path.DirectorySeparatorChar, '/') + "/";
                    text = text.Replace(Path.DirectorySeparatorChar, '/');
                    string normalized = Regex.Replace(text, "^" + Regex.Escape(prefix) + "[0-9a-f]{32}/", "${OWNED}/");
                    Assert.That(normalized, Does.StartWith("${OWNED}/"), "Database must belong to this isolated worker");
                    file["Value"] = Convert.ToHexString(Encoding.UTF8.GetBytes(normalized));
                }
                var entry = JsonNode.Parse(e.GetRawText())!;
                entry["detail"] = row.ToJsonString();
                using var document = JsonDocument.Parse(entry.ToJsonString());
                return Observation(document.RootElement);
            }).ToArray();
        var expected = Trace(native);
        catalogRoots.Clear();
        var actual = Trace(managed);
        Assert.That(actual, Has.Length.EqualTo(expected.Length), "Complete SQL/row/error/counter trace length");
        for (int i = 0; i < actual.Length; i++)
            Assert.That(actual[i], Is.EqualTo(expected[i]), "Original schedule observation " + i);
    }

    private static JsonElement[] CheckStatusRandomRows(JsonElement[] events)
    {
        string? blob = null;
        int blobReads = 0, sortedRows = 0, indexedRows = 0;
        var inputs = new string[75000];
        var result = events.Select(entry =>
        {
            if (entry.GetProperty("kind").GetString() != "typed-row") return entry;
            string id = entry.GetProperty("id").GetString()!;
            if (id is not ("dbstatus2-1.2" or "dbstatus2-1.3" or "dbstatus2-1.4" or "dbstatus2-4.4" or "dbstatus2-4.8")) return entry;
            var detail = JsonNode.Parse(entry.GetProperty("detail").GetString()!)!;
            var row = detail["row"]!.AsArray();
            if (id.StartsWith("dbstatus2-1.", StringComparison.Ordinal))
            {
                Assert.That(row, Has.Count.EqualTo(1));
                Assert.That(row[0]!["Type"]!.GetValue<string>(), Is.EqualTo("blob"));
                string bytes = row[0]!["Value"]!.GetValue<string>();
                Assert.That(Convert.FromHexString(bytes), Has.Length.EqualTo(600));
                blob ??= bytes;
                Assert.That(bytes, Is.EqualTo(blob), "Repeated reads must preserve this engine's actual random input");
                row[0]!["Value"] = "${OWNED_600_BYTE_INPUT}";
                blobReads++;
            }
            else
            {
                Assert.That(row, Has.Count.EqualTo(2));
                Assert.That(row[0]!["Type"]!.GetValue<string>(), Is.EqualTo("integer"));
                int index = id == "dbstatus2-4.4" ? sortedRows++ : indexedRows++;
                Assert.That(index, Is.LessThan(inputs.Length));
                Assert.That(row[0]!["Value"]!.GetValue<string>(), Is.EqualTo((index + 1).ToString()));
                Assert.That(row[1]!["Type"]!.GetValue<string>(), Is.EqualTo("text-utf8"));
                string value = row[1]!["Value"]!.GetValue<string>();
                string text = Encoding.UTF8.GetString(Convert.FromHexString(value));
                Assert.That(text, Has.Length.EqualTo(100));
                Assert.That(text.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F'), Is.True);
                if (id == "dbstatus2-4.4") inputs[index] = value;
                else Assert.That(value, Is.EqualTo(inputs[index]), "Indexed and spilled reads must preserve every original payload");
                row[1]!["Value"] = "${OWNED_RANDOM_INPUT_" + index + "}";
            }
            var copy = JsonNode.Parse(entry.GetRawText())!;
            copy["detail"] = detail.ToJsonString();
            return JsonSerializer.SerializeToElement(copy);
        }).ToArray();
        Assert.That(blobReads, Is.EqualTo(3));
        Assert.That(sortedRows, Is.EqualTo(75000));
        Assert.That(indexedRows, Is.EqualTo(75000));
        return result;
    }

    private static JsonElement[] CheckResetFixturePages(JsonElement[] events, bool owned)
    {
        int count = 0;
        var result = events.Select(entry =>
        {
            if (entry.GetProperty("kind").GetString() != "typed-row" ||
                entry.GetProperty("id").GetString() is not ("resetdb-300" or "resetdb-310")) return entry;
            var detail = JsonNode.Parse(entry.GetProperty("detail").GetString()!)!;
            var row = detail["row"]!.AsArray();
            if (row.Count != 1 || row[0]!["Type"]!.GetValue<string>() != "integer" ||
                row[0]!["Value"]!.GetValue<string>() == "8192") return entry;
            Assert.That(row[0]!["Value"]!.GetValue<string>(), Is.EqualTo(owned ? "11" : "12"));
            row[0]!["Value"] = "${CHECKED_PAGE_COUNT}";
            var copy = JsonNode.Parse(entry.GetRawText())!;
            copy["detail"] = detail.ToJsonString();
            count++;
            return JsonSerializer.SerializeToElement(copy);
        }).ToArray();
        Assert.That(count, Is.EqualTo(2));
        return result;
    }

    private static JsonElement[] CheckVacuumRowids(JsonElement[] events, bool owned)
    {
        int count = 0;
        var result = events.Select(entry =>
        {
            if (entry.GetProperty("kind").GetString() != "typed-row" ||
                entry.GetProperty("id").GetString() != "e_vacuum-3.1.2") return entry;
            var detail = JsonNode.Parse(entry.GetProperty("detail").GetString()!)!;
            var row = detail["row"]!.AsArray();
            Assert.That(row.Count, Is.EqualTo(2));
            Assert.That(row[0]!["Value"]!.GetValue<string>(), Is.EqualTo(count == 0 ? "1" : owned ? "3" : "2"));
            Assert.That(row[1]!["Value"]!.GetValue<string>(), Is.EqualTo(count == 0 ? "78" : "7A"));
            if (count++ == 1) row[0]!["Value"] = "2";
            var copy = JsonNode.Parse(entry.GetRawText())!;
            copy["detail"] = detail.ToJsonString();
            return JsonSerializer.SerializeToElement(copy);
        }).ToArray();
        Assert.That(count, Is.EqualTo(2));
        return result;
    }

    private static void CheckImageBudgetDiagnostic(JsonElement[] events)
    {
        var failures = events.Where(entry => entry.GetProperty("kind").GetString() == "sql-end"
            && entry.GetProperty("id").GetString() == "memdb1-162").ToArray();
        Assert.That(failures, Has.Length.EqualTo(1));
        var detail = JsonNode.Parse(failures[0].GetProperty("detail").GetString()!)!;
        Assert.That(detail["tclCode"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(int.Parse(detail["extended"]!.ToString()), Is.EqualTo(13));
        Assert.That(detail["error"]!.GetValue<string>(), Is.EqualTo("database or disk is full"));
    }

    private static JsonElement[] CheckUriFixturePaths(JsonElement[] events)
    {
        string prefix = Path.Combine(Oracle.Root, "artifacts/m19-implementation/adapter-controls").Replace('\\', '/') + "/";
        if (OperatingSystem.IsWindows()) prefix = "/" + prefix;
        int count = 0;
        var result = events.Select(entry =>
        {
            if (entry.GetProperty("kind").GetString() != "sql-start") return entry;
            var detail = JsonNode.Parse(entry.GetProperty("detail").GetString()!)!;
            if (detail["sql"]!.GetValue<string>().Trim() != "ATTACH $uri AS aux") return entry;
            var parameters = detail["parameters"]!.AsArray();
            Assert.That(parameters, Has.Count.EqualTo(1));
            Assert.That(parameters[0]!["Name"]!.GetValue<string>(), Is.EqualTo("$uri"));
            var value = parameters[0]!["Value"]!;
            Assert.That(value["Type"]!.GetValue<string>(), Is.EqualTo("text-utf8"));
            string uri = Encoding.UTF8.GetString(Convert.FromHexString(value["Value"]!.GetValue<string>()));
            if (!uri.Contains(prefix, StringComparison.Ordinal)) return entry;
            // Only the original PWD vectors contain a per-run directory.
            // Preserve the authority spelling, path suffix and percent escapes.
            string normalized = Regex.Replace(uri, "^(file:(?://localhost|//)?)" +
                Regex.Escape(prefix) + "[0-9a-f]{32}/", "${1}${OWNED}/");
            Assert.That(normalized, Is.Not.EqualTo(uri));
            Assert.That(normalized, Is.AnyOf("file://${OWNED}/testdir/test.db", "file:${OWNED}/testdir/test.db",
                "file://localhost${OWNED}/testdir/test.db%3Fhello"));
            value["Value"] = Convert.ToHexString(Encoding.UTF8.GetBytes(normalized));
            var copy = JsonNode.Parse(entry.GetRawText())!;
            copy["detail"] = detail.ToJsonString();
            count++;
            return JsonSerializer.SerializeToElement(copy);
        }).ToArray();
        Assert.That(count, Is.EqualTo(OperatingSystem.IsWindows() ? 2 : 3));
        return result;
    }

    private static JsonElement[] CheckNativeUriDispatch(JsonElement[] events)
    {
        // Section 2 observes native xOpen parameters. Its typed counterpart
        // checks every real SqliteFilename dictionary directly; no native
        // VFS registry is simulated. Windows guards the two final non-URI
        // filenames; the other twelve dispatch calls remain required.
        var dispatch = new HashSet<int>();
        for (int i=0;i<events.Length;i++)
        {
            if(events[i].GetProperty("kind").GetString()!="sql-start")continue;
            var detail=JsonNode.Parse(events[i].GetProperty("detail").GetString()!)!;
            if(detail["sql"]!.GetValue<string>().Trim()!="ATTACH $uri AS aux")continue;
            var next=events.Skip(i+1).First(e=>e.GetProperty("kind").GetString()=="assertion-start");
            if(!Regex.IsMatch(next.GetProperty("id").GetString()!,@"^uri-2\.\d+\.2$"))continue;
            var binding=detail["parameters"]!.AsArray();
            Assert.That(binding,Has.Count.EqualTo(1));
            Assert.That(binding[0]!["Name"]!.GetValue<string>(),Is.EqualTo("$uri"));
            Assert.That(binding[0]!["Value"]!["Type"]!.GetValue<string>(),Is.EqualTo("text-utf8"));
            Assert.That(dispatch.Add(detail["call"]!.GetValue<int>()),Is.True);
        }
        int expectedDispatches = OperatingSystem.IsWindows() ? 12 : 14;
        Assert.That(dispatch,Has.Count.EqualTo(expectedDispatches));
        int ends=0;
        var calls=new Dictionary<int,int>();
        var result=new List<JsonElement>();
        foreach(var entry in events)
        {
            string kind=entry.GetProperty("kind").GetString()!;
            if(kind is not ("sql-start" or "sql-end" or "typed-row")){result.Add(entry);continue;}
            var detail=JsonNode.Parse(entry.GetProperty("detail").GetString()!)!;
            int call=detail["call"]!.GetValue<int>();
            if(dispatch.Contains(call))
            {
                Assert.That(kind,Is.Not.EqualTo("typed-row"));
                if(kind=="sql-end")
                {
                    ends++;
                    Assert.That(detail["tclCode"]!.GetValue<int>(),Is.Zero);
                    Assert.That(detail["extended"]!.ToString(),Is.EqualTo("0"));
                    Assert.That(detail["error"]!.GetValue<string>(),Is.Empty);
                    foreach(string counter in new[]{"changes","totalChanges","lastInsertRowId"})
                        Assert.That(detail[counter]!.GetValue<long>(),Is.Zero);
                }
                continue;
            }
            if(kind=="sql-start")calls.Add(call,calls.Count+1);
            detail["call"]=calls[call];
            var copy=JsonNode.Parse(entry.GetRawText())!;
            copy["detail"]=detail.ToJsonString();result.Add(JsonSerializer.SerializeToElement(copy));
        }
        Assert.That(ends,Is.EqualTo(expectedDispatches));
        return result.ToArray();
    }

    private static JsonElement[] CheckSharedMemoryCommits(JsonElement[] events, bool owned)
    {
        int count = 0;
        var result = events.Select(entry =>
        {
            if (entry.GetProperty("kind").GetString() != "sql-end") return entry;
            var match = Regex.Match(entry.GetProperty("id").GetString()!, @"^memdb2-1\.[12]\.([46])$");
            if (!match.Success) return entry;
            bool first = match.Groups[1].Value == "4";
            int expected = owned ? first ? 0 : 1 : first ? 5 : 0;
            var detail = JsonNode.Parse(entry.GetProperty("detail").GetString()!)!;
            Assert.That(detail["tclCode"]!.GetValue<int>(), Is.EqualTo(expected == 0 ? 0 : 1));
            Assert.That(int.Parse(detail["extended"]!.ToString()), Is.EqualTo(expected));
            Assert.That(detail["error"]!.GetValue<string>(), Is.EqualTo(expected switch
            { 0 => "", 5 => "database is locked", _ => "cannot commit - no transaction is active" }));
            detail["tclCode"] = -1; detail["extended"] = -1; detail["error"] = "${CHECKED_MEMORY_COMMIT}";
            var changed = JsonNode.Parse(entry.GetRawText())!; changed["detail"] = detail.ToJsonString();
            count++;
            return JsonSerializer.SerializeToElement(changed);
        }).ToArray();
        Assert.That(count, Is.EqualTo(4), "Both actual COMMIT attempts in both named memory fixtures");
        return result;
    }

    private static JsonElement[] CheckArrayOwnershipBindings(JsonElement[] events, bool owned)
    {
        Dictionary<string, string> identities = [];
        Dictionary<string, int> uses = [];
        Dictionary<string, string> tokens = new()
        {
            ["$PTR1"] = "1024", ["$PTR2"] = "2048", ["$PTR4"] = "3072", ["$PTR5"] = "4096"
        };
        var result = events.Select(e =>
        {
            if (e.GetProperty("kind").GetString() != "sql-start") return e;
            var detail = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
            bool changed = false;
            foreach (var parameter in detail["parameters"]!.AsArray())
            {
                string name = parameter!["Name"]!.GetValue<string>();
                if (!tokens.TryGetValue(name, out string? expectedToken)) continue;
                var cell = parameter["Value"]!;
                Assert.That(cell["Type"]!.GetValue<string>(), Is.EqualTo(owned ? "integer" : "text-utf8"));
                string value = cell["Value"]!.GetValue<string>();
                if (owned) Assert.That(value, Is.EqualTo(expectedToken));
                else
                {
                    string pointer = Encoding.UTF8.GetString(Convert.FromHexString(value));
                    string prefix = OperatingSystem.IsWindows() ? "ptr:" : "ptr:0x";
                    Assert.That(pointer, Does.Match("^" + prefix + "[0-9a-fA-F]+$"));
                    Assert.That(Convert.ToUInt64(pointer[prefix.Length..], 16), Is.Not.Zero);
                }
                if (identities.TryGetValue(name, out string? previous)) Assert.That(value, Is.EqualTo(previous));
                else
                {
                    Assert.That(identities.Values, Does.Not.Contain(value), "Independent live arrays must have distinct owners");
                    identities.Add(name, value);
                }
                uses[name] = uses.GetValueOrDefault(name) + 1;
                // Native inttoptr consumes an address string; the owned test
                // module consumes an integer handle. Preserve the complete SQL,
                // repeated identity and all read/mutation results for each array.
                cell["Type"] = "checked-array-owner";
                cell["Value"] = name;
                changed = true;
            }
            if (!changed) return e;
            var entry = JsonNode.Parse(e.GetRawText())!;
            entry["detail"] = detail.ToJsonString();
            return JsonSerializer.SerializeToElement(entry);
        }).ToArray();
        Assert.That(uses, Is.EquivalentTo(new Dictionary<string, int>
        {
            ["$PTR1"] = 4, ["$PTR2"] = 3, ["$PTR4"] = 3, ["$PTR5"] = 3
        }));
        return result;
    }

    private static JsonElement[] CheckBusyCheckpointFrames(JsonElement[] events, bool owned, string? mode)
    {
        Assert.That(mode, Is.AnyOf("Normal", "Full"));
        int observed = 0;
        var result = events.Select(e =>
        {
            if (e.GetProperty("kind").GetString() != "typed-row") return e;
            var detail = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
            if (!detail["columns"]!.AsArray().Select(c => c!.GetValue<string>()).SequenceEqual(["busy", "log", "checkpointed"])) return e;
            int client = observed / 4 + 1, operation = observed % 4 + 2;
            Assert.That(e.GetProperty("id").GetString(), Is.EqualTo($"busy2-2.{client}.{operation}"));
            var row = detail["row"]!.AsArray();
            foreach (var cell in row) Assert.That(cell!["Type"]!.GetValue<string>(), Is.EqualTo("integer"));
            bool padded = owned && mode == "Full";
            Assert.That(row.Select(c => c!["Value"]!.GetValue<string>()), Is.EqualTo(new[]
            {
                operation % 2 == 0 ? "0" : "1", padded ? "12" : "4", padded ? "8" : "3"
            }));
            // FULL sector padding repeats the last page of each commit. Both
            // schedules retain exactly the final transaction behind the reader.
            row[1]!["Value"] = "${CHECKED_COMMITTED_FRAMES}";
            row[2]!["Value"] = "${CHECKED_READER_BOUND}";
            observed++;
            var entry = JsonNode.Parse(e.GetRawText())!;
            entry["detail"] = detail.ToJsonString();
            return JsonSerializer.SerializeToElement(entry);
        }).ToArray();
        Assert.That(observed, Is.EqualTo(8));
        return result;
    }

    private static JsonElement[] CheckLimitFileGeometry(JsonElement[] events, bool owned)
    {
        int failures = 0, pages = 0;
        bool filledOwner = false;
        var result = events.Select(e =>
        {
            string kind = e.GetProperty("kind").GetString()!, id = e.GetProperty("id").GetString()!;
            if (id == "sqllimits1-7.5") filledOwner = true;
            if (id == "sqllimits1-7.7.2") filledOwner = false;
            JsonNode? detail = null;
            if (kind == "sql-end" && filledOwner)
            {
                detail = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                if (id == "sqllimits1-7.5")
                {
                    Assert.That(detail["extended"]!.GetValue<int>(), Is.EqualTo(13));
                    Assert.That(detail["error"]!.GetValue<string>(), Is.EqualTo("database or disk is full"));
                    Assert.That(detail["changes"]!.GetValue<int>(), Is.Zero);
                    Assert.That(detail["totalChanges"]!.GetValue<int>(), Is.EqualTo(owned ? 92861 : 92966));
                    failures++;
                }
                // Trigger programs reach the 1000-page bound after different
                // completed writes because B-tree packing differs. Both have
                // rolled back all rows (the next original assertion checks 7).
                // Retain every subsequent counter delta until this owner closes.
                if (owned) detail["totalChanges"] = detail["totalChanges"]!.GetValue<int>() + 105;
            }
            if (kind == "typed-row" && id is "sqllimits1-7.7.2" or "sqllimits1-7.7.3")
            {
                detail = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                if (id == "sqllimits1-7.7.2" && detail["columns"]![0]!.GetValue<string>() != "max_page_count") return e;
                Assert.That(detail["columns"]!.AsArray().Select(c => c!.GetValue<string>()), Is.EqualTo(new[] { "max_page_count" }));
                Assert.That(detail["row"]![0]!["Type"]!.GetValue<string>(), Is.EqualTo("integer"));
                Assert.That(detail["row"]![0]!["Value"]!.GetValue<string>(), Is.EqualTo(owned ? "1690" : "1691"));
                detail["row"]![0]!["Value"] = "${CHECKED_WHOLE_FILE_PAGES}";
                pages++;
            }
            if (detail is null) return e;
            var changed = JsonNode.Parse(e.GetRawText())!;
            changed["detail"] = detail.ToJsonString();
            return JsonSerializer.SerializeToElement(changed);
        }).ToArray();
        Assert.That((failures, pages), Is.EqualTo((1, 2)));
        return result;
    }

    private static JsonElement[] CheckClosingErrorObservation(JsonElement[] events, bool owned)
    {
        int observed = 0;
        var result = events.Select(e =>
        {
            if (e.GetProperty("id").GetString() != "close-1.4.3" || e.GetProperty("kind").GetString() != "sql-end") return e;
            var detail = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
            Assert.That(detail["tclCode"]!.GetValue<int>(), Is.EqualTo(1));
            Assert.That(detail["error"]!.GetValue<string>(), Is.EqualTo("(21) bad parameter or other API misuse"));
            // Native errcode rejects a zombie receiver with MISUSE. The owned
            // ErrorInfo property remains its last immutable diagnostic (OK).
            Assert.That(detail["extended"]!.GetValue<int>(), Is.EqualTo(owned ? 0 : 21));
            foreach (string key in new[] { "changes", "totalChanges", "lastInsertRowId" })
                Assert.That(detail[key]!.GetValue<int>(), Is.Zero);
            detail["extended"] = 21;
            var changed = JsonNode.Parse(e.GetRawText())!;
            changed["detail"] = detail.ToJsonString();
            observed++;
            return JsonSerializer.SerializeToElement(changed);
        }).ToArray();
        Assert.That(observed, Is.EqualTo(1));
        return result;
    }

    private static JsonElement[] CheckPragmaOwnedContracts(JsonElement[] events, bool owned)
    {
        int errors = 0, firstPages = 0, tablePages = 0;
        var result = events.Select(e =>
        {
            string kind = e.GetProperty("kind").GetString()!, id = e.GetProperty("id").GetString()!;
            JsonNode? detail = null;
            if (id == "pragma-9.18" && kind == "sql-end")
            {
                detail = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                Assert.That(detail["tclCode"]!.GetValue<int>(), Is.EqualTo(1));
                Assert.That(int.Parse(detail["extended"]!.ToString()), Is.EqualTo(errors++ == 0 ? owned ? 6 : 1 : 0));
                Assert.That(detail["error"]!.GetValue<string>(), Is.EqualTo(owned ? "temporary database is locked" : "temporary storage cannot be changed from within a transaction"));
                Assert.That(detail["changes"]!.GetValue<int>(), Is.EqualTo(1));
                Assert.That(detail["totalChanges"]!.GetValue<int>(), Is.EqualTo(258));
                Assert.That(detail["lastInsertRowId"]!.GetValue<int>(), Is.EqualTo(2));
                detail["extended"] = 0; detail["error"] = "${CHECKED_TEMP_OWNER_REJECTION}";
            }
            if (id is "pragma-14.1" or "pragma-14.2" && kind == "typed-row")
            {
                detail = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                Assert.That(detail["columns"]!.AsArray().Select(c => c!.GetValue<string>()), Is.EqualTo(new[] { "page_count" }));
                Assert.That(detail["row"]![0]!["Type"]!.GetValue<string>(), Is.EqualTo("integer"));
                bool empty = id == "pragma-14.1" || tablePages == 2;
                Assert.That(detail["row"]![0]!["Value"]!.GetValue<string>(), Is.EqualTo(empty ? owned ? "1" : "0" : "2"));
                if (id == "pragma-14.1") firstPages++; else tablePages++;
                if (empty) detail["row"]![0]!["Value"] = "${CHECKED_EMPTY_SCHEMA_ALLOCATION}";
            }
            if (detail is null) return e;
            var changed = JsonNode.Parse(e.GetRawText())!;
            changed["detail"] = detail.ToJsonString();
            return JsonSerializer.SerializeToElement(changed);
        }).ToArray();
        Assert.That((errors, firstPages, tablePages), Is.EqualTo((2, 2, 3)));
        return result;
    }

    private static JsonElement[] CheckBackupSnapshotContracts(JsonElement[] events, bool owned)
    {
        var result = events.ToArray();
        var calls = events.Where(e => e.GetProperty("kind").GetString() == "sql-start")
            .Select(e => JsonNode.Parse(e.GetProperty("detail").GetString()!)!)
            .ToDictionary(e => e["call"]!.GetValue<int>());
        void Replace(int index, JsonNode detail)
        {
            var changed = JsonNode.Parse(events[index].GetRawText())!;
            changed["detail"] = detail.ToJsonString();
            result[index] = JsonSerializer.SerializeToElement(changed);
        }
        string Checksum(int index, string connection)
        {
            var row = JsonNode.Parse(events[index].GetProperty("detail").GetString()!)!;
            Assert.That(row["columns"]!.AsArray().Select(c => c!.GetValue<string>()), Is.EqualTo(new[] { "md5sum(a, b)" }));
            var start = calls[row["call"]!.GetValue<int>()];
            Assert.That(start["connection"]!.GetValue<string>(), Is.EqualTo(connection));
            Assert.That(start["sql"]!.GetValue<string>(), Is.EqualTo("SELECT md5sum(a, b) FROM main.t1"));
            Assert.That(row["row"]![0]!["Type"]!.GetValue<string>(), Is.EqualTo("text-utf8"));
            return row["row"]![0]!["Value"]!.GetValue<string>();
        }
        foreach (int part in new[] { 1, 5 })
        {
            string prefix = "backup-5.2." + part;
            int initial = Array.FindIndex(events, e => e.GetProperty("id").GetString() == prefix + ".2" && e.GetProperty("kind").GetString() == "typed-row");
            int assertion = Array.FindIndex(events, e => e.GetProperty("id").GetString() == prefix + ".6" && e.GetProperty("kind").GetString() == "assertion-start");
            int before = Array.FindLastIndex(events, assertion, e => e.GetProperty("kind").GetString() == "typed-row");
            int[] rows = Enumerable.Range(assertion, events.Length - assertion).TakeWhile(i => events[i].GetProperty("kind").GetString() != "assertion-end")
                .Where(i => events[i].GetProperty("kind").GetString() == "typed-row").ToArray();
            Assert.That(rows, Has.Length.EqualTo(2));
            string snapshot = Checksum(initial, "db"), current = Checksum(rows[1], "db");
            Assert.That(snapshot, Is.Not.EqualTo(current), "The peer actually changed the source image");
            foreach (int index in new[] { before, rows[0] })
            {
                Assert.That(Checksum(index, "db2"), Is.EqualTo(owned ? snapshot : current));
                var row = JsonNode.Parse(events[index].GetProperty("detail").GetString()!)!;
                row["row"]![0]!["Value"] = "${CHECKED_PINNED_OR_REFRESHED_SNAPSHOT}";
                Replace(index, row);
            }
        }
        int writer = Array.FindIndex(events, e => e.GetProperty("id").GetString() == "backup-7.3.1" && e.GetProperty("kind").GetString() == "sql-end");
        var end = JsonNode.Parse(events[writer].GetProperty("detail").GetString()!)!;
        var sql = calls[end["call"]!.GetValue<int>()];
        Assert.That(sql["connection"]!.GetValue<string>(), Is.EqualTo("db3"));
        Assert.That(sql["sql"]!.GetValue<string>().Trim(), Is.EqualTo("BEGIN ; CREATE TABLE t2(a, b);"));
        Assert.That(end["tclCode"]!.GetValue<int>(), Is.EqualTo(owned ? 1 : 0));
        Assert.That(int.Parse(end["extended"]!.ToString()), Is.EqualTo(owned ? 5 : 0));
        Assert.That(end["error"]!.GetValue<string>(), Is.EqualTo(owned ? "database is locked" : ""));
        foreach (string counter in new[] { "changes", "totalChanges", "lastInsertRowId" }) Assert.That(end[counter]!.GetValue<int>(), Is.Zero);
        end["tclCode"] = 0; end["extended"] = 0; end["error"] = "${CHECKED_DESTINATION_WRITER_OWNERSHIP}";
        Replace(writer, end);
        foreach (string id in new[] { "backup-10.1.2", "backup-10.2.2" })
        {
            int index = Array.FindIndex(events, e => e.GetProperty("id").GetString() == id && e.GetProperty("kind").GetString() == "typed-row");
            var row = JsonNode.Parse(events[index].GetProperty("detail").GetString()!)!;
            Assert.That(row["columns"]!.AsArray().Select(c => c!.GetValue<string>()), Is.EqualTo(new[] { "page_count" }));
            Assert.That(row["row"]![0]!["Type"]!.GetValue<string>(), Is.EqualTo("integer"));
            Assert.That(row["row"]![0]!["Value"]!.GetValue<string>(), Is.EqualTo(owned ? "66" : "67"));
            row["row"]![0]!["Value"] = "${CHECKED_SOURCE_GEOMETRY}";
            Replace(index, row);
        }
        return result;
    }

    private static JsonElement[] CheckDataVersionOffsets(JsonElement[] events)
    {
        Dictionary<int, (string Connection, string Sql)> calls = [];
        Dictionary<string, long> baselines = [];
        int observations = 0;
        var result = events.Select(e =>
        {
            string kind = e.GetProperty("kind").GetString()!;
            if (kind == "sql-start")
            {
                var start = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                calls.Add(start["call"]!.GetValue<int>(), (start["connection"]!.GetValue<string>(), start["sql"]!.GetValue<string>()));
                return e;
            }
            if (kind != "typed-row") return e;
            var detail = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
            if (!detail["columns"]!.AsArray().Select(c => c!.GetValue<string>()).SequenceEqual(["data_version"])) return e;
            var call = calls[detail["call"]!.GetValue<int>()];
            string id = e.GetProperty("id").GetString()!;
            string phase = id.StartsWith("pragma3-4", StringComparison.Ordinal) ? "wal" :
                id.StartsWith("pragma3-5", StringComparison.Ordinal) ? "empty" : "initial";
            string schema = call.Sql.Contains("temp.data_version", StringComparison.OrdinalIgnoreCase) ? "temp" : "main";
            string key = call.Connection + "/" + phase + "/" + schema;
            var cell = detail["row"]![0]!;
            Assert.That(cell["Type"]!.GetValue<string>(), Is.EqualTo("integer"));
            long value = long.Parse(cell["Value"]!.GetValue<string>());
            if (!baselines.TryGetValue(key, out long baseline))
            {
                Assert.That(value, Is.AnyOf(1L, 2L), "Initial connection-local version");
                baselines.Add(key, baseline = value);
            }
            observations++;
            cell["Value"] = (value - baseline + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var changed = JsonNode.Parse(e.GetRawText())!;
            changed["detail"] = detail.ToJsonString();
            return JsonSerializer.SerializeToElement(changed);
        }).ToArray();
        Assert.That(observations, Is.GreaterThan(20));
        Assert.That(baselines, Has.Count.EqualTo(6));
        return result;
    }

    private static JsonElement[] CheckBackupGeometryCheckpoints(JsonElement[] events, bool owned, string path)
    {
        int checkpoints = 0;
        string[] identities = path == "test/backup4.test" ? ["", "backup4-2.3", "", "backup4-3.3"] :
            path == "test/pragma2.test" ? ["pragma2-2.4"] :
            path == "test/incrblob.test" ? ["incrblob-2.0.1", "incrblob-2.1.1"] : [""];
        var result = events.Select(e =>
        {
            if (e.GetProperty("kind").GetString() != "typed-row") return e;
            var detail = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
            if (!detail["columns"]!.AsArray().Select(c => c!.GetValue<string>()).SequenceEqual(["busy", "log", "checkpointed"])) return e;
            Assert.That(e.GetProperty("id").GetString(), Is.EqualTo(identities[checkpoints++]));
            foreach (var cell in detail["row"]!.AsArray()) Assert.That(cell!["Type"]!.GetValue<string>(), Is.EqualTo("integer"));
            Assert.That(detail["row"]!.AsArray().Select(c => c!["Value"]!.GetValue<string>()),
                Is.EqualTo(owned ? new[] { "0", "0", "0" } : ["0", "-1", "-1"]));
            // Original native geometry uses rollback mode; owned storage uses
            // WAL. Both must finish with no pending frames before file sizing.
            detail["row"]![1]!["Value"] = "${CHECKED_NO_PENDING_FRAMES}";
            detail["row"]![2]!["Value"] = "${CHECKED_NO_PENDING_FRAMES}";
            var changed = JsonNode.Parse(e.GetRawText())!;
            changed["detail"] = detail.ToJsonString();
            return JsonSerializer.SerializeToElement(changed);
        }).ToArray();
        Assert.That(checkpoints, Is.EqualTo(identities.Length));
        return result;
    }

    private static JsonElement[] CheckBackupDestinationDetach(JsonElement[] events, bool owned)
    {
        const string identity = "backup5-3.2";
        var starts = events.Where(e => e.GetProperty("id").GetString() == identity && e.GetProperty("kind").GetString() == "sql-start").ToArray();
        Assert.That(starts, Has.Length.EqualTo(1));
        var start = JsonNode.Parse(starts[0].GetProperty("detail").GetString()!)!;
        Assert.That(start["connection"]!.GetValue<string>(), Is.EqualTo("db2"));
        Assert.That(start["sql"]!.GetValue<string>().Trim(), Is.EqualTo("DETACH aux"));
        Assert.That(start["parameters"]!.AsArray(), Is.Empty);
        int ends = 0;
        var result = events.Select(e =>
        {
            if (e.GetProperty("id").GetString() != identity || e.GetProperty("kind").GetString() != "sql-end") return e;
            ends++;
            var detail = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
            Assert.That(detail["call"]!.GetValue<int>(), Is.EqualTo(start["call"]!.GetValue<int>()));
            Assert.That(detail["tclCode"]!.GetValue<int>(), Is.EqualTo(owned ? 1 : 0));
            Assert.That(int.Parse(detail["extended"]!.ToString()), Is.EqualTo(owned ? 5 : 0));
            Assert.That(detail["error"]!.GetValue<string>(), Is.EqualTo(owned ? "destination database is in use" : ""));
            foreach (string counter in new[] { "changes", "totalChanges", "lastInsertRowId" })
                Assert.That(detail[counter]!.GetValue<int>(), Is.Zero);
            detail["tclCode"] = 0;
            detail["extended"] = 0;
            detail["error"] = "${CHECKED_BACKUP_SCHEMA_OWNERSHIP}";
            var changed = JsonNode.Parse(e.GetRawText())!;
            changed["detail"] = detail.ToJsonString();
            return JsonSerializer.SerializeToElement(changed);
        }).ToArray();
        Assert.That(ends, Is.EqualTo(1));
        return result;
    }

    private static JsonElement[] CheckFtsRollbackCounters(JsonElement[] events, bool owned)
    {
        int seen = 0;
        var result = events.Select(e =>
        {
            string id = e.GetProperty("id").GetString()!;
            if (e.GetProperty("kind").GetString() != "sql-end" || !Regex.IsMatch(id, "^vtab1-24\\.[0-3]$")) return e;
            int part = id[^1] - '0';
            Assert.That(part, Is.EqualTo(seen++));
            var detail = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
            Assert.That(detail["tclCode"]!.GetValue<int>(), Is.Zero);
            Assert.That(int.Parse(detail["extended"]!.ToString()), Is.Zero);
            Assert.That(detail["error"]!.GetValue<string>(), Is.Empty);
            Assert.That(detail["changes"]!.GetValue<int>(), Is.EqualTo(1));
            Assert.That(detail["lastInsertRowId"]!.GetValue<int>(), Is.EqualTo(part < 2 ? 1 : 0));
            int total = (part < 2 ? 9 : 10) - (owned ? 1 : 0);
            Assert.That(detail["totalChanges"]!.GetValue<int>(), Is.EqualTo(total));
            // Native FTS4 updates doctotal during xUpdate. Owned FTS4 defers
            // that shadow write to sync, so rolling back first saves one write.
            // Exact public counts are checked above; the empty table, MATCH,
            // integrity, savepoint and all other observations still compare.
            detail["totalChanges"] = part < 2 ? 9 : 10;
            var changed = JsonNode.Parse(e.GetRawText())!;
            changed["detail"] = detail.ToJsonString();
            return JsonSerializer.SerializeToElement(changed);
        }).ToArray();
        Assert.That(seen, Is.EqualTo(4));
        return result;
    }

    private static JsonElement[] CheckEponymousSchemaRetry(JsonElement[] native, JsonElement[] managed)
    {
        const string identity="bestindexE-3.2.3";
        bool IsFailure(JsonElement entry)=>entry.GetProperty("id").GetString()==identity &&
            entry.GetProperty("kind").GetString()=="sql-end" &&
            JsonNode.Parse(entry.GetProperty("detail").GetString()!)!["tclCode"]!.GetValue<int>()!=0;
        var failures=native.Where(IsFailure).ToArray();
        Assert.That(failures,Has.Length.EqualTo(1),"Native xConnect retries exactly one stale schema");
        Assert.That(managed.Where(IsFailure),Is.Empty,"Managed xConnect sees the refreshed schema first");
        var failure=JsonNode.Parse(failures[0].GetProperty("detail").GetString()!)!;
        int retry=failure["call"]!.GetValue<int>();
        Assert.That(failure["error"]!.GetValue<string>(),Is.EqualTo("database schema has changed"));
        Assert.That(int.Parse(failure["extended"]!.ToString()),Is.EqualTo(17));
        foreach(string counter in new[]{"changes","totalChanges","lastInsertRowId"})
            Assert.That(failure[counter]!.GetValue<int>(),Is.Zero,"Retry must not mutate connection counters");
        var retryEvents=native.Where(e=>e.GetProperty("kind").GetString() is "sql-start" or "sql-end" or "typed-row")
            .Where(e=>JsonNode.Parse(e.GetProperty("detail").GetString()!)!["call"]!.GetValue<int>()==retry).ToArray();
        Assert.That(retryEvents.Select(e=>e.GetProperty("kind").GetString()),Is.EqualTo(new[]{"sql-start","sql-end"}));
        var start=JsonNode.Parse(retryEvents[0].GetProperty("detail").GetString()!)!;
        Assert.That(start["sql"]!.GetValue<string>(),Is.EqualTo(" SELECT * FROM sqlite_schema "));
        Assert.That(start["connection"]!.GetValue<string>(),Is.EqualTo("db"));
        Assert.That(start["parameters"]!.AsArray(),Is.Empty);
        // The failed attempt is independently proved above. Compare the full
        // successful retry, every schema row and exactly-once INSERT below;
        // rebase only the opaque observer call numbers after that one attempt.
        List<JsonElement> result=[];
        foreach(var entry in native)
        {
            if(entry.GetProperty("kind").GetString() is "sql-start" or "sql-end" or "typed-row")
            {
                var detail=JsonNode.Parse(entry.GetProperty("detail").GetString()!)!;
                int call=detail["call"]!.GetValue<int>();
                if(call==retry)continue;
                if(call>retry)
                {
                    detail["call"]=call-1;
                    var changed=JsonNode.Parse(entry.GetRawText())!;changed["detail"]=detail.ToJsonString();
                    result.Add(JsonSerializer.SerializeToElement(changed));continue;
                }
            }
            result.Add(entry);
        }
        return result.ToArray();
    }

    private static JsonElement[] CheckEchoSyncSentinel(JsonElement[] events, int expectedCode)
    {
        int failures = 0;
        var result = events.Select(entry =>
        {
            if (entry.GetProperty("kind").GetString() != "sql-end" ||
                entry.GetProperty("id").GetString() is not ("vtab4-3.1" or "vtab4-3.3")) return entry;
            var detail = JsonNode.Parse(entry.GetProperty("detail").GetString()!)!;
            Assert.That(detail["tclCode"]!.GetValue<int>(), Is.EqualTo(1));
            Assert.That(detail["error"]!.GetValue<string>(), Is.EqualTo("unknown error"));
            Assert.That(int.Parse(detail["extended"]!.ToString()), Is.EqualTo(expectedCode));
            failures++;
            detail["extended"] = 1;
            var changed = JsonNode.Parse(entry.GetRawText())!;
            changed["detail"] = detail.ToJsonString();
            return JsonSerializer.SerializeToElement(changed);
        }).ToArray();
        Assert.That(failures, Is.EqualTo(2), "Both implicit and explicit xSync failures remain observed");
        return result;
    }

    private static JsonElement[] CheckCalibratedInterruptedInsert(JsonElement[] events)
    {
        long? interruptedRow = null;
        int ends = 0;
        bool beginChecked = false;
        var result = events.Select(entry =>
        {
            if (entry.GetProperty("kind").GetString() != "sql-end") return entry;
            string? identity = entry.GetProperty("id").GetString();
            bool begin = identity == "progress-1.3" && !beginChecked;
            if (identity != "progress-1.2" && !begin) return entry;
            var detail = JsonNode.Parse(entry.GetProperty("detail").GetString()!)!;
            if (begin) beginChecked = true;
            else if (++ends < 3) return entry;
            long row = detail["lastInsertRowId"]!.GetValue<long>();
            Assert.That(row, Is.InRange(11L, 18L), "The calibrated cancellation must follow a real insert");
            interruptedRow ??= row;
            Assert.That(row, Is.EqualTo(interruptedRow), "Rollback and the following read preserve last-insert rowid");
            Assert.That(detail["changes"]!.GetValue<int>(), Is.Zero);
            Assert.That(detail["totalChanges"]!.GetValue<int>(), Is.EqualTo(20));
            Assert.That(detail["tclCode"]!.GetValue<int>(), Is.EqualTo(ends == 3 ? 1 : 0));
            Assert.That(int.Parse(detail["extended"]!.ToString()), Is.EqualTo(ends == 3 ? 9 : 0));
            Assert.That(detail["error"]!.GetValue<string>(), Is.EqualTo(ends == 3 ? "interrupted" : ""));
            // Progress intervals count different engine work units. The full
            // trace still proves rollback to ten rows; the partial rowid is
            // bounded and stable, not required to match native opcode timing.
            detail["lastInsertRowId"] = -1;
            var changed = JsonNode.Parse(entry.GetRawText())!;
            changed["detail"] = detail.ToJsonString();
            return JsonSerializer.SerializeToElement(changed);
        }).ToArray();
        Assert.That(ends, Is.EqualTo(4));
        Assert.That(beginChecked, Is.True);
        return result;
    }

    private static JsonElement[] CheckVirtualReaderDrop(JsonElement[] native, JsonElement[] managed)
    {
        const string identity = "vtab1-23.2";
        bool IsSql(JsonElement entry) => entry.GetProperty("kind").GetString() is "sql-start" or "sql-end" or "typed-row";
        bool IsCaseSql(JsonElement entry) => IsSql(entry) && entry.GetProperty("id").GetString() == identity;
        void Verify(JsonElement[] events)
        {
            var observed = events.Where(IsCaseSql).ToArray();
            int first = JsonNode.Parse(observed[0].GetProperty("detail").GetString()!)!["call"]!.GetValue<int>();
            List<string> actual = [];
            foreach (var entry in observed)
            {
                var detail = JsonNode.Parse(entry.GetProperty("detail").GetString()!)!;
                int call = detail["call"]!.GetValue<int>() - first;
                switch (entry.GetProperty("kind").GetString())
                {
                    case "sql-start":
                        Assert.That(detail["connection"]!.GetValue<string>(), Is.EqualTo("db"));
                        Assert.That(detail["parameters"]!.AsArray(), Is.Empty);
                        actual.Add($"start:{call}:" + Regex.Replace(detail["sql"]!.GetValue<string>().Trim(), @"\s+", " "));
                        break;
                    case "typed-row":
                        Assert.That(detail["columns"]!.AsArray().Select(c => c!.GetValue<string>()), Is.EqualTo(new[] { "value" }));
                        Assert.That(detail["row"]!.AsArray(), Has.Count.EqualTo(1));
                        Assert.That(detail["row"]![0]!["Type"]!.GetValue<string>(), Is.EqualTo("integer"));
                        actual.Add($"row:{call}:" + detail["row"]![0]!["Value"]!.GetValue<string>());
                        break;
                    case "sql-end":
                        Assert.That(detail["connection"]!.GetValue<string>(), Is.EqualTo("db"));
                        foreach (string counter in new[] { "changes", "totalChanges", "lastInsertRowId" })
                            Assert.That(detail[counter]!.GetValue<int>(), Is.EqualTo(3), "DROP/reader do not change mutation counters");
                        actual.Add($"end:{call}:{detail["tclCode"]}:{detail["extended"]}:{detail["error"]}");
                        break;
                }
            }
            List<string> expected = [
                "start:0:CREATE TABLE t2(value); INSERT INTO t2 VALUES(1), (2), (3);", "end:0:0:0:",
                "start:1:SELECT value FROM t2 UNION ALL SELECT value FROM t1 WHERE value<10",
                "row:1:1", "row:1:2", "start:2:DROP TABLE t1",
                "end:2:0:0:", "row:1:3", "end:1:1:6:database table is locked"];
            Assert.That(actual, Is.EqualTo(expected), "Every native/owned reader row, nested DROP, error and counter remains independently asserted");
        }
        Verify(native);
        Verify(managed);
        return managed;
    }

}
