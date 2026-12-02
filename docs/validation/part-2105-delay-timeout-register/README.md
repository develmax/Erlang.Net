# Part 2105 — Keep computed delay-only timeouts in a register

Source parent `383a10a2e10cb1ae353045d1375e2165868bc742`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `7782792CB8121069542CC74B997F81F6CC089100E176645CF4AC3522C9E17802`.

The direct C# emitter evaluates a computed delay-only receive timeout into X0 once and uses it directly for wait_timeout. No message matcher writes X0 on this path. Selective receive keeps its saved timeout and immediate timeout and literal handling stay on the existing path. The change reuses the C# expression and receiving code. Pinned Apache-2.0 OTP beam_ssa_codegen and beam_ssa_pre_codegen describe the reference wait. The existing .NET delay receive plan accepts an X operand. No dependency was added.

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 6.9702625 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.4659412 s |

EUnit remains byte-identical. Zero whole-file matches gained or lost. Only scheduler changed by SHA-256, with image size still 9,480 bytes against OTP's 9,424 and Code 1,709 against 1,645. The timeout is no longer spilled. OTP uses X1 where the C# emitter uses X0, and the previous call result is still spilled before the arithmetic. The tuple-arm dispatch and the utilization/2 paths still differ. The log_mf_h read_index_file/1 instructions agree after normalization, with six other functions still differing. [Whole files](candidate/report.json) · [Controls](controls/report.json) · [Digests](physical-delta.json) · [Opcode rank](rank.terms) · [Reference](diagnostics/reference.entry) · [Candidate](diagnostics/candidate.entry) · [Parent](diagnostics/parent.entry).

Three targeted managed cases passed. The first test build rejected an inaccessible runtime-internal operand catalog. The test now reads the decoded operand kind through the existing reflection helper. The permanent regression fails against the parent and confirms both operand kinds, the delay result and the badarith case. Windows ERTS verified both scheduler utilization/1 forms, scheduler classes and order, a minimum one-second receive and five function_clause errors. [Initial build error](test-build.log) · [Managed](focused.json) · [Parent failure](parent-focused.log) · [Reference behavior](reference-native.log) · [Candidate behavior](candidate-native.log).

Build, changed-file style, 13 source admission checks and 5,779 Resource529 source rows passed. Readiness uses Part 2071's immutable full managed regression with 733 registered MFAs and no delta. The parent CI passed CLR validation and the native GC825 workflow. Current-head CI and full 1,366-image acceptance remain open. [Style](style.log) · [Source admission](source-admission.json) · [Readiness](readiness-result.json).
