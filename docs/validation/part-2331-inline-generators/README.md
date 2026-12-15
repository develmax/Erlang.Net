# Part 2331 — Explicit inlining in comprehension scopes

Base 6c1f89a076f764ec5e24c7dff32fee87b6f7848f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 6b86bfda0ff5a02bd2a19b720b11b82aa04a27931d2767c7542d7f129dcd095b. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 39 | 9 | 0 | 0 | 23.693 |
| [Candidates](package/byte-check.json) | 39 | 9 | 0 | 0 | 21.688 |
| [Controls](controls/byte-check.json) | 29 | 0 | 0 | 0 | 63.85 |

68 of 77 whole files agree. No gains or losses. Controls include 17 sources with inline and either comprehension syntax or fewer than 150000 bytes, plus 12 additional generator sources. One candidate worker and two control workers. [Part 2330](../part-2330-protected-zip-loops/README.md) measured 841/850 on its own compiler.

[Normalized functions](delta.json) remain 1458/1649 and binary remains 28/46. [Residual calls](residual-calls.json) to the two explicitly inlined helpers fell from 16 to zero in binary and from three to zero in the separate fixture. Both pairs of unused functions disappeared. The release binary still lacks two lifted binary-comprehension helpers. See [first mismatches](differences.tsv) and [groups](groups.json).

[Parent failure](initial/parent-focused.json) demonstrates retained callees. The [selected tests](combined-tests.json) passed 48/48, including a control without inline. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover byte and list generators, a filter and a failing body. [Extended checks](native/wide/results.json) exercised both cases of hex encoding and decoding with lengths 0, 1, 7, 8, 9 and 256 including all byte values and three invalid inputs. [Exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
