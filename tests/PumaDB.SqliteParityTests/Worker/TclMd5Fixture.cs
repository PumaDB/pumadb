using System.Security.Cryptography;
using PumaDB.Api;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private void RegisterTestMd5Sum(string database)
    {
        var key = (database, "md5sum", -1);
        _callbacks.TryGetValue(key, out var previous);
        _callbacks[key] = _databases[database].RegisterAggregate("md5sum", -1, () => new TestMd5Sum());
        previous?.Dispose();
        Send(new { kind = "result", code = 0 });
    }

    // test_md5.c hashes the concatenated sqlite3_value_text() bytes, stopping
    // at the first NUL in each argument. NULL contributes no bytes.
    private sealed class TestMd5Sum : AggregateFunction
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        private bool _initialized;

        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments)
        {
            _initialized |= arguments.Length != 0;
            foreach (var argument in arguments)
            {
                if (argument.Type == StorageClass.Null) continue;
                ReadOnlySpan<byte> bytes = argument.Cast(Affinity.Text, TextEncoding.Utf8).Bytes;
                int nul = bytes.IndexOf((byte)0);
                _hash.AppendData(nul < 0 ? bytes : bytes[..nul]);
            }
        }

        public override void Finish(FunctionContext context)
            // test_md5.c leaves its all-zero context uninitialized if no
            // argument-bearing step ran; MD5Final then hashes with a zero IV.
            => context.SetText(_initialized ? Convert.ToHexStringLower(_hash.GetHashAndReset())
                : "b0e641c998cc3eae6fa2f8726d98cddd");

        public override void Dispose() => _hash.Dispose();
    }
}
