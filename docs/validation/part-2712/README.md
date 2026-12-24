# Part 2712 — Automatic collection under young binary pressure

Windows x64, SDK 10.0.405, .NET runtime 10.0.11 and OTP 29.2.1. Run `escript automatic.escript` with the pinned installation. Each [reference row](otp.txt) contains words per binary, request number, minor_gcs immediately before and after an explicit minor request, and four OTP diagnostic sizes for young and old binary usage and limits. Only the two public counts are compared.

CheckBinaryPromotion runs in `runtime/process-info-default-supported-subset-public-registration`. After retaining a 100-element list and requesting a full sweep, each actor stores one binary before request one and a second before request three. The six digits in each column below are successive counts. The managed test compares 168 observations across 84 requests.

| Words per binary | Before | After |
| --- | --- | --- |
| 0, 20000, 23210 | 012345 | 123456 |
| 23211, 23212, 30000, 40000, 46421 | 012340 | 123401 |
| 46422 | 012010 | 120101 |
| 46423, 50000, 131072 | 121010 | 200101 |
| 75000, 524288 | 120101 | 201010 |

Young pressure triggers above the current limit. At 46,423 words the first automatic pass has already raised the counter before the first explicit request. At 75,000 words the adjusted limit absorbs the second allocation. These sequences include the open 46,423-word case from [Part 2711](../part-2711/README.md).

The owned call bridge samples pressure before importing arguments and checks again once the new frame owns its roots. BEAM heap checks use the same collection request after applying Live. The normal collector chooses whether to fall back to a full sweep. The fixture exercises the owned call route. It does not establish exact placement at every BEAM instruction, concurrent writable growth, warning timing or physical heap equivalence.

[Native cases](native-stable.json) and [regression](regression-stable.json) cover 463 distinct cases of 10,746. Replay ExactCases with repeated --case options and the isolated host from [Part 2708](../part-2708/README.md). [Paired results](final-report.json) reuse [Part 2706 inputs](../part-2706/README.md) for 3,532 calls per route. [Source bindings](pins.json) passed. Readiness retains the historical Part 2649 full input.
