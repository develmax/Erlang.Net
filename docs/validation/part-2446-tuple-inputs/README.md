# Part 2446 — Join private tuple inputs and select a tagged exit before extracting its reason

Base 1cc02d8f4e9ec7c5b0d22617f58776c61c0d6074. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 fa8107a9ba4fafb18ef79f921cedfd69e76ee1404a3c14279aeef341395fbf51. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 24 | 0 | 0 | 17.332 |
| [Candidates](package/byte-check.json) | 0 | 24 | 0 | 0 | 18.862 |
| [Focused controls](controls/byte-check.json) | 3 | 0 | 0 | 0 | 69.238 |

3 of 27 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects short exact tuple updates and short tag selects with an exit or throw tail. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 394 to 397 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). old_ctp/1 old_tp/2 error_to_exit/1 now match in the normalized comparison.

Retain a field only when every direct call proves its value after a dominating constructor. Preserve unknown, public and escaped inputs. Use the known atom in X0. For equal-width tagged alternatives, select on a temporary and project the exit or throw reason only after selection. Keep the original argument on failure.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 50/50 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The first build reported CS0119 on redundant pattern checks. Reuse IndependentVariables. The first compiling preview with RunAnalyzers=false passed the narrower fixture but missed a continuation after the case. Its 24 files differed and no normalized functions changed. Extend the caller analysis and fixture, include the exit alternatives and rebuild with normal settings.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture covers repeated variables, malformed inputs, unknown tags, exception reasons, original function_clause arguments and a use before the end of the sequence. Both et_selector images activate and clear tracing in isolated VMs on both module paths. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
