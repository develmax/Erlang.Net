# Part 2176 — Map arguments, message dispatch and record updates

Base d13f3afdb0d38d4e084a14a232e1aa12e362a6bc. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler hashes are SHA-256.

| Fresh Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 48 | 0 | 0 | 49.747 |
| [Before forwarding binary units](intermediate/report.json) | 1 | 47 | 0 | 0 | 32.136 |
| [Earlier matches on the same intermediate compiler](controls/byte-check.json) | 802 | 0 | 0 | 0 | 271.863 |
| [Final candidate comparison](package/byte-check.json) | 2 | 46 | 0 | 0 | 24.750 |

- Parent 14B4B5D8B3C808BB9CA1FC27C9698DA4E8645CD6AA62682B1D024A69546E0499. Intermediate F1A796B0B47C100544AA49E8512C5933EDDC5471BE6F2A604B926615C374AA10. Final 3F9D915B331FE0FC0D80C68DA2A3A3D979FD5BF5B5A95A4A6A36207DD4FE283C. Each run compiled into its own outputs without reusing generated modules. One worker for candidates and two for controls. Independent comparisons read the whole files and captured hashes and lengths.
- New matches are error_logger, heart. There were no losses. The earlier control set includes the original 12, the first 48, the later 72 and three controls. prim_eval uses the assembly input. The 850 distinct paths leave 516 unmeasured in this package. The earlier [census](../part-2161-guarded-scans/census/README.md) covers a different build.
- The last correction adds an optional unit to the record-update operand. Its sole non-default caller writes a proven binary in a protected two-argument mailbox. The frame, arity dispatch and message removal are mandatory before that path can emit. [Control scan](controls/control-scope.log) checks for those instructions on the previous generated images. No controls use this path. The 802 results belong to the intermediate compiler. Whole-corpus acceptance still requires a fresh build.

## Diagnostics and behavior

The [normalized function count](delta.json) moved from 678 to 733 of 1649, with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. The parent used fresh Part 2175 results. [First differences](differences.tsv) and [groups](groups.json) include unmatched definitions. Error_logger, heart, eunit_server and ct_slave account for the gains. Only the first two files are equal. For heart the first normalized match still lacked the binary unit in Type. Forwarding it to byte_size alone created a second type index at update_record. The final emitter reuses the proven unit for both operands.

[Windows ERTS](native/results.json) loaded and exercised both images in separate single-scheduler VMs for 14 pairs. Probes cover four release modules and ten independent programs. The heart probe registers its own process and checks request messages and failure without starting a watchdog. Other probes exercise literal callbacks, lookup failure, evaluation order, selective receive, guarded catches, record replacement, timeout, malformed payloads and simultaneous moves. All exit statuses and output bytes agree. The fixture instruction logs retain remaining differences including register allocation and constant propagation. These fixtures do not count as release images.

## Local checks

[Initial evidence](initial/) includes compiler diagnostics, a probe expectation corrected against OTP, a test source syntax error, the parent regression and four-module reports. The first dependency scan failed on CRLF tokenization. The two raw errors are under controls. [Intermediate tests](intermediate/) passed 593 of 594. The failing instruction fixture used the default literal reader for an external function. The corrected test uses the existing external-reference decoder, keeps every opcode check and rejects duplicate binary types. The intermediate compiler fails that added assertion. [Dependent tests](selected-tests.txt) passed 106/106 on the final compiler. Source layout, admission, native source plans, MFA evidence and [readiness](readiness-result.json) passed. Only checksum values changed in workflows. The full regression baseline remains Part 2129. Final connected regression and uncached 1,366-path comparison are pending.
