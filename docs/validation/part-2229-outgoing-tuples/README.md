# Part 2229 — Outgoing tuple destinations

Base d590dbf76008e6fa3d6849974b216870d8fbed2e. OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 0c1c1107e07370b56396b4ed48c0244c0948d43a64f4cbb7ab947eb972ae0dfa. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 27 | 21 | 0 | 0 | 24.744 |
| [Trial](initial/trial/report.json) | 0 | 3 | 0 | 0 | 6.299 |
| [Candidates](package/byte-check.json) | 27 | 21 | 0 | 0 | 23.512 |
| [Controls](controls/byte-check.json) | 51 | 0 | 0 | 0 | 19.321 |

Controls were selected among 802 previous disassemblies with a construction in X0 followed by a move or another tuple, limited to 250000 bytes of diagnostic text. Separate output directories, one candidate and two control jobs, no compilation cache. Direct full file comparisons confirm 78 of 99, no gains or losses. 1267 other release paths were outside the measurement.

[Normalized functions](delta.json) rose from 1235 to 1239 of 1649. eunit_server:start_test/4 and watch/3, megaco_messenger_misc:encode_trans_request/2 and edoc_macros:expand_text/5 now match. [Remaining instructions](differences.tsv) and [pass groups](groups.json) cover the same 48.

The test helper initially specified Int32 for BigInteger operands ([CS0266](initial/parent-test-build.log)). Correcting its return type preserved the assertions. The [parent](initial/parent-focused.json) failed on outgoing destinations. [Selected tests](combined-tests.json) passed 434/434. Source plans, layout, admission and readiness passed.

[Windows ERTS](native/package-native.json) executed paired probes with plain tuples and records including guards, argument reuse and an earlier call. The release modules exercised command contents via a local process, escaped macro text and invalid transaction input. [Exports](native/smoke.json) were compared after loading 3 changed release pairs. Part 2129 remains the full regression baseline. The connected gate and uncached acceptance are pending.
