# Part 2357 — Protected identity returns

Base 58fba8366167b8c9761308e613c9abfea50e62c4. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c5f723bfb74116e63c8a7c292a5206e9c723d8185cd5781ac3ad258d56e0a4ef. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2356](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 27.106 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 24.493 |
| [Focused controls](controls/byte-check.json) | 6 | 0 | 0 | 0 | 7.412 |

46 of 54 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1505 to 1506 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In pubkey_os_cacerts, get_darwin_certs/1 matches. No previously matching function was lost. The protected_values fixture isolates exhaustive identity clauses, an actual result projection and partial matching. See the independent [assembly](native/fixture-reference/protected_values.S) and [direct output](native/package/protected_values.gen).

The [parent failure](initial/parent-focused.json) reproduces a redundant spill and repeated identity tests. The emitter keeps the fallback for partial or transforming clauses. The [selected tests](combined-tests.json) passed 28/28. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise normal and exceptional returns, including a propagated throw and an unmatched try_clause. The [parent](initial/parent-public/results.json) and [package](native/public/results.json) check public error formatting. The private macOS branch was not executed on Windows. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
