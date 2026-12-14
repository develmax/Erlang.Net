# Part 2208 — Ordered scan guards and field ranges

Base 6d6c0d797c99c2f34a1c021c4e3f7914c3347930. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 5D1BA891AB734E31C99C6BE2604FAAC028E2E32BA8026CA8A1D771D500AF017F. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2207 parent](initial/baseline/report.json) | 25 | 23 | 0 | 0 | 25.689 |
| [Fresh candidates](package/byte-check.json) | 25 | 23 | 0 | 0 | 24.671 |
| [Fresh controls](controls/byte-check.json) | 287 | 0 | 0 | 0 | 44.841 |

Independent reads checked 335 distinct whole files. 312 match and 23 differ, zero new or lost. The remaining 1,031 paths are outside this run. One candidate worker and up to two control workers used isolated output roots and no compilation reuse. Reference decoding was reused.

[Normalized instructions](delta.json) rose from 1174 to 1180 of 1649 reference functions, 0 lost. xmerl_uri now matches 17/31 reference functions, up from 11. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded and exercised two pairs in isolated VMs. The release probe checks escapes, rejected schemes, HTTP and FTP with credentials. Both VMs raised case_clause for the FTP query in the initial probe. The corrected probe verifies the reason and frame at line 151. The synthetic program covers a shorter alphabet, a different escape marker, closed three-bit fields and an exported open selector. Synthetic file bytes are outside the release comparison.

The [first build](initial/a-build.log) failed on an inaccessible helper. The emitter now shares exact literal tests. The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 659/659. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
