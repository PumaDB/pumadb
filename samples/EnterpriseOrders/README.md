# EnterpriseOrders

Follow Schema, OrderService, Reports and Outbox. Reserve inventory, ship, invoice, pay and cancel with optimistic versions and idempotency keys. Roll back an entire multi-line order on insufficient stock. A local inbox demonstrates durable deduplication; it does not promise exactly-once delivery to an external service. No external messages are sent.

Uses the current public `PumaDB.Api` API on macOS arm64, Windows x64 and Linux x64.
Requires the SDK pinned in [global.json](../../global.json). macOS/Linux also build
the existing native OS shim with clang/cc; Windows uses its native OS calls directly.
The sample has no NuGet, native SQLite, ADO.NET or ORM dependency. It references the
engine project and shares only [small source helpers](../Shared/) with other samples.

```sh
dotnet run --project samples/EnterpriseOrders/EnterpriseOrders.csproj -c Release
```

Default execution creates and removes a private temporary directory. To retain its
synthetic data, select an empty directory on first use:

```sh
dotnet run --project samples/EnterpriseOrders/EnterpriseOrders.csproj -c Release -- --data-dir "artifacts/sample data/EnterpriseOrders"
dotnet run --project samples/EnterpriseOrders/EnterpriseOrders.csproj -c Release -- --data-dir "artifacts/sample data/EnterpriseOrders" --reset --durability normal
```

Default durability is WAL/FULL; `--durability normal` explicitly selects WAL/NORMAL
for file operations. Memory-only operations retain their own semantics. `--help`
lists commands. Unknown/incomplete arguments return 1. A marker rejects unrelated or
other-sample directories; reset removes only the known database files/sidecars, keeping
other files. Do not run two instances in the same directory. Demo data is synthetic,
not an importer for user databases.

Additional commands: `day`, `report`, `backup`, `migrate`, `settle`, `cancel-pending`, `dispatch`, `reserve-day`, `ship-first`, `pay-first`, `cancel-second`. Use the same `--data-dir` to retain state.

Expected default demo output (object property order is irrelevant):

```json
{
  "report": {
    "orders": [
      [
        1,
        "shipped",
        2500,
        2
      ],
      [
        2,
        "cancelled",
        750,
        2
      ],
      [
        3,
        "reserved",
        3750,
        1
      ]
    ],
    "stock": [
      [
        1,
        18,
        3,
        15
      ],
      [
        2,
        10,
        0,
        10
      ]
    ],
    "outstanding": [
      [
        1,
        1000
      ]
    ],
    "customers": [
      [
        "Acme Workshop",
        2,
        6250
      ],
      [
        "Northwind Repairs",
        1,
        0
      ]
    ],
    "shipments": [
      [
        1,
        "2026-01-02T12:00:00Z",
        1
      ]
    ],
    "reorder": [],
    "audit": 6,
    "delivered": 6,
    "pending": 0,
    "invariants": [
      [
        1,
        0,
        0
      ],
      [
        2,
        0,
        0
      ]
    ],
    "foreignKeys": [],
    "version": 2
  },
  "rejected": [
    "insufficient",
    "duplicate-input",
    "stale-version",
    "overpayment",
    "invalid-transition"
  ]
}
```

The [dedicated sample tests](../../tests/PumaDB.SamplesTests/README.md) launch this
actual executable, check the expected output and applicable reopened file contents.
See [porting decisions](../PORTING.md) for unavailable alternative-provider features.
