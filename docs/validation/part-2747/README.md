# Part 2747. Process state, scheduler and tracing

This Windows x64 comparison targets **OTP 29.2.1** (ERTS 17.1.4) and .NET 10.0.11 with SDK 10.0.400. Start with the [replay commands](INTEGRATION.md) and the [production file census](admission/census.json). The [integration parent](../merge-pr-175/README.md) includes main at `3f59e3890b6fe0e9a06315b6a41ffa6d06175837`. Individual probe directories also contain observations from earlier development builds. The receipts below identify the two Release builds used for this comparison.

## Public surface

The [inventory](inventory.json) checks 1,321 installed modules. Their 46,011 exports include 2,642 compiler-supplied `module_info` entries. All 43,369 remaining API entries are counted once per module, name and arity across the measured registration profiles.

| Metric | Parent | Part 2747 |
| --- | ---: | ---: |
| Libraries with direct C# registrations | 4 | 5 |
| Modules with direct registrations | 51 | 54 |
| Complete nonempty registration sets | 48 | 51 |
| Incomplete registration sets | 3 | 3 |
| Explicit managed-only startup choices | 45 | 48 |
| Original image only at the module boundary | 1,270 | 1,267 |
| Direct C# API entries | 2,034 | 2,053 |
| API entries without a direct C# route | 41,335 | 41,316 |
| Inherited open signatures | 24 | 24 |
| Additional corrections in measured scopes | 15 | 19 |

[erl_tracer](erltracer/README.md) supplies four new exports, [scheduler](scheduler/README.md) six and [seq_trace](seq-trace/README.md) nine. The latter two come from runtime_tools and kernel. No standalone library or module certification follows from registration. Preparation accepted 1,319 original images. The bare provider set still refused erl_ddll and re with six and eight unbound native entries respectively. Seven intentionally corrupted inventories were rejected. Functional stub coverage remains unknown. Preserve the [individual acceptance gates](../../remaining-work/divergences.json).

## Integrated comparisons

The [console observations](receipts/observations.json) accompany the unmodified per-group receipts. Each receipt records driver digests, exit codes and hashes of the DLLs used. “Mixed” permits explicit managed and original BEAM selection. “Strict” uses the separately built image-free runtime. Measurements from the CLR and ERTS describe their own allocations and schedules. Counting a repeated input under several profiles as several independent fixes would overstate the result.

| Receipt | Cases and observations |
| --- | --- |
| [Startup and flags](receipts/r1.json) | Two strict startup routes. [Flag inputs](flagaudit/README.md) cover 973 rows and 25 further rows per route (998 in total). All matched the term comparison. The separate threshold diagnostic below still fails. |
| [Scheduling and clock](receipts/r2.json) | 41 binding rows with 156 readings, 84 topology inputs with 50 errors, 29 scheduler changes per tested configuration, 79 scheduler vectors including 34 errors and 17 invalid scheduling statistics calls. The single-warp offset finalizes once and sends six observed changes. Multi-warp stays volatile and no-warp stays final. |
| [Statistics and tracing](receipts/r3.json) | 233 tracer calls with seven invalid inputs and 67 events. 218 sequential trace calls and seven upstream suite cases, 80 control-word calls plus the upstream match-spec case, token resets, two queue policies and twelve barriers. The reference counter exercise includes 40 callbacks, 19 live checks, 12 clients and the upstream kernel case. All twelve statistics profiles pass the protocol checks, with different worker populations on every profile. |
| [Lifecycle and costs](receipts/r4.json) | Six comparisons each of 1,040 spawn rows, 906 proc_lib rows and 60 abandon calls. The four capacity comparisons retain no aliases after 20 failed starts. Heap minima include 69 or 71 steps, twelve errors and two peak decisions. Each integer conversion comparison covers 565 cases. The dirty probe uses 64 samples. |
| [Owned memory](receipts/r5.json) | [Memory results](memory/README.md) include 86 memory, 304 dictionary and 180 snapshot checks, 518 exceptions, 306 payloads and 111 collection observations. See the original key-order differences below. |

The initial [spawn cohort](spawn/README.md) exposed eight wrong effective heap minima and 165 wrong stacks in 892 calls. The larger run matches all 668 successes, 214 stacks, 156 asynchronous errors and two exits. The [proc_lib comparison](procstart/README.md) began with 37 mismatches across 892 calls and now matches 514 successes and 392 stacks. [Linked and malformed calls](linked-and-spawn.json) pass ten controls. After a linked exit, an untagged signal can leave the dead tracer PID for the next exchange. A prior read or a token on the exit clears it. Malformed queue values retain their source-level error information.

### Observed limits

- The [allocator matrix](flagaudit/owners.json) has 48 entries, including twelve invalid requests. Physical storage for the standard, literal and long-lived owners reduced the remaining differences from 27 to 18 per profile. Three supported thresholds still return `notsup` for each of temp_alloc, sl_alloc, eheap_alloc, fix_alloc, binary_alloc and driver_alloc. The separate driver exits 2. Neither changing the expected values nor accepting the flag without changing storage is a fix.
- [Natural key order](memory/README.md) still differs on one combined resource lookup, three stack observations and one spawn tag. The controlled runs agree in all 9, 195 and 13 respective cases with matching atom ordinals. Both results are retained.
- [Cost controls](contextreds/README.md) compare normal turn boundaries with the actual caller shape. At one and two schedulers the two BEAM entry paths each match all 24 cost rows and 16 stack observations. The direct strict route has eight stack observations and matches the protocol at the tested boundaries. All 24 raw cost values differ on that route.
- [Statistics](statistics/README.md) exposes actual service populations. The Windows reference includes async 0, aux 1 and poll 0. All twelve .NET profiles here lack these three identities. CPU affinity, elapsed time, state counters, machine layout and the exact words used by arbitrary graphs remain machine-dependent.

## Regression history

[Development reports](development.json) retain the first three full attempts, with 11, 10 and 8 failures respectively. They also retain isolated retries on intermediate builds. A cancellation diagnostic went from one pass out of four to three out of four. The following build passed seven of eight checks and still timed out on a 5,000-level iolist. [Profiling](collections/README.md) identified repeated detached copies through an accumulating list fold. The rooted return path passed all eleven controls, including retained slices and collection across callbacks. The final unprofiled deep call took 3,173 ms.

[Source checks](admission/README.md) cover the updated plan bindings and the reproduced parent failures. The source tree is `280222072b673ec1f8d861ccb5cf07cc86930e65`. Mixed and stripped runtime DLLs have SHA-256 prefixes `6667f0b3` and `dbeecd69` respectively. [Validation inputs](admission/net-bindings.json) include 1,440 changed digest occurrences, 83 changed lengths, 611 added memberships and four retired ones.

## Release catalog

The initial run of this Release build passed 10,921 of 10,924 tests. Three deadlines expired. The terms group passed 1,710 of 1,710 on that run. After reducing concurrent build activity, the complete platform group passed all 7,946 cases and the complete tooling group passed all 1,268. The [coverage record](coverage.json) identifies the two replaced groups, the first aggregate and the assembly set. The [accepted catalog](full.json) contains one result for each of the 10,924 distinct cases, in discovery order. The test limits were unchanged. This result does not establish timing stability under arbitrary load.

| Initially timed out | First run in ms | Replayed group in ms for this case |
| --- | ---: | ---: |
| `oracle/compiled-module/debug-dirty424-all948-full-typed-raw` | 120,043 | 97,807 |
| `runtime/library392/original-catch-whole-terms` | 11,330 | 6,277 |
| `runtime/library391/original-gen-sys-whole-values-and-stacks` | 15,261 | 3,499 |

In the dirty-debug comparison, values and stacks agreed in whole terms and raw ETF for all 948 comparisons on both runs. The first attempt failed to produce `own-state.etf` within 120 seconds. The subsequent key lookup also failed. The replay produced all 12 state observations required by the protocol. Cross-VM equality of the raw state representation was outside that assertion. See the two records in [development.json](development.json).

The [API documentation check](api.json) verified 745 commands on 139 pages and 1,273 local links. The documentation scope covers 22 modules and is separate from the runtime registration inventory. The [open register](../../remaining-work/divergences.json) keeps its original 24 inherited acceptance gates.

The Windows runs here do not cover the Linux and macOS runtime suites, a live upgrade of an external native image, every upstream suite, exact heap sizes on all platforms or distributed scheduling. Follow [PR 175](https://github.com/develmax/Erlang.Net/pull/175) for remote checks of the published commit.
