# Part 2206 — Captured segment widths and guarded conversions

Base ec9f7c6d14e237e51791940a38ef647811f7c849. Pinned Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. [Compiler and file hashes](build.json). Compiler SHA-256 81BAD7A0C3AF8792DC29E2195C4828BA62C732E7E250FA0EEA21F8B8764664D0.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent candidates](initial/baseline/report.json) | 24 | 24 | 0 | 0 | 22.861 |
| [Fresh candidates](package/byte-check.json) | 25 | 23 | 0 | 0 | 23.007 |
| [Fresh controls](controls/byte-check.json) | 287 | 0 | 0 | 0 | 43.523 |

Independent byte comparisons cover 335 distinct paths, 312 equal and 23 different. Gained diameter_types. No lost matches. The remaining 1031 paths are outside this run. One candidate worker and two control workers used separate output directories. Only reference decoding was reused.

[Normalized instructions](delta.json) rose from 1158 to 1163 of 1649 reference functions, 0 lost. All 25 reference functions in diameter_types matched even in the [first attempt](initial/a/report.json). The 14860-byte image lacked the lower bounds of partially refined numeric values. The [second attempt](initial/b/report.json) preserved an extra type for the writable accumulator. The final image preserves its byte alignment. [First remaining differences](differences.tsv) and [grouped work](groups.json).

The first [ERTS probe](initial/b-diameter_types-original.log) expected an error for a valid extension with header 257. Both images returned the valid pair. The [corrected probe](native/diameter_types.eval) uses header 1 with a truncated payload, and checks extension handling separately. [Two pairs](native/results.json) loaded and executed in separate Windows VMs. Cases cover both IP widths, failed prefix reads, shifts at the rollover, guard exclusions, a non-record input and an improper generator. The independent [fixture](native/segments_probe.erl) varies header size, divisor, product shape and field counts. Its bytes are outside the release count.

[Parent test failure](initial/parent-focused.json). [Focused tests](selected-tests.txt) passed 546/546. Source admission, source plans, layout and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. Full connected regression and fresh acceptance across 1,366 paths are pending.
