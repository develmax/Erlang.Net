# Part 2325 — Tuple return proofs and list continuations

Base eaad14528f3c5e9027e9524882e7123c16ffb0ad. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d637e8cb307cf801cb26682ae5428d149063a1ae21a8a3f70b03860ee535164d. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 38 | 10 | 0 | 0 | 23.867 |
| [Candidates](package/byte-check.json) | 38 | 10 | 0 | 0 | 20.832 |
| [Controls](controls/byte-check.json) | 99 | 0 | 0 | 0 | 25.158 |

Direct byte checks confirm 137 of 147 files. No complete file gained or lost. Controls below 350000 disassembly bytes include functions with tuple arity selection, projection and a local call. One candidate worker and two control workers recompiled each selected path. [Part 2319](../part-2319-eager-predicate-loops/README.md) measured 840/850 separately.

[Normalized functions](delta.json) rose from 1451 to 1452 of 1649. megaco_binary_term_id_gen gained encode_id_level/5. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on redundant tuple type and tag tests. [Selected tests](combined-tests.json) passed 81/81. The [first build](initial/failed-compile.log) required the BeamEmissionFormat import for instruction and register constants. The [initial disassembly](initial/baseline/fx-diagnose.log) refused to overwrite the earlier fixture after adding the negative case. Repeated only that diagnostic under extended. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise encoding and decoding with and without both wildcard kinds. The reverse_tags fixture covers a recursive continuation, different result widths, a non-returning edge and a same-width unexpected tag that must raise case_clause. [Exports](native/smoke.json) match. A whitespace check identified trailing spaces on an empty fixture line. After removing those spaces the layout check and [single affected test](initial/whitespace-focused.json) passed. The negative arm still. has surplus checks for other arities. Refine the proof per size in the next package. Complete regression and release acceptance pending.
