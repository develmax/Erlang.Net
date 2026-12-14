# Part 2200 — Record guards and shared stack lifetimes

Base 9a4225c4f4d6183f0bf7531dc56a766e77f9c083. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 B9C7145B6F98A7E31669069A4FE7C7642FD7A047365FA7322167681441AB89E5. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2199 parent](initial/baseline/report.json) | 21 | 27 | 0 | 0 | 24.415 |
| [Fresh candidates](package/byte-check.json) | 22 | 26 | 0 | 0 | 22.787 |
| [Fresh focused controls](controls/byte-check.json) | 286 | 0 | 0 | 0 | 41.407 |
| [Fresh remaining controls](remaining/byte-check.json) | 516 | 0 | 0 | 0 | 231.908 |
| [Related transport](additional/byte-check.json) | 0 | 1 | 0 | 0 | 6.083 |

Independent whole-file reads confirm 824 equal and 27 different across 851 distinct paths with a single compiler. All 802 prior controls are retained, including the first 12. prim_eval uses its assembly source. megaco_udp is new on the 48 candidates. No whole-file losses. The other 515 paths were outside this run. Inputs and generated outputs are separate. Workers used one candidate lane and up to two control workers, fresh output roots and no compilation reuse. Final corpus acceptance is pending.

[Normalized instructions](delta.json) rose from 1084 to 1101 of 1649 reference functions, including all 31 in megaco_udp. The separate [megaco_tcp delta](additional/delta.json) rose from 29 to 33 of 49 with zero lost. The [first differences](differences.tsv) and [grouping](groups.json) retain prior diagnostic categories. The rank-opcode-differences.eval reader reused reference decoding.

[Windows ERTS](native/results.json) loaded and executed seven pairs in separate VMs. Both transports reject invalid handles. UDP also rejects an invalid statistics request. asn1rt_nif ran its on-load path and decoded a BER integer. Four synthetic modules test guards, effects, membership and call paths. Outputs agree. The transport probes do not start services.

The initial [30 of 31](initial/a/delta.json) result retained an extra line on a local tail. [Initial controls](initial/first/controls/report.json) exposed an earlier asn1rt_nif regression. The isolated Part 2186 and 2187 runs bracket it. [Diagnostic chain](initial/trace0/report.json) and [single cell](initial/trace1/report.json) isolate an argument kill. The [remap](initial/remap/controls/report.json) left one redundant init_yregs at the join. A slot with only one definition and a proven fallthrough to the pre-call kill no longer needs that duplicate. Preserve initialization on bypasses. The diagnostic trace build error and [locked output](initial/locked-build.log) are retained. The premature reflection probe was stopped before rebuilding and using the final DLL.

[Four parent failures](initial/parent-focused.json) and [811 passing cases](selected-tests.txt) cover positive and negative paths. Source checks, layout and [readiness](readiness-result.json) passed. The prior full managed run is Part 2129. The correct Part 2199 base is edc1ba1bd97a2619cd77616f4d0441b9a1830500. Its archived report contains a transcription error.
