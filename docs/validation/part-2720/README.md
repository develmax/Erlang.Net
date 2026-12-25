# Part 2720 - Local proc_lib lookup accounting

The original [28 exits and 24 crash reports](fields.json) now agree with OTP 29.2.1 on all 346 fields. The extra ten cases include a cold logger, explicit error(undef), missing exports in loaded modules, missing modules and external fun calls. Another 24 cases repeat cold and warm paths. Across those three runs [62 exits and 58 reports](coverage.json) matched. The separate 500-word minimum run repeated the original cases at 610 words. Report PID comparisons use the corresponding child in each VM.

## Accounting boundary

The managed Kernel enables a scheduler cost model for default dispatch misses without an installed handler. The registry captures module state under its gate and charges outside the gate. Registered handlers keep their existing dispatch. The model does not implement a live code server, reload modules or call a module-specific fallback. Concurrent arrivals, alternate loaders, embedded mode and other OTP builds require separate comparisons. Keep the broad compatibility classifications open.

[Call tracing](trace.escript) distinguishes handler resolution, lookup and crash construction. The [isolated probe](cost.escript) measures process reduction deltas in fresh actors. Subtract the empty callback from the [empty mailbox data](cost-0.txt). The loaded check costs two reductions and the unsuccessful interactive lookup costs twenty including the monitored server exchange. [Five queued messages](cost-5.txt) increase the latter by five. Dynamic apply adds one dispatch relative to the external fun path. A first logger lookup reads the primary level and caches it. Primary changes invalidate inherited entries. Explicit module levels remain separate.

## Reproduction

Run from the checkout root with the OTP 29.2.1 bin/escript executable, Release test directory and matching .NET host.

    py -3 docs/validation/part-2720/verify.py ESCRIPT RELEASE DOTNET
    py -3 docs/validation/part-2718/minimum.py ESCRIPT RELEASE DOTNET
    py -3 docs/validation/part-2719/unwind.py RELEASE DOTNET

The first command captures new OTP data and fails on any differing field, layout or exit. For the minimum run check that the remaining difference map is empty. The unwind test passed 32 consecutive caught exits. Run cost.escript with 0 and 5 in separate VMs. The trace script runs in its own VM.

Windows x64, SDK 10.0.405, .NET 10.0.11. Rebuilt Runtime, managed Kernel and Stdlib were tested with the prior Release test runner. All four exact Part 2717 groups and [61 additional cases](extra-cases.json) passed. Full-suite and distributed acceptance remain pending.
