# Extended comparison for Part 2230

Source 1938ec92c261780710bd87e5aea34dedce39f67e. Compiler SHA-256 7e77e1b7c8740acbf5bb86a85427048aa56f7b84ae8202d401322aadb0d8dae2. Pinned Windows OTP 29.1.1. [Complete path and digest inventory](wide.json). No cached compilation results.

| Disjoint scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Candidates](../../part-2230-record-carriers/package/byte-check.json) | 27 | 21 | 0 | 0 | 26.227 |
| [Selected controls](../../part-2230-record-carriers/controls/byte-check.json) | 341 | 0 | 0 | 0 | 46.211 |
| [Interrupted run](remaining/byte-check.json) | 18 | 0 | 0 | 0 | 430.426 summed worker time |
| [Remaining controls](resume/byte-check.json) | 443 | 0 | 0 | 0 | 48.551 |

A host restart interrupted the run of 461 controls. All 18 completed files were retained and compared directly against the reference. The [progress journal](remaining/report.json.progress.jsonl) survives. The interrupted process has no final receipt or wall time. The compiler digest was checked before starting and before resuming. Only the other 443 inputs were submitted to a fresh output location.

All 802 controls match, including the assembly input prim_eval. Across 850 distinct paths, 829 whole files match and 21 differ. Compared with Part 2216 the gain is diameter_reg, no losses. The other 516 paths were outside this measurement. This is the parent compiler of Part 2231. No later results are added to the count.
