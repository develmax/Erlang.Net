# Part 2089 — Allocate guarded cons recursion frames on the owning branches

Source parent `b85353366628899940974ce5dd3422ed3758ba33`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Delivery compiler SHA-256 `CA7F7156156588FD3016913555292031F449A71F434151BAC1AD99CAA6EB51AE`.

The direct emitter checks the cons head and retry tuple before allocating a frame. The pass-through branch saves the accepted head. The dynamic call branch saves the unprocessed tail, then exchanges the call result with the tail in X0. Both branches allocate one Y slot. Tuple arity, atom guard and nil rejection keep the original argument live for function clause failures. The dynamic call still precedes recursion, including when both operations can fail. The final body of eunit:start_listeners/1 agrees after local label renumbering. [Reference](final-start-listeners.ref) · [Candidate](final-start-listeners.gen).

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 0 | 12 | 0 | 0 | 5.1499423 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 0.9739753 s |

No whole-file matches gained or lost. EUnit alone changes relative to the parent. There are 159 matching normalized bodies of 266, including 31 of 35 in EUnit. The remaining EUnit bodies are submit/3, listeners/1, event_logger_loop/2 and all_options/1. [Release comparison](candidate/report.json) · [Exact controls](controls/report.json) · [Digests](physical-delta.json) · [Instruction results](final-instructions.log).

All 35 selected compiler tests pass. The permanent case fails against the parent compiler. Windows ERTS prepares all fifteen measured images and runs EUnit with event logging. The reference and direct fixture builds agree on pid, atom, transformed tuple and nil results, function clause rejection and badarg before tail failure. The first standalone reference invocation used an invalid stack pattern in the diagnostic eval. Its parser error is retained and both fixture variants pass with a stack variable. [Managed](focused.json) · [Parent failure](parent-focused.log) · [EUnit execution](final-native.log) · [Initial probe failure](fixture/reference-native.log) · [Reference probe](fixture/reference-native-fixed.log) · [Candidate probe](fixture/final-native.log).

The build reports zero warnings and errors. The changed C# layout check passes. Thirteen focused source-admission checks and 5,774 Resource529 rows pass. Readiness uses the immutable Part 2071 full managed evidence and retains 733 registered MFAs with zero delta. The full project matrix and 1,366-file acceptance remain open. [Build](final-build.log) · [Style](style-check.log) · [Source checks](source-admission.json) · [Readiness](readiness-result.json).
