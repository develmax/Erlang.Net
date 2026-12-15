# Part 2237 — Measured products and observed callbacks

Base b01201dc662b2321d3f02d0087f305f66831d0ad. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 b2313f3e81e0c1b6274192b6264371e4b0909d3287192fb0c2357ec639e9c4dc. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 27 | 21 | 0 | 0 | 25.283 |
| [Candidates](package/byte-check.json) | 28 | 20 | 0 | 0 | 23.529 |
| [Controls](controls/byte-check.json) | 170 | 0 | 0 | 0 | 28.151 |
| [Remaining controls](remaining/byte-check.json) | 632 | 0 | 0 | 0 | 259.808 |
| [Distinct paths](wide.json) | 830 | 20 | 0 | 0 | — |

Direct comparisons confirm 830 of 850 files, including the assembly input prim_eval. Gained megaco_messenger_misc.beam, 16672 bytes, SHA-256 3e96c6873a70762a2a62a9a6bfc9b9c38a8e7e7aed470d4163f4b3632c635f0f. No losses. Selected controls had catch_end, gc_bif length or update_record in earlier disassemblies up to 150000 bytes. Separate output paths, one candidate and two control jobs, no compilation reuse. 516 paths were outside this comparison.

[Normalized functions](delta.json) rose from 1251 to 1253 of 1649. megaco_messenger_misc reached 22/22 with encode_segmented_trans_reply/2 and do_send_message/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover all 48 candidates.

[Parent regression](initial/parent-focused.json) reproduced the shared frame and untrimmed callback paths. [Initial compilation](initial/trial-build.log) exposed CS0119. Qualifying Erlang.Pattern.Tuple resolved the collision. [First byte comparison](initial/fixed/report.json) showed a one-byte Type payload difference even with 22/22 functions. A successful binary guard entails a size unit of eight, encoded by OTP beam_types as unit minus one. The regression test inspects the typed byte_size operand. [Final tests](combined-tests.json) passed 458/458. Layout, source plans, admission and readiness passed.

[Windows ERTS](native/package-native.json) loaded and ran paired release and independent fixtures. Both check the size boundary and callback branches including cancellation, error, exit and an unexpected value. A local stub avoids network activity. Extra checks include improper input, a nonnumeric bound and failed record matches. Both initial console transcripts contain different timestamps and only two flushed error reports. The raw transcripts and digests are in initial. After fixing a path separator in the standalone test launcher, the [targeted repeat](native/callback/package-native.json) captured all three logger messages before formatting, verified the count and compared their full contents and order. [Exports](native/smoke.json) match. The last complete regression remains Part 2129. Full release acceptance pending.
