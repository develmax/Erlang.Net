# OTP runtime_tools scheduler

## Ownership and dependency decision

The two source implementations are selected explicitly. The original [scheduler.erl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/runtime_tools/src/scheduler.erl) and release BEAM remain in `src/Otp/Original/Development/Erlang.Otp.RuntimeTools.Beam/Otp`. The C# port in `src/Otp/Managed/Erlang.Otp.Stdlib/RuntimeTools/Scheduler` carries the upstream Apache-2.0 notice and identifies its OTP application as `runtime_tools`. The compiled provider is `Erlang.Otp.Stdlib`, the existing package which also supplies its list operations. No new package or second scheduler is required. The provider is loaded through the runtime's existing assembly selection. The module stays absent by default.

```csharp
var selection = new RuntimeLibrarySelection([
    RuntimeModuleSelection.Managed("scheduler", ["lists"]),
    RuntimeModuleSelection.Managed("lists"),
    RuntimeModuleSelection.Managed("erlang")
]);
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(
    selection,
    new RuntimeLibraryStartupOptions { ManagedOnly = true },
    CancellationToken.None
);
```

The C# implementation calls the chosen `lists` provider through the registry. The original image imports `filter/2`, `foldl/3`, `map/2`, `reverse/1` and `sort/1`. Its `erlang` imports cover arithmetic, list append, `error/1`, `float_to_list/2`, the two module metadata functions, `min/2`, `statistics/1`, `system_flag/2` and `system_info/1`. The [oracle](oracle.escript) checks this full import list and derives the API from the pinned image. The runner checks both backend identities, the actual list edge, original SHA-256 and managed assembly identity with its module version ID. The selected scheduler image has SHA-256 `197C63699CEA70C3956311A7C5AC2457D146A97826985F9A99AAE017B988FACF`. The selected original list image has SHA-256 `8941092DC34F0470CD404979E1890DF514D83F2EEB3B0AA8A276553E76471262`.

The .NET BCL provides monotonic timers and arithmetic primitives. They cannot by themselves represent per-process wall-time subscriptions, Erlang's timeout error, reversed list callbacks, signed zero formatting or source exceptions. The port therefore reuses the runtime's process receive, wall-time service, Erlang numeric operations, float formatter and [capacity reader](../capacity/README.md). The observed [fconv boundary](../fconv/README.md) affects the original image. That correction is packaged independently.

## Public calls and observations

| Calls | Reference | Checked behavior |
| --- | --- | --- |
| `sample/0` and `sample_all/0` | [OTP 93–121](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/runtime_tools/src/scheduler.erl#L93-L121) | Enable on the first missing sample, preserve an existing subscription, release on process exit. |
| `get_sample/0` and `get_sample_all/0` | [OTP 131–157](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/runtime_tools/src/scheduler.erl#L131-L157) | Leave disabled sampling unchanged. Check sorted, tagged normal and dirty CPU rows, plus dirty IO rows for all-scheduler samples. |
| `utilization/1` | [OTP 234–244](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/runtime_tools/src/scheduler.erl#L234-L244) | Sample argument, real one-second receive, retained mailbox contents, nested subscription restore, invalid seconds, timeout overflow and owner cleanup. |
| `utilization/2` | [OTP 260–323](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/runtime_tools/src/scheduler.erl#L260-L323) | Matched and mismatched zipped rows, both cross-sample orders, IO exclusion, weighted capacity, empty lists, floating and arbitrary-precision arithmetic, formatting, invalid tags and generators. |

The deterministic matrix contains 79 calls, including 34 failures. The reference captures errors by spawning the requested MFA directly and recording the monitored error reason and entire guest stack. Each .NET lane returns the full values or the class, reason and complete guest stack for exact ETF comparison by a separate OTP process. Values include zero denominators, negative zero, negative differences, values above 100%, mixed statistic tags and improper lists. Raw wall-time readings vary with scheduling. Live checks use IDs, classes, subscription transitions, ordered nonnegative counters and the reference suite assertions. Retirement in the reference VM may complete after the monitor signal. A bounded retry checks for actual `undefined` before the next case, preserving the first observed asynchronous response separately.

## Execution profiles

[Integration and replay](../INTEGRATION.md) require the pinned OTP source repository for `git show` and the matching runtime installation. Strict builds remove embedded original helpers and the engine, verify no BEAM files in either input or application directories and run the VM with an empty PATH. Mixed builds invoke unchanged [scheduler_SUITE.erl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/runtime_tools/test/scheduler_SUITE.erl#L26-L137) compiled from the pinned source. The suite receives the registry's `io:format/2` implementation with an instrumented group leader. This device verifies all 12 diagnostic requests and replies over the local IO protocol.

| Lane | scheduler | lists | Additional unchanged suite functions |
| --- | --- | --- | --- |
| `strict` | C# | C# | Direct calls only |
| `suite` | C# | C# | `basic/1`, `utilization_disable/1`, `weighted_utilization/1` |
| `lists` | C# | BEAM | Same three |
| `original` | BEAM | C# | Same three |
| `original_lists` | BEAM | BEAM | Same three |

Each lane runs with one and two normal workers and one dirty worker of each kind. Release passed all ten profiles in `artifacts/scheduler-library-0phmm44a/matrix.json`. SHA-256 is `EFA8AD25CBD5023D68798641DC295F2B4711C033E1BE77E804450E05CF559B99`. All retained ETF, BEAM, provider and runtime hashes were recomputed separately. Six new permanent tests and the related dependencies passed in the focused 56-case Release check.

The three functions are the full list from the pinned `all/0`, invoked individually. The Common Test infrastructure, other platforms, live CPU quota enforcement, logging sinks beyond the group leader, elapsed-time equality and trace equivalence remain outside the evidence. The extra `weighted_cpu_quota/1` function explicitly requires an actual one-CPU quota on a host with two or more available CPUs. This Windows run reports `cpu_quota = unknown` and did not satisfy that precondition.

## Memory observations

Debug passed all ten functional profiles in `artifacts/scheduler-library-ttb5ptl5/matrix.json` with SHA-256 `653224C840F8D7FBF9AD69CC363E3284B49A57A9641874493FB7F7E1C3AAC087`. A further isolated Release run repeated all ten profiles and added 32 live iterations per profile in `artifacts/scheduler-library-a094e6za/matrix.json` with SHA-256 `069366D4112E66FFB8349EC4CA386AD0781C922049A16C058D8845FF9AAEF4A0`. The current runner includes this measurement.

Each iteration reads two all-scheduler samples, computes their utilization and checks that one dirty IO row survives. The probe records `heap_size`, `total_heap_size`, `stack_size`, `memory` and `message_queue_len` before the loop, while subscribed, and after one release and a guest garbage collection. It also records process-wide CLR allocations for the loop, including the runtime, probe and asynchronous work. On this snapshot all ten actor readings returned to 2,624 bytes with an empty mailbox after collection. The active memory reading ranged from 2,624 to 1,063,240 bytes. CLR allocations ranged from 11,312,120 to 363,396,048 bytes. Host allocations and the guest snapshot have different lifetimes and scopes. These figures are local observations. No cross-runtime memory equality, performance threshold or leak-freedom claim follows from them.
