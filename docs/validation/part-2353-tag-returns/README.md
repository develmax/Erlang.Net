# Part 2353 — Share identical tuple tag returns across arity branches

Base 617adbfece4bf72fd502246964bc5c6ca5577ebd. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 18afb11cd55703cf382725301eb2f245b9357db9f688df1a04a736b4351a2e16. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2352](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 27.916 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 26.622 |
| [Focused controls](controls/byte-check.json) | 142 | 0 | 0 | 0 | 215.205 |

182 of 190 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1499 to 1500 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). The single-key path in pubkey_os_cacerts conv_error_reason/1 now jumps to the last matching atom return already targeted by the multi-key selection. There are no lost matches. See the independent [assembly](native/fixture-reference/tag_returns.S) and [direct output](native/package/tag_returns.gen).

The [parent failure](initial/parent-focused.json) reproduces duplicate returns with and without leading scalar clauses. Distinct return atoms keep separate exits. The [selected tests](combined-tests.json) passed 40/40. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover scalar, pair and triple inputs, rejected tags and arities and a protected caller. The [public check](native/public/results.json) loads the Windows module with its on-load function and exercises format_error/2 on five cause shapes plus malformed input. Private conv_error_reason/1 is covered by disassembly and equivalent synthetic calls. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
