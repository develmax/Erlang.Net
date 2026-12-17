# Part 2225 — Projected callback arguments

Base e9884e9d247727d58bbf19dccc4fe305167f34d0. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 1a215b21393ea0cf9fdf5bd0283e5768522382e2b74e2c67cae7f90646ec2e12. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 24.838 |
| [Trial](initial/trial/report.json) | 0 | 1 | 0 | 0 | 5.281 |
| [Candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 25.567 |
| [Controls](controls/byte-check.json) | 251 | 0 | 0 | 0 | 40.065 |

The selected controls had make_fun3 and a select_val or foldl call in files under 130000 bytes in the previous disassembly of 802 controls. One candidate and two control workers used isolated directories without reusing compilation results. All 299 files were compared independently using full byte arrays. 277 match, 22 differ, no gains or losses. 1067 paths were outside this run.

[Normalized functions](delta.json) rose from 1230 to 1231 of 1649 with no losses. diameter_reg:flush/3 now matches at 45/47 matching functions. [Residuals](differences.tsv) and [groups](groups.json) retain instruction-level details.

[Windows ERTS](native/package-native.json) loaded and executed two pairs. diameter_reg ran through registration, duplicate insertion, removal, notification and process death. fold_inputs_probe exercised a private pair argument, an open pair argument, unknown selectors, malformed pairs and passthrough results. Output hashes agree. The fixture is outside the release count.

The [parent](initial/parent-focused.json) failed the new regression. [Selected tests](combined-tests.json) passed 365/365. Layout, admission, source plans and readiness passed. The full regression baseline remains Part 2129. The connected regression and uncached release acceptance remain pending.
