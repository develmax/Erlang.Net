# Part 2096 — Outline discarded tuple-generator effects

Source parent `496d05d4eca1048c36183f6fa4ffe49f4774f73d`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `9097BA9671A55FA5359C3CE8FF4CB08637E1666B1B401DAE1DD7BA73021D5582`.

The recursive list planner accepts a lexical effect block in a relaxed tuple generator, including a callback applied via a variable. It uses the existing lexical capture scan and recursive helper. The accepted item runs its effects before tail transfer, a mismatching item skips the block, and an improper source reaches the existing bad_generator path. Pinned Apache-2.0 OTP `v3_core:lc_tq/5` and `lc_tq1/5` supply the generator contract. No dependency was added.

The change produces the expected local function `'-do_generate/1-lc$^0/1-0-'/2`. The LocT chunk is now byte-identical. AtU8, ImpT and Line match in length and still differ in content. The generated Code chunk moved from 2,079 to 2,076 bytes against 2,056. The full asn1ct_func file moved from 9,048 to 9,076 bytes against 9,060. Only this file changed in the sample. The parent case dispatch and helper frame and guard scheduling still differ. [Chunks](asn1-chunks.log) · [Instructions](diagnostics/generate.gen) · [Reference](diagnostics/generate.ref) · [Digests](physical-delta.json).

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 4.5000992 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.4094789 s |

EUnit remains byte-identical. Zero whole-file matches gained or lost. [Whole files](candidate/report.json) · [Exact controls](controls/report.json) · [Opcode rank](rank.terms) · [Remaining work list](../part-2095-matched-list-case-frame/remaining.md).

Three neighboring compiler cases passed initially. The new assertion initially missed the direct BIF encoding of get/1. After adding that encoding to the assertion, the affected case passed. The previous compiler fails because the generated helper is absent. The fixture executes a variable callback in source order and skips mismatching and malformed generator rows. Windows ERTS loaded the candidate asn1ct_func and produced the exact reference output for two scheduled callbacks and a third callback registered during generation. [Initial results](diagnostics/focused.json) · [Recovered test](focused-recovered.json) · [Parent failure](parent-focused.log) · [Native reference](reference-native.log) · [Native candidate](candidate-native.log).

Build, changed-file style, thirteen focused source checks and 5,779 Resource529 source rows passed. Readiness uses the immutable Part 2071 full managed evidence and retains 733 registered MFAs with zero delta. Full current-head CI and 1,366-image acceptance remain open. [Build](build.log) · [Source checks](source-admission.json) · [Readiness](readiness-result.json).
