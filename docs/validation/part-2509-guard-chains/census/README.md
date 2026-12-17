# Whole-file inventory at Part 2507

Compiler input ee3576549418ed4b8878b6d000e0036611b486c0, checkout 4fd20d414b229be45c4ac57c3d72f093b626261e. [Input digests](identity.json) cover the compared Windows OTP 29.1.1 images and compiler directory DLLs. OTP source ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 c7aa9531866240fcd1e5ff6c9ef488621c491178a1c6ad35fef3d69512e199f6.

| Scope | Equal | Different | Unsupported | SourceRejected | Process failed |
| --- | ---: | ---: | ---: | ---: | ---: |
| Previously compiled with this exact toolchain, independently rechecked | 234 | 20 | 0 | 0 | 0 |
| Remaining explicit inputs | 620 | 490 | 0 | 1 | 1 |
| Total | 854 | 510 | 0 | 1 | 1 |

[Coverage and timings](coverage.json) record 831.112 s elapsed for 1,112 new inputs including recovery, 3,036.141 summed worker seconds. Up to four independent single-job processes used [Erlang.BeamCorpus](compare.ps1) with separate output and temp roots. All 1,364 generated images were directly compared with their complete reference files. [Generated SHA-256](images.json). Case-insensitive relative paths reconcile the earlier lower-case inventory. Relative to the Part 2159 measurement there are 124 gains and zero losses. The 874 Part 2500 statuses are unchanged. Final acceptance still requires one fresh complete run.

Group 1 failed on json after 37 completed comparisons. The [original stack trace](group-1-stderr.log) and progress log are retained. Group 4 used DOTNET_DefaultStackSize=1000000 (hexadecimal) and [failed again](group-4-stderr.log) before producing any result. Group 5 completed its 240 other inputs. No crashed input was counted as a rejection. merl_transform was rejected by ERL003 on the parse_transform option. Part 2509 measures the recovered json separately.

## Ranked work list

[Ranking](ranking.tsv) covers 619 first-instruction groups. [All 36,249 differing function keys](differences.tsv) include missing and extra generated names. [Counts by file](by-module.json) list reference functions, generated functions and mismatched keys. An earlier diagnostic had an Erlang variable binding collision. Its source and log are retained. Append [the corrected diagnostic](summary.eval) to the prefix before AddFunction in tools/Validation/Erlang.BeamCorpus/rank-opcode-differences.eval. Run with erl +S 1:1, the reference root, generated root, output directory containing files.txt, disassembly cache and eval SHA-256. Opcode comparison excludes metadata. Instruction comparison normalizes labels and fun identities and keeps source lines. Truncated terms in the table are for display only.

1. Entry proofs and guard lowering precede frame planning. Check inferred input domains, disjunctions and branch pruning before assigning live slots.
2. Excess allocate sizes at the same live count lead with 5,724 functions in 497 files. Inspect surviving value intervals and deferred tuple reads before register assignment and trim. This is a symptom group with multiple possible causes.
3. Reconcile lifted function identities against core lowering and inlining before interpreting missing functions. Inspect label-only branch differences, moves and assembly metadata after graph changes.

No loading, execution or new full project regression is inferred from this whole-file inventory.
