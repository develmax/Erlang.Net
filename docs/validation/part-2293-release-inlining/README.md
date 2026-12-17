# Part 2293 — Bounded release inlining

Base f265264fcb302fd4edef0359769a9c1e92c6d760. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 eb3ecc362d8a6ddf0b021be0fd32a8b2ac60d43a39a8b460e88a3886ddeb5b0c. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 35 | 13 | 0 | 0 | 22.738 |
| [Candidates](package/byte-check.json) | 35 | 13 | 0 | 0 | 23.015 |
| [Controls](controls/byte-check.json) | 16 | 0 | 0 | 0 | 5.961 |

Direct byte checks confirm 51 of 64 files with no gains or losses. The 16 controls cover the other release modules compiled with +inline in the 850-file set. One candidate worker and two control workers recompiled the selected paths. [Part 2292](../part-2292-joined-projections/README.md) measured 837/850 separately.

[Initial run](initial/first/package/receipt.json) compiler SHA-256 eba5d02d4e0aed05970cffb5f68ab2b661a4715b381d7a6af7cc5aca01b22024 reached 35/48 and 16/16 controls. One additional process using that assembly recompiled [49 other controls](remaining/byte-check.json) with tuple unions, calls, field extraction and list construction in 200.293 seconds. All 49 were Equal, zero Different, Unsupported or SourceRejected. [Copy failure](initial/locked-copy.log) occurred because the additional process still held the original compiler. Its receipt confirms the original hash. Incremental build resumed after the lock was released. Those controls had no release inline flag and were outside the subsequent change to the release-only call filter.

[Initial regression](initial/first/focused-0.log) passed 21/22 and both separate checks passed. The general call template incorrectly admitted an explicitly qualified auto-imported BIF. Keep its folding and exception rules separate. The follow-up includes the original failing case.

The inliner removed get_pattern_keys/1, is_disjoint_variables/2, merge_variables/2, nodes_to_key/2, sub_new/1 from sys_core_alias. [Normalized functions](delta.json) went from 1387 to 1388 of 1649. Extra definitions are outside that denominator. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on retained call adapters. The parent had 14 functions for bound_calls where OTP emitted 10. The fixture still differs in scheduling of closure construction, tuple allocation and moves. The permanent control disables inlining, checks closure and recursion targets and requires a tag test on an opaque producer. [Selected tests](combined-tests.json) passed 4/4. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise inlining with defaults and named callbacks, reordered operands and Core transformation of an empty module and a clause returning its matched tuple. The first fixture launcher wrapped a directory string in a PowerShell object. Passing the directory directly from System.IO.Path fixed reflection before compilation. [Exports](native/smoke.json) match. Full regression and acceptance pending.
