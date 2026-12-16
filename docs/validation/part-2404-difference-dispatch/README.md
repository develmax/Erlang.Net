# Part 2404 — Propagate proper list results through dynamic argument dispatch

Base e2f27c713c808d1ad71550ba4f01c08df1470fc2. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 06836ae83aa744b8015f5d62e8396d2d579e34aca337e90944422bca939a2ac9. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 44 | 4 | 0 | 0 | 17.924 |
| [Candidates](package/byte-check.json) | 44 | 4 | 0 | 0 | 17.266 |
| [Focused controls](controls/byte-check.json) | 22 | 0 | 0 | 0 | 13.005 |

66 of 70 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects dynamic application, allocation and a local tail call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1595 to 1596 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). vid/4 now agrees.

Require every private call site to supply a list subtraction. Use a typed nil test, delay the dynamic call to the nonempty path and restore preserved arguments in descending register order.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 12/12 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent used an untyped nil test and restored saved inputs in ascending order.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture covers subtraction with empty and nonempty results, a bad input, an unavailable module and an empty source. Public calls cover codec and flatten with and without inheritance. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
