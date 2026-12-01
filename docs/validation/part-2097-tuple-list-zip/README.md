# Part 2097 — Lift paired tuple list generators

Source parent `3f39d3f424c03e23659a514a91abf1f24435ae0c`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `47B6779C213A8DBA745DB5F087446867533DAD1CAD89F7E9FB031E91A3E62BE4`.

The C# compiler lifts two relaxed tuple list generators with a closed row expression through the existing Core and SSA local definition ordering. The accepting clause preserves shared binding equality and expression evaluation before recursion. The skip clause advances both cons tails, the empty clause requires both lists to finish, and the failure clause reports the current pair of suffixes. When all definitions belong to one source clause, other head alternatives cannot affect their relative order. This follows the pinned Apache-2.0 OTP `v3_core:zip_tq/6` clause order and reuses the C# zip helper builder. No dependency was added.

The generated `scheduler` function list now matches the reference names, arities and order, including `'-utilization/2-zlc$^0/2-0-'/2`. Atom and import chunks are byte-identical. The helper still spills eight values instead of four and constructs the result tuple before the recursive call. The reference computes the differences in registers and retains only the post-call constructor values. Only scheduler changed by hash. Its Code section moved from 1,741 to 1,748 bytes against the installed 1,645, and its complete image moved from 9,460 to 9,496 bytes against 9,424. [Reference](diagnostics/utilization.ref) · [Candidate](diagnostics/utilization.gen) · [Chunk comparison](scheduler-chunks.log) · [Digests](physical-delta.json).

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 6.5624014 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.4308344 s |

EUnit remains byte-identical. Zero whole-file matches gained or lost. [Whole files](candidate/report.json) · [Exact controls](controls/report.json) · [Opcode rank](rank.terms).

Three compiler cases passed. The previous compiler fails the expanded test because the tuple helper is absent. The test retains the prior exact mapper layout and exercises shared-name equality, a malformed row, improper suffixes, and arithmetic failure before length failure. Windows ERTS loaded the candidate and agreed with the installed image on values and errors for scheduler utilization. [Managed](focused.json) · [Parent failure](parent-focused.log) · [Reference behavior](reference-native.log) · [Candidate behavior](ordering-native.log).

The first compilation failed with an out-of-memory error from Roslyn, and the test harness preparation also ran out of memory. Splitting the nested C# pattern and serializing the builds allowed both to finish. The first built compiler still skipped scheduler because function-head matching rejected the inter-clause order proof. The final implementation proves that all local definitions lie in the same source clause. Changed-file style, thirteen focused source checks and 5,779 Resource529 source rows passed. Readiness uses the immutable Part 2071 full managed evidence and retains 733 registered MFAs with zero delta. Full current-head CI and 1,366-image acceptance remain open. [Compiler failure](diagnostics/build.log) · [Test build failure](diagnostics/test-build-recovered.log) · [Final build](build-ordering.log) · [Source checks](source-admission.json) · [Readiness](readiness-result.json).
