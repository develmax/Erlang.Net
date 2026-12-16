# Part 2094 — Prepare checked record update calls in registers

Source parent `7500ef6e6dae1db745ebc8edb00385fba2e3d139`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `573F7108CFFF2FF509DFE296FBB4BA141BD6A2D4CA2777E0354848635655C9D7`.

The direct emitter now reuses the saved-record call planner when established tuple checks prove the tag and width and the clause returns an unwrapped single-field record update. It verifies register overwrites while scheduling call arguments. It keeps the checked record in one Y slot through the call and uses the existing record-update emitter. The Xmerl namespace arm now has the same normalized instructions as the installed reference, with a frame of one slot instead of three. The start and end element arms still differ. [Candidate arm](diagnostics/namespace-update.gen) · [Reference arm](diagnostics/namespace-update.ref).

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 7.988768 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.3375267 s |

EUnit remains byte-identical. Zero whole-file matches gained or lost. Only xmerl_sax_old_dom changed. Its file size went from 10,520 to 10,508 bytes, with a 10,512-byte installed reference. Its Code section is 2,300 bytes against 2,297. Its Type section is 26 bytes against 30. The sample has 164 of 266 matching normalized function bodies, including 11 of 12 for Xmerl. [Whole files](candidate/report.json) · [Exact controls](controls/report.json) · [Digests](physical-delta.json) · [Instructions](final-instructions.log) · [Opcode rank](rank.terms).

All 38 selected compiler cases passed. The permanent test exercises the generic update shape and checks the frame and projected call on the pinned Xmerl source. It fails on the previous compiler with the original frame mismatch. Windows ERTS prepared all fifteen measured images and executed the EUnit event log scenario. Reference and generated Xmerl agreed for the DOM and namespace operations, including the malformed list and invalid record failures. [Managed](focused.json) · [Parent failure](parent-focused.log) · [ERTS loading and EUnit](final-native.log) · [Reference behavior](reference-native.log) · [Candidate behavior](candidate-native.log).

Build and changed-file style passed. The first source admission run recorded five failures caused by seals on the test project. The final hash refresh passed all thirteen checks and the separate Resource529 verification covers 5,779 rows. Readiness uses the immutable Part 2071 full managed evidence and retains 733 registered MFAs with zero delta. Full current-head CI and full 1,366-image acceptance remain open. [Initial source checks](diagnostics/source-admission-first.json) · [Final source checks](source-admission.json) · [Resource529](source-admission-resource.json) · [Readiness](readiness-result.json).
