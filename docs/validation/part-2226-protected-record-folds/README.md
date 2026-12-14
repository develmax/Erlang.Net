# Part 2226 — Protected record folds

Base d42beb316d2965b512bc7064f994e60d446f5124. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 dfec3d0020cc2036f106ed2ceb4196ef58e20e945c1841e6e046a4e9a9a2df21. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 25.567 |
| [Trial](initial/trial/report.json) | 0 | 1 | 0 | 0 | 5.139 |
| [Candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 22.933 |
| [Controls](controls/byte-check.json) | 101 | 0 | 0 | 0 | 183.294 |

The selected controls had try_case and either a closure or a record update in the previous disassembly of 802 controls. One candidate and two control workers used isolated directories without reusing compilation results. All 149 files were compared independently using full byte arrays. 127 match, 22 differ, no gains or losses. 1217 paths were outside this run.

[Normalized functions](delta.json) rose from 1231 to 1232 of 1649 with no losses. diameter_reg:down/2 now matches at 46/47 matching functions. [Residuals](differences.tsv) and [groups](groups.json) retain instruction-level details.

[Windows ERTS](native/package-native.json) loaded and executed two pairs. diameter_reg ran through registration, duplicate insertion, removal, notification and process death. cleanup_fold_probe exercised normal cleanup, exception reason and top frame, failure before entry and malformed records. Output hashes agree. An initial eval used the stack trace in a guard. Both VMs rejected it with stacktrace_guard. The corrected eval checks the trace in the catch body. The fixture is outside the release count.

The [parent](initial/parent-focused.json) failed the new regression. [Selected tests](combined-tests.json) passed 354/354. Layout, admission, source plans and readiness passed. The full regression baseline remains Part 2129. The connected regression and uncached release acceptance remain pending.
