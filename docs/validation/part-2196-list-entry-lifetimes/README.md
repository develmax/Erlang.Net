# Part 2196 — List entry facts and terminal frame joins

Base fae842b1df66ec01cf22373af3a27d111067d01d. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 ECCA4CE41BAB5C5E66063A4ABB3D4B29A3D35314DBBBDE747B1AEFB694296E2C.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2195 parent](initial/baseline/report.json) | 17 | 31 | 0 | 0 | 32.448 |
| [Fresh candidates](package/byte-check.json) | 18 | 30 | 0 | 0 | 26.160 |
| [Fresh controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 44.627 |

The 48 candidates are unchanged. slave joins the seventeen earlier matches with no losses. All 285 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The controls also include 150 other files from erts, kernel, common_test, stdlib, compiler, ssl and inets. Total 303 equal and 30 different on 333 distinct paths. 1,033 paths are outside this run, including 517 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2195. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 1032 to 1051 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for five pairs in separate single-scheduler VMs. The release probe executes the empty server list and the malformed startup list without starting nodes. The synthetic probes check list bounds, unknown tails, exit propagation, failure to match an input, retry counters, retained arguments, selective receive and timeout cleanup. Every pair produced identical output. The instruction layouts of independent fixtures still differ in some functions.

[First build](initial/a-build.log) failed with CS8604. The accepting pattern now explicitly requires a tail before testing a wildcard. [Build b](initial/b/delta.json) matched all 36 release functions. The independent entry_spans example still placed an exit first in the dispatch and incorrectly retained its join copy. The final predecessor walk handles either ordering and matches 12/12 normalized functions in that example. The [parent regression](initial/parent-focused.json) uses the new test with the prior compiler. [Selected tests](selected-tests.txt) passed 714/714. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
