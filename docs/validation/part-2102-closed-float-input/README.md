# Part 2102 — Lower arithmetic with a proven local float input

Source parent `110a43ff6fcd6c06406b7338ecc28aa2a288c64b`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `8A47D02C47745B7FDC884554F3919C7AA9B2D1A4776252E4E44D9BAC4E3E3E93`.

The direct emitter joins the input facts from reachable local calls before choosing an unchecked float move. It tracks division and floating arithmetic on successful paths, visits tuple expressions, and treats closure parameters as fresh bindings. Exported entry points and address-taken functions contribute unknown arguments. The optimized form keeps the multiply in float registers, boxes it before the formatter call and tail-calls list append. The existing C# argument flow and float heap encoding follow the pinned Apache-2.0 OTP `beam_ssa_type` and `beam_ssa_codegen` rules. No dependency was added.

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 4.4605954 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 0.9175208 s |

EUnit remains byte-identical. Zero whole-file matches gained or lost. Only scheduler changed by SHA-256. Its whole image is 9,456 bytes (OTP 9,424), and Code is 1,689 (OTP 1,645). The normalized percent/1 instructions now match. The two utilization entries, the utilization callback and the typed return in sched_tag/1 still differ. [Whole files](candidate/report.json) · [Controls](controls/report.json) · [Digests](physical-delta.json) · [Opcode rank](rank.terms) · [Reference](diagnostics/reference.percent) · [Candidate](diagnostics/candidate.percent) · [Parent](diagnostics/parent.percent).

Four selected compiler cases passed. The strengthened arithmetic case failed on the parent. Controls cover escaped functions, mixed inputs and shadowed closure parameters. Windows ERTS loaded each scheduler image and produced identical utilization values, formatted percentages, zero-denominator output and rejected input errors. [Managed](focused.json) · [Parent failure](parent-focused.log) · [Reference behavior](reference-native.log) · [Candidate behavior](candidate-native.log).

The build, changed-file style check, 13 source admission checks and 5,779 Resource529 source rows passed. The first source preflight invocation refused an output directory outside the repository artifacts root. The accepted rerun only changed that path. Readiness is based on the immutable Part 2071 full managed regression with 733 registered MFAs and zero delta. Full current-head CI and full 1,366-image acceptance remain open. [Source admission](source-admission.json) · [Readiness](readiness-result.json).
