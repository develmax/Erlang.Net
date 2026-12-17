# Part 2192 — Guarded key scans and map folds

Base fb05bb8799e0a5ba73a8e51158e6dae6b8b34de6. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 DEC9B3E07D371244C5C28BF0C91E3183820B4FB1AB09AD56FF45D0F97AA2123A.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2191 parent](initial/baseline/report.json) | 13 | 35 | 0 | 0 | 26.235 |
| [Fresh candidates](package/byte-check.json) | 14 | 34 | 0 | 0 | 27.224 |
| [Fresh controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 45.880 |

The 48 candidates are unchanged. proplists joins the thirteen earlier matches with no losses. All 285 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The controls also include 150 other files from erts, kernel, common_test, stdlib, compiler, ssl and inets. Total 299 equal and 34 different on 333 distinct paths. 1,033 paths are outside this run, including 517 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2191. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 946 to 971 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for five pairs in separate single-scheduler VMs. The release probe calls proplists for scalar and tuple inputs, exact lookup, replacement, normalization, partitioning and map conversion. Independent fixtures exercise numeric versus exact equality, short tuples, improper lists, bad generators, open accumulator errors and failure ordering. Every pair produced identical output. The instruction layouts of independent fixtures still differ in some functions.

[First iteration](initial/a/delta.json) matched 37 of 44 proplists functions. [Further map and tuple projections](initial/b/delta.json) reached 43. The emitter still excluded all lifted callbacks. [Allowing anonymous functions with no free variables or failure helpers](initial/c/delta.json) closed the last mismatch. The [parent regression](initial/parent-focused.json) uses the new test with the prior compiler. [Selected tests](selected-tests.txt) passed 641/641. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
