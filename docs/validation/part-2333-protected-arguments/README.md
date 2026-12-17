# Part 2333 — Guarded calls and original exception arguments

Base 50df4b50acd98442d2d4e56b4fcd53d979965b3e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 fc7688b42ccd7dd5170bc7b0b45909611ca125d91faf23755613a15cd0178f5a. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 39 | 9 | 0 | 0 | 25.995 |
| [Candidates](package/byte-check.json) | 39 | 9 | 0 | 0 | 31.642 |
| [Controls](controls/byte-check.json) | 70 | 0 | 0 | 0 | 32.154 |

109 of 118 whole files agree. No file gains or losses. Controls selected from small prior disassemblies using list construction with exception handlers or atom selection and error/3. One candidate worker and two control workers. [Part 2330](../part-2330-protected-zip-loops/README.md) measured 841/850 separately.

[Normalized functions](delta.json) increased from 1464 to 1469 of 1649. binary moved from 34 to 39 of 46. See [first mismatches](differences.tsv) and [groups](groups.json).

[Parent failure](initial/parent-focused.json) demonstrates unnecessary spills in exception exits. The [selected tests](combined-tests.json) passed 152/152, including a control with additional error arguments. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover forwarding, tuple spreading, added constants, mode switches, rejection paths and error stack arguments. [Extended checks](native/wide/results.json) exercise both hex cases at lengths 0, 1, 7, 8, 9 and 256, every byte, invalid characters, partial bits, bin_to_list, replace and exception metadata. [Exports](native/smoke.json) matched. The extended probe first looked for package/report.json while the comparator was still writing it. It ran after the file appeared. Final regression and uncached acceptance remain pending.
