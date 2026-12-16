# Part 2175 — Record projections across calls and alternatives

Base 3b1b2671975f944fa53c1cba2fb02c0b21440201. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 14B4B5D8B3C808BB9CA1FC27C9698DA4E8645CD6AA62682B1D024A69546E0499, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/parent/report.json) | 0 | 3 | 0 | 0 | 19.743 |
| [Transformers](package/byte-check.json) | 3 | 0 | 0 | 0 | 10.274 |
| [Earlier matches](controls/byte-check.json) | 799 | 0 | 0 | 0 | 294.697 |

New whole-file matches are megaco_binary_transformer_v1, megaco_binary_transformer_v2, megaco_binary_transformer_v3. No losses among the controls, including the initial 12, the next 48, 72 additional files and three controls. prim_eval uses the assembly input. Total 802 equal and 0 different on 802 distinct paths. The two matching sets exclude 564 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes. One worker compiled the final sample and two workers compiled controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

## Instructions and behavior

[Normalized functions](delta.json) increased from 382 to 689 of 689, with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. The comparison uses fresh Part 2174 generated inputs. [Residuals](differences.tsv) and [groups](groups.json) also check extra definitions.

[Native checks](native/results.json) loaded and exercised both images in separate single-scheduler Windows VMs for 8 pairs. Exercises include pending transactions, acknowledgement lists, verified messages, native passthrough, invalid tags and malformed requests. Five unrelated programs also exercise record defaults, literal arms, captures, priority of exceptions, improper lists, repeated variables, and input type proofs. Exit codes and output bytes match in all eight pairs. Strict diagnostic comparisons of the independent fixtures including raw label numbering matched 27 of 113 functions. See the [per-function output](initial/package/). These programs are outside the Windows release cohort.

## Next work list

The separate [48-path diagnostic](queue/report.json) used the same compiler and a single worker for 49.747 seconds, with 0 Equal, 48 Different, 0 Unsupported and 0 SourceRejected. These are 28 earlier open modules and 20 more from the census. No previous whole-file wins were in this list. Of 1,649 reference functions, 678 match. [First differences](queue/functions.tsv) and [groups](queue/groups.json) identify candidate passes for inspection. The first differing instruction may reflect an earlier cause. Across all three disjoint lists this build has 802 Equal and 48 Different on 850 paths. The remaining 516 have no current measurement.

## Local validation

[Build a](initial/a-build.log) exposed an incompatible key comparer. Sort on Atom before converting the entries to Term. [Run b](initial/b/report.json) still differed on all files with 634 of 689 normalized functions equal. The remaining differences included retained field lifetimes, optional branches, heap words for environments and relayed range proofs. [Run c](initial/c/report.json) matched all three images.

The new [regression](initial/parent-focused.log) failed on the parent compiler. The [first selection](initial/before-defaults/selected-tests.txt) passed 750/751 on the first formatted build. The [failure](initial/before-defaults/focused-155.log) also appeared on the unformatted build. A default field made the conditional product wider than the number of assignments plus its tag. Match each variable once and emit defaults from the record definition without allocating slots for them. The [dependent selection](selected-tests.txt) passed 422/422 including the original failure. The union covers 751 distinct tests. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
