# Part 2209 — Tuple projections and common list prefixes

Base e42998b8306a8aa6c1088c28e98c8c9288e5c82c. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 3C7453207F55AE70D977AADFAAE6934303D6B96D87E119F9F32BC6E7B9C786EF. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2208 parent](initial/baseline/report.json) | 25 | 23 | 0 | 0 | 24.671 |
| [Fresh candidates](package/byte-check.json) | 25 | 23 | 0 | 0 | 23.179 |
| [Fresh controls](controls/byte-check.json) | 287 | 0 | 0 | 0 | 43.108 |

Independent reads checked 335 distinct whole files. 312 match and 23 differ, zero new or lost. The remaining 1,031 paths are outside this run. One candidate worker and up to two control workers used isolated output roots and no compilation reuse. Reference decoding was reused.

[Normalized instructions](delta.json) rose from 1180 to 1185 of 1649 reference functions, 0 lost. xmerl_uri now matches 22/31 reference functions, up from 17. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded and exercised two pairs in isolated VMs. The release probe checks SIP credentials, parameter prefixes, HTTP segments and FTP failures. The synthetic program covers one or two fields, malformed lists, non-tuple returns, an unknown tag, shared calls and overlapping prefixes. The pinned compiler warns that the longer prefix is unreachable when a shorter one precedes it. Both images select the earlier clause. Synthetic file bytes are outside the release comparison.

The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 659/659. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
