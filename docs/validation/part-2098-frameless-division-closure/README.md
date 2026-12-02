# Part 2098 — Keep terminal division and closure forwarding frameless

Source parent `86a123df2f5312e58bbb3b354549f0d5cac0994e`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `5E5E8B9FB5C6AB7966C93EC06A59810E1CF80666F24786BB1DFE9776A948FC1D`.

The direct emitter keeps incoming operands in registers for terminal division guarded by a direct comparison. The selected division converts its operands in source order. The fallback can return a constant or another direct division, so an effectful arm keeps its existing path. The emitter also roots a forwarded input while creating a capture-free closure, then swaps the call arguments and tail-calls with no frame. These changes apply the pinned Apache-2.0 OTP `beam_ssa_pre_codegen:need_frame/1` criterion to the existing C# direct arithmetic and tail-call paths. No dependency was added.

The normalized disassemblies of `scheduler:safe_div/2` and `scheduler:remove_io/1` match exactly after normalizing relative labels and the image-derived closure digest. Only scheduler changed by hash. Its Code section shrank from 1,748 to 1,732 bytes against the installed 1,645, and its complete image shrank from 9,496 to 9,480 bytes against 9,424. The zip-helper body and other remaining scheduler functions still differ. [Reference](diagnostics/leaves.ref) · [Candidate](diagnostics/leaves.gen) · [Parent](diagnostics/leaves.parent) · [Digests](physical-delta.json).

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 6.3734547 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.2893123 s |

EUnit remains byte-identical. Zero whole-file matches gained or lost. [Whole files](candidate/report.json) · [Exact controls](controls/report.json) · [Opcode rank](rank.terms).

Four compiler cases passed initially. The fifth hit the managed loader's import admission rule for lists:filter/2. Selecting the lists dependency in the fixture allowed the fifth case to pass as well. Both new structural assertions fail on the parent. Windows ERTS loaded the candidate and agreed with the installed image on zero denominators, mixed scheduler sample types and the existing zip success and failure scenarios. [Initial results](diagnostics/focused.json) · [Recovered test](focused-recovered.json) · [Parent failure](parent-focused.log) · [Reference behavior](reference-native.log) · [Candidate behavior](candidate-native.log).

Build, changed-file style, thirteen focused source checks and 5,779 Resource529 source rows passed. Readiness uses the immutable Part 2071 full managed evidence and retains 733 registered MFAs with zero delta. Full current-head CI and full 1,366-image acceptance remain open. [Build](build.log) · [Source checks](source-admission.json) · [Readiness](readiness-result.json).
