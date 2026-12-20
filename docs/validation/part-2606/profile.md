# P2 | Profile before lowering

Based on 90f3444772c26a604b7e9fcb2374372f06e36f0c. [Commands and measurement boundaries](../../../tools/Validation/differential/profile/README.md) · [raw trials and package hashes](raw.json). Windows build 19045, Intel family 6 model 154, 16 logical CPUs, SDK 10.0.404, .NET 10.0.15, OTP 29.1.1 ERTS 17.1 JIT, Python 3.12.3. Local shared machine without affinity. Three trials per input, medians below. Same ETF on each pair. Only these closed zero-argument functions were timed.

| Input and result | CLI C# ms | OTP compile ms | Register ms | OTP load ms | CLR first ms | OTP first ns |
|---|---:|---:|---:|---:|---:|---:|
| conditional 45 |744.54|276.79|97.25|0.211|64.22|300|
| plain 41 |725.90|268.24|96.83|0.272|74.96|400|
| repeated same |757.13|269.58|99.35|0.176|86.15|300|
| river [4,16] |781.92|275.38|83.41|0.303|110.04|500|

Separate four-module consumer rebuild with restore took 6215, 4691 and 4856 ms. The first run populated the package cache. Compilation includes process startup. Load and execution exclude startup. OTP first calls approach timer resolution.

| Input | CLR registry µs | OTP ns | CLR B/call | OTP heap B/call | Invoke µs | Body µs | Literal µs |
|---|---:|---:|---:|---:|---:|---:|---:|
| conditional |22.089|18.178|15382|0|13.153|3.579|3.801|
| plain |32.435|15.139|21050|0|23.195|7.548|3.545|
| repeated |69.069|14.301|48338|0|61.802|37.656|7.982|
| river |199.161|34.247|140181|32|196.979|134.883|22.197|

Warm checks include equality, 500 warmups then 5000 calls per CLR path or 500000 on ERTS. CLR process allocations and OTP traced heap words have different coverage. Zero means no traced words. OTP may fold constant work. No inference about general throughput.

## Decision

Defer direct emission. The literal control already costs 22 µs through the registry. For river the evaluated body costs 135 µs versus 22 µs for the prepared answer, but this comparison removes computation and runtime services too. Execution.cs Evaluate and EvaluateCore enter source evaluation, check reductions and publish owned results. Emitting arithmetic directly would still need to honor those contracts.

Separate EventPipe run with 10000 calls per path. Counts by innermost resolved Erlang frame for stacks containing registry calls. Execution includes all methods with the Erlang.Compiler.Execution prefix, including more than expression dispatch.

| Counts | Matched | Erlang.Compiler.* | Execution | Most frequent frame |
|---|---:|---:|---:|---|
| [conditional](conditional.json) |207|21|18|ProcessTermHeap506.Enter 25|
| [plain](plain.json) |310|28|23|RuntimeReductionStatistics.Record 41|
| [repeated](repeated.json) |662|26|20|RuntimeReductionStatistics.Record 103|
| [river](river.json) |2199|144|31|ProcessContext.EnterSourceLocation 285|

On river, reduction accounting and TermOrder.ComparePurposeSnapshot add 280 and 250 samples respectively. These frequencies do not establish the savings from changing dispatch or the cause of each allocation. Profile source-location scopes, reduction accounting and term ownership with parameterized, nonconstant inputs next. Keep stack, GC and scheduler contracts. No product change or speedup claim.

## Regression

The [P1 table](table.md) reproduced exactly. [Strict run](report.json) exited 1 with CLR 24/29, generated BEAM on ERTS 28/29, BEAM under .NET 19/23 and identical images 23/23. [Include controls](includes.json) reproduced all five outcomes. Basename, on_load, unresolved imports, Windows ports and application startup remain open. No full suite, readiness regeneration or hosted CI.
