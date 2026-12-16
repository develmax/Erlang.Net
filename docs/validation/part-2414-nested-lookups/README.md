# Part 2414 — Share the continuation of nested record lookups

Base 592624a517fcebe24f2ec5b32d610f24fabc82c6. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 64662fe96140a30aa2eec92ad747ef86ad89c82d0de870117f4dd261a93bbfe4. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 45 | 3 | 0 | 0 | 18.486 |
| [Candidates](package/byte-check.json) | 45 | 3 | 0 | 0 | 17.612 |
| [Focused controls](controls/byte-check.json) | 7 | 0 | 0 | 0 | 7.706 |

52 of 55 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects record failures, tuple projection, swap, trim and case_end. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1608 to 1609 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). The nested lookup now agrees.

Use the checked record edge for the inner projection. Preserve the outer record only to its last read, reuse its slot for the pair discriminant, share equal fallback results and trim after the successful comparison.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 30/30 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent repeated the inner check even for a proven argument and duplicated both the pair projection and fallback.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks a selected pair, two shared fallback paths, the outer miss, malformed records and case failure. The exported variant retains both record checks. Public events exercise the file and silent destinations. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
