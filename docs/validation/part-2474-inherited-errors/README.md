# Part 2474 — Reuse the retired try tag when relaying stack metadata

Base 53bc13cf237de6b102637e8b10844d4cb9594a12. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f90ea47f16f7d5b02572b870fb396a15bc92710cd7dd367f7376ba0643dfde5b. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 3 | 21 | 0 | 0 | 20.727 |
| [Candidates](package/byte-check.json) | 3 | 21 | 0 | 0 | 17.047 |
| [Focused controls](controls/byte-check.json) | 14 | 0 | 0 | 0 | 11.39 |

17 of 38 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a try handler with stack expansion and list construction. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 435 to 444 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). session_info/1 session_create/3 session_destroy/1 info/3 process/4 port/4 send/3 recv/3 function/4 now match in the normalized comparison.

Prove the inlined error path and the identity and projection return paths. Keep input slots in reverse order and put the reason in the retired handler slot. Build the proper argument list before expanding the stack and kill the unused inputs before lookup. Keep the setup call outside the handler. Share identity arms of typed selectors and preserve the original fallback, case, map, match and rethrow edges.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 39/39 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained extra slots through the catch, forwarded helper bindings separately and materialized stack data before the argument list. The [first build](initial/failed-compile.log) failed with CS0119 on the ambiguous nested pattern test. Qualify the variable type.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks success, selector failures, effects before protected calls, stack argument order and metadata. Windows ERTS checks session creation and teardown, process tracing and invalid targets with error information. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
