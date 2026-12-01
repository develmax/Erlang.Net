# Part 2101 — Retain shared callback fields across calls

Source parent `eb03ba8ad19407f5e8b57be5f618eec25c2f1a31`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `423CB11BEC1A10BE6162D97B13D514DFD8159F3EB8F5E6B6526D1865856DE315`.

The direct emitter permits the existing checked tuple construction plan for a capture-free, nonrecursive closure. A field consumed by both the call and the returned tuple gets its own Y slot. The checked tuple carrier stays live through the call and return-only fields are projected afterward. The existing tuple check and call sequencing preserve the failure edge and argument evaluation. This reuses the C# tuple construction and operand scheduler and the pinned Apache-2.0 OTP `beam_ssa_pre_codegen` frame and liveness rules. No dependency was added.

The normalized first callback of scheduler:create_sample/2 matches pinned OTP. Only scheduler changed by hash. The Code and whole-image lengths remain 1,668 and 9,416 bytes against 1,645 and 9,424. Both utilization entries, the utilization callback and percent/1 still have instruction differences. [Reference](diagnostics/callback.ref) · [Candidate](diagnostics/callback.gen) · [Parent](diagnostics/callback.parent) · [Digests](physical-delta.json).

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 4.6482219 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 0.977694 s |

EUnit remains byte-identical. Zero whole-file matches gained or lost. [Whole files](candidate/report.json) · [Exact controls](controls/report.json) · [Opcode rank](rank.terms).

Five selected compiler cases passed. The first proposed assertion passed on the parent because it counted projections without checking the order of the carrier save. Disassembly identified the missing distinction. The strengthened assertion passed on the candidate and rejected the parent. Windows ERTS loaded scheduler and validated the types, ordering and scheduler tags returned by sample/0 and sample_all/0. Dynamic timing values were checked for validity. [Managed](focused.json) · [Final regression](focused-final.json) · [Parent control](parent-focused-final.log) · [Reference behavior](reference-native.log) · [Candidate behavior](candidate-native.log).

Build, changed-file style, thirteen focused source checks and 5,779 Resource529 source rows passed. Readiness uses the immutable Part 2071 full managed evidence and retains 733 registered MFAs with zero delta. Full current-head CI and full 1,366-image acceptance remain open. [Build](build.log) · [Source checks](source-admission.json) · [Readiness](readiness-result.json).
