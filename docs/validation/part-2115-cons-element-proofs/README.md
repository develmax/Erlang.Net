# Part 2115 — Preserve proven cons elements in recursive list helpers

Parent `d147ce78f305726b15a626f185ed0cde20ae8ecb`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. Direct C# compiler SHA-256 `C07978D277B18CB3663FC8ACAABCF238CD1B6AFD860FE3608045BD9BDC7D1A17`. SDK 10.0.400.

A dominating comprehension can establish that every successful result is a cons cell. This holds for constructed cells at the end of a sequence and for retained aliases of a matched cons. Unary lists:sort and lists:reverse preserve the elements. The emitter can then read the head without another type test, evaluate a guard before allocating and save only the cell that survives recursion. A tuple of both parts can be constructed with the result list after recursion. Unknown elements retain rejection handling. The type reference is beam_ssa_type for put_list and get_hd, with beam_types:make_cons on the pinned tag.

| Fresh BeamCorpus output, one worker | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Same twelve](sample/report.json) | 1 | 11 | 0 | 0 | 4.8270943 s |
| [Separate controls](controls/report.json) | 3 | 0 | 0 | 0 | 1.1024427 s |

Only EUnit matches. Zero whole-file matches gained or lost. Only cprof changed. Its size dropped from 10,436 to 10,344 bytes against 10,320. Code fell from 1,905 to 1,816 bytes against 1,783. AtU8, Code, ExpT, FunT, LocT, Attr and Type still differ. [Hashes](final-physical-delta.json) · [Sample](sample/receipt.json) · [Controls](controls/receipt.json).

Two additional normalized functions match. These are the first cons filter and final pair builder in analyse/2. The comparison helper still lacks a captured integer annotation. [Parent](instructions/generators.parent) · [Candidate](instructions/generators.actual) · [OTP](instructions/generators.ref). [Opcode ranking](final-rank.terms) is separate from the [operand-sensitive differences](instructions/differences.tsv).

The [cumulative comparison](instructions/entry-delta.json) uses the same convention as [Part 2114](../part-2114-sibling-generators/README.md). Relative labels and ignored lambda digests give 183 of 266 matching reference functions, up from 177 at Part 2109. Six gained and zero lost. There are 83 differing reference functions, no missing functions and two extra functions. Only unchanged diagnostic listings were reused.

The [ERTS probe](native/cprof.eval) checks empty reports and an enabled counter at three thresholds. The [new candidate](native/candidate.log) agrees with the [unchanged reference observation](native/reference.log) from Part 2114. The extended [fixture fails on the parent](parent-focused.log). The behavioral control mixes a nonempty cell, an atom and an empty list from an unknown source. [All 25 selected cases](focused.log) passed. [Compiler](build.log) · [Harness](test-build.log) · [Layout](style-check.log) · [13 source checks](source-admission.json) · [5,779 Resource529 rows](source-resource.json). [Readiness](readiness-result.json) retains the Part 2071 baseline. Full project regression and 1,366-image acceptance are outstanding.
