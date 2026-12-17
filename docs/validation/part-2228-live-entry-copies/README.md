# Part 2228 — Live entry arguments and closed handlers

Base e7ec2ae923099303690418ce784efb6186c6b40f. OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 a024aee2b6cc1df6d4bf9b973d50909c09b6b3400ff5e4cad462e57db15823a5. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 27 | 21 | 0 | 0 | 24.589 |
| [Trial](initial/trial/report.json) | 0 | 2 | 0 | 0 | 6.645 |
| [Early candidates](early/package/report.json) | 27 | 21 | 0 | 0 | 24.077 |
| [Early controls](early/controls/report.json) | 45 | 1 | 0 | 0 | 113.821 |
| [Final candidates](package/byte-check.json) | 27 | 21 | 0 | 0 | 24.744 |
| [Final controls](controls/byte-check.json) | 46 | 0 | 0 | 0 | 117.771 |

Selected controls had a catch and external tail call, or an allocation and saved argument reload sequence in the previous 802 disassemblies. Workers used separate directories with one candidate job and two control jobs. Final direct full array comparisons confirm 73 of 94. No gains or losses against the parent. 1272 paths were outside this comparison.

[Normalized functions](delta.json) rose from 1233 to 1235 of 1649. tls_record_1_3:cipher_aead/5 and megaco_messenger_misc:incNum/1 match. Both files still differ. [Remaining instructions](differences.tsv) and [pass groups](groups.json) cover the 48.

The [parent](initial/parent-focused.json) failed the new regression. Moving a reload before frame compaction broke [caught list roots](early/focused-0.log), [checked tuple projections](early/focused-240.log) and [try stack layout](early/focused-single.log). The caught list in snmp_verbosity:process_args/2 retained six slots instead of three. This lost one control in the early build. Forwarding after final frame and handler scheduling restored it. The changed phase affects the selected pass dependencies, so the entire focused scope was rebuilt. [Final tests](combined-tests.json) passed 365/365 including an overwrite barrier. Layout, source plan, admission and readiness passed.

[Windows ERTS](native/package-native.json) executed paired examples for transaction reply projection, malformed TLS arguments, caught list traversal, counter insertion, a second increment, argument rotation and failure during size evaluation. The release helpers for size and counter are private. Their behavior was exercised through corresponding independent fixtures. [Module load and export checks](native/smoke.json) cover 17 changed release pairs. [SNMP](native/snmp.json) runs the real process_args/2 through printc/4 in the original, early and corrected images. The archive check initially expected two pairs and was corrected to validate all four recorded pairs without rerunning them. Fixtures are outside release counts. Part 2129 remains the full regression baseline. The final connected gate and uncached acceptance remain pending.
