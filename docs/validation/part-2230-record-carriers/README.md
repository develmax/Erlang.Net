# Part 2230 — Record carriers across checked projections

Base 646ea4bffc578635eac0a93a509cab562e27122e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 7e77e1b7c8740acbf5bb86a85427048aa56f7b84ae8202d401322aadb0d8dae2. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 27 | 21 | 0 | 0 | 23.512 |
| [Trial](initial/trial/report.json) | 0 | 1 | 0 | 0 | 4.94 |
| [Candidates](package/byte-check.json) | 27 | 21 | 0 | 0 | 26.227 |
| [Controls](controls/byte-check.json) | 341 | 0 | 0 | 0 | 46.211 |

The controls were drawn from 802 previous disassemblies containing a tagged tuple test with badrecord, apply or a badmatch using X1, up to 125000 bytes of diagnostic text per file. One candidate and two control jobs used separate paths without reusing compilation results. Direct full byte checks confirm 368 of 389. No gains or losses of complete files. 977 other release paths outside this measurement.

[Normalized functions](delta.json) rose from 1239 to 1242 of 1649. The trial fixed encode_message/2 and transform_transaction_reply/2. compose_message/3 required folding a fresh assignment before return. megaco_messenger_misc now matches in 11/22 functions. [Residuals](differences.tsv) and [groups](groups.json) cover the same 48 files.

The [parent](initial/parent-focused.json) failed the new regression. [Focused tests](combined-tests.json) passed 381/381, including a repeated binding that must retain the match failure. Layout, checksums, admission and readiness passed. [ERTS](native/package-native.json) ran paired native probes of the release and a separate module with different record sizes and field positions. Both exercise nested field failure, integer guards and badmatch exits on both branches. The independent fixture also exercises successful dynamic dispatch and a missing module. [Exports](native/smoke.json) were compared after loading 1 changed release pairs. Part 2129 remains the full regression baseline. Connected regression and uncached acceptance remain open.
