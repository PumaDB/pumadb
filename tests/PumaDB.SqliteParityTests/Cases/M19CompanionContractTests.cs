using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, Category("SqliteParity"), Category("M19Reconciliation")]
internal sealed class M19CompanionContractTests
{
    [TestCase("Normal"), TestCase("Full")]
    public void CampaignCountsActualRawBtreeAndBackupFilesBeforeCleanup(string mode)
    {
        const string fixture = """
            proc observed {field} {
              set status [m19_request {{"op":"campaign-status","db":""}}]
              m19_field $status \$.$field
            }
            db eval {CREATE TABLE t(a);INSERT INTO t VALUES(1)}
            db close
            do_test no_normal_files {observed files} 0
            set raw [sqlite3_open test.db]
            do_test raw_files_are_live {expr {[observed files]>0}} 1
            sqlite3_close $raw
            do_test raw_files_are_closed {observed files} 0
            set ::m19_source [file join [file dirname $::m19_source] types.test]
            set bt [btree_open test.db 10]
            do_test btree_files_are_live {expr {[observed files]>0}} 1
            btree_close $bt
            do_test btree_files_are_closed {observed files} 0
            sqlite3 db test.db
            set before [observed openedFiles]
            db backup copy.db
            do_test backup_file_was_observed {expr {[observed openedFiles]>$before}} 1
            db close
            do_test backup_files_are_closed {observed files} 0
            finish_test
            """;
        var events = M19TclAdapterTests.Run(fixture, "puma", durability: mode, campaign: "mallocAll");
        Assert.That(M19OriginalSchedule.Assertions(events), Has.Count.EqualTo(7));
    }

    [Test]
    public void CompanionComparisonRejectsLostOuterOrderingAndDuplicateRows()
    {
        Cell[][] expected = [[Cell.From(1L)], [Cell.From(2L)]];
        Cell[][] reversed = [expected[1], expected[0]];
        Assert.Throws<ParityMismatch>(() => SpeedCorpus.CompareResults(
            "SELECT 1 UNION ALL SELECT 2 ORDER BY 1", expected, reversed));
        SpeedCorpus.CompareResults("SELECT * FROM (SELECT 1 ORDER BY 1)", expected, reversed);
        SpeedCorpus.CompareResults("SELECT 'order by', \"order\" /* ORDER BY 1 */", expected, reversed);
        Assert.Throws<ParityMismatch>(() => SpeedCorpus.CompareResults(
            "SELECT x FROM t", expected, [expected[0], expected[0]]));
    }
}
