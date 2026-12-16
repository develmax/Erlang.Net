# Part 2090 — Share tagged receive dispatch and trim the terminating frame

Source parent `f76811f2cc7e4bbfe4ac4271ec6820991e4eb065`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Delivery compiler SHA-256 `E42E7E0A80B46A75ADD07302A65AB453A33E7C67D1A9EFE683157F1C9C17CACE`.

Same-arity receive tags share tuple shape checks and dispatch. The recursive arm allocates heap with the accepted message live in X0, consumes it, and passes the original tuple to the effect. The terminating arm compares the saved bound key exactly before consuming the message. It loads the finalizer argument before trimming the two-slot frame to zero. A failed match rejoins the existing mailbox scan. The implementation uses source-derived pattern, call and lifetime constraints. The complete eunit:event_logger_loop/2 body agrees after local label renumbering. [Reference](event-logger-loop.ref) · [Candidate](event-logger-loop.gen).

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 0 | 12 | 0 | 0 | 7.5141865 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.4625542 s |

No whole-file matches gained or lost. EUnit alone changes relative to the parent. There are 160 matching normalized bodies of 266, including 32 of 35 in EUnit. The remaining EUnit bodies are submit/3, listeners/1 and all_options/1. [Release comparison](candidate/report.json) · [Exact controls](controls/report.json) · [Digests](physical-delta.json) · [Instructions](final-instructions.log).

All 35 selected compiler tests pass. The new permanent receive layout assertion fails against the parent. Windows ERTS prepares all fifteen measured images and runs EUnit with event logging. The direct and reference standalone fixtures agree on unmatched message order, full message forwarding, exact integer versus float key matching, termination and propagation of a badarg from the finalizer. [Managed](focused.json) · [Parent failure](parent-focused.log) · [EUnit execution](final-native.log) · [Reference probe](fixture/reference-native.log) · [Candidate probe](fixture/direct-native.log).

Hosted parent Windows Runtime Platform passed. Runtime Terms completed 1,694 of 1,695 cases with a timeout in runtime/atomics590/ets-domain-source-drop-destination-retirement. The exact case passed locally on the parent. The hosted timeout remains unresolved. [Hosted failure](hosted/runtime-terms-failure.log) · [Local probe](hosted/host-timeout-local.json) · [Hosted job](https://github.com/develmax/Erlang.Net/actions/runs/46514454365/job/142186723939).

Final build and changed-file style check pass. Thirteen focused source-admission checks and 5,775 Resource529 rows pass. Readiness uses the immutable Part 2071 full managed evidence and retains 733 registered MFAs with zero delta. The full current-head project matrix and 1,366-file acceptance remain open. [Build](build.log) · [Style](style.log) · [Source checks](source-admission.json) · [Readiness](readiness-result.json).
