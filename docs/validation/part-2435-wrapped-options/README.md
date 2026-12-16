# Part 2435 — Keep ordinary pair arguments live through exact wrapper checks

Base 87aef6579335f8e00ff4d3870bb2cff06a46440a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9e69da08963c6a3963ed11ecc0fd77d190c87440d5b67602549b66d37b1fe788. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 47 | 1 | 0 | 0 | 16.886 |
| [Candidates](package/byte-check.json) | 47 | 1 | 0 | 0 | 17.512 |
| [Focused controls](controls/byte-check.json) | 3 | 0 | 0 | 0 | 4.52 |

50 of 51 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects list cell, nil, badrecord and framed tail. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1645 to 1646 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). start_it/4 now matches in the normalized comparison.

Preserve the original pair while testing both cells and the nil terminator. Use the common argument builder for the fallback notification. Attribute nested record failures to their own projection.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated eight slots for four live inputs.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Check the early return, wrapped and ordinary options, long and improper lists, the fallback message and both badrecord values. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
