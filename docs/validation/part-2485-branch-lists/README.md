# Part 2485 — Preserve proper list facts in independent success branches

Base 833e3ffbe4da10aaf842767905f9bc5f65f21496. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 48ab382d15505dc78b3c06fecb5b499e066b9d433a6324334102fe7ca8a9e861. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 18.785 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 17.043 |
| [Focused controls](controls/byte-check.json) | 152 | 0 | 0 | 0 | 164.553 |

156 of 176 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects comprehension helpers with list extraction and a nonempty test. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 458 to 459 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). '-do_init/1-lc$^0/1-0-'/2 now matches in the normalized comparison.

Visit each successful try clause independently. A completed length BIF in strict arguments proves a proper list for later expressions on that path, including record update values. Keep exception handlers, short circuits and other paths outside the proof. The measured row comprehension also avoids a redundant malformed tail block.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 78/78 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a generator error block on a proven path. An initial callback probe expected a different code_change result. Corrected the probe against the pinned source and reference VM.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The synthetic fixture checks literal list binding in a try arm, side effects, a negative unknown source and a completed length call before updating a record. The example callbacks run in Windows ERTS without opening a window. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
