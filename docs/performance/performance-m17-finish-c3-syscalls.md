# M17.12: public VFS calls and actual kernel counters

This is an instrumented attribution experiment, not a replacement for the clean ten-case VFS family.
Each row contains seven alternating native/managed samples after three warmups.
The Darwin `PROC_PIDTASKINFO` counters observe Unix/Mach syscalls for this process only.
They include the observer boundary and any runtime activity, and do not identify individual syscall names.
The empty window is retained without subtracting it. Source inspection and external-owner tests
provide the separate evidence identifying pending-byte `fcntl` calls.

Native calls are forwarding `xLock`/`xUnlock` dispatches. Managed calls are observed public
`TryLock`/`Unlock`/`TryLockDatabaseShared` dispatches, not inferred kernel calls.

| Engine | Scenario | Operations | Native lock / unlock | Managed generic / unlock / database | Native Unix calls (range) | Managed Unix calls (range) | Native / managed Mach calls (range) | Native / managed diagnostic ns/op | Managed allocation B/sample (range) |
|---|---|---:|---|---|---|---|---|---|---|
| baseline | empty_counter_control | 0 | 0–0 / 0–0 | 0–0 / 0–0 / 0–0 | 1–1 | 1–1 | 0–0 / 0–0 | n/a | 64–64 |
| baseline | shared_lock_unlock | 20000 | 20000–20000 / 20000–20000 | 40000–40000 / 40000–40000 / 0–0 | 80001–80001 | 80001–80001 | 0–0 / 0–0 | 902.04 / 989.81 | 64–64 |
| baseline | already_held_shared_lock | 20000 | 20000–20000 / 0–0 | 20000–20000 / 0–0 / 0–0 | 1–1 | 1–1 | 0–0 / 0–0 | 1.11 / 2.63 | 64–64 |
| baseline | shared_owner_churn | 20000 | 20000–20000 / 20000–20000 | 40000–40000 / 40000–40000 / 0–0 | 1–1 | 40001–40001 | 0–0 / 0–0 | 9.37 / 518.35 | 64–64 |
| baseline | database_already_held_shared_lock | 20000 | 20000–20000 / 0–0 | 0–0 / 0–0 / 20000–20000 | 1–1 | 1–1 | 0–0 / 0–0 | 1.11 / 1.55 | 64–64 |
| baseline | database_shared_owner_churn | 20000 | 20000–20000 / 20000–20000 | 0–0 / 20000–20000 / 20000–20000 | 1–1 | 1–1 | 0–0 / 0–0 | 9.14 / 15.96 | 64–64 |
| baseline | database_shared_lock_unlock | 20000 | 20000–20000 / 20000–20000 | 0–0 / 20000–20000 / 20000–20000 | 80001–80001 | 80001–80001 | 0–0 / 0–0 | 906.94 / 980.64 | 64–64 |
| current | empty_counter_control | 0 | 0–0 / 0–0 | 0–0 / 0–0 / 0–0 | 1–1 | 1–1 | 0–0 / 0–0 | n/a | 64–64 |
| current | shared_lock_unlock | 20000 | 20000–20000 / 20000–20000 | 40000–40000 / 40000–40000 / 0–0 | 80001–80001 | 80001–80001 | 0–0 / 0–0 | 904.17 / 991.61 | 64–64 |
| current | already_held_shared_lock | 20000 | 20000–20000 / 0–0 | 20000–20000 / 0–0 / 0–0 | 1–1 | 1–1 | 0–0 / 0–0 | 1.11 / 1.55 | 64–64 |
| current | shared_owner_churn | 20000 | 20000–20000 / 20000–20000 | 40000–40000 / 40000–40000 / 0–0 | 1–1 | 40001–40001 | 0–0 / 0–0 | 9.35 / 503.03 | 64–64 |
| current | database_already_held_shared_lock | 20000 | 20000–20000 / 0–0 | 0–0 / 0–0 / 20000–20000 | 1–1 | 1–1 | 0–0 / 0–0 | 1.11 / 1.55 | 64–64 |
| current | database_shared_owner_churn | 20000 | 20000–20000 / 20000–20000 | 0–0 / 20000–20000 / 20000–20000 | 1–1 | 1–1 | 0–0 / 0–0 | 9.02 / 15.53 | 64–64 |
| current | database_shared_lock_unlock | 20000 | 20000–20000 / 20000–20000 | 0–0 / 20000–20000 / 20000–20000 | 80001–80001 | 80001–80001 | 0–0 / 0–0 | 904.99 / 969.32 | 64–64 |

Both engines perform four kernel calls for first-reader acquisition/release.
Both production churn paths perform no additional observed Unix syscall above the empty window.
Generic managed churn adds two per iteration; the existing local reader does not authorize
bypassing an independent external pending-byte owner. The ownership-coexistence regression
test exercises precisely that distinction. These cases remain in the original 448 denominator.

Raw manifest and hashes (`benchmarks/results/m17-finish-c3-syscalls-manifest.json`).
The recorded SDK header hash identifies the counter definition used by the isolated observer.
The frozen SQLite timing helper is unchanged.
