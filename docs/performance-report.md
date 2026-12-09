# Performance and memory report (Phase 5)

Date: 2026-12-08. Machine: the shared development machine (Windows, .NET runtime 10.0.14 from SDK 10.0.403), Debug build of the spec runner, file-backed storage on the local disk with write-through flushes. Another agent was working on the same machine, so absolute numbers vary between runs by about a factor of 1.5; the limits have a wide margin. Release builds (`scripts\offline-check.ps1`) are expected to be at least as fast.

## Spec 13.8 targets

| Spec | Target | Before Phase 5 (baseline run) | Phase 5 (final runs) | Notes |
|---|---|---|---|---|
| PERF-01 | Bootstrap over HTTP < 500 ms | p50 0.4 ms, p95 0.9 ms | p50 0.4-0.7 ms, p95 0.7-1.1 ms | Reads only; unchanged |
| PERF-02 | PLACE over HTTP p95 < 200 ms | p50 6.1 ms, p95 9.6 ms | p50 10.3-12.4 ms, p95 13.0-16.7 ms | Adds the audit ledger (below) |
| PERF-03 | 500-stone TOPPLE resolution p95 < 1 s (no render) | p50 1.3 ms, p95 2.5 ms | p50 1.4-1.9 ms, p95 2.5-3.6 ms | Pure Domain; unchanged code, machine load varies |
| PERF-04 | 500 stones with combos and Wilds: TOPPLE p95 < 1 s, preview p95 < 50 ms | TOPPLE 9.3 ms, preview 7.9 ms | TOPPLE 9.2-12.9 ms, preview 7.8-10.0 ms | Pure Domain; unchanged code, machine load varies |
| PERF-05 | No memory growth between 100 consecutive topples | - (new) | Alone: +136 KiB (one step). Full suite: summed increases 0 KiB, net -1140 KiB (earlier runs: net -639 and -1607 KiB) | Limit 512 KiB of summed increases; see below |
| PERF-06 | Reaction-heavy 500-stone TOPPLE that reaches the caps (1,000 executions, about 1,000 grants, about 200 firings): TOPPLE p95 < 1 s, preview p95 < 100 ms | - (Phase 3) | TOPPLE p95 3.6-8.3 ms, preview p95 5.8-48 ms (merged build, full suites) | Pure Domain; the preview runs the engine up to twice when Fire varies |

## Cost of the audit ledger

Every commit now reads the state it replaces (to record "before") and appends one flushed line to `audit.jsonl`. Three PERF-02 runs each, same build, with and without the auditing decorator (an experiment, not a committed configuration):

| | p50 | p95 |
|---|---:|---:|
| Without the audit ledger | 9.3-10.2 ms | 13.5-14.9 ms |
| With the audit ledger | 16.7-17.5 ms | 21.9-22.9 ms |

About 7 ms per PLACE in the spec runner, where the fault-injection hook is active and every append is written in two flushed halves; a normal server writes each line once. The use cases over file storage (PERF-05 loop, small state) took about 8 ms per operation without and 13 ms with the ledger.

## Memory over 100 consecutive topples (PERF-05)

PERF-05 runs 20 warm-up cycles, then 100 cycles of three PLACEs and one TOPPLE through the use cases on a file-backed world, sampling the live managed heap (`GC.GetTotalMemory` after a full compacting collection) every 10 cycles, and sums only the increases between samples:

- Alone: 1987 KiB after the warm-up, 2123 KiB after 100 cycles: one step of +136 KiB, flat otherwise.
- In the full suite the heap shrank while PERF-05 ran (the runtime trims pooled buffers that earlier specs left behind), which is why only increases are summed.

Why steps and not a trend: the runtime's shared `ArrayPool` keeps the buffers that JSON serialisation and parsing rent, rounded up to a power of two of the largest document handled. When `state.json` crosses 64, 128, 256 KiB and so on, the pool keeps one larger buffer; between those sizes the heap is flat. An experiment with the default idempotency retention of 500 (states up to about 1 MB) showed the same shape, with or without the audit ledger:

| Cycles done | 20 | 70 | 120 | 170 | 220 |
|---|---:|---:|---:|---:|---:|
| `state.json` | - | 562 KiB | 962 KiB | 1033 KiB | 1064 KiB |
| Live heap (with audit) | 2475 KiB | 4012 KiB | 4012 KiB | 6058 KiB | 6057 KiB |
| Live heap (without audit) | 2291 KiB | 3827 KiB | 3827 KiB | 5875 KiB | 5875 KiB |

PERF-05 therefore uses an idempotency retention of 20, so the log is capped during the warm-up and the state stays below 128 KiB (90 KiB after 120 cycles); the 512 KiB limit allows one pool step at that size and is far below what retaining anything per cycle would cost (one player document per cycle: several MiB; one run or ledger: 1-2 MiB).

## Scaling notes (not blockers for LocalPrototype)

- `state.json` holds up to 500 idempotency records with full PLACE responses (with the v2 preview about 2.5 KiB each) and the whole topple history (about 0.6 KiB per TOPPLE). With the default settings it reaches about 1 MB after about 125 cycles of three PLACEs and a TOPPLE; each commit then takes about 20-40 ms on this machine, because the state is read, written with write-through and, since Phase 5, read once more for the audit. Options for a later phase: store a compact response or only the result revision in PLACE idempotency records, page the history out of the state, let the audit decorator reuse the document the use case loaded (with a file-stamp check), or the database adapter of Phase 6.
- `audit.jsonl` grows by about 1 KiB per commit and is read only by the verifier (`GET /api/v1/admin/audit/verify`) and, once per process start, to find the last complete record.
- The playtest report parses each selected run with Windows PowerShell's `ConvertFrom-Json`; 100 runs of up to 100 stones take a few seconds.

## How to reproduce

```powershell
. .\scripts\offline-env.ps1
dotnet build DominoRush.slnx -c Debug --disable-build-servers -nodeReuse:false -v:minimal
dotnet tests\DominoRush.SpecRunner\bin\Debug\net10.0\DominoRush.SpecRunner.dll --filter PERF
```

The runner prints the measurements of PERF-01..06 after the results.
