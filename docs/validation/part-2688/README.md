# Part 2688 — Interpreted Jaro fixture deadline

[Runtime platform failure](https://github.com/develmax/Erlang.Net/actions/runs/51458708870/job/159018296566) followed the [previous CLR run](https://github.com/develmax/Erlang.Net/actions/runs/51453087617). The original Jaro case failed at the generic host wait, with one row per command. The managed case passed. [Historical isolated runs](../part-1860/isolated-jaro/summary.json) took 9.55 to 10.58 seconds per process, including startup. Those measurements are not per-command times.

Use the existing explicit host wait with a bounded 30 seconds per original Jaro row. The default remains 10 seconds elsewhere. No retries, fixture changes, resource threshold changes or skipped cases.

Local isolated Windows Debug build from the local source snapshot with the amended string checks, SDK 10.0.404, zero warnings and errors. The initial launch from the parent directory could not locate examples/HelloHybrid/platform_demo.erl. From the source root both cases passed in one process (2/2).

```powershell
dotnet tests/Erlang.Tests/bin/Debug/net10.0/Erlang.Tests.dll --case runtime/string/managed-jaro-indexed-resource-contract --case runtime/string/original-jaro-indexed-resource-contract
```

The full pinned Windows CI run is required for the PR head.
