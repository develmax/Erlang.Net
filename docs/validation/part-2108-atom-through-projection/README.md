# Part 2108 — Keep local atom result types through tuple projections

Source parent `70e23d9ba8c5048968802a715e6353cc9b1b1da9`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `67920CF441AFF1742082F558C4B7BEC055E444354B4436760CC3FCFEFA41123D`.

Direct C# emission now preserves the proven local-call result in X0 across source lines and tuple projections that write another register. Either operand position in a register comparison can carry that type. The comparison still accepts an unknown value on its other side and follows the same failure edge. The existing local result facts and comparison writer are reused. The pinned Apache-2.0 OTP beam_ssa_type and beam_call_types supply result inference and operand annotation. No dependency was added.

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 4.6155785 s |
| Separate exact controls | 3 | 0 | 0 | 0.923102 s |

Zero whole-file matches gained or lost. Only xmerl_sax_old_dom changed by SHA-256. Its complete Type payload equals OTP byte for byte, and the only differing chunk payloads are Code, FunT and Attr. Code measures 2,291 against 2,297 bytes and the whole image is 10,504 against 10,512. The build_dom/2 comparison now carries the same type as OTP. The frame schedules and Y homes in this function still differ. [Whole files](candidate/report.json) · [Controls](controls/report.json) · [Chunk digests](xmerl-chunks.log) · [Whole-file digests](physical-delta.json) · [Opcode rank](rank.terms) · [Reference](diagnostics/reference.comparison) · [Candidate](diagnostics/candidate.comparison) · [Parent](diagnostics/parent.comparison).

Three selected managed tests passed. The strengthened permanent source regression fails on the parent and separately checks an opaque local producer and the prior literal and selection cases. Windows ERTS loaded the candidate and returned the same three DOM terms and invalid attribute error as the retained Part 2107 reference run using the identical evaluation. [Managed](focused.json) · [Parent failure](parent-focused.log) · [Candidate behavior](candidate-native.log) · [Reference behavior](reference-native.log).

Build, style, 13 source admission checks and 5,779 Resource529 source rows passed. Readiness uses the immutable Part 2071 full managed regression with 733 registered MFAs and no delta. Current-head CI and whole-file acceptance remain open. [Source admission](source-admission.json) · [Readiness](readiness-result.json).
