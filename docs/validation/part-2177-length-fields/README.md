# Part 2177 — Length-prefixed fields and computed calls

Base 5ee8c1cd229b047018ca218d047f1f3cb74749e4. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 B26140D0568CEFD34C216A824F7ABE6D31F827C24CAEED54A62FD4BBEFA76595.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2176 parent](initial/baseline/report.json) | 2 | 46 | 0 | 0 | 24.750 |
| [Fresh candidates](package/byte-check.json) | 3 | 45 | 0 | 0 | 33.817 |
| [Fresh controls](controls/byte-check.json) | 802 | 0 | 0 | 0 | 317.532 |

The 48 candidates are unchanged. ssh_agent joins error_logger and heart with no losses. All 802 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. Total 805 equal and 45 different on 850 distinct paths. Another 516 paths remain outside these runs. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2176. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 733 to 746 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for five pairs in separate single-scheduler VMs. The release probe checks four dynamic callback paths with an absent target. No agent or network connection is required. Four independent fixtures exercise multiple call results, rebinding, projected records, closure capture, invalid lists, exact byte counts, unaligned tails, wrong tags, failed assertions and the distinction between head and body failure. All exit codes and output bytes agree. Fixture instruction logs are diagnostic only. Malformed input, return value and effect checks are bounded.

The [parent regression](initial/parent-focused.json) exposed the move order and frame size. [First iteration](initial/a/report.json) had 11/16 matching functions. [Second iteration](initial/b/report.json) had 16/16 and identical bytes. [Selected tests](selected-tests.txt) passed 508/508. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
