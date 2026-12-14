# Part 2221 — Short-lived call results

Base bdd08cb64b0df030150dd3d4fbba5bf64f663666. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-15. Compiler SHA-256 7ED08626B4F92E9E3EAF2978129C03E3E36D79549013B7284D24773569ED5E0D. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2220 parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 25.613 |
| [Fresh candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 19.248 |
| [Fresh controls](controls/byte-check.json) | 4 | 0 | 0 | 0 | 4.999 |

Independent reads checked 52 distinct whole files. 30 match and 22 differ. No whole files gained or lost. The remaining 1314 paths are outside this run. The controls cover the pre-trim relocation and outgoing load sequences identified across 802 previous controls. One candidate worker and up to two control workers used isolated output roots without result reuse.

[Normalized instructions](delta.json) rose from 1222 to 1227 of 1649 reference functions, 0 lost. Changed modules include binary, ct_conn_log_h, diameter_sync, megaco_binary_term_id_gen, ttb_et. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded seven pairs including an empty varbind list in snmpa_svbl. Checks cover binary replacement with insertion, sync timeouts, Megaco decoding and independent tests of a tuple alias, a live table identifier, closure capture, improper lists, division failure and repeated cons inputs. The observer and connection log checks only compare exported functions. The first fixture used a plain parameter that already emitted a swap. A [checked tuple alias](initial/alias-native.json) reproduced the extra reload. Synthetic file bytes are outside the release comparison.

The first implementation scheduled all closed callbacks after type information was lost. It passed 340/342 cases, [lost rec_env](initial/untyped/package/delta.json) and changed [three controls](initial/untyped/controls/report.json). Both [failure logs](initial/untyped/focused-0.log) and [whole-module checks](initial/untyped/focused-single.log) are retained. The first run measured 25 Equal and 23 Different in 24.928 s on the candidates and 48 Equal and 3 Different in 16.941 s on the controls. No Unsupported or SourceRejected files in either run. The corrected pass propagates a single-use closure at the source call and reuses the existing result type decision. It restored rec_env, sys_core_inline, mnesia_text and ssh_shell. An [intermediate run](initial/late-binding/focused-0.log) passed 193/194 checks with 26/48 candidates in 22.188 s and 51/51 controls in 14.587 s. The new regression still failed. The corrected decision now precedes generic sequence emission, and the last list builder is visited even at the end of the code stream.

A [wider check](initial/wide/remaining/report.json) on the third build found 827 Equal, 23 Different, 0 Unsupported and 0 SourceRejected across 850 paths. The three groups took 23.057, 16.017, 288.208 seconds respectively. snmpa_svbl:partition/5 reordered stack loads by their compacted slot numbers. Recovering original slot order for sorting restored that file on the fourth build. Other paths outside the selected rerun are unmeasured on this build. The [first test build](initial/package-test-build.log) could not resolve StackSlotsBeforeTrim against a stale project reference (CS0117). Rebuilding with project references enabled resolved it.

The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 226/226. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
