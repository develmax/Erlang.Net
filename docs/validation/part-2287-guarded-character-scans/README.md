# Part 2287 — Guarded character scans and shared exits

Base 6901d50d3d675a043904efd6bec1aa133bcc3278. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 2f06fb6c314e443c779dd8dacf9d97e13678cbc1257d11280c4d4bf3e5eb17dc. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 34 | 14 | 0 | 0 | 26.201 |
| [Candidates](package/byte-check.json) | 34 | 14 | 0 | 0 | 24.54 |
| [Controls](controls/byte-check.json) | 260 | 0 | 0 | 0 | 50.573 |

Direct byte checks confirm 294 of 308 files. No complete file gained or lost. Controls contain get_list and select_val in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2286](../part-2286-state-dispatch/README.md) measured 836/850 separately.

[Normalized functions](delta.json) rose from 1371 to 1374 of 1649. edoc_macros gained macro_name/3, macro_name_1/3, macro_name_2/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on repeated guard chains and unshared exits. The first [compiler build](initial/failed-compile.log) rejected two nullable tail arguments (CS8604). Require an explicit tail at both sites. An exported scanner must preserve the caller supplied accumulator. [Selected tests](combined-tests.json) passed 28/28. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise EDoc expansion, escaping, uppercase, numeric and whitespace input, exact integer exclusions, floats, improper counters, empty input and invalid names, callbacks, missing processes and timeouts. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
