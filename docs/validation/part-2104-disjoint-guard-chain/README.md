# Part 2104 — Split disjoint calling frames after guard chains

Source parent `7fda1178e771433a7b2c78e93b7477897f1b171c`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `1781517BD8F5F21677408FF9A0DEBC2EF6F57887F753F33AF99AFA40F2A48BAB`.

The direct C# emission pipeline extends the disjoint frame planner to a chain of read-only guards that share their exclusive rejection label. The guards use original X arguments, including typed operands formerly read from an entry spill. Both branches retain independent allocation sites after the tests. The proof follows the retry loop within its own arm and recognizes a terminal jump to the original function failure after deallocation. A joined continuation prevents the transformation. This reuses the C# frame ownership and control-flow index and the pinned Apache-2.0 OTP `beam_ssa_pre_codegen` placement rule. No dependency was added.

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 6.4123987 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.3959331 s |

EUnit remains byte-identical. Zero whole-file matches gained or lost. Only scheduler changed by SHA-256 from the parent. Its whole image is 9,480 bytes against OTP's 9,424 and Code is 1,709 against 1,645. The integer guard prefix matches the normalized reference. The candidate still allocates before the tuple-arm checks and differs in the timeout register and stack homes. The late tuple tail trims to one slot. [Whole files](candidate/report.json) · [Controls](controls/report.json) · [Digests](physical-delta.json) · [Opcode rank](rank.terms) · [Reference](diagnostics/reference.entry) · [Candidate](diagnostics/candidate.entry) · [Parent](diagnostics/parent.entry).

The first variant passed the initial focused fixture and left the selected scheduler image unchanged. Its path proof rejected the framed branch's terminal function-clause relay. The extended permanent fixture includes that relay, a retry, an overwritten argument and a joined continuation. It fails on the parent. All four final targeted tests pass. Windows ERTS loaded each scheduler image and matched the row tags and order for the integer, normal sample and all-schedulers sample entries and five function_clause cases. The integer path satisfied the requested receive timeout. Dynamic utilization values were checked for shape. [Initial managed](initial-focused.json) · [Final managed](final-focused.json) · [Parent failure](parent-focused.log) · [Reference behavior](reference-native.log) · [Candidate behavior](candidate-native.log).

Build, changed-file style, 13 source admission checks and 5,779 Resource529 source rows passed. Readiness is based on the immutable Part 2071 full managed regression with 733 registered MFAs and zero delta. The parent CI passed CLR validation and the native GC825 workflow. Full current-head CI and full 1,366-image acceptance remain open. [Source admission](source-admission.json) · [Readiness](readiness-result.json).
