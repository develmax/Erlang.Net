# Part 2347 — Projected closure inputs and boolean constructor branches

Base 296f189c51a075717b32d276ff0203b3590ead47. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 46f7e980344d374009cdd4b4bd394813435fabdacf09b6ca1120a2d43696320d. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2346](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 35.369 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 26.104 |
| [Focused controls](controls/byte-check.json) | 30 | 0 | 0 | 0 | 9.059 |

The [first attempt](initial/first/focused-0.json) passed 33/34 focused cases and both whole-module tests. It fixed the callback pair but left a select_val on the proven boolean input. The branch planner required a frame. Permit two closed construction arms without calls and rerun the affected cases. Initial comparison on the same sets yielded 40/48 and 30/30 in 35.893 and 14.666 seconds with no rejections.

70 of 78 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1487 to 1490 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In diameter_capx the common_applications/3 callback captures the checked field before the second result. Its caller retains two slots and sinks the projected field to make_fun3. tcons/4 consumes a proven boolean. See the independent [assembly](native/fixture-reference/capture_order.S) and [direct output](native/package/capture_order.gen).

The [parent failure](initial/parent-focused.json) reproduces the oversized frame. Two source fixtures in the same module reverse lexical ordering of names. The unknown right operand retains a function clause failure. The [selected tests](combined-tests.json) passed 26/26. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover two callback orders, short-circuiting, non-boolean operands and both outcomes. The [public probe](native/public/results.json) calls diameter_capx recv_CEA/3 with independent application sets, duplicate ids, relay and four security combinations. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
