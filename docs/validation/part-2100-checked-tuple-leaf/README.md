# Part 2100 — Keep checked tuple arithmetic frameless

Source parent `0eb268f71444ef9eed05a43d5199366a0b160d1b`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `38FF4FE688B7C16701B2AF3B09B42B0AC05A90702FB00CE95DCF3458FBD4BA58`.

An identity clause returns its argument untouched. The checked arithmetic clause tests the tuple width and atom membership before overwriting entry arguments. The proof requires distinct bindings and a register schedule that keeps every later read live. Arithmetic runs in tuple field order and the result is constructed after the final operation. The path reuses the C# membership, projection and heap encoders and the pinned Apache-2.0 OTP `beam_ssa_pre_codegen` frame and liveness rules. No dependency was added.

The normalized `scheduler:acc/4` body matches OTP exactly. The five-slot frame was eliminated. Only scheduler changed by hash. Code shrank from 1,708 to 1,668 bytes against 1,645. The complete file moved from 9,456 to 9,416 bytes against 9,424. Both utilization entries, percent/1 and the two callbacks still have first opcode differences in the rank report. The initial focused comparison still used the framed entry route. Moving the checked arithmetic plan before that route enabled the verified schedule. [Reference](diagnostics/acc.ref) · [Candidate](diagnostics/acc.gen) · [Parent](diagnostics/acc.parent) · [Initial comparison](diagnostics/late-entry-report.json) · [Digests](physical-delta.json).

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 17.6329275 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.4883508 s |

EUnit remains byte-identical. Zero whole-file matches gained or lost. [Whole files](candidate/report.json) · [Exact controls](controls/report.json) · [Opcode rank](rank.terms).

Four selected tests passed. The added assertion checks the frameless tuple path and fails on the previous compiler. The managed test covers tuple arithmetic, passthrough and guard rejection. Windows ERTS loaded the candidate and agreed with OTP on the I/O row's exclusion from totals and function_clause for an unknown row tag, in addition to the prior zip and arithmetic scenarios. [Managed](focused.json) · [Parent failure](parent-focused.log) · [Reference behavior](reference-native.log) · [Candidate behavior](candidate-native.log).

Build, changed-file style, thirteen focused source checks and 5,779 Resource529 source rows passed. Readiness uses the immutable Part 2071 full managed evidence and retains 733 registered MFAs with zero delta. Full current-head CI and full 1,366-image acceptance remain open. [Build](build-entry.log) · [Source checks](source-admission.json) · [Readiness](readiness-result.json).
