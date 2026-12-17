# Part 2205 — Closed scalar inputs and binary assertions

Base 31865289bacf575cdd7c0c2f90325af14c28dc33. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 58233C673CBA3F29524E2B7E407C6216484619CC2CA0ADEDA7832F1D2A64E562. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2204 parent](initial/baseline/report.json) | 24 | 24 | 0 | 0 | 23.44 |
| [Fresh candidates](package/byte-check.json) | 24 | 24 | 0 | 0 | 22.861 |
| [Fresh controls](controls/byte-check.json) | 287 | 0 | 0 | 0 | 42.546 |

Independent reads checked 335 distinct whole files. 311 match and 24 differ, zero new or lost. The remaining 1,031 paths are outside this run. One candidate worker and up to two control workers used isolated output roots and no compilation reuse. Reference decoding was reused.

[Normalized instructions](delta.json) rose from 1147 to 1158 of 1649 reference functions, 0 lost. diameter_types now matches 20/25 reference functions, up from 9. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded and exercised two pairs in isolated VMs. The release probe checks time, URI decoding, empty identities, invalid UTF-8, numeric codecs, short input and zero-filled binary returns. The synthetic module covers closed and exported selectors, short and long integer fields, empty binaries, alias matching and checked list projections of a different length. Synthetic file bytes are outside the release comparison.

The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 525/525. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
