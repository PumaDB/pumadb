using System.Text.Json;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19"), Category("M19Storage")]
internal sealed class M19SystemCallBoundaryTests
{
    [Test]
    public void NativeLockFailuresReturnOnceAndMetadataErrorsPreserveTheirOrigin()
    {
        // The isolated worker redirects only the engine assembly's imports.
        // Exercise both main and SHM byte ranges before any WAL retry policy.
        if (OperatingSystem.IsWindows()) Assert.Ignore("This fixture injects actual POSIX fcntl/fstat failures; Windows owns separate Win32 controls.");
        string script = """
            foreach offset {1073741824 120} {
              foreach persistent {0 1} {
                foreach action {try query external unlock} {
                  foreach {errno primary} {35 5 60 5 16 5 4 5 77 5 13 5 1 3 11 10 12 10} {
                    set expected $primary
                    if {$primary==10} {
                      switch $action {
                        query {set expected 3594}
                        unlock {set expected 2058}
                        default {set expected 3850}
                      }
                    }
                    do_test native-lock.$offset.$persistent.$action.$errno {
                      set result [m19_request [__m19_json one {SELECT json_object(
                        'op','storage-system-boundary','db','','action',$action,
                        'offset',CAST($offset AS INTEGER),'error',CAST($errno AS INTEGER),
                        'persistent',json(iif($persistent,'true','false')))}]]
                      list [m19_field $result {$.observedCode}] [m19_field $result {$.nativeError}] \
                        [m19_field $result {$.visited}] [m19_field $result {$.hits}] [m19_field $result {$.recovered}]
                    } [list $expected $errno 1 1 1]
                  }
                }
              }
            }
            foreach action {open size} {
              foreach persistent {0 1} {
                foreach errno {12 84} {
                  do_test native-fstat.$action.$persistent.$errno {
                    set result [m19_request [__m19_json one {SELECT json_object(
                      'op','storage-system-boundary','db','','action',$action,'offset',1073741824,
                      'error',CAST($errno AS INTEGER),'persistent',json(iif($persistent,'true','false')))}]]
                    list [m19_field $result {$.observedCode}] [m19_field $result {$.nativeError}] \
                      [m19_field $result {$.visited}] [m19_field $result {$.hits}] [m19_field $result {$.recovered}]
                  } [list 1802 $errno 1 1 1]
                }
              }
            }
            finish_test
            """;
        if (OperatingSystem.IsLinux())
            script = script.Replace("35 5 60 5 16 5 4 5 77 5 13 5 1 3 11 10 12 10",
                "11 5 110 5 16 5 4 5 37 5 13 5 1 3 35 10 12 10", StringComparison.Ordinal)
                .Replace("foreach errno {12 84}", "foreach errno {12 75}", StringComparison.Ordinal);
        JsonElement[] events = M19TclAdapterTests.Run(script, "puma", sourceFileName: "sysfault.test", timeoutSeconds: 20);
        Assert.That(events.Count(e => e.GetProperty("kind").GetString() == "assertion-end"), Is.EqualTo(152));
    }
}
