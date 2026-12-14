# Part 2211 — Nested product returns and sibling frame slots

Base 74d7f7e04567105e6521b9619d00dfb18f10a197. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 2C153C5235903122A98DCB15B80F78E5267862ACEA24EE55FC1899954E55B637. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2210 parent](initial/baseline/report.json) | 25 | 23 | 0 | 0 | 23.408 |
| [Fresh candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 25.969 |
| [Fresh controls](controls/byte-check.json) | 802 | 0 | 0 | 0 | 292.014 |

Independent reads checked 850 distinct whole files. 828 match and 22 differ. xmerl_uri is newly equal, with zero losses. Its SHA-256 is F5476549F364883188856FA0B664165E849AE4B888FBFAA6CA0E247CDF7F6EAE. The remaining 516 paths are outside this run. One candidate worker and up to two control workers used isolated output roots and no compilation reuse. Reference decoding was reused.

[Normalized instructions](delta.json) rose from 1189 to 1194 of 1649 reference functions, 0 lost. xmerl_uri now matches 31/31 reference functions, up from 26. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded and exercised two pairs in isolated VMs. The release probe checks HTTP, FTP and SIP parsing, including the original FTP case_clause and its source location. The synthetic program checks a missing mode, an invalid conversion, both checked triple failures, an unknown selector and the unused sibling slot. Synthetic file bytes are outside the release comparison.

The [initial compiler build](initial/a-build.log) found a name collision with a closure helper. The new operation now has a separate name. An [intermediate comparison](initial/d/report.json) differed in Code and Attr because the shorter path trimmed Y0 despite no reaching write. The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 674/674. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
