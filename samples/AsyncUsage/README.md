# Async API

Run `dotnet run --project samples/AsyncUsage`.

This in-memory example uses the optional `PumaDB.Async` library to demonstrate a
bounded executor, an explicitly owned transaction, a prepared parameter batch,
owned streaming rows, and strict close with an outstanding child. Dispose children
before their connection, then dispose a custom executor after all its connections.

Awaiting keeps the caller responsive while a worker runs the synchronous engine.
Batching reduces scheduling overhead. Cancellation requests interruption and waits
for cleanup; inspect the result's `Effects` before retrying a write.

See [the async API contract](../../docs/design/async-api.md). This sample's new async
path is qualified locally on macOS; Windows/Linux async qualification remains open.
