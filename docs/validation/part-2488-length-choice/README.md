# Part 2488 — Keep a measured result live across a strict length guard

Base 6203ed8529bcfcea4b426af3d6e13ac327012689. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 1a9d94010a35801267a2b814ce48ec87c613cfa854e72840657ca2a3b2a884bb. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 16.645 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 17.04 |
| [Focused controls](controls/byte-check.json) | 81 | 0 | 0 | 0 | 250.906 |

85 of 105 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects stack allocation and a length BIF. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 461 to 463 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. filter_actor/1 filter_user_actor/1 now match in the normalized comparison.

Leave the producer result in X0. Emit the length in X1 with the nonnegative length type. Convert a strict integer bound into an inclusive comparison at its successor. Preserve the guard failure for arbitrary input. Only use the unchecked BIF continuation after successful append to a proper constant list.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 41/41 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent spilled the result to Y and reloaded it on both guard continuations. The first preview passed the wrong argument order to EmitFrameAllocation and reported zero live inputs at the producer call. Name the arity and frame size explicitly and require one live register in both regression paths.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The synthetic fixture exercises equality at the boundary, longer input, an improper list and an append error. Windows ERTS filters a complete event without opening a trace viewer. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
