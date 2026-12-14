# Part 2186 — Partial call setup and atom results

Base 83db57d18f7beb2f6e4e5a41473271f9679c85a7. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 7AC65551C5ACA322949E855DB134310F5E6A9C29A8AF7CA7BF9F72EEFA211CD6.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2185 parent](initial/baseline/report.json) | 10 | 38 | 0 | 0 | 23.230 |
| [Fresh candidates](package/byte-check.json) | 10 | 38 | 0 | 0 | 33.986 |
| [Fresh controls](controls/byte-check.json) | 802 | 0 | 0 | 0 | 304.240 |
| [Related parent](extra-before/byte-check.json) | 0 | 8 | 0 | 0 | 74.748 |
| [Related final](extra-after/byte-check.json) | 0 | 8 | 0 | 0 | 103.426 |

The 48 candidates are unchanged. The ten matching images are unchanged. No whole-file gains or losses. All 802 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The full earlier set of 802 matching controls was rebuilt with two workers. With the eight related inputs the total is 812 equal and 46 different on 858 distinct paths. 508 paths are outside this run. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2185. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 878 to 882 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded four pairs in isolated VMs. The three release probes exercise module_info. The independent fixture exercises list construction, forwarded arguments, repeated calls, atom results, rejection on a wrong tag and correct last-read ordering. All thirteen fixture functions matched the corresponding normalized instructions.

[Related functions](extra-after/delta.json) rose from 596 to 599 of 1695, 0 lost. [Extra loading checks](extra-after/native.json) exercise module_info only. Their prior reports use the Part 2185 final compiler. The emitter now folds the remaining atom predicates in the cover closure and test_server:is_commercial/0. The other call setup changes are independent of predicate folding.

[Initial comparison](initial/a/report.json) checked five affected files. Four improved functions came from the main 48 and three from the additional group. The [parent regression](initial/parent-focused.json) checks move destination order and predicates. [Selected tests](selected-tests.txt) passed 599/599. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
