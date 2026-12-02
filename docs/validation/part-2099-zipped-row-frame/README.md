# Part 2099 — Schedule computed zip rows around recursion

Source parent `49314bded329857c08b0069aeede536fe3dcb742`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `968F82EC0CAAC761E0D2A60A379DED0CA0D21DA7C33425CF157CF98EA1C8533D`.

For an eligible computed tuple row, a generated zip helper checks both tuple shapes and their shared bindings while the original cursor pair remains live. After all checks, arithmetic runs in source order. The existing cons continuation saves only the finished row operands and allocates the result tuple after recursion. Reuse the pinned Apache-2.0 OTP `beam_ssa_pre_codegen` frame and liveness rules and the existing C# cons emitter. No dependency was added.

The normalized scheduler zip helper matches OTP exactly. Its frame shrank from eight slots to four. Only scheduler changed by hash. Code shrank from 1,732 to 1,708 bytes against 1,645. The complete file shrank from 9,480 to 9,456 bytes against 9,424. Six scheduler functions still have first opcode differences in the rank report, including both utilization entries, acc/4, percent/1 and the two callbacks. Other operand and whole-section differences are visible in the saved comparison. [Reference helper](diagnostics/zip.ref) · [Candidate helper](diagnostics/zip.gen) · [Parent helper](diagnostics/zip.parent) · [Digests](physical-delta.json) · [Sections](scheduler-chunks.log).

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 7.8965489 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.4710145 s |

EUnit remains byte-identical. Zero whole-file matches gained or lost. [Whole files](candidate/report.json) · [Exact controls](controls/report.json) · [Opcode rank](rank.terms).

Four selected tests passed. The added assertion checks the register arithmetic, frame and constructor order and fails on the previous compiler. The previous terminal mapper and filtered controls remain intact. The Windows ERTS probe loaded the generated scheduler and agreed on filtered rows, improper suffixes, arithmetic errors, zero division behavior and mixed sample types. [Managed](focused.json) · [Parent failure](parent-focused.log) · [Reference behavior](reference-native.log) · [Candidate behavior](candidate-native.log).

Build, changed-file style, thirteen focused source checks and 5,779 Resource529 source rows passed. Readiness uses the immutable Part 2071 full managed evidence and retains 733 registered MFAs with zero delta. Full current-head CI and full 1,366-image acceptance remain open. [Build](build.log) · [Source checks](source-admission.json) · [Readiness](readiness-result.json).
