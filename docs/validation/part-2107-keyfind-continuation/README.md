# Part 2107 — Partition a keyfind result before a shared continuation

Source parent `14715392c81a7dc2fd958cf39a572d2313a6504e`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `2DD10656AC8BD53C372D91033905F32FBAB417F1FDE786355D2B330974F638E7`.

The direct C# emission pipeline extends the typed keyfind partition to a nil fallback and tuple projection sharing a continuation. Both exclusive edges now define the local. The arity rejection still reports the original tuple. The proof requires the joined heap check to discard X0 before it can be used, and refuses shared external entry or protected paths. It reuses the control-flow index and the existing result and argument proof. The pinned Apache-2.0 OTP beam_call_types supplies the successful atom-or-tuple result. No dependency was added.

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 4.5276214 s |
| Separate exact controls | 3 | 0 | 0 | 0.8973986 s |

EUnit remains byte-identical. Zero whole-file matches gained or lost. Only xmerl_sax_old_dom changed by SHA-256. Its image is 10,500 bytes against OTP's 10,512, Code is 2,289 against 2,297, and Type is 28 against 30. The lookup now takes the typed tuple route first and stores the projected field or nil in the branch. Register assignments, cold failure ordering and the other regions of build_dom/2 still differ. The baseline instruction backlog covers all twelve modules. The broadest first-opcode groups involve frame initialization, checked projections and list/tuple guards. [Whole files](candidate/report.json) · [Controls](controls/report.json) · [Digests](physical-delta.json) · [Opcode rank](rank.terms) · [Function backlog](backlog.log) · [Reference](diagnostics/reference.keyfind) · [Candidate](diagnostics/candidate.keyfind) · [Parent](diagnostics/parent.keyfind).

The first implementation ran before copy and frame scheduling exposed this continuation. Its fresh xmerl image still had the parent length and instruction sequence. Reapplying the shared pass after those transformations changed the affected code. Four selected managed tests passed. The expanded regression passes with a dead X0 and refuses the live-X0 control. It fails on the parent. Windows ERTS loaded both images and returned identical DOM terms for plain, default and qualified namespaces and the same invalid attribute failure. [Earlier stage](diagnostics/early-stage.json) · [Managed](focused.json) · [Parent failure](parent-focused.log) · [Reference behavior](reference-native.log) · [Candidate behavior](candidate-native.log).

Build, style, 13 source admission checks and 5,779 Resource529 source rows passed. Readiness uses Part 2071's immutable full managed regression with 733 registered MFAs and no delta. Both observed CI workflows succeeded on the parent. Current-head CI and full 1,366-image acceptance remain open. [Source admission](source-admission.json) · [Readiness](readiness-result.json).
