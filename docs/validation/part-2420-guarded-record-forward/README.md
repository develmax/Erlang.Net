# Part 2420 — Share guarded record prefixes before forwarding calls

Base a313cc7db7e66f422f8f440049e35908435c064d. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d44d1eb00d779b9da001250f4c724db5c476ce99cf6fd9cf4752ec9fe8372ffb. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 45 | 3 | 0 | 0 | 17.499 |
| [Candidates](package/byte-check.json) | 45 | 3 | 0 | 0 | 16.884 |
| [Focused controls](controls/byte-check.json) | 12 | 0 | 0 | 0 | 167.491 |

57 of 60 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects record update, tuple projection, a local tail and a local call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1614 to 1615 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). write_report/5 now matches in the normalized comparison.

Use a common checked record prefix and only allocate on the retry edge. Separate ordinary guard failure from a bad record update. Reuse the proven reply column and retain two slots across conversion.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 54/54 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent placed seven slots ahead of the discriminator, omitted the shared selection and retained an unreachable case failure. The first preview build reported CS1061. The badrecord location comes from the assignment around the update. A collision in the test insertion script was fixed before compiling the parent test.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture covers both accepted and rejected alternatives, malformed records, updated state and both choices for a retained field. Public calls cover raw and formatted events. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
