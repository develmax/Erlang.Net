# Part 2401 — Share the typed monitor reference across a timed receive and its retry

Base 8a3998f4277d67a579342c19cf7d462cbf04e008. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 05ee9ed888bf156cee5f959e2174a87f645f27c60b76026089e84b23ebaff102. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 43 | 5 | 0 | 0 | 18.03 |
| [Candidates](package/byte-check.json) | 44 | 4 | 0 | 0 | 17.78 |
| [Focused controls](controls/byte-check.json) | 3 | 0 | 0 | 0 | 4.381 |

47 of 51 whole files agree. Gained logger_simple_h.beam. No losses. The [control filter](controls.eval.txt) selects receive marker use and either closure creation or a timed wait. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1585 to 1586 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). log_internal/2 now agrees. All 24 functions of logger_simple_h agree.

Prove a closed set of input atoms through private entry points and loop back edges. Reserve a marker at spawn and retain the typed reference through the timeout. Defer the pid projection, merge equivalent success exits and trim each failure path according to the remaining mode value.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 5/5 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent emitted two unmarked mailbox scans, eagerly checked the spawn result, and retained both inputs on both paths.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture exercises direct mode, normal and abnormal termination, timeout, and preservation of an unrelated earlier message. Public calls include string, map report and format messages at a fixed timestamp plus the handler lifecycle. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
