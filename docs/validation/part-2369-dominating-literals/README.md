# Part 2369 — Propagation of dominating literals

Base 1393fd4522c5f0f17e94c4079cc39ed254e6da76. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 a607a4a9336e8d8a80a0e356b388c0b1c7d57160f6bd3a4ba0e3c1cafbfa89e0. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2368](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 30.252 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 33.108 |
| [Focused controls](controls/byte-check.json) | 7 | 0 | 0 | 0 | 15.001 |

48 of 55 whole files agree. No file gains or losses. The [controls](affected.txt) include all six literal-assignment candidates from 182 selected constructor modules and the first additional constructor control. One candidate worker and one control worker. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) moved from 1529 to 1529 of 1649. No earlier matches were lost. See [frame measurements](frame-delta.json), [first mismatches](differences.tsv) and [groups](groups.json). pubkey_os_cacerts:load_nif/0 uses three slots instead of four and 64 instructions instead of 73. OTP uses two slots and 65 instructions. logger_simple_h:display_report/2 dropped from 37 to 34 instructions and still uses three slots versus two. The route and guarded fixtures drop from three and four slots to two and three respectively. The conditional collector still spills the length.

[Original diagnostic](initial/incorrect-expectation/baseline-native.json) assumed badmatch would contain the bound parameter. Both images reported the right-hand literal. Corrected the probe before the compiler edit. The [parent failure](initial/parent-focused.json) checks avoidable stack slots while retaining both equality failures. The [first build](initial/failed-compile.log) required qualifying Erlang.Pattern.Variable to avoid collision with the emitter method. The [selected tests](combined-tests.json) passed 27/27. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS](native/package-native.json) checks repeated bindings, effects before and after nested cases, guard failure, shadowed and captured names and exact equality. [Public calls](native/public/results.json) and [loading](native/smoke.json) are separate from instruction comparisons. An optional managed frame probe on the parent failed to decode literals in both copies of erl_kernel_errors and error_logger. [ERTS loaded all four](initial/runtime-probe.json). This is an outstanding managed reader diagnostic. Full regression and uncached acceptance remain pending.
