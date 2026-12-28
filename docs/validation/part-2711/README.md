# Part 2711 — Binary pressure and minor collection fallback

Windows x64, SDK 10.0.405, .NET runtime 10.0.11 and OTP 29.2.1. Run `escript promotion.escript` with the pinned installation. Each [reference row](otp.txt) gives words per binary, request index, minor_gcs and the used and limit words for young and old binaries, in that order. The managed test checks the public minor_gcs count. The four diagnostic sizes are OTP observations only.

Each actor retains a 100-element list, forces one full sweep, then requests six minor collections. It retains a new binary before requests one and three. The managed fixture CheckBinaryPromotion runs within `runtime/process-info-default-supported-subset-public-registration`.

| Words per binary | Observed minor_gcs sequence | Managed comparison |
| --- | --- | --- |
| 0, 20000, 23210 | 1 2 3 4 5 6 | Matched |
| 23211, 23212, 30000, 40000, 46421 | 1 2 3 4 0 1 | Matched |
| 46422 | 1 2 0 1 0 1 | Matched |
| 46423 | 2 0 0 1 0 1 | OTP only |

The old virtual heap starts at 46,422 words. Reaching its limit during promotion forces the next request to sweep both generations. At 46,423 words OTP already counts two collections after the first request. The host fixture makes explicit requests and does not reproduce the automatic allocation checkpoint. This last row is excluded from the 54 matched counts.

The collector partitions published header charges by generation after sweeping. Writable growth updates the retained charge as well as new pressure. Virtual limits grow above the upper occupancy boundary and can halve at low occupancy. Physical heap counters remain separate. Automatic GC placement, concurrent writable changes, exact ERTS geometry and warning multiplicity remain open.

[Native cases](native-stable.json) and [regression](regression-stable.json) cover 441 distinct cases of 10,746. Replay ExactCases with repeated --case options and the isolated host from [Part 2708](../part-2708/README.md). [Paired results](final-report.json) reuse [Part 2706 inputs](../part-2706/README.md) for 3,532 calls per route. [Source bindings](pins.json) passed. Readiness retains the historical Part 2649 full input.
