# Part 2103 — Propagate successful arithmetic facts into ordered guards

Source parent `8751fd0de8031a9bccfb13bbe172c34a0ce49daf`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `93E309BC51094FDA8FC3E51F5B54391F2D2349ACC38657F4BF15D3087ED12468`.

The direct C# emission pipeline now annotates surviving operands and the result of successful mixed arithmetic when an ordered comparison consumes one. A comparison's failure edge preserves the values. The proof follows an exclusive forward target and stops at shared predecessors or intervening writes. The pass reuses the C# comparison annotator, remapped import indexes and control-flow index. Pinned Apache-2.0 OTP `beam_call_types` and `beam_ssa_type` describe the successful arithmetic facts. No dependency was added.

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 4.3685502 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 0.9590369 s |

EUnit remains byte-identical. Zero whole-file matches gained or lost. Only scheduler changed by SHA-256. Its whole image is 9,464 bytes against OTP's 9,424, Code is 1,693 against 1,645, and Type is 14 against 24. The normalized sched_tag/1 instructions now match. This closes the missing numeric comparison operands recorded in Part 2102. The remaining scheduler instruction differences are utilization/1, utilization/2 and the utilization fold callback. [Whole files](candidate/report.json) · [Controls](controls/report.json) · [Digests](final-physical-delta.json) · [Opcode rank](final-rank.terms) · [Reference](diagnostics/reference.tag) · [Candidate](diagnostics/final.tag) · [Parent](diagnostics/parent.tag).

The first implementation in the earlier numeric pass failed the new regression and left the selected files unchanged. At the comparison annotation stage with the remapped imports, all four selected cases pass. The strengthened regression fails on the parent. Controls cover arithmetic-free comparisons, the untouched input operand and disabled SSA. Windows ERTS loaded the candidate and reference and verified sample row classes and order, utilization formatting, arithmetic errors and generator errors. [First failure](initial-focused.log) · [Final managed](final-focused.json) · [Parent control](parent-focused.log) · [Sample reference](final-sample-reference.log) · [Sample candidate](final-sample-candidate.log) · [Utilization reference](final-scheduler-reference.log) · [Utilization candidate](final-scheduler-candidate.log).

The build, changed-file style check, 13 source admission checks and 5,779 Resource529 source rows passed. Readiness is based on the immutable Part 2071 full managed regression with 733 registered MFAs and zero delta. Full current-head CI and full 1,366-image acceptance remain open. [Build](final-build.log) · [Style](style-final.log) · [Source admission](source-admission.json) · [Readiness](readiness-result.json).
