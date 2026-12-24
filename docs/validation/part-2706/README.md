# Part 2706 — Local heap enforcement and process diagnostics

Windows x64, OTP 29.2.1 and SDK 10.0.405. [Replay script](../../../tools/validate-managed-contracts.ps1), [manifest](contracts.json), [cases](cases.etf), [comparison](report.json), [coverage](coverage.md), [bindings](pins.json), [focused run](targeted.json).

Both routes matched 3,532 calls each across 381 signatures. Eleven new probes per route cover max_heap_size on process_flag, spawn_opt and spawn_request. The first run returned kill=false instead of true after a scalar reset. A direct ERTS check with a changed VM default confirmed that process_flag resolves omitted fields from the VM. The corrected run passes.

The focused run covers 84 of 10,746 cases, including 59 runtime NIF cases and seven structured proc_lib failures. Replay the ExactCases entries with repeated --case arguments. The public process-info subset test reserves 2,000 real arena words with a 1,000-word limit. It checks stack_size, continuation with logging, silent untrappable termination and the corresponding monitor messages. The test uses the arena directly to isolate storage from compiler decisions.

- heap_size counts committed slab capacity plus reserved BEAM Y slots. stack_size counts those slots. total_heap_size adds queued recipient fragments. Lazy storage may report zero. This excludes CLR frames, ERTS continuation layout and temporary copying costs.
- Limits apply at actor-owned reduction, BEAM heap and collection checkpoints. Shared accounting walks registered binary headers when enabled. The logger emits once per observed overrun until usage drops or the policy changes. This is not a hard allocation bound. Exact ERTS collection timing, all binary and NIF roots, transient peaks, logger details and distributed behaviour remain unverified.
- Own and neighbour reports query the same counters. Structured crash tests do not compare allocator-dependent values exactly. No new NIF ABI entrypoints were implemented. Full readiness still uses the historical Part 2649 test input.
