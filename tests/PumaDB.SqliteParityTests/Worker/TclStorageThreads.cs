using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private readonly Dictionary<string, StorageThread> _storageThreads = [];

    private void StorageThreadCommand(JsonElement request)
    {
        string operation = request.GetProperty("method").GetString()!;
        string name = request.GetProperty("thread").GetString()!;
        string argument = request.GetProperty("argument").GetString()!;
        if (name != "*" && (name.Length != 1 || name[0] is < 'A' or > 'Z'))
            throw new InvalidDataException("Invalid original thread identity");
        if (operation == "create")
        {
            string path = Path.GetFullPath(argument, _root);
            if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidDataException("Thread database escapes the fixture");
            var owner = new StorageThread(name);
            try
            {
                owner.Invoke(() =>
                {
                    owner.Database = Database.Open(path, new() { ForeignKeys = false, RecursiveTriggers = false,
                        Storage = new() { PageSize = 1024, PowerSafeOverwrite = SchedulePowerSafeOverwrite, Durability =
                            Environment.GetEnvironmentVariable("M19_SCHEDULE_DURABILITY") == "Full" ? Durability.Full : Durability.Normal } });
                    return 0;
                });
                _storageThreads.Add(name, owner);
            }
            catch { owner.Dispose(); throw; }
        }
        else if (operation == "halt")
        {
            foreach (string key in name == "*" ? _storageThreads.Keys.ToArray() : [name])
            {
                var owner = _storageThreads[key];
                owner.Dispose();
                _storageThreads.Remove(key);
            }
            Send(new { kind = "result", code = 0, value = "", liveThreads = _storageThreads.Count });
            return;
        }
        else if (operation == "swap")
        {
            var first = _storageThreads[name];
            var second = _storageThreads[argument];
            if (ReferenceEquals(first, second)) throw new InvalidDataException("Cannot swap the same owner");
            var a = first.Invoke(() => first.Statement is null ? first.Database : throw new InvalidDataException("Swap requires idle statements"));
            var b = second.Invoke(() => second.Statement is null ? second.Database : throw new InvalidDataException("Swap requires idle statements"));
            first.Invoke(() => { first.Database = b; return 0; });
            second.Invoke(() => { second.Database = a; return 0; });
            Send(new { kind = "result", code = 0, value = "", firstThread = first.ThreadId, secondThread = second.ThreadId,
                beforeFirst = RuntimeHelpers.GetHashCode(a!), beforeSecond = RuntimeHelpers.GetHashCode(b!),
                afterFirst = first.Invoke(() => RuntimeHelpers.GetHashCode(first.Database!)),
                afterSecond = second.Invoke(() => RuntimeHelpers.GetHashCode(second.Database!)) });
            return;
        }
        var thread = _storageThreads[name];
        string result = thread.Invoke(() => thread.Command(operation, argument));
        Send(new { kind = "result", code = 0, value = result, threadId = thread.ThreadId,
            leaderThreadId = Environment.CurrentManagedThreadId,
            owner = thread.Invoke(() => RuntimeHelpers.GetHashCode(thread.Database!)) });
    }

    // test4.c acknowledges each operation before exposing its result. Keep
    // dedicated threads and live prepared statements; queues replace spinning.
    private sealed class StorageThread : IDisposable
    {
        private readonly BlockingCollection<Action> _commands = new();
        private readonly Thread _thread;
        private Exception? _closeError;
        internal Database? Database;
        internal Statement? Statement;
        private ResultCode _result;
        private string[] _values = [], _names = [];
        internal int ThreadId => _thread.ManagedThreadId;

        internal StorageThread(string name)
        {
            _thread = new(() =>
            {
                try { foreach (Action command in _commands.GetConsumingEnumerable()) command(); }
                finally
                {
                    try { Statement?.Dispose(); Database?.Dispose(); }
                    catch (Exception error) { _closeError = error; }
                }
            }) { IsBackground = true, Name = "M19 storage " + name };
            _thread.Start();
        }

        internal T Invoke<T>(Func<T> action)
        {
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            _commands.Add(() =>
            {
                try { completion.SetResult(action()); }
                catch (Exception error) { completion.SetException(error); }
            });
            return completion.Task.WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
        }

        internal string Command(string operation, string argument)
        {
            if (Environment.CurrentManagedThreadId != ThreadId) throw new InvalidOperationException("Thread operation ran on its leader");
            switch (operation)
            {
                case "create": case "wait": return "";
                case "compile":
                    Statement?.Dispose();
                    var prepared = Database!.Prepare(argument);
                    Statement = prepared.Statement; _result = prepared.Code;
                    return "";
                case "step":
                    _result = Statement?.Step() ?? ResultCode.Error;
                    if (_result == ResultCode.Row)
                    {
                        _values = Enumerable.Range(0, Statement!.ColumnCount).Select(Statement.GetText).ToArray();
                        _names = Enumerable.Range(0, Statement.ColumnCount).Select(Statement.GetColumnName).ToArray();
                    }
                    return "";
                case "finalize":
                    _result = Statement?.FinalizeStatement() ?? ResultCode.Error;
                    Statement = null; return "";
                case "result": return ((int)_result).ToString(CultureInfo.InvariantCulture);
                case "argc": return _values.Length.ToString(CultureInfo.InvariantCulture);
                case "argv": return _values[int.Parse(argument, CultureInfo.InvariantCulture)];
                case "colname": return _names[int.Parse(argument, CultureInfo.InvariantCulture)];
                default: throw new InvalidDataException("Unreviewed thread operation");
            }
        }

        public void Dispose()
        {
            _commands.CompleteAdding();
            if (!_thread.Join(TimeSpan.FromSeconds(10))) throw new TimeoutException("Storage thread did not terminate");
            _commands.Dispose();
            if (_closeError is not null) throw new InvalidOperationException("Storage thread cleanup failed", _closeError);
        }
    }
}
