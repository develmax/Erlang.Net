# Part 2210 — Cursor lifetimes and private state ranges

Base 5301022840b6c8d8996a4ed525c16f0bb2650b6a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 DD8F6697C14EA3B5EFA62A0FAB9903EBAC66C837EE1371EA8C1A361268E2BFC0. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2209 parent](initial/baseline/report.json) | 25 | 23 | 0 | 0 | 23.179 |
| [Fresh candidates](package/byte-check.json) | 25 | 23 | 0 | 0 | 23.408 |
| [Fresh controls](controls/byte-check.json) | 287 | 0 | 0 | 0 | 42.572 |

Independent reads checked 335 distinct whole files. 312 match and 23 differ, zero new or lost. The remaining 1,031 paths are outside this run. One candidate worker and up to two control workers used isolated output roots and no compilation reuse. Reference decoding was reused.

[Normalized instructions](delta.json) rose from 1185 to 1189 of 1649 reference functions, 0 lost. xmerl_uri now matches 26/31 reference functions, up from 22. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded and exercised two pairs in isolated VMs. The release probe checks FTP credentials, separator retention, IPv4 and host names, SIP parameters, invalid schemes and FTP query failure. The synthetic program uses different delimiter, state and bit values, a public entry with no closed input domain and two distinct terminal computations. It checks floats and nonnumeric terms as well as malformed tails. Synthetic file bytes are outside the release comparison.

The [initial compiler build](initial/a-build.log) rejected two nullable tails with CS8604. Both patterns now require an explicit wildcard variable. The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 659/659. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
