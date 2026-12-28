# Part 2710 — Minor collections under max_heap_size

Windows x64, SDK 10.0.405, .NET runtime 10.0.11 and OTP 29.2.1. Run `escript minor.escript` with the pinned installation. Each [reference row](otp.txt) records fullsweep_after, prior minor requests, maximum words and the process exit. The managed fixture MinorHeapLimitChecks runs inside `runtime/process-info-default-supported-subset-public-registration`. Each actor retains a list of 100 integers in its dictionary. The minimum of 4,096 words rounds to 4,185. The maximum is enabled after warmup.

All 64 cases matched. There were 27 kills and 37 survivors with the expected minor_gcs. For this workload the first minor request falls back to a full sweep. At threshold zero every request does so. At positive thresholds a subsequent minor pass can reserve old space and promote survivors. The full sweep at the threshold includes that reservation before releasing it.

| Maximum words | Result in this fixture |
| ---: | --- |
| 4,500 | All killed |
| 6,500 | Only minor passes survive |
| 8,370 | Only full sweeps with a prior old heap are killed |
| 10,000 | All survive |

The runtime estimates copying space from local generation occupancy, stack slots, heap classes and fragments. Old space is tracked even before the maximum is enabled and updated after successful collection. The reservation is a policy estimate and does not inflate physical process_info counters. Exact ERTS layout, binary-driven fallback, pre-sweep root timing and warning multiplicity during fallback remain unverified. The opaque host path is unchanged.

[Native tests](native-stable.json) and [regression](regression-stable.json) cover 441 distinct cases of 10,746. Replay ExactCases with repeated --case options and the isolated host from [Part 2708](../part-2708/README.md). [Paired results](report.json) reuse [Part 2706 inputs](../part-2706/README.md) for 3,532 calls per route. [Source bindings](pins.json) passed. Readiness retains the historical Part 2649 full input.
