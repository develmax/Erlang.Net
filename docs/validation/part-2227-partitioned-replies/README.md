# Part 2227 — Partitioned reply frames

Base 88b93c8ac33363bec73d370a6e00e2196327e914. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ba79e5b957f3430134357032456c7fdf7ae532ddbb7a77fe0dc9ac888ec9abce. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 22.933 |
| [Trial](initial/trial/report.json) | 1 | 0 | 0 | 0 | 4.812 |
| [Candidates](package/byte-check.json) | 27 | 21 | 0 | 0 | 24.589 |
| [Controls](controls/byte-check.json) | 159 | 0 | 0 | 0 | 205.203 |

Selected controls had both select_tuple_arity and select_val in the previous disassembly of 802 controls. One candidate and two control workers used separate directories without compilation-result reuse. Direct full array comparisons confirm 186 of 207 files. The sole gain is diameter_reg.beam (1fe6539542198cd54fffd784a22a567622b8fb89ed62780f418d71ae24016e71, 14044 bytes). No losses. 1159 paths outside the measurement.

The [normalized function count](delta.json) rose from 1232 to 1233 of 1649. All 47 functions in diameter_reg now agree. [Residuals](differences.tsv) and [groups](groups.json) retain first differing instructions and provisional pass classifications.

[Windows ERTS](native/package-native.json) loaded and executed both pairs. diameter_reg ran insertion, duplicate handling, notifications, removal and process death. The independent request_rows_probe changes key order, names and effects. It checks both list branches, invalid list and boolean values, malformed heads, cleanup on normal and exceptional edges and state projections. Fixture compiler input paths differ. The fixture is outside release counts.

The [parent regression](initial/parent-focused.json) failed before the fix. The test also requires a badmatch exit when an external producer has no fixed tuple proof. [Selected tests](combined-tests.json) passed 466/466. Layout, source plans, admission and readiness passed. Part 2129 remains the full regression baseline. The final connected gate and uncached acceptance are pending.
