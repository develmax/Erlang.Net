# Part 2128 — Carry range and binary proofs through list folds

Source parent 372e731bf436a426d1a1163a0d01f4a7732e13d1. Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 with runtime 10.0.11. Compiler DLL SHA-256 DF6770356E3DB9FE793ACB3282876CD44D56581856F91DE5160062E6A4611FD7.

## Whole files

Erlang.BeamCorpus rebuilt source inputs in two fresh output trees on 13 December 2026 with one worker per invocation and no compilation result reuse. The reference cache is only for opcode diagnostics. The [direct file comparison](sample/byte-check.json) checks every byte and records sizes and SHA-256. The twelve files total 113,304 bytes.

| Scope | Equal | Different | Unsupported | SourceRejected | Elapsed |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Same twelve paths](sample/modules.txt) at 10:35:14 MSK | 12 | 0 | 0 | 0 | [3.896 s](sample/receipt.json) |
| [Separate controls](controls/byte-check.json) at 10:35:18 MSK | 3 | 0 | 0 | 0 | [0.920 s](controls/receipt.json) |

[Only sys_messages changed](final-physical-delta.json). One gain, zero losses against Part 2127. All 11,184 bytes match SHA-256 c8c944ed8bde9d34ad7219a33e9b4bd8ce71cb2f26e59b8c4d764e551c946856. Against Part 2109 the selection gained eleven complete files with no loss. This checkpoint covers the stated paths only.

## Implementation and checks

The direct C# emitter uses release inline limits, shared call-target checks, field retention across guards, frame allocation and stack trimming. A closed scan allows a writable seed and byte-aligned append. A recursive call reached through a successful less-than guard carries a lower bound for the limit without assuming that it is an integer. Pair mapping loses its failure code only after a proof over the producer, recursive calls and all consumers. Dynamic apply, case failure and the distinction between returned lists and tail effects are preserved. No reference bytes enter compilation.

- [Parent failure](parent-focused.log), [initial check](single/check.log), [failed combined edit verification](windows/check.log) and [pair traversal](pairs/check.log). The fixture now exercises the release inline profile. Two C# name-resolution errors in the new dispatch code were corrected with a declaration pattern. See [CS0119](build-before-format.log) and [CS0234](build-before-fold.log).
- [Intermediate comparison](fold/byte-check.json) still failed after normalized instructions matched. The alignment and guard metadata changed Type, Code indices and the Attr digest. Permanent BeamCallArgumentKillsChecks cover these values and retain rejection paths with exported producers and accumulators. [Focused suite](focused.log) passed 70/70.
- [Normalized functions](instructions/entry-delta.json) rose from 250 to 266 of 266 since Part 2127. The cumulative baseline is 177 in Part 2109. The remaining [difference list](instructions/differences.tsv) is empty. The rank tool counts every submitted path in different_images, including the twelve [equal opcode sequences](final-rank.terms).
- [Native probe](native/sys_messages.eval) loaded both images separately on pinned ERTS. [Reference](native/reference.log) and [candidate](native/candidate.log) agree on full and brief output, mixed line endings, tab and Unicode input, missing files, invalid rows and undefined callback. Run from the native directory with input.erl and the absolute image path as the plain argument.
- An early [admission snapshot](before-layout/source-resource.json) captured pre-format hashes during layout. After layout completed the [source checks](source-admission.json), [5,779 dependencies](source-resource.json) and SDK style passed. Only source hashes, lengths and dependent pins changed in the manifests and workflows. [Readiness](readiness-result.json) uses the Part 2071 full historical baseline. No new full regression or 1,366-file acceptance is claimed here.
