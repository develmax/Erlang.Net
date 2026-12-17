# Part 2223 — Comparison effects

Base 0b2a53b81c7e1be41fe8714d670f4e4af31bee18. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9b9e25133f59e0e39b4aa7ecdc1e9ac435181a4ad164c2c61c99c8914fa90316. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 22.28 |
| [First trial](initial/trial/report.json) | 0 | 1 | 0 | 0 | 6.299 |
| [Second trial](initial/revised/report.json) | 0 | 1 | 0 | 0 | 4.709 |
| [Candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 24.683 |
| [Completed controls before interruption](controls/byte-check.json) | 81 | 0 | 0 | 0 | ~93.4 |
| [Remaining controls](remaining/byte-check.json) | 4 | 0 | 0 | 0 | 77.152 |

The 85 selected controls had BIFs and either negation or false with is_ne_exact in the previous disassembly of 802 controls. No compilation results were reused between builds. A host restart interrupted the control run after [81 rows](controls/report.json.progress.jsonl). Time for this group is the progress file creation to last-write interval. Its final receipt was unavailable. The compiler hash was checked against the 48-file receipt before finishing the four outstanding paths. All 133 files were compared independently using full byte arrays. 111 match, 22 differ, no gains or losses. 1233 paths were outside this run.

[Normalized functions](delta.json) rose from 1228 to 1229 of 1649 with no losses. diameter_reg:insert/2 now matches, leaving 43/47 matching functions. [Residuals](differences.tsv) and [groups](groups.json) retain instruction-level details.

[Windows ERTS](native/package-native.json) loaded and executed two pairs. diameter_reg ran through registration, duplicate insertion, removal, notification and process death. comparison_effect_probe exercised both short-circuit outcomes, numeric and exact comparisons, an unknown non-boolean and a predicate used again. Output hashes agree. The synthetic fixture is outside the release count.

The [parent](initial/parent-focused.json) retained redundant tests. The [first run](initial/focused-0.log) passed 228/229 plus a separate whole-module test. The new lookup fixture also tests its X0 argument at entry. The corrected assertion requires that check followed by the Y predicate check. The [interrupted retry](initial/corrected.log) was resumed for [that case alone](resumed.json). [Combined coverage](combined-tests.json) was 230/230 with unchanged compiler. Layout, admission, source plans and readiness passed. The full regression baseline remains Part 2129. The connected regression and uncached release acceptance remain pending.
