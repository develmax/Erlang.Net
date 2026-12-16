# Part 2403 — Prove lookup result shapes and allocate on exact key matches

Base 67293146b45034d7e64c3d860cfb2eac8786d19f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e13af471f9d6205fb1b591c17464064e13e5a8cd6e0599d69422a4a19d92af2c. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 44 | 4 | 0 | 0 | 18.434 |
| [Candidates](package/byte-check.json) | 44 | 4 | 0 | 0 | 17.924 |
| [Focused controls](controls/byte-check.json) | 7 | 0 | 0 | 0 | 5.332 |

51 of 55 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tuple projection and lists:keyreplace/4. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1593 to 1595 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). merge/3 and v/4 agree.

Use the tuple or false result of lists:keyfind and prove the known pair argument at each private call. Compare the repeated key exactly before allocating. Keep separate function_clause and case_clause exits. Respect the order of the two append operands.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 16/16 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. Counting projections alone also passed on the parent. The original check is preserved. The strengthened test additionally checks the two different frame sizes and fails on the parent.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks both append orders, missing and existing keys, a guard shortcut, and failure when an integer lookup finds a float key. Public calls cover codec and flatten with and without inheritance. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
