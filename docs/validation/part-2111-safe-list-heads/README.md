# Part 2111 — Safe list heads across ordinary calls

Parent `b34116eb8e78c2a7c4bb94343178b3a533ebec24`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. Direct C# compiler SHA-256 `6D6165011E9F24797202182A517EB61AB881A2CE45BC59E8CF529BB430B0991F`. SDK 10.0.400.

The pinned v3_core safe_list and is_safe separate call evaluation from safe tuple construction. In a list with a constant tail, the C# emitter delays a tuple whose fields are already in Y registers or are constants. It checks all earlier heads before emitting the final ordinary call. It reserves heap words for the cons cells and pending tuples together. The tail grows in X0 while X1 holds the next tuple. Guards, receive scratch registers, deferred pair projections and effectful fields keep their existing lowering.

## Measurement

| Fresh BeamCorpus output, one worker | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Same twelve](sample/report.json) | 1 | 11 | 0 | 0 | 6.3102878 s |
| [Separate controls](controls/report.json) | 3 | 0 | 0 | 0 | 1.0760023 s |

No matches gained or lost. EUnit remains Equal. Only asn1ct_func changed, from 9,072 to 9,056 bytes against 9,060 reference bytes. AtU8, Code, ImpT, Attr, Line and Type still differ. The reference is used for comparison only. [Image hashes](final-physical-delta.json) · [Sample](sample/receipt.json) · [Controls](controls/receipt.json). The initial hash summary looked under sample-final instead of sample. Reading the saved sample report corrected the summary without recompiling.

The normalized call_gen/4 listing agrees with OTP. The entry allocation fell from two slots to one. The result now exchanges with the last outgoing input and the later heap check reserves nine words. [Parent](instructions/asn1ct_func.call_gen-4.gen) · [Current](instructions/call_gen-4.actual) · [Reference](instructions/asn1ct_func.call_gen-4.ref). [Ranking](final-rank.terms) reuses reference disassembly only. Six excess allocate widths remain. The largest first-opcode group involves projections and allocations in six functions across three modules.

Separate Windows ERTS processes with one scheduler loaded each image. Empty, repeated and new keys produced identical text. Both invalid callback and malformed arguments raised function_clause. The logs and emitted files compared equal. [Probe](native/asn1ct_func.eval) · [Reference](native/reference.log) · [Candidate](native/candidate.log).

## Regression and preparation

The new guarded local call case [fails on the parent](parent-focused.log). All [eleven selected tests](focused.log) passed on the new DLL. The earlier [fixture failure](fixture-initial.log) exposed an overly specific assumption about when a tuple around an effect is built. The negative case now checks both call arities in order, exact call count and tuple count. The guarded case still requires the full post-call construction sequence. Two pattern variable name conflicts in the [first build](initial-build.log) were corrected before the successful [compiler](build.log) and [test harness](test-build.log) run. [SDK layout](style-check.log) passed on both edited C# files.

[Admission](source-admission.json) passed 13 checks and [Resource529](source-resource.json) passed 5,779 source dependencies. [Readiness](readiness-result.json) uses the Part 2071 full managed snapshot. Registration delta is zero. The complete project gate and 1,366-image acceptance remain open.
