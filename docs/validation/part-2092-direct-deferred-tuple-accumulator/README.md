# Part 2092 — Defer checked tuple projections across conversion calls

Source parent `73c24340bcf289a605e5d45d7ef613bf3fb5b9bf`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Delivery compiler SHA-256 `20BC57B881FA63F96968CC3F7366B32C81B07EC9421FCBD37B8033067CC6A36D`.

The direct emitter keeps the checked tuple across two ordered conversions. It projects the pair needed by the first call, reuses the saved key home for the joined value, trims the dead slot before the second call and reads the final field just before constructor use. The counter range comes from the same closed-entry proof used by the existing tuple accumulator. Exported or otherwise open counters keep their existing lowering. The complete xmerl_sax_old_dom:parse_attributes/6 body matches after local label renumbering. [Reference](parse-attributes-final.ref) · [Candidate](parse-attributes-final.gen).

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 6.4792029 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.1902615 s |

No whole-file matches gained or lost. EUnit remains byte-identical. Only xmerl_sax_old_dom changes from the parent, from 10,536 to 10,524 bytes against the installed 10,512-byte file. It has eleven matching normalized bodies of twelve, with build_dom/2 remaining. The complete sample has 164 matching normalized bodies of 266. [Whole files](candidate/report.json) · [Exact controls](controls/report.json) · [Digests](physical-delta.json) · [Instructions](final-instructions.log) · [Opcode rank](rank.terms).

All 36 selected compiler tests pass. The expanded permanent case rejects the parent and checks an exported counter separately. Windows ERTS prepares all fifteen measured images and runs the EUnit event log scenario. The candidate and pinned xmerl images produce the same DOM for an empty element and nested elements with ordinary and qualified attributes. An invalid attribute shape raises function_clause in parse_attributes on both. [Managed](focused.json) · [Parent failure](parent-focused.log) · [EUnit execution](final-native.log) · [Xmerl probe](xmerl-behavior.eval) · [Reference behavior](reference-native.log) · [Candidate behavior](candidate-native.log).

Build and changed-file style pass. Thirteen focused source-admission checks and 5,778 Resource529 rows pass. Readiness uses the immutable Part 2071 full managed evidence and retains 733 registered MFAs with zero delta. Both required workflows passed on the parent. The full current-head project matrix and 1,366-file acceptance remain open. [Build](build.log) · [Source checks](source-admission.json) · [Readiness](readiness-result.json) · [Parent CLR workflow](https://github.com/develmax/Erlang.Net/actions/runs/46546311918) · [Parent native workflow](https://github.com/develmax/Erlang.Net/actions/runs/46546311957).
