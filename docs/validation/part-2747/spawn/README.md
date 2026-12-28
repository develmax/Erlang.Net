# Local process creation and table exhaustion

## Scope

The first patch changes local `erlang:spawn_opt/2,3,4,5` and `erlang:spawn_request/2,3,4,5`. It corrects the effective minimum virtual binary heap, the order of errors and OTP source frames. It serializes minimum changes and admission under the same runtime lock. Validation of the guest integer finishes before taking the lock. The second patch checks process table capacity before allocating a monitor alias and preserves the failing call arguments for `system_limit`. The table remains protected by the same lock until creation.

This checkout includes local creation, option parsing, capacity reservations and pending reply changes. The runner builds the worker image from source.

## OTP 29.2.1 evidence

* [The spawn option flag mask](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_process.h#L1515-L1520) omits the binary minimum. [Option parsing](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_process.c#L12222-L12441) validates it even in isolation. [Process creation](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_process.c#L12561-L12574) uses the rounded minimum only when an option in that mask activates the creation parameters. For `{min_bin_vheap_size,46423}` alone the observable minimum, young limit and old limit are each 46422. Explicit normal priority, scheduler zero, minimum heap zero, maximum heap zero or a fullsweep threshold each cause the three fields to become 75113. Queue data, links, monitor priority, reply controls and asynchronous distribution alone leave them at 46422.
* [The direct option BIF](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/bif.c#L1027-L1066) parses options before the MFA type check. The bad option cause remains present for combined errors. [The node wrapper](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/preloaded/src/erlang.erl#L11059-L11096) first applies its own atom and list guards. The [fun and tuple wrappers](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/preloaded/src/erlang.erl#L10770-L10816) distinguish direct and inherited failures. A failed tuple invocation preserves the transformed MFA and the caller at line 10778.
* [Request forms](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/preloaded/src/erlang.erl#L11112-L11228), [MFA options](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/preloaded/src/erlang.erl#L11268-L11283), [node options](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/preloaded/src/erlang.erl#L11455-L11468) and [error helpers](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/preloaded/src/erlang.erl#L13504-L13521) define the location and cause. Admitted image metadata retains precedence where available. The managed implementation works without an image.
* [The asynchronous BIF](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/bif.c#L1074-L1163) returns a reference and either sends an error or suppresses it according to reply options. The capacity test checks `badopt` before `system_limit`, absence of aliases, an unrelated mailbox message and later PID slot reuse.

## Reproduction

Use the paths from [the integration guide](../INTEGRATION.md).

```powershell
py -3 "$modules/spawn/run.py" $hostPath $escript --strict --capacity
if ($LASTEXITCODE) { throw 'Spawn comparison failed' }
```

Add `--root path` to select another source tree or `--debug` to build Debug. The command compiles the original worker with the local OTP 29.2.1 compiler, starts separate one and two scheduler oracles and builds fresh mixed and strict Release assemblies. The strict runtime receives no BEAM files, no interpreter, no embedded pinned images and an empty PATH. It checks `AssertManagedOnly()` at the end. The mixed BEAM profile loads the worker with an explicit source digest. Its controller and BIF dispatch run on .NET. The C# worker is registered directly. This experiment does not measure compiler-generated C#.

A fresh controller owns each launch. The child reports the original scheduler and asynchronous distribution values, then waits. The observer inspects live flags and blocks before sending the stop marker. Requested and independent monitors establish termination and sender identity. The controller verifies the link, custom DOWN tag, remaining priority state, mailbox and late abandonment result after completion. It compares the complete Erlang prefix of exception stacks through the harness boundary. The marker `original_arguments` is used only for a frame whose arguments equal the actual input. Transformed arguments remain literal. Both Erlang and C# independently validate reference and PID relationships before recording portable terms. The verifier re-decodes both ETF files with OTP and checks exact equality, row uniqueness and selected activation cases.

The project catalogue command selected the following regular expression against its unmodified list and required the selected names to equal the executed names. It passed 88 of 88 on this baseline. Four new permanent tests cover the eight arities with ordinary and owned terms, errors and source frames, concurrent minimum changes and exhausted table alias lifetime.

```text
^runtime/(process-table-|.*spawn|ordinary-binary-move/|process-flag/heap-minima|copying-gc/|process-info-default-supported-subset-public-registration|resource-policy508/|spawn-resource540/|raw-header571/|native-magic576/|resource-bits(577|583)/|binary-owned512/|fullsweep-zero-real-major-collection|statistics-ordinary-refc-writable|statistics/(ordinary|owned)-(source|beam)-target-safe-collection-requests|atomics586/|counters596/(real-process|old-magic|foreign-before|guest-retirement|active-pin|host-custody|public-dictionary)|source511/composed-binary)
```

## Observations

| Release profile | Schedulers | Exact OTP rows per profile |
| --- | --- | --- |
| Managed mixed | 1 and 2 | 1040 |
| Explicit BEAM worker | 1 and 2 | 1040 |
| Managed only | 1 and 2 | 1040 |
| Managed mixed at capacity | 1 and 2 | 20 |
| Managed only at capacity | 1 and 2 | 20 |

Each 1040-row comparison observed 668 live children, 214 exception stacks, 152 asynchronous `badopt` replies, four `noconnection` replies and two monitored tuple child exits. The four disconnected results are malformed argument lists whose atom in the third position selects the node overload. The table comparison used an isolated OTP VM with `+P 1024` and an intentionally full .NET table of three processes. No guest child body ran on a rejected creation. A separate release allowed later creation. The mixed and strict capacity binaries each use the runtime digest of the corresponding 1040-row run. There is no BEAM worker at capacity because the request fails before execution.

The combined report is `artifacts/hi/artifacts/spawn-policy-qeghcie0/matrix.json` in the earlier isolated comparison, SHA-256 `A72227137D37AF5239DA46FE8BA2A7C9DF87E229CE380E3A0C8D8AE9FB21B24F`. It contains ten passing profiles. The source-only historical 177-partition plan includes additional distributed, lifecycle and startup work. The local option tests cover the listed 34 valid, 33 invalid and 16 resource inputs and further combinations. They do not establish exhaustive equivalence of memory pressure or a distributed cluster.

## Original failures

* `artifacts/spawn/first-difference` preserves the 892-row pre-correction run with 173 mismatches. Eight effective minimums and 165 exception stacks differed.
* `artifacts/spawn/tuple-difference` preserves the expanded run before correcting the line of the second tuple frame. Both the C# and BEAM worker profiles failed case 1036.
* `artifacts/capacity-spawn/first-difference` preserves the first table run. All four failed sync calls reserved an unreachable alias. Three wrapper frames reported only an arity and an empty location.
* Early abandonment before reading a local success reply has independent lifecycle semantics. The initial 1040 samples inspect late abandonment only. A separate probe and delta address the early path.
