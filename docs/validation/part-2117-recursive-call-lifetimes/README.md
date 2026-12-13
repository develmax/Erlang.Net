# Part 2117 — Shorten recursive call lifetimes and match cprof

Parent `c0dd5c8d1683377e6a80cd73f670c7918e33193d`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. Direct compiler SHA-256 `290730B3B89C991C00E9A0525AD5C612037FB10EC55796BD23DB7CA4571A9370`. SDK 10.0.400.

| Fresh direct output, one worker | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | --- | --- | --- | --- | --- |
| [Same twelve](sample/modules.txt) | 2 | 10 | 0 | 0 | 5.0944766 s |
| [Other controls](controls/modules.txt) | 3 | 0 | 0 | 0 | 1.0391343 s |

[BeamCorpus](sample/report.json) and independent complete byte comparisons for [sample](sample/byte-check.json) and [controls](controls/byte-check.json) agree. Only cprof changed. It shrank from 10,332 bytes to the reference 10,320 with SHA-256 `1e4e363177fd1d5808e33afeda6b47a322b0f90cc45eb19cbdc9841d975219f8`. EUnit remained equal. One gain and zero losses. [File delta](final-physical-delta.json).

Following beam_ssa_opt sinking, beam_ssa_pre_codegen frame placement, beam_ssa_codegen argument ordering and beam_trim, a projected argument is checked before allocating a frame. A failed row match must precede recursion. The field extraction and cons construction can follow it. In a straight-line handoff the last list input dies at call setup. The receiver can use its incoming register until the argument overwrites it. A single-clause tuple return and an additive fold with integer seed prove types for two ordered guards. Unproven, strict and protected cases keep their existing handling where the proofs do not apply.

[Original build errors](initial/build-first.log) involved BigInteger patterns and a shadowed type. [First run](initial/focused.log) passed 28/29. [First output](initial/byte-check.json) still differed because adjacent guards are folded into a conjunction. [Final regression fixture on the parent](red.log) fails. [29/29 focused cases](focused.log) now pass including badarg, badmatch ordering, unproven rows and guard rejection. The [layout check](style-check.log) passed after formatting the fixture. [Source checks](source-admission.json) and [resource plan](source-resource.json) passed. [Readiness](readiness-result.json) uses the historical Part 2071 full managed snapshot.

[Normalized functions](instructions/entry-delta.json) improved from 185 to 189 of 266, including 34/34 for cprof. Compare [parent](instructions/generators.parent), [actual](instructions/generators.actual) and [reference](instructions/generators.ref). Normalization rebases labels and ignores lambda digests. [Remaining differences](instructions/differences.tsv) include 77 differing functions, two extras and none missing. [Opcode rank](final-rank.terms) processes all twelve images including equal files. [Windows ERTS](native/cprof.eval) loaded the new compiler output. [Counts and thresholds](native/candidate.log) match [the unchanged reference probe](native/reference.log). Full project regression and uncached 1,366-image comparison remain open.
