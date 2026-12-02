# Part 2106 — Return guarded arithmetic directly from the input registers

Source parent `1bfe5a7b394b19577e7e08524cc54856e5c9b27a`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `53A5ABB954D2A579EA6111CF0DCB34402AF1FF2063DE62B3F33E11EC06BA3C95`.

The direct C# emitter reuses its entry comparison and terminal arithmetic logic for a two-arm conditional with an unconditional literal fallback. The optimized branch retains the original arithmetic operands until their last use, puts the result in X0, and computes the input root prefix from the surviving operands. Guard failures still reach the literal branch. Arithmetic errors still leave the function at the source operation. The reference is pinned Apache-2.0 OTP beam_ssa_pre_codegen and beam_ssa_codegen. No dependency was added.

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 5.9964581 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.0984916 s |

EUnit remains byte-identical. Zero whole-file matches gained or lost. Only log_mf_h changed by SHA-256. Its image is 8,720 bytes, down from 8,724, against OTP's 8,592 bytes. Its Code chunk is 1,534 bytes against 1,374. Final normalized inc/2 instructions match the reference, as do the previously closed read_index_file/1 instructions. Five functions still differ. [Whole files](candidate/report.json) · [Controls](controls/report.json) · [Digests](physical-delta.json) · [Opcode rank](rank.terms) · [Reference](diagnostics/reference.inc) · [Candidate](diagnostics/candidate.inc) · [Parent](diagnostics/parent.inc).

Four selected managed tests passed. The strengthened case fails against the parent and verifies the destination, root count, guard forwarding and arithmetic failure. Windows ERTS loaded both log_mf_h images and verified four index transitions and the corresponding directory entries, including the wrap at the configured bound. The first targeted corpus command used a short module name and was rejected by the selector. Using the installed relative BEAM path corrected the input. [Managed](focused.json) · [Parent failure](parent-focused.log) · [Selection failure](diagnostics/initial-selection-error.log) · [Reference behavior](reference-native.log) · [Candidate behavior](candidate-native.log).

Build, style, 13 source admission checks and 5,779 Resource529 source rows passed. Readiness uses Part 2071's immutable full managed regression with 733 registered MFAs and no delta. Current-head CI and full 1,366-image acceptance remain open. [Style](style-final.log) · [Source admission](source-admission.json) · [Readiness](readiness-result.json).
