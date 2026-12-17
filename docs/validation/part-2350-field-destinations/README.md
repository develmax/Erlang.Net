# Part 2350 — Group field reads by their first destinations

Base 9c527ddb368e8259d5ca145443e291adeab2d18a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ed6627e6457fdf4c7626f83dbe47bc4a31d014266ab67a07f80ea5a701441308. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2349](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 28.93 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 28.898 |
| [Focused controls](controls/byte-check.json) | 121 | 0 | 0 | 0 | 141.955 |

161 of 169 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1493 to 1494 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). erts_code_purger cpc_result/3 now extracts the pending requests into X1 after the recursive helper, exchanges inputs and clears the retired tuple slot before appending. See the independent [assembly](native/fixture-reference/first_use.S) and [direct output](native/package/first_use.gen).

The [parent failure](initial/parent-focused.json) reproduces early extraction and trim. The negative cases require early reads when another field is used before the call. With source paths removed, finish/3, unpack/1 and early/1 match the reference. The repeated-use sequence/1 fixture keeps the early projection correctly but still differs on register assignment. This corrects Part 2349’s single-use unpack/1 case. The [selected tests](combined-tests.json) passed 63/63. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover first and later tuple destinations, proper and malformed append operands and a bad pattern. The [public probe](native/public/results.json) exercises pending_purge_lambda/3 with two valid calls and wrong arity, plus soft_purge/1 for an absent module. The private function is checked by disassembly and a synthetic equivalent. The preloaded system process is not replaced. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
