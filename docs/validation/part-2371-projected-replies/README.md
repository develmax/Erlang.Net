# Part 2371 — Selective receive with a fresh reference and projected reply

Base 6e4875030deab8457097a7e1bc000fb566e8cb25. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 825ef6d7a4fed94f5035a43531989fb5b2a38d154f70fee064295945115dce84. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2370](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 26.975 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 21.777 |
| [Focused controls](controls/byte-check.json) | 2 | 0 | 0 | 0 | 5.334 |

43 of 50 whole files agree. No file gains or losses. [Controls](affected.txt) have send and marker reservation in one function. Lists ran serially with one worker each. The six remaining modules besides erts_code_purger have the same instruction comparisons. Full regression and uncached corpus acceptance are pending.

[Normalized functions](delta.json) moved from 1530 to 1533 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). In erts_code_purger, purge/1, soft_purge/1 and finish_after_on_load/2 match the reference instruction lists.

The first schedule changed those three functions but emitted an extra line before make_ref/0. See [first instructions](initial/first/package/erts_code_purger.gen). OTP erl_bifs:is_safe and beam_ssa_codegen:call_line omit that position. Preserve the send line. The [initial test host](initial/first/host-error.log) exhausted memory before producing a test report. The fresh compiler and focused tests ran serially with DOTNET_PROCESSOR_COUNT=2.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) cover marker allocation, reply projections, a reused parameter and a receive that accepts an older message. 21/21 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS](native/package-native.json) verifies old and unmatched mail, tagged requests, nested values, bound fields and a guard failure. [Public calls](native/public/results.json) check purge and soft_purge of an absent module, a rejected argument and pending_purge_lambda. [Loading](native/smoke.json) is separate. The real on-load completion protocol was not executed.

[Workspace cleanup](cleanup.json) removed only generated test hosts and their dependencies from 263 superseded tests and parent-tests outputs. Retained the live Part 2309 host, reference checkout, SDK, compiler builds and reports. File sizes are logical. Free space is measured across both operations with concurrent activity.
